// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"slices"
	"time"
)

// A clock that was ahead and has been put right (PuddleJumper#318). The period and the day in
// state.json only move forward (roll), so the wrong date would hold them, and a data limit that is
// used up, until it comes. A clock that is behind looks the same, and must go on holding them: put
// right, it would start the limit again. What tells the two apart is the jump: a clock that was ahead
// has skipped dates, and goes back by no more than it skipped. An empty clock battery goes back by
// years with nothing skipped. So the largest skip is kept, in past-days.json (days.go), and the
// totals follow the clock back once it has been behind by no more than that for clockWait. Then the
// month holds everything that was counted, what it had before the jump and what stands under wrong
// dates included, and a month that has begun meanwhile holds what its own days had. In every doubt
// nothing is followed, and the limit holds.
// See docs/snowflake-host-design-notes.md, "A clock that was ahead".

// clockWait is how long the clock must have been behind the totals. It has to be longer than the
// 26 hours between the first and the last time zone: every account on the PC may change the zone, and
// after a day the date could still be behind by that alone.
const clockWait = 48 * time.Hour

// clockWaitLeft is what is still to come of it after dates were missing: over the same 26 hours.
const clockWaitLeft = 27 * time.Hour

// clockSkip is the largest skip of dates since a period last began without one.
type clockSkip struct {
	From string `json:"from"` // local date: the last day before it
	To   string `json:"to"`   // local date: the first day after it, two days later or more
	// BackSince is when the clock was first found behind the totals by no more than the skip (unix
	// seconds, by that clock), 0 while it is not
	BackSince int64 `json:"backSince,omitempty"`
	// Day is state.json's day at that time. A day that has moved since says that the clock was not
	// behind all the while, also when this file is older than state.json and does not say so
	Day string `json:"day,omitempty"`
	// Seen is the date at the last look while it is behind, and WaitFrom is from when the wait counts:
	// BackSince, or later when dates were missing in between
	Seen     string `json:"seen,omitempty"`
	WaitFrom int64  `json:"waitFrom,omitempty"`
	// GapFrom and GapTo are the largest gap in the wait: the next skip, as GapTo may be a second wrong date
	GapFrom string `json:"gapFrom,omitempty"`
	GapTo   string `json:"gapTo,omitempty"`
}

// noWait ends the wait, if there is one, and says whether there was.
func (s *clockSkip) noWait() bool {
	was := s.BackSince != 0
	*s = clockSkip{From: s.From, To: s.To}
	return was
}

// afterGap takes the dates since Seen out of the wait: the PC was off, or this date is a second wrong
// one. Then clockWaitLeft is still to come, whatever was waited before.
func (s *clockSkip) afterGap(now time.Time, today string) {
	if daysApart(s.Seen, today) >= daysApart(s.GapFrom, s.GapTo) {
		s.GapFrom, s.GapTo = s.Seen, today
	}
	from := time.Unix(s.WaitFrom, 0)
	seen, _ := time.ParseInLocation(dayLayout, s.Seen, now.Location())
	waited := max(0, min(seen.AddDate(0, 0, 1).Sub(from), now.Sub(from), clockWait-clockWaitLeft))
	s.WaitFrom = now.Add(-waited).Unix()
}

// next is the skip that is left once the totals have followed the clock to today: nil without a gap.
func (s *clockSkip) next(today string) *clockSkip {
	gap := &clockSkip{From: s.GapFrom, To: s.GapTo}
	if !gap.ok(today) {
		return nil
	}
	return gap
}

// daysApart is how many days the date b is after the date a.
func daysApart(a, b string) int {
	from, err := time.Parse(dayLayout, a)
	to, err2 := time.Parse(dayLayout, b)
	if err != nil || err2 != nil {
		return 0
	}
	return int(to.Sub(from) / (24 * time.Hour)) // both in UTC, where each day has 24 hours
}

// beforeProgram says whether a date is from before this program, so that no right clock can show it: a
// clock that starts again at its maker's date.
func beforeProgram(date string) bool {
	return date < time.Unix(stoppedFloor, 0).UTC().Format(dayLayout)
}

// ok says whether a skip read from the file can be one of totals that have reached the date day.
func (s *clockSkip) ok(day string) bool {
	return s != nil && isDay(s.From) && isDay(s.To) && !beforeProgram(s.From) &&
		daysApart(s.From, s.To) > 1 && s.To <= day && s.BackSince >= 0
}

// noteSkip is told each time the day moves forward. Caller holds mu.
func (l *Ledger) noteSkip(from, to string, newPeriod bool) {
	n := daysApart(from, to)
	if s := l.skip; s != nil && s.BackSince != 0 {
		// from is a wrong date here, or the clock was behind. Only a new month is worth the doubt
		if n > 1 && newPeriod && s.Day == from && isDay(s.Seen) && s.Seen < from {
			from, n = s.Seen, daysApart(s.Seen, to)
		}
		l.daysDirty = s.noWait() || l.daysDirty
	}
	switch {
	case n > 1 && !beforeProgram(from) && (l.skip == nil || n >= daysApart(l.skip.From, l.skip.To)):
		l.skip = &clockSkip{From: from, To: to}
	case n == 1 && newPeriod: // a month began in its turn: the clock is taken as right
		l.skipOver = true
		if l.skip == nil {
			return
		}
		l.skip = nil
	default:
		return
	}
	l.daysDirty = true
}

