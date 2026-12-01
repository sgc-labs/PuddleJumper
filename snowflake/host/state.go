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
	"regexp"
	"sync"
	"time"
)

// The data cap and the day and month totals. The library reports traffic only as
// EventOnProxyStats every SummaryInterval (KB in and out, rounded down, and the connections
// that ended in that window); the host adds those up here and keeps them in state.json, so
// they survive restarts and hold while Midway is closed.
//
// Periods are in local time: a month starts at local midnight on CapDay, a day at local
// midnight. The period and the day only ever move forward: totals are reset when the clock
// reaches a later period or day, and never because the clock moved back. While the clock
// is behind (a PC whose clock battery died boots with an old date, and the time is synced
// later), traffic keeps counting into the saved period and day, so the cap still holds when
// the clock is corrected. Following the clock back instead would reset the month at the
// correction and release the cap.
//
// The cost of that choice: if the clock was ahead and is then put back, the saved period is
// in the future and its totals are not reset until the clock reaches its end. The metrics
// page shows the period's start (midway_snowflake_period_start_seconds), so Midway can say
// so, and changing CapDay starts the period again from the clock (SetCap). An overrun of the
// person's data allowance costs money; a proxy paused for too long does not.

const stateVersion = 1

// Totals is what state.json holds.
type Totals struct {
	Version     int    `json:"version"`
	PeriodStart int64  `json:"periodStart"` // unix seconds: local midnight on CapDay
	MonthInKB   int64  `json:"monthInKB"`
	MonthOutKB  int64  `json:"monthOutKB"`
	MonthConn   int64  `json:"monthConnections"`
	Day         string `json:"day"` // local date, YYYY-MM-DD
	DayInKB     int64  `json:"dayInKB"`
	DayOutKB    int64  `json:"dayOutKB"`
	DayConn     int64  `json:"dayConnections"`
}

// Ledger keeps the totals and decides whether the cap is reached. It is safe for
// concurrent use.
type Ledger struct {
	mu     sync.Mutex
	t      Totals
	capKB  int64
	capDay int
	dirty  bool
}

// PeriodStart is the start of the cap period that contains now: local midnight on capDay
// of this month, or of the month before if that is still to come.
func PeriodStart(now time.Time, capDay int) time.Time {
	y, m, _ := now.Date()
	start := time.Date(y, m, capDay, 0, 0, 0, 0, now.Location())
	if now.Before(start) {
		start = time.Date(y, m-1, capDay, 0, 0, 0, 0, now.Location())
	}
	return start
}

// NextPeriodStart is the start of the period after the one that starts at start.
func NextPeriodStart(start time.Time, capDay int) time.Time {
	y, m, _ := start.Date()
	return time.Date(y, m+1, capDay, 0, 0, 0, 0, start.Location())
}

// NewLedger starts empty totals for the period containing now.
func NewLedger(now time.Time, capGB int64, capDay int) *Ledger {
	l := &Ledger{capDay: capDay, capKB: capGB * 1000000}
	l.t = Totals{Version: stateVersion, PeriodStart: PeriodStart(now, capDay).Unix(), Day: now.Format("2006-01-02")}
	return l
}

// roll moves the totals forward into the period and day that contain now, if they are later
// than the saved ones. It never moves them back (see the top of this file). Caller holds mu.
func (l *Ledger) roll(now time.Time) {
	if cur := PeriodStart(now, l.capDay).Unix(); cur > l.t.PeriodStart {
		l.t.MonthInKB, l.t.MonthOutKB, l.t.MonthConn = 0, 0, 0
		l.t.PeriodStart = cur
		l.dirty = true
	}
	// YYYY-MM-DD strings compare in date order
	if day := now.Format("2006-01-02"); day > l.t.Day {
		l.t.DayInKB, l.t.DayOutKB, l.t.DayConn = 0, 0, 0
		l.t.Day = day
		l.dirty = true
	}
}

