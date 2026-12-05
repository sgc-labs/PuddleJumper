// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"
	_ "time/tzdata" // the DST tests need real zones on any test machine
)

func mustZone(t *testing.T, name string) *time.Location {
	t.Helper()
	l, err := time.LoadLocation(name)
	if err != nil {
		t.Fatal(err)
	}
	return l
}

func TestPeriodStart(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	cases := []struct {
		now  time.Time
		day  int
		want time.Time
	}{
		{time.Date(2026, 12, 1, 0, 0, 0, 0, loc), 1, time.Date(2026, 12, 1, 0, 0, 0, 0, loc)},
		{time.Date(2026, 11, 30, 23, 59, 59, 0, loc), 1, time.Date(2026, 11, 1, 0, 0, 0, 0, loc)},
		{time.Date(2026, 12, 14, 23, 0, 0, 0, loc), 15, time.Date(2026, 11, 15, 0, 0, 0, 0, loc)},
		{time.Date(2026, 12, 15, 0, 0, 1, 0, loc), 15, time.Date(2026, 12, 15, 0, 0, 0, 0, loc)},
		{time.Date(2027, 1, 10, 12, 0, 0, 0, loc), 28, time.Date(2026, 12, 28, 0, 0, 0, 0, loc)},
		{time.Date(2027, 3, 1, 12, 0, 0, 0, loc), 28, time.Date(2027, 2, 28, 0, 0, 0, 0, loc)},
	}
	for _, c := range cases {
		if got := PeriodStart(c.now, c.day); !got.Equal(c.want) {
			t.Errorf("PeriodStart(%v, %d) = %v, want %v", c.now, c.day, got, c.want)
		}
	}
	if got := NextPeriodStart(time.Date(2026, 12, 28, 0, 0, 0, 0, loc), 28); !got.Equal(time.Date(2027, 1, 28, 0, 0, 0, 0, loc)) {
		t.Errorf("NextPeriodStart over the year end = %v", got)
	}
}

func TestLedgerMonthAndDayRollover(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	t0 := time.Date(2026, 12, 30, 22, 0, 0, 0, loc)
	l := NewLedger(t0, 0, 1)
	l.Add(t0, 100, 50, 2)
	l.Add(t0.Add(time.Hour), 10, 5, 1) // 23:00 same day
	tot, _ := l.Snapshot(t0.Add(time.Hour))
	if tot.MonthInKB != 110 || tot.MonthOutKB != 55 || tot.DayInKB != 110 || tot.DayConn != 3 || tot.MonthConn != 3 {
		t.Fatalf("same day: %+v", tot)
	}
	// next day, same period: the day starts again, the month does not
	d2 := time.Date(2026, 12, 31, 0, 0, 1, 0, loc)
	l.Add(d2, 1, 1, 0)
	tot, _ = l.Snapshot(d2)
	if tot.DayInKB != 1 || tot.DayConn != 0 || tot.MonthInKB != 111 || tot.Day != "2026-12-31" {
		t.Fatalf("next day: %+v", tot)
	}
	// 1 January: both start again
	jan := time.Date(2027, 1, 1, 0, 0, 0, 0, loc)
	tot, _ = l.Snapshot(jan)
	if tot.MonthInKB != 0 || tot.MonthOutKB != 0 || tot.DayInKB != 0 || tot.PeriodStart != jan.Unix() {
		t.Fatalf("new period: %+v", tot)
	}
}

