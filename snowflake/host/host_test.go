// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"crypto/sha256"
	"encoding/hex"
	"log"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/event"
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
		ledger: NewLedger(now, cfg.CapGB, cfg.CapDay), gap: restartGap, maxRuns: maxRunsPerProcess}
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

// The cap spread across the month (issue sgc-labs/Chappaai#204): the day's share pauses the proxy until local
// midnight, the month's cap still holds, and the controller says "paused_cap" for both.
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
	write("MetricsPort=9990\nCapacity=10\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/\n")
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
	// with a run, it restarts it
	h.cur = &proxyRun{gen: 1}
	write("MetricsPort=9981\nCapacity=5\nCapGB=1\n")
	h.reload()
	if !h.restartWanted {
		t.Fatal("a Capacity change during a run did not ask for a restart")
	}
}

// A reload that switches KeepLogs closes the log file (and tells the crash log) before the page
// shows the new file's hash, writes nothing more while it is off, and adds to the file again
// when it is switched on. The totals are not touched.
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
