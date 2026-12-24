// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"encoding/json"
	"errors"
	"fmt"
	"path/filepath"
	"slices"
	"strings"
	"time"
)

// The last 30 days, one entry each, in past-days.json beside state.json. Traffic is entered under the
// date the clock shows, whatever day the totals in state.json are at.
// See docs/snowflake-host-design-notes.md, "Past days file".

const daysName = "past-days.json"

const (
	daysVersion = 1
	daysShown   = 30 // the days before today that are kept
	// daysMost is more than daysShown, as old days wait for daysWait
	daysMost = 60
	// daysWait is how long a day must have been too old before it is deleted: the clock may be wrong
	daysWait = time.Hour
)

// PastDay is what was shared on one day.
type PastDay struct {
	Date string `json:"date"` // local date, YYYY-MM-DD
	KB   int64  `json:"kb"`   // in and out together
	Conn int64  `json:"connections"`
}

// daysRecord is what past-days.json holds.
type daysRecord struct {
	Version int `json:"version"`
	// OwnTo: while state.json's day is no later than this date, its totals are not that day's alone, and
	// the entries here are the whole count.
	OwnTo string `json:"ownTo,omitempty"`
	// Skipped is not about the days (clockback.go). It is here because an older host refuses a
	// state.json with a field it does not know.
	Skipped *clockSkip `json:"skipped,omitempty"`
	Days    []PastDay  `json:"days"` // oldest first, each date once
}

func DaysPath(statePath string) string { return filepath.Join(filepath.Dir(statePath), daysName) }

func readDays(path string) (daysRecord, error) {
	var r daysRecord
	found, err := readKept(path, "past days", daysVersion, &r)
	if !found || err != nil {
		return daysRecord{}, err
	}
	ok := r.Version == daysVersion && len(r.Days) <= daysMost && (r.OwnTo == "" || isDay(r.OwnTo))
	for i, d := range r.Days {
		// a date is a label on the metrics page, where one given twice fails the whole page
		ok = ok && isDay(d.Date) && (i == 0 || r.Days[i-1].Date < d.Date) &&
			min(d.KB, d.Conn) >= 0 && max(d.KB, d.Conn) <= pastMaxCount
	}
	if !ok {
		return daysRecord{}, errors.New("the file of past days has values out of range")
	}
	return r, nil
}

// setDays takes what readDays gave: at the start, or at a Save once the file can be read, and then adds
// what was counted meanwhile. Caller holds mu, or is the only one to have the ledger.
func (l *Ledger) setDays(r daysRecord, err error) {
	l.daysErr = err
	l.daysDirty = l.daysDirty || err != nil
	if errors.Is(err, errPastUnread) {
		return
	}
	held, own, since := l.daysHeld, r.OwnTo, l.days
	l.days = r.Days
	if isDay(held.Date) && own < held.Date { // the file is not written while its day runs
		if e := l.raiseDay(held); e.KB > held.KB || e.Conn > held.Conn {
			own = held.Date // state.json was lost during the day, and counts from there
		}
	}
	if n := len(l.days); n > 0 && l.days[n-1].Date > held.Date {
		own = max(own, l.days[n-1].Date) // the host died between the two files
	}
	for _, d := range since {
		e := l.day(d.Date)
		e.KB, e.Conn = min(e.KB+d.KB, pastMaxCount), min(e.Conn+d.Conn, pastMaxCount)
	}
	l.daysOwn = max(l.daysOwn, own)
	if l.skip == nil && !l.skipOver && r.Skipped.ok(l.t.Day) {
		l.skip = r.Skipped
	} else if r.Skipped != nil {
		l.daysDirty = true // one that counts no more leaves the file
	}
	l.trimDays()
}

func (l *Ledger) stateDay() PastDay {
	return PastDay{
		Date: l.t.Day,
		KB:   min(min(l.t.DayInKB, pastMaxCount)+min(l.t.DayOutKB, pastMaxCount), pastMaxCount),
		Conn: min(l.t.DayConn, pastMaxCount),
	}
}

// raiseDay makes the entry for d's date no less than d, and returns it. Caller as for setDays.
func (l *Ledger) raiseDay(d PastDay) PastDay {
	if d.KB == 0 && d.Conn == 0 {
		if i, found := l.findDay(d.Date); found {
			return l.days[i]
		}
		return d
	}
	e := l.day(d.Date)
	e.KB, e.Conn = min(max(e.KB, d.KB), pastMaxCount), min(max(e.Conn, d.Conn), pastMaxCount)
	return *e
}

// findDay is where a date's entry is, or would be. Caller as for setDays.
func (l *Ledger) findDay(date string) (i int, found bool) {
	return slices.BinarySearchFunc(l.days, date, func(d PastDay, s string) int { return strings.Compare(d.Date, s) })
}

