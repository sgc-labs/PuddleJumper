// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"regexp"
	"sync"
	"time"
)

// The data cap and the day and month totals, kept in state.json in KB. The period and the day only
// move forward, but for a clock that was ahead and has been put right (clockback.go).
// An older host that finds a field it does not know in state.json starts its totals at zero, so what
// is new goes into files of its own: since.go, past.go, days.go.
// See docs/snowflake-host-design-notes.md, "Data cap and totals".

// stateVersion 2 added capDay. A version 1 file is still read (loadTotals).
const stateVersion = 2

// Totals is what state.json holds.
type Totals struct {
	Version     int    `json:"version"`
	CapDay      int    `json:"capDay"`      // 1 to 28
	PeriodStart int64  `json:"periodStart"` // unix seconds: local midnight on CapDay
	MonthInKB   int64  `json:"monthInKB"`
	MonthOutKB  int64  `json:"monthOutKB"`
	MonthConn   int64  `json:"monthConnections"`
	Day         string `json:"day"` // local date, YYYY-MM-DD
	DayInKB     int64  `json:"dayInKB"`
	DayOutKB    int64  `json:"dayOutKB"`
	DayConn     int64  `json:"dayConnections"`
}

// Ledger keeps the totals and decides whether the cap is reached. It is safe for concurrent use,
// except Save: two at once could leave the older totals on the disk.
type Ledger struct {
	mu     sync.Mutex
	t      Totals
	capKB  int64
	spread bool // also stop at DailyShareKB in a day
	dirty  bool

	since     int64        // when the totals were first made (unix seconds), 0 not known
	made      *sinceRecord // the since-file still to be written, nil for none
	dropSince bool         // delete the since-file before state.json is next written

	// The state.json found at the start. lost: its totals could not be used; newer: a newer host wrote
	// it; bad: it is damaged and still in its place; letGo: it may be put aside.
	lost, newer, bad, letGo bool

	seen int64 // the clock at the last reading (unix seconds)
	// pending: connections that have ended but are in no traffic report yet. Shown adds them, so that
	// its counts do not fall when a connection ends. Never saved.
	pending int64
	// carryIn, carryOut: bytes counted early by rounding up to whole KB, 0 down to -999. They come off
	// the next AddBytes, and are never saved.
	carryIn, carryOut int64

	past       []PastMonth // the periods that have ended, oldest first
	from       string      // the first day counted in the running one
	pastDirty  bool        // past-months.json is to be written at the next Save
	pastUnread bool        // it is there and could not be read yet
	pastKeep   bool        // it is a newer host's
	pastNote   error       // what reading it at last said, until the host has taken it
	pastNoted  bool

	days      []PastDay // oldest first, the running one included
	daysOwn   string    // daysRecord.OwnTo
	daysHeld  PastDay   // state.json's day as it was at the start
	daysDirty bool      // past-days.json is to be written at the next Save
	daysErr   error     // what its last reading said
	daysOld   time.Time // when a day was first found too old, zero when none is

	skip       *clockSkip // the dates the clock has skipped (clockback.go), nil for none
	skipOver   bool       // a month has begun in its turn: an older skip in past-days.json counts no more
	followed   bool       // the totals have followed the clock back, and the host has not taken it yet
	stateFirst bool       // state.json does not say so yet, and is written before the other files
}

// Ended counts n connections until a traffic report has them. A negative n takes back what a retired
// run left over.
func (l *Ledger) Ended(n int64) {
	l.mu.Lock()
	l.pending += n
	l.mu.Unlock()
}

// Keep counts n of the pending connections for good, for a run that ends with no last traffic report.
// Pending ones are not saved, so the day's count would fall at the next start.
func (l *Ledger) Keep(now time.Time, n int64) {
	if n <= 0 {
		return
	}
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	l.t.MonthConn += n
	l.t.DayConn += n
	l.addDay(now, 0, n)
	l.pending -= n
	l.dirty = true
}

// Shown is Snapshot with the pending connections counted.
func (l *Ledger) Shown(now time.Time) (Totals, int64) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	t := l.t
	if l.pending > 0 {
		t.DayConn += l.pending
		t.MonthConn += l.pending
	}
	return t, l.capKB
}

// DailyShareKB is the day's allowance when a monthly cap is spread: a thirtieth, rounded down. In a
// 31-day month that adds up to more than the cap, which holds all the same.
func DailyShareKB(monthKB int64) int64 {
	if monthKB <= 0 {
		return 0
	}
	return monthKB / 30
}

type CapHit int

const (
	CapNone CapHit = iota
	CapMonth
	CapDay // only while the cap is spread
)

// PeriodStart is local midnight on capDay of this month, or of the last one if that is still to come.
func PeriodStart(now time.Time, capDay int) time.Time {
	y, m, _ := now.Date()
	start := time.Date(y, m, capDay, 0, 0, 0, 0, now.Location())
	if now.Before(start) {
		start = time.Date(y, m-1, capDay, 0, 0, 0, 0, now.Location())
	}
	return start
}

func NextPeriodStart(start time.Time, capDay int) time.Time {
	y, m, _ := start.Date()
	return time.Date(y, m+1, capDay, 0, 0, 0, 0, start.Location())
}

func NewLedger(now time.Time, capGB int64, capDay int) *Ledger {
	l := &Ledger{capKB: capGB * 1000000}
	l.t = Totals{Version: stateVersion, CapDay: capDay, PeriodStart: PeriodStart(now, capDay).Unix(), Day: now.Format("2006-01-02")}
	l.since, l.seen = now.Unix(), now.Unix()
	l.made = &sinceRecord{Version: sinceVersion, Created: l.since, CapDay: l.t.CapDay, PeriodStart: l.t.PeriodStart, Day: l.t.Day}
	l.from, l.pastDirty = l.t.Day, true
	return l
}

