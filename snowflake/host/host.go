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
	"sync/atomic"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil/safelog"
	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

const (
	hostVersion     = "8"
	upstreamModule  = "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2"
	upstreamCommit  = "2a60d8d28fc4c98a76e6297332208e5ae68f46d9" // tag v2.15.5; see UPSTREAM.txt
	summaryInterval = 10 * time.Second                           // how often the library reports traffic
	tickEvery       = 10 * time.Second
	saveEvery       = time.Minute
	hourlySummary   = time.Hour

	// A late session of a stopped run hands its token to the next run, and the library can then panic.
	// See docs/snowflake-host-design-notes.md, "Gap between runs".
	restartGap = 180 * time.Second
	// A stopped run leaves a little behind (UPSTREAM.txt), so after this many the host exits for a clean process.
	maxRunsPerProcess = 50
	// The library can leave a connection open for each answer that is not a 200 (UPSTREAM.txt).
	maxHTTPErrors = 200
	// If a stopped run has not returned after this long, the host exits with code 3.
	stuckStop = 5 * time.Minute
	// A run cannot be stopped before its first NAT check ends, and that check has steps with no time limit.
	// See docs/snowflake-host-design-notes.md, "The first NAT check".
	stuckStart = 10 * time.Minute
	// The wait after a run that ended with an error or by itself.
	errorRetry = 5 * time.Minute
	// With a data cap, sharing waits once saving has failed for this long: a new process counts from the last save.
	unsavedMost = 5 * time.Minute

	exitRecycle = 3 // Windows then starts a clean process
)

// Host is the controller: the goroutine in Run owns the proxy's life, and the rest lives as long as the process.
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
	// told when sharing turns out not to be stopped, after Windows was told Paused (rereadChoice)
	changed chan struct{}
	runEv   chan runEvent

	logFile *cappedFile
	// told when a reload switches logging off or on, so that the crash log follows (main.go)
	onKeepLogs func(keep bool)
	srv        *http.Server
	srvDone    chan struct{}
	srvStop    chan struct{}
	// this run's key for the status page (statuskey.go), never logged
	statusKey string

	geo    sf.GeoIP
	geoKey string

	// owned by the controller
	gen           int
	cur           *proxyRun
	retiring      []*proxyRun
	userPaused    bool
	stoppedSince  int64  // when the person stopped (unix seconds), 0 for not known or not stopped
	freshStop     bool   // a stop made in this process whose time is not in the file yet
	stopAnew      bool   // the last stop was made while sharing was started (writeStoppedAnew)
	totalsLost    bool   // stopped because the totals were lost with a data cap set
	choiceUnread  bool   // stopped only because the file could not be asked about at the start
	choiceSaved   bool   // the data folder says what userPaused says
	choiceSaid    string // what the log last said about saving it, "" for saved
	choiceAgain   bool   // say a failure that still stands once more (sayAgain)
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
	askName       func() nameAnswer // looks the broker's name up, nil without a service
	notBefore     time.Time
	restartWanted bool
	lastErr       error
	quit          bool
	exitCode      int
	lastPower     time.Time
	lastSave      time.Time
	lastSummary   time.Time
	lastTick      time.Time
	// the numbers every account on this PC may see (summary.go), nil without a service
	putSummary  func(lines []string) error
	summaryHour int64     // the hour last looked at, 0 before the first look
	summaryLook time.Time // when that was
	summarySaid bool      // the log has said that they cannot be written
	// why sharing waits, for the same accounts (waiting.go), nil without a service; no lines removes it
	putWaiting   func(lines []string) error
	waiting      string // the reason last given to it ("" for none)
	waitingShown bool   // and that worked
	waitingSaid  bool   // the log has said that it did not
	waitingLines sayLimit
	// what the log last said about saving the totals, "" for a save that worked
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

// readConfigFile also returns the file's SHA-256: the status page shows it, so whoever wrote the file sees it was taken.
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

