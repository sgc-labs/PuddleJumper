// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"strings"
	"testing"
	"time"

	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

const backLine = "host: the network is back"

// networkHost is a host sharing on a run whose checks worked, with Windows' answer in the test's hands.
func networkHost(t *testing.T, conf string, now *time.Time) (*Host, *fakeCost) {
	t.Helper()
	h := testHost(t, conf, *now)
	h.now = func() time.Time { return *now }
	win := &fakeCost{h: connectionHint{Level: 3, Cost: costFree}}
	h.readHint = win.read
	h.cur = &proxyRun{gen: 1, lis: &runListener{}, stoppable: true, capacity: h.cfg.Capacity}
	h.status.newRun()
	h.status.setNAT("moderate")
	h.status.bridgeResult(true, *now)
	h.tick()
	return h, win
}

// ticks lets d go by, a look every 10 s, as the real loop does.
func ticks(h *Host, now *time.Time, d time.Duration) {
	for end := now.Add(d); now.Before(end); {
		*now = now.Add(tickEvery)
		h.tick()
	}
}

// An outage: Windows says level for d, and the relay's check fails twice meanwhile.
func outage(h *Host, win *fakeCost, now *time.Time, level int32, d time.Duration) {
	win.h.Level = level
	h.status.bridgeResult(false, *now)
	h.status.bridgeResult(false, *now)
	ticks(h, now, d)
	win.h.Level = 3
}

func TestFreshRunWhenTheNetworkIsBack(t *testing.T) {
	for _, level := range []int32{levelNone, levelLocal} {
		now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
		out := logTo(t)
		h, win := networkHost(t, "MetricsPort=9981\n", &now)
		outage(h, win, &now, level, time.Minute)
		if h.restartWanted {
			t.Fatalf("level %d: a fresh run while the network is away", level)
		}
		ticks(h, &now, networkSettle)
		if h.restartWanted {
			t.Fatalf("level %d: a fresh run before the network settled", level)
		}
		ticks(h, &now, tickEvery)
		if !h.restartWanted || strings.Count(out.String(), backLine) != 1 {
			t.Fatalf("level %d: fresh run %v, log %q", level, h.restartWanted, out.String())
		}
	}
}

// A network that never went away, or whose loss harmed nothing, changes nothing.
func TestNoFreshRunWithoutNeed(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	for range 8 { // the relay is blocked on this network
		h.status.bridgeResult(false, now)
	}
	ticks(h, &now, time.Hour)
	if h.restartWanted {
		t.Fatal("a fresh run though the network never went away")
	}
	h.status.bridgeResult(true, now)
	win.h.Level = levelNone
	ticks(h, &now, time.Minute)
	win.h.Level = 3
	ticks(h, &now, time.Hour)
	if h.restartWanted || h.network.away {
		t.Fatalf("a fresh run though both checks had worked (away %v)", h.network.away)
	}
	// and a relay that is lost later has nothing to do with that outage
	h.status.bridgeResult(false, now)
	h.status.bridgeResult(false, now)
	ticks(h, &now, time.Hour)
	if h.restartWanted {
		t.Fatal("a fresh run for an outage that was over")
	}
}

// The library keeps an unknown NAT type for a day, so it counts like a lost relay.
func TestFreshRunForAnUnknownNATType(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	h.status.setNAT(natUnknown)
	ticks(h, &now, time.Minute)
	if h.restartWanted {
		t.Fatal("a fresh run though the network never went away")
	}
	win.h.Level = levelNone
	ticks(h, &now, time.Minute)
	win.h.Level = 3
	ticks(h, &now, time.Minute)
	if !h.restartWanted {
		t.Fatal("no fresh run for a NAT type that stayed unknown")
	}
}

