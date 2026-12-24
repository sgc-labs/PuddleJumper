// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"regexp"
	"sync"
	"time"
)

// The data cap and the day and month totals. The host adds up each traffic report in bytes
// (AddBytes) and keeps the totals in state.json in KB. The period and the day only move
// forward, but for a clock that was ahead and has been put right (clockback.go), and a new CapDay
// keeps the period's traffic.
// See docs/snowflake-host-design-notes.md, "Data cap and totals".

// Spreading the cap (CapSpread): besides the month's cap, the proxy also stops for the rest
// of the local day once the day's traffic, in and out together, reaches a thirtieth of the
// cap (DailyShareKB). The Tor Project advises this for a small allowance, so the month is not
// used up in the first days. It uses the day totals the host always keeps, so nothing new is
// stored. Switching it on part-way through a day counts what that day has already carried,
// and the day's allowance comes back at local midnight. The month's cap still applies on its
// own: in a 31-day month, a thirtieth a day adds up to one day's share more than the cap, and
// the month's cap is what stops that.

// When counting began: the time these totals were first made. It is kept in its own file,
// totals-since.json (sinceName), beside state.json and never in state.json, so older hosts
// can still read state.json. RecordSince writes it, and at start it is used only if it
// matches the totals (sinceMatches). A period's totals are kept when it ends, in a third
// file: past.go. The last 30 days are kept in a fourth: days.go. See
// docs/snowflake-host-design-notes.md, "When counting began".

// Totals that are lost (PuddleJumper#317). state.json is there and holds no totals this host can
// use: it is damaged, too long, has values that cannot be true, or a newer host wrote it. Counting
// then starts at zero, which would start a data limit again too, so with one set the host stays
// paused until the person starts sharing (NewHost, choice.go). A damaged file is put aside as
// state.json.bad (badSuffix; one, a later one takes its place), and only once that pause is on the
// disk (LetGo): until then the file stays and every start finds it. A newer host's file is never
// moved or written over, so the totals are in memory only and each start loses them again. No file
// at all is a first start, not a loss. IPv4 and IPv6 traffic are one count here.

// stateVersion 2 added capDay. A version 1 file is read, and its CapDay is the day of its
// period start; it is written back as version 2.
const stateVersion = 2

