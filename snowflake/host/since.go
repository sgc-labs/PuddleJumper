// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"encoding/json"
	"errors"
	"io"
	"os"
	"path/filepath"
	"time"
)

// sinceName is the file beside state.json that says when the totals were first made.
// See docs/snowflake-host-design-notes.md, "When counting began".
const sinceName = "totals-since.json"

const maxSinceSize = 4 * 1024

const sinceVersion = 1

// sinceRecord is what totals-since.json holds: the time, and what the totals had then.
type sinceRecord struct {
	Version     int    `json:"version"`
	Created     int64  `json:"created"`     // unix seconds
	CapDay      int    `json:"capDay"`      // 1 to 28
	PeriodStart int64  `json:"periodStart"` // unix seconds
	Day         string `json:"day"`         // local date, YYYY-MM-DD
}

func SincePath(statePath string) string { return filepath.Join(filepath.Dir(statePath), sinceName) }

// readSince returns the time in the since-file, or 0 when it gives none for the totals t. drop says
// that the file is of other totals and must go; one that cannot be read or is malformed stays.
func readSince(path string, t Totals, now time.Time) (since int64, drop bool) {
	f, err := os.Open(path) //nolint:gosec // the program's own path, never from outside
	if err != nil {
		return 0, false
	}
	defer f.Close() //nolint:errcheck // only read: a failed close loses nothing
	data, err := io.ReadAll(io.LimitReader(f, maxSinceSize+1))
	if err != nil || len(data) > maxSinceSize {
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

// sinceDay checks the values of r and returns the day it names, in loc.
func sinceDay(r sinceRecord, loc *time.Location) (time.Time, bool) {
	if r.Version != sinceVersion || r.Created <= 0 || r.CapDay < 1 || r.CapDay > 28 || r.PeriodStart <= 0 ||
		r.PeriodStart > r.Created || r.Created-r.PeriodStart > 32*24*3600 || !dayPattern.MatchString(r.Day) {
		return time.Time{}, false
	}
	day, err := time.ParseInLocation(dayLayout, r.Day, loc)
	return day, err == nil
}

// sinceMatches says whether t can be the totals that r was made for, carried on since. The starts are
// compared by their day, as t's may have been counted in another time zone.
func sinceMatches(r sinceRecord, day time.Time, t Totals) bool {
	return t.Day >= r.Day && !periodDay(t.PeriodStart, t.CapDay, day.Location()).Before(PeriodStart(day, t.CapDay))
}

// Since is when the totals were first made (unix seconds), or 0 when that is not known or still to
// come by the PC's clock.
func (l *Ledger) Since() int64 {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.seen < l.since {
		return 0
	}
	return l.since
}

// RecordSince writes state.json and then the since-file, for totals that this ledger made. The old
// since-file goes first, so that a step that fails leaves no time rather than a wrong one.
func (l *Ledger) RecordSince(statePath string) error {
	l.mu.Lock()
	made := l.made
	if made != nil && l.kept() {
		l.dropSince = l.bad // it is of the damaged totals, and goes with them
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
