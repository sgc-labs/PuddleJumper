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
// EventOnProxyStats every SummaryInterval (KB to and from the people helped, rounded down,
// and the connections that ended in that window). The host adds the bridge's side to each
// report (bridgecount.go), so in and out are what this PC received and sent, both sides
// together, and adds them up here in bytes (AddBytes), keeping them in state.json in KB, so
// they survive restarts and hold while the app is closed. Bytes are turned into KB rounded
// up, and what rounding up counted early is taken off the next report's bytes (carryIn,
// carryOut), so the totals are never less than the bytes counted, and over by under 1 KB.
//
// Periods are in local time: a month starts at local midnight on CapDay, a day at local
// midnight. The period and the day only ever move forward: totals are reset when the clock
// reaches a later period or day, and never because the clock moved back. While the clock
// is behind (a PC whose clock battery died boots with an old date, and the time is synced
// later), traffic keeps counting into the saved period and day, so the cap still holds when
// the clock is corrected. Following the clock back instead would reset the month at the
// correction and release the cap.
//
// A change of time zone ends no period either. Local midnight on CapDay is another moment
// there, so the saved start is compared by its day (periodDay): while that is the first day of
// the period the clock is in, the period goes on with its totals, and its start becomes that
// day's midnight in the new zone.
//
// The cost of that choice: if the clock was ahead and is then put back, the saved period is
// in the future and its totals are not reset until the clock reaches its end. The metrics
// page shows the period's start (sgc_snowflake_period_start_seconds), so Chappa'ai can say
// so; raising the cap, or CapGB=0, releases it at once. An overrun of the person's data
// allowance costs money; a proxy paused for too long does not.
//
// A new CapDay (setCapDay) moves the period's start to that day and keeps its traffic,
// whether it is changed while the host runs or while it is stopped: state.json keeps the
// CapDay its period was counted with, so a change found at start is treated the same way.
// The move follows the clock, but never to before the start of the new day's period that
// holds the last day counted (state.json's day), which is never more than one period
// before the saved period's start. So a clock that is behind (or a period from a clock
// that was ahead) cannot move the period back to the clock's date, where the clock's
// correction would start it again and release the cap: the period moves as it would have
// with the clock right on the last day counted.

// Spreading the cap (CapSpread, issue sgc-labs/Chappaai#204): on top of the month's cap, the proxy also stops
// for the rest of the local day once the day's traffic, in and out together, reaches a
// thirtieth of the cap (DailyShareKB). It is the Tor Project's advice for a small allowance,
// so the whole month is not used in the first days. The day's totals are the ones the host
// always keeps, so nothing new is stored: switching it on part-way through a day counts what
// that day has already carried, and the day's allowance comes back at local midnight. The
// month's cap still holds on its own: a thirtieth a day over a 31-day month is a day's share
// more than the cap, and the month's cap is what ends that.