func TestLedgerCap(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	t0 := time.Date(2026, 12, 10, 12, 0, 0, 0, loc)
	l := NewLedger(t0, 1, 15) // 1 GB = 1,000,000 KB, starts again on the 15th
	l.Add(t0, 600000, 399999, 0)
	if l.CapReached(t0) {
		t.Fatal("cap reached 1 KB early")
	}
	l.Add(t0, 0, 1, 0) // in + out together reach the cap
	if !l.CapReached(t0) {
		t.Fatal("cap not reached at 1,000,000 KB")
	}
	if !l.CapReached(time.Date(2026, 12, 14, 23, 59, 59, 0, loc)) {
		t.Fatal("cap released before the period ended")
	}
	if l.CapReached(time.Date(2026, 12, 15, 0, 0, 0, 0, loc)) {
		t.Fatal("cap still reached at midnight on CapDay")
	}
	// no cap
	d16 := time.Date(2026, 12, 16, 0, 0, 0, 0, loc)
	l.SetCap(d16, 0, 15)
	l.Add(d16, 5e9, 5e9, 0)
	if l.CapReached(d16) {
		t.Fatal("CapGB=0 capped")
	}
	// raising the cap releases it at once; lowering it applies at once
	l.SetCap(d16, 999999, 15)
	if l.CapReached(d16) {
		t.Fatal("raised cap still reached")
	}
	l.SetCap(d16, 5, 15)
	if !l.CapReached(d16) {
		t.Fatal("lowered cap not reached")
	}
	// changing the day it starts again keeps this period's traffic, whichever way it moves
	for _, day := range []int{10, 16, 1, 28} {
		l.SetCap(d16, 5, day)
		tot, _ := l.Snapshot(d16)
		if !l.CapReached(d16) || tot.MonthInKB != 5e9 || tot.PeriodStart != PeriodStart(d16, day).Unix() {
			t.Fatalf("CapDay changed to %d: %+v", day, tot)
		}
	}
}

func TestDailyShareKB(t *testing.T) {
	for _, tc := range []struct{ monthKB, want int64 }{
		{0, 0},
		{-5, 0},
		{29, 0}, // a thirtieth rounds down
		{30, 1},
		{1000000, 33333},            // 1 GB: 33,333.3 KB, rounded down
		{30000000, 1000000},         // 30 GB is 1 GB a day, exactly
		{100000000, 3333333},        // 100 GB
		{999999000000, 33333300000}, // the most the file allows (999999 GB)
	} {
		got := DailyShareKB(tc.monthKB)
		if got != tc.want {
			t.Errorf("DailyShareKB(%d) = %d, want %d", tc.monthKB, got, tc.want)
		}
		if tc.monthKB > 0 && got*30 > tc.monthKB {
			t.Errorf("DailyShareKB(%d) = %d: thirty days of it are over the cap", tc.monthKB, got)
		}
	}
}

func TestLedgerSpread(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	t0 := time.Date(2026, 12, 10, 12, 0, 0, 0, loc)
	l := NewLedger(t0, 30, 1) // 30 GB: a day's share is 1,000,000 KB
	l.Add(t0, 600000, 400000, 0)
	if l.CapReached(t0) || l.CapHit(t0) != CapNone {
		t.Fatal("the day's share counted while the cap is not spread")
	}
	l.SetSpread(true)
	if l.CapHit(t0) != CapDay || !l.CapReached(t0) {
		t.Fatal("a day at its share is not stopped once the cap is spread")
	}
	if l.CapHit(time.Date(2026, 12, 10, 23, 59, 59, 0, loc)) != CapDay {
		t.Fatal("released before midnight")
	}
	if l.CapHit(time.Date(2026, 12, 11, 0, 0, 0, 0, loc)) != CapNone {
		t.Fatal("still stopped at local midnight")
	}
	// 1 KB under the share is not stopped; the next day's traffic counts again
	d11 := time.Date(2026, 12, 11, 9, 0, 0, 0, loc)
	l.Add(d11, 999999, 0, 0)
	if l.CapHit(d11) != CapNone {
		t.Fatal("stopped 1 KB early")
	}
	l.Add(d11, 0, 1, 0)
	if l.CapHit(d11) != CapDay {
		t.Fatal("the next day's share is not counted")
	}
	// switching it off releases at once
	l.SetSpread(false)
	if l.CapReached(d11) {
		t.Fatal("still stopped after the spread was switched off")
	}
	// the month's cap holds whether or not it is spread, and is the one named
	l.SetSpread(true)
	l.SetCap(d11, 2, 1) // 2 GB: the month's totals (2,000,000 KB) have reached it
	if got := l.CapHit(d11); got != CapMonth {
		t.Fatalf("month and day both reached: %v, want the month's", got)
	}
	// without a cap there is nothing to spread
	l.SetCap(d11, 0, 1)
	l.Add(d11, 9e9, 9e9, 0)
	if l.CapHit(d11) != CapNone {
		t.Fatal("a spread with no cap stopped the proxy")
	}
	// a thirtieth a day uses the month's cap in thirty days; the month's cap then holds through the 31st
	l = NewLedger(time.Date(2026, 12, 1, 0, 0, 0, 0, loc), 30, 1)
	l.SetSpread(true)
	for d := 1; d <= 31; d++ {
		day := time.Date(2026, 12, d, 12, 0, 0, 0, loc)
		if l.CapReached(day) {
			if d != 31 {
				t.Fatalf("stopped on day %d, before its share was used", d)
			}
			if l.CapHit(day) != CapMonth {
				t.Fatalf("day 31 is stopped by %v, want the month's cap", l.CapHit(day))
			}
			return
		}
		l.Add(day, DailyShareKB(30000000), 0, 0) // exactly the day's share
		want := CapDay
		if d == 30 {
			want = CapMonth // thirty shares are the whole cap
		}
		if got := l.CapHit(day); got != want {
			t.Fatalf("day %d after its share: %v, want %v", d, got, want)
		}
	}
	t.Fatal("day 31 was not stopped by the month's cap")
}

