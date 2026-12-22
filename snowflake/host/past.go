// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"time"
)

// The months that have ended: when a cap period ends, its totals are kept as one entry in
// past-months.json (pastName), beside state.json, so the app can show what was shared over time. The
// file also holds the first day counted in the running period. Save writes it before state.json.
// See docs/snowflake-host-design-notes.md, "Past months file".

// pastName is the file beside state.json that holds the months that have ended.
const pastName = "past-months.json"

const (
	pastVersion  = 1
	pastMost     = 24
	pastMaxSize  = 64 * 1024
	pastMaxCount = 1 << 53 // the largest count an entry holds, so that adding two never overflows
	dayLayout    = "2006-01-02"
)

// errPastUnread is a file of past months or days that is there and could not be read; errPastNewer
// is one that a newer host wrote. readKept puts "the past months" or "the past days" before them.
var (
	errPastUnread = errors.New("could not be read")
	errPastNewer  = errors.New("were written by a newer version, and stay as they are")
)

// PastMonth is what was shared in one cap period that has ended.
type PastMonth struct {
	PeriodStart int64  `json:"periodStart"` // unix seconds: the period start it was counted with
	From        string `json:"from"`        // local date, YYYY-MM-DD: the first day counted
	To          string `json:"to"`          // local date: the period's last day
	InKB        int64  `json:"inKB"`
	OutKB       int64  `json:"outKB"`
	Conn        int64  `json:"connections"`
}

// pastRecord is what past-months.json holds.
type pastRecord struct {
	Version     int         `json:"version"`
	PeriodStart int64       `json:"periodStart"` // the period that is running, as state.json has it
	CapDay      int         `json:"capDay"`
	From        string      `json:"from"`   // the first day counted in it
	Months      []PastMonth `json:"months"` // oldest first
}

// PastPath is the file of past months that goes with the state.json at statePath.
func PastPath(statePath string) string { return filepath.Join(filepath.Dir(statePath), pastName) }

// readKept reads a file beside state.json that holds what is over (what names it in errors) into v:
// found is false when there is none. The errors errPastUnread and errPastNewer are the ones that
// leave the file as it is.
func readKept(path, what string, version int, v any) (found bool, err error) {
	f, err := os.Open(path)
	if errors.Is(err, os.ErrNotExist) {
		return false, nil
	}
	if err != nil {
		return false, fmt.Errorf("the %s %w: %w", what, errPastUnread, err)
	}
	defer f.Close()
	data, err := io.ReadAll(io.LimitReader(f, pastMaxSize+1))
	if err != nil {
		return false, fmt.Errorf("the %s %w: %w", what, errPastUnread, err)
	}
	if len(data) > pastMaxSize {
		return false, fmt.Errorf("the file of %s is too long", what)
	}
	var head struct {
		Version int `json:"version"`
	}
	if json.Unmarshal(data, &head) == nil && head.Version > version {
		return false, fmt.Errorf("the %s %w", what, errPastNewer)
	}
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.DisallowUnknownFields()
	if err := dec.Decode(v); err != nil {
		return false, fmt.Errorf("the file of %s is corrupt: %w", what, err)
	}
	return true, nil
}

// readPast reads past-months.json. A missing file is no months and no error; one that cannot be
// used is no months and an error that says so (readKept), for the host to log.
func readPast(path string) (pastRecord, error) {
	var r pastRecord
	found, err := readKept(path, "past months", pastVersion, &r)
	if !found || err != nil {
		return pastRecord{}, err
	}
	if r.Version != pastVersion || r.PeriodStart <= 0 || r.CapDay < 1 || r.CapDay > 28 || !isDay(r.From) || len(r.Months) > pastMost {
		return pastRecord{}, errors.New("the file of past months has values out of range")
	}
	seen := map[[2]string]bool{}
	for _, m := range r.Months {
		days := [2]string{m.From, m.To}
		// the days are the labels on the metrics page, where a pair given twice would fail the whole page
		if seen[days] || m.PeriodStart <= 0 || !isDay(m.From) || !isDay(m.To) || m.From > m.To ||
			min(m.InKB, m.OutKB, m.Conn) < 0 || max(m.InKB, m.OutKB, m.Conn) > pastMaxCount {
			return pastRecord{}, errors.New("the file of past months has values out of range")
		}
		seen[days] = true
	}
	return r, nil
}

// isDay says whether s is a date that exists, as YYYY-MM-DD.
func isDay(s string) bool {
	_, err := time.Parse(dayLayout, s)
	return err == nil && dayPattern.MatchString(s)
}

// periodDay is local midnight on the first day of the period that has this start, in loc, even
// when the start was counted in another time zone (up to a day and a half away).
func periodDay(start int64, capDay int, loc *time.Location) time.Time {
	return PeriodStart(time.Unix(start, 0).In(loc).Add(36*time.Hour), capDay)
}

// firstDay is the first day counted in the running period when no file says it: the period's
// first day, or the day the totals were first made if that is later. Caller holds mu.
func (l *Ledger) firstDay(loc *time.Location) string {
	first := periodDay(l.t.PeriodStart, l.t.CapDay, loc).Format(dayLayout)
	if l.since > 0 {
		if made := time.Unix(l.since, 0).In(loc).Format(dayLayout); made > first && made <= l.t.Day {
			return made
		}
	}
	return first
}

