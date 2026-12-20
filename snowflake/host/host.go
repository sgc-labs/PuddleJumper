// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"fmt"
	"io"
	"log"
	"net"
	"net/http"
	"os"
	"path/filepath"
	"runtime/debug"
	"strings"
	"sync"
	"sync/atomic"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil/safelog"
	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/covertdtls"
	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/event"
	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

// The host: one controller goroutine owns the proxy's life. It starts a proxy run (a fresh
// sf.SnowflakeProxy with a fresh event dispatcher) when the proxy should run, and stops it
// for a user pause, battery, a metered connection, the data cap or "off". Everything else (metrics, totals,
// state.json, the log) lives for the whole process.

const (
	hostVersion     = "5"
	upstreamModule  = "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2"
	upstreamCommit  = "1c644981fb5628880eb7d66baa8099a02aad4052" // tag v2.15.4; see UPSTREAM.txt
	summaryInterval = 10 * time.Second                           // how often the library reports traffic
	tickEvery       = 10 * time.Second
	saveEvery       = time.Minute
	hourlySummary   = time.Hour

	// restartGap is the least time between the last run's Start returning and a new run
	// starting. A client session from a stopped run can finish later and hand its capacity
	// token to the next run, and with Capacity > 0 the library then panics. A session lasts
	// at most about 130 s; 180 s leaves 50 s spare.
	// See docs/snowflake-host-design-notes.md, "Gap between runs".
	restartGap = 180 * time.Second
	// A stopped run leaves a little behind (see the [verify] notes in UPSTREAM.txt): after
	// this many runs in one process the host exits with code 3 instead of starting another,
	// and the service manager's restart action starts a clean process.
	maxRunsPerProcess = 50
	// The library can leave an HTTP connection open for each non-200 answer from the broker
	// or the NAT probe: SignalingServer.Post does not close the body, and over HTTP/1.1 a reply
	// with a body keeps its connection (see UPSTREAM.txt, TestVerifyHTTPErrorConnections). Each
	// such answer logs "remote returned status code". After this many the host exits with code 3
	// so the service manager starts a clean process. 200 is about 17 minutes of a broker that
	// fails every poll.
	maxHTTPErrors = 200
	// If a stopped run has not returned after this long, the host exits with code 3.
	stuckStop = 5 * time.Minute
	// After a run fails to start (an error from the library), wait this long before retrying.
	errorRetry = 5 * time.Minute

	exitRecycle = 3
)

// Host is the controller and the process-wide parts.
type Host struct {
	confPath string
	dataDir  string
	cfg      Config
	status   *Status
	ledger   *Ledger
	upstream *sf.Metrics
	now      func() time.Time

	ctl   chan string
	runEv chan runEvent

	logFile *cappedFile
	// onKeepLogs, when set, is told each time a reload switches logging off or on, so the
	// crash log follows the log (main.go); the log file itself is switched here
	onKeepLogs func(keep bool)
	srv        *http.Server
	srvDone    chan struct{}
	srvStop    chan struct{}
	// statusKey is this run's key for the status page (statuskey.go): made at start, never logged
	statusKey string

	geo    sf.GeoIP
	geoKey string

	// controller-owned
	gen           int
	cur           *proxyRun
	retiring      []*proxyRun
	userPaused    bool
	batteryPaused bool
	meteredPaused bool
	capPaused     bool
	battery       batteryDebounce
	metered       meteredDebounce
	cost          string // the last answer about the connection's cost (metered.go)
	notBefore     time.Time
	restartWanted bool
	lastErr       error
	quit          bool
	exitCode      int
	lastPower     time.Time
	lastSave      time.Time
	lastSummary   time.Time

	hourConn, hourIn, hourOut atomic.Int64

	// tests only
	pollInterval   time.Duration                       // 0: upstream's default
	gap            time.Duration                       // restartGap unless a test shortens it
	tickEvery      time.Duration                       // tickEvery unless a test shortens it
	maxRuns        int                                 // maxRunsPerProcess unless a test changes it
	onClientEvent  func(gen int, connected bool)       // every client event, before filtering
	onRunExit      func(gen int, err error)            // when a run's Start returns
	onRunStoppable func(gen int, p *sf.SnowflakeProxy) // when a run can be stopped
	readHint       func() (connectionHint, error)      // readConnectionHint unless a test fakes Windows' answer
}