// Add counts one stats report.
func (l *Ledger) Add(now time.Time, inKB, outKB, conns int64) {
	if inKB < 0 || outKB < 0 || conns < 0 {
		return
	}
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	l.t.MonthInKB += inKB
	l.t.MonthOutKB += outKB
	l.t.MonthConn += conns
	l.t.DayInKB += inKB
	l.t.DayOutKB += outKB
	l.t.DayConn += conns
	if inKB != 0 || outKB != 0 || conns != 0 {
		l.dirty = true
	}
}

// SetCap changes the cap and the day it starts again. A new CapDay moves the current
// period's start to that day, counted from the clock as it is now, and keeps its traffic:
// changing the day never wipes the totals. It is the one change that may move the period
// back, because a person asked for it.
func (l *Ledger) SetCap(now time.Time, capGB int64, capDay int) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.capKB = capGB * 1000000
	if capDay != l.capDay {
		l.capDay = capDay
		l.t.PeriodStart = PeriodStart(now, capDay).Unix()
		if day := now.Format("2006-01-02"); day < l.t.Day {
			l.t.Day = day // a day from a clock that was ahead: count it as today
		}
		l.dirty = true
	}
	l.roll(now)
}

// CapReached rolls the period forward and says whether in plus out has reached the cap.
func (l *Ledger) CapReached(now time.Time) bool {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	return l.capKB > 0 && l.t.MonthInKB+l.t.MonthOutKB >= l.capKB
}

// Snapshot returns a copy of the totals (after rolling to now) and the cap in KB.
func (l *Ledger) Snapshot(now time.Time) (Totals, int64) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	return l.t, l.capKB
}

var dayPattern = regexp.MustCompile(`^[0-9]{4}-[0-9]{2}-[0-9]{2}$`)

// LoadLedger reads state.json. A missing file starts empty totals; a corrupt one also
// starts empty totals and returns an error saying so (the host logs it).
func LoadLedger(path string, now time.Time, capGB int64, capDay int) (*Ledger, error) {
	l := NewLedger(now, capGB, capDay)
	f, err := os.Open(path)
	if errors.Is(err, os.ErrNotExist) {
		return l, nil
	}
	if err != nil {
		return l, fmt.Errorf("state file could not be read, totals start at zero: %w", err)
	}
	defer f.Close()
	data, err := io.ReadAll(io.LimitReader(f, 64*1024+1))
	if err != nil || len(data) > 64*1024 {
		return l, errors.New("state file could not be read, totals start at zero")
	}
	var t Totals
	dec := json.NewDecoder(bytes.NewReader(data))
	dec.DisallowUnknownFields()
	if err := dec.Decode(&t); err != nil {
		return l, fmt.Errorf("state file is corrupt, totals start at zero: %w", err)
	}
	if t.Version != stateVersion || t.PeriodStart <= 0 || !dayPattern.MatchString(t.Day) ||
		t.MonthInKB < 0 || t.MonthOutKB < 0 || t.MonthConn < 0 || t.DayInKB < 0 || t.DayOutKB < 0 || t.DayConn < 0 {
		return l, errors.New("state file has values out of range, totals start at zero")
	}
	l.t = t
	l.roll(now)
	return l, nil
}

// Save writes state.json through a temporary file in the same folder, then renames it, so
// a crash never leaves a half-written file. It writes only when something changed, unless
// force is set.
func (l *Ledger) Save(path string, force bool) error {
	l.mu.Lock()
	if !l.dirty && !force {
		l.mu.Unlock()
		return nil
	}
	data, err := json.MarshalIndent(l.t, "", "  ")
	l.dirty = false
	l.mu.Unlock()
	if err != nil {
		return err
	}
	tmp, err := os.CreateTemp(filepath.Dir(path), ".state-*.tmp")
	if err != nil {
		return err
	}
	name := tmp.Name()
	_, err = tmp.Write(append(data, '\n'))
	if err == nil {
		err = tmp.Sync()
	}
	if cerr := tmp.Close(); err == nil {
		err = cerr
	}
	if err == nil {
		err = os.Rename(name, path)
	}
	if err != nil {
		os.Remove(name)
		l.mu.Lock()
		l.dirty = true
		l.mu.Unlock()
	}
	return err
}
