// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"fmt"
	"log"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/event"
	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

// A host without a proxy run: the decisions only.
func testHost(t *testing.T, conf string, now time.Time) *Host {
	t.Helper()
	dir := t.TempDir()
	path := filepath.Join(dir, "snowflake.conf")
	if err := os.WriteFile(path, []byte(conf), 0o600); err != nil {
		t.Fatal(err)
	}
	cfg, sum, err := readConfigFile(path)
	if err != nil {
		t.Fatal(err)
	}
	h := &Host{confPath: path, dataDir: dir, cfg: cfg, status: newStatus(), now: func() time.Time { return now },
		ledger: NewLedger(now, cfg.CapGB, cfg.CapDay), gap: restartGap, startMost: stuckStart, maxRuns: maxRunsPerProcess,
		readHint: func() (connectionHint, error) { return connectionHint{Level: 3}, nil }} // never this PC's own network
	h.ledger.SetSpread(cfg.CapSpread)
	h.status.setSettings(sum)
	return h
}

func TestHostRecyclesAfterHTTPErrors(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	for i := 0; i < maxHTTPErrors-1; i++ {
		h.status.httpError()
	}
	h.tick()
	if h.quit {
		t.Fatalf("quit after %d error answers", maxHTTPErrors-1)
	}
	h.status.httpError()
	h.tick()
	if !h.quit || h.exitCode != exitRecycle {
		t.Fatalf("after %d error answers: quit %v, exit code %d", maxHTTPErrors, h.quit, h.exitCode)
	}
}

func TestHostCapPauses(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nCapGB=1\nCapDay=15\n", now)
	h.ledger.Add(now, 500000, 499999, 3)
	h.checkCap(now)
	if h.capPaused || !h.desired() || h.state() != StateStarting {
		t.Fatalf("under the cap: paused %v, state %s", h.capPaused, h.state())
	}
	h.ledger.Add(now, 1, 0, 0)
	h.checkCap(now)
	if !h.capPaused || h.desired() || h.state() != StatePausedCap {
		t.Fatalf("at the cap: paused %v, state %s", h.capPaused, h.state())
	}
	// the user's pause shows first; "off" before everything
	h.userPaused = true
	if h.state() != StatePausedUser {
		t.Fatalf("state %s", h.state())
	}
	h.cfg.Enabled = false
	if h.state() != StateOff {
		t.Fatalf("state %s", h.state())
	}
	h.cfg.Enabled, h.userPaused = true, false
	// the period starts again at local midnight on the 15th
	next := time.Date(2026, 12, 15, 0, 0, 0, 0, time.Local)
	h.checkCap(next.Add(-time.Second))
	if !h.capPaused {
		t.Fatal("released early")
	}
	h.checkCap(next)
	if h.capPaused || !h.desired() {
		t.Fatal("not released on CapDay")
	}
}