type proxyRun struct {
	gen        int
	proxy      *sf.SnowflakeProxy
	disp       event.SnowflakeEventDispatcher
	lis        *runListener
	em         *sf.EventMetrics
	stoppable  bool
	stopWanted bool
	stopped    bool
	stoppedAt  time.Time
	capacity   uint // the people at once this run was started with (0: no limit); the library cannot change it while it runs
}

const (
	evStoppable = iota
	evExited
)

type runEvent struct {
	gen  int
	kind int
	err  error
}

// runListener receives one run's events. It must not block (the dispatcher holds its lock
// while calling it).
type runListener struct {
	h       *Host
	gen     int
	mu      sync.Mutex
	stopped bool // the run was told to stop: its client events no longer count
	retired bool // its last traffic report has arrived: nothing more counts
	// pending: this run's share of the ledger's connections that ended but are not in a
	// report yet (PJ#83); given back when the run is retired, so a report that never came
	// cannot leave it in the counts
	pending int64
}

// retire ends the run's counting and takes back what it still had pending. Caller holds mu.
func (l *runListener) retire() {
	if l.retired {
		return
	}
	l.h.ledger.Ended(-l.pending)
	l.pending = 0
	l.retired = true
}

func (l *runListener) OnNewSnowflakeEvent(e event.SnowflakeEvent) {
	l.mu.Lock()
	stopped, retired := l.stopped, l.retired
	l.mu.Unlock()
	if retired {
		return
	}
	h := l.h
	switch ev := e.(type) {
	case event.EventOnCurrentNATTypeDetermined:
		h.status.setNAT(ev.CurNATType)
		go func() { h.runEv <- runEvent{gen: l.gen, kind: evStoppable} }()
	case event.EventOnProxyClientConnected, event.EventOnProxyConnectionOver:
		connected := false
		if _, ok := ev.(event.EventOnProxyClientConnected); ok {
			connected = true
		}
		if h.onClientEvent != nil {
			h.onClientEvent(l.gen, connected)
		}
		// counted under the listener's lock, so an event cannot land after detach has
		// set people now to 0
		l.mu.Lock()
		if !l.stopped && !l.retired {
			h.status.clientEvent(connected)
			if !connected {
				// in neither people now nor a report until the next report: counted here
				// so today's count does not dip (PJ#83)
				h.ledger.Ended(1)
				l.pending++
			}
		}
		l.mu.Unlock()
	case event.EventOnProxyConnectionFailed:
		// a person matched with this run whose connection did not open (PJ#85); a run told to
		// stop no longer counts, as for the client events above
		l.mu.Lock()
		if !l.stopped && !l.retired {
			h.status.connectionFailed()
		}
		l.mu.Unlock()
	case event.EventOnProxyStats:
		l.mu.Lock()
		defer l.mu.Unlock()
		if l.retired {
			return
		}
		if ev.InboundUnit == "KB" && ev.OutboundUnit == "KB" {
			conns := int64(ev.ConnectionCount)
			// both sides of what this PC moved: the people's (the report) and the bridge's
			// (bridgecount.go)
			bIn, bOut := bridgeBytes.take()
			in, out := relayTraffic(ev.InboundBytes, ev.OutboundBytes, bIn, bOut)
			h.ledger.AddBytes(h.now(), in, out, conns)
			if conns > 0 { // as AddBytes counts them
				l.pending -= conns
			}
			h.hourIn.Add(in)
			h.hourOut.Add(out)
			h.hourConn.Add(conns)
		}
		if stopped {
			// the report after the stop carries the run's last traffic; nothing follows
			l.retire()
		}
	}
}

// upstreamVersion is the proxy library's version, read from the build information.
func upstreamVersion() string {
	if bi, ok := debug.ReadBuildInfo(); ok {
		for _, d := range bi.Deps {
			if d.Path == upstreamModule {
				return strings.TrimPrefix(d.Version, "v")
			}
		}
	}
	return "unknown"
}

// readConfigFile reads and parses the conf, refusing anything over the size limit. It also
// returns the SHA-256 of the bytes read (lower-case hex), which the metrics page shows once
// the host uses them, so a tool that wrote the file can tell they were taken.
func readConfigFile(path string) (Config, string, error) {
	f, err := os.Open(path)
	if err != nil {
		return defaultConfig(), "", err
	}
	defer f.Close()
	data, err := io.ReadAll(io.LimitReader(f, maxConfigSize+1))
	if err != nil {
		return defaultConfig(), "", err
	}
	cfg, err := ParseConfig(data)
	sum := sha256.Sum256(data)
	return cfg, hex.EncodeToString(sum[:]), err
}

