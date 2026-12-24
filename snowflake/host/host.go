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
	"net/http"
	"os"
	"path/filepath"
	"runtime/debug"
	"strings"
	"sync/atomic"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil/safelog"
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

const (
	evStoppable = iota
	evExited
)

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

func (h *Host) statePath() string { return filepath.Join(h.dataDir, "state.json") }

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

func (h *Host) desired() bool {
	return h.cfg.Enabled && !h.userPaused && !h.batteryPaused && !h.meteredPaused && !h.capPaused && !h.unsavedPaused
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