// When counting began (issue sgc-labs/PuddleJumper#55): the time these totals were first
// made, kept so the app can say "since" the later of that and the period's start instead of
// naming a period start that came before anything was counted. It is kept in a file of its
// own beside state.json, totals-since.json (sinceName), and never in state.json: every
// older host reads state.json with DisallowUnknownFields, so a new field there would make an
// older host that runs over this one's totals (a downgrade, or Chappa'ai's setup or update
// over Puddle Jumper's sharing) refuse the file and start its totals, the data cap's count
// with them, at zero. state.json's format is the one older hosts read, unchanged, and they
// never read the other file.
//
// The time is set only when the host makes new totals: state.json is missing, or cannot be
// used and the totals start again at zero. RecordSince then writes state.json at once and
// after it the since-file, with the period's start, the CapDay and the day the totals had
// when they were made. A since-file from before is removed first, so a write that fails
// leaves none. If that one cannot be removed, nothing more is written: it is to be deleted
// (dropSince, as below), and each Save tries again before it writes state.json. Until a try
// succeeds, the state.json beside it holds the new totals, so a start that follows a run in
// which every try failed can give its time. The time is never changed afterwards, by a new
// period, a new CapDay or a clock that moves forward or back.
//
// At start the since-file is used only if the totals read from state.json can be the ones it
// describes (sinceMatches): their day is not before the day they were made (the day only
// moves forward), and their period starts no earlier than the period, for their CapDay, that
// held that day (a new CapDay moves the period back, but never before that; see setCapDay).
// A state.json that fails either, or that is version 1 (older than any since-file), is not
// the totals the since-file describes, so the time is not given, and the since-file is
// deleted: at once, or failing that at the next Save, before state.json is written
// (dropSince). It has to go: the host moves the day and the period
// forward and saves them, and the totals it saves could then pass the check at the next
// start and give a time that has nothing to do with them. A since-file that is there but
// cannot be read is deleted the same way, as it could not be checked. A since-file that is
// missing, or is not exactly the form below, gives no time either and is left as it is (no
// later state.json can make it fit): none is guessed, and the app then names the period's
// start, as before.
//
// A clock that is wrong: the time is the clock's when the totals were made. While the clock,
// at its last reading, is before that time, the host gives no time, and the since-file stays.
// A clock that is behind for a while (a flat battery before Windows has set it, a virtual
// machine put back to a checkpoint, another system that keeps the hardware clock its own way)
// says nothing against the time, so it is given again once the clock has passed it (issue
// sgc-labs/PuddleJumper#84). What that costs: a clock that was ahead when the totals were
// made (a wrong date) gives a time later than counting began. It is hidden while the clock,
// put right, is before it, and given again once the clock passes it. The day in state.json
// comes from the same clock and only moves forward, so nothing the host keeps tells the two
// cases apart.
//
// What the check cannot see either: an older host that makes new totals (state.json missing
// or unusable) while the since-file stays makes totals that look like these ones carried on,
// so the time stays. It is then earlier than counting began. The app names the later of it
// and the period's start, so the label can be no earlier than it was before this change, and
// the data cap, which counts from state.json alone, is not touched by it.
//
// A period's totals are kept when it ends, in a third file: past.go.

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
// concurrent use.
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
	// there and could not be read yet; pastKeep: it is a newer host's (all five: past.go)
	past       []PastMonth
	from       string
	pastDirty  bool
	pastUnread bool
	pastKeep   bool
}

