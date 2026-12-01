// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"path/filepath"
	"testing"
	"time"
)

// A host without a proxy run: the decisions only.
func testHost(t *testing.T, conf string, now time.Time) *Host {
	t.Helper()
	dir := t.TempDir()
	path := filepath.Join(dir, "snowflake.conf")
	if err := os.WriteFile(path, []byte(conf), 0o600); err != nil {
		t.Fatal(err)
	}
	cfg, err := readConfigFile(path)
	if err != nil {
		t.Fatal(err)
	}
	return &Host{confPath: path, dataDir: dir, cfg: cfg, status: newStatus(), now: func() time.Time { return now },
		ledger: NewLedger(now, cfg.CapGB, cfg.CapDay), gap: restartGap, maxRuns: maxRunsPerProcess}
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

func TestHostReload(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nCapacity=10\n", now)
	write := func(s string) {
		if err := os.WriteFile(h.confPath, []byte(s), 0o600); err != nil {
			t.Fatal(err)
		}
	}
	// a refused file keeps the settings in force
	write("MetricsPort=9981\nCapacity=500\n")
	h.reload()
	if h.cfg.Capacity != 10 {
		t.Fatalf("a refused file changed Capacity to %d", h.cfg.Capacity)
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
	// a new Capacity with no run in progress needs no restart
	write("MetricsPort=9981\nCapacity=3\nCapGB=1\n")
	h.reload()
	if h.cfg.Capacity != 3 || h.restartWanted {
		t.Fatalf("Capacity %d, restart %v", h.cfg.Capacity, h.restartWanted)
	}
	// with a run, it restarts it
	h.cur = &proxyRun{gen: 1}
	write("MetricsPort=9981\nCapacity=5\nCapGB=1\n")
	h.reload()
	if !h.restartWanted {
		t.Fatal("a Capacity change during a run did not ask for a restart")
	}
}
