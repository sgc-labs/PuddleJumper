// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

// The [verify] measurements of the design (probes\snowflake-build\DESIGN.md section 3.1), run on
// this PC only. Every endpoint the proxy uses is on 127.0.0.1: a fake broker (which also
// answers the NAT probe, with an error), a fake relay (a WebSocket echo server) and STUN at
// 127.0.0.1:9, where nothing listens. The test's own WebRTC client runs in this process
// with no STUN server, so its packets go only to this PC's own addresses. Nothing is sent
// to any other host.
//
// They take several minutes, so they run only when asked:
//
//	set CHAPPAAI_SNOWFLAKE_VERIFY=1
//	go test -run Verify -v -timeout 60m .
//
// CHAPPAAI_SNOWFLAKE_CYCLES sets the number of measured stop/start cycles (default 100).

import (
	"context"
	"fmt"
	"io"
	"log"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"runtime"
	"runtime/pprof"
	"strconv"
	"strings"
	"sync"
	"testing"
	"time"
	"unsafe"

	"github.com/pion/ice/v4"
	"github.com/pion/webrtc/v4"
	"golang.org/x/sys/windows"

	"sgc-snowflake/internal/testnet"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/event"
	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/util"
	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

const verifyEnv = "CHAPPAAI_SNOWFLAKE_VERIFY"

func needVerify(t *testing.T) {
	t.Helper()
	if os.Getenv(verifyEnv) != "1" {
		t.Skip("set " + verifyEnv + "=1 to run the [verify] measurements (local only, several minutes)")
	}
}

// ---- the fake broker and relay (internal/testnet) ----

type fakeBroker struct {
	*testnet.Broker
	probeErr bool   // the NAT probe answers 503 instead of being a closed port
	probeURL string // another NAT probe, when a test brings its own
	stunURL  string // another STUN server, likewise
}

func newFakeBroker(t *testing.T) *fakeBroker {
	b, err := testnet.NewBroker()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(b.Down)
	return &fakeBroker{Broker: b}
}

// probe is the NAT probe URL: a closed port, as when the real probe cannot be reached.
// With probeErr, a probe that answers 503 (see TestVerifyHTTPErrorConnections).
func (b *fakeBroker) probe() string {
	if b.probeURL != "" {
		return b.probeURL
	}
	if b.probeErr {
		return b.URL() + "probe"
	}
	return "http://127.0.0.1:9/probe"
}

// stun is the STUN server: a closed port, unless the test brings one.
func (b *fakeBroker) stun() string {
	if b.stunURL != "" {
		return b.stunURL
	}
	return "stun:127.0.0.1:9"
}

func newFakeRelay(t *testing.T) *testnet.Relay {
	r, err := testnet.NewRelay()
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(r.Down)
	return r
}

// ---- a WebRTC client in this process ----

type testClient struct {
	pc     *webrtc.PeerConnection
	dc     *webrtc.DataChannel
	sock   *net.UDPConn
	opened chan struct{}
	closed chan struct{}
	echoes chan []byte
}

// connectClient hands the broker an offer, applies the proxy's answer and waits for the
// data channel to open. All its ICE traffic uses one UDP socket, so closing that socket
// makes the client vanish without a word, as a client whose network drops.
func connectClient(t *testing.T, b *fakeBroker) *testClient {
	t.Helper()
	sock, err := net.ListenUDP("udp4", &net.UDPAddr{IP: net.IPv4zero})
	if err != nil {
		t.Fatal(err)
	}
	se := webrtc.SettingEngine{}
	se.SetICEMulticastDNSMode(ice.MulticastDNSModeDisabled)
	se.SetNetworkTypes([]webrtc.NetworkType{webrtc.NetworkTypeUDP4})
	se.SetICEUDPMux(webrtc.NewICEUDPMux(nil, sock))
	pc, err := webrtc.NewAPI(webrtc.WithSettingEngine(se)).NewPeerConnection(webrtc.Configuration{})
	if err != nil {
		t.Fatal(err)
	}
	dc, err := pc.CreateDataChannel("snowflake", nil)
	if err != nil {
		t.Fatal(err)
	}
	c := &testClient{pc: pc, dc: dc, sock: sock, opened: make(chan struct{}), closed: make(chan struct{}), echoes: make(chan []byte, 64)}
	var once sync.Once
	dc.OnOpen(func() { close(c.opened) })
	dc.OnClose(func() { once.Do(func() { close(c.closed) }) })
	dc.OnMessage(func(m webrtc.DataChannelMessage) {
		select {
		case c.echoes <- m.Data:
		default:
		}
	})
	offer, err := pc.CreateOffer(nil)
	if err != nil {
		t.Fatal(err)
	}
	gathered := webrtc.GatheringCompletePromise(pc)
	if err := pc.SetLocalDescription(offer); err != nil {
		t.Fatal(err)
	}
	select {
	case <-gathered:
	case <-time.After(15 * time.Second):
		t.Fatal("client: ICE gathering did not finish")
	}
	s, err := util.SerializeSessionDescription(pc.LocalDescription())
	if err != nil {
		t.Fatal(err)
	}
	ctx, cancel := context.WithTimeout(context.Background(), 60*time.Second)
	defer cancel()
	ans, err := b.Offer(ctx, s)
	if err != nil {
		t.Fatalf("client: %v", err)
	}
	desc, err := util.DeserializeSessionDescription(ans)
	if err != nil {
		t.Fatal(err)
	}
	if err := pc.SetRemoteDescription(*desc); err != nil {
		t.Fatal(err)
	}
	select {
	case <-c.opened:
	case <-time.After(40 * time.Second):
		t.Fatal("client: the data channel did not open")
	}
	return c
}

// echo sends bytes through the proxy to the relay and waits for them to come back.
func (c *testClient) echo(t *testing.T, n int) {
	t.Helper()
	msg := []byte(strings.Repeat("m", n))
	if err := c.dc.Send(msg); err != nil {
		t.Fatal(err)
	}
	got := 0
	deadline := time.After(15 * time.Second)
	for got < n {
		select {
		case d := <-c.echoes:
			got += len(d)
		case <-deadline:
			t.Fatalf("client: %d of %d bytes came back through the relay", got, n)
		}
	}
}

// ---- recording the library's raw client events ----

type clientEvent struct {
	gen       int
	connected bool
	at        time.Time
}

type eventLog struct {
	mu sync.Mutex
	ev []clientEvent
}

func (l *eventLog) add(gen int, connected bool) {
	l.mu.Lock()
	l.ev = append(l.ev, clientEvent{gen, connected, time.Now()})
	l.mu.Unlock()
}

// counts returns the connects and closes seen for a run (gen 0: all runs).
func (l *eventLog) counts(gen int) (connected, over int) {
	l.mu.Lock()
	defer l.mu.Unlock()
	for _, e := range l.ev {
		if gen != 0 && e.gen != gen {
			continue
		}
		if e.connected {
			connected++
		} else {
			over++
		}
	}
	return
}

func waitFor(t *testing.T, what string, limit time.Duration, cond func() bool) time.Duration {
	t.Helper()
	start := time.Now()
	for !cond() {
		if time.Since(start) > limit {
			t.Fatalf("%s: not within %v", what, limit)
		}
		time.Sleep(50 * time.Millisecond)
	}
	return time.Since(start)
}

// ---- a host in this process, with test endpoints ----

func freePort(t *testing.T) int {
	t.Helper()
	ln, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	defer ln.Close()
	return ln.Addr().(*net.TCPAddr).Port
}

type testHostRun struct {
	h      *Host
	dir    string
	port   int
	events *eventLog
	exits  chan int
	done   chan struct{} // closed when Run returns
	code   int           // Run's exit code, once done is closed
}

func startTestHost(t *testing.T, b *fakeBroker, r *testnet.Relay, capacity int, tune func(*Host)) *testHostRun {
	t.Helper()
	dir := t.TempDir()
	port := freePort(t)
	conf := fmt.Sprintf("Capacity=%d\nMetricsPort=%d\nTestRun=1\nBroker=%s\nRelay=%s\nStun=%s\nNatProbe=%s\n",
		capacity, port, b.URL(), r.URL(), b.stun(), b.probe())
	path := filepath.Join(dir, "snowflake.conf")
	if err := os.WriteFile(path, []byte(conf), 0o600); err != nil {
		t.Fatal(err)
	}
	h, err := NewHost(path, nil)
	if err != nil {
		t.Fatal(err)
	}
	tr := &testHostRun{h: h, dir: dir, port: port, events: &eventLog{}, exits: make(chan int, 64), done: make(chan struct{})}
	h.pollInterval, h.gap, h.tickEvery = time.Second, 2*time.Second, 250*time.Millisecond
	h.onClientEvent = tr.events.add
	h.onRunExit = func(gen int, err error) { tr.exits <- gen }
	if tune != nil {
		tune(h)
	}
	go func() { tr.code = h.Run(); close(tr.done) }()
	t.Cleanup(func() {
		select {
		case <-tr.done:
			return
		default:
		}
		h.Control("stop")
		select {
		case <-tr.done:
		case <-time.After(30 * time.Second):
			t.Error("the host did not stop")
		}
	})
	return tr
}

func (tr *testHostRun) page(t *testing.T) string {
	t.Helper()
	resp, err := getStatus(http.DefaultClient, tr.port, filepath.Join(tr.dir, "snowflake.conf"))
	if err != nil {
		t.Fatal(err)
	}
	defer resp.Body.Close()
	body, _ := io.ReadAll(resp.Body)
	return string(body)
}

func (tr *testHostRun) gauge(t *testing.T, name string) float64 {
	t.Helper()
	v, ok := seriesValue(tr.page(t), name)
	if !ok {
		t.Fatalf("%s not on the page", name)
	}
	return v
}

func (tr *testHostRun) state(t *testing.T) string {
	t.Helper()
	for _, line := range strings.Split(tr.page(t), "\n") {
		if s, ok := strings.CutPrefix(line, `sgc_snowflake_state{state="`); ok {
			return s[:strings.Index(s, `"`)]
		}
	}
	return ""
}

// ---- [verify] 2: each client connection is counted open and closed exactly once ----

func TestVerifyClientCounting(t *testing.T) {
	needVerify(t)
	b, r := newFakeBroker(t), newFakeRelay(t)
	tr := startTestHost(t, b, r, 10, nil)
	ev := tr.events
	waitFor(t, "the host running", 60*time.Second, func() bool { return tr.state(t) == StateRunning })

	expect := func(step string, gen, wantConn, wantOver int) {
		t.Helper()
		c, o := ev.counts(gen)
		if c != wantConn || o != wantOver {
			t.Errorf("%s: run %d saw %d connects and %d closes, want %d and %d", step, gen, c, o, wantConn, wantOver)
		}
	}

	// a: the client closes its side normally
	c1 := connectClient(t, b)
	waitFor(t, "a: connect event", 10*time.Second, func() bool { n, _ := ev.counts(1); return n == 1 })
	c1.echo(t, 5000)
	if g := tr.gauge(t, "sgc_snowflake_clients"); g != 1 {
		t.Errorf("a: people now %v while connected, want 1", g)
	}
	t0 := time.Now()
	c1.pc.Close()
	waitFor(t, "a: close event after the client closed", 60*time.Second, func() bool { _, n := ev.counts(1); return n == 1 })
	t.Logf("a. client closed normally: close event after %v", time.Since(t0).Round(time.Millisecond))
	expect("a", 1, 1, 1)
	if g := tr.gauge(t, "sgc_snowflake_clients"); g != 0 {
		t.Errorf("a: people now %v after the close, want 0", g)
	}

	// b: the client vanishes without a word (its network drops)
	c2 := connectClient(t, b)
	waitFor(t, "b: connect event", 10*time.Second, func() bool { n, _ := ev.counts(1); return n == 2 })
	c2.echo(t, 3000)
	t0 = time.Now()
	c2.sock.Close()
	waitFor(t, "b: close event after the client vanished", 120*time.Second, func() bool { _, n := ev.counts(1); return n == 2 })
	t.Logf("b. client vanished (socket closed, nothing sent): close event after %v", time.Since(t0).Round(time.Millisecond))
	expect("b", 1, 2, 2)
	c2.pc.Close()

	// c: two clients connected when the proxy stops (a pause)
	c3 := connectClient(t, b)
	c4 := connectClient(t, b)
	waitFor(t, "c: connect events", 10*time.Second, func() bool { n, _ := ev.counts(1); return n == 4 })
	c3.echo(t, 1000)
	c4.echo(t, 1000)
	if g := tr.gauge(t, "sgc_snowflake_clients"); g != 2 {
		t.Errorf("c: people now %v with two connected, want 2", g)
	}
	t0 = time.Now()
	tr.h.Control("pause")
	waitFor(t, "c: close events after the stop", 60*time.Second, func() bool { _, n := ev.counts(1); return n == 4 })
	t.Logf("c. proxy stopped with 2 clients connected: both close events within %v", time.Since(t0).Round(time.Millisecond))
	select {
	case g := <-tr.exits:
		t.Logf("c. run %d's Start returned %v after Stop", g, time.Since(t0).Round(time.Millisecond))
	case <-time.After(30 * time.Second):
		t.Error("c: Start did not return after Stop")
	}
	for _, c := range []*testClient{c3, c4} {
		select {
		case <-c.closed:
		case <-time.After(30 * time.Second):
			t.Error("c: a client's data channel did not close after the proxy stopped")
		}
	}
	if s := tr.state(t); s != StatePausedUser {
		t.Errorf("c: state %q, want paused_user", s)
	}
	if g := tr.gauge(t, "sgc_snowflake_clients"); g != 0 {
		t.Errorf("c: people now %v while paused", g)
	}
	expect("c", 1, 4, 4)
	c3.pc.Close()
	c4.pc.Close()

	// d: resume; the next run counts from zero
	tr.h.Control("continue")
	waitFor(t, "d: running again", 60*time.Second, func() bool { return tr.state(t) == StateRunning })
	c5 := connectClient(t, b)
	c5.echo(t, 2000)
	c5.pc.Close()
	waitFor(t, "d: close event in run 2", 60*time.Second, func() bool { _, n := ev.counts(2); return n == 1 })
	expect("d", 2, 1, 1)

	// nothing more arrives: no late second close for any connection (the library's
	// inactivity timeout is 30 s, so wait past it)
	time.Sleep(40 * time.Second)
	expect("final", 1, 4, 4)
	expect("final", 2, 1, 1)
	if g := tr.gauge(t, "sgc_snowflake_clients"); g != 0 {
		t.Errorf("final: people now %v", g)
	}
	page := tr.page(t)
	for _, name := range []string{"sgc_snowflake_day_connections", "sgc_snowflake_month_kb", "tor_snowflake_proxy_connections_total", "sgc_snowflake_proxy_starts", "sgc_snowflake_bridge_ok", "sgc_snowflake_broker_ok"} {
		for _, line := range strings.Split(page, "\n") {
			if strings.HasPrefix(line, name) {
				t.Logf("page: %s", line)
			}
		}
	}
	t.Logf("relay: %d WebSocket connections (bridge checks and clients), %d bytes echoed", r.Conns.Load(), r.Bytes.Load())

	// the host's own log from this run keeps no addresses
	logText, err := os.ReadFile(filepath.Join(tr.dir, "data", "snowflake.log"))
	if err != nil {
		t.Fatal(err)
	}
	for _, line := range strings.Split(string(logText), "\n") {
		if m := addressLike.FindString(logTimestamp.ReplaceAllString(line, "")); m != "" {
			t.Errorf("an address in the host's log (%q): %s", m, line)
		}
	}
	t.Logf("host log: %d bytes, %d lines, no addresses", len(logText), strings.Count(string(logText), "\n"))
}

// ---- [verify] 2b: a larger limit drops nobody; a smaller one restarts at once (issue sgc-labs/PuddleJumper#51) ----

// hostCandidate finds the addresses an answer offers.
var hostCandidate = regexp.MustCompile(`candidate:[^ ]+ [0-9]+ [a-zA-Z]+ [0-9]+ ([^ ]+) [0-9]+ typ `)

// People whose only address is an IPv6 one, and people whose only address is an IPv4 one, connect
// through the same program, and what they send comes back. On a PC with a public IPv6 address the
// program offers that too (the library leaves out private ones only); the person's guard then
// refuses to send to it, and that is the only thing it may have to refuse.
func TestVerifyPeopleOverBothFamilies(t *testing.T) {
	needVerify(t)
	b, r := newFakeBroker(t), newFakeRelay(t)
	st, err := testnet.NewStun()
	if err != nil {
		t.Fatal(err)
	}
	defer st.Close()
	b.stunURL = st.URL()
	tr := startTestHost(t, b, r, 10, nil)
	own := map[string]bool{}
	addrs, err := net.InterfaceAddrs()
	if err != nil {
		t.Fatal(err)
	}
	for _, a := range addrs {
		if n, ok := a.(*net.IPNet); ok {
			own[n.IP.String()] = true
		}
	}
	public := 0
	var g testnet.Guard
	ctx, cancel := context.WithTimeout(context.Background(), 60*time.Second)
	defer cancel()
	for i, ip := range []string{"198.51.100.7", "2001:db8::7"} {
		c, offer, err := testnet.NewClient(&g, ip)
		if err != nil {
			t.Fatal(err)
		}
		defer c.Close()
		ans, err := b.Offer(ctx, offer)
		if err != nil {
			t.Fatalf("%s: %v", ip, err)
		}
		offered := hostCandidate.FindAllStringSubmatch(ans, -1)
		if len(offered) == 0 {
			t.Errorf("%s: no address found in the answer", ip)
		}
		for _, m := range offered {
			a := net.ParseIP(m[1])
			if a != nil && a.IsLoopback() {
				continue
			}
			public++
			if a == nil || !own[a.String()] {
				t.Errorf("%s: the answer offers an address that is not this PC's", ip)
			}
		}
		if err := c.Accept(ctx, ans); err != nil {
			t.Fatalf("%s: %v", ip, err)
		}
		if err := c.Send([]byte("hello")); err != nil {
			t.Fatalf("%s: %v", ip, err)
		}
		waitFor(t, ip+": an echo", 10*time.Second, func() bool { return c.Received.Load() > 0 })
		waitFor(t, ip+": counted", 10*time.Second, func() bool { n, _ := tr.events.counts(1); return n == i+1 })
	}
	t.Logf("%d of this PC's own public addresses offered, %d packets to them refused", public, g.Refused.Load())
	if g.Refused.Load() != 0 && public == 0 || g.Ignored.Load() != 0 {
		t.Errorf("packets off loopback: %d refused with no such address offered, or %d ignored", g.Refused.Load(), g.Ignored.Load())
	}
}

func TestVerifyPeopleLimitChange(t *testing.T) {
	needVerify(t)
	b, r := newFakeBroker(t), newFakeRelay(t)
	tr := startTestHost(t, b, r, 1, nil)
	waitFor(t, "the host running", 60*time.Second, func() bool { return tr.state(t) == StateRunning })
	path := filepath.Join(tr.dir, "snowflake.conf")
	setLimit := func(from, to int) {
		t.Helper()
		conf, err := os.ReadFile(path)
		if err != nil {
			t.Fatal(err)
		}
		next := strings.Replace(string(conf), fmt.Sprintf("Capacity=%d\n", from), fmt.Sprintf("Capacity=%d\n", to), 1)
		if next == string(conf) {
			t.Fatalf("no Capacity=%d in the settings file", from)
		}
		if err := os.WriteFile(path, []byte(next), 0o600); err != nil {
			t.Fatal(err)
		}
		tr.h.Control("reload")
	}

	// one person on a run limited to one; the limit goes up to 5
	c1 := connectClient(t, b)
	c1.echo(t, 2000)
	setLimit(1, 5)
	time.Sleep(3 * time.Second) // twelve ticks of 250 ms: every pass of the loop looks again
	select {
	case <-c1.closed:
		t.Fatal("raising the limit disconnected the person connected")
	default:
	}
	c1.echo(t, 2000)
	if g := tr.gauge(t, "sgc_snowflake_proxy_starts"); g != 1 {
		t.Fatalf("the proxy started %v times after a raise with someone connected, want 1", g)
	}
	if g := tr.gauge(t, "sgc_snowflake_clients"); g != 1 {
		t.Errorf("people now %v after the raise, want 1", g)
	}

	// they leave: the run restarts with the larger limit, and two people can then connect at once
	c1.pc.Close()
	select {
	case g := <-tr.exits:
		t.Logf("run %d ended once nobody was connected", g)
	case <-time.After(90 * time.Second):
		t.Fatal("the run did not restart once nobody was connected")
	}
	waitFor(t, "running again with the larger limit", 60*time.Second, func() bool { return tr.state(t) == StateRunning })
	if g := tr.gauge(t, "sgc_snowflake_proxy_starts"); g != 2 {
		t.Fatalf("starts %v, want 2", g)
	}
	c2 := connectClient(t, b)
	c3 := connectClient(t, b) // a run limited to one would not take a second person
	c2.echo(t, 1000)
	c3.echo(t, 1000)
	if g := tr.gauge(t, "sgc_snowflake_clients"); g != 2 {
		t.Errorf("people now %v with two connected under the larger limit, want 2", g)
	}

	// a smaller limit restarts at once, people connected or not (the library cannot drop only some)
	t0 := time.Now()
	setLimit(5, 1)
	for _, c := range []*testClient{c2, c3} {
		select {
		case <-c.closed:
		case <-time.After(60 * time.Second):
			t.Fatal("a smaller limit did not restart the run")
		}
	}
	t.Logf("a smaller limit dropped both people within %v", time.Since(t0).Round(time.Millisecond))
	select {
	case g := <-tr.exits:
		t.Logf("run %d ended for the smaller limit", g)
	case <-time.After(30 * time.Second):
		t.Fatal("the run did not end for the smaller limit")
	}
	waitFor(t, "running again with the smaller limit", 60*time.Second, func() bool { return tr.state(t) == StateRunning })
	if g := tr.gauge(t, "sgc_snowflake_proxy_starts"); g != 3 {
		t.Fatalf("starts %v after the smaller limit, want 3", g)
	}
	c2.pc.Close()
	c3.pc.Close()
}

// ---- [verify] 1: the library stops and starts again cleanly in one process ----

type listenerFunc func(event.SnowflakeEvent)

func (f listenerFunc) OnNewSnowflakeEvent(e event.SnowflakeEvent) { f(e) }

var (
	k32                = windows.NewLazySystemDLL("kernel32.dll")
	procHandleCount    = k32.NewProc("GetProcessHandleCount")
	procProcessMemInfo = k32.NewProc("K32GetProcessMemoryInfo")
)

type processMemoryCountersEx struct {
	CB                         uint32
	PageFaultCount             uint32
	PeakWorkingSetSize         uintptr
	WorkingSetSize             uintptr
	QuotaPeakPagedPoolUsage    uintptr
	QuotaPagedPoolUsage        uintptr
	QuotaPeakNonPagedPoolUsage uintptr
	QuotaNonPagedPoolUsage     uintptr
	PagefileUsage              uintptr
	PeakPagefileUsage          uintptr
	PrivateUsage               uintptr
}

type sample struct {
	cycle      int
	goroutines int
	handles    uint32
	threads    int
	heapMB     float64
	privateMB  float64
	workingMB  float64
}

func takeSample(cycle int) sample {
	runtime.GC()
	runtime.GC()
	var ms runtime.MemStats
	runtime.ReadMemStats(&ms)
	s := sample{cycle: cycle, goroutines: runtime.NumGoroutine(), heapMB: float64(ms.HeapAlloc) / 1e6}
	self := windows.CurrentProcess()
	procHandleCount.Call(uintptr(self), uintptr(unsafe.Pointer(&s.handles)))
	var pm processMemoryCountersEx
	pm.CB = uint32(unsafe.Sizeof(pm))
	procProcessMemInfo.Call(uintptr(self), uintptr(unsafe.Pointer(&pm)), uintptr(pm.CB))
	s.privateMB, s.workingMB = float64(pm.PrivateUsage)/1e6, float64(pm.WorkingSetSize)/1e6
	if snap, err := windows.CreateToolhelp32Snapshot(windows.TH32CS_SNAPTHREAD, 0); err == nil {
		pid := windows.GetCurrentProcessId()
		var te windows.ThreadEntry32
		te.Size = uint32(unsafe.Sizeof(te))
		for err := windows.Thread32First(snap, &te); err == nil; err = windows.Thread32Next(snap, &te) {
			if te.OwnerProcessID == pid {
				s.threads++
			}
		}
		windows.CloseHandle(snap)
	}
	return s
}

func envInt(name string, def int) int {
	if v, err := strconv.Atoi(os.Getenv(name)); err == nil && v > 0 {
		return v
	}
	return def
}

// oneRun starts the library with the test endpoints, waits until it has polled the broker,
// stops it and returns how long Start took to return.
func oneRun(t *testing.T, b *fakeBroker, r *testnet.Relay, capacity uint, stopAfter func()) time.Duration {
	t.Helper()
	nat := make(chan struct{}, 1)
	disp := event.NewSnowflakeEventDispatcher()
	disp.AddSnowflakeEventListener(listenerFunc(func(e event.SnowflakeEvent) {
		if _, ok := e.(event.EventOnCurrentNATTypeDetermined); ok {
			select {
			case nat <- struct{}{}:
			default:
			}
		}
	}))
	p := &sf.SnowflakeProxy{
		PollInterval: time.Second, Capacity: capacity,
		BrokerURL: b.URL(), RelayURL: r.URL(), STUNURL: "stun:127.0.0.1:9", NATProbeURL: b.probe(),
		NATTypeMeasurementInterval: 24 * time.Hour, EventDispatcher: disp,
		RelayDomainNamePattern: "snowflake.torproject.net$", SummaryInterval: summaryInterval,
	}
	done := make(chan error, 1)
	go func() { done <- p.Start() }()
	select {
	case <-nat:
	case err := <-done:
		t.Fatalf("Start returned before the NAT check: %v", err)
	case <-time.After(60 * time.Second):
		t.Fatal("no NAT type event")
	}
	polls := b.Polls.Load()
	waitFor(t, "a broker poll", 15*time.Second, func() bool { return b.Polls.Load() > polls })
	if stopAfter != nil {
		stopAfter()
	}
	t0 := time.Now()
	p.Stop()
	select {
	case err := <-done:
		if err != nil {
			t.Fatalf("Start returned %v after Stop", err)
		}
	case <-time.After(30 * time.Second):
		t.Fatal("Start did not return within 30 s of Stop")
	}
	return time.Since(t0)
}

func TestVerifyRestartCycles(t *testing.T) {
	needVerify(t)
	b, r := newFakeBroker(t), newFakeRelay(t)
	log.SetOutput(io.Discard) // the library's log; its lines are checked elsewhere
	defer log.SetOutput(os.Stderr)
	// warm-up: the first ten or so runs raise the handle count by about 6 (the HTTP
	// client's and the runtime's first uses), then it stays flat; measure after that
	const warm = 15
	cycles := envInt("CHAPPAAI_SNOWFLAKE_CYCLES", 100)
	var samples []sample
	var maxStop, sumStop time.Duration
	start := time.Now()
	for i := 1; i <= warm+cycles; i++ {
		d := oneRun(t, b, r, 10, nil)
		sumStop += d
		maxStop = max(maxStop, d)
		if i == warm || (i > warm && (i-warm)%10 == 0) {
			time.Sleep(time.Second) // let closed connections' goroutines finish
			s := takeSample(i - warm)
			samples = append(samples, s)
			t.Logf("after %3d measured cycles: goroutines %4d  handles %4d  threads %3d  heap %6.1f MB  private %6.1f MB  working set %6.1f MB",
				s.cycle, s.goroutines, s.handles, s.threads, s.heapMB, s.privateMB, s.workingMB)
		}
	}
	first, last := samples[0], samples[len(samples)-1]
	n := float64(last.cycle - first.cycle)
	t.Logf("%d cycles in %v; Start returned after Stop in at most %v (mean %v)", warm+cycles, time.Since(start).Round(time.Second),
		maxStop.Round(time.Millisecond), (sumStop / time.Duration(warm+cycles)).Round(time.Millisecond))
	t.Logf("growth over %d cycles: goroutines %+d (%.2f per cycle), handles %+d, threads %+d, heap %+.1f MB, private %+.1f MB",
		last.cycle-first.cycle, last.goroutines-first.goroutines, float64(last.goroutines-first.goroutines)/n,
		int(last.handles)-int(first.handles), last.threads-first.threads, last.heapMB-first.heapMB, last.privateMB-first.privateMB)
	// what the goroutines left behind are: every stack that has at least one per cycle
	for stack, cnt := range goroutineStacks() {
		if cnt >= cycles {
			t.Logf("%4d goroutines in: %s", cnt, stack)
		}
	}
	// The bars.
	//
	// Handles. A leak of anything per run (a socket, an event, a thread, a file) adds at
	// least one handle per cycle. But the count also steps up without a leak and is flat
	// in between: Go keeps every OS thread it starts, each holding a few handles, and some
	// handles are made once, early, and kept. Measured on 2 Dec 2026 over 100 cycles: +8
	// (threads +1) and +26 (threads +2, steps of 6 to 10); and +6 with threads +0, all by
	// cycle 10 and flat after (239, 245, 245, 247, 245, ... 245), a one-time step. An
	// end-to-end bar cannot tell those steps from a leak: issue #100's 5 failed the +26
	// and +6 runs, which had no leak. So the bar is on the trend: the least-squares slope
	// of the handle count over the measured cycles must stay under 0.5 per cycle, halfway
	// between no leak (0) and the smallest leak per run (1). The three runs' slopes were
	// 0.05, 0.24 and 0.036. With maxRunsPerProcess runs per process, a trend under the bar
	// leaves fewer than 25 handles before the host recycles.
	//
	// Goroutines: the one the library leaves per run (its bytes logger), and no more: under
	// 1.5 per cycle, halfway between that leak and a second one. maxRunsPerProcess bounds
	// it to 50 goroutines a process. Heap: 10 MB.
	if g := float64(last.goroutines-first.goroutines) / n; g > 1.5 {
		t.Errorf("%.2f goroutines left per cycle", g)
	}
	slope := handleSlope(samples)
	t.Logf("handle trend: %+.3f per cycle (bar 0.5)", slope)
	if slope >= 0.5 {
		t.Errorf("handles grow by %.2f per cycle: a leak per run", slope)
	}
	if d := last.heapMB - first.heapMB; d > 10 {
		t.Errorf("heap grew by %.1f MB", d)
	}
}

// handleSlope is the least-squares slope of the handle count over the cycle number.
func handleSlope(samples []sample) float64 {
	var sx, sy float64
	for _, s := range samples {
		sx += float64(s.cycle)
		sy += float64(s.handles)
	}
	n := float64(len(samples))
	mx, my := sx/n, sy/n
	var num, den float64
	for _, s := range samples {
		dx := float64(s.cycle) - mx
		num += dx * (float64(s.handles) - my)
		den += dx * dx
	}
	if den == 0 {
		return 0
	}
	return num / den
}

// goroutineStacks counts this process's goroutines by their top four frames.
func goroutineStacks() map[string]int {
	var prof strings.Builder
	pprof.Lookup("goroutine").WriteTo(&prof, 1)
	out := map[string]int{}
	for _, block := range strings.Split(prof.String(), "\n\n") {
		head, rest, _ := strings.Cut(block, " @ ")
		if i := strings.LastIndex(head, "\n"); i >= 0 {
			head = head[i+1:] // the first block starts with the "goroutine profile" line
		}
		cnt, err := strconv.Atoi(strings.TrimSpace(head))
		if err != nil {
			continue
		}
		var frames []string
		for _, line := range strings.Split(rest, "\n") {
			if f := strings.Fields(line); len(f) >= 3 && f[0] == "#" {
				frames = append(frames, f[2])
			}
		}
		out[strings.Join(frames[:min(len(frames), 4)], " < ")] += cnt
	}
	return out
}

func openHTTPConns() int {
	n := 0
	for stack, cnt := range goroutineStacks() {
		if strings.HasPrefix(stack, "net/http.(*persistConn).readLoop") {
			n += cnt
		}
	}
	return n
}

// ---- [verify] 1a: what an HTTP error from the broker or the NAT probe leaves behind ----

// The library's SignalingServer.Post returns on a status other than 200 without closing
// the response body, so the connection is neither reused nor closed. This measures it for
// the NAT probe (once per run) and for broker polls (once per poll) on the local fakes.
func TestVerifyHTTPErrorConnections(t *testing.T) {
	needVerify(t)
	log.SetOutput(io.Discard)
	defer log.SetOutput(os.Stderr)
	r := newFakeRelay(t)

	b := newFakeBroker(t)
	b.probeErr = true
	before := openHTTPConns()
	const runs = 5
	for i := 0; i < runs; i++ {
		oneRun(t, b, r, 10, nil)
	}
	time.Sleep(time.Second)
	t.Logf("NAT probe answering 503: %d runs left %d HTTP connections open", runs, openHTTPConns()-before)

	b2 := newFakeBroker(t)
	before = openHTTPConns()
	oneRun(t, b2, r, 10, func() {
		p0 := b2.Polls.Load()
		b2.PollStatus.Store(http.StatusServiceUnavailable)
		time.Sleep(10 * time.Second)
		b2.PollStatus.Store(0)
		t.Logf("broker answering 503: %d polls failed in 10 s", b2.Polls.Load()-p0)
	})
	time.Sleep(time.Second)
	t.Logf("broker answering 503: %d HTTP connections left open", openHTTPConns()-before)

	b3 := newFakeBroker(t)
	before = openHTTPConns()
	for i := 0; i < runs; i++ {
		oneRun(t, b3, r, 10, nil)
	}
	time.Sleep(time.Second)
	t.Logf("NAT probe unreachable, broker answering 200: %d runs left %d HTTP connections open", runs, openHTTPConns()-before)
}

// ---- [verify] 1b: the host's own pause and resume, and its recycle after maxRuns ----

func TestVerifyHostCycles(t *testing.T) {
	needVerify(t)
	b, r := newFakeBroker(t), newFakeRelay(t)
	const runs = 4
	tr := startTestHost(t, b, r, 10, func(h *Host) { h.maxRuns = runs })
	for i := 1; i <= runs; i++ {
		waitFor(t, fmt.Sprintf("run %d running", i), 60*time.Second, func() bool { return tr.state(t) == StateRunning })
		if s := tr.gauge(t, "sgc_snowflake_proxy_starts"); int(s) != i {
			t.Fatalf("run %d: proxy_starts %v", i, s)
		}
		tr.h.Control("pause")
		waitFor(t, fmt.Sprintf("run %d paused", i), 30*time.Second, func() bool { return tr.state(t) == StatePausedUser })
		select {
		case <-tr.exits:
		case <-time.After(30 * time.Second):
			t.Fatalf("run %d: Start did not return", i)
		}
		tr.h.Control("continue")
	}
	select {
	case <-tr.done:
		code := tr.code
		if code != exitRecycle {
			t.Fatalf("after %d runs the host exited with %d, want %d", runs, code, exitRecycle)
		}
		t.Logf("after %d runs the host exited with code %d, as designed", runs, code)
	case <-time.After(60 * time.Second):
		t.Fatalf("the host did not exit after %d runs", runs)
	}
}

// A NAT probe that starts its answer and never ends it holds the library's first check for
// ever (it reads the answer with no time limit): the run never becomes stoppable, and only a
// new process gets out of it.
func TestVerifyFirstCheckThatNeverEnds(t *testing.T) {
	needVerify(t)
	reached, release := make(chan struct{}, 8), make(chan struct{})
	probe := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Write([]byte("{"))
		w.(http.Flusher).Flush()
		reached <- struct{}{}
		<-release
	}))
	defer probe.Close()
	defer close(release)
	b, r := newFakeBroker(t), newFakeRelay(t)
	b.probeURL = probe.URL
	const limit = 40 * time.Second // past the library's 20 s wait for the answer's headers
	began := time.Now()
	tr := startTestHost(t, b, r, 10, func(h *Host) { h.startMost = limit })
	select {
	case <-reached:
	case <-time.After(30 * time.Second):
		t.Fatal("the library did not ask the NAT probe")
	}
	select {
	case <-tr.done:
	case <-time.After(limit + 10*time.Second):
		t.Fatalf("the host still waits after %v: %s", time.Since(began), tr.state(t))
	}
	if tr.code != exitRecycle || time.Since(began) < limit {
		t.Fatalf("the host exited with %d after %v, want %d after %v", tr.code, time.Since(began), exitRecycle, limit)
	}
}

