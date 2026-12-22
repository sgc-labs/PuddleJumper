// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"log"
	"net/netip"
	"net/url"
	"time"

	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

// A filter on the PC or the network can block sharing by answering the broker's name with an
// address that leads nowhere (PJ#82). While the broker or the Snowflake server cannot be reached,
// and only then, the host asks Windows for the broker's name and notes whether every address it
// gets is such an address.
// It never says that nothing blocks sharing: a filter that answers "no such name", or with the
// address of its own page, looks like any other failure. See docs/proxy-host-facts.md.
const (
	// nameAgree is how many lookups must agree before the host says so.
	nameAgree = 3
	// nameBack is how many real answers in a row end a block that the host has said.
	nameBack = 2
	// The pause after a lookup: a minute, doubling to at most half an hour. It is five minutes at
	// most while a check of the run may still wait because of a block: with no polls, only a lookup
	// can show that the filter is gone. It is a minute while a fresh run for that is held back.
	namePauseMin  = time.Minute
	namePauseMax  = 30 * time.Minute
	namePauseDead = 5 * time.Minute
)

type nameAnswer int

const (
	nameNothing nameAnswer = iota // no address, or a lookup that failed: says nothing either way
	nameReal                      // at least one address that can be real
	nameDead                      // addresses, and none of them can be real
)

// nat64 is the well-known prefix that a network with only IPv6 puts before an IPv4 address
// (RFC 6052): what counts is the IPv4 address behind it.
var nat64 = netip.MustParsePrefix("64:ff9b::/96")

// deadAddress says whether a can never be the broker: "no address" or this PC itself, over IPv4
// or IPv6. A private address is not one: a company's own name server may answer with one on purpose.
func deadAddress(a netip.Addr) bool {
	a = a.Unmap()
	if nat64.Contains(a) {
		b := a.As16()
		a = netip.AddrFrom4([4]byte(b[12:]))
	}
	return a.IsUnspecified() || a.IsLoopback()
}

// judgeName is what the addresses of both families say together. sure is false when a family's
// lookup failed: a real address may then have been missed, so nothing is called dead.
func judgeName(addrs []netip.Addr, sure bool) nameAnswer {
	for _, a := range addrs {
		if !deadAddress(a) {
			return nameReal
		}
	}
	if len(addrs) == 0 || !sure {
		return nameNothing
	}
	return nameDead
}

// brokerName is the name the library polls.
func brokerName() string {
	u, err := url.Parse(sf.DefaultBrokerURL)
	if err != nil {
		return ""
	}
	return u.Hostname()
}

// nameWatch keeps the lookups of the broker's name. Only the controller goroutine uses it.
type nameWatch struct {
	dead    int // lookups in a row that found only dead addresses, those that said nothing left out
	pause   time.Duration
	askedAt time.Time
	run     int64           // the run (StatusView.Starts) when the row began
	lastOK  time.Time       // the last good poll when the row began
	since   time.Time       // networkWatch.since when the row began
	answer  chan nameAnswer // the lookup under way, nil without one
	stale   bool            // its answer is about a time that is over
	seen    bool            // the current run saw a block, and may still wait because of it
	real    int             // real answers and good polls since the last lookup that gave none
	lines   sayLimit
}

// over says whether a block that the current run saw has ended. The library may still wait up to a
// day before it checks again, so checkNetwork then starts a fresh run.
func (w *nameWatch) over() bool { return w.seen && w.real >= nameBack }

// clear forgets what was found. A lookup under way is left to end, so there is never a second
// beside it.
func (w *nameWatch) clear(v StatusView, since time.Time) {
	w.dead, w.pause, w.askedAt, w.stale = 0, 0, time.Time{}, w.answer != nil
	w.run, w.lastOK, w.since = v.Starts, v.BrokerLastOK, since
}

// checkName looks the broker's name up while the last poll or the last check of the Snowflake
// server failed, and tells the metrics page what the answers say. The library does not poll at all
// until that check has passed, and a filter over the whole domain ends the check first.
// A good poll, a new run, a stop, a lost network and a sleep each end what the page says. All but
// the poll also end the wait for a fresh run (seen).
// A limited network is looked at too: a filter can also make Windows call the network limited.
func (h *Host) checkName(now time.Time) {
	w := &h.name
	if h.askName == nil || h.cfg.TestRun { // a test run's broker is on this PC
		return
	}
	v := h.status.View()
	ended := !h.desired() || h.network.since.IsZero() || v.Starts != w.run || !h.network.since.Equal(w.since)
	polled := !v.BrokerLastOK.Equal(w.lastOK)
	if ended {
		w.seen, w.real = false, 0
	} else if polled {
		w.real++
	}
	if v.BridgeOK == 1 && v.NAT != natUnknown {
		w.seen = false // both checks have worked, and the polls go on by themselves
	}
	off := !h.desired() || h.network.since.IsZero() || v.BrokerOK != 0 && v.BridgeOK != 0
	if off || ended || polled {
		w.clear(v, h.network.since)
		h.status.setNameBlocked(false, v.BrokerLastOK)
	}
	if w.answer != nil {
		select {
		case a := <-w.answer:
			w.answer = nil
			if !w.stale {
				h.nameAnswered(now, a)
			}
			w.stale = false
		default:
			return
		}
	}
	longest := namePauseMax
	switch {
	case w.over():
		longest = namePauseMin // the filter may be on again before the fresh run can start
	case w.seen || w.dead >= nameAgree:
		longest = namePauseDead
	}
	if off || !w.askedAt.IsZero() && elapsed(w.askedAt, now) < min(w.pause, longest) {
		return
	}
	w.askedAt, w.pause = now, min(max(2*w.pause, namePauseMin), longest)
	answer, ask := make(chan nameAnswer, 1), h.askName
	w.answer = answer
	go func() { answer <- ask() }() // Windows' lookup can take many seconds and cannot be broken off
}

func (h *Host) nameAnswered(now time.Time, a nameAnswer) {
	w := &h.name
	switch a {
	case nameReal:
		w.dead = 0
		w.real++
		if w.seen && w.real == 1 {
			w.pause = namePauseMin // the second answer soon
		}
		h.status.setNameBlocked(false, w.lastOK)
	case nameNothing:
		w.real = 0
	case nameDead:
		w.real = 0
		w.dead++
		if w.dead < nameAgree {
			return
		}
		w.seen = true
		h.status.setNameBlocked(true, w.lastOK)
		if w.dead == nameAgree && w.lines.ok(now) {
			log.Printf("host: name lookups on this PC give only addresses that lead nowhere for the broker (%s)", brokerName())
		}
	}
}