// followBack takes the period and the day back to the clock when it was ahead and has been put right
// (see the top of this file). Called by roll before it moves them forward. Caller holds mu.
func (l *Ledger) followBack(now time.Time) {
	s := l.skip
	if s == nil {
		return
	}
	today := now.Format(dayLayout)
	behind := daysApart(today, l.t.Day)
	if behind < 0 { // noteSkip is next, and needs Seen
		return
	}
	// a day more: the two dates of a skip say how long it was to a day
	if behind == 0 || behind > daysApart(s.From, s.To)+1 || today < s.From {
		l.daysDirty = s.noWait() || l.daysDirty
		return
	}
	if s.BackSince == 0 || s.WaitFrom < s.BackSince || now.Unix() < s.WaitFrom || s.Day != l.t.Day || !isDay(s.Seen) {
		s.noWait()
		s.BackSince, s.WaitFrom, s.Day, s.Seen, l.daysDirty = now.Unix(), now.Unix(), l.t.Day, today, true
		l.daysOwn = max(l.daysOwn, l.t.Day) // for lostDays
		return
	}
	if s.Seen != today {
		if daysApart(s.Seen, today) > 1 {
			s.afterGap(now, today)
		}
		s.Seen, l.daysDirty = today, true
	}
	if now.Sub(time.Unix(s.WaitFrom, 0)) < clockWait {
		return
	}
	since := time.Unix(s.BackSince, 0).In(now.Location())
	// what is needed for the count is in the other two files: without them it would be too low. Beside
	// a state.json that is to stay, nothing would keep what is taken out of them
	if l.kept() || l.pastUnread || l.pastKeep || errors.Is(l.daysErr, errPastUnread) || errors.Is(l.daysErr, errPastNewer) {
		return
	}
	lost := l.lostDays(since.Format(dayLayout), today)
	// the month in which the clock was put right gets everything, and one that has begun since is
	// then taken out of it by its days
	if right := PeriodStart(since, l.t.CapDay); right.Before(periodDay(l.t.PeriodStart, l.t.CapDay, now.Location())) {
		l.t.PeriodStart, l.t.Day = right.Unix(), since.Format(dayLayout)
		l.from = l.firstDay(now.Location())
		l.takeBack(max(right.Format(dayLayout), s.From))
		if start := PeriodStart(now, l.t.CapDay); start.After(right) {
			l.beginAgain(start, today, lost)
		}
	}
	l.t.Day = today
	d := l.countedOn(today, today)
	l.t.DayInKB, l.t.DayOutKB = l.bothWays(d.KB + lost)
	l.t.DayConn = min(d.Conn, l.t.MonthConn)
	l.carryIn, l.carryOut = 0, 0
	l.skip, l.followed, l.stateFirst = s.next(today), true, true
	l.dirty, l.pastDirty, l.daysDirty = true, true, true
}

// lostDays is what state.json counted since the clock was put right and the days do not have: a
// past-days.json that could not be written, and then a restart. Other wrong dates make it too much. It is
// too little by what one of these days had before the clock went wrong. Caller holds mu.
func (l *Ledger) lostDays(since, today string) int64 {
	return max(0, l.stateDay().KB-l.countedOn(l.t.Day, l.t.Day).KB-l.countedOn(since, today).KB)
}

// takeBack adds to the running month every past month that ends on or after first: the one the jump
// ended too early, and those counted under wrong dates. first is no earlier than the last day before the
// jump, as a month that ended before that was over. Caller holds mu.
func (l *Ledger) takeBack(first string) {
	l.past = slices.DeleteFunc(slices.Clone(l.past), func(m PastMonth) bool {
		if m.To < first { // YYYY-MM-DD strings compare in date order
			return false
		}
		l.t.MonthInKB = min(l.t.MonthInKB+m.InKB, pastMaxCount)
		l.t.MonthOutKB = min(l.t.MonthOutKB+m.OutKB, pastMaxCount)
		l.t.MonthConn = min(l.t.MonthConn+m.Conn, pastMaxCount)
		l.from = min(l.from, m.From)
		return true
	})
}

// beginAgain ends the running month and begins the one that starts at start, with what its days up to
// today have, and with what was lost of them. The month that ends keeps the rest. Caller holds mu.
func (l *Ledger) beginAgain(start time.Time, today string, lost int64) {
	first := start.Format(dayLayout)
	d := l.countedOn(first, today)
	in, out := l.bothWays(d.KB + lost)
	conn := min(d.Conn, l.t.MonthConn)
	l.t.MonthInKB, l.t.MonthOutKB, l.t.MonthConn = l.t.MonthInKB-in, l.t.MonthOutKB-out, l.t.MonthConn-conn
	l.endPeriod(start.Location())
	l.t.PeriodStart, l.from = start.Unix(), first
	l.t.MonthInKB, l.t.MonthOutKB, l.t.MonthConn = in, out, conn
}

// bothWays splits KB of the running month, in and out in one number as the days have them, into in and
// out. What is relayed comes in and goes out again, so it is half each, as far as the month has that.
// Caller holds mu.
func (l *Ledger) bothWays(kb int64) (in, out int64) {
	in = min(kb/2, l.t.MonthInKB)
	out = min(kb-in, l.t.MonthOutKB)
	return min(kb-out, l.t.MonthInKB), out
}

// countedOn is what the days from first to last have. Caller holds mu.
func (l *Ledger) countedOn(first, last string) (sum PastDay) {
	for _, d := range l.days {
		if d.Date >= first && d.Date <= last {
			sum.KB, sum.Conn = min(sum.KB+d.KB, pastMaxCount), min(sum.Conn+d.Conn, pastMaxCount)
		}
	}
	return sum
}

// TakeFollowed says, once, that the totals have followed the clock back.
func (l *Ledger) TakeFollowed() bool {
	l.mu.Lock()
	defer l.mu.Unlock()
	did := l.followed
	l.followed = false
	return did
}