// Stop, pause, battery, metered and the data limit are never overridden, and the outage is
// forgotten when the run after them does its checks with the network there
// (TestARunForgetsTheOutageBeforeIt).
func TestFreshRunOverridesNothing(t *testing.T) {
	for name, set := range map[string]func(*Host){
		"off":     func(h *Host) { h.cfg.Enabled = false },
		"user":    func(h *Host) { h.userPaused = true },
		"battery": func(h *Host) { h.batteryPaused = true },
		"cap":     func(h *Host) { h.capPaused = true },
	} {
		now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
		h, win := networkHost(t, "MetricsPort=9981\n", &now)
		win.h.Level = levelNone
		h.status.bridgeResult(false, now)
		h.status.bridgeResult(false, now)
		h.checkConnection(now)
		win.h.Level = 3
		set(h)
		for range 12 {
			now = now.Add(tickEvery)
			h.checkConnection(now)
		}
		if h.restartWanted {
			t.Errorf("%s: a fresh run", name)
		}
	}

	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\nPauseOnMetered=1\n", &now)
	win.h.Cost = costFixed // back on a phone's hotspot
	outage(h, win, &now, levelNone, time.Minute)
	ticks(h, &now, time.Hour)
	if h.restartWanted || !h.meteredPaused {
		t.Errorf("metered: fresh run %v, paused %v", h.restartWanted, h.meteredPaused)
	}
}

func TestFreshRunWaitsForPeople(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	h.status.clientEvent(true)
	outage(h, win, &now, levelNone, time.Minute)
	ticks(h, &now, 3*time.Minute)
	if h.restartWanted {
		t.Fatal("a fresh run would have dropped the person connected")
	}
	h.status.clientEvent(false)
	ticks(h, &now, tickEvery)
	if !h.restartWanted {
		t.Fatal("no fresh run once nobody was connected")
	}
}

// A network that comes and goes gets one fresh run in 15 minutes, and the outage that came in
// between is not forgotten.
func TestFreshRunsAreFarApart(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	var at []time.Time
	for start := now; now.Sub(start) < time.Hour; {
		outage(h, win, &now, levelNone, time.Minute)
		ticks(h, &now, time.Minute)
		if h.restartWanted {
			at = append(at, now)
			h.restartWanted = false // as startRun does; the new run fails its check in the next outage
			h.status.newRun()
		}
	}
	if len(at) < 3 || len(at) > 4 {
		t.Fatalf("%d fresh runs in an hour: %v", len(at), at)
	}
	for i := 1; i < len(at); i++ {
		if at[i].Sub(at[i-1]) < freshRunEvery {
			t.Fatalf("two fresh runs %v apart", at[i].Sub(at[i-1]))
		}
	}
}

// A check of the library's own that is nearly due does the work without a new run; if it fails
// too, the next one is further off and the fresh run comes.
func TestFreshRunLeavesANearCheckAlone(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	win.h.Level = levelNone
	h.status.bridgeResult(false, now)
	due := h.status.View().BridgeRetryAt
	ticks(h, &now, due.Sub(now)-2*time.Minute)
	win.h.Level = 3
	ticks(h, &now, time.Minute)
	if h.restartWanted {
		t.Fatalf("a fresh run %v before the library's own check", due.Sub(now))
	}
	ticks(h, &now, time.Minute)
	h.status.bridgeResult(false, now)
	ticks(h, &now, tickEvery)
	if !h.restartWanted {
		t.Fatal("no fresh run after the library's own check failed")
	}
}

// A PC that slept is told by the clock, also where Windows cannot say whether there is a network.
func TestFreshRunAfterASleep(t *testing.T) {
	for _, fail := range []error{nil, errors.New("not on this Windows")} {
		now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
		h, win := networkHost(t, "MetricsPort=9981\n", &now)
		win.err = fail
		h.status.bridgeResult(false, now)
		now = now.Add(8 * time.Hour)
		h.tick()
		if h.restartWanted {
			t.Fatal("a fresh run at the moment of waking")
		}
		ticks(h, &now, networkSettle)
		if !h.restartWanted {
			t.Fatalf("no fresh run after a sleep (Windows' answer: %v)", fail)
		}
	}
}