// The cap spread across the month: the day's share pauses the proxy until local midnight,
// the month's cap still holds, and the controller says "paused_cap" for both.
func TestHostCapSpreadPauses(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nCapGB=30\nCapDay=1\nCapSpread=1\n", now) // a day's share is 1,000,000 KB
	h.ledger.Add(now, 600000, 399999, 3)
	h.checkCap(now)
	if h.capPaused || !h.desired() {
		t.Fatalf("1 KB under the day's share: paused %v", h.capPaused)
	}
	h.ledger.Add(now, 0, 1, 0)
	h.checkCap(now)
	if !h.capPaused || h.desired() || h.state() != StatePausedCap {
		t.Fatalf("at the day's share: paused %v, state %s", h.capPaused, h.state())
	}
	midnight := time.Date(2026, 12, 11, 0, 0, 0, 0, time.Local)
	h.checkCap(midnight.Add(-time.Second))
	if !h.capPaused {
		t.Fatal("released before midnight")
	}
	h.checkCap(midnight)
	if h.capPaused || !h.desired() {
		t.Fatal("not released at local midnight")
	}
	// a reload that switches it off releases at once; one that switches it on pauses at once
	now = midnight
	h.now = func() time.Time { return now }
	h.ledger.Add(now, 1000000, 0, 0)
	h.checkCap(now)
	if !h.capPaused {
		t.Fatal("not paused again the next day")
	}
	if err := os.WriteFile(h.confPath, []byte("MetricsPort=9981\nCapGB=30\nCapDay=1\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	h.reload()
	if h.capPaused || h.cfg.CapSpread {
		t.Fatalf("switching the spread off did not release: paused %v", h.capPaused)
	}
	if err := os.WriteFile(h.confPath, []byte("MetricsPort=9981\nCapGB=30\nCapDay=1\nCapSpread=1\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	h.reload()
	if !h.capPaused || !h.cfg.CapSpread || h.state() != StatePausedCap {
		t.Fatalf("switching the spread on did not pause: paused %v, state %s", h.capPaused, h.state())
	}
}

func TestHostReload(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nCapacity=10\n", now)
	write := func(s string) {
		if err := os.WriteFile(h.confPath, []byte(s), 0o600); err != nil {
			t.Fatal(err)
		}
	}
	sumOf := func(s string) string { b := sha256.Sum256([]byte(s)); return hex.EncodeToString(b[:]) }
	if got := h.status.View().Settings; got != sumOf("MetricsPort=9981\nCapacity=10\n") {
		t.Fatalf("the page does not show the hash of the file read at start: %q", got)
	}
	// a refused file keeps the settings in force, and the page keeps the old file's hash
	write("MetricsPort=9981\nCapacity=500\n")
	h.reload()
	if got := h.status.View().Settings; h.cfg.Capacity != 10 || got != sumOf("MetricsPort=9981\nCapacity=10\n") {
		t.Fatalf("a refused file changed Capacity to %d or the hash to %q", h.cfg.Capacity, got)
	}
	// the port and the test switch change only at a restart
	write("MetricsPort=9990\nCapacity=10\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\n" +
		"Stun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/\n")
	h.reload()
	if h.cfg.MetricsPort != 9981 || h.cfg.TestRun || h.cfg.Broker != "" {
		t.Fatalf("reload changed the port or the test switch: %+v", h.cfg)
	}
	// the cap applies at once
	write("MetricsPort=9981\nCapacity=10\nCapGB=1\n")
	h.ledger.Add(now, 1000000, 0, 0)
	h.reload()
	if !h.capPaused || h.state() != StatePausedCap {
		t.Fatalf("a new cap did not pause: %s", h.state())
	}
	if got := h.status.View().Settings; got != sumOf("MetricsPort=9981\nCapacity=10\nCapGB=1\n") {
		t.Fatalf("a file that was taken does not show its hash: %q", got)
	}
	// a new Capacity with no run in progress needs no restart
	write("MetricsPort=9981\nCapacity=3\nCapGB=1\n")
	h.reload()
	if h.cfg.Capacity != 3 || h.restartWanted {
		t.Fatalf("Capacity %d, restart %v", h.cfg.Capacity, h.restartWanted)
	}
	// with a run that is already stopping, the next run takes it: no second restart
	h.cur = &proxyRun{gen: 1, stopped: true}
	write("MetricsPort=9981\nCapacity=4\nCapGB=1\n")
	h.reload()
	if h.restartWanted {
		t.Fatal("a Capacity change while the run was stopping asked for another restart")
	}
	// with a run that can be stopped, it restarts it (5 is fewer than the run's no limit)
	h.cur = &proxyRun{gen: 1, stoppable: true}
	write("MetricsPort=9981\nCapacity=5\nCapGB=1\n")
	h.reload()
	if !h.restartWanted {
		t.Fatal("a Capacity change during a run did not ask for a restart")
	}
}

// A reload that switches KeepLogs off closes the log (and tells the crash log) before the page shows the new hash,
// and writes nothing more until it is on again. The totals are not touched.
func TestHostReloadSwitchesLogs(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	logPath := filepath.Join(h.dataDir, "snowflake.log")
	var err error
	if h.logFile, err = newCappedFile(logPath, maxLogSize, true); err != nil {
		t.Fatal(err)
	}
	var told []bool
	h.onKeepLogs = func(keep bool) { told = append(told, keep) }
	write := func(s string) {
		if err := os.WriteFile(h.confPath, []byte(s), 0o600); err != nil {
			t.Fatal(err)
		}
	}
	old := log.Writer()
	log.SetOutput(h.logFile)
	t.Cleanup(func() { log.SetOutput(old) })

	h.reload() // the same file: nothing is switched
	if len(told) != 0 {
		t.Fatalf("a reload that changed nothing told the crash log: %v", told)
	}
	write("MetricsPort=9981\nKeepLogs=0\n")
	h.reload()
	if h.cfg.KeepLogs || len(told) != 1 || told[0] {
		t.Fatalf("KeepLogs=0: %+v, told %v", h.cfg, told)
	}
	if err := os.Remove(logPath); err != nil { // not while the file is open
		t.Fatalf("the log was still open after the reload: %v", err)
	}
	log.Print("written while off")
	if _, err := os.Stat(logPath); err == nil {
		t.Fatal("the log was written while off")
	}
	write("MetricsPort=9981\n")
	h.reload()
	if !h.cfg.KeepLogs || len(told) != 2 || !told[1] {
		t.Fatalf("KeepLogs back on: %+v, told %v", h.cfg, told)
	}
	got, _ := os.ReadFile(logPath)
	if !strings.Contains(string(got), "logs are on again") || strings.Contains(string(got), "written while off") {
		t.Fatalf("the log after switching on:\n%s", got)
	}
	h.logFile.Close()
}

// People now goes to 0 as soon as a run is told to stop or ends by itself, and that run's
// later client events are not counted.
func TestHostPeopleNowClearedWhenRunEnds(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	for _, how := range []string{"stopped", "ended by itself"} {
		h := testHost(t, "MetricsPort=9981\n", now)
		h.runEv = make(chan runEvent, 4)
		h.status.newRun()
		lis := &runListener{h: h, gen: 1}
		h.cur = &proxyRun{gen: 1, lis: lis, stoppable: true}
		lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
		lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
		lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
		lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
		h.status.setState(h.state())
		if v := h.status.View(); v.Clients != 2 || v.State != StateRunning {
			t.Fatalf("%s: people now %d in state %s before, want 2 and running", how, v.Clients, v.State)
		}
		if how == "stopped" {
			h.detach(h.cur) // what stopRun does before the library's Stop
			h.cur.stopped = true
		} else {
			h.runEvent(runEvent{gen: 1, kind: evExited})
		}
		h.status.setState(h.state()) // starting (the restart gap) or error
		if v := h.status.View(); v.Clients != 0 || v.State == StateRunning {
			t.Fatalf("%s: people now %d in state %s, want 0", how, v.Clients, v.State)
		}
		lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
		lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
		lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
		if c := h.status.View().Clients; c != 0 {
			t.Fatalf("%s: a late event of the ended run counted: %d", how, c)
		}
	}
}

// Today never dips: a connection that ends is in neither people now nor a report yet, so the ledger holds it as pending
// through a stop and the last report. A run retired without its last report gives its pending back.
func TestHostTodayNeverDipsWhenAConnectionEnds(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.runEv = make(chan runEvent, 4)
	today := func(want int64, when string) {
		t.Helper()
		tot, _ := h.ledger.Shown(now)
		if got := tot.DayConn + h.status.clientsNow(); got != want || tot.MonthConn != tot.DayConn {
			t.Fatalf("%s: Today %d (day %d, period %d, people now %d), want %d", when, got, tot.DayConn, tot.MonthConn,
				h.status.clientsNow(), want)
		}
	}
	stats := func(lis *runListener, conns int) {
		lis.OnNewSnowflakeEvent(event.EventOnProxyStats{ConnectionCount: conns, InboundUnit: "KB", OutboundUnit: "KB"})
	}
	h.status.newRun()
	lis := &runListener{h: h, gen: 1}
	h.cur = &proxyRun{gen: 1, lis: lis, stoppable: true}
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	today(2, "two people")
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	today(2, "one ended, before the report")
	stats(lis, 1)
	today(2, "after the report")
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	today(4, "two more")
	h.detach(h.cur) // the run is told to stop: its people are dropped
	h.cur.stopped = true
	today(4, "stopped, before its last report")
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{}) // their close events, after the stop
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	today(4, "their close events")
	stats(lis, 3) // the run's last report counts them
	today(4, "after the last report")
	if tot, _ := h.ledger.Snapshot(now); tot.DayConn != 4 || h.ledger.pending != 0 || !lis.retired {
		t.Fatalf("after the last report: day %d, pending %d, retired %v; want 4, 0 and retired", tot.DayConn, h.ledger.pending, lis.retired)
	}

	// a run whose last report never comes is dropped after two report intervals, and its pending given back
	h.status.newRun()
	lis2 := &runListener{h: h, gen: 2}
	run := &proxyRun{gen: 2, lis: lis2, disp: event.NewSnowflakeEventDispatcher(), em: sf.NewEventMetrics(sf.NewMetrics())}
	h.cur = run
	lis2.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	lis2.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	today(5, "a second run's connection ended")
	h.detach(run)
	run.stoppedAt, h.cur, h.retiring = now, nil, []*proxyRun{run}
	h.dropRetired(now.Add(2*summaryInterval - time.Second))
	today(5, "its last report may still come")
	h.dropRetired(now.Add(2 * summaryInterval))
	stats(lis2, 1) // too late: not counted
	if tot, _ := h.ledger.Shown(now); tot.DayConn != 4 || h.ledger.pending != 0 || len(h.retiring) != 0 {
		t.Fatalf("after dropping a run with no last report: day %d, pending %d, runs %d; want 4, 0 and 0",
			tot.DayConn, h.ledger.pending, len(h.retiring))
	}
}

// A report can come between the stop and the closing of the connections: their people are in the one after it.
func TestHostAReportBeforeTheConnectionsCloseLosesNobody(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.status.newRun()
	lis := &runListener{h: h, gen: 1}
	h.cur = &proxyRun{gen: 1, lis: lis, stoppable: true}
	stats := func(conns int) {
		lis.OnNewSnowflakeEvent(event.EventOnProxyStats{ConnectionCount: conns, InboundUnit: "KB", OutboundUnit: "KB"})
	}
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	h.detach(h.cur)
	stats(0)
	if lis.retired {
		t.Fatal("the run ended with two people in no report")
	}
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	stats(2)
	if tot, _ := h.ledger.Snapshot(now); tot.DayConn != 2 || h.ledger.pending != 0 || !lis.retired {
		t.Fatalf("day %d, pending %d, retired %v; want 2, 0 and retired", tot.DayConn, h.ledger.pending, lis.retired)
	}
}

// The service stopping drops the people connected, and no last report comes to count them.
// Today (the day's count plus people now) must stay level through the stop and the restart that reads the totals.
func TestHostTodayNeverDipsWhenTheServiceStops(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.runEv = make(chan runEvent, 4)
	h.status.newRun()
	lis := &runListener{h: h, gen: 1}
	h.cur = &proxyRun{gen: 1, lis: lis, stoppable: true}
	for i := 0; i < 8; i++ {
		lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	}
	for i := 0; i < 4; i++ { // four end and are reported
		lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	}
	lis.OnNewSnowflakeEvent(event.EventOnProxyStats{ConnectionCount: 4, InboundUnit: "KB", OutboundUnit: "KB"})
	today := func(when string) int64 {
		t.Helper()
		tot, _ := h.ledger.Shown(now)
		return tot.DayConn + h.status.clientsNow()
	}
	if got := today("running"); got != 8 {
		t.Fatalf("running: Today %d, want 8", got)
	}
	h.stopRun(h.cur) // four still open are dropped; their report never comes
	if got := today("stopped"); got != 8 {
		t.Fatalf("stopped: Today %d, want 8", got)
	}
	h.keepPending(h.cur) // what the shutdown does once the run has ended
	if got := today("shut down"); got != 8 {
		t.Fatalf("after the shutdown: Today %d, want 8", got)
	}
	if h.ledger.pending != 0 || !lis.retired {
		t.Fatalf("after the shutdown: pending %d, retired %v; want 0 and retired", h.ledger.pending, lis.retired)
	}
	// the restart reads the saved totals: the same day, and nobody connected yet
	if err := h.ledger.Save(h.statePath(), true); err != nil {
		t.Fatal(err)
	}
	again, err := LoadLedger(h.statePath(), now, h.cfg.CapGB, h.cfg.CapDay)
	if err != nil {
		t.Fatal(err)
	}
	if tot, _ := again.Shown(now); tot.DayConn != 8 || tot.MonthConn != 8 {
		t.Fatalf("after the restart: day %d, period %d, want 8 and 8", tot.DayConn, tot.MonthConn)
	}
}

// People at once: a smaller limit restarts the run at once (the library cannot drop only some); a larger one,
// or none, waits until nobody is connected. It is compared with the run's own limit, not the last setting.
func TestHostPeopleLimitWaitsForNobodyToRaiseAndLowersAtOnce(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nCapacity=10\n", now)
	write := func(s string) {
		t.Helper()
		if err := os.WriteFile(h.confPath, []byte(s), 0o600); err != nil {
			t.Fatal(err)
		}
		h.reload()
	}
	h.status.newRun()
	lis := &runListener{h: h, gen: 1}
	h.cur = &proxyRun{gen: 1, lis: lis, stoppable: true, capacity: 10}
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})

	// no limit, with two people connected: nothing restarts, and nothing does while one is left
	write("MetricsPort=9981\nCapacity=0\n")
	if h.restartWanted {
		t.Fatal("raising the limit to none restarted the run with two people on it")
	}
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	h.checkLimit()
	if h.restartWanted {
		t.Fatal("the larger limit restarted the run with one person still on it")
	}
	// the last one leaves: the next look restarts it to take the larger limit
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	h.checkLimit()
	if !h.restartWanted {
		t.Fatal("the larger limit did not restart the run once nobody was connected")
	}

	// a raise taken back before it was used: the run's own limit is the setting again, nothing to do
	h.restartWanted = false
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	write("MetricsPort=9981\nCapacity=20\n")
	write("MetricsPort=9981\nCapacity=10\n")
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	h.checkLimit()
	if h.restartWanted {
		t.Fatal("a raise that was taken back still restarted the run")
	}

	// raised and then lowered, but still above the run's limit: still a raise, still waits
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	write("MetricsPort=9981\nCapacity=20\n")
	write("MetricsPort=9981\nCapacity=15\n")
	if h.restartWanted {
		t.Fatal("15 is more than the run's 10, yet the run restarted with someone on it")
	}

	// smaller than the run's limit: at once, with people connected
	write("MetricsPort=9981\nCapacity=5\n")
	if !h.restartWanted {
		t.Fatal("a smaller limit did not restart the run at once")
	}

	// a run with no limit: any limit is smaller, at once
	h.restartWanted = false
	h.cur = &proxyRun{gen: 2, lis: lis, stoppable: true, capacity: 0}
	write("MetricsPort=9981\nCapacity=30\n")
	if !h.restartWanted {
		t.Fatal("a limit on a run with none did not restart it at once")
	}

	// a run that is already stopping is not asked again: the next run takes the setting
	h.restartWanted = false
	h.cur = &proxyRun{gen: 3, lis: lis, stoppable: true, stopped: true, capacity: 10}
	write("MetricsPort=9981\nCapacity=4\n")
	if h.restartWanted {
		t.Fatal("a run that was stopping was asked to restart")
	}
}

func TestSmallerLimit(t *testing.T) {
	for _, c := range []struct {
		next, inForce uint
		want          bool
	}{
		{5, 10, true}, {10, 10, false}, {20, 10, false}, {0, 10, false}, {1, 0, true}, {0, 0, false},
	} {
		if got := smallerLimit(c.next, c.inForce); got != c.want {
			t.Errorf("smallerLimit(%d, %d) = %v, want %v", c.next, c.inForce, got, c.want)
		}
	}
}

// A run that cannot be stopped yet (still testing the network) decides a limit change at its first look after
// it can, with the setting as it is then: one taken back stops nothing, a smaller one still applies.
func TestHostPeopleLimitWaitsUntilTheRunCanBeStopped(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	for _, c := range []struct {
		name     string
		settings []uint
		stops    bool
	}{
		{"raised and taken back", []uint{20, 10}, false},
		{"lowered and taken back", []uint{5, 10}, false},
		{"lowered", []uint{5}, true},
		{"raised", []uint{20}, true}, // nobody is connected, so the larger limit restarts it at once
	} {
		h := testHost(t, "MetricsPort=9981\nCapacity=10\n", now)
		h.status.newRun()
		r := &proxyRun{gen: 1, lis: &runListener{h: h, gen: 1}, capacity: 10}
		h.cur = r
		for _, n := range c.settings {
			if err := os.WriteFile(h.confPath, []byte(fmt.Sprintf("MetricsPort=9981\nCapacity=%d\n", n)), 0o600); err != nil {
				t.Fatal(err)
			}
			h.reload()
			h.reconcile()
			if h.restartWanted || r.stopped {
				t.Fatalf("%s: a run that cannot be stopped yet was asked to stop", c.name)
			}
		}
		h.runEvent(runEvent{gen: 1, kind: evStoppable})
		h.reconcile()
		if r.stopped != c.stops {
			t.Fatalf("%s: stopped %v once it could be, want %v", c.name, r.stopped, c.stops)
		}
	}
}

// The controller's own loop applies the raise (reconcile), not only a read of the setting:
// with someone connected it waits, and the first pass after the last one leaves stops the run.
func TestHostReconcileAppliesARaiseOnceNobodyIsConnected(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nCapacity=0\n", now)
	h.status.newRun()
	lis := &runListener{h: h, gen: 1}
	r := &proxyRun{gen: 1, lis: lis, stoppable: true, capacity: 10}
	h.cur = r
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	for range 3 {
		h.reconcile()
	}
	if r.stopped {
		t.Fatal("the run was stopped with someone connected, to raise the limit")
	}
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	h.reconcile()
	if !r.stopped || h.restartWanted {
		t.Fatalf("stopped %v, restart still wanted %v: the run should be stopped once nobody is connected", r.stopped, h.restartWanted)
	}
	if !h.desired() {
		t.Fatal("the stop for the limit is not a pause: sharing is still wanted")
	}
}

// People matched with the proxy whose connection did not open are counted in a row, cleared by the next to connect
// and by a new run, not counted for a run told to stop, and shown only while the proxy runs.
func TestHostCountsConnectionsThatDidNotOpenInARow(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.runEv = make(chan runEvent, 4)
	h.status.newRun()
	h.status.setState(StateRunning)
	lis := &runListener{h: h, gen: 1}
	h.cur = &proxyRun{gen: 1, lis: lis, stoppable: true}
	unopened := func(want int64, when string) {
		t.Helper()
		if got := h.status.View().Unopened; got != want {
			t.Fatalf("%s: %d in a row did not open, want %d", when, got, want)
		}
	}
	unopened(0, "a new run")
	for range 3 {
		lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionFailed{})
	}
	unopened(3, "three timed out")
	lis.OnNewSnowflakeEvent(event.EventOnProxyClientConnected{})
	unopened(0, "someone connected")
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{})
	unopened(0, "and left: an ordinary end is not a failure")
	for range 6 {
		lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionFailed{})
	}
	unopened(6, "six more timed out")
	h.status.setState(StatePausedUser)
	unopened(0, "paused: not shown")
	h.status.setState(StateRunning)
	unopened(6, "running again in the same run: still six")
	h.detach(h.cur)
	h.cur.stopped = true
	lis.OnNewSnowflakeEvent(event.EventOnProxyConnectionFailed{})
	unopened(6, "a run told to stop no longer counts")
	h.status.newRun()
	unopened(0, "a new run starts again from none")
}

