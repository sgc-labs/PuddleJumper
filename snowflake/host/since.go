// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"time"
)

// sinceName is the file beside state.json that says when the totals were first made (see the
// top of this file).
const sinceName = "totals-since.json"

const sinceVersion = 1

// sinceRecord is what totals-since.json holds: when the totals were first made, and the
// CapDay, the period's start and the day they had then.
type sinceRecord struct {
	Version     int    `json:"version"`
	Created     int64  `json:"created"`     // unix seconds
	CapDay      int    `json:"capDay"`      // 1 to 28
	PeriodStart int64  `json:"periodStart"` // unix seconds
	Day         string `json:"day"`         // local date, YYYY-MM-DD
}

// SincePath is the since-file that goes with the state.json at statePath.
func SincePath(statePath string) string { return filepath.Join(filepath.Dir(statePath), sinceName) }

// readSince returns the time in the since-file at path if the totals t, as read from
// state.json, can be the ones it describes; 0 otherwise (see the top of this file). The time
// may be later than now: Since holds it back until the clock has passed it. drop says the
// file is there and is never to be used, so it is to be deleted: it is not the one for these
// totals. One that cannot be read now (another program has it open, say) stays for the next start.
func readSince(path string, t Totals, now time.Time) (since int64, drop bool) {
	data, err := os.ReadFile(path)
	if err != nil {
		return 0, false
	}
	if len(data) > 4*1024 {
		return 0, false
	}
	var r sinceRecord
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.DisallowUnknownFields()
	if err := dec.Decode(&r); err != nil || dec.More() {
		return 0, false
	}
	day, ok := sinceDay(r, now.Location())
	if !ok {
		return 0, false
	}
	if !sinceMatches(r, day, t) {
		return 0, true
	}
	return r.Created, false
}

// sinceDay says whether the since-file r is well formed, and returns the day it names, in
// loc.
func sinceDay(r sinceRecord, loc *time.Location) (time.Time, bool) {
	if r.Version != sinceVersion || r.Created <= 0 || r.CapDay < 1 || r.CapDay > 28 || r.PeriodStart <= 0 ||
		r.PeriodStart > r.Created || r.Created-r.PeriodStart > 32*24*3600 || !dayPattern.MatchString(r.Day) {
		return time.Time{}, false
	}
	day, err := time.ParseInLocation("2006-01-02", r.Day, loc)
	return day, err == nil
}

// sinceMatches says whether the totals t can be the ones the well-formed since-file r, made
// on day, describes: t's day is not before r's, and t's period starts no earlier than the
// period, for t's CapDay, that holds r's day. The starts are compared by their day, as t's may
// have been counted in another time zone.
func sinceMatches(r sinceRecord, day time.Time, t Totals) bool {
	// YYYY-MM-DD strings compare in date order
	return t.Day >= r.Day && !periodDay(t.PeriodStart, t.CapDay, day.Location()).Before(PeriodStart(day, t.CapDay))
}

// Since is when the totals were first made (unix seconds), or 0 when that is not known, or
// while the clock at its last reading is before it.
func (l *Ledger) Since() int64 {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.seen < l.since {
		return 0
	}
	return l.since
}

// RecordSince, for totals this ledger made, writes state.json and then the since-file, so
// a since-file never describes totals not on disk. It deletes the old since-file first, so
// if a later step fails the next start gives no time rather than a wrong one. If that
// delete fails, nothing is written and each Save retries it before writing state.json.
// It does nothing for totals read from state.json, while a state.json is there that is to stay
// (kept), or once it has succeeded.
func (l *Ledger) RecordSince(statePath string) error {
	l.mu.Lock()
	made := l.made
	if made != nil && l.kept() {
		l.dropSince = l.bad // of the damaged totals: it goes with them, once they may be put aside
		made = nil
	}
	l.mu.Unlock()
	if made == nil {
		return nil
	}
	sincePath := SincePath(statePath)
	if err := os.Remove(sincePath); err != nil && !errors.Is(err, os.ErrNotExist) {
		l.mu.Lock()
		l.dropSince = true
		l.mu.Unlock()
		return err
	}
	// if the past months or days cannot be written, the next Save tries again and says so
	if _, err := l.save(statePath, true); err != nil {
		return err
	}
	data, err := json.MarshalIndent(made, "", "  ")
	if err != nil {
		return err
	}
	if err := writeReplacing(sincePath, ".totals-since-*.tmp", append(data, '\n')); err != nil {
		return err
	}
	l.mu.Lock()
	l.made, l.dropSince = nil, false
	l.mu.Unlock()
	return nil
}