func TestLedgerDST(t *testing.T) {
	// Clocks go forward at 01:00 on 29 March 2026 and back at 02:00 on 25 October 2026 in
	// London; New York changes at 02:00 local. Midnight exists on both days, and the period
	// and the day still start at local midnight.
	for _, zone := range []string{"Europe/London", "America/New_York", "Australia/Lord_Howe"} {
		loc := mustZone(t, zone)
		for _, d := range []time.Time{time.Date(2026, 3, 29, 12, 0, 0, 0, loc), time.Date(2026, 10, 25, 12, 0, 0, 0, loc), time.Date(2026, 11, 1, 12, 0, 0, 0, loc), time.Date(2026, 4, 5, 12, 0, 0, 0, loc)} {
			start := PeriodStart(d, d.Day())
			if start.Hour() != 0 || start.Minute() != 0 || start.Day() != d.Day() {
				t.Errorf("%s %v: period start %v", zone, d, start)
			}
			l := NewLedger(start.Add(-time.Minute), 0, d.Day())
			l.Add(start.Add(-time.Minute), 7, 7, 1)
			tot, _ := l.Snapshot(start)
			if tot.MonthInKB != 0 || tot.PeriodStart != start.Unix() {
				t.Errorf("%s %v: not reset at local midnight: %+v", zone, d, tot)
			}
		}
	}
}

func TestLedgerClockMovedBack(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	t0 := time.Date(2026, 12, 2, 10, 0, 0, 0, loc)
	l := NewLedger(t0, 1, 1)
	l.Add(t0, 700000, 300000, 4) // at the cap
	if !l.CapReached(t0) {
		t.Fatal("not capped")
	}
	// the clock goes back into November: the totals, the period and the day are kept, and
	// the cap still holds
	back := time.Date(2026, 11, 30, 10, 0, 0, 0, loc)
	if !l.CapReached(back) {
		t.Fatal("moving the clock back released the cap")
	}
	l.Add(back, 10, 10, 1) // traffic while the clock is behind counts into the saved period and day
	tot, _ := l.Snapshot(back)
	if tot.MonthInKB != 700010 || tot.DayConn != 5 || tot.PeriodStart != time.Date(2026, 12, 1, 0, 0, 0, 0, loc).Unix() || tot.Day != "2026-12-02" {
		t.Fatalf("moving the clock back changed the totals: %+v", tot)
	}
	// the clock is corrected: nothing is reset, so the cap still holds (a period or day
	// that followed the clock back would start again here and release it)
	for _, fixed := range []time.Time{time.Date(2026, 12, 1, 0, 0, 0, 0, loc), time.Date(2026, 12, 2, 10, 5, 0, 0, loc)} {
		if !l.CapReached(fixed) {
			t.Fatalf("%v: the clock's correction released the cap", fixed)
		}
		if tot, _ := l.Snapshot(fixed); tot.MonthInKB != 700010 || tot.DayConn != 5 {
			t.Fatalf("%v: the clock's correction reset the totals: %+v", fixed, tot)
		}
	}
	// the day and the period still start again at their normal ends
	if tot, _ := l.Snapshot(time.Date(2026, 12, 3, 0, 0, 0, 0, loc)); tot.DayConn != 0 || tot.MonthConn != 5 {
		t.Fatalf("the next day did not start again: %+v", tot)
	}
	if !l.CapReached(time.Date(2026, 12, 31, 23, 59, 59, 0, loc)) {
		t.Fatal("cap released before the period ended")
	}
	if l.CapReached(time.Date(2027, 1, 1, 0, 0, 0, 0, loc)) {
		t.Fatal("cap not released at the next period start")
	}
}

