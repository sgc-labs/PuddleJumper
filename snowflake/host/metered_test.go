// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"os"
	"runtime"
	"strings"
	"testing"
	"time"
	"unsafe"
)

func TestCostOf(t *testing.T) {
	for _, c := range []struct {
		h    connectionHint
		err  error
		want string
	}{
		{connectionHint{Level: 3, Cost: 1}, nil, CostUnmetered},                 // home broadband
		{connectionHint{Level: 3, Cost: 2}, nil, CostMetered},                   // "Set as metered connection", or a plan with a limit
		{connectionHint{Level: 3, Cost: 3}, nil, CostMetered},                   // charged by the amount used
		{connectionHint{Level: 4, Cost: 1, Roaming: 1}, nil, CostMetered},       // roaming costs money even on a free plan
		{connectionHint{Level: 2, Cost: 2}, nil, CostMetered},                   // local only, still metered
		{connectionHint{Level: 3, Cost: 0}, nil, CostUnknown},                   // Windows gave no cost
		{connectionHint{Level: 0, Cost: 0}, nil, CostUnknown},                   // what a caller without access gets (measured)
		{connectionHint{Level: 1, Cost: 0}, nil, CostNoNetwork},                 // no network at all
		{connectionHint{Level: 1, Cost: 2}, nil, CostNoNetwork},                 // none, whatever the last cost was
		{connectionHint{Level: 3, Cost: 2}, errors.New("no such"), CostUnknown}, // the call failed: never metered
	} {
		if got := costOf(c.h, c.err); got != c.want {
			t.Errorf("%+v, %v: %s, want %s", c.h, c.err, got, c.want)
		}
	}
	if unsafe.Sizeof(connectionHint{}) != 12 {
		t.Fatalf("connectionHint is %d bytes; NL_NETWORK_CONNECTIVITY_HINT is 12", unsafe.Sizeof(connectionHint{}))
	}
}

func TestMeteredDebounce(t *testing.T) {
	var d meteredDebounce
	t0 := time.Now()
	at := func(s int) time.Time { return t0.Add(time.Duration(s) * time.Second) }
	steps := []struct {
		s      int
		cost   string
		paused bool
	}{
		{0, CostUnmetered, false},
		{5, CostUnknown, false},     // not known: carries on
		{6, CostNoNetwork, false},   // no network: nothing changes
		{10, CostMetered, true},     // metered: pauses at once
		{20, CostUnmetered, true},   // back on an unmetered one: still paused
		{50, CostUnmetered, true},   // 30 s
		{55, CostNoNetwork, true},   // between two networks: the wait starts again
		{60, CostUnmetered, true},   // from here
		{110, CostUnknown, true},    // 50 s: not known counts as not metered
		{119, CostUnmetered, true},  // 59 s
		{120, CostUnmetered, false}, // 60 s in a row: resumes
		{130, CostNoNetwork, false},
		{140, CostMetered, true},
		{150, CostMetered, true},
		{160, CostUnmetered, true}, // free, metered, free again: the wait is from the last change
		{170, CostMetered, true},
		{180, CostUnmetered, true},
		{239, CostUnmetered, true},
	}
	for _, s := range steps {
		if got := d.Update(at(s.s), s.cost); got != s.paused {
			t.Fatalf("at %d s (%s): paused %v, want %v", s.s, s.cost, got, s.paused)
		}
	}
	d.Reset()
	if d.Update(at(239), CostUnmetered) {
		t.Fatal("still paused after Reset")
	}
}

// fakeCost answers as Windows would, and counts the questions.
type fakeCost struct {
	h     connectionHint
	err   error
	asked int
}

func (f *fakeCost) read() (connectionHint, error) { f.asked++; return f.h, f.err }

// A host that pauses on a metered connection with a fake Windows: it pauses at once, says
// paused_metered, resumes after a minute on an unmetered one, and the page shows the answer.
func TestHostPausesOnMeteredAndResumes(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nPauseOnMetered=1\n", now)
	h.now = func() time.Time { return now }
	win := &fakeCost{h: connectionHint{Level: 3, Cost: 1}}
	h.readHint = win.read
	h.checkConnection(now)
	if h.meteredPaused || !h.desired() || h.status.View().Cost != CostUnmetered {
		t.Fatalf("unmetered: paused %v, cost %s", h.meteredPaused, h.status.View().Cost)
	}
	win.h.Cost = costFixed // the person joins a phone's hotspot
	now = now.Add(tickEvery)
	h.tick()
	if !h.meteredPaused || h.desired() || h.state() != StatePausedMetered || h.status.View().Cost != CostMetered {
		t.Fatalf("metered: paused %v, state %s, cost %s", h.meteredPaused, h.state(), h.status.View().Cost)
	}
	// the user's pause, battery and the cap say so first; "off" before everything
	h.batteryPaused = true
	if h.state() != StatePausedBattery {
		t.Fatalf("state %s", h.state())
	}
	h.batteryPaused, h.capPaused = false, true
	if h.state() != StatePausedCap {
		t.Fatalf("state %s", h.state())
	}
	h.capPaused, h.userPaused = false, true
	if h.state() != StatePausedUser {
		t.Fatalf("state %s", h.state())
	}
	h.userPaused = false
	win.h.Cost = costFree // home again
	// the first unmetered reading starts the wait; the seventh, 60 s later, ends it
	for i := 1; i <= 7; i++ {
		now = now.Add(tickEvery)
		h.tick()
		if i < 7 && !h.meteredPaused {
			t.Fatalf("resumed after %v on an unmetered connection", time.Duration(i-1)*tickEvery)
		}
	}
	if h.meteredPaused || !h.desired() || h.status.View().Cost != CostUnmetered {
		t.Fatalf("not resumed after %v unmetered: paused %v", meteredSettle, h.meteredPaused)
	}
	// Windows cannot say: sharing carries on
	win.err = errors.New("the call failed")
	now = now.Add(tickEvery)
	h.tick()
	if h.meteredPaused || h.status.View().Cost != CostUnknown {
		t.Fatalf("an unknown answer paused it: cost %s", h.status.View().Cost)
	}
}

