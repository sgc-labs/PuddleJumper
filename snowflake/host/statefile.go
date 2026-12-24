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

// badSuffix is added to a damaged state.json's name when it is put aside.
const badSuffix = ".bad"

const maxStateSize = 64 * 1024

// errNoState comes only from opening the file: a read that fails must never pass for a first start.
var errNoState = errors.New("no state file yet")

// errStateUnread: state.json is there but could not be read, so it must not be written over.
var errStateUnread = errors.New("state file could not be read")

// loadLedgerPatiently tries again while the file cannot be read: a scanner may have it open.
func loadLedgerPatiently(path string, now time.Time, capGB int64, capDay int, wait func(time.Duration)) (*Ledger, error) {
	l, err := LoadLedger(path, now, capGB, capDay)
	for i := 1; i < stateTries && errors.Is(err, errStateUnread); i++ {
		wait(stateRetry)
		l, err = LoadLedger(path, now, capGB, capDay)
	}
	return l, err
}

var errStateNewer = errors.New("the state file is a newer version's: it is left as it is, and the totals are not kept through a restart")

// LoadLedger reads state.json and the files beside it. Totals that cannot be used start at zero, with
// an error to log (Lost). After errStateUnread the host must not start.
func LoadLedger(path string, now time.Time, capGB int64, capDay int) (*Ledger, error) {
	l, err := loadTotals(path, now, capGB, capDay)
	if err != nil && !errors.Is(err, errStateUnread) {
		l.lost, l.newer = true, errors.Is(err, errStateNewer)
		l.bad = !l.newer
	}
	past, pastErr := readPast(PastPath(path))
	l.setPast(past, pastErr, now.Location())
	days, daysErr := readDays(DaysPath(path))
	l.daysHeld = l.stateDay()
	l.setDays(days, daysErr)
	l.setCapDay(now, capDay)
	l.roll(now)
	return l, errors.Join(err, pastErr, daysErr)
}

// loadTotals reads state.json as it is: not yet moved to capDay or rolled forward.
func loadTotals(path string, now time.Time, capGB int64, capDay int) (*Ledger, error) {
	l := NewLedger(now, capGB, capDay)
	data, err := readStateFile(path)
	if err == errNoState {
		return l, nil
	}
	if err != nil {
		return l, err
	}
	t, fromV1, err := parseTotals(data, now.Location(), capDay)
	if err != nil {
		return l, err
	}
	l.t, l.dirty = t, fromV1
	l.since, l.made = 0, nil
	if fromV1 { // older than any since-file
		l.dropSince = true
	} else {
		l.since, l.dropSince = readSince(SincePath(path), t, now)
	}
	l.from = l.firstDay(now.Location())
	if l.dropSince { // if this fails, the next Save tries again
		if err := os.Remove(SincePath(path)); err == nil || errors.Is(err, os.ErrNotExist) {
			l.dropSince = false
		}
	}
	return l, nil
}

func readStateFile(path string) ([]byte, error) {
	f, err := os.Open(path)
	if errors.Is(err, os.ErrNotExist) {
		return nil, errNoState
	}
	if err != nil {
		return nil, fmt.Errorf("%w: %w", errStateUnread, err)
	}
	defer f.Close()
	data, err := io.ReadAll(io.LimitReader(f, maxStateSize+1))
	if err != nil {
		return nil, fmt.Errorf("%w: %w", errStateUnread, err)
	}
	if len(data) > maxStateSize {
		return nil, errors.New("state file is too large, totals start at zero")
	}
	return data, nil
}

func parseTotals(data []byte, zone *time.Location, capDay int) (t Totals, fromV1 bool, err error) {
	var head struct {
		Version int `json:"version"`
	}
	if json.Unmarshal(data, &head) == nil && head.Version > stateVersion {
		return t, false, errStateNewer
	}
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.DisallowUnknownFields()
	if err := dec.Decode(&t); err != nil {
		return t, false, fmt.Errorf("state file is corrupt, totals start at zero: %w", err)
	}
	if t.Version == 1 && t.CapDay == 0 && t.PeriodStart > 0 {
		// version 1 had no capDay: its period started at local midnight on that day
		t.CapDay = time.Unix(t.PeriodStart, 0).In(zone).Day()
		if t.CapDay > 28 { // the time zone has changed since
			t.CapDay = capDay
		}
		t.Version = stateVersion
		fromV1 = true
	}
	if !t.inRange() {
		return t, false, errors.New("state file has values out of range, totals start at zero")
	}
	return t, fromV1, nil
}

func (t *Totals) inRange() bool {
	return t.Version == stateVersion && t.CapDay >= 1 && t.CapDay <= 28 && t.PeriodStart > 0 &&
		periodIsDay(t.PeriodStart) && isDay(t.Day) &&
		min(t.MonthInKB, t.MonthOutKB, t.MonthConn, t.DayInKB, t.DayOutKB, t.DayConn) >= 0 &&
		max(t.MonthInKB, t.MonthOutKB, t.MonthConn, t.DayInKB, t.DayOutKB, t.DayConn) <= pastMaxCount
}