// A PC whose clock battery died: the service starts with an old date, reads the saved
// totals, saves them again, and only then is the time synced. The cap must hold throughout.
func TestLedgerClockBehindAcrossRestart(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	path := filepath.Join(t.TempDir(), "state.json")
	t0 := time.Date(2026, 12, 2, 10, 0, 0, 0, loc)
	l, _ := LoadLedger(path, t0, 1, 1)
	l.Add(t0, 600000, 400000, 3)
	if err := l.Save(path, true); err != nil {
		t.Fatal(err)
	}
	old := time.Date(2009, 1, 1, 0, 0, 30, 0, loc)
	l2, err := LoadLedger(path, old, 1, 1)
	if err != nil {
		t.Fatal(err)
	}
	if !l2.CapReached(old) {
		t.Fatal("an old date at start released the cap")
	}
	if err := l2.Save(path, true); err != nil {
		t.Fatal(err)
	}
	synced := time.Date(2026, 12, 2, 10, 1, 0, 0, loc)
	l3, err := LoadLedger(path, synced, 1, 1)
	if err != nil {
		t.Fatal(err)
	}
	if !l3.CapReached(synced) {
		t.Fatal("the cap was released after the clock was synced")
	}
	if tot, _ := l3.Snapshot(synced); tot.MonthInKB != 600000 || tot.DayConn != 3 || tot.Day != "2026-12-02" {
		t.Fatalf("totals after the restart and the sync: %+v", tot)
	}
}

// The other way round: a clock that was ahead and is put back leaves the period in the
// future. It is kept (see state.go): a new CapDay moves it to that day but not back to the
// clock, which cannot be told from a clock that is behind. Raising the cap releases it.
func TestLedgerClockAheadThenBack(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	ahead := time.Date(2027, 6, 10, 12, 0, 0, 0, loc)
	l := NewLedger(ahead, 1, 1)
	l.Add(ahead, 1000000, 0, 1)
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, loc)
	if !l.CapReached(now) {
		t.Fatal("the period from the future was dropped")
	}
	l.SetCap(now, 1, 2)
	tot, _ := l.Snapshot(now)
	if tot.PeriodStart != time.Date(2027, 6, 2, 0, 0, 0, 0, loc).Unix() || tot.CapDay != 2 || tot.MonthInKB != 1000000 || tot.Day != "2027-06-10" || tot.DayConn != 1 {
		t.Fatalf("a new CapDay moved the period to the clock: %+v", tot)
	}
	if !l.CapReached(now) {
		t.Fatal("a new CapDay released the cap")
	}
	l.SetCap(now, 2, 2)
	if l.CapReached(now) {
		t.Fatal("a raised cap did not release it")
	}
	// one period ahead or less: the new day's period from the clock is no earlier than the
	// guard, so the period does move to the clock, keeping its traffic
	jan3 := time.Date(2027, 1, 3, 12, 0, 0, 0, loc)
	l2 := NewLedger(jan3, 1, 1)
	l2.Add(jan3, 1000000, 0, 1)
	l2.SetCap(now, 1, 5)
	if tot, _ := l2.Snapshot(now); tot.PeriodStart != time.Date(2026, 12, 5, 0, 0, 0, 0, loc).Unix() || tot.MonthInKB != 1000000 || tot.Day != "2027-01-03" || tot.DayConn != 1 {
		t.Fatalf("a period one month ahead: %+v", tot)
	}
	if l2.CapReached(time.Date(2027, 1, 5, 0, 0, 0, 0, loc)) {
		t.Fatal("cap not released at the end of the period counted from the clock")
	}
}