// Off (the default, and every file from before the setting): the cost is not
// looked at and nothing pauses; a reload that switches it on pauses at once, and one that switches it off
// releases at once.
func TestHostMeteredSwitch(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	win := &fakeCost{h: connectionHint{Level: 3, Cost: costVariable}}
	h.readHint = win.read
	h.checkConnection(now)
	if h.cfg.PauseOnMetered || h.meteredPaused || win.asked != 1 || h.status.View().Cost != CostUnchecked {
		t.Fatalf("off: on %v, paused %v, asked %d, cost %s", h.cfg.PauseOnMetered, h.meteredPaused, win.asked, h.status.View().Cost)
	}
	if err := os.WriteFile(h.confPath, []byte("MetricsPort=9981\nPauseOnMetered=1\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	h.reload()
	if !h.meteredPaused || h.state() != StatePausedMetered || win.asked != 2 {
		t.Fatalf("switched on: paused %v, state %s, asked %d", h.meteredPaused, h.state(), win.asked)
	}
	if err := os.WriteFile(h.confPath, []byte("MetricsPort=9981\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	h.reload()
	if h.meteredPaused || !h.desired() || h.status.View().Cost != CostUnchecked || win.asked != 3 {
		t.Fatalf("switched off: paused %v, cost %s, asked %d", h.meteredPaused, h.status.View().Cost, win.asked)
	}
}

// Windows is asked at every tick: no tick skips a reading, not the first after a reload nor
// one that comes a little early, so a metered connection pauses at the next tick and the
// minute before resuming is counted from the first unmetered tick, not one 10 s later.
func TestHostAsksWindowsAtEveryTick(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\nPauseOnMetered=1\n", now)
	h.now = func() time.Time { return now }
	win := &fakeCost{h: connectionHint{Level: 3, Cost: costFree}}
	h.readHint = win.read
	h.reload() // a settings change: asks at once
	if win.asked != 1 || h.meteredPaused {
		t.Fatalf("reload: asked %d, paused %v", win.asked, h.meteredPaused)
	}
	win.h.Cost = costFixed // the person joins a phone's hotspot
	now = now.Add(3 * time.Second)
	h.tick() // the first tick after the reload comes less than tickEvery after it
	if win.asked != 2 || !h.meteredPaused {
		t.Fatalf("a tick 3 s after a reload: asked %d, paused %v", win.asked, h.meteredPaused)
	}
	now = now.Add(tickEvery - time.Millisecond) // a tick a little early
	h.tick()
	if win.asked != 3 {
		t.Fatalf("a tick that came 1 ms early did not ask Windows: asked %d", win.asked)
	}
}

func TestConfigPauseOnMetered(t *testing.T) {
	c, err := ParseConfig([]byte("MetricsPort=9981\nPauseOnMetered=1\n"))
	if err != nil || !c.PauseOnMetered {
		t.Fatalf("%+v, %v", c, err)
	}
	c2, err := ParseConfig([]byte(c.Format()))
	if err != nil || c2 != c {
		t.Fatalf("round trip: %+v, %v", c2, err)
	}
	// off unless the file says so, and written only when on, so a file from before reads back the same
	c, err = ParseConfig([]byte("MetricsPort=9981\nPauseOnMetered=0\n"))
	if err != nil || c.PauseOnMetered || strings.Contains(c.Format(), "PauseOnMetered") {
		t.Fatalf("%+v, %v", c, err)
	}
	for _, bad := range []string{"PauseOnMetered=2\n", "PauseOnMetered=yes\n", "PauseOnMetered=\n", "PauseOnMetered=1\nPauseOnMetered=1\n"} {
		if _, err := ParseConfig([]byte("MetricsPort=9981\n" + bad)); err == nil {
			t.Errorf("accepted %q", bad)
		}
	}
}

// The real call must work on Windows: a missing procedure or a failed call would read as
// "unknown" every time, so sharing would never pause and nothing else would notice. Windows 11
// and Windows Server 2022 (in a container) have the function; a Windows without it should
// fail here, not ship a pause that never happens. Whatever it answers must be one of the
// values nldef.h defines: level 0 to 5, cost 0 to 3.
func TestReadConnectionHint(t *testing.T) {
	h, err := readConnectionHint()
	t.Logf("level %d, cost %d, roaming %d: %s (%v)", h.Level, h.Cost, h.Roaming, costOf(h, err), err)
	if runtime.GOOS != "windows" {
		if err == nil {
			t.Fatal("only Windows can say whether a connection is metered, but the call did not fail")
		}
		return
	}
	if err != nil {
		t.Fatalf("GetNetworkConnectivityHint failed: %v", err)
	}
	if h.Level < 0 || h.Level > 5 || h.Cost < 0 || h.Cost > 3 {
		t.Fatalf("level %d, cost %d: not an NL_NETWORK_CONNECTIVITY_HINT that Windows defines", h.Level, h.Cost)
	}
}