// minutes runs the host's tick n times, a minute apart, with traffic counted in each so that
// there is something to save.
func minutes(h *Host, now *time.Time, n int) {
	for i := 0; i < n; i++ {
		*now = now.Add(time.Minute)
		h.ledger.Add(*now, 1, 1, 1)
		h.tick()
	}
}

// logTo sends the log to a buffer for the test.
func logTo(t *testing.T) *bytes.Buffer {
	t.Helper()
	var out bytes.Buffer
	old, flags := log.Writer(), log.Flags()
	log.SetOutput(&out)
	log.SetFlags(0)
	t.Cleanup(func() { log.SetOutput(old); log.SetFlags(flags) })
	return &out
}

// Past months that cannot be read are said once at the start, in their own words and never as a failed save.
// The totals are saved all the while, and the reading that works at last is said once.
func TestPastMonthsThatCannotBeReadAreSaidOnceAndNotAsAFailedSave(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	h.lastSummary = now // no hourly lines in these minutes
	if err := os.Mkdir(PastPath(h.statePath()), 0o700); err != nil {
		t.Fatal(err)
	}
	out := logTo(t)
	var err error
	h.ledger, err = LoadLedger(h.statePath(), now, 0, 1)
	if !errors.Is(err, errPastUnread) {
		t.Fatalf("LoadLedger: %v", err)
	}
	log.Printf("host: %v", err) // as NewHost says it
	minutes(h, &now, 5)
	if n := strings.Count(out.String(), "could not save the totals"); n != 0 {
		t.Fatalf("%d lines say the totals could not be saved:\n%s", n, out)
	}
	if n := strings.Count(out.String(), "past months"); n != 1 {
		t.Fatalf("the past months are named in %d lines, want the one from the start:\n%s", n, out)
	}
	saved, err := LoadLedger(h.statePath(), now, 0, 1)
	if saved == nil || !errors.Is(err, errPastUnread) {
		t.Fatalf("the totals beside them: %v", err)
	}
	if tot, _ := saved.Snapshot(now); tot.DayConn != 5 {
		t.Fatalf("the totals were not saved meanwhile: %+v", tot)
	}
	// the folder goes: the file can be read (there is none), which is said once
	if err := os.Remove(PastPath(h.statePath())); err != nil {
		t.Fatal(err)
	}
	minutes(h, &now, 3)
	if n := strings.Count(out.String(), "the past months can be read again"); n != 1 {
		t.Fatalf("read again is said %d times:\n%s", n, out)
	}
	if n := strings.Count(out.String(), "could not save the totals"); n != 0 {
		t.Fatalf("%d lines say the totals could not be saved:\n%s", n, out)
	}
}