// NewHost reads the conf, opens the log, loads the totals and starts the metrics server.
// console, if not nil, also receives the filtered log.
func NewHost(confPath string, console io.Writer) (*Host, error) {
	cfg, sum, err := readConfigFile(confPath)
	if err != nil {
		return nil, fmt.Errorf("%s: %w", confPath, err)
	}
	h := &Host{confPath: confPath, cfg: cfg, status: newStatus(), now: time.Now,
		ctl: make(chan string, 16), runEv: make(chan runEvent, 16), gap: restartGap, maxRuns: maxRunsPerProcess, tickEvery: tickEvery}
	h.status.setSettings(sum)
	countBridgeTraffic() // before any run dials the bridge
	h.dataDir = filepath.Join(filepath.Dir(confPath), "data")
	if err := os.MkdirAll(h.dataDir, 0o750); err != nil {
		return nil, err
	}
	h.logFile, err = newCappedFile(filepath.Join(h.dataDir, "snowflake.log"), maxLogSize, cfg.KeepLogs)
	if err != nil {
		return nil, err
	}
	var out io.Writer = h.logFile
	if console != nil {
		out = io.MultiWriter(h.logFile, console)
	}
	log.SetFlags(log.LstdFlags | log.LUTC)
	log.SetOutput(&safelog.LogScrubber{Output: &logSink{out: out, st: h.status}})

	now := h.now()
	h.ledger, err = loadLedgerPatiently(h.statePath(), now, cfg.CapGB, cfg.CapDay, time.Sleep)
	if errors.Is(err, errStateUnread) {
		// Starting at zero would write over the totals and start the data limit again. The
		// service ends instead, and Windows starts it again a minute later.
		log.Printf("host: %v", err)
		h.logFile.Close()
		return nil, err
	}
	if err != nil {
		log.Printf("host: %v", err)
	}
	if err := h.ledger.RecordSince(h.statePath()); err != nil {
		log.Printf("host: could not record when the totals were made: %v", err)
	}
	h.ledger.SetSpread(cfg.CapSpread)
	h.upstream = sf.NewMetrics()
	hc := &hostCollector{status: h.status, ledger: h.ledger, now: h.now, version: hostVersion, commit: upstreamCommit, up: upstreamVersion()}
	reg := newMetricsRegistry(h.upstream, hc, cfg.TestRun)
	// Any program on the PC can take the port first. Sharing does not depend on the page,
	// so it starts without it and takes the port when it is free.
	ln, lnErr := listenMetrics(cfg.MetricsPort)
	h.statusKey = newStatusKey()
	h.srv = newMetricsServer(metricsHandler(reg, cfg.MetricsPort, h.statusKey))
	h.srvDone = make(chan struct{})
	h.srvStop = make(chan struct{})
	test := ""
	if cfg.TestRun {
		test = "; TEST RUN: broker, relay, STUN and NAT probe on this PC's loopback address"
	}
	// worded without the address: the scrubber would hide the port with it
	log.Printf("host: SGC Labs Snowflake host %s, proxy library %s (%s), metrics on the loopback address, port %d%s",
		hostVersion, hc.up, upstreamCommit[:8], cfg.MetricsPort, test)
	if lnErr != nil {
		log.Printf("host: the status page is off until its port is free: %v", lnErr)
	}
	go h.serveStatus(ln, cfg.MetricsPort, statusRetry)
	return h, nil
}

// statusRetry is how often the host tries again for a status page port that was taken.
var statusRetry = 5 * time.Second

// serveStatus serves the status page until stopStatus, first waiting for the port when
// ln is nil and for the key to be saved.
func (h *Host) serveStatus(ln net.Listener, port int, retry time.Duration) {
	defer close(h.srvDone)
	// The key is saved before the page serves anyone: until it is, nobody could send it.
	saved := h.saveKey(true)
	late := ln == nil || !saved
	for ln == nil || !saved {
		select {
		case <-h.srvStop:
			if ln != nil {
				ln.Close()
			}
			return
		case <-time.After(retry):
		}
		if !saved {
			saved = h.saveKey(false)
		}
		if ln == nil {
			if l, err := listenMetrics(port); err == nil {
				ln = l
			}
		}
	}
	if late {
		log.Printf("host: the status page is on")
	}
	if err := h.srv.Serve(ln); err != nil && !errors.Is(err, http.ErrServerClosed) {
		log.Printf("host: metrics server stopped: %v", err)
	}
}

