// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"slices"
	"time"
)

// A clock that was ahead has moved the month and the day in state.json, and would hold a used data limit
// until its wrong date comes. Once it is put right, the totals follow it back. A clock that is behind looks
// the same but must give nothing back: only one that was ahead has skipped dates before, and at least as many
// as it goes back. In every doubt nothing is followed and the limit holds.
// See docs/snowflake-host-design-notes.md, "Data cap and totals", at the clock that was ahead.

// clockWait is longer than the 26 hours between the farthest time zones, which any account may choose.
const clockWait = 48 * time.Hour

// clockWaitLeft is what is always still to come of clockWait after missing dates, for the same reason.
const clockWaitLeft = 27 * time.Hour

// clockSkip is the largest skip of dates since a month last began in its turn, and the wait after it.
type clockSkip struct {
	From string `json:"from"` // the last date before it
	To   string `json:"to"`   // the first date after it
	// BackSince is when the clock was found put right, by its own reading, 0 while there is no wait
	BackSince int64 `json:"backSince,omitempty"`
	// Day is state.json's day then: one that has moved since ends the wait, also when this file is an old one
	Day string `json:"day,omitempty"`
	// Seen is the date at the last look, and WaitFrom is BackSince, or later when dates were missing
	Seen     string `json:"seen,omitempty"`
	WaitFrom int64  `json:"waitFrom,omitempty"`
	// GapFrom and GapTo are the largest gap in the wait: the next skip, as GapTo may be a second wrong date
	GapFrom string `json:"gapFrom,omitempty"`
	GapTo   string `json:"gapTo,omitempty"`
}

// noWait ends the wait and says whether there was one.
func (s *clockSkip) noWait() bool {
	was := s.BackSince != 0
	*s = clockSkip{From: s.From, To: s.To}
	return was
}

// afterGap leaves the missing dates out of the wait: the PC was off, or today is a second wrong date.
func (s *clockSkip) afterGap(now time.Time, today string) {
	if daysApart(s.Seen, today) >= daysApart(s.GapFrom, s.GapTo) {
		s.GapFrom, s.GapTo = s.Seen, today
	}
	from := time.Unix(s.WaitFrom, 0)
	seen, _ := time.ParseInLocation(dayLayout, s.Seen, now.Location())
	waited := max(0, min(seen.AddDate(0, 0, 1).Sub(from), now.Sub(from), clockWait-clockWaitLeft))
	s.WaitFrom = now.Add(-waited).Unix()
}

// next is the skip that stays after the totals have followed the clock to today.
func (s *clockSkip) next(today string) *clockSkip {
	gap := &clockSkip{From: s.GapFrom, To: s.GapTo}
	if !gap.ok(today) {
		return nil
	}
	return gap
}

func daysApart(a, b string) int {
	from, err := time.Parse(dayLayout, a)
	to, err2 := time.Parse(dayLayout, b)
	if err != nil || err2 != nil {
		return 0
	}
	return int(to.Sub(from) / (24 * time.Hour)) // UTC has no day of 23 hours
}

// beforeProgram knows a clock that starts again at its maker's date.
func beforeProgram(date string) bool {
	return date < time.Unix(stoppedFloor, 0).UTC().Format(dayLayout)
}

// ok says whether a skip from the file can be one of totals that have reached the date day.
func (s *clockSkip) ok(day string) bool {
	return s != nil && isDay(s.From) && isDay(s.To) && !beforeProgram(s.From) &&
		daysApart(s.From, s.To) > 1 && s.To <= day && s.BackSince >= 0
}

