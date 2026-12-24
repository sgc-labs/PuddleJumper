// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"log"
	"time"
)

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