// saveKey saves this run's key for the status page in the data folder. A first failure is
// logged (the error names the file, never the key); the tries after it are not.
func (h *Host) saveKey(first bool) bool {
	err := saveStatusKey(h.dataDir, h.statusKey)
	if err != nil && first {
		log.Printf("host: the status page is off until its key can be saved: %v", err)
	}
	return err == nil
}

// stopStatus ends the status page and waits for it to have ended. Call it once.
func (h *Host) stopStatus() {
	close(h.srvStop)
	h.srv.Close()
	<-h.srvDone
}

func (h *Host) statePath() string { return filepath.Join(h.dataDir, "state.json") }

// Control sends "pause", "continue", "reload" or "stop" to the controller.
func (h *Host) Control(cmd string) { h.ctl <- cmd }

// Run is the controller loop. It returns the process exit code.
func (h *Host) Run() int {
	tick := time.NewTicker(h.tickEvery)
	defer tick.Stop()
	now := h.now()
	h.lastSave, h.lastSummary = now, now
	h.checkPower(now, true)
	h.checkMetered(now)
	h.checkCap(now)
	h.reconcile()
	for !h.quit {
		select {
		case c := <-h.ctl:
			h.command(c)
		case ev := <-h.runEv:
			h.runEvent(ev)
		case <-tick.C:
			h.tick()
		}
		h.reconcile()
	}
	h.shutdown()
	return h.exitCode
}

func (h *Host) command(c string) {
	switch c {
	case "pause":
		if !h.userPaused {
			log.Printf("host: paused")
		}
		h.userPaused = true
	case "continue":
		if h.userPaused {
			log.Printf("host: resumed")
		}
		h.userPaused = false
	case "reload":
		h.reload()
	case "stop":
		log.Printf("host: stopping")
		h.quit = true
	}
}

func (h *Host) reload() {
	n, sum, err := readConfigFile(h.confPath)
	if err != nil {
		log.Printf("host: the new settings were refused, the previous ones stay: %v", err)
		return
	}
	o := h.cfg
	// Logging is switched before the page shows the file's hash: whoever waits for that hash to
	// delete the logs (the settings tool does) finds them closed. Off, the last line says so;
	// on again, the first does.
	if n.KeepLogs && !o.KeepLogs {
		h.setKeepLogs(true)
		log.Printf("host: logs are on again")
	} else if !n.KeepLogs && o.KeepLogs {
		log.Printf("host: logs are off: nothing more is written to the log or the crash log")
		h.setKeepLogs(false)
	}
	// the file was taken: the page shows its hash even when MetricsPort, TestRun or the test
	// endpoints in it wait for the next start (Chappa'ai's settings tool never changes those)
	h.status.setSettings(sum)
	if n.MetricsPort != o.MetricsPort || n.TestRun != o.TestRun || n.Broker != o.Broker || n.Relay != o.Relay ||
		n.Stun != o.Stun || n.NatProbe != o.NatProbe {
		log.Printf("host: MetricsPort, TestRun and the test endpoints change only when the service starts again")
		n.MetricsPort, n.TestRun, n.Broker, n.Relay, n.Stun, n.NatProbe = o.MetricsPort, o.TestRun, o.Broker, o.Relay, o.Stun, o.NatProbe
	}
	// a run already stopping ends anyway, and the next one takes the new Capacity
	if n.Capacity != o.Capacity && h.cur != nil && !h.cur.stopped {
		if smallerLimit(n.Capacity, h.cur.capacity) {
			log.Printf("host: people at once changes from %s to %s: the proxy restarts, which drops the people connected now", capacityText(o.Capacity), capacityText(n.Capacity))
		} else if n.Capacity != h.cur.capacity {
			log.Printf("host: people at once changes from %s to %s: the proxy restarts with it the first moment nobody is connected", capacityText(o.Capacity), capacityText(n.Capacity))
		}
	}
	if n.PauseOnBattery != o.PauseOnBattery || n.PauseOnMetered != o.PauseOnMetered || n.Enabled != o.Enabled || n.CapGB != o.CapGB || n.CapDay != o.CapDay || n.CapSpread != o.CapSpread {
		log.Printf("host: settings: Enabled=%v CapGB=%d CapDay=%d CapSpread=%v PauseOnBattery=%v PauseOnMetered=%v", n.Enabled, n.CapGB, n.CapDay, n.CapSpread, n.PauseOnBattery, n.PauseOnMetered)
	}
	h.cfg = n
	h.checkLimit()
	now := h.now()
	h.ledger.SetCap(now, n.CapGB, n.CapDay)
	if n.CapDay != o.CapDay { // saved at once: past.go
		if err := h.ledger.Save(h.statePath(), false); err != nil {
			log.Printf("host: could not save the totals: %v", err)
		}
	}
	h.ledger.SetSpread(n.CapSpread)
	h.checkPower(now, true)
	h.checkMetered(now)
	h.checkCap(now)
}

