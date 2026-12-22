// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"net"
	"os"
	"sync"
	"sync/atomic"
	"time"
)

// The speed limit holds back what the PC relays for people, on the connections the library
// dials to the bridge (bridgecount.go). All it relays passes there, in both directions, and
// goes out of the PC once: to the bridge, or on to the person. So one budget for both
// directions limits what the PC sends. See docs/snowflake-host-design-notes.md, "Speed limit".

const (
	// ratePiece is the most a held connection reads at once, so nobody waits long behind
	// another person's piece. The library writes pieces of about 2 KB.
	ratePiece = 4 << 10

	// ratePacket and rateHeaders are the allowance for what the network adds: each packet to
	// a person carries at most ratePacket bytes of data, and up to 113 bytes of headers over
	// IPv6 (IP 40, UDP 8, DTLS 37, SCTP 28; over IPv4 20 fewer). The rest is for the receipts.
	ratePacket  = 1200
	rateHeaders = 150

	// rateBurstTime and rateBurstLeast are how much unused budget is kept. It covers a timer
	// that fires late, so a high limit is reached.
	rateBurstTime  = 50 * time.Millisecond
	rateBurstLeast = 16 << 10

	// rateSetup is how much of a new connection never waits, both directions together: the TLS
	// and WebSocket greetings are several turns one after the other, and behind a long line they
	// would take longer than a person's Snowflake waits. It takes its place in the line all the
	// same, so the limit holds: the others wait for it. Headers count (rateCost).
	rateSetup = 16 << 10
)

// rateCost is what n relayed bytes take from the budget.
func rateCost(n int) float64 {
	return float64(n + (n+ratePacket-1)/ratePacket*rateHeaders)
}

// rateLimiter shares one budget among everybody, first come, first served. Every piece takes
// the next place in a line measured in bytes, and may pass once the line has moved that far.
// A connection has at most one piece waiting in each direction, so everybody gets a turn.
type rateLimiter struct {
	now func() time.Time

	mu      sync.Mutex
	mbit    int           // the limit in Mbit/s; 0 = none
	taken   float64       // the end of the line: the cost of every piece so far
	passed  float64       // how far the line had moved at the time at
	at      time.Time     //
	changed chan struct{} // closed when the limit changes, so those waiting look again
}

func newRateLimiter() *rateLimiter {
	return &rateLimiter{now: time.Now, changed: make(chan struct{})}
}

// bridgeLimit is the process's one limiter, as bridgeBytes is its one counter.
var bridgeLimit = newRateLimiter()

// bytesPerSecond is the budget. Speeds are in units of 1,000,000 bits.
func (l *rateLimiter) bytesPerSecond() float64 { return float64(l.mbit) * 1e6 / 8 }

// move brings passed up to now. The caller holds mu.
func (l *rateLimiter) move() {
	now := l.now()
	rate := l.bytesPerSecond()
	if d := now.Sub(l.at); d > 0 {
		l.passed += rate * d.Seconds()
	}
	l.at = now
	l.passed = min(l.passed, l.taken+max(rate*rateBurstTime.Seconds(), rateBurstLeast))
}

// Set changes the limit, for the pieces already waiting too. 0 lets everything pass.
func (l *rateLimiter) Set(mbit int) {
	l.mu.Lock()
	defer l.mu.Unlock()
	if mbit == l.mbit {
		return
	}
	l.move() // at the old rate
	if l.mbit == 0 || mbit == 0 {
		l.passed = l.taken // nobody waits for what went before
	}
	l.mbit = mbit
	close(l.changed)
	l.changed = make(chan struct{})
}

// Mbit is the limit in force, 0 for none.
func (l *rateLimiter) Mbit() int {
	l.mu.Lock()
	defer l.mu.Unlock()
	return l.mbit
}

// take puts n bytes in the line and returns their place. No place (0) means they may pass.
func (l *rateLimiter) take(n int) float64 {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.mbit == 0 || n <= 0 {
		return 0
	}
	l.move()
	l.taken += rateCost(n)
	return l.taken
}

// left is how long until the line reaches place, and the channel that says to ask again.
func (l *rateLimiter) left(place float64) (time.Duration, <-chan struct{}) {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.mbit == 0 {
		return 0, nil
	}
	l.move()
	if place <= l.passed {
		return 0, nil
	}
	return time.Duration((place-l.passed)/l.bytesPerSecond()*float64(time.Second)) + 1, l.changed
}

// heldConn is a connection whose data waits for its turn. A wait ends early when the
// connection closes or its deadline passes. The WebSocket and TLS layers write a goodbye before
// they close, which waits like any data, for 1 s and 5 s at most.
type heldConn struct {
	net.Conn
	limit *rateLimiter

	closing         sync.Once
	closed          chan struct{}
	readBy, writeBy atomic.Pointer[time.Time] // the deadlines, nil or zero for none
	setup           atomic.Int64              // how much of rateSetup is used
}

func hold(c net.Conn, l *rateLimiter) *heldConn {
	return &heldConn{Conn: c, limit: l, closed: make(chan struct{})}
}

func (c *heldConn) Close() error {
	c.closing.Do(func() { close(c.closed) })
	return c.Conn.Close()
}

func (c *heldConn) SetDeadline(t time.Time) error {
	c.readBy.Store(&t)
	c.writeBy.Store(&t)
	return c.Conn.SetDeadline(t)
}

func (c *heldConn) SetReadDeadline(t time.Time) error {
	c.readBy.Store(&t)
	return c.Conn.SetReadDeadline(t)
}

func (c *heldConn) SetWriteDeadline(t time.Time) error {
	c.writeBy.Store(&t)
	return c.Conn.SetWriteDeadline(t)
}

// wait takes a place for n bytes and waits for it. A deadline set while it waits holds from
// the next wait on: only the TLS and WebSocket layers set one, before they read or write. A wait
// that ends early keeps its place: the others wait once for a piece that never went.
func (c *heldConn) wait(n int, by *time.Time) error {
	place := c.limit.take(n)
	// counted without a limit too: one that is set later must not let everybody pass at once
	early := c.setup.Load() < rateSetup && c.setup.Add(int64(rateCost(n))) <= rateSetup
	if place == 0 || early {
		return nil
	}
	for {
		d, changed := c.limit.left(place)
		if d <= 0 {
			return nil
		}
		late := false
		if by != nil && !by.IsZero() {
			if most := time.Until(*by); most < d {
				d, late = max(most, 0), true
			}
		}
		t := time.NewTimer(d)
		select {
		case <-t.C:
			if late {
				return os.ErrDeadlineExceeded
			}
		case <-changed:
			t.Stop()
		case <-c.closed:
			t.Stop()
			return net.ErrClosed
		}
	}
}

// piece is the part of p to read at once.
func (c *heldConn) piece(p []byte) []byte {
	if len(p) > ratePiece && c.limit.Mbit() != 0 {
		return p[:ratePiece]
	}
	return p
}

// afterRead holds back n bytes that were read. They are here already, so they are handed over
// even when the wait ends early; the next read says what is wrong.
func (c *heldConn) afterRead(n int) { _ = c.wait(n, c.readBy.Load()) }

// beforeWrite holds back n bytes that are to be written.
func (c *heldConn) beforeWrite(n int) error { return c.wait(n, c.writeBy.Load()) }