// noteSkip is told each time the day moves forward. Caller holds mu.
func (l *Ledger) noteSkip(from, to string, newPeriod bool) {
	n := daysApart(from, to)
	if s := l.skip; s != nil && s.BackSince != 0 {
		// from is a wrong date here, or the clock was behind: only a new month is worth that doubt
		if n > 1 && newPeriod && s.Day == from && isDay(s.Seen) && s.Seen < from {
			from, n = s.Seen, daysApart(s.Seen, to)
		}
		l.daysDirty = s.noWait() || l.daysDirty
	}
	switch {
	case n > 1 && !beforeProgram(from) && (l.skip == nil || n >= daysApart(l.skip.From, l.skip.To)):
		l.skip = &clockSkip{From: from, To: to}
	case n == 1 && newPeriod: // so the clock is right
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

// followBack takes the month and the day back to a clock that was put right. Caller holds mu.
func (l *Ledger) followBack(now time.Time) {
	today := now.Format(dayLayout)
	if l.skip == nil || !l.waited(now, today) {
		return
	}
	// without the other two files the count would be too low, and beside a state.json that must stay
	// nothing would keep what is taken out of them
	if l.kept() || l.pastUnread || l.pastKeep || errors.Is(l.daysErr, errPastUnread) || errors.Is(l.daysErr, errPastNewer) {
		return
	}
	l.moveBack(now, today)
}

// waited begins, goes on with or ends the wait, and says whether it is over with the clock still behind.
// Caller holds mu.
func (l *Ledger) waited(now time.Time, today string) bool {
	s := l.skip
	behind := daysApart(today, l.t.Day)
	if behind < 0 { // noteSkip is next and needs Seen
		return false
	}
	// one more, as two dates give a length to a day only
	if behind == 0 || behind > daysApart(s.From, s.To)+1 || today < s.From {
		l.daysDirty = s.noWait() || l.daysDirty
		return false
	}
	if s.BackSince == 0 || s.WaitFrom < s.BackSince || now.Unix() < s.WaitFrom || s.Day != l.t.Day || !isDay(s.Seen) {
		*s = clockSkip{From: s.From, To: s.To, BackSince: now.Unix(), WaitFrom: now.Unix(), Day: l.t.Day, Seen: today}
		l.daysDirty = true
		l.daysOwn = max(l.daysOwn, l.t.Day) // for lostDays
		return false
	}
	if s.Seen != today {
		if daysApart(s.Seen, today) > 1 {
			s.afterGap(now, today)
		}
		s.Seen, l.daysDirty = today, true
	}
	return now.Sub(time.Unix(s.WaitFrom, 0)) >= clockWait
}

// moveBack makes the totals those of today. Caller holds mu.
func (l *Ledger) moveBack(now time.Time, today string) {
	s := l.skip
	since := time.Unix(s.BackSince, 0).In(now.Location())
	lost := l.lostDays(since.Format(dayLayout), today)
	// the month in which the clock was put right gets everything, less what the days of a newer one have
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

// lostDays is what state.json counted since the clock was put right and the days lack, because
// past-days.json could not be written before a restart. Caller holds mu.
func (l *Ledger) lostDays(since, today string) int64 {
	return max(0, l.stateDay().KB-l.countedOn(l.t.Day, l.t.Day).KB-l.countedOn(since, today).KB)
}

// takeBack adds to the running month the past ones that end on or after first. One that ended before the
// jump was over and stays. Caller holds mu.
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

// beginAgain begins the month at start with what its days up to today have, and lost. Caller holds mu.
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

// bothWays splits KB into in and out: half each, as relayed traffic goes both ways. Caller holds mu.
func (l *Ledger) bothWays(kb int64) (in, out int64) {
	in = min(kb/2, l.t.MonthInKB)
	out = min(kb-in, l.t.MonthOutKB)
	return min(kb-out, l.t.MonthInKB), out
}

func (l *Ledger) countedOn(first, last string) (sum PastDay) {
	for _, d := range l.days {
		if d.Date >= first && d.Date <= last {
			sum.KB, sum.Conn = min(sum.KB+d.KB, pastMaxCount), min(sum.Conn+d.Conn, pastMaxCount)
		}
	}
	return sum
}

// TakeFollowed says once that the totals have followed the clock back.
func (l *Ledger) TakeFollowed() bool {
	l.mu.Lock()
	defer l.mu.Unlock()
	did := l.followed
	l.followed = false
	return did
}