// setKeepLogs switches the log file, and the crash log through onKeepLogs.
func (h *Host) setKeepLogs(keep bool) {
	if h.logFile != nil {
		h.logFile.setKeep(keep)
	}
	if h.onKeepLogs != nil {
		h.onKeepLogs(keep)
	}
}

func (h *Host) runEvent(ev runEvent) {
	r := h.cur
	if r == nil || r.gen != ev.gen {
		if ev.kind == evExited && h.onRunExit != nil {
			h.onRunExit(ev.gen, ev.err)
		}
		return
	}
	switch ev.kind {
	case evStoppable:
		if !r.stoppable {
			r.stoppable = true
			h.lastErr = nil
			if h.onRunStoppable != nil {
				h.onRunStoppable(r.gen, r.proxy)
			}
			if r.stopWanted {
				h.stopRun(r)
			}
		}
	case evExited:
		if h.onRunExit != nil {
			h.onRunExit(ev.gen, ev.err)
		}
		now := h.now()
		if !r.stopped {
			if ev.err == nil {
				ev.err = errors.New("the proxy stopped by itself")
			}
			h.lastErr = ev.err
			log.Printf("host: the proxy could not run: %v (trying again in %v)", ev.err, errorRetry)
			r.stoppedAt = now
			h.notBefore = now.Add(errorRetry)
			h.detach(r)
		} else {
			h.notBefore = now.Add(h.gap)
		}
		h.retiring = append(h.retiring, r)
		h.cur = nil
	}
}

func (h *Host) tick() {
	now := h.now()
	if now.Sub(h.lastPower) >= powerPoll {
		h.checkPower(now, false)
	}
	if h.cur == nil && len(h.retiring) == 0 {
		h.countBridgeLeft(now) // no run left to report it
	}
	h.checkMetered(now)
	h.checkCap(now)
	if now.Sub(h.lastSave) >= saveEvery {
		h.lastSave = now
		if err := h.ledger.Save(h.statePath(), false); err != nil {
			log.Printf("host: could not save the totals: %v", err)
		}
	}
	if now.Sub(h.lastSummary) >= hourlySummary {
		h.lastSummary = now
		v := h.status.View()
		log.Printf("host: in the last hour %d connections ended, in %d KB, out %d KB; people now %d; NAT type %s; %s",
			h.hourConn.Swap(0), h.hourIn.Swap(0)/1000, h.hourOut.Swap(0)/1000, v.Clients, v.NAT, v.State)
	}
	// a stopped run's last traffic report comes within one summary interval; then let it go
	keep := h.retiring[:0]
	for _, r := range h.retiring {
		if now.Sub(r.stoppedAt) < 2*summaryInterval {
			keep = append(keep, r)
			continue
		}
		r.lis.mu.Lock()
		r.lis.retire()
		r.lis.mu.Unlock()
		r.disp.RemoveSnowflakeEventListener(r.lis)
		r.disp.RemoveSnowflakeEventListener(r.em)
	}
	h.retiring = keep
	// The person's pause is kept only in memory (the service manager's own state says
	// paused), so a new process would run the proxy. While paused, a recycle waits until
	// they continue: nothing runs meanwhile, so nothing more is left behind.
	if !h.userPaused {
		h.recycleIfDue(now)
	}
}

