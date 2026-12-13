// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"context"
	"net"
	"net/http"
	"net/http/httptest"
	"testing"
	"time"

	"github.com/gorilla/websocket"
	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/event"
)

func TestRelayTrafficCountsBothSides(t *testing.T) {
	for _, c := range []struct {
		name                    string
		toKB, fromKB, bIn, bOut int64
		wantIn, wantOut         int64
	}{
		// 2 KB to the people (from the bridge), 1 KB from them (to the bridge), plus framing
		{"framing", 2, 1, 2100, 1050, 1050 + 2100, 2100 + 1050},
		// the report's whole KB are more than the bridge's bytes: the report counts
		{"report larger", 5, 3, 4000, 2000, 3000 + 4000, 5000 + 2000},
		// a report of 0 KB with bytes under 1 KB on the bridge: the bytes still count
		{"under a KB", 0, 0, 700, 300, 300 + 700, 700 + 300},
		{"nothing", 0, 0, 0, 0, 0, 0},
		{"negatives count as nothing", -1, -1, -5, -5, 0, 0},
	} {
		in, out := relayTraffic(c.toKB, c.fromKB, c.bIn, c.bOut)
		if in != c.wantIn || out != c.wantOut {
			t.Errorf("%s: got in %d out %d, want in %d out %d", c.name, in, out, c.wantIn, c.wantOut)
		}
	}
}

func TestRoundUpKBNeverCountsLessAndCarriesTheRest(t *testing.T) {
	var carry, total, bytes int64
	for _, n := range []int64{1500, 600, 1, 0, 999, 1000, 250, 250, 250, 250, 3} {
		total += roundUpKB(&carry, n)
		bytes += n
		if total*1000 < bytes || total*1000-bytes >= 1000 {
			t.Fatalf("after %d bytes in all the total is %d KB: want at least the bytes and less than 1 KB over", bytes, total)
		}
		if carry > 0 || carry <= -1000 {
			t.Fatalf("carry %d out of range", carry)
		}
	}
	// 1500 then 600: 2 KB for the first (500 early), 1 KB for the second (100 left over)
	carry = 0
	if a, b := roundUpKB(&carry, 1500), roundUpKB(&carry, 600); a != 2 || b != 1 || carry != -900 {
		t.Errorf("1500 then 600: %d KB then %d KB carry %d, want 2, 1 and -900", a, b, carry)
	}
}

func TestLedgerAddBytesCountsKnownBytes(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	l := NewLedger(now, 0, 1)
	l.AddBytes(now, 1500, 400, 1)
	l.AddBytes(now, 600, 400, 0)
	l.AddBytes(now, 0, 400, 0)
	tot, _ := l.Snapshot(now)
	// 2100 bytes in: 3 KB; 1200 bytes out: 2 KB (1 KB, then the carry covers 400, then 1 KB)
	if tot.DayInKB != 3 || tot.DayOutKB != 2 || tot.MonthInKB != 3 || tot.MonthOutKB != 2 || tot.DayConn != 1 {
		t.Errorf("got day %d/%d period %d/%d conns %d, want 3/2 3/2 1", tot.DayInKB, tot.DayOutKB, tot.MonthInKB, tot.MonthOutKB, tot.DayConn)
	}
	// a new day starts the day's count afresh: the carry does not take from it
	next := now.Add(24 * time.Hour)
	l.AddBytes(next, 1, 1, 0)
	tot, _ = l.Snapshot(next)
	if tot.DayInKB != 1 || tot.DayOutKB != 1 || tot.MonthInKB != 4 || tot.MonthOutKB != 3 {
		t.Errorf("next day: day %d/%d period %d/%d, want 1/1 4/3", tot.DayInKB, tot.DayOutKB, tot.MonthInKB, tot.MonthOutKB)
	}
	l.AddBytes(next, -1, 5, 0) // never seen: counts nothing
	if tot2, _ := l.Snapshot(next); tot2 != tot {
		t.Errorf("a negative count changed the totals: %+v", tot2)
	}
}