// A program that cannot get out, from the start: the page says so by itself, soon after it says
// "running", over IPv4 and IPv6. "refused" is a firewall on this PC, or a server that is down;
// "silent" is a server where the connection opens and nothing answers, where the library's own limits decide (30 s for
// the NAT probe, 45 s for the bridge).
func TestVerifyBlockedFromTheStart(t *testing.T) {
	needVerify(t)
	for _, host := range []string{"127.0.0.1", "[::1]"} {
		for _, silent := range []bool{false, true} {
			name, most := "refused", 30*time.Second
			if silent {
				name, most = "silent", 2*time.Minute
			}
			t.Run(name+" "+host, func(t *testing.T) {
				ln, err := net.Listen("tcp", host+":0")
				if err != nil {
					t.Skipf("no %s on this PC: %v", host, err)
				}
				at := ln.Addr().String()
				broker, relay := newFakeBroker(t), newFakeRelay(t) // before the port is free again
				if silent {
					defer ln.Close() // connections are taken by Windows and never answered
				} else {
					ln.Close()
				}
				began := time.Now()
				tr := startTestHost(t, broker, relay, 10, func(h *Host) {
					h.cfg.Broker, h.cfg.Relay, h.cfg.NatProbe = "http://"+at+"/", "ws://"+at+"/", "http://"+at+"/probe"
				})
				var running time.Duration
				for {
					time.Sleep(250 * time.Millisecond)
					page := tr.page(t)
					if running == 0 && strings.Contains(page, `sgc_snowflake_state{state="running"} 1`) {
						running = time.Since(began)
					}
					if ok, found := seriesValue(page, "sgc_snowflake_bridge_ok"); found && ok == 0 {
						break
					}
					if time.Since(began) > most {
						t.Fatalf("nothing on the page after %v (running after %v)", most, running)
					}
				}
				if running == 0 {
					t.Error("the page never said running")
				}
				t.Logf("running after %v, bridge_ok 0 after %v", running, time.Since(began))
			})
		}
	}
}