// recycleIfDue exits with code 3, so the service manager starts a clean process, when a
// stopped run never returned or the library has left too many connections open.
func (h *Host) recycleIfDue(now time.Time) {
	if r := h.cur; r != nil && r.stopped && now.Sub(r.stoppedAt) > stuckStop {
		log.Printf("host: the proxy has not stopped after %v; exiting so the service starts again cleanly", stuckStop)
		h.exitCode, h.quit = exitRecycle, true
		return
	}
	if n := h.status.View().HTTPErrors; n >= maxHTTPErrors {
		log.Printf("host: %d error answers from the broker or the NAT probe have left as many connections open; exiting so the service starts again cleanly", n)
		h.exitCode, h.quit = exitRecycle, true
	}
}

func (h *Host) checkPower(now time.Time, force bool) {
	if !force && now.Sub(h.lastPower) < powerPoll {
		return
	}
	h.lastPower = now
	if !h.cfg.PauseOnBattery {
		h.battery.Reset()
		h.batteryPaused = false
		return
	}
	onBattery, err := readPower()
	if err != nil {
		onBattery = false
	}
	was := h.batteryPaused
	h.batteryPaused = h.battery.Update(now, onBattery)
	if h.batteryPaused != was {
		if h.batteryPaused {
			log.Printf("host: on battery: paused")
		} else {
			log.Printf("host: on mains for %v: resuming", mainsSettle)
		}
	}
}

// checkMetered asks Windows how the connection is charged, at start, at a reload and at every
// tick (the call takes well under a millisecond, so no tick skips it), and pauses or resumes
// as metered.go says. With PauseOnMetered off Windows is not asked, and the page says
// "unchecked".
func (h *Host) checkMetered(now time.Time) {
	cost := CostUnchecked
	if h.cfg.PauseOnMetered {
		read := h.readHint
		if read == nil {
			read = readConnectionHint
		}
		cost = costOf(read())
	}
	if cost != h.cost && cost != CostUnchecked {
		// each new answer once, not every reading: the answer is what a person asks about later
		switch cost {
		case CostUnknown:
			log.Printf("host: Windows does not say whether this connection is metered: sharing carries on")
		case CostNoNetwork:
			log.Printf("host: Windows says this PC has no network")
		default:
			log.Printf("host: Windows says this connection is %s", cost)
		}
	}
	h.cost = cost
	h.status.setCost(cost)
	if cost == CostUnchecked {
		h.metered.Reset()
		h.meteredPaused = false
		return
	}
	was := h.meteredPaused
	h.meteredPaused = h.metered.Update(now, cost)
	if h.meteredPaused != was {
		if h.meteredPaused {
			log.Printf("host: metered connection: paused")
		} else {
			log.Printf("host: not on a metered connection for %v: resuming", meteredSettle)
		}
	}
}

func (h *Host) checkCap(now time.Time) {
	was := h.capPaused
	hit := h.ledger.CapHit(now)
	h.capPaused = hit != CapNone
	if h.capPaused != was {
		switch {
		case hit == CapDay:
			log.Printf("host: the day's share of the data cap (a thirtieth of %d GB) is used; paused until %s", h.cfg.CapGB,
				NextDayStart(now).Format("2006-01-02 15:04"))
		case hit == CapMonth:
			t, _ := h.ledger.Snapshot(now)
			log.Printf("host: data cap of %d GB reached; paused until %s", h.cfg.CapGB,
				NextPeriodStart(time.Unix(t.PeriodStart, 0).In(now.Location()), h.cfg.CapDay).Format("2006-01-02 15:04"))
		default:
			log.Printf("host: the data cap period or day started again (or the cap changed): resuming")
		}
	}
}

func (h *Host) desired() bool {
	return h.cfg.Enabled && !h.userPaused && !h.batteryPaused && !h.meteredPaused && !h.capPaused
}

// smallerLimit reports whether a run with the people-at-once limit next would let fewer people in
// than one with inForce (0 is no limit).
func smallerLimit(next, inForce uint) bool {
	return next != 0 && (inForce == 0 || next < inForce)
}

// checkLimit asks for a new run when the people-at-once setting differs from the current run's.
// A smaller limit restarts the run at once. A larger one, or no limit, waits until nobody is
// connected. It acts only on a run that can already be stopped.
// See docs/snowflake-host-design-notes.md, "Changing people at once".
func (h *Host) checkLimit() {
	r := h.cur
	if r == nil || r.stopped || !r.stoppable || h.restartWanted || h.cfg.Capacity == r.capacity {
		return
	}
	if smallerLimit(h.cfg.Capacity, r.capacity) {
		h.restartWanted = true
		return
	}
	if h.status.clientsNow() == 0 {
		log.Printf("host: nobody is connected: the proxy restarts with people at once %s", capacityText(h.cfg.Capacity))
		h.restartWanted = true
	}
}