// Lost says whether state.json was there at the start and its totals could not be used.
func (l *Ledger) Lost() bool { return l.lost }

// LetGo lets the next RecordSince or Save put a damaged state.json aside and write a new one.
func (l *Ledger) LetGo() {
	l.mu.Lock()
	l.letGo = true
	l.mu.Unlock()
}

// kept says whether the state.json on the disk is to stay as it is for now. Caller holds mu.
func (l *Ledger) kept() bool { return l.newer || l.bad && !l.letGo }

// periodIsDay says whether a period's start is a date that state.json may hold.
func periodIsDay(start int64) bool { return isDay(time.Unix(start, 0).UTC().Format(dayLayout)) }

// putAside renames a damaged state.json, once the new one is written in full beside it. Go's Rename
// replaces a file of that name on Windows too.
func (l *Ledger) putAside(path string) error {
	l.mu.Lock()
	defer l.mu.Unlock()
	if !l.bad {
		return nil
	}
	if err := os.Rename(path, path+badSuffix); err != nil && !errors.Is(err, os.ErrNotExist) {
		return fmt.Errorf("putting the damaged %s aside: %w", filepath.Base(path), rootCause(err))
	}
	l.bad = false
	return nil
}

// Save writes the files that have changed. With force it also writes a state.json that has not, unless the file on
// disk must stay as it is. What fails is tried again at the next Save.
func (l *Ledger) Save(path string, force bool) error {
	pastErr, err := l.save(path, force)
	return errors.Join(pastErr, err)
}

// Kept says whether the totals are in memory only, because the state.json on the disk is to stay.
func (l *Ledger) Kept() bool {
	l.mu.Lock()
	defer l.mu.Unlock()
	return l.kept()
}

// save is Save with state.json's own error apart. state.json goes last, so that a crash between the
// files loses no month, but first once the totals have followed the clock back (stateFirst).
func (l *Ledger) save(path string, force bool) (pastErr, err error) {
	l.readPastAgain(path)
	l.readDaysAgain(path)
	l.mu.Lock()
	past, perr := l.pastData()
	days, derr := l.daysData()
	drop := l.dropSince
	write := (l.dirty || force || drop) && !l.kept()
	stateFirst := l.stateFirst && write
	var data []byte
	if write {
		if data, err = json.MarshalIndent(l.t, "", "  "); err == nil {
			l.dirty = false
		}
	}
	l.mu.Unlock()
	writeOthers := func() { pastErr = errors.Join(perr, l.writePast(path, past), derr, l.writeDays(path, days)) }
	if !stateFirst {
		writeOthers()
	}
	if !write || err != nil {
		return pastErr, err
	}
	var dropErr error
	err = writeReplacingAfter(path, ".state-*.tmp", append(data, '\n'), func() error {
		if err := l.putAside(path); err != nil {
			return err
		}
		if drop {
			if dropErr = os.Remove(SincePath(path)); dropErr == nil || errors.Is(dropErr, os.ErrNotExist) {
				dropErr = nil
				l.mu.Lock()
				l.dropSince = false
				l.mu.Unlock()
			}
		}
		return nil
	})
	l.mu.Lock()
	if err != nil {
		l.dirty = true
		if stateFirst { // the others wait for it
			l.pastDirty, l.daysDirty = l.pastDirty || past != nil, l.daysDirty || days != nil
		}
	} else if stateFirst {
		l.stateFirst = false
	}
	l.mu.Unlock()
	if stateFirst && err == nil {
		writeOthers()
	}
	return errors.Join(pastErr, dropErr), err
}

// writeReplacing writes path through a temporary file, so a crash never leaves half a file. Its errors
// do not name that file: the same failure must read the same, so that the host logs it once.
func writeReplacing(path, pattern string, data []byte) error {
	return writeReplacingAfter(path, pattern, data, nil)
}

// writeReplacingAfter is writeReplacing with before called once the new content is safely on the disk.
// If before fails, the file at path stays.
func writeReplacingAfter(path, pattern string, data []byte, before func() error) error {
	tmp, err := os.CreateTemp(filepath.Dir(path), pattern)
	if err != nil {
		return fmt.Errorf("writing %s: %w", filepath.Base(path), rootCause(err))
	}
	name := tmp.Name()
	_, err = tmp.Write(data)
	if err == nil {
		err = tmp.Sync()
	}
	if cerr := tmp.Close(); err == nil {
		err = cerr
	}
	if err == nil && before != nil {
		if err := before(); err != nil {
			os.Remove(name)
			return err
		}
	}
	if err == nil {
		err = os.Rename(name, path)
	}
	if err != nil {
		os.Remove(name)
		return fmt.Errorf("writing %s: %w", filepath.Base(path), rootCause(err))
	}
	return nil
}

// rootCause is the innermost error: for a file operation, Windows' own reason.
func rootCause(err error) error {
	for {
		inner := errors.Unwrap(err)
		if inner == nil {
			return err
		}
		err = inner
	}
}
