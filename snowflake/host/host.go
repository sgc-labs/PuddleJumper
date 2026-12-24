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
	hostVersion     = "7"
	upstreamModule  = "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2"
	upstreamCommit  = "2a60d8d28fc4c98a76e6297332208e5ae68f46d9" // tag v2.15.5; see UPSTREAM.txt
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
	// If a run has not finished its first NAT check after this long, the host exits with code
	// 3: the run can neither share nor be stopped before that, and the library's check has
	// steps with no time limit of their own. A check that ends by itself takes at most about
	// 200 s. See docs/snowflake-host-design-notes.md, "The first NAT check".
	stuckStart = 10 * time.Minute
	// After a run fails to start (an error from the library), wait this long before retrying.
	errorRetry = 5 * time.Minute
	// With a data cap set, sharing waits once the totals could not be saved for this long. The next
	// process would count from the last save, so what is shared meanwhile could be shared twice.
	unsavedMost = 5 * time.Minute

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

	ctl chan string
	ask chan ctlAsk
	// told when the host itself finds that sharing is not stopped, after a start that took
	// it as stopped (rereadChoice): the service loop has told Windows Paused
	changed chan struct{}
	runEv   chan runEvent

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
	gen        int
	cur        *proxyRun
	retiring   []*proxyRun
	userPaused bool
	// the person's Stop sharing, kept through a restart (choice.go): when they stopped (unix
	// seconds, 0 not known or not stopped), whether the data folder says what userPaused says,
	// and what the log last said about saving it ("" for saved)
	stoppedSince  int64
	freshStop     bool // a stop made in this process whose time is not in the file yet
	stopAnew      bool // the last stop was made while sharing was started (writeStoppedAnew)
	totalsLost    bool // stopped because the totals were lost with a data limit set (choice.go)
	choiceUnread  bool // stopped only because the file could not be asked about at the start
	choiceSaved   bool
	choiceSaid    string
	choiceAgain   bool // say a failure that still stands once more (sayAgain)
	choiceLines   sayLimit
	heldLines     sayLimit // a Continue that does not end the stop (startHeld)
	batteryPaused bool
	meteredPaused bool
	capPaused     bool
	unsavedPaused bool      // the totals cannot be saved, with a data cap set (checkUnsaved)
	unsavedSince  time.Time // the first failed save of state.json in a row, zero for none
	battery       batteryDebounce
	metered       meteredDebounce
	cost          string // the last answer about the connection's cost (metered.go)
	network       networkWatch
	name          nameWatch
	askName       func() nameAnswer // looks the broker's name up (brokername.go); nil without a service
	notBefore     time.Time
	restartWanted bool
	lastErr       error
	quit          bool
	exitCode      int
	lastPower     time.Time
	lastSave      time.Time
	lastSummary   time.Time
	lastTick      time.Time
	// the numbers every account on this PC may see (summary.go): nil without a service
	putSummary  func(lines []string) error
	summaryHour int64     // the hour last looked at, 0 before the first look
	summaryLook time.Time // when that was
	summarySaid bool      // the log has said that they cannot be written
	// why sharing waits, for the same accounts (waiting.go): nil without a service. The lines are
	// the value's text, none to remove it
	putWaiting   func(lines []string) error
	waiting      string // the reason last given to it ("" for none)
	waitingShown bool   // and that worked
	waitingSaid  bool   // the log has said that it did not
	waitingLines sayLimit
	// what the log last said about saving the totals ("" for a save that worked): said once,
	// until it changes (saveTotals, PuddleJumper#273)
	saveSaid  string
	saveAgain bool // say a failure that still stands once more (sayAgain)
	saveLines sayLimit
	// what the log last said about sharing that waits for a save (checkUnsaved)
	waitSaid  bool
	waitLines sayLimit

	hourConn, hourIn, hourOut atomic.Int64

	// tests only
	pollInterval   time.Duration                       // 0: upstream's default
	gap            time.Duration                       // restartGap unless a test shortens it
	startMost      time.Duration                       // stuckStart unless a test shortens it
	tickEvery      time.Duration                       // tickEvery unless a test shortens it
	maxRuns        int                                 // maxRunsPerProcess unless a test changes it
	onClientEvent  func(gen int, connected bool)       // every client event, before filtering
	onRunExit      func(gen int, err error)            // when a run's Start returns
	onRunStoppable func(gen int, p *sf.SnowflakeProxy) // when a run can be stopped
	readHint       func() (connectionHint, error)      // readConnectionHint unless a test fakes Windows' answer
}