// reconcile starts or stops the run to match what is wanted, and sets the state.
func (h *Host) reconcile() {
	now := h.now()
	if h.quit {
		return
	}
	h.checkLimit()
	want := h.desired()
	if r := h.cur; r != nil {
		if !want || h.restartWanted {
			h.stopRun(r)
		}
	} else if want && !now.Before(h.notBefore) {
		// a recycle that waited for the person's pause happens before a run starts
		if h.recycleIfDue(now); h.quit {
			return
		}
		if int(h.status.View().Starts) >= h.maxRuns {
			log.Printf("host: %d proxy runs in this process; exiting so the service starts a clean one", h.maxRuns)
			h.exitCode, h.quit = exitRecycle, true
			return
		}
		h.startRun()
	}
	h.status.setState(h.state())
}

func (h *Host) state() string {
	switch {
	case !h.cfg.Enabled:
		return StateOff
	case h.userPaused:
		return StatePausedUser
	case h.capPaused:
		return StatePausedCap
	case h.batteryPaused:
		return StatePausedBattery
	case h.meteredPaused:
		return StatePausedMetered
	case h.cur != nil && h.cur.stoppable && !h.cur.stopped:
		return StateRunning
	case h.cur == nil && h.lastErr != nil:
		return StateError
	}
	return StateStarting
}

func (h *Host) geoIP() sf.GeoIP {
	key := h.cfg.GeoIP + "|" + h.cfg.GeoIPv6
	if key == h.geoKey {
		return h.geo
	}
	h.geoKey, h.geo = "", nil
	if h.cfg.GeoIP == "" || h.cfg.GeoIPv6 == "" {
		h.geoKey = key // nothing to load: settled until the settings change
		log.Printf("host: no GeoIP files set: countries show as ??")
		return nil
	}
	dir := filepath.Dir(h.confPath)
	g, err := loadCountryLists(filepath.Join(dir, h.cfg.GeoIP), filepath.Join(dir, h.cfg.GeoIPv6))
	if err != nil {
		// the key stays unset, so the next run tries again (a list being replaced, say)
		log.Printf("host: the GeoIP files could not be read, countries show as ??: %v", err)
		return nil
	}
	// The load leaves about 90 MB of garbage (the lines read and the arrays that grew) that
	// Go would keep for itself for minutes, so a PC that shares for nobody would show a
	// program several times the size of its 14 MB of lists. Give that memory back to Windows
	// once, now. Nothing else is changed about the collector: its default suits a program
	// that is busy, and the lists are about 14 MB, so a collection is cheap either way.
	// See docs/snowflake-host-design-notes.md, "Compact country lists".
	debug.FreeOSMemory()
	h.geoKey, h.geo = key, g
	return g
}

func (h *Host) startRun() {
	cfg := h.cfg
	h.gen++
	h.restartWanted = false // this run starts with the settings in force now
	h.status.newRun()
	disp := event.NewSnowflakeEventDispatcher()
	lis := &runListener{h: h, gen: h.gen}
	em := sf.NewEventMetrics(h.upstream)
	disp.AddSnowflakeEventListener(lis)
	disp.AddSnowflakeEventListener(em)
	cdtls, err := covertdtls.ParseCovertDTLSConfigString("randomizemimic") // upstream's default
	if err != nil {
		log.Printf("host: covert DTLS settings: %v", err)
	}
	p := &sf.SnowflakeProxy{
		PollInterval:               h.pollInterval,
		Capacity:                   cfg.Capacity,
		STUNURL:                    sf.DefaultSTUNURL,
		BrokerURL:                  sf.DefaultBrokerURL,
		RelayURL:                   sf.DefaultRelayURL,
		NATProbeURL:                sf.DefaultNATProbeURL,
		NATTypeMeasurementInterval: 24 * time.Hour,
		EventDispatcher:            disp,
		RelayDomainNamePattern:     "snowflake.torproject.net$", // upstream main's default
		SummaryInterval:            summaryInterval,
		GeoIP:                      h.geoIP(),
		CovertDTLSConfig:           cdtls,
	}
	if cfg.TestRun {
		p.BrokerURL, p.RelayURL, p.STUNURL, p.NATProbeURL = cfg.Broker, cfg.Relay, cfg.Stun, cfg.NatProbe
	}
	r := &proxyRun{gen: h.gen, proxy: p, disp: disp, lis: lis, em: em, capacity: cfg.Capacity}
	h.cur = r
	log.Printf("host: starting the proxy (run %d, people at once %s)", r.gen, capacityText(cfg.Capacity))
	go func() {
		err := p.Start()
		h.runEv <- runEvent{gen: r.gen, kind: evExited, err: err}
	}()
}