// L-c: CapDay changed while the clock is behind. The period moves to the new day's period
// that holds the last day counted, not back to the clock's date, so the clock's
// correction keeps the totals and the cap, as a change made with the right clock would.
func TestLedgerCapDayChangedWhileClockBehind(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	t0 := time.Date(2026, 12, 10, 10, 0, 0, 0, loc)
	old := time.Date(2009, 1, 1, 0, 0, 30, 0, loc)
	fixed := time.Date(2026, 12, 10, 10, 5, 0, 0, loc)
	for _, c := range []struct {
		capDay int
		start  time.Time
	}{
		{5, time.Date(2026, 12, 5, 0, 0, 0, 0, loc)},
		{28, time.Date(2026, 11, 28, 0, 0, 0, 0, loc)},
		{1, time.Date(2026, 12, 1, 0, 0, 0, 0, loc)},
	} {
		l := NewLedger(t0, 1, 2)
		l.Add(t0, 600000, 500000, 3)
		l.SetCap(old, 1, c.capDay)
		tot, _ := l.Snapshot(old)
		if tot.PeriodStart != c.start.Unix() || tot.MonthInKB != 600000 || tot.Day != "2026-12-10" || !l.CapReached(old) {
			t.Fatalf("CapDay %d with the clock behind: %+v", c.capDay, tot)
		}
		// corrected: nothing starts again, and the period is the one a change made with the
		// right clock gives
		tot, _ = l.Snapshot(fixed)
		if tot.PeriodStart != c.start.Unix() || !c.start.Equal(PeriodStart(fixed, c.capDay)) || tot.MonthInKB != 600000 || tot.DayConn != 3 || !l.CapReached(fixed) {
			t.Fatalf("CapDay %d: the correction released the cap: %+v", c.capDay, tot)
		}
	}
}

// B2: CapDay changed while the clock is a few days behind, within the period. The day is
// left as it is, as it is with the clock years behind: traffic keeps counting into the last
// day counted, and the clock's correction keeps the day's totals, the same as with no
// CapDay change. Before, the day took the clock's date, and the correction reset it.
func TestLedgerCapDayChangedWhileClockDaysBehind(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	t0 := time.Date(2026, 12, 10, 10, 0, 0, 0, loc)
	behind := time.Date(2026, 12, 7, 9, 0, 0, 0, loc)
	fixed := time.Date(2026, 12, 10, 10, 5, 0, 0, loc)
	changed := NewLedger(t0, 1, 2)
	same := NewLedger(t0, 1, 2)
	for _, l := range []*Ledger{changed, same} {
		l.Add(t0, 600000, 500000, 3)
	}
	changed.SetCap(behind, 1, 5)
	for _, l := range []*Ledger{changed, same} {
		l.Add(behind, 10, 0, 1)
	}
	tot, _ := changed.Snapshot(behind)
	if tot.PeriodStart != time.Date(2026, 12, 5, 0, 0, 0, 0, loc).Unix() || tot.Day != "2026-12-10" || tot.DayInKB != 600010 || tot.DayConn != 4 || tot.MonthInKB != 600010 {
		t.Fatalf("CapDay 5 with the clock 3 days behind: %+v", tot)
	}
	tot, _ = changed.Snapshot(fixed)
	ref, _ := same.Snapshot(fixed)
	if tot.Day != "2026-12-10" || tot.DayInKB != 600010 || tot.DayConn != 4 || tot.MonthInKB != 600010 || !changed.CapReached(fixed) ||
		tot.DayInKB != ref.DayInKB || tot.DayOutKB != ref.DayOutKB || tot.DayConn != ref.DayConn || tot.Day != ref.Day {
		t.Fatalf("the correction reset the day: %+v, with no CapDay change %+v", tot, ref)
	}
	// the next day starts at the next midnight, not before
	if tot, _ := changed.Snapshot(time.Date(2026, 12, 11, 0, 0, 0, 0, loc)); tot.Day != "2026-12-11" || tot.DayConn != 0 || tot.MonthConn != 4 {
		t.Fatalf("the next day: %+v", tot)
	}
}