// roll moves the totals into the period and the day that contain now, if those are later. Only
// followBack moves them back. Caller holds mu.
func (l *Ledger) roll(now time.Time) {
	l.seen = now.Unix()
	l.followBack(now)
	newPeriod := false
	cur := PeriodStart(now, l.t.CapDay).Unix()
	saved := periodDay(l.t.PeriodStart, l.t.CapDay, now.Location()).Unix()
	if cur == saved && cur != l.t.PeriodStart { // the same period, seen from another time zone
		l.t.PeriodStart = cur
		l.dirty, l.pastDirty = true, true // the file of past months names the period
	}
	if cur > saved && periodIsDay(cur) { // the next start would call the year 10000 damage
		l.endPeriod(now.Location())
		l.t.MonthInKB, l.t.MonthOutKB, l.t.MonthConn = 0, 0, 0
		l.t.PeriodStart = cur
		l.carryIn, l.carryOut = 0, 0
		l.dirty, newPeriod = true, true
		if first := time.Unix(cur, 0).In(now.Location()).Format(dayLayout); first > l.from {
			l.from = first
		}
		l.pastDirty = true
	}
	// YYYY-MM-DD strings compare in date order
	if day := now.Format("2006-01-02"); day > l.t.Day {
		l.noteSkip(l.t.Day, day, newPeriod)
		l.t.DayInKB, l.t.DayOutKB, l.t.DayConn = 0, 0, 0
		l.t.Day = day
		l.carryIn, l.carryOut = 0, 0
		l.dirty, l.daysDirty = true, true // the day that ended leaves state.json
	}
	l.dropOldDays(now)
}

// AddBytes counts one traffic report. Bytes become whole KB rounded up, and what that counted early
// comes off the next report.
func (l *Ledger) AddBytes(now time.Time, inBytes, outBytes, conns int64) {
	if inBytes < 0 || outBytes < 0 || conns < 0 {
		return
	}
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	l.add(now, roundUpKB(&l.carryIn, inBytes), roundUpKB(&l.carryOut, outBytes), conns)
}

// roundUpKB takes carry (0 down to -999) off n bytes and returns the KB that leaves, rounded up.
func roundUpKB(carry *int64, n int64) int64 {
	left := n + *carry
	if left <= 0 {
		*carry = left
		return 0
	}
	kb := (left + 999) / 1000
	*carry = left - kb*1000
	return kb
}

// Add counts traffic already in KB. Only the tests use it.
func (l *Ledger) Add(now time.Time, inKB, outKB, conns int64) {
	if inKB < 0 || outKB < 0 || conns < 0 {
		return
	}
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	l.add(now, inKB, outKB, conns)
}

// add counts into the day and the period. Caller holds mu and has rolled.
func (l *Ledger) add(now time.Time, inKB, outKB, conns int64) {
	l.addDay(now, min(inKB, pastMaxCount)+min(outKB, pastMaxCount), conns)
	l.t.MonthInKB += inKB
	l.t.MonthOutKB += outKB
	l.t.MonthConn += conns
	l.t.DayInKB += inKB
	l.t.DayOutKB += outKB
	l.t.DayConn += conns
	l.pending -= conns // the report counts them now
	if inKB != 0 || outKB != 0 || conns != 0 {
		l.dirty = true
	}
}

// setCapDay moves the period's start to a new CapDay and keeps its traffic. It rolls with the old day
// first, so that an ended period is not carried over. Caller holds mu.
func (l *Ledger) setCapDay(now time.Time, capDay int) {
	if capDay == l.t.CapDay {
		return
	}
	l.roll(now)
	start := PeriodStart(now, capDay)
	// never before the period that holds the last day counted: a clock that is behind would otherwise
	// release the cap once it is put right
	last := time.Unix(l.t.PeriodStart, 0).In(now.Location())
	if d, err := time.ParseInLocation("2006-01-02", l.t.Day, now.Location()); err == nil && d.After(last) {
		last = d
	}
	if floor := PeriodStart(last, capDay); start.Before(floor) {
		start = floor
	}
	l.t.CapDay = capDay
	l.t.PeriodStart = start.Unix()
	l.dirty, l.pastDirty = true, true
}

func (l *Ledger) SetCap(now time.Time, capGB int64, capDay int) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.capKB = capGB * 1000000
	l.setCapDay(now, capDay)
	l.roll(now)
}

// SetSpread also stops sharing for the day at DailyShareKB. It does nothing while there is no cap.
func (l *Ledger) SetSpread(on bool) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.spread = on
}

// CapHit says which limit is reached at now, the month's cap before the day's allowance.
func (l *Ledger) CapHit(now time.Time) CapHit {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	if l.capKB <= 0 {
		return CapNone
	}
	if l.t.MonthInKB+l.t.MonthOutKB >= l.capKB {
		return CapMonth
	}
	if l.spread && l.t.DayInKB+l.t.DayOutKB >= DailyShareKB(l.capKB) {
		return CapDay
	}
	return CapNone
}

func (l *Ledger) CapReached(now time.Time) bool { return l.CapHit(now) != CapNone }

func NextDayStart(t time.Time) time.Time {
	y, m, d := t.Date()
	return time.Date(y, m, d+1, 0, 0, 0, 0, t.Location())
}

// Snapshot returns the totals, rolled to now, and the cap in KB.
func (l *Ledger) Snapshot(now time.Time) (Totals, int64) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	return l.t, l.capKB
}

// How long the host waits for a state file another program has open for a moment (a scanner).
const (
	stateTries = 10
	stateRetry = 500 * time.Millisecond
)

var dayPattern = regexp.MustCompile(`^[0-9]{4}-[0-9]{2}-[0-9]{2}$`)
