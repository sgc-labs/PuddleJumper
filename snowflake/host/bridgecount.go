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

// What the PC moves for one person: everything they send comes in over WebRTC and goes out
// again to the Tor bridge over a WebSocket, and everything the bridge sends back comes in
// over the WebSocket and goes out again over WebRTC. The library's traffic report counts
// only the WebRTC side, and only the data inside it, in whole KB rounded down (proxy/lib,
// v2.15.4: bytesSyncLogger, formatTraffic). So the data cap counts both sides:
//
//   - the bridge side exactly, as the bytes that pass through the TCP connection the
//     library opens to the bridge (TLS and WebSocket framing included). The library dials it
//     with websocket.DefaultDialer (snowflake.go, connectToRelay), whose NetDialContext the
//     host sets once, before any run, to a dialer that counts what each connection reads
//     and writes. A proxy from the environment still applies: gorilla dials the proxy
//     through the same function.
//   - the people's side as the larger of the library's report and the bridge's bytes the
//     other way round (the same data, copied one to one by the library's copy loop).
//
// The library also opens that connection with nobody there: its check that the bridge can be
// reached (checkBridgeReachability), before each run's first poll, every 24 hours and after a
// failure. It sets up TLS and a WebSocket and closes, about 7 KB that carried nothing for
// anyone, so it is not counted (PJ#211): a new PC said "14 KB data used" beside 0 connections,
// the check's bytes counted for both sides. noteCheck tells it from a person's connection by the
// address asked for, and checkConn counts it after all if it carries more than a check does, so
// a mistake can only leave out checkMost bytes, never a person's use of the data cap.
//
// The counts are taken at each traffic report (relayTraffic), and also when no run is
// left and when the host stops, so nothing is left uncounted.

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

// countBridgeTraffic makes the library's WebSocket dialer count what it moves. It is called
// once, before any run starts (NewHost).
func countBridgeTraffic() {
	countBridgeOnce.Do(func() {
		countDialer(websocket.DefaultDialer, &bridgeBytes)
	})
}

// countDialer makes d count what its connections move into c, the library's checks left out.
func countDialer(d *websocket.Dialer, c *bridgeCounter) {
	d.Proxy = noteCheck(d.Proxy)
	d.NetDialContext = countingDial(c, (&net.Dialer{}).DialContext)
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

// noteCheck wraps a dialer's Proxy function, the one place that sees the address the library
// asked for, and marks the dials of its check. The library adds the person's address to the
// bridge's as client_ip (connectToRelay), and the check has none. A person whose address WebRTC
// did not give has none either: checkConn is what keeps their data counted.
//
// gorilla hands what Proxy returns to golang.org/x/net/proxy, which looks its scheme up among
// those registered with it. A check that goes through a real proxy is not marked, so it counts.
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

// countingDial wraps dial so that every connection it makes counts its bytes into c, those
// of the library's check only once they are more than a check's.
func countingDial(c *bridgeCounter, dial func(ctx context.Context, network, addr string) (net.Conn, error)) func(ctx context.Context, network, addr string) (net.Conn, error) {
	return func(ctx context.Context, network, addr string) (net.Conn, error) {
		conn, err := dial(ctx, network, addr)
		if err != nil {
			return nil, err
		}
		if ctx.Value(checkKey{}) != nil {
			return &checkConn{Conn: conn, c: c}, nil
		}
		return &countingConn{Conn: conn, c: c}, nil
	}
}

type countingConn struct {
	net.Conn
	c *bridgeCounter
}

func (cc *countingConn) Read(p []byte) (int, error) {
	n, err := cc.Conn.Read(p)
	if n > 0 {
		cc.c.in.Add(int64(n))
	}
	return n, err
}

func (cc *countingConn) Write(p []byte) (int, error) {
	n, err := cc.Conn.Write(p)
	if n > 0 {
		cc.c.out.Add(int64(n))
	}
	return n, err
}

// checkConn is a connection taken for the library's check. It keeps its bytes to itself until
// they are more than checkMost; then it was no check, and all of them count, as does the rest.
type checkConn struct {
	net.Conn
	c *bridgeCounter

	mu      sync.Mutex
	in, out int64 // not counted yet
	counts  bool
}

func (cc *checkConn) Read(p []byte) (int, error) {
	n, err := cc.Conn.Read(p)
	cc.add(int64(n), 0)
	return n, err
}

func (cc *checkConn) Write(p []byte) (int, error) {
	n, err := cc.Conn.Write(p)
	cc.add(0, int64(n))
	return n, err
}

func (cc *checkConn) add(in, out int64) {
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
}

// relayTraffic turns one traffic report into what this PC received and sent, in bytes.
// toPeopleKB and fromPeopleKB are the library's report (its InboundBytes, the data sent to
// the people, and OutboundBytes, the data they sent, in KB); bridgeIn and bridgeOut are the
// bridge connection's bytes over the same time. What came from the bridge went out to the
// people, and what the people sent went out to the bridge, so:
//
//	received = what the people sent + what came from the bridge
//	sent     = what went to the people + what went to the bridge
//
// with the people's side never counted as less than the bridge's bytes of the same data.
// A negative value (never seen) counts as nothing.
func relayTraffic(toPeopleKB, fromPeopleKB, bridgeIn, bridgeOut int64) (in, out int64) {
	toPeople := max(max(toPeopleKB, 0)*1000, max(bridgeIn, 0))
	fromPeople := max(max(fromPeopleKB, 0)*1000, max(bridgeOut, 0))
	return fromPeople + max(bridgeIn, 0), toPeople + max(bridgeOut, 0)
}