// The listener counts a report and the bridge's bytes together, both legs, in the ledger.
func TestHostStatsCountBothLegs(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.status.newRun()
	lis := &runListener{h: h, gen: 1}
	h.cur = &proxyRun{gen: 1, lis: lis, stoppable: true}
	bridgeBytes.take()
	bridgeBytes.in.Add(10_500) // from the bridge, sent on to the people (10 KB in the report)
	bridgeBytes.out.Add(4_200) // to the bridge, from the people (4 KB in the report)
	lis.OnNewSnowflakeEvent(event.EventOnProxyStats{ConnectionCount: 1, InboundBytes: 10, OutboundBytes: 4, InboundUnit: "KB", OutboundUnit: "KB"})
	tot, _ := h.ledger.Snapshot(now)
	// received: 4200 from the people + 10500 from the bridge = 14700, 15 KB
	// sent: 10500 to the people + 4200 to the bridge = 14700, 15 KB
	if tot.DayInKB != 15 || tot.DayOutKB != 15 || tot.DayConn != 1 {
		t.Errorf("got in %d KB out %d KB conns %d, want 15, 15 and 1", tot.DayInKB, tot.DayOutKB, tot.DayConn)
	}
	if in, out := bridgeBytes.take(); in != 0 || out != 0 {
		t.Errorf("the report left %d/%d bridge bytes uncounted", in, out)
	}
	// bridge bytes no report takes are counted once no run is left
	// (301 each way: 300 of them were counted early, by rounding the 14700 up to 15 KB)
	bridgeBytes.out.Add(301)
	h.countBridgeLeft(now)
	if tot, _ = h.ledger.Snapshot(now); tot.DayOutKB != 16 || tot.DayInKB != 16 {
		t.Errorf("after the leftover: in %d out %d KB, want 16 and 16", tot.DayInKB, tot.DayOutKB)
	}
}

// The counting dialer sees every byte the connection reads and writes, through gorilla's
// dialer as the library uses it: what the far end received and sent, exactly.
func TestCountingDialCountsAWebSocket(t *testing.T) {
	ln, err := net.Listen("tcp", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	var served bridgeCounter // the far end's bytes, to compare
	srv := httptest.NewUnstartedServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		ws, err := (&websocket.Upgrader{}).Upgrade(w, r, nil)
		if err != nil {
			return
		}
		defer ws.Close()
		if _, msg, err := ws.ReadMessage(); err == nil {
			ws.WriteMessage(websocket.BinaryMessage, append(msg, msg...))
		}
		ws.ReadMessage() // until the client closes
	}))
	srv.Listener = &countingListener{Listener: ln, c: &served}
	srv.Start()
	defer srv.Close()

	var counted bridgeCounter
	d := websocket.Dialer{NetDialContext: countingDial(&counted, (&net.Dialer{}).DialContext)}
	ws, _, err := d.DialContext(context.Background(), "ws://"+ln.Addr().String()+"/", nil)
	if err != nil {
		t.Fatal(err)
	}
	if err := ws.WriteMessage(websocket.BinaryMessage, make([]byte, 5000)); err != nil {
		t.Fatal(err)
	}
	if _, msg, err := ws.ReadMessage(); err != nil || len(msg) != 10000 {
		t.Fatalf("read %d bytes, %v", len(msg), err)
	}
	ws.Close()
	srv.Close() // waits for the handler, so the far end's count is final
	in, out := counted.take()
	sIn, sOut := served.take()
	if in < 10000 || out < 5000 {
		t.Errorf("counted in %d out %d, want at least the 10000 and 5000 bytes of data", in, out)
	}
	if in != sOut || out != sIn {
		t.Errorf("the dialer counted in %d out %d; the far end sent %d and received %d", in, out, sOut, sIn)
	}
}

type countingListener struct {
	net.Listener
	c *bridgeCounter
}

func (l *countingListener) Accept() (net.Conn, error) {
	conn, err := l.Listener.Accept()
	if err != nil {
		return nil, err
	}
	return &countingConn{Conn: conn, c: l.c}, nil
}
