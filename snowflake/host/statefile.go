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

// badSuffix is what a damaged state.json's name ends with once it is put aside.
const badSuffix = ".bad"

// errStateUnread: state.json is there but could not be opened or read, so what is in it
// is not known and must not be written over.
var errStateUnread = errors.New("state file could not be read")

// loadLedgerPatiently is LoadLedger, trying again while the file cannot be read.
func loadLedgerPatiently(path string, now time.Time, capGB int64, capDay int, wait func(time.Duration)) (*Ledger, error) {
	l, err := LoadLedger(path, now, capGB, capDay)
	for i := 1; i < stateTries && errors.Is(err, errStateUnread); i++ {
		wait(stateRetry)
		l, err = LoadLedger(path, now, capGB, capDay)
	}
	return l, err
}

// errStateNewer marks a state.json that a newer host wrote.
var errStateNewer = errors.New("the state file is a newer version's: it is left as it is, and the totals are not kept through a restart")

// LoadLedger reads state.json. A missing file starts empty totals; one whose totals cannot be used
// does too, returns an error for the host to log, and Lost says so. New totals are made now, for RecordSince. A
// file that exists but cannot be opened or read gives errStateUnread, and the host does
// not start (NewHost). Read totals take their time from the since-file if it matches, and
// a since-file that does not match is deleted (see the top of this file). A different
// capDay is applied as SetCap does, keeping the totals. Ended months and the last days come from
// their own files (past.go, days.go); if one cannot be used the error says so and the totals are
// unaffected.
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

// loadTotals is LoadLedger without the past months and days, and with the totals as state.json has
// them: not moved to capDay or rolled forward yet.
func loadTotals(path string, now time.Time, capGB int64, capDay int) (*Ledger, error) {
	l := NewLedger(now, capGB, capDay)
	f, err := os.Open(path)
	if errors.Is(err, os.ErrNotExist) {
		return l, nil
	}
	if err != nil {
		return l, fmt.Errorf("%w: %w", errStateUnread, err)
	}
	defer f.Close()
	data, err := io.ReadAll(io.LimitReader(f, 64*1024+1))
	if err != nil {
		return l, fmt.Errorf("%w: %w", errStateUnread, err)
	}
	if len(data) > 64*1024 {
		return l, errors.New("state file is too large, totals start at zero")
	}
	var head struct {
		Version int `json:"version"`
	}
	if json.Unmarshal(data, &head) == nil && head.Version > stateVersion {
		return l, errStateNewer
	}
	var t Totals
	fromV1 := false
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.DisallowUnknownFields()
	if err := dec.Decode(&t); err != nil {
		return l, fmt.Errorf("state file is corrupt, totals start at zero: %w", err)
	}
	if t.Version == 1 && t.CapDay == 0 && t.PeriodStart > 0 {
		// before capDay was kept: the period started at local midnight on its CapDay
		t.CapDay = time.Unix(t.PeriodStart, 0).In(now.Location()).Day()
		if t.CapDay > 28 { // a time zone change since: the day cannot be told, take the configured one
			t.CapDay = capDay
		}
		t.Version = stateVersion
		fromV1 = true
		l.dirty = true
	}
	if t.Version != stateVersion || t.CapDay < 1 || t.CapDay > 28 || t.PeriodStart <= 0 ||
		!periodIsDay(t.PeriodStart) || !isDay(t.Day) ||
		min(t.MonthInKB, t.MonthOutKB, t.MonthConn, t.DayInKB, t.DayOutKB, t.DayConn) < 0 ||
		max(t.MonthInKB, t.MonthOutKB, t.MonthConn, t.DayInKB, t.DayOutKB, t.DayConn) > pastMaxCount {
		l.dirty = false
		return l, errors.New("state file has values out of range, totals start at zero")
	}
	l.t = t
	l.since, l.made = 0, nil
	if fromV1 { // a version 1 file is older than any since-file
		l.dropSince = true
	} else {
		l.since, l.dropSince = readSince(SincePath(path), t, now)
	}
	l.from = l.firstDay(now.Location())
	if l.dropSince { // a since-file not used: delete it now, or failing that at the next Save
		if err := os.Remove(SincePath(path)); err == nil || errors.Is(err, os.ErrNotExist) {
			l.dropSince = false
		}
	}
	return l, nil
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

// periodIsDay says whether a period's start is a date the file may hold.
func periodIsDay(start int64) bool { return isDay(time.Unix(start, 0).UTC().Format(dayLayout)) }

// putAside gives a damaged state.json its other name, once the new one is written in full beside it.
// Go's Rename replaces a file of that name on Windows too.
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

// Save writes the past months (past.go) and the last days (days.go) if they changed, then
// state.json. A failure of one does not stop the next.
func (l *Ledger) Save(path string, force bool) error {
	pastErr, err := l.save(path, force)
	return errors.Join(pastErr, err)
}

// Kept says whether the state.json on the disk is one that is to stay, so that the totals are in
// memory only.
func (l *Ledger) Kept() bool {
	l.mu.Lock()
	defer l.mu.Unlock()
	return l.kept()
}

// save is Save with state.json's own error apart from the other files'. What the files are to hold
// is taken at one moment, so a period or a day that ends during the writing is in none. Each is written through a temporary file
// in the same folder, then renamed, so a crash never leaves a half-written file; and only when
// something changed (state.json also when force is set). A since-file that is to be deleted
// (dropSince) is deleted before state.json is written (see the top of this file). A state.json that
// is to stay as it is (kept) is not written, nor its since-file touched. Once the totals have
// followed the clock back (stateFirst), state.json goes first, and the others only when it is there:
// they no longer have what the old one needs. The new one needs nothing of them for the limit.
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

// writeReplacing writes data to path through a temporary file in the same folder (named by
// pattern, as os.CreateTemp takes it), then renames it over path, so a crash never leaves a
// half-written file. The file gets the folder's inherited permissions, as any file made there.
// A failure names the file and Windows' reason, never the temporary file, whose name is new
// each time: the same failure reads the same, so the host can say it once (saveTotals).
func writeReplacing(path, pattern string, data []byte) error {
	return writeReplacingAfter(path, pattern, data, nil)
}

// writeReplacingAfter is writeReplacing with one thing done once the new content is safely on the
// disk and before it takes the name: if that fails, the file at path stays, and its error is given.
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

// rootCause is the innermost error err wraps: for a file operation, Windows' own reason.
func rootCause(err error) error {
	for {
		inner := errors.Unwrap(err)
		if inner == nil {
			return err
		}
		err = inner
	}
}
