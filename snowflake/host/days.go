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

// The last 30 days, one entry each, in past-days.json (daysName) beside state.json, so the app can
// show them as a chart (PuddleJumper#315). Traffic is entered under the date the clock shows, so a
// clock put right after a mistake goes on where it left off, whatever the totals in state.json do.
// See docs/snowflake-host-design-notes.md, "Past days file".

// daysName is the file beside state.json that holds the days.
const daysName = "past-days.json"

const (
	daysVersion = 1
	daysShown   = 30 // the days before today that are kept
	// daysMost is the most entries the file holds: more than daysShown, as old ones wait for daysWait
	daysMost = 60
	// daysWait is how long a day must have been too old before it is deleted, so that a clock set
	// far ahead by mistake does not cost the days when it is put right soon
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
	Version int       `json:"version"`
	Days    []PastDay `json:"days"` // oldest first, each date once
}

// DaysPath is the file of days that goes with the state.json at statePath.
func DaysPath(statePath string) string { return filepath.Join(filepath.Dir(statePath), daysName) }

// readDays reads past-days.json, with the errors readPast has.
func readDays(path string) ([]PastDay, error) {
	var r daysRecord
	found, err := readKept(path, "past days", daysVersion, &r)
	if !found || err != nil {
		return nil, err
	}
	ok := r.Version == daysVersion && len(r.Days) <= daysMost
	for i, d := range r.Days {
		// a date is a label on the metrics page, where one given twice would fail the whole page
		ok = ok && isDay(d.Date) && (i == 0 || r.Days[i-1].Date < d.Date) &&
			min(d.KB, d.Conn) >= 0 && max(d.KB, d.Conn) <= pastMaxCount
	}
	if !ok {
		return nil, errors.New("the file of past days has values out of range")
	}
	return r.Days, nil
}

// setDays takes what readDays gave: at start, and again at a Save once a file that could not be
// read then can be. Where both have a date, the larger counts are the whole day. The day in
// state.json is entered too: past-days.json is not written while that day runs. Caller holds mu, or
// is the only one to have the ledger.
func (l *Ledger) setDays(days []PastDay, err error) {
	l.daysErr = err
	l.daysDirty = l.daysDirty || err != nil
	today := PastDay{Date: l.t.Day, KB: min(l.t.DayInKB, pastMaxCount) + min(l.t.DayOutKB, pastMaxCount), Conn: l.t.DayConn}
	for _, d := range append(slices.Clone(days), today) {
		if d.KB == 0 && d.Conn == 0 {
			continue
		}
		e := l.day(d.Date)
		e.KB, e.Conn = min(max(e.KB, d.KB), pastMaxCount), min(max(e.Conn, d.Conn), pastMaxCount)
	}
	l.trimDays()
}

// day is the entry for a date, made if there is none. Caller holds mu, or is the only one to have
// the ledger.
func (l *Ledger) day(date string) *PastDay {
	i, found := slices.BinarySearchFunc(l.days, date, func(d PastDay, s string) int { return strings.Compare(d.Date, s) })
	if !found {
		l.days = slices.Insert(l.days, i, PastDay{Date: date})
	}
	return &l.days[i]
}

// trimDays keeps the file within daysMost. Caller holds mu, or is the only one to have the ledger.
func (l *Ledger) trimDays() {
	if over := len(l.days) - daysMost; over > 0 {
		l.days = slices.Delete(l.days, 0, over)
	}
}

// addDay counts KB and connections into the day the clock shows. Caller holds mu and has rolled.
func (l *Ledger) addDay(now time.Time, kb, conns int64) {
	if kb == 0 && conns == 0 {
		return
	}
	date := now.Format(dayLayout)
	e := l.day(date)
	e.KB, e.Conn = min(e.KB+min(kb, pastMaxCount), pastMaxCount), min(e.Conn+min(conns, pastMaxCount), pastMaxCount)
	l.trimDays()
	if date != l.t.Day { // the clock was put back: state.json does not have this day
		l.daysDirty = true
	}
}

// daysFrom is the oldest date still shown at now. It counts in UTC, where every date has a noon.
func daysFrom(now time.Time) string {
	y, m, d := now.Date()
	return time.Date(y, m, d-daysShown, 12, 0, 0, 0, time.UTC).Format(dayLayout)
}

// dropOldDays deletes the days that have been too old for daysWait. The wait is measured from the
// first reading that found one, by a clock that setting the PC's does not move, and starts again
// with the service. Called by roll. Caller holds mu.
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

// Days returns the days before today that are not too old, oldest first. A day with nothing
// shared has no entry.
func (l *Ledger) Days(now time.Time) []PastDay {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	from, today := daysFrom(now), now.Format(dayLayout)
	var days []PastDay
	for _, d := range l.days {
		if d.Date >= from && d.Date < today { // YYYY-MM-DD strings compare in date order
			days = append(days, d)
		}
	}
	return days
}

// DaysUnread says whether the file of days is there and cannot be read yet; err is what its last
// reading said, nil when it was taken.
func (l *Ledger) DaysUnread() (unread bool, err error) {
	l.mu.Lock()
	defer l.mu.Unlock()
	return errors.Is(l.daysErr, errPastUnread), l.daysErr
}

// readDaysAgain is readPastAgain for the days.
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

// daysData is what past-days.json is to hold, or nil when it is not to be written: nothing changed,
// or the file there is to stay as it is. Caller holds mu.
func (l *Ledger) daysData() ([]byte, error) {
	if !l.daysDirty || errors.Is(l.daysErr, errPastUnread) || errors.Is(l.daysErr, errPastNewer) {
		return nil, nil
	}
	data, err := json.MarshalIndent(daysRecord{Version: daysVersion, Days: append([]PastDay{}, l.days...)}, "", "  ")
	if err != nil {
		return nil, err
	}
	l.daysDirty = false
	return append(data, '\n'), nil
}

// writeDays writes past-days.json, when there is something to write.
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