// A save that fails every minute for the same reason is one line in the log, and the save that works again one more.
func TestASaveThatKeepsFailingIsSaidOnce(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	h.lastSummary = now // no hourly lines in these minutes
	out := logTo(t)
	if err := os.Mkdir(h.statePath(), 0o700); err != nil {
		t.Fatal(err)
	}
	minutes(h, &now, 5)
	if n := strings.Count(out.String(), "could not save the totals"); n != 1 {
		t.Fatalf("a save that failed 5 times is said %d times:\n%s", n, out)
	}
	if !strings.Contains(out.String(), "state.json") {
		t.Fatalf("the line does not name the file:\n%s", out)
	}
	if err := os.Remove(h.statePath()); err != nil {
		t.Fatal(err)
	}
	minutes(h, &now, 3)
	if n := strings.Count(out.String(), "the totals are saved again"); n != 1 {
		t.Fatalf("saved again is said %d times:\n%s", n, out)
	}
	if n := strings.Count(out.String(), "could not save the totals"); n != 1 {
		t.Fatalf("after it worked again: %d lines:\n%s", n, out)
	}
}

// A run whose first NAT check never ends can neither share nor be stopped, so past the limit the host exits
// for a clean process, unless the person has stopped it. A run that got past its check is left alone.
func TestHostRecyclesARunWhoseFirstCheckNeverEnds(t *testing.T) {
	start := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	setUp := func(t *testing.T) (*Host, *time.Time) {
		now := start
		h := testHost(t, "MetricsPort=9981\n", now)
		h.now = func() time.Time { return now }
		h.status.newRun()
		h.cur = &proxyRun{gen: 1, lis: &runListener{h: h, gen: 1}, startedAt: start}
		return h, &now
	}
	recycled := func(h *Host) bool { return h.quit && h.exitCode == exitRecycle }

	t.Run("only past the limit", func(t *testing.T) {
		h, now := setUp(t)
		*now = start.Add(stuckStart)
		h.tick()
		if h.quit {
			t.Fatalf("the host ended at %v, which is not past the limit", stuckStart)
		}
		*now = start.Add(stuckStart + time.Second)
		h.tick()
		if !recycled(h) {
			t.Fatalf("past the limit: quit %v, exit code %d", h.quit, h.exitCode)
		}
	})
	t.Run("a sleep does not count", func(t *testing.T) {
		h, now := setUp(t)
		h.tick()
		*now = start.Add(8 * time.Hour)
		h.tick()
		ticks(h, now, stuckStart)
		if h.quit {
			t.Fatal("the host ended for the time the PC slept")
		}
		ticks(h, now, tickEvery)
		if !recycled(h) {
			t.Fatal("a check that never ended after the sleep was left alone")
		}
	})
	t.Run("a sleep while the run stops does not count", func(t *testing.T) {
		h, now := setUp(t)
		h.cur.stoppable, h.cur.stopped, h.cur.stoppedAt = true, true, start
		h.tick()
		*now = start.Add(8 * time.Hour)
		h.tick()
		if h.quit {
			t.Fatal("the host ended for the time the PC slept")
		}
		ticks(h, now, stuckStop+tickEvery)
		if !recycled(h) {
			t.Fatal("a stop that never ended after the sleep was left alone")
		}
	})
	t.Run("a check that ended", func(t *testing.T) {
		h, now := setUp(t)
		h.runEvent(runEvent{gen: 1, kind: evStoppable})
		*now = start.Add(24 * time.Hour)
		h.tick()
		if h.quit {
			t.Fatal("a run that is past its first check was ended")
		}
	})
	t.Run("the person has stopped sharing", func(t *testing.T) {
		h, now := setUp(t)
		h.userPaused = true
		*now = start.Add(stuckStart + time.Second)
		h.tick()
		if h.quit {
			t.Fatal("the host ended while the person had stopped sharing")
		}
		h.userPaused = false
		h.tick()
		if !recycled(h) {
			t.Fatalf("after they continued: quit %v, exit code %d", h.quit, h.exitCode)
		}
	})
	t.Run("the data cap has paused", func(t *testing.T) {
		h, now := setUp(t)
		h.cfg.CapGB, h.capPaused = 1, true
		*now = start.Add(stuckStart + time.Second)
		h.recycleIfDue(*now)
		if !recycled(h) {
			t.Fatalf("while paused by the cap: quit %v, exit code %d", h.quit, h.exitCode)
		}
	})
}