// Stop sharing and then Start sharing during the first check: the run goes on, with no
// restart and no gap.
func TestVerifyPauseAndContinueDuringTheFirstCheck(t *testing.T) {
	needVerify(t)
	reached, release := make(chan struct{}, 8), make(chan struct{})
	probe := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		reached <- struct{}{}
		<-release // the check lasts as long as the test needs it to
		http.Error(w, "no NAT probe in this test", http.StatusServiceUnavailable)
	}))
	defer probe.Close()
	let := sync.OnceFunc(func() { close(release) })
	defer let()
	b, r := newFakeBroker(t), newFakeRelay(t)
	b.probeURL = probe.URL
	tr := startTestHost(t, b, r, 10, nil)
	select {
	case <-reached:
	case <-time.After(30 * time.Second):
		t.Fatal("the library did not ask the NAT probe")
	}
	tr.h.Control("pause")
	waitFor(t, "paused", 10*time.Second, func() bool { return tr.state(t) == StatePausedUser })
	tr.h.Control("continue")
	waitFor(t, "starting again", 10*time.Second, func() bool { return tr.state(t) == StateStarting })
	let()
	waitFor(t, "running", 60*time.Second, func() bool { return tr.state(t) == StateRunning })
	select {
	case <-tr.exits:
		t.Fatal("the run was stopped by a stop that had been taken back")
	case <-time.After(3 * time.Second):
	}
	if n := tr.gauge(t, "sgc_snowflake_proxy_starts"); n != 1 || tr.state(t) != StateRunning {
		t.Fatalf("%v runs, state %s: want the first run still going", n, tr.state(t))
	}
}