// NewHost starts the status page, but not the proxy. console, if not nil, gets the log too.
func NewHost(confPath string, console io.Writer) (*Host, error) {
	cfg, sum, err := readConfigFile(confPath)
	if err != nil {
		return nil, fmt.Errorf("%s: %w", confPath, err)
	}
	h := &Host{
		confPath:  confPath,
		dataDir:   dataDirOf(confPath),
		cfg:       cfg,
		status:    newStatus(),
		upstream:  sf.NewMetrics(),
		now:       time.Now,
		ctl:       make(chan string, 16),
		ask:       make(chan ctlAsk, 16),
		changed:   make(chan struct{}, 1),
		runEv:     make(chan runEvent, 16),
		srvDone:   make(chan struct{}),
		srvStop:   make(chan struct{}),
		statusKey: newStatusKey(),
		gap:       restartGap,
		startMost: stuckStart,
		maxRuns:   maxRunsPerProcess,
		tickEvery: tickEvery,
	}
	h.status.setSettings(sum)
	countBridgeTraffic() // before any run dials the bridge
	bridgeLimit.Set(cfg.RateMbit)
	if err := os.MkdirAll(h.dataDir, 0o750); err != nil {
		return nil, err
	}
	clearLeftovers(h.dataDir)
	h.openLog(console)
	now := h.now()
	if err := h.openTotals(now); err != nil {
		h.logFile.Close()
		return nil, err
	}
	page := h.openStatusPage()
	h.readChoice(now)
	go h.serveStatus(page, cfg.MetricsPort, statusRetry)
	return h, nil
}

func (h *Host) openLog(console io.Writer) {
	var err error
	h.logFile, err = newCappedFile(filepath.Join(h.dataDir, "snowflake.log"), maxLogSize, h.cfg.KeepLogs)
	var out io.Writer = h.logFile
	if console != nil {
		// the terminal first: a log that cannot be opened must not keep the lines from it
		out = io.MultiWriter(console, h.logFile)
	}
	log.SetFlags(log.LstdFlags | log.LUTC)
	log.SetOutput(&safelog.LogScrubber{Output: &logSink{out: out, st: h.status}})
	if err != nil {
		log.Printf("host: the log could not be opened, and is tried again at each line: %v", rootCause(err))
	}
}

// openTotals fails only when the totals are there and cannot be read: starting at zero would write over them and
// start the data cap again. Windows starts the service again.
func (h *Host) openTotals(now time.Time) error {
	var err error
	h.ledger, err = loadLedgerPatiently(h.statePath(), now, h.cfg.CapGB, h.cfg.CapDay, time.Sleep)
	if err != nil {
		log.Printf("host: %v", err)
	}
	if errors.Is(err, errStateUnread) {
		return err
	}
	// A settings reset can take the cap too. The damaged file stays until the stop is saved, so that every start finds it.
	if h.ledger.Lost() && (h.cfg.CapGB > 0 || stopSays(h.dataDir, resetText)) {
		h.pauseForLost()
	} else {
		h.ledger.LetGo()
	}
	h.status.setTotalsSaved(!h.ledger.Kept())
	if err := h.ledger.RecordSince(h.statePath()); err != nil {
		h.saveTotals(false) // tries again, and logs why
	}
	h.ledger.SetSpread(h.cfg.CapSpread)
	return nil
}

// openStatusPage returns nil when another program has the port. Sharing does not need the page and starts without it.
func (h *Host) openStatusPage() net.Listener {
	hc := &hostCollector{
		status:  h.status,
		ledger:  h.ledger,
		now:     h.now,
		version: hostVersion,
		commit:  upstreamCommit,
		up:      upstreamVersion(),
	}
	reg := newMetricsRegistry(h.upstream, hc, h.cfg.TestRun)
	ln, err := listenMetrics(h.cfg.MetricsPort)
	h.srv = newMetricsServer(metricsHandler(reg, h.cfg.MetricsPort, h.statusKey))
	test := ""
	if h.cfg.TestRun {
		test = "; TEST RUN: broker, relay, STUN and NAT probe on this PC's loopback address"
	}
	// no address in this line: the scrubber would hide the port with it
	log.Printf("host: SGC Labs Snowflake host %s, proxy library %s (%s), metrics on the loopback address, port %d%s",
		hostVersion, hc.up, upstreamCommit[:8], h.cfg.MetricsPort, test)
	if err != nil {
		log.Printf("host: the status page is off until its port is free: %v", err)
	}
	return ln
}

