// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"context"
	"net"
	"net/http"
	"net/url"
	"sync"
	"sync/atomic"

	"github.com/gorilla/websocket"
	"golang.org/x/net/proxy"
)

// The data cap counts both sides of what the PC relays for people: the WebRTC side and the
// WebSocket side to the Tor bridge. This file counts the bridge side on the connection the
// library dials to the bridge, and leaves out the library's bridge reachability check.
// See docs/snowflake-host-design-notes.md, "Counting bridge traffic".

// bridgeCounter holds the bytes read from and written to the bridge since they were last
// taken.
type bridgeCounter struct {
	in, out atomic.Int64
}

// take returns what was counted since the last take, and starts again from zero.
func (c *bridgeCounter) take() (in, out int64) {
	return c.in.Swap(0), c.out.Swap(0)
}

// bridgeBytes is the process's one counter: the library keeps one dialer for the process.
var bridgeBytes bridgeCounter

var countBridgeOnce sync.Once

// countBridgeTraffic makes the library's WebSocket dialer count what it moves, and
// hold it to the speed limit (ratelimit.go). It is called
// once, before any run starts (NewHost).
func countBridgeTraffic() {
	countBridgeOnce.Do(func() {
		countDialer(websocket.DefaultDialer, &bridgeBytes, bridgeLimit)
	})
}

// countDialer makes d count what its connections move into c and hold it to l, the library's
// checks left out.
func countDialer(d *websocket.Dialer, c *bridgeCounter, l *rateLimiter) {
	d.Proxy = noteCheck(d.Proxy)
	d.NetDialContext = countingDial(c, l, (&net.Dialer{}).DialContext)
}

// checkMost is the most a connection taken for the library's check may carry, both ways
// together, and still be left out. A check is a TLS and a WebSocket handshake, about 7 KB.
const checkMost = 32 << 10

// checkScheme is the scheme of checkProxy. No address the library dials has it.
const checkScheme = "sgc-bridge-check"

// checkProxy is not a proxy: it is how noteCheck tells the dial that it is the library's check.
var checkProxy = &url.URL{Scheme: checkScheme}

func init() {
	proxy.RegisterDialerType(checkScheme, func(_ *url.URL, forward proxy.Dialer) (proxy.Dialer, error) {
		return checkDialer{forward}, nil
	})
}

// checkKey marks the context of the check's dial for countingDial.
type checkKey struct{}

// checkDialer dials straight to the address it is given, with the context marked.
type checkDialer struct{ forward proxy.Dialer }

func (d checkDialer) Dial(network, addr string) (net.Conn, error) {
	return d.DialContext(context.Background(), network, addr)
}

func (d checkDialer) DialContext(ctx context.Context, network, addr string) (net.Conn, error) {
	if f, ok := d.forward.(proxy.ContextDialer); ok {
		return f.DialContext(context.WithValue(ctx, checkKey{}, true), network, addr)
	}
	return d.forward.Dial(network, addr) // not marked: the connection counts
}

// noteCheck wraps a dialer's Proxy function, the one place that sees the requested address,
// and marks the dials of the library's check. The library adds client_ip to a person's bridge
// URL (connectToRelay); the check has none. A person whose address WebRTC did not supply has
// none either, so checkConn is what keeps their data counted.
//
// gorilla passes Proxy's result to golang.org/x/net/proxy, which looks up its scheme among
// registered dialers. A check that goes through a real proxy is not marked, so it counts.
func noteCheck(next func(*http.Request) (*url.URL, error)) func(*http.Request) (*url.URL, error) {
	return func(req *http.Request) (*url.URL, error) {
		if next != nil {
			if u, err := next(req); u != nil || err != nil {
				return u, err
			}
		}
		if req.URL.Query().Has("client_ip") {
			return nil, nil
		}
		return checkProxy, nil
	}
}

// countingDial wraps dial so that every connection it makes counts its bytes into c and
// waits for l, those of the library's check only once they are more than a check's.
func countingDial(c *bridgeCounter, l *rateLimiter, dial func(ctx context.Context, network, addr string) (net.Conn, error)) func(ctx context.Context, network, addr string) (net.Conn, error) {
	return func(ctx context.Context, network, addr string) (net.Conn, error) {
		conn, err := dial(ctx, network, addr)
		if err != nil {
			return nil, err
		}
		if ctx.Value(checkKey{}) != nil {
			return &checkConn{heldConn: hold(conn, l), c: c}, nil
		}
		return &countingConn{heldConn: hold(conn, l), c: c}, nil
	}
}

type countingConn struct {
	*heldConn
	c *bridgeCounter
}

func (cc *countingConn) Read(p []byte) (int, error) {
	n, err := cc.Conn.Read(cc.piece(p))
	if n > 0 {
		cc.c.in.Add(int64(n))
		cc.afterRead(n)
	}
	return n, err
}

func (cc *countingConn) Write(p []byte) (int, error) {
	if err := cc.beforeWrite(len(p)); err != nil {
		return 0, err
	}
	n, err := cc.Conn.Write(p)
	if n > 0 {
		cc.c.out.Add(int64(n))
	}
	return n, err
}

// checkConn is a connection taken for the library's check. It keeps its bytes to itself until
// they are more than checkMost; then it was no check, and all of them count, as does the rest,
// which the speed limit holds too.
type checkConn struct {
	*heldConn
	c *bridgeCounter

	mu      sync.Mutex
	in, out int64 // not counted yet
	counts  bool
}

func (cc *checkConn) Read(p []byte) (int, error) {
	n, err := cc.Conn.Read(cc.piece(p))
	if cc.add(int64(n), 0) {
		cc.afterRead(n)
	}
	return n, err
}

func (cc *checkConn) Write(p []byte) (int, error) {
	if cc.isCounted() {
		if err := cc.beforeWrite(len(p)); err != nil {
			return 0, err
		}
	}
	n, err := cc.Conn.Write(p)
	cc.add(0, int64(n))
	return n, err
}

func (cc *checkConn) isCounted() bool {
	cc.mu.Lock()
	defer cc.mu.Unlock()
	return cc.counts
}

// add counts what was moved, and says whether the connection counts by now.
func (cc *checkConn) add(in, out int64) bool {
	cc.mu.Lock()
	defer cc.mu.Unlock()
	cc.in += max(in, 0)
	cc.out += max(out, 0)
	if cc.counts || cc.in+cc.out > checkMost {
		cc.counts = true
		cc.c.in.Add(cc.in)
		cc.c.out.Add(cc.out)
		cc.in, cc.out = 0, 0
	}
	return cc.counts
}

// relayTraffic turns one traffic report into the bytes this PC received and sent.
// toPeopleKB and fromPeopleKB come from the library's report, in KB: InboundBytes is data
// sent to people, OutboundBytes is data they sent. bridgeIn and bridgeOut are the bridge
// connection's bytes over the same period. Bridge data goes out to people, and people's
// data goes out to the bridge, so:
//
//	received = from people + from bridge
//	sent     = to people + to bridge
//
// Each people-side figure is at least the bridge bytes of the same data. Negative values
// count as zero.
func relayTraffic(toPeopleKB, fromPeopleKB, bridgeIn, bridgeOut int64) (in, out int64) {
	toPeople := max(max(toPeopleKB, 0)*1000, max(bridgeIn, 0))
	fromPeople := max(max(fromPeopleKB, 0)*1000, max(bridgeOut, 0))
	return fromPeople + max(bridgeIn, 0), toPeople + max(bridgeOut, 0)
}
