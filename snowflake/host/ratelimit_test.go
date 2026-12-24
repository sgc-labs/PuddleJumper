// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"context"
	"crypto/tls"
	"errors"
	"io"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/gorilla/websocket"
)

// limiterAt is a limiter whose clock the test moves.
func limiterAt(mbit int) (*rateLimiter, *time.Time) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.UTC)
	l := newRateLimiter()
	l.now = func() time.Time { return now }
	l.Set(mbit)
	return l, &now
}

func TestTheCostCoversTheHeaders(t *testing.T) {
	for n, want := range map[int]float64{0: 0, 1: 151, 1200: 1350, 1201: 1501, 2048: 2348} {
		if got := rateCost(n); got != want {
			t.Errorf("%d bytes cost %v, want %v", n, got, want)
		}
	}
}

// Over a long time the line moves at the limit, whatever the pieces: no more than the limit
// and what was saved up, and no less while somebody waits.
func TestTheLineMovesAtTheLimit(t *testing.T) {
	for _, mbit := range []int{1, 10, 100, 1000} {
		l, now := limiterAt(mbit)
		start := *now
		var cost float64
		for i := 0; now.Sub(start) < 5*time.Second; i++ {
			n := []int{40, 1400, 2048, 4096}[i%4]
			cost += rateCost(n)
			if d, _ := l.left(l.take(n)); d > 0 {
				*now = now.Add(d)
			}
		}
		took := now.Sub(start).Seconds()
		rate := float64(mbit) * 1e6 / 8
		burst := max(rate*rateBurstTime.Seconds(), rateBurstLeast)
		if cost > rate*took+burst+1 || cost < rate*took*0.999 {
			t.Errorf("%d Mbit/s: %.0f bytes in %.2f s, want about %.0f", mbit, cost, took, rate*took)
		}
	}
}

// A quiet time saves up no more than the burst.
func TestAQuietTimeSavesLittle(t *testing.T) {
	l, now := limiterAt(1)
	*now = now.Add(24 * time.Hour)
	passed := 0.0
	for {
		if d, _ := l.left(l.take(2048)); d > 0 {
			break
		}
		passed += rateCost(2048)
	}
	if passed > rateBurstLeast {
		t.Errorf("%v bytes passed at once after a day, want at most %d", passed, rateBurstLeast)
	}
}

// A changed limit holds for the pieces already waiting, and no limit lets them all pass.
func TestAChangedLimitReachesThoseWaiting(t *testing.T) {
	l, _ := limiterAt(1)
	place := l.take(1_000_000)
	slow, changed := l.left(place)
	l.Set(10)
	select {
	case <-changed:
	default:
		t.Fatal("those waiting were not told of the change")
	}
	fast, changed := l.left(place)
	if ratio := slow.Seconds() / fast.Seconds(); ratio < 9.9 || ratio > 10.1 {
		t.Errorf("the wait went from %v to %v, want a tenth", slow, fast)
	}
	l.Set(0)
	select {
	case <-changed:
	default:
		t.Fatal("those waiting were not told that the limit is gone")
	}
	if d, _ := l.left(place); d != 0 || l.take(1_000_000) != 0 || l.Mbit() != 0 {
		t.Error("something still waits with no limit")
	}
	l.Set(1) // a new limit starts clean: what passed without one is not owed
	if d, _ := l.left(l.take(1000)); d > 10*time.Millisecond {
		t.Errorf("the first piece under a new limit waits %v", d)
	}
}

// sink is a connection that takes and gives everything at once.
type sink struct{ net.Conn }

func (sink) Read(p []byte) (int, error)       { return len(p), nil }
func (sink) Write(p []byte) (int, error)      { return len(p), nil }
func (sink) Close() error                     { return nil }
func (sink) SetWriteDeadline(time.Time) error { return nil }
func (sink) SetReadDeadline(time.Time) error  { return nil }

func heldSink(l *rateLimiter) *countingConn {
	c := &countingConn{heldConn: hold(sink{}, l), c: &bridgeCounter{}}
	c.setup.Store(rateSetup) // past its greetings
	return c
}

