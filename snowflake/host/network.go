// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"log"
	"time"
)

// The library repeats a check that failed without a network only after 5 minutes to a day. So the host starts a fresh run
// once the network is back, or a filter on the broker's name is gone (brokername.go).
// See docs/snowflake-host-design-notes.md, "A network that comes back".
const (
	// networkSettle is how long the network must be back before a fresh run.
	networkSettle = 30 * time.Second
	// networkSlept is a gap between two looks that means the PC slept: its network was away too, though no look saw it.
	networkSlept = 2 * time.Minute
	// freshRunEvery is the least time between two fresh runs, for a network or a filter that comes and goes.
	freshRunEvery = 15 * time.Minute
)

// networkWatch notes a network that went away and came back. Windows gives one answer for IPv4 and IPv6 together.
type networkWatch struct {
	away     bool      // the network was away or limited, and no run has done its checks since
	backFrom time.Time // since when it has been there without a break, zero while it is not
	since    time.Time // since when Windows has named a network, a limited one too, zero without
	last     time.Time
	freshAt  time.Time // the last fresh run
}

// look counts an answer that says nothing as a network, so a PC that cannot tell still gets its fresh run after a sleep.
// A limited connection counts as away: behind a sign-in page the checks can fail as they do without a network.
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

func (w *networkWatch) settled(now time.Time) bool {
	return !w.backFrom.IsZero() && elapsed(w.backFrom, now) >= networkSettle
}

// named counts a limited network too: a filter can make Windows call it limited, and leave it so once the filter is gone.
func (w *networkWatch) named(now time.Time) bool {
	return !w.since.IsZero() && elapsed(w.since, now) >= networkSettle
}

// elapsed goes by the wall clock or by Go's own, whichever says more: one of them can stand still while a PC sleeps.
func elapsed(a, b time.Time) time.Duration {
	return max(b.Sub(a), b.Round(0).Sub(a.Round(0)))
}

// checkNetwork only replaces a run that is wanted and that nobody is connected to. It never overrides a pause or a stop.
func (h *Host) checkNetwork(now time.Time, hint connectionHint, err error) {
	w := &h.network
	w.look(now, hint, err)
	r := h.cur
	back := w.away && w.settled(now)
	if !back && !(h.name.over() && w.named(now)) ||
		!h.desired() || r == nil || r.stopped || !r.stoppable || h.restartWanted {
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
		// a check of the library's own that comes before a new run could is left to do the work;
		// one that is long overdue has slept with the PC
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
		log.Printf("host: the block on the broker's name seems to be gone: " +
			"the proxy starts again to repeat the checks that failed")
	}
	w.away, w.freshAt = false, now
	h.restartWanted = true
}