// Totals is what state.json holds.
type Totals struct {
	Version     int    `json:"version"`
	CapDay      int    `json:"capDay"`      // the CapDay the period was counted with, 1 to 28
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
// concurrent use, except Save: two at once could leave the older totals on the disk. Every save is
// made on the goroutine of Host.Run.
type Ledger struct {
	mu    sync.Mutex
	t     Totals // t.CapDay is the CapDay in use
	capKB int64
	// spread: also stop at DailyShareKB(capKB) in a day (see the top of this file)
	spread bool
	dirty  bool
	// since is when the totals were first made (unix seconds), 0 not known; made is what to
	// write in the since-file for totals made here, nil once written or for totals read;
	// dropSince says the since-file is to be deleted at the next Save, before state.json is
	// written (the file is not the one for these totals, or RecordSince could not delete the
	// one from before: see the top of this file)
	since     int64
	made      *sinceRecord
	dropSince bool
	// lost: state.json was there and its totals could not be used (see the top of this file);
	// newer: because a newer host wrote it, so it is left alone; bad: it is damaged and still in
	// its place; letGo: it may be put aside
	lost, newer, bad, letGo bool
	// seen is the clock at the last reading (unix seconds), set by roll: while it is before
	// since, Since gives no time
	seen int64
	// pending: connections that have ended but are not in a traffic report yet (issue
	// PJ#83). Ended adds them, Add takes them away as the report counts them, both under mu,
	// so Shown's day and period counts never fall while the day and period stay the same.
	// Never saved.
	pending int64
	// carryIn, carryOut: bytes already counted in the totals by rounding up to whole KB, 0
	// down to -999, taken off the next AddBytes (see the top of this file). Never saved, and
	// dropped when the day or the period starts again, so a new one never counts less than it
	// carried.
	carryIn, carryOut int64
	// past: the periods that have ended, oldest first; from: the first day counted in the running
	// one; pastDirty: past-months.json is to be written at the next Save; pastUnread: the file is
	// there and could not be read yet; pastKeep: it is a newer host's; pastNote, pastNoted: what
	// reading it at last said, until the host has taken it (all seven: past.go)
	past       []PastMonth
	from       string
	pastDirty  bool
	pastUnread bool
	pastKeep   bool
	pastNote   error
	pastNoted  bool
	// days: the last days, the one that runs included, oldest first; daysDirty: past-days.json is
	// to be written at the next Save; daysErr: what its last reading said; daysOld: when a day was
	// first found too old, zero when none is; daysOwn: while state.json's day is no later than this
	// one, its totals hold other dates' traffic too, or not all of its own, so past-days.json has
	// that day itself and is written at each Save; daysHeld: state.json's day as the service found
	// it, for setDays (all six: days.go)
	days      []PastDay
	daysOwn   string
	daysHeld  PastDay
	daysDirty bool
	daysErr   error
	daysOld   time.Time
	// skip: the dates the clock has skipped, nil for none; skipOver: a month has begun in its turn
	// since the start, so an older skip in past-days.json counts no more; followed: the totals have
	// followed the clock back, and the host has not taken it yet; stateFirst: and state.json does not
	// say so yet, so it is written before the other files (all: clockback.go)
	skip       *clockSkip
	skipOver   bool
	followed   bool
	stateFirst bool
}

// Ended counts n connections that ended (or, negative, takes back a run's leftover when it
// is retired) until a traffic report counts them.
func (l *Ledger) Ended(n int64) {
	l.mu.Lock()
	l.pending += n
	l.mu.Unlock()
}

// Keep makes n of the pending connections part of the totals for good, for a run that ends
// with no last traffic report to count them (the service stopping, issue PJ#241): the totals
// are saved, the pending count is not, so without this the day's count would fall by what
// was open when the service stopped.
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

// Shown is Snapshot with the pending connections in the day's and the period's counts:
// what the metrics page shows.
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

// DailyShareKB is the day's allowance when a monthly cap of monthKB is spread across the
// month: a thirtieth of it, rounded down (never more than a thirtieth of what the person
// allowed). 0 for no cap (monthKB 0, or below it).
func DailyShareKB(monthKB int64) int64 {
	if monthKB <= 0 {
		return 0
	}
	return monthKB / 30
}

// CapHit says which limit, if any, is reached.
type CapHit int

const (
	CapNone  CapHit = iota
	CapMonth        // the month's cap
	CapDay          // the day's allowance (only while the cap is spread)
)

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

// NewLedger starts empty totals for the period containing now, made now.
func NewLedger(now time.Time, capGB int64, capDay int) *Ledger {
	l := &Ledger{capKB: capGB * 1000000}
	l.t = Totals{Version: stateVersion, CapDay: capDay, PeriodStart: PeriodStart(now, capDay).Unix(), Day: now.Format("2006-01-02")}
	l.since, l.seen = now.Unix(), now.Unix()
	l.made = &sinceRecord{Version: sinceVersion, Created: l.since, CapDay: l.t.CapDay, PeriodStart: l.t.PeriodStart, Day: l.t.Day}
	l.from, l.pastDirty = l.t.Day, true
	return l
}

// roll moves the totals forward into the period and day that contain now, if they are later
// than the saved ones. Only followBack moves them back. It keeps now as the clock's last
// reading, for Since. Caller holds mu.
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
	if cur > saved && periodIsDay(cur) { // not the year 10000, which the next start would call damage
		l.endPeriod(now.Location())
		l.t.MonthInKB, l.t.MonthOutKB, l.t.MonthConn = 0, 0, 0
		l.t.PeriodStart = cur
		l.carryIn, l.carryOut = 0, 0
		l.dirty, newPeriod = true, true
		// never earlier than before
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

// AddBytes counts one stats report given in bytes: what this PC received and sent
// (relayTraffic), and the connections that ended. The bytes become whole KB rounded up,
// with what that counted early carried to the next report (see the top of this file).
func (l *Ledger) AddBytes(now time.Time, inBytes, outBytes, conns int64) {
	if inBytes < 0 || outBytes < 0 || conns < 0 {
		return
	}
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	l.add(now, roundUpKB(&l.carryIn, inBytes), roundUpKB(&l.carryOut, outBytes), conns)
}

// roundUpKB takes carry (0 down to -999) off n bytes and returns the KB that leaves, rounded
// up; carry becomes what the rounding counted early.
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

// Add counts traffic already in KB (the tests; the host uses AddBytes).
func (l *Ledger) Add(now time.Time, inKB, outKB, conns int64) {
	if inKB < 0 || outKB < 0 || conns < 0 {
		return
	}
	l.mu.Lock()
	defer l.mu.Unlock()
	l.roll(now)
	l.add(now, inKB, outKB, conns)
}

// add counts KB and connections into the day and the period. Caller holds mu and has rolled.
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

// setCapDay applies a new CapDay (see the top of this file). It first rolls with the old
// day, so an ended period is not carried over. Then it moves the period start to the new
// day, from the clock, keeping the traffic. This is the only change that can move the
// period back, by less than one period. The day and its totals stay as they are, so a
// clock that is behind keeps counting into the last day counted, which the new period
// always holds. Caller holds mu.
func (l *Ledger) setCapDay(now time.Time, capDay int) {
	if capDay == l.t.CapDay {
		return
	}
	l.roll(now)
	start := PeriodStart(now, capDay)
	// the guard: the new day's period that holds the last day counted, or failing that the
	// saved period's start
	last := time.Unix(l.t.PeriodStart, 0).In(now.Location())
	if d, err := time.ParseInLocation("2006-01-02", l.t.Day, now.Location()); err == nil && d.After(last) {
		last = d
	}
	if floor := PeriodStart(last, capDay); start.Before(floor) {
		start = floor // the clock is behind the saved totals: keep to them
	}
	l.t.CapDay = capDay
	l.t.PeriodStart = start.Unix()
	l.dirty, l.pastDirty = true, true // the file of past months names the period
}

// SetCap changes the cap and the day it starts again.
func (l *Ledger) SetCap(now time.Time, capGB int64, capDay int) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.capKB = capGB * 1000000
	l.setCapDay(now, capDay)
	l.roll(now)
}

// SetSpread switches spreading the cap across the month on or off (see the top of this
// file). It does nothing while there is no cap.
func (l *Ledger) SetSpread(on bool) {
	l.mu.Lock()
	defer l.mu.Unlock()
	l.spread = on
}

// CapHit rolls the period forward and says which limit in plus out has reached: the month's
// cap first, then (while the cap is spread) the day's allowance.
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

// CapReached says whether either limit is reached.
func (l *Ledger) CapReached(now time.Time) bool { return l.CapHit(now) != CapNone }

// NextDayStart is the local midnight after the day that contains t.
func NextDayStart(t time.Time) time.Time {
	y, m, d := t.Date()
	return time.Date(y, m, d+1, 0, 0, 0, 0, t.Location())
}

// Snapshot returns a copy of the totals (after rolling to now) and the cap in KB.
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