// N1: CapDay changed in snowflake.conf while the host was stopped. state.json keeps the
// CapDay its period was counted with, so the change is applied as SetCap applies it: the
// totals are kept and the cap holds.
func TestLedgerCapDayChangedBetweenRuns(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	path := filepath.Join(t.TempDir(), "state.json")
	t0 := time.Date(2026, 12, 10, 10, 0, 0, 0, loc)
	l, _ := LoadLedger(path, t0, 1, 1)
	l.Add(t0, 900000, 200000, 3) // 1.1 GB against 1 GB
	if !l.CapReached(t0) {
		t.Fatal("not capped")
	}
	if err := l.Save(path, true); err != nil {
		t.Fatal(err)
	}
	t1 := t0.Add(time.Hour)
	l2, err := LoadLedger(path, t1, 1, 5)
	if err != nil {
		t.Fatal(err)
	}
	tot, _ := l2.Snapshot(t1)
	if tot.MonthInKB != 900000 || tot.MonthOutKB != 200000 || tot.MonthConn != 3 || tot.CapDay != 5 ||
		tot.PeriodStart != time.Date(2026, 12, 5, 0, 0, 0, 0, loc).Unix() || !l2.CapReached(t1) {
		t.Fatalf("loaded with CapDay 5: %+v capped=%v", tot, l2.CapReached(t1))
	}
	// the same as the change at run time
	l3, _ := LoadLedger(path, t0, 1, 1)
	l3.SetCap(t1, 1, 5)
	if tot3, _ := l3.Snapshot(t1); tot3 != tot {
		t.Fatalf("load %+v, SetCap %+v", tot, tot3)
	}
	// the new day is saved, and a second start with it changes nothing
	if err := l2.Save(path, false); err != nil {
		t.Fatal(err)
	}
	l4, _ := LoadLedger(path, t1, 1, 5)
	if tot4, _ := l4.Snapshot(t1); tot4 != tot {
		t.Fatalf("second start: %+v, want %+v", tot4, tot)
	}
	// a period that ended while the host was stopped is not carried into the new day's
	feb10 := time.Date(2027, 2, 10, 0, 0, 0, 0, loc)
	l5, _ := LoadLedger(path, feb10, 1, 20)
	if tot5, _ := l5.Snapshot(feb10); tot5.MonthInKB != 0 || tot5.PeriodStart != time.Date(2027, 1, 20, 0, 0, 0, 0, loc).Unix() {
		t.Fatalf("an ended period after a CapDay change: %+v", tot5)
	}
}

// A version 1 state.json, written before capDay was kept: its CapDay is its period start's
// day, so a different configured day is a change, and the file is written back as version 2.
func TestLedgerLoadsVersion1(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	path := filepath.Join(t.TempDir(), "state.json")
	ps := time.Date(2026, 12, 1, 0, 0, 0, 0, loc).Unix()
	v1 := fmt.Sprintf(`{"version":1,"periodStart":%d,"monthInKB":1100000,"day":"2026-12-10","dayInKB":5}`, ps)
	if err := os.WriteFile(path, []byte(v1), 0o600); err != nil {
		t.Fatal(err)
	}
	now := time.Date(2026, 12, 10, 11, 0, 0, 0, loc)
	l, err := LoadLedger(path, now, 1, 5)
	if err != nil {
		t.Fatal(err)
	}
	tot, _ := l.Snapshot(now)
	if tot.Version != 2 || tot.CapDay != 5 || tot.MonthInKB != 1100000 || tot.PeriodStart != time.Date(2026, 12, 5, 0, 0, 0, 0, loc).Unix() || !l.CapReached(now) {
		t.Fatalf("version 1 with a new CapDay: %+v", tot)
	}
	if err := l.Save(path, false); err != nil {
		t.Fatal(err)
	}
	data, _ := os.ReadFile(path)
	if !strings.Contains(string(data), `"version": 2`) || !strings.Contains(string(data), `"capDay": 5`) {
		t.Fatalf("not written back as version 2:\n%s", data)
	}
	// the same day: nothing moves, and the file is still written back as version 2
	if err := os.WriteFile(path, []byte(v1), 0o600); err != nil {
		t.Fatal(err)
	}
	l2, _ := LoadLedger(path, now, 1, 1)
	if tot, _ := l2.Snapshot(now); tot.Version != 2 || tot.CapDay != 1 || tot.PeriodStart != ps || tot.MonthInKB != 1100000 {
		t.Fatalf("version 1 with the same CapDay: %+v", tot)
	}
	if err := l2.Save(path, false); err != nil {
		t.Fatal(err)
	}
	if data, _ := os.ReadFile(path); !strings.Contains(string(data), `"capDay": 1`) {
		t.Fatalf("version 1 with the same CapDay not written back:\n%s", data)
	}
}