func capacityText(c uint) string {
	if c == 0 {
		return "no limit"
	}
	return fmt.Sprint(c)
}

// stopRun stops a run. The library's Stop closes a channel that Start makes after it
// begins, so a run is stopped only once it has reported its NAT type (Start has made the
// channel by then); until then the stop waits.
func (h *Host) stopRun(r *proxyRun) {
	if r.stopped {
		return
	}
	if !r.stoppable {
		r.stopWanted = true
		return
	}
	h.detach(r)
	if r.proxy != nil { // nil only in the unit tests, which build runs by hand
		r.proxy.Stop()
	}
	h.restartWanted = false
	r.stopped = true
	r.stoppedAt = h.now()
	log.Printf("host: stopping the proxy (run %d)", r.gen)
}

// detach stops counting a run's client events and sets people now to 0: once a run is told
// to stop, or ends by itself, its clients are being dropped. Without this the metrics page
// would show them as connected until the next run starts (restartGap later).
func (h *Host) detach(r *proxyRun) {
	r.lis.mu.Lock()
	r.lis.stopped = true
	if n := h.status.clearClients(); n > 0 && !r.lis.retired {
		// the people dropped end now: their connections stay in the counts until the
		// run's last report counts them (PJ#83)
		h.ledger.Ended(n)
		r.lis.pending += n
	}
	r.lis.mu.Unlock()
}

// keepPending counts a run's pending connections (those that ended, or were dropped by the
// stop, and are not in a traffic report) into the totals and retires the run. Only for the
// shutdown: while the host runs, a run that never reports gives its pending back (retire).
func (h *Host) keepPending(r *proxyRun) {
	if r == nil || r.lis == nil {
		return
	}
	r.lis.mu.Lock()
	h.ledger.Keep(h.now(), r.lis.pending)
	r.lis.pending = 0
	r.lis.retire()
	r.lis.mu.Unlock()
}

// countBridgeLeft counts the bridge's bytes that no traffic report took (bridgecount.go):
// those of a run that stopped without a last report, or of the moments after it.
func (h *Host) countBridgeLeft(now time.Time) {
	bIn, bOut := bridgeBytes.take()
	if bIn == 0 && bOut == 0 {
		return
	}
	in, out := relayTraffic(0, 0, bIn, bOut)
	h.ledger.AddBytes(now, in, out, 0)
	h.hourIn.Add(in)
	h.hourOut.Add(out)
}

func (h *Host) shutdown() {
	// Save first: at a system shutdown Windows may end the process during the wait below.
	// The run's last traffic report may come during the wait; the save after it adds that.
	h.countBridgeLeft(h.now())
	if err := h.ledger.Save(h.statePath(), true); err != nil {
		log.Printf("host: could not save the totals: %v", err)
	}
	if r := h.cur; r != nil {
		h.stopRun(r)
		if r.stopped {
			// let open connections close and Start return (one poll interval)
			deadline := time.After(10 * time.Second)
		wait:
			for {
				select {
				case ev := <-h.runEv:
					if ev.gen == r.gen && ev.kind == evExited {
						break wait
					}
				case <-deadline:
					break wait
				}
			}
		}
	}
	// the process ends here: no report will come for the connections that ended with the run
	// (or are still pending from an earlier one), so they are counted now and saved with the
	// totals (PJ#241)
	h.keepPending(h.cur)
	for _, r := range h.retiring {
		h.keepPending(r)
	}
	h.status.setState(StateOff)
	h.countBridgeLeft(h.now())
	if err := h.ledger.Save(h.statePath(), false); err != nil {
		log.Printf("host: could not save the totals: %v", err)
	}
	h.stopStatus()
	log.Printf("host: stopped")
	h.logFile.Close()
}
