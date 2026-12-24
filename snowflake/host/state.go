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

// badSuffix is what a damaged state.json's name ends with once it is put aside.
const badSuffix = ".bad"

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

// errStateUnread: state.json is there but could not be opened or read, so what is in it
// is not known and must not be written over.
var errStateUnread = errors.New("state file could not be read")

// How long the host waits for a state file another program has open for a moment (a scanner).
const (
	stateTries = 10
	stateRetry = 500 * time.Millisecond
)

// loadLedgerPatiently is LoadLedger, trying again while the file cannot be read.
func loadLedgerPatiently(path string, now time.Time, capGB int64, capDay int, wait func(time.Duration)) (*Ledger, error) {
	l, err := LoadLedger(path, now, capGB, capDay)
	for i := 1; i < stateTries && errors.Is(err, errStateUnread); i++ {
		wait(stateRetry)
		l, err = LoadLedger(path, now, capGB, capDay)
	}
	return l, err
}

var dayPattern = regexp.MustCompile(`^[0-9]{4}-[0-9]{2}-[0-9]{2}$`)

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