func TestLedgerSaveLoad(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "state.json")
	loc := mustZone(t, "Europe/London")
	t0 := time.Date(2026, 12, 10, 12, 0, 0, 0, loc)

	// missing: empty totals, no error
	l, err := LoadLedger(path, t0, 100, 1)
	if err != nil {
		t.Fatalf("missing file: %v", err)
	}
	l.Add(t0, 1234, 567, 8)
	if err := l.Save(path, false); err != nil {
		t.Fatal(err)
	}
	l2, err := LoadLedger(path, t0.Add(time.Minute), 100, 1)
	if err != nil {
		t.Fatal(err)
	}
	a, _ := l.Snapshot(t0)
	b, capKB := l2.Snapshot(t0.Add(time.Minute))
	if a != b || capKB != 100000000 {
		t.Fatalf("round trip: %+v vs %+v (cap %d)", a, b, capKB)
	}
	// loading in a later period starts again
	l3, _ := LoadLedger(path, time.Date(2027, 1, 2, 0, 0, 0, 0, loc), 100, 1)
	if c, _ := l3.Snapshot(time.Date(2027, 1, 2, 0, 0, 0, 0, loc)); c.MonthInKB != 0 {
		t.Fatalf("old period kept: %+v", c)
	}
	// no temporary files left behind
	entries, _ := os.ReadDir(dir)
	if len(entries) != 1 {
		t.Fatalf("files left: %v", entries)
	}

	bad := map[string]string{
		"not JSON":       "{",
		"empty":          "",
		"unknown field":  `{"version":2,"capDay":1,"periodStart":1796083200,"day":"2026-12-10","extra":1}`,
		"wrong version":  `{"version":3,"capDay":1,"periodStart":1796083200,"day":"2026-12-10"}`,
		"negative":       `{"version":2,"capDay":1,"periodStart":1796083200,"day":"2026-12-10","monthInKB":-5}`,
		"bad day":        `{"version":2,"capDay":1,"periodStart":1796083200,"day":"10/12/2026"}`,
		"no period":      `{"version":2,"capDay":1,"day":"2026-12-10"}`,
		"string numbers": `{"version":2,"capDay":1,"periodStart":"1796083200","day":"2026-12-10"}`,
		"no capDay":      `{"version":2,"periodStart":1796083200,"day":"2026-12-10"}`,
		"capDay 29":      `{"version":2,"capDay":29,"periodStart":1796083200,"day":"2026-12-10"}`,
		"v1 with capDay": `{"version":1,"capDay":1,"periodStart":1796083200,"day":"2026-12-10"}`,
		"v1 negative":    `{"version":1,"periodStart":1796083200,"day":"2026-12-10","monthInKB":-5}`,
		"v1 no period":   `{"version":1,"day":"2026-12-10"}`,
	}
	for name, text := range bad {
		if err := os.WriteFile(path, []byte(text), 0o600); err != nil {
			t.Fatal(err)
		}
		l, err := LoadLedger(path, t0, 100, 1)
		if err == nil {
			t.Errorf("%s: no error", name)
		}
		if tot, _ := l.Snapshot(t0); tot.MonthInKB != 0 || tot.PeriodStart != PeriodStart(t0, 1).Unix() {
			t.Errorf("%s: totals not fresh: %+v", name, tot)
		}
	}
}

func TestLedgerIgnoresNegative(t *testing.T) {
	t0 := time.Date(2026, 12, 10, 12, 0, 0, 0, time.UTC)
	l := NewLedger(t0, 0, 1)
	l.Add(t0, -1, 5, 0) // the library's null logger reports -1
	if tot, _ := l.Snapshot(t0); tot.MonthInKB != 0 || tot.MonthOutKB != 0 {
		t.Fatalf("negative counted: %+v", tot)
	}
}