// setPast takes what readPast gave, for the totals the ledger has: at start, before they are
// rolled forward, and again at a Save once a file that could not be read then can be. Months that
// ended meanwhile are added to the file's. Caller holds mu, or is the only one to have the ledger.
func (l *Ledger) setPast(r pastRecord, err error, loc *time.Location) {
	l.pastUnread, l.pastKeep = errors.Is(err, errPastUnread), errors.Is(err, errPastNewer)
	l.pastDirty = true
	if err != nil {
		return
	}
	ended := l.past
	l.past = r.Months
	for _, m := range ended {
		l.enter(m)
	}
	if r.PeriodStart != l.t.PeriodStart || r.CapDay != l.t.CapDay || r.From > l.t.Day {
		return
	}
	// totals made after the file was written (state.json was lost) begin on the day they were made
	if l.since > 0 && r.From < time.Unix(l.since, 0).In(loc).Format(dayLayout) {
		return
	}
	l.from, l.pastDirty = r.From, len(ended) > 0
}

// endPeriod keeps the running period's totals as a past month. Called by roll before it starts
// the next period. Caller holds mu.
func (l *Ledger) endPeriod(loc *time.Location) {
	if l.t.MonthInKB == 0 && l.t.MonthOutKB == 0 && l.t.MonthConn == 0 {
		return
	}
	first := periodDay(l.t.PeriodStart, l.t.CapDay, loc)
	m := PastMonth{PeriodStart: l.t.PeriodStart, From: l.from, To: NextPeriodStart(first, l.t.CapDay).AddDate(0, 0, -1).Format(dayLayout),
		InKB: l.t.MonthInKB, OutKB: l.t.MonthOutKB, Conn: l.t.MonthConn}
	if m.From == "" || m.From > m.To {
		m.From = first.Format(dayLayout)
	}
	l.enter(m)
}

// enter puts m among the months that have ended. Caller holds mu, or is the only one to have the
// ledger.
func (l *Ledger) enter(m PastMonth) {
	m.InKB, m.OutKB, m.Conn = min(m.InKB, pastMaxCount), min(m.OutKB, pastMaxCount), min(m.Conn, pastMaxCount)
	for i := range l.past {
		p := &l.past[i]
		if p.PeriodStart == m.PeriodStart { // already entered, and state.json was not written after it
			p.InKB, p.OutKB, p.Conn = max(p.InKB, m.InKB), max(p.OutKB, m.OutKB), max(p.Conn, m.Conn)
			return
		}
		if p.From == m.From && p.To == m.To { // the same days, counted in two parts
			p.PeriodStart = m.PeriodStart
			p.InKB, p.OutKB, p.Conn = min(p.InKB+m.InKB, pastMaxCount), min(p.OutKB+m.OutKB, pastMaxCount), min(p.Conn+m.Conn, pastMaxCount)
			return
		}
	}
	l.past = append(l.past, m)
	if len(l.past) > pastMost {
		l.past = append([]PastMonth(nil), l.past[len(l.past)-pastMost:]...)
	}
}

// Past returns the months that are over, oldest first.
func (l *Ledger) Past(now time.Time) []PastMonth {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	var over []PastMonth
	for _, m := range l.past {
		if m.To < l.t.Day { // YYYY-MM-DD strings compare in date order
			over = append(over, m)
		}
	}
	return over
}

// readPastAgain tries once more to read a file of past months that could not be read before.
// While it still cannot be read nothing changes, and that is not a failed save: nothing is
// written to it meanwhile (pastData), and the host has said so once (PuddleJumper#273). Once it
// can be read, what the reading said is kept for the host to log (TakePastNote).
func (l *Ledger) readPastAgain(statePath string) {
	l.mu.Lock()
	unread := l.pastUnread
	l.mu.Unlock()
	if !unread {
		return
	}
	r, err := readPast(PastPath(statePath))
	if errors.Is(err, errPastUnread) {
		return
	}
	l.mu.Lock()
	l.setPast(r, err, time.Local)
	l.pastNote, l.pastNoted = err, true
	l.mu.Unlock()
}

// PastUnread says whether the file of past months is there and cannot be read yet.
func (l *Ledger) PastUnread() bool {
	l.mu.Lock()
	defer l.mu.Unlock()
	return l.pastUnread
}

// TakePastNote gives, once, what happened when a file of past months that could not be read was
// read at last: ok is false when there is nothing new; err is nil when the months were taken.
func (l *Ledger) TakePastNote() (err error, ok bool) {
	l.mu.Lock()
	defer l.mu.Unlock()
	err, ok = l.pastNote, l.pastNoted
	l.pastNote, l.pastNoted = nil, false
	return err, ok
}

// pastData is what past-months.json is to hold, or nil when it is not to be written: nothing
// changed, or the file there is to stay as it is. Caller holds mu.
func (l *Ledger) pastData() ([]byte, error) {
	if !l.pastDirty || l.pastUnread || l.pastKeep {
		return nil, nil
	}
	r := pastRecord{Version: pastVersion, PeriodStart: l.t.PeriodStart, CapDay: l.t.CapDay, From: l.from, Months: append([]PastMonth{}, l.past...)}
	data, err := json.MarshalIndent(r, "", "  ")
	if err != nil {
		return nil, err
	}
	l.pastDirty = false
	return append(data, '\n'), nil
}

// writePast writes past-months.json, when there is something to write.
func (l *Ledger) writePast(statePath string, data []byte) error {
	if data == nil {
		return nil
	}
	err := writeReplacing(PastPath(statePath), ".past-months-*.tmp", data)
	if err != nil {
		l.mu.Lock()
		l.pastDirty = true
		l.mu.Unlock()
		return fmt.Errorf("the past months: %w", err)
	}
	return nil
}
