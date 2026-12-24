// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"log"
	"strconv"
	"time"
)

// The numbers every account on this PC may see, in one registry value: what was shared today and in
// the running month, and whether the Tor Project's servers answered. It is written on the hour, whether
// or not anything changed: at any other moment the write itself would show when somebody connected, or
// when the PC woke. See docs/proxy-host-facts.md, "The numbers every account may see".

const summaryVersion = 1

// summaryLate is how long after the hour the value may still be written. The host looks at every tick,
// so a longer gap between two looks means that the PC was asleep.
const summaryLate = 3 * tickEvery

// serversDown is how long a server must have failed before the value says so. The value stays for an
// hour, while the app's own window is right again seconds later.
const serversDown = time.Minute

// serversLine is the value's last line, or none when nothing is sure. While people are connected, the
// app's window does not say "Server not answering" either.
func serversLine(v StatusView, now time.Time) []string {
	switch {
	case v.State != StateRunning:
		return nil
	case v.BrokerOK == 1 && v.BridgeOK == 1:
		return []string{"servers=1"}
	case !v.ServerDown.IsZero() && now.Sub(v.ServerDown) >= serversDown && v.Clients == 0:
		return []string{"servers=0"}
	}
	return nil
}

// summaryLines is the value's text, or nil when the totals are not of now's day: after the clock was
// set back they are ahead.
func summaryLines(t Totals, now time.Time, written int64) []string {
	month := periodDay(t.PeriodStart, t.CapDay, now.Location()).Format(dayLayout)
	if today := now.Format(dayLayout); t.Day != today || month > today {
		return nil
	}
	n := func(name string, v int64) string { return name + "=" + strconv.FormatInt(v, 10) }
	return []string{
		n("version", summaryVersion),
		n("written", written),
		"day=" + t.Day,
		n("day_connections", t.DayConn),
		n("day_kb", t.DayInKB+t.DayOutKB),
		"month_start=" + month,
		n("month_connections", t.MonthConn),
		n("month_kb", t.MonthInKB+t.MonthOutKB),
	}
}

// localHour numbers the hour of the PC's clock and says how far into it now is. It is not UTC's hour:
// a day starts at a local one, also where the two are half an hour apart.
func localHour(now time.Time) (hour int64, in time.Duration) {
	_, off := now.Zone()
	s := now.Unix() + int64(off)
	return s / 3600, time.Duration(s%3600) * time.Second
}

// writeSummary writes the value if a new hour has just begun, but not at a start or after a sleep:
// every account can read when a key last changed. An hour that comes twice is written once at most.
func (h *Host) writeSummary(now time.Time) {
	if h.putSummary == nil {
		return
	}
	hour, in := localHour(now)
	last, slept := h.summaryHour, elapsed(h.summaryLook, now) > summaryLate
	if h.summaryLook = now; hour != last-1 {
		h.summaryHour = hour
	}
	if last == 0 || slept || hour <= last || in >= summaryLate {
		return
	}
	t, _ := h.ledger.Shown(now)
	lines := summaryLines(t, now, now.Unix()-int64(in/time.Second))
	if lines == nil {
		return
	}
	if h.desired() { // a pause that this look began is not in the state yet
		lines = append(lines, serversLine(h.status.View(), now)...)
	}
	err := h.putSummary(lines)
	if err != nil && !h.summarySaid {
		log.Printf("host: the numbers for the other accounts on this PC could not be written: %v", err)
	}
	h.summarySaid = err != nil
}