// When counting began (issue sgc-labs/PuddleJumper#55): new totals are made now, and keep
// that time through saves, loads, new periods and a new CapDay.
func TestLedgerCreatedWhenStateFirstMade(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	path := filepath.Join(t.TempDir(), "state.json")
	t0 := time.Date(2026, 12, 5, 14, 30, 0, 0, loc)
	l, err := LoadLedger(path, t0, 100, 1)
	if err != nil {
		t.Fatal(err)
	}
	if tot, _ := l.Snapshot(t0); tot.Created != t0.Unix() || tot.PeriodStart != time.Date(2026, 12, 1, 0, 0, 0, 0, loc).Unix() {
		t.Fatalf("new totals: %+v", tot)
	}
	l.Add(t0, 10, 20, 1)
	if err := l.Save(path, false); err != nil {
		t.Fatal(err)
	}
	if data, _ := os.ReadFile(path); !strings.Contains(string(data), fmt.Sprintf(`"created": %d`, t0.Unix())) {
		t.Fatalf("created not written:\n%s", data)
	}
	// a later start, in a later period, with a new CapDay: the time stays the first one
	later := time.Date(2027, 2, 20, 9, 0, 0, 0, loc)
	l2, err := LoadLedger(path, later, 100, 15)
	if err != nil {
		t.Fatal(err)
	}
	if tot, _ := l2.Snapshot(later); tot.Created != t0.Unix() || tot.MonthInKB != 0 || tot.CapDay != 15 {
		t.Fatalf("created not kept: %+v", tot)
	}
	// totals that cannot be used start again, so they are made again
	if err := os.WriteFile(path, []byte("{"), 0o600); err != nil {
		t.Fatal(err)
	}
	l3, err := LoadLedger(path, later, 100, 1)
	if err == nil {
		t.Fatal("corrupt file: no error")
	}
	if tot, _ := l3.Snapshot(later); tot.Created != later.Unix() {
		t.Fatalf("corrupt file: created %d, want %d", tot.Created, later.Unix())
	}
	// a negative time is out of range
	neg := `{"version":2,"capDay":1,"periodStart":1796083200,"day":"2026-12-10","created":-1}`
	if err := os.WriteFile(path, []byte(neg), 0o600); err != nil {
		t.Fatal(err)
	}
	if _, err := LoadLedger(path, later, 100, 1); err == nil {
		t.Fatal("negative created: no error")
	}
}

// A state.json from before the field (version 2, or version 1) keeps its totals and gets no
// time: none is guessed, and none is written back.
func TestLedgerStateFromBeforeCreatedKeepsNone(t *testing.T) {
	loc := mustZone(t, "Europe/London")
	now := time.Date(2026, 12, 10, 11, 0, 0, 0, loc)
	ps := time.Date(2026, 12, 1, 0, 0, 0, 0, loc).Unix()
	files := map[string]string{
		"version 2": fmt.Sprintf(`{"version":2,"capDay":1,"periodStart":%d,"monthInKB":700,"monthOutKB":0,"monthConnections":3,"day":"2026-12-10","dayInKB":5,"dayOutKB":0,"dayConnections":1}`, ps),
		"version 1": fmt.Sprintf(`{"version":1,"periodStart":%d,"monthInKB":700,"day":"2026-12-10","dayInKB":5}`, ps),
	}
	for name, text := range files {
		path := filepath.Join(t.TempDir(), "state.json")
		if err := os.WriteFile(path, []byte(text), 0o600); err != nil {
			t.Fatal(err)
		}
		l, err := LoadLedger(path, now, 100, 1)
		if err != nil {
			t.Fatalf("%s: %v", name, err)
		}
		l.Add(now, 1, 1, 1)
		if tot, _ := l.Snapshot(now); tot.Created != 0 || tot.MonthInKB != 701 || tot.PeriodStart != ps {
			t.Fatalf("%s: %+v", name, tot)
		}
		if err := l.Save(path, true); err != nil {
			t.Fatal(err)
		}
		if data, _ := os.ReadFile(path); strings.Contains(string(data), "created") {
			t.Fatalf("%s: a time was written:\n%s", name, data)
		}
		// and the next start still has none
		l2, err := LoadLedger(path, now.Add(time.Hour), 100, 1)
		if err != nil {
			t.Fatalf("%s: %v", name, err)
		}
		if tot, _ := l2.Snapshot(now.Add(time.Hour)); tot.Created != 0 {
			t.Fatalf("%s: created %d on the next start", name, tot.Created)
		}
	}
}