// A sign-in page is not a network that is back, and the checks that failed behind it are
// repeated after the sign-in, though the network never went away.
func TestFreshRunAfterASignIn(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	outage(h, win, &now, levelLimited, 5*time.Minute)
	if h.restartWanted {
		t.Fatal("a fresh run behind a sign-in page")
	}
	ticks(h, &now, time.Minute)
	if !h.restartWanted {
		t.Fatal("no fresh run after the sign-in")
	}

	// where both checks had worked, a limited spell costs nobody a run
	h, win = networkHost(t, "MetricsPort=9981\n", &now)
	win.h.Level = levelLimited
	ticks(h, &now, 5*time.Minute)
	win.h.Level = 3
	ticks(h, &now, time.Hour)
	if h.restartWanted || h.network.away {
		t.Fatalf("a fresh run %v, away %v, though both checks had worked", h.restartWanted, h.network.away)
	}
}

// A run that starts with the network there does its checks with it, so the outage before it is
// forgotten. One that starts while the network settles is not.
func TestARunForgetsTheOutageBeforeIt(t *testing.T) {
	for _, settled := range []bool{true, false} {
		now := time.Now()
		h, _ := networkHost(t, "MetricsPort=9981\n", &now)
		h.cfg.TestRun, h.cfg.Broker = true, "http://%zz" // the library ends the run at once: no traffic
		h.upstream, h.runEv = sf.NewMetrics(), make(chan runEvent, 1)
		h.cur, h.network.away, h.network.backFrom = nil, true, now
		if settled {
			h.network.backFrom = now.Add(-networkSettle)
		}
		h.startRun()
		if h.network.away == settled {
			t.Errorf("settled %v: away %v after a run started", settled, h.network.away)
		}
		if ev := <-h.runEv; ev.kind != evExited || ev.err == nil {
			t.Fatalf("the run did not end at once: %+v", ev)
		}
	}
}

// A run that starts by itself does not take over the wait of the one before it for a filter that
// is gone.
func TestANewRunForgetsAnOldBlock(t *testing.T) {
	now := time.Now()
	s := behindFilter(t, &now)
	h := s.h
	h.upstream, h.runEv = sf.NewMetrics(), make(chan runEvent, 1)
	h.status.clientEvent(true) // the fresh run is due, and waits for one person
	s.lookup(t, nameReal)
	s.lookup(t, nameReal)
	if !h.name.over() || h.restartWanted {
		t.Fatalf("block over %v, fresh run %v", h.name.over(), h.restartWanted)
	}
	h.cfg.TestRun, h.cfg.Broker = true, "http://%zz" // the library ends the run at once: no traffic
	h.startRun()
	<-h.runEv
	h.cfg.TestRun, h.cur.stoppable = false, true
	h.status.setNAT(natUnknown) // as when the filter hid the check of the NAT type too
	if h.status.clientsNow() != 0 || !h.desired() || !h.network.named(now) {
		t.Fatal("something else holds a fresh run back")
	}
	if ticks(h, &now, tickEvery); h.restartWanted {
		t.Fatal("a fresh run for the block of the run before")
	}
}

// A lost network and then a sign-in page.
func TestSignInPageIsNotBack(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	outage(h, win, &now, levelNone, time.Minute)
	win.h.Level = levelLimited
	ticks(h, &now, time.Hour)
	if h.restartWanted {
		t.Fatal("a fresh run behind a sign-in page")
	}
	win.h.Level = 3
	ticks(h, &now, time.Minute)
	if !h.restartWanted {
		t.Fatal("no fresh run after the sign-in")
	}
}

// Before its first NAT check has ended a run cannot be stopped: nothing is asked of it.
func TestNoFreshRunDuringTheFirstCheck(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, win := networkHost(t, "MetricsPort=9981\n", &now)
	h.cur.stoppable, h.cur.startedAt = false, now
	outage(h, win, &now, levelNone, time.Minute)
	ticks(h, &now, time.Minute)
	if h.restartWanted {
		t.Fatal("a fresh run during the first check")
	}
	h.cur.stoppable = true
	ticks(h, &now, tickEvery)
	if !h.restartWanted {
		t.Fatal("no fresh run once the check had ended")
	}
}