// day is the entry for a date, made if there is none. Caller as for setDays.
func (l *Ledger) day(date string) *PastDay {
	i, found := l.findDay(date)
	if !found {
		l.days = slices.Insert(l.days, i, PastDay{Date: date})
	}
	return &l.days[i]
}

// trimDays keeps the file within daysMost. The first day after today goes, which a clock that was ahead
// counted, or else the oldest. Caller as for setDays.
func (l *Ledger) trimDays() {
	today := time.Unix(l.seen, 0).Format(dayLayout)
	for len(l.days) > daysMost {
		i, found := l.findDay(today)
		if found {
			i++
		}
		if i == len(l.days) {
			i = 0
		}
		l.days = slices.Delete(l.days, i, i+1)
	}
}

// addDay counts KB and connections into the day the clock shows. Caller holds mu and has rolled.
func (l *Ledger) addDay(now time.Time, kb, conns int64) {
	if kb == 0 && conns == 0 {
		return
	}
	date := now.Format(dayLayout)
	if !isDay(date) { // the year 10000: the file could not be read again
		return
	}
	e := l.day(date)
	e.KB, e.Conn = min(e.KB+min(kb, pastMaxCount), pastMaxCount), min(e.Conn+min(conns, pastMaxCount), pastMaxCount)
	l.trimDays()
	if date != l.t.Day { // the clock was put back: state.json counts this into its own, later day
		l.daysDirty = true
		if isDay(l.t.Day) {
			l.daysOwn = max(l.daysOwn, l.t.Day)
		}
	}
	if l.daysOwn >= l.t.Day {
		l.daysDirty = true
	}
}

// daysFrom is the oldest date still shown. It counts in UTC, where every date has a noon.
func daysFrom(now time.Time) string {
	y, m, d := now.Date()
	return time.Date(y, m, d-daysShown, 12, 0, 0, 0, time.UTC).Format(dayLayout)
}

// dropOldDays deletes the days that have been too old for daysWait. The wait runs by Go's monotonic
// clock, which setting the PC's does not move. Caller holds mu.
func (l *Ledger) dropOldDays(now time.Time) {
	from := daysFrom(now)
	if len(l.days) == 0 || l.days[0].Date >= from {
		l.daysOld = time.Time{}
		return
	}
	if l.daysOld.IsZero() {
		l.daysOld = now
	}
	if now.Sub(l.daysOld) >= daysWait {
		l.days = slices.DeleteFunc(l.days, func(d PastDay) bool { return d.Date < from })
		l.daysOld, l.daysDirty = time.Time{}, true
	}
}

// Days returns the days before today that are not too old, oldest first. One with nothing shared is
// left out.
func (l *Ledger) Days(now time.Time) []PastDay {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	from, today := daysFrom(now), now.Format(dayLayout)
	var days []PastDay
	for _, d := range l.days {
		if d.Date >= from && d.Date < today {
			days = append(days, d)
		}
	}
	return days
}

// DaysUnread says whether past-days.json is there and cannot be read yet, and what its last reading said.
func (l *Ledger) DaysUnread() (unread bool, err error) {
	l.mu.Lock()
	defer l.mu.Unlock()
	return errors.Is(l.daysErr, errPastUnread), l.daysErr
}

func (l *Ledger) readDaysAgain(statePath string) {
	if unread, _ := l.DaysUnread(); !unread {
		return
	}
	days, err := readDays(DaysPath(statePath))
	if errors.Is(err, errPastUnread) {
		return
	}
	l.mu.Lock()
	l.setDays(days, err)
	l.mu.Unlock()
}

// daysData is pastData for the days.
func (l *Ledger) daysData() ([]byte, error) {
	if !l.daysDirty || errors.Is(l.daysErr, errPastUnread) || errors.Is(l.daysErr, errPastNewer) {
		return nil, nil
	}
	data, err := json.MarshalIndent(daysRecord{
		Version: daysVersion,
		OwnTo:   l.daysOwn,
		Skipped: l.skip,
		Days:    append([]PastDay{}, l.days...),
	}, "", "  ")
	if err != nil {
		return nil, err
	}
	l.daysDirty = false
	return append(data, '\n'), nil
}

func (l *Ledger) writeDays(statePath string, data []byte) error {
	if data == nil {
		return nil
	}
	err := writeReplacing(DaysPath(statePath), ".past-days-*.tmp", data)
	if err != nil {
		l.mu.Lock()
		l.daysDirty = true
		l.mu.Unlock()
		return fmt.Errorf("the past days: %w", err)
	}
	return nil
}