func (h *Host) statePath() string { return filepath.Join(h.dataDir, "state.json") }

// Run returns the exit code of the process once the host has ended.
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
		r.startedAt, r.stoppedAt = now, now // the PC slept: recycleIfDue counts anew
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
		h.logHour()
	}
	h.dropRetired(now)
	if !h.choiceSaved {
		h.saveChoice()
	}
	h.showWaiting()
	// A recycle waits while the person has stopped sharing, or while the totals are only in memory and nothing runs:
	// a new process would not know of a stop or of totals that could not be saved.
	if !h.userPaused && !(h.unsavedPaused && h.cur == nil) {
		h.recycleIfDue(now)
	}
}

func (h *Host) logHour() {
	v := h.status.View()
	log.Printf("host: in the last hour %d connections ended, in %d KB, out %d KB; people now %d; NAT type %s; %s",
		h.hourConn.Swap(0), h.hourIn.Swap(0)/1000, h.hourOut.Swap(0)/1000, v.Clients, v.NAT, v.State)
	// the one line a lasting failure got would otherwise roll out of the capped log
	h.sayAgain()
	if h.ledger.PastUnread() {
		log.Printf("host: the past months still cannot be read: their file is left as it is")
	}
	if unread, _ := h.ledger.DaysUnread(); unread {
		log.Printf("host: the past days still cannot be read: their file is left as it is")
	}
}

// dropRetired forgets the stopped runs whose last traffic report must have come: it does within one summary interval.
func (h *Host) dropRetired(now time.Time) {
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
}

// saveTotals tries every save there is, and has logSave say how it went.
func (h *Host) saveTotals(force bool) {
	wasUnread, _ := h.ledger.DaysUnread()
	// does nothing once it has worked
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
	h.logSave(errors.Join(sinceErr, pastErr, err))
	if note, noted := h.ledger.TakePastNote(); noted {
		logReadAgain("past months", note)
	}
	if unread, note := h.ledger.DaysUnread(); wasUnread && !unread {
		logReadAgain("past days", note)
	}
}

// logSave logs a result only when it differs from the last, so a save that fails each minute does not fill the capped log.
func (h *Host) logSave(err error) {
	said := ""
	if err != nil {
		said = err.Error()
	}
	news := said != h.saveSaid || h.saveAgain && err != nil
	if !news || !h.saveLines.ok(h.now()) {
		return
	}
	if err != nil {
		log.Printf("host: could not save the totals: %v", err)
	} else {
		log.Printf("host: the totals are saved again")
	}
	h.saveSaid, h.saveAgain = said, false
}

// logReadAgain says that a file could be read at last, or note, what was wrong with it.
func logReadAgain(what string, note error) {
	if note != nil {
		log.Printf("host: %v", note)
		return
	}
	log.Printf("host: the %s can be read again", what)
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
	h.countBridgeLeft(h.now())
	h.saveTotals(true)
	if !h.choiceSaved && !h.choiceUnread {
		h.saveChoice() // the last chance before a new process reads it
	}
	if r := h.cur; r != nil {
		h.stopRun(r)
		if r.stopped {
			h.waitForExit(r, 10*time.Second)
		}
	}
	// no traffic report will come any more, so the connections that wait for one are counted now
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

// waitForExit lets open connections close and Start return, which takes one poll interval.
func (h *Host) waitForExit(r *proxyRun, most time.Duration) {
	deadline := time.After(most)
	for {
		select {
		case ev := <-h.runEv:
			if ev.gen == r.gen && ev.kind == evExited {
				return
			}
		case <-deadline:
			return
		}
	}
}
