// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"context"
	"net"
	"sync"
	"sync/atomic"

	"github.com/gorilla/websocket"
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
//     through the same function. The NAT and bridge checks the library makes over that
//     dialer are counted too; they are traffic this PC moves.
//   - the people's side as the larger of the library's report and the bridge's bytes the
//     other way round (the same data, copied one to one by the library's copy loop).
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
		websocket.DefaultDialer.NetDialContext = countingDial(&bridgeBytes, (&net.Dialer{}).DialContext)
	})
}

// countingDial wraps dial so that every connection it makes counts its bytes into c.
func countingDial(c *bridgeCounter, dial func(ctx context.Context, network, addr string) (net.Conn, error)) func(ctx context.Context, network, addr string) (net.Conn, error) {
	return func(ctx context.Context, network, addr string) (net.Conn, error) {
		conn, err := dial(ctx, network, addr)
		if err != nil {
			return nil, err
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