// ---- [verify] 1c: a client session from a stopped run, and the next run's tokens ----

// TestVerifyTokenAcrossRuns shows why the host waits before starting a new run: a session
// that was starting when a run stopped returns its capacity token to the next run. It runs
// the case twice in a child process (a panic there must not end this test): the next run
// started at once, and started after the session's 20 s window.
func TestVerifyTokenAcrossRuns(t *testing.T) {
	needVerify(t)
	for _, mode := range []string{"at-once", "after-window"} {
		cmd := exec.Command(os.Args[0], "-test.run=^TestVerifyTokenHelper$", "-test.v", "-test.timeout=5m")
		cmd.Env = append(os.Environ(), "CHAPPAAI_TOKEN_HELPER="+mode)
		out, err := cmd.CombinedOutput()
		text := string(out)
		panicked := strings.Contains(text, "duplicate calls to tokens.ret()")
		var notes []string
		for _, line := range strings.Split(text, "\n") {
			if strings.Contains(line, "helper:") || strings.HasPrefix(line, "panic:") {
				notes = append(notes, strings.TrimSpace(line))
			}
		}
		t.Logf("%s: exit %v, panicked %v\n\t%s", mode, err, panicked, strings.Join(notes, "\n\t"))
		switch mode {
		case "at-once":
			if !panicked {
				t.Errorf("at-once: the token was not returned to the next run this time (the race is timing-dependent)")
			}
		case "after-window":
			if panicked || err != nil {
				t.Errorf("after-window: the next run broke: %v", err)
			}
		}
	}
}