type proxyRun struct {
	gen       int
	proxy     *sf.SnowflakeProxy
	disp      event.SnowflakeEventDispatcher
	lis       *runListener
	em        *sf.EventMetrics
	startedAt time.Time
	stoppable bool
	stopped   bool
	stoppedAt time.Time
	capacity  uint // the people at once this run was started with (0: no limit); the library cannot change it while it runs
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
		ctl: make(chan string, 16), ask: make(chan ctlAsk, 16), changed: make(chan struct{}, 1), runEv: make(chan runEvent, 16), gap: restartGap, startMost: stuckStart, maxRuns: maxRunsPerProcess, tickEvery: tickEvery}
	h.status.setSettings(sum)
	countBridgeTraffic() // before any run dials the bridge
	bridgeLimit.Set(cfg.RateMbit)
	h.dataDir = dataDirOf(confPath)
	if err := os.MkdirAll(h.dataDir, 0o750); err != nil {
		return nil, err
	}
	clearLeftovers(h.dataDir)
	var logErr error
	h.logFile, logErr = newCappedFile(filepath.Join(h.dataDir, "snowflake.log"), maxLogSize, cfg.KeepLogs)
	var out io.Writer = h.logFile
	if console != nil {
		out = io.MultiWriter(console, h.logFile) // a log that cannot be opened must not keep the lines from the terminal
	}
	log.SetFlags(log.LstdFlags | log.LUTC)
	log.SetOutput(&safelog.LogScrubber{Output: &logSink{out: out, st: h.status}})
	if logErr != nil {
		log.Printf("host: the log could not be opened, and is tried again at each line: %v", rootCause(logErr))
	}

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
	if h.ledger.Lost() && (cfg.CapGB > 0 || stopSays(h.dataDir, resetText)) { // a reset can take the limit too
		h.pauseForLost() // before the damaged file is put aside: until then every start finds it
	} else {
		h.ledger.LetGo()
	}
	h.status.setTotalsSaved(!h.ledger.Kept())
	if err := h.ledger.RecordSince(h.statePath()); err != nil {
		h.saveTotals(false) // once more, and it says why, on the page too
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
	h.readChoice(now)
	go h.serveStatus(ln, cfg.MetricsPort, statusRetry)
	return h, nil
}

// statusRetry is how often the host tries again for a status page port that was taken.
var statusRetry = 5 * time.Second