// A pause during the first NAT check cannot stop the run yet: it goes on if the pause is over when the check ends,
// and is stopped then if not. The same for every kind of pause.
func TestHostPauseDuringTheFirstCheck(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	for name, pause := range map[string]func(h *Host, on bool){
		"the person":    func(h *Host, on bool) { h.userPaused = on },
		"the battery":   func(h *Host, on bool) { h.batteryPaused = on },
		"metered":       func(h *Host, on bool) { h.meteredPaused = on },
		"the data cap":  func(h *Host, on bool) { h.capPaused = on },
		"Enabled is no": func(h *Host, on bool) { h.cfg.Enabled = !on },
	} {
		for _, over := range []bool{true, false} {
			h := testHost(t, "MetricsPort=9981\n", now)
			h.status.newRun()
			r := &proxyRun{gen: 1, lis: &runListener{h: h, gen: 1}, startedAt: now, capacity: h.cfg.Capacity}
			h.cur = r
			pause(h, true)
			h.reconcile()
			if r.stopped {
				t.Fatalf("%s: a run that cannot be stopped yet was stopped", name)
			}
			if over {
				pause(h, false)
				h.reconcile()
			}
			h.runEvent(runEvent{gen: 1, kind: evStoppable})
			h.reconcile()
			if r.stopped == over {
				t.Errorf("%s, over before the check ended %v: stopped %v", name, over, r.stopped)
			}
			if over && h.state() != StateRunning {
				t.Errorf("%s: state %s after a pause that was taken back", name, h.state())
			}
		}
	}
}