func TestVerifyTokenHelper(t *testing.T) {
	mode := os.Getenv("CHAPPAAI_TOKEN_HELPER")
	if mode == "" {
		t.Skip("run by TestVerifyTokenAcrossRuns")
	}
	log.SetOutput(io.Discard)
	b, r := newFakeBroker(t), newFakeRelay(t)
	// a client offer that is never completed: the proxy answers it and then waits 20 s for
	// a data channel that never opens
	se := webrtc.SettingEngine{}
	se.SetICEMulticastDNSMode(ice.MulticastDNSModeDisabled)
	se.SetNetworkTypes([]webrtc.NetworkType{webrtc.NetworkTypeUDP4})
	pc, err := webrtc.NewAPI(webrtc.WithSettingEngine(se)).NewPeerConnection(webrtc.Configuration{})
	if err != nil {
		t.Fatal(err)
	}
	defer pc.Close()
	if _, err := pc.CreateDataChannel("snowflake", nil); err != nil {
		t.Fatal(err)
	}
	offer, _ := pc.CreateOffer(nil)
	pc.SetLocalDescription(offer)
	<-webrtc.GatheringCompletePromise(pc)
	s, _ := util.SerializeSessionDescription(pc.LocalDescription())
	go b.Offer(context.Background(), s)

	var answeredAt time.Time
	oneRun(t, b, r, 2, func() {
		waitFor(t, "the proxy's answer", 30*time.Second, func() bool { return b.Answered.Load() == 1 })
		answeredAt = time.Now()
	})
	fmt.Printf("helper: run 1 stopped %v after it answered; its session waits until about %v after the answer\n",
		time.Since(answeredAt).Round(time.Millisecond), 20*time.Second)
	if mode == "after-window" {
		time.Sleep(25*time.Second - time.Since(answeredAt))
	}
	fmt.Printf("helper: run 2 starts %v after the answer\n", time.Since(answeredAt).Round(time.Second))
	// run 2, capacity 2, for 30 s
	oneRun(t, b, r, 2, func() { time.Sleep(30 * time.Second) })
	fmt.Printf("helper: run 2 ran to %v after the answer with no panic\n", time.Since(answeredAt).Round(time.Second))
}

