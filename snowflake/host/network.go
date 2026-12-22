// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"log"
	"time"
)

// A run checks the NAT type and the Tor Project's relay when it starts. Without a network both
// checks fail, and the library then waits: 5 minutes and up to a day for the relay, a day for
// the NAT type. So once the network is back, the host starts a fresh run, which checks both at
// once. A filter that blocked the broker's name and is gone (brokername.go) leaves the same wait
// behind. See docs/snowflake-host-design-notes.md, "A network that comes back".
const (
	// networkSettle is how long the network must be back before a fresh run.
	networkSettle = 30 * time.Second
	// networkSlept is a gap between two looks (tickEvery apart) that means the PC slept or was
	// paused: its network was away too, though no look saw it.
	networkSlept = 2 * time.Minute
	// freshRunEvery is the least time between two fresh runs, for a network or a filter that comes
	// and goes.
	freshRunEvery = 15 * time.Minute
)

// networkWatch notes a network that went away and came back. The level it is given is Windows'
// one answer for the whole PC, so a network with only IPv4 or only IPv6 counts as a network.
type networkWatch struct {
	away     bool      // the network was away or limited, and no run has done its checks since
	backFrom time.Time // from when it has been there without a break; zero while it is not
	since    time.Time // from when Windows has named a network beyond this place, a limited one too; zero without
	last     time.Time
	freshAt  time.Time // the last fresh run
}

// look takes one answer from Windows about the network. An answer that says nothing (a failed
// call, a Windows without it) counts as there, so a PC that cannot tell still gets its fresh run
// after a sleep. Behind a sign-in page or on another limited connection the checks can fail as they
// do without a network, so it counts as away until Windows says more.
func (w *networkWatch) look(now time.Time, h connectionHint, err error) {
	if !w.last.IsZero() && elapsed(w.last, now) > networkSlept {
		w.away, w.backFrom, w.since = true, time.Time{}, time.Time{}
	}
	w.last = now
	switch {
	case err == nil && (h.Level == levelNone || h.Level == levelLocal):
		w.away, w.backFrom, w.since = true, time.Time{}, time.Time{}
		return
	case err == nil && h.Level == levelLimited:
		w.away, w.backFrom = true, time.Time{}
	case w.backFrom.IsZero():
		w.backFrom = now
	}
	if w.since.IsZero() {
		w.since = now
	}
}

// settled says whether the network has been there long enough.
func (w *networkWatch) settled(now time.Time) bool {
	return !w.backFrom.IsZero() && elapsed(w.backFrom, now) >= networkSettle
}

// named says whether Windows has named a network for long enough, a limited one too: a filter can
// make Windows call it limited, and leave it so when the name has a real address again.
func (w *networkWatch) named(now time.Time) bool {
	return !w.since.IsZero() && elapsed(w.since, now) >= networkSettle
}

// elapsed is the time from a to b by the clock on the wall or by Go's own, whichever says more:
// one of them can stand still while a PC sleeps or a virtual machine is paused.
func elapsed(a, b time.Time) time.Duration {
	return max(b.Sub(a), b.Round(0).Sub(a.Round(0)))
}

// checkNetwork asks for a fresh run when the network is back, or a filter is gone, and a check of
// the current run has not worked. It only replaces a run that is wanted and that nobody is
// connected to; what pauses or stops sharing is decided elsewhere (desired) and is never
// overridden.
func (h *Host) checkNetwork(now time.Time, hint connectionHint, err error) {
	w := &h.network
	w.look(now, hint, err)
	r := h.cur
	back := w.away && w.settled(now)
	if !back && !(h.name.over() && w.named(now)) || !h.desired() || r == nil || r.stopped || !r.stoppable || h.restartWanted {
		return
	}
	v := h.status.View()
	if v.NAT != natUnknown {
		switch v.BridgeOK {
		case 1: // both checks have worked
			w.away = false
			return
		case -1: // the relay's check is not over
			return
		}
		// a new run starts h.gap after this one, so a check of the library's own that comes
		// sooner is left to do the work; one that is long overdue has slept with the PC
		if wait := v.BridgeRetryAt.Sub(now); wait > -networkSlept && wait <= h.gap {
			return
		}
	}
	if h.status.clientsNow() != 0 || !w.freshAt.IsZero() && elapsed(w.freshAt, now) < freshRunEvery {
		return
	}
	if back {
		log.Printf("host: the network is back: the proxy starts again to repeat the checks that failed without it")
	} else {
		log.Printf("host: the block on the broker's name seems to be gone: the proxy starts again to repeat the checks that failed")
	}
	w.away, w.freshAt = false, now
	h.restartWanted = true
}