// The first bytes of a connection do not wait behind a long line, but take their place in it.
func TestSettingUpDoesNotWait(t *testing.T) {
	l, _ := limiterAt(1) // the clock stands still: a wait would never end
	l.take(10_000_000)
	c := &countingConn{heldConn: hold(sink{}, l), c: &bridgeCounter{}}
	before := l.taken
	c.SetReadDeadline(time.Now().Add(10 * time.Second)) // so a wait fails the test, not hangs it
	c.SetWriteDeadline(time.Now().Add(10 * time.Second))
	pieces := int(rateSetup / rateCost(1000) / 2)
	for range pieces {
		began := time.Now() // a read that waited gives what it has read, and no error
		if _, err := c.Read(make([]byte, 1000)); err != nil || time.Since(began) > 5*time.Second {
			t.Fatalf("a greeting that came in waited %v (%v)", time.Since(began), err)
		}
		if _, err := c.Write(make([]byte, 1000)); err != nil {
			t.Fatalf("a greeting that went out waited: %v", err)
		}
	}
	if got, want := l.taken-before, float64(2*pieces)*rateCost(1000); got != want {
		t.Errorf("the greetings took %.0f of the budget, want %.0f", got, want)
	}
	c.SetWriteDeadline(time.Now().Add(20 * time.Millisecond))
	if _, err := c.Write(make([]byte, 1200)); !errors.Is(err, os.ErrDeadlineExceeded) {
		t.Errorf("the first piece after them did not wait: %v", err)
	}
}

// A connection that is past its greetings when a limit is set waits from its first piece on:
// otherwise everybody would pass at once, and then wait for all of that.
func TestALimitSetLaterFindsTheGreetingsOver(t *testing.T) {
	l, _ := limiterAt(0)
	c := &countingConn{heldConn: hold(sink{}, l), c: &bridgeCounter{}}
	if _, err := c.Write(make([]byte, rateSetup)); err != nil {
		t.Fatal(err)
	}
	l.Set(1)
	l.take(10_000_000)
	c.SetWriteDeadline(time.Now().Add(20 * time.Millisecond))
	if _, err := c.Write(make([]byte, 1)); !errors.Is(err, os.ErrDeadlineExceeded) {
		t.Errorf("a connection from before the limit did not wait: %v", err)
	}
}

// Closing ends a wait at once, in both directions; a write past its deadline says so.
func TestAWaitEndsWithTheConnection(t *testing.T) {
	l := newRateLimiter()
	l.Set(1)
	l.take(10_000_000) // a line of over a minute
	c := heldSink(l)
	errs := make(chan error, 2)
	go func() { _, err := c.Write(make([]byte, 100)); errs <- err }()
	go func() {
		n, err := c.Read(make([]byte, 100))
		if n != 100 || err != nil {
			t.Errorf("the data that was here was not handed over: %d, %v", n, err)
		}
		errs <- net.ErrClosed
	}()
	time.Sleep(50 * time.Millisecond)
	c.Close()
	c.Close() // twice, as the library may
	for range 2 {
		select {
		case err := <-errs:
			if !errors.Is(err, net.ErrClosed) {
				t.Errorf("the write said %v", err)
			}
		case <-time.After(10 * time.Second):
			t.Fatal("a wait went on after the connection was closed")
		}
	}

	c = heldSink(l)
	c.SetWriteDeadline(time.Now().Add(50 * time.Millisecond))
	if _, err := c.Write(make([]byte, 100)); !errors.Is(err, os.ErrDeadlineExceeded) {
		t.Errorf("a write past its deadline said %v", err)
	}
	if in, out := c.c.take(); in != 0 || out != 0 {
		t.Errorf("what was never moved counted: %d in, %d out", in, out)
	}
}

// Everybody gets a like share, in real time, however large the pieces they ask for: one
// person who wants all of it does not keep the others waiting.
func TestTheLimitIsShared(t *testing.T) {
	l := newRateLimiter()
	l.Set(8) // 1,000,000 bytes a second
	const people = 20
	var got [people]int64
	conns := make([]*countingConn, people)
	var wg sync.WaitGroup
	start := time.Now()
	for i := range conns {
		conns[i] = heldSink(l)
		size := 2048
		if i == 0 {
			size = 64 << 10
		}
		wg.Add(1)
		go func() {
			defer wg.Done()
			for {
				select {
				case <-conns[i].closed:
					return
				default:
				}
				n, _ := conns[i].Read(make([]byte, size))
				got[i] += int64(n)
			}
		}()
	}
	time.Sleep(2 * time.Second)
	for _, c := range conns {
		c.Close()
	}
	took := time.Since(start).Seconds()
	wg.Wait()
	var all int64
	least := got[1]
	for i, n := range got {
		all += n
		if i > 0 {
			least = min(least, n)
		}
	}
	t.Logf("%.0f KB/s of data; the largest asker %d, the least of the others %d", float64(all)/1000/took, got[0], least)
	if got[0] > 3*least {
		t.Errorf("one got %d bytes, another %d", got[0], least)
	}
	// data alone is below the limit; the slack is the burst and the last pieces of each
	if most := 1e6*took + 50_000 + people*ratePiece; float64(all) > most {
		t.Errorf("%d bytes in %.2f s", all, took)
	}
}