// The handle bar's arithmetic, on the two measured runs and on a leak of one per run.
func TestHandleSlope(t *testing.T) {
	mk := func(h ...uint32) []sample {
		var s []sample
		for i, v := range h {
			s = append(s, sample{cycle: i * 10, handles: v})
		}
		return s
	}
	cases := []struct {
		name     string
		s        []sample
		min, max float64
	}{
		{"run 1, threads +1", mk(261, 267, 267, 267, 267, 269, 269, 269, 269, 267, 269), 0.04, 0.06},
		{"run 2, threads +2", mk(216, 226, 232, 232, 232, 232, 234, 242, 244, 244, 242), 0.23, 0.25},
		{"run 3, a one-time step", mk(239, 245, 245, 247, 245, 247, 247, 247, 245, 247, 245), 0.03, 0.045},
		{"one handle per run", mk(216, 226, 236, 246, 256, 266, 276, 286, 296, 306, 316), 0.99, 1.01},
		{"one handle every other run, on a step", mk(216, 230, 235, 240, 245, 250, 255, 260, 265, 270, 275), 0.5, 0.6},
	}
	for _, c := range cases {
		if got := handleSlope(c.s); got < c.min || got > c.max {
			t.Errorf("%s: slope %.3f, want %.2f to %.2f", c.name, got, c.min, c.max)
		}
	}
}
