// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"log"
	"strconv"
	"time"
)

// The numbers every account on this PC may see (issue PuddleJumper#293): how many connections
// ended and how much was passed on, today and in the running month, and whether the Tor Project's
// servers answered. The status page and the data folder stay closed to them. They go to one
// registry value (summary_windows.go) once an hour, on the hour by the PC's clock, whether or not
// anything changed: at any other moment the writing itself would show when somebody connected, or
// when the PC woke or sharing started.
// An hour that began while the PC slept, or before the program had started, is left out.
const summaryVersion = 1

// summaryLate is how long after the hour the value may still be written. The host looks at every
// tick, so a later look, or one this long after the look before, means that the PC was asleep.
const summaryLate = 3 * tickEvery

// serversDown is how long a server must have failed, with two tries or more, before the value says
// that it did not answer. The app's own window says so at the first failure, and is right again
// seconds later; the value stays for an hour.
const serversDown = time.Minute

// serversLine is the value's last line, or none when there is nothing sure to say: sharing does
// not run, a server has not been tried yet or has only just failed, or people are connected, when the
// window does not say "Server not answering" either (SnowflakeSummary.Running in the app).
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

// summaryLines is the value's text, one name=value a line, or nil when the totals are not of the
// day that now is in: they only move forward, so after the clock was set back they are ahead.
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

// localHour numbers the hour of the PC's clock that now is in, and says how far into it now is.
// The clock's own hour, and not UTC's: a day starts at one, also where the two are half an hour
// apart.
func localHour(now time.Time) (hour int64, in time.Duration) {
	_, off := now.Zone()
	s := now.Unix() + int64(off)
	return s / 3600, time.Duration(s%3600) * time.Second
}

// writeSummary writes the value if a new hour has just begun. The first look only notes the
// hour, and so does one after a sleep or with the clock set back by hours: the registry keeps
// the time of a key's last change, and a write at a start or a wake would tell everybody when
// that was. An hour that comes twice, at the end of summer time or with the clock put back a
// little, is written at most once: if it had only been noted, it is left out. Go reads the time
// zone once: after a change of zone the hours are the old zone's until the program starts again.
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