// A new person's connection to the relay is made in good time however long the line is.
func TestDialingBesideALongLine(t *testing.T) {
	for _, host := range []string{"127.0.0.1", "::1"} {
		ln, err := net.Listen("tcp", net.JoinHostPort(host, "0"))
		if err != nil {
			t.Logf("no %s here: %v", host, err)
			continue
		}
		srv := httptest.NewUnstartedServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			if ws, err := (&websocket.Upgrader{}).Upgrade(w, r, nil); err == nil {
				ws.Close()
			}
		}))
		srv.Listener.Close()
		srv.Listener = ln
		srv.StartTLS()
		l := newRateLimiter()
		l.Set(1)
		l.take(10_000_000) // a line of over a minute
		dialer := &websocket.Dialer{HandshakeTimeout: 10 * time.Second,
			TLSClientConfig: srv.Client().Transport.(*http.Transport).TLSClientConfig}
		countDialer(dialer, &bridgeCounter{}, l)
		ws, _, err := dialer.Dial("wss"+strings.TrimPrefix(srv.URL, "https")+"/?client_ip=192.0.2.1", nil)
		if err != nil {
			t.Errorf("%s: %v", host, err)
		} else {
			ws.NetConn().(*tls.Conn).NetConn().Close()
		}
		srv.Close()
	}
}

// relayRate moves data through the library's dialer, both ways at once, over ws or wss, and
// returns the bytes of data a second.
func relayRate(t *testing.T, secure bool, network, host string, mbit, people int, d time.Duration) float64 {
	t.Helper()
	ln, err := net.Listen(network, net.JoinHostPort(host, "0"))
	if err != nil {
		t.Skipf("no %s here: %v", network, err)
	}
	send := func(ws *websocket.Conn) {
		for ws.WriteMessage(websocket.BinaryMessage, make([]byte, 1400)) == nil {
		}
	}
	receive := func(ws *websocket.Conn) {
		for {
			_, r, err := ws.NextReader()
			if err != nil {
				return
			}
			io.Copy(io.Discard, r)
		}
	}
	srv := httptest.NewUnstartedServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		ws, err := (&websocket.Upgrader{}).Upgrade(w, r, nil)
		if err != nil {
			return
		}
		defer ws.Close()
		go send(ws)
		receive(ws)
	}))
	srv.Listener.Close()
	srv.Listener = ln
	dialer := &websocket.Dialer{HandshakeTimeout: 45 * time.Second}
	if secure {
		srv.StartTLS()
		dialer.TLSClientConfig = srv.Client().Transport.(*http.Transport).TLSClientConfig
	} else {
		srv.Start()
	}
	defer srv.Close()
	var c bridgeCounter
	l := newRateLimiter()
	l.Set(mbit)
	countDialer(dialer, &c, l)
	url := "ws" + strings.TrimPrefix(srv.URL, "http") + "/?client_ip=192.0.2.1"
	conns := make([]*websocket.Conn, people)
	for i := range conns {
		if conns[i], _, err = dialer.DialContext(context.Background(), url, nil); err != nil {
			t.Fatal(err)
		}
	}
	var wg sync.WaitGroup
	for _, ws := range conns {
		wg.Add(2)
		go func() { defer wg.Done(); send(ws) }()
		go func() { defer wg.Done(); receive(ws) }()
	}
	past := float64(people) * rateCost(rateSetup) / (float64(mbit) * 1e6 / 8) // the greetings' place in the line
	time.Sleep(300*time.Millisecond + time.Duration(past*float64(time.Second)))
	c.take()
	start := time.Now()
	time.Sleep(d)
	in, out := c.take()
	took := time.Since(start).Seconds()
	closing := time.Now()
	for _, ws := range conns {
		ws.Close()
	}
	wg.Wait()
	if n := time.Since(closing); n > 6*time.Second {
		t.Errorf("closing took %v", n)
	}
	return float64(in+out) / took
}