// serveStatus serves the status page until stopStatus, first waiting for the port when
// ln is nil and for the key to be saved. A page that stops by itself is served again.
func (h *Host) serveStatus(ln net.Listener, port int, retry time.Duration) {
	defer close(h.srvDone)
	// The key is saved before the page serves anyone: until it is, nobody could send it.
	saved := h.saveKey(true)
	var lines sayLimit
	say := ln == nil || !saved // that the page is on: only after a line that it is not
	for {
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
		if say {
			log.Printf("host: the status page is on")
		}
		err := h.srv.Serve(ln) // closes ln
		if err == nil || errors.Is(err, http.ErrServerClosed) {
			return
		}
		if say = lines.ok(time.Now()); say {
			log.Printf("host: the status page stopped, and is tried again: %v", rootCause(err))
		}
		ln = nil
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

// ctlAsk is a command whose sender waits until the controller has taken it.
type ctlAsk struct {
	cmd  string
	done chan bool
}

// Ask sends a command as Control does; the channel it returns gives, once the controller has
// taken it, whether sharing is stopped: for "pause" and "continue", once the choice is in the
// data folder, or could not be put there (choice.go). It is still stopped after a "continue" that
// may not end the stop (startHeld). "state" only asks.
// A controller that has ended never answers.
func (h *Host) Ask(cmd string) <-chan bool {
	done := make(chan bool, 1)
	h.ask <- ctlAsk{cmd: cmd, done: done}
	return done
}

// Changed is told when the host itself finds that sharing is not stopped after a start that
// took it as stopped; the service loop then asks ("state") and tells Windows.
func (h *Host) Changed() <-chan struct{} { return h.changed }

// readChoice reads, once, as the host starts, whether the person stopped sharing (choice.go).
// The log's own "paused" line follows the start line, as after a pause, so that whoever reads
// the log sees a start that did not share.
func (h *Host) readChoice(now time.Time) {
	if h.totalsLost { // pauseForLost has just made it so, and said whether it is in the folder
		log.Printf("host: paused")
		h.status.setChoice(h.choiceSaved, 0)
		return
	}
	stopped, since, err := readStopped(h.dataDir, now)
	h.totalsLost = stopped && err == nil && stoppedForLost(h.dataDir)
	h.userPaused, h.stoppedSince, h.choiceSaved, h.choiceUnread = stopped, since, err == nil, err != nil
	if err != nil {
		h.choiceSaid = err.Error()
		log.Printf("host: whether sharing was stopped could not be read, so it is taken as stopped: %v", err)
	}
	if stopped {
		log.Printf("host: paused")
	}
	h.status.setChoice(h.choiceSaved, h.stoppedSince)
}

// pauseForLost stops sharing because the totals were lost with a data limit set (state.go), until
// the person starts it. Call it as the host starts. The damaged file is let go once the stop is in
// the data folder; until then each save of the choice tries again (saveChoice). A stop that says the
// settings were reset is left as it is, for that is to be known first: sharing waits already, and the
// damaged file stays in its place, so a later start finds it again unless sharing was started.
func (h *Host) pauseForLost() {
	if stopSays(h.dataDir, resetText) {
		return
	}
	log.Printf("host: how much of the data limit is used is not known any more: sharing waits until it is started")
	h.userPaused, h.totalsLost, h.stoppedSince = true, true, 0
	h.saveChoice()
}

// rereadChoice asks again whether sharing was stopped, after a start that could not tell
// (readChoice). That doubt is never written down as the person's stop: it is asked again at
// every tick until Windows answers, and the answer is taken, either way. A stop the person makes
// meanwhile ends the doubt; a start does only if the file may be ended by one (startHeld).
func (h *Host) rereadChoice() {
	stopped, since, err := readStopped(h.dataDir, h.now())
	if err != nil {
		if h.choiceAgain && h.choiceLines.ok(h.now()) { // each hour, and when logs come on
			log.Printf("host: whether sharing was stopped still cannot be read, so it stays stopped: %v", err)
			h.choiceAgain = false
		}
		return
	}
	h.choiceUnread, h.choiceSaved, h.choiceSaid = false, true, ""
	h.userPaused, h.stoppedSince = stopped, since
	h.totalsLost = stopped && stoppedForLost(h.dataDir)
	if stopped {
		log.Printf("host: whether sharing was stopped can be read now: it was")
	} else {
		log.Printf("host: whether sharing was stopped can be read now: it was not")
		log.Printf("host: resumed")
		select { // Windows was told Paused
		case h.changed <- struct{}{}:
		default:
		}
	}
	h.status.setChoice(true, since)
}

// StartStopped is the start argument "stopped" (choice.go): the person's Stop sharing, asked
// for while the service was not running. Call it before Run.
func (h *Host) StartStopped() { h.command("pause") }

// AfterRun keeps a pause or continue that the controller never took because it had ended
// (a recycle, say, decided as the control came): without it the next process would not know
// of it. Call it only once Run has returned; it writes only the file, since the log is closed.
func (h *Host) AfterRun(cmd string) error {
	switch cmd {
	case "pause":
		if !h.userPaused {
			return writeStoppedAnew(h.dataDir, h.now().Unix(), true)
		}
		return writeStopped(h.dataDir, h.now().Unix(), false)
	case "continue":
		return clearStopped(h.dataDir) // not one that says the settings were reset
	}
	return nil
}

// sayAgain has a save of the totals, of the choice or of the reason for the other accounts that is
// still failing said once more, at its next try.
func (h *Host) sayAgain() { h.saveAgain, h.choiceAgain, h.waitingSaid = true, true, false }

// sayLimit keeps the lines about one thing that keeps changing to a few an hour: a save
// that fails and works by turns would otherwise write two lines each time, and push the
// start and stop lines out of the capped log.
type sayLimit struct {
	from time.Time
	n    int
}

const maxSaidAnHour = 6

// ok says whether one more line may be written now, and counts it.
func (s *sayLimit) ok(now time.Time) bool {
	if now.Before(s.from) || now.Sub(s.from) >= time.Hour {
		s.from, s.n = now, 0
	}
	if s.n >= maxSaidAnHour {
		return false
	}
	s.n++
	return true
}

// Stopped says whether the person has stopped sharing. Call it before Run.
func (h *Host) Stopped() bool { return h.userPaused }

// saveChoice puts the person's choice in the data folder: the file is there while they have
// stopped sharing, and not there otherwise. A failure does not undo the choice, which holds
// for this process; it is logged once, shown on the status page (choice_saved 0) and tried
// again at every tick and as the host ends.
func (h *Host) saveChoice() {
	if h.choiceUnread {
		h.rereadChoice()
		return
	}
	var err error
	if h.totalsLost {
		if err = writeStoppedLost(h.dataDir); err == nil {
			h.freshStop = false
			h.ledger.LetGo()
		}
	} else if h.userPaused {
		write := writeStopped
		if h.stopAnew {
			write = writeStoppedAnew
		}
		if err = write(h.dataDir, h.stoppedSince, h.freshStop); err == nil {
			h.freshStop = false
		}
	} else {
		err = clearStopped(h.dataDir)
	}
	said := ""
	if err != nil {
		said = err.Error()
	}
	// what was not said for the limit is said at a later try, so the last line is true
	if (said != h.choiceSaid || h.choiceAgain && err != nil) && h.choiceLines.ok(h.now()) {
		if err != nil {
			log.Printf("host: this choice is not kept through a restart yet: %v", err)
		} else {
			log.Printf("host: this choice is kept through a restart")
		}
		h.choiceSaid, h.choiceAgain = said, false
	}
	h.choiceSaved = err == nil
	h.status.setChoice(h.choiceSaved, h.stoppedSince)
}

// Run is the controller loop. It returns the process exit code.
func (h *Host) Run() int {
	tick := time.NewTicker(h.tickEvery)
	defer tick.Stop()
	now := h.now()
	h.lastSave, h.lastSummary = now, now
	h.checkPower(now, true)
	h.checkConnection(now)
	h.checkCap(now)
	h.checkUnsaved(now)
	h.showWaiting()
	h.reconcile()
	for !h.quit {
		select {
		case c := <-h.ctl:
			h.command(c)
		case a := <-h.ask:
			h.command(a.cmd)
			a.done <- h.userPaused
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
	defer h.showWaiting()
	switch c {
	case "pause":
		if !h.userPaused {
			log.Printf("host: paused")
		}
		if !h.userPaused || h.choiceUnread {
			h.stoppedSince, h.freshStop, h.stopAnew = h.now().Unix(), true, !h.userPaused
		}
		h.userPaused, h.choiceUnread = true, false
		h.saveChoice()
	case "continue":
		if h.userPaused {
			if err := startHeld(h.dataDir); err != nil {
				if h.heldLines.ok(h.now()) {
					log.Printf("host: sharing stays stopped: %v", err)
				}
				return
			}
			log.Printf("host: resumed")
		}
		h.userPaused, h.stoppedSince, h.freshStop, h.choiceUnread, h.totalsLost = false, 0, false, false, false
		h.ledger.LetGo() // the person has chosen: a damaged totals file has nothing more to say
		h.saveChoice()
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
	// endpoints in it wait for the next start (Puddle Jumper's Settings never changes those)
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
	if n.PauseOnBattery != o.PauseOnBattery || n.PauseOnMetered != o.PauseOnMetered || n.Enabled != o.Enabled || n.CapGB != o.CapGB || n.CapDay != o.CapDay || n.CapSpread != o.CapSpread || n.RateMbit != o.RateMbit {
		log.Printf("host: settings: Enabled=%v CapGB=%d CapDay=%d CapSpread=%v RateMbit=%d PauseOnBattery=%v PauseOnMetered=%v", n.Enabled, n.CapGB, n.CapDay, n.CapSpread, n.RateMbit, n.PauseOnBattery, n.PauseOnMetered)
	}
	h.cfg = n
	bridgeLimit.Set(n.RateMbit) // holds at once, for the people connected now too
	h.checkLimit()
	now := h.now()
	h.ledger.SetCap(now, n.CapGB, n.CapDay)
	if n.CapDay != o.CapDay { // saved at once: past.go
		h.saveTotals(false)
	}
	h.ledger.SetSpread(n.CapSpread)
	h.checkPower(now, true)
	h.checkConnection(now)
	h.checkCap(now)
	h.checkUnsaved(now)
}

// setKeepLogs switches the log file, and the crash log through onKeepLogs.
func (h *Host) setKeepLogs(keep bool) {
	if h.logFile != nil {
		h.logFile.setKeep(keep)
	}
	if keep {
		h.sayAgain() // what was said while logs were off went nowhere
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
			// if it is not wanted by now, reconcile, which follows every event, stops it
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
	if r := h.cur; r != nil && !h.lastTick.IsZero() && elapsed(h.lastTick, now) > networkSlept {
		r.startedAt, r.stoppedAt = now, now // the PC slept: recycleIfDue counts from here again
	}
	h.lastTick = now
	if now.Sub(h.lastPower) >= powerPoll {
		h.checkPower(now, false)
	}
	if h.cur == nil && len(h.retiring) == 0 {
		h.countBridgeLeft(now) // no run left to report it
	}
	h.checkConnection(now)
	h.checkCap(now)
	h.checkName(now)
	h.writeSummary(now)
	if now.Sub(h.lastSave) >= saveEvery {
		h.lastSave = now
		h.saveTotals(false)
	}
	h.checkUnsaved(now)
	if now.Sub(h.lastSummary) >= hourlySummary {
		h.lastSummary = now
		v := h.status.View()
		log.Printf("host: in the last hour %d connections ended, in %d KB, out %d KB; people now %d; NAT type %s; %s",
			h.hourConn.Swap(0), h.hourIn.Swap(0)/1000, h.hourOut.Swap(0)/1000, v.Clients, v.NAT, v.State)
		// each hour: the one line a lasting failure got would otherwise roll out of the capped log
		h.sayAgain()
		if h.ledger.PastUnread() {
			log.Printf("host: the past months still cannot be read: their file is left as it is")
		}
		if unread, _ := h.ledger.DaysUnread(); unread {
			log.Printf("host: the past days still cannot be read: their file is left as it is")
		}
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
	if !h.choiceSaved {
		h.saveChoice()
	}
	h.showWaiting()
	// While the person has stopped sharing, a recycle waits until they continue: nothing runs
	// meanwhile, so nothing more is left behind, and a stop that could not be saved
	// (saveChoice) is not lost to a new process. A start that could not be saved does not
	// hold a recycle back, which is how a run that is stuck ends: the next process may then
	// start stopped, the safe way round, and the person starts sharing again.
	// Totals that are only in memory wait for a save in the same way, once nothing runs.
	if !h.userPaused && !(h.unsavedPaused && h.cur == nil) {
		h.recycleIfDue(now)
	}
}

// saveTotals saves the totals, the past months and the last days (Ledger.Save) and logs what came
// of it only when that differs from the last time: a save that fails every minute is one line, not
// 1,440 a day pushing the start and stop lines out of the capped log, and the save that works again
// is said too (a few lines an hour at most: sayLimit). A file of past months or days that is there
// and cannot be read is not a failed save (nothing is written to it meanwhile): NewHost said so
// once, in the reading's own words, and what comes of reading it at last is said once here
// (PuddleJumper#273).
func (h *Host) saveTotals(force bool) {
	wasUnread, _ := h.ledger.DaysUnread()
	// totals whose making could not be recorded at the start (NewHost): it does nothing for others
	sinceErr := h.ledger.RecordSince(h.statePath())
	pastErr, err := h.ledger.save(h.statePath(), force)
	h.status.setTotalsSaved(err == nil && !h.ledger.Kept())
	if err == nil {
		h.unsavedSince = time.Time{}
	} else {
		sinceErr = nil // it tried the same save first
		if h.unsavedSince.IsZero() {
			h.unsavedSince = h.now()
		}
	}
	err = errors.Join(sinceErr, pastErr, err)
	said := ""
	if err != nil {
		said = err.Error()
	}
	if (said != h.saveSaid || h.saveAgain && err != nil) && h.saveLines.ok(h.now()) {
		if err != nil {
			log.Printf("host: could not save the totals: %v", err)
		} else {
			log.Printf("host: the totals are saved again")
		}
		h.saveSaid, h.saveAgain = said, false
	}
	if note, noted := h.ledger.TakePastNote(); noted {
		if note != nil {
			log.Printf("host: %v", note)
		} else {
			log.Printf("host: the past months can be read again")
		}
	}
	if unread, note := h.ledger.DaysUnread(); wasUnread && !unread {
		if note != nil {
			log.Printf("host: %v", note)
		} else {
			log.Printf("host: the past days can be read again")
		}
	}
}

// recycleIfDue exits with code 3, so the service manager starts a clean process, when a run's
// first NAT check never ends, a stopped run never returned, or the library has left too many
// connections open.
func (h *Host) recycleIfDue(now time.Time) {
	if r := h.cur; r != nil && r.stopped && now.Sub(r.stoppedAt) > stuckStop {
		log.Printf("host: the proxy has not stopped after %v; exiting so the service starts again cleanly", stuckStop)
		h.exitCode, h.quit = exitRecycle, true
		return
	}
	if r := h.cur; r != nil && !r.stoppable && !r.stopped && now.Sub(r.startedAt) > h.startMost {
		log.Printf("host: the first NAT check has not finished after %v; exiting so the service starts again cleanly", h.startMost)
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

// checkConnection asks Windows about the connection, at start, at a reload and at every tick (the
// call takes well under a millisecond, so no tick skips it): how it is charged (checkMetered),
// and whether there is a network at all (checkNetwork).
func (h *Host) checkConnection(now time.Time) {
	read := h.readHint
	if read == nil {
		read = readConnectionHint
	}
	hint, err := read()
	h.checkMetered(now, hint, err)
	h.checkNetwork(now, hint, err)
}

// checkMetered pauses or resumes as metered.go says. With PauseOnMetered off the cost is not
// looked at, and the page says "unchecked".
func (h *Host) checkMetered(now time.Time, hint connectionHint, err error) {
	cost := CostUnchecked
	if h.cfg.PauseOnMetered {
		cost = costOf(hint, err)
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

// checkUnsaved has sharing wait while the totals cannot be saved and a data cap is set (unsavedMost).
// The save is tried again each minute, and sharing goes on by itself once it works.
func (h *Host) checkUnsaved(now time.Time) {
	// by Go's own clock: a PC's clock that is set forward makes no five minutes of one failed save
	h.unsavedPaused = h.cfg.CapGB > 0 && !h.unsavedSince.IsZero() && now.Sub(h.unsavedSince) >= unsavedMost
	// what was not said for the limit is said at a later look, so the last line is true
	if h.unsavedPaused == h.waitSaid || !h.waitLines.ok(now) {
		return
	}
	h.waitSaid = h.unsavedPaused
	if h.unsavedPaused {
		log.Printf("host: the totals could not be saved for %v, with a data cap set: paused until they are", unsavedMost)
	} else {
		log.Printf("host: sharing no longer waits for the totals to be saved: resuming")
	}
}

func (h *Host) checkCap(now time.Time) {
	was := h.capPaused
	hit := h.ledger.CapHit(now)
	if h.ledger.TakeFollowed() {
		log.Printf("host: the clock was ahead and has been put right: the totals follow it, and what was counted stays")
	}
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
	return h.cfg.Enabled && !h.userPaused && !h.batteryPaused && !h.meteredPaused && !h.capPaused && !h.unsavedPaused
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
	case h.totalsLost:
		return StatePausedTotals
	case h.userPaused:
		return StatePausedUser
	case h.capPaused:
		return StatePausedCap
	case h.unsavedPaused:
		return StatePausedUnsaved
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
	if h.network.settled(h.now()) {
		h.network.away = false // and does its checks with the network there
	}
	h.name.seen = false // a block that an earlier run saw (brokername.go)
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
	r := &proxyRun{gen: h.gen, proxy: p, disp: disp, lis: lis, em: em, startedAt: h.now(), capacity: cfg.Capacity}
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
// channel by then). Until then this does nothing, and nothing is noted either: reconcile asks
// again after every event, so a stop taken back meanwhile is forgotten.
func (h *Host) stopRun(r *proxyRun) {
	if r.stopped || !r.stoppable {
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
	h.saveTotals(true)
	if !h.choiceSaved && !h.choiceUnread {
		h.saveChoice() // the last chance before a new process reads it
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
	h.saveTotals(false)
	h.stopStatus()
	log.Printf("host: stopped")
	h.logFile.Close()
}