// Ended counts n connections that ended (or, negative, takes back a run's leftover when it
// is retired) until a traffic report counts them.
func (l *Ledger) Ended(n int64) {
	l.mu.Lock()
	l.pending += n
	l.mu.Unlock()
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
// than the saved ones. It never moves them back (see the top of this file). It keeps now as
// the clock's last reading, for Since. Caller holds mu.
func (l *Ledger) roll(now time.Time) {
	l.seen = now.Unix()
	cur := PeriodStart(now, l.t.CapDay).Unix()
	saved := periodDay(l.t.PeriodStart, l.t.CapDay, now.Location()).Unix()
	if cur == saved && cur != l.t.PeriodStart { // the same period, seen from another time zone
		l.t.PeriodStart = cur
		l.dirty, l.pastDirty = true, true // the file of past months names the period
	}
	if cur > saved {
		l.endPeriod(now.Location())
		l.t.MonthInKB, l.t.MonthOutKB, l.t.MonthConn = 0, 0, 0
		l.t.PeriodStart = cur
		l.carryIn, l.carryOut = 0, 0
		l.dirty = true
		// never earlier than before
		if first := time.Unix(cur, 0).In(now.Location()).Format(dayLayout); first > l.from {
			l.from = first
		}
		l.pastDirty = true
	}
	// YYYY-MM-DD strings compare in date order
	if day := now.Format("2006-01-02"); day > l.t.Day {
		l.t.DayInKB, l.t.DayOutKB, l.t.DayConn = 0, 0, 0
		l.t.Day = day
		l.carryIn, l.carryOut = 0, 0
		l.dirty = true
	}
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
	l.add(roundUpKB(&l.carryIn, inBytes), roundUpKB(&l.carryOut, outBytes), conns)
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
	l.add(inKB, outKB, conns)
}

// add counts KB and connections into the day and the period. Caller holds mu and has rolled.
func (l *Ledger) add(inKB, outKB, conns int64) {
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

// setCapDay applies a new CapDay (see the top of this file). The period that was running
// is first rolled forward with the old day, so one that has ended is not carried over.
// Then the period's start moves to the new day, counted from the clock, and keeps its
// traffic: changing the day never wipes the totals. It is the one change that may move the
// period back, by less than one period. The day and its totals are left as they are: the
// day only moves forward, in roll, so a clock that is behind by a few days or by years
// keeps counting into the last day counted, and the new period always holds it. Caller
// holds mu.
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

// LoadLedger reads state.json. A missing file starts empty totals; a corrupt one also
// starts empty totals and returns an error saying so (the host logs it). Either way the
// new totals are made now, and RecordSince records that. One that is there but cannot be
// opened or read gives errStateUnread: the host does not start on it (NewHost). Totals that are read take their
// time from the since-file beside them when it matches them, and otherwise have none, and a
// since-file that does not match them is deleted (see the top of this file). A capDay that
// differs from the one in the file is applied as SetCap does, keeping the totals. The months
// that have ended are read from their own file whatever state.json is; if that file cannot be
// used the error says so, and the totals are not touched by it (see past.go).
func LoadLedger(path string, now time.Time, capGB int64, capDay int) (*Ledger, error) {
	l, err := loadTotals(path, now, capGB, capDay)
	past, pastErr := readPast(PastPath(path))
	l.setPast(past, pastErr, now.Location())
	l.setCapDay(now, capDay)
	l.roll(now)
	return l, errors.Join(err, pastErr)
}

// loadTotals is LoadLedger without the past months, and with the totals as state.json has them:
// not moved to capDay or rolled forward yet.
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
	if t.Version != stateVersion || t.CapDay < 1 || t.CapDay > 28 || t.PeriodStart <= 0 || !dayPattern.MatchString(t.Day) ||
		t.MonthInKB < 0 || t.MonthOutKB < 0 || t.MonthConn < 0 || t.DayInKB < 0 || t.DayOutKB < 0 || t.DayConn < 0 {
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
// totals, or it could not be read.
func readSince(path string, t Totals, now time.Time) (since int64, drop bool) {
	data, err := os.ReadFile(path)
	if err != nil {
		return 0, !errors.Is(err, os.ErrNotExist)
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

// RecordSince, for totals this ledger made (state.json was missing or could not be used),
// writes state.json at once and then the since-file, so a since-file never describes totals
// that are not on disk. The since-file from before goes first: if a later step fails, there
// is none, and the next start gives no time rather than a wrong one. If it cannot be
// deleted, nothing is written, and each Save tries to delete it again before it writes
// state.json (see the top of this file). It does nothing for totals read from state.json,
// or once it has succeeded.
func (l *Ledger) RecordSince(statePath string) error {
	l.mu.Lock()
	made := l.made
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
	// if the past months cannot be written, the next Save tries again and says so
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
	l.made = nil
	l.mu.Unlock()
	return nil
}

// Save writes the past months if they changed (past.go), then state.json. A failure of the
// first does not stop the second.
func (l *Ledger) Save(path string, force bool) error {
	pastErr, err := l.save(path, force)
	return errors.Join(pastErr, err)
}

// save is Save with the two errors apart. What both files are to hold is taken at one moment, so
// a period that ends during the writing is in neither. Each is written through a temporary file
// in the same folder, then renamed, so a crash never leaves a half-written file; and only when
// something changed (state.json also when force is set). A since-file that is to be deleted
// (dropSince) is deleted before state.json is written (see the top of this file).
func (l *Ledger) save(path string, force bool) (pastErr, err error) {
	pastErr = l.readPastAgain(path)
	l.mu.Lock()
	past, perr := l.pastData()
	drop := l.dropSince
	write := l.dirty || force || drop
	var data []byte
	if write {
		if data, err = json.MarshalIndent(l.t, "", "  "); err == nil {
			l.dirty = false
		}
	}
	l.mu.Unlock()
	pastErr = errors.Join(pastErr, perr, l.writePast(path, past))
	if !write || err != nil {
		return pastErr, err
	}
	var dropErr error
	if drop {
		if dropErr = os.Remove(SincePath(path)); dropErr == nil || errors.Is(dropErr, os.ErrNotExist) {
			dropErr = nil
			l.mu.Lock()
			l.dropSince = false
			l.mu.Unlock()
		}
	}
	if err = writeReplacing(path, ".state-*.tmp", append(data, '\n')); err != nil {
		l.mu.Lock()
		l.dirty = true
		l.mu.Unlock()
	}
	return pastErr, errors.Join(dropErr, err)
}

// writeReplacing writes data to path through a temporary file in the same folder (named by
// pattern, as os.CreateTemp takes it), then renames it over path, so a crash never leaves a
// half-written file. The file gets the folder's inherited permissions, as any file made there.
func writeReplacing(path, pattern string, data []byte) error {
	tmp, err := os.CreateTemp(filepath.Dir(path), pattern)
	if err != nil {
		return err
	}
	name := tmp.Name()
	_, err = tmp.Write(data)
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
	}
	return err
}