// Real connections, plain and over TLS, IPv4 and IPv6: the data stays under the limit and
// comes near it, with one person and with many.
func TestTheLimitOnRealConnections(t *testing.T) {
	for _, c := range []struct {
		name, network, host string
		secure              bool
		mbit, people        int
	}{
		{"1 Mbit, 10 people, IPv4, TLS", "tcp4", "127.0.0.1", true, 1, 10},
		{"10 Mbit, 1 person, IPv6, TLS", "tcp6", "::1", true, 10, 1},
		{"100 Mbit, 5 people, IPv4", "tcp4", "127.0.0.1", false, 100, 5},
	} {
		t.Run(c.name, func(t *testing.T) {
			got := relayRate(t, c.secure, c.network, c.host, c.mbit, c.people, 3*time.Second)
			limit := float64(c.mbit) * 1e6 / 8
			t.Logf("%.0f bytes of data a second, %.0f%% of the limit", got, 100*got/limit)
			if got > limit*1.05 || got < limit*0.5 {
				t.Errorf("%.0f bytes a second under a limit of %.0f", got, limit)
			}
		})
	}
}

func TestConfigRateMbit(t *testing.T) {
	for text, want := range map[string]int{"": 0, "RateMbit=0\n": 0, "RateMbit=1\r\n": 1, "RateMbit=10000\n": 10000} {
		c, err := ParseConfig([]byte("MetricsPort=9981\n" + text))
		if err != nil || c.RateMbit != want {
			t.Fatalf("%q: %+v, %v", text, c, err)
		}
		// written only when there is a limit, so an older program reads a file without one
		if strings.Contains(c.Format(), "RateMbit") != (want > 0) {
			t.Errorf("%q is written back as %q", text, c.Format())
		}
		if back, err := ParseConfig([]byte(c.Format())); err != nil || back != c {
			t.Errorf("round trip of %q: %+v, %v", text, back, err)
		}
	}
	for _, bad := range []string{"RateMbit=10001\n", "RateMbit=-1\n", "RateMbit=1.5\n", "RateMbit=01\n", "RateMbit=\n",
		"RateMbit=1\nRateMbit=1\n", "ratembit=1\n"} {
		if _, err := ParseConfig([]byte("MetricsPort=9981\n" + bad)); err == nil {
			t.Errorf("accepted %q", bad)
		}
	}
}

// The limit is in force as soon as the host has read it, at its start and later, with no run
// restarted. The status page says what is in force, not what the file asks for.
func TestHostTakesTheLimit(t *testing.T) {
	logTo(t)
	t.Cleanup(func() { bridgeLimit.Set(0) })
	hc, up := testCollector(time.Now())
	metrics := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	inForce := func(want string) {
		t.Helper()
		if _, page := getPage(t, metrics, "GET", "127.0.0.1:9981", "/metrics"); !strings.Contains(page,
			"sgc_snowflake_rate_limit_mbit "+want+"\n") {
			t.Errorf("the page does not say %s", want)
		}
	}
	h, stop := newTestHost(t, t.TempDir())
	conf, err := os.ReadFile(h.confPath)
	if err != nil {
		t.Fatal(err)
	}
	inForce("0")
	for _, c := range []struct{ line, want string }{
		{"RateMbit=20\n", "20"},
		{"RateMbit=5\n", "5"},
		{"RateMbit=lots\n", "5"}, // refused: what was set stays
		{"", "0"},
		{"RateMbit=8\n", "8"},
	} {
		if err := os.WriteFile(h.confPath, append(conf[:len(conf):len(conf)], c.line...), 0o600); err != nil {
			t.Fatal(err)
		}
		h.reload()
		inForce(c.want)
	}
	stop()
	bridgeLimit.Set(0) // as in a new process
	if h, err = NewHost(h.confPath, nil); err != nil {
		t.Fatal(err)
	}
	defer func() { h.srv.Close(); <-h.srvDone; h.logFile.Close() }()
	inForce("8")
}
