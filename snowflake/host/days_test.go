// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"log"
	"math"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"
	"time"
	"unsafe"
)

func wantDays(t *testing.T, l *Ledger, now time.Time, want ...PastDay) {
	t.Helper()
	if got := l.Days(now); !reflect.DeepEqual(got, want) {
		t.Fatalf("days at %s:\n got %+v\nwant %+v", now, got, want)
	}
}

// dec is a time on a day of December 2026.
func dec(d, h, m int) time.Time { return time.Date(2026, 12, d, h, m, 0, 0, time.Local) }

// zone is a time zone by its IANA name.
func zone(t *testing.T, name string) *time.Location {
	t.Helper()
	loc, err := time.LoadLocation(name)
	if err != nil {
		t.Fatal(err)
	}
	return loc
}

// newDays is a ledger over an empty folder, and its state.json's path.
func newDays(t *testing.T, now time.Time) (*Ledger, string) {
	t.Helper()
	path := filepath.Join(t.TempDir(), "state.json")
	return mustLoad(t, path, now, 1), path
}

// A day that ends is kept with both ways in one number, through a restart, and the running one is
// never shown as past. A day with nothing shared has no entry.
func TestPastDayKept(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 10, 20, 3)
	l.Add(dec(1, 23, 59), 1, 2, 1)
	wantDays(t, l, dec(1, 23, 59))
	first := PastDay{Date: "2026-12-01", KB: 33, Conn: 4}
	l.Add(dec(2, 0, 0), 5, 5, 0)
	wantDays(t, l, dec(2, 0, 0), first)
	mustSave(t, l, path)
	// off through the 3rd; the 2nd was still running when the host ended
	l = mustLoad(t, path, dec(4, 9, 0), 1)
	second := PastDay{Date: "2026-12-02", KB: 10}
	wantDays(t, l, dec(4, 9, 0), first, second)
	mustSave(t, l, path)
	l = mustLoad(t, path, dec(5, 9, 0), 1)
	wantDays(t, l, dec(5, 9, 0), first, second)
	if s, _ := l.Snapshot(dec(5, 9, 0)); s.DayInKB != 0 || s.MonthInKB != 16 || s.MonthOutKB != 27 || s.MonthConn != 4 {
		t.Fatalf("the totals changed: %+v", s)
	}
}

// Only a date and two totals for each day: what PRIVACY.md says.
func TestPastDaysFileHoldsDatesAndTotalsOnly(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 34), 10, 20, 3)
	l.Days(dec(2, 1, 0))
	mustSave(t, l, path)
	data, err := os.ReadFile(DaysPath(path))
	if err != nil {
		t.Fatal(err)
	}
	want := "{\n  \"version\": 1,\n  \"days\": [\n    {\n      \"date\": \"2026-12-01\",\n      \"kb\": 30,\n      \"connections\": 3\n    }\n  ]\n}\n"
	if string(data) != want {
		t.Fatalf("the file holds\n%s\nwant\n%s", data, want)
	}
}

// The file is not written minute after minute: state.json has the day that runs.
func TestPastDaysAreWrittenWhenADayEnds(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 1, 1, 1)
	mustSave(t, l, path)
	if _, err := os.Stat(DaysPath(path)); !errors.Is(err, os.ErrNotExist) {
		t.Fatalf("written while the first day runs: %v", err)
	}
	l.Add(dec(2, 12, 0), 1, 1, 1)
	mustSave(t, l, path)
	before, err := os.ReadFile(DaysPath(path))
	if err != nil {
		t.Fatal(err)
	}
	l.Add(dec(2, 13, 0), 1, 1, 1)
	mustSave(t, l, path)
	if after, _ := os.ReadFile(DaysPath(path)); string(after) != string(before) {
		t.Fatalf("written again on the same day:\n%s", after)
	}
}

// The first run over an older host's totals takes the day they stand at.
func TestPastDaysFirstRunOverOldTotals(t *testing.T) {
	l, path := newDays(t, dec(8, 12, 0))
	l.Add(dec(8, 12, 0), 4, 5, 6)
	mustSave(t, l, path)
	wantDays(t, mustLoad(t, path, dec(9, 8, 0), 1), dec(9, 8, 0), PastDay{Date: "2026-12-08", KB: 9, Conn: 6})
	l = mustLoad(t, path, dec(8, 13, 0), 1) // or goes on with it
	l.Add(dec(8, 13, 0), 1, 0, 0)
	wantDays(t, l, dec(9, 8, 0), PastDay{Date: "2026-12-08", KB: 10, Conn: 6})
}

// The host died between the two files, either way round: the day is whole and entered once.
func TestPastDayNotEnteredTwice(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 10, 20, 3)
	mustSave(t, l, path)
	old, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	l.Add(dec(1, 23, 0), 1, 1, 1)
	l.Days(dec(2, 0, 1))
	mustSave(t, l, path)
	if err := os.WriteFile(path, old, 0o600); err != nil { // state.json is the one before
		t.Fatal(err)
	}
	day := PastDay{Date: "2026-12-01", KB: 32, Conn: 4}
	l = mustLoad(t, path, dec(2, 0, 2), 1)
	wantDays(t, l, dec(2, 0, 2), day)
	mustSave(t, l, path)
	wantDays(t, mustLoad(t, path, dec(2, 0, 3), 1), dec(2, 0, 3), day)
}

// The 30 days before today are shown, by date and not by count; an older one is gone from the page
// at once and from the file an hour later.
func TestPastDaysAreDroppedByDate(t *testing.T) {
	start := at(time.Local, 2026, 10, 1)
	l, path := newDays(t, start)
	for i := 0; i < 40; i++ {
		l.Add(start.AddDate(0, 0, i), int64(i+1), 0, 1)
		l.Days(start.AddDate(0, 0, i).Add(2 * time.Hour))
	}
	now := start.AddDate(0, 0, 40)
	got := l.Days(now)
	if len(got) != 30 || got[0].Date != "2026-10-11" || got[29].Date != "2026-11-09" {
		t.Fatalf("%d days, %+v", len(got), got)
	}
	if l.days[0].Date != "2026-10-10" {
		t.Fatalf("the file starts at %s", l.days[0].Date)
	}
	l.Days(now.Add(59 * time.Minute))
	if l.days[0].Date != "2026-10-10" {
		t.Fatal("deleted before the hour was over")
	}
	l.Days(now.Add(time.Hour))
	mustSave(t, l, path)
	if data, _ := os.ReadFile(DaysPath(path)); strings.Contains(string(data), "2026-10-10") || !strings.Contains(string(data), "2026-10-11") {
		t.Fatalf("after an hour the file holds\n%s", data)
	}
	// nothing shared for weeks: the days go as they get old, with no new one to push them out
	later := now.AddDate(0, 0, 28)
	wantDays(t, l, later, PastDay{Date: "2026-11-08", KB: 39, Conn: 1}, PastDay{Date: "2026-11-09", KB: 40, Conn: 1})
	l.Days(later.AddDate(0, 0, 5))
	l.Days(later.AddDate(0, 0, 5).Add(time.Hour))
	if len(l.days) != 0 {
		t.Fatalf("still kept: %+v", l.days)
	}
}

// A service that never runs for an hour deletes nothing by date, and the file still has an end.
func TestPastDaysFileHasAnEnd(t *testing.T) {
	start := at(time.Local, 2026, 1, 1)
	l, path := newDays(t, start)
	for i := 0; i < 100; i++ {
		now := start.AddDate(0, 0, i)
		l = mustLoad(t, path, now, 1)
		l.Add(now, 1, 1, 1)
		mustSave(t, l, path)
	}
	if len(l.days) != daysMost || l.days[daysMost-1].Date != "2026-04-10" {
		t.Fatalf("%d days kept: %+v", len(l.days), l.days)
	}
	if n := len(l.Days(start.AddDate(0, 0, 100))); n != 30 {
		t.Fatalf("%d days shown", n)
	}
}

// A clock set years ahead by mistake and put right within the hour costs nothing, a service start
// meanwhile included; the days after it are counted on their own dates, although the totals in
// state.json stay at the day furthest ahead.
func TestPastDaysClockFarAhead(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 1, 0, 1)
	l.Add(dec(2, 12, 0), 2, 0, 1)
	ahead := time.Date(2036, 6, 1, 12, 0, 0, 0, time.Local)
	l.Add(ahead, 100, 0, 1)
	wantDays(t, l, ahead.Add(30*time.Minute))
	mustSave(t, l, path)
	l = mustLoad(t, path, ahead.Add(50*time.Minute), 1)
	wantDays(t, l, ahead.Add(100*time.Minute))
	one, two := PastDay{Date: "2026-12-01", KB: 1, Conn: 1}, PastDay{Date: "2026-12-02", KB: 6, Conn: 2}
	l.Add(dec(2, 14, 0), 4, 0, 1)
	wantDays(t, l, dec(3, 1, 0), one, two)
	l.Add(dec(3, 12, 0), 8, 0, 1)
	three := PastDay{Date: "2026-12-03", KB: 8, Conn: 1}
	wantDays(t, l, dec(4, 12, 0), one, two, three)
	if s, _ := l.Snapshot(dec(4, 12, 0)); s.Day != "2036-06-01" || s.DayInKB != 112 {
		t.Fatalf("the totals moved back: %+v", s)
	}
	mustSave(t, l, path)
	wantDays(t, mustLoad(t, path, dec(4, 13, 0), 1), dec(4, 13, 0), one, two, three)
}

// A clock that stays far ahead for longer costs the days that are too old by it, never the chart:
// once it is put right, new days are kept again.
func TestPastDaysClockFarAheadForLong(t *testing.T) {
	l, _ := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 1, 0, 1)
	ahead := time.Date(2036, 6, 1, 12, 0, 0, 0, time.Local)
	l.Days(ahead)
	l.Days(ahead.Add(time.Hour))
	l.Add(dec(2, 12, 0), 2, 0, 1)
	wantDays(t, l, dec(3, 12, 0), PastDay{Date: "2026-12-02", KB: 2, Conn: 1})
}

// Two mistakes are two waits: the hour starts again once the clock has been right.
func TestPastDaysHourStartsAgain(t *testing.T) {
	l, _ := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 1, 0, 1)
	ahead := time.Date(2036, 6, 1, 12, 0, 0, 0, time.Local)
	l.Days(ahead)
	l.Days(ahead.Add(50 * time.Minute))
	one := PastDay{Date: "2026-12-01", KB: 1, Conn: 1}
	wantDays(t, l, dec(2, 12, 0), one)
	l.Days(ahead.Add(70 * time.Minute))
	l.Days(ahead.Add(2 * time.Hour))
	wantDays(t, l, dec(2, 13, 0), one)
}

// clockSet is t as time.Now would give it after the PC's clock was set on by d: Go's own clock in it
// stays. It writes to time.Time's first field, whose seconds start at bit 30.
func clockSet(t *testing.T, at time.Time, d time.Duration) time.Time {
	t.Helper()
	set := at
	*(*uint64)(unsafe.Pointer(&set)) += uint64(d/time.Second) << 30
	if set.Sub(at) != 0 || set.Round(0).Sub(at.Round(0)) != d {
		t.Fatalf("a time.Time is made differently now: %v from %v", set, at)
	}
	return set
}

// The hour is measured by a clock that setting the PC's does not move: two steps ahead within a
// moment are not an hour.
func TestPastDaysHourIsNotTheWallClocks(t *testing.T) {
	const years = 10 * 366 * 24 * time.Hour
	now := time.Now() // carries Go's own clock
	l, _ := newDays(t, now)
	l.Add(now, 1, 0, 1)
	l.Days(clockSet(t, now, years))
	l.Days(clockSet(t, now.Add(time.Minute), years+3*time.Hour))
	if len(l.days) != 1 {
		t.Fatal("deleted before the hour was over")
	}
	l.Days(clockSet(t, now.Add(time.Hour), years))
	if len(l.days) != 0 {
		t.Fatal("kept after the hour")
	}
}

// A clock far behind (an empty battery on the board) hides the days ahead of it and deletes none.
func TestPastDaysClockFarBehind(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 1, 0, 1)
	l.Add(dec(2, 12, 0), 2, 0, 1)
	mustSave(t, l, path)
	behind := time.Date(2015, 1, 1, 0, 0, 0, 0, time.Local)
	l = mustLoad(t, path, behind, 1)
	l.Add(behind, 16, 0, 1)
	wantDays(t, l, behind.Add(3*time.Hour))
	mustSave(t, l, path)
	l = mustLoad(t, path, dec(3, 12, 0), 1)
	wantDays(t, l, dec(3, 12, 0), PastDay{Date: "2026-12-01", KB: 1, Conn: 1}, PastDay{Date: "2026-12-02", KB: 2, Conn: 1})
}

// The clock goes back or forward an hour at midnight or in the night, in zones that do each: every
// report counts on the date the clock shows, none is lost and none counted twice.
func TestPastDaysWhenTheClocksChange(t *testing.T) {
	for _, c := range []struct {
		zone  string
		from  time.Time // UTC: an hour before the change's day is reached
		hours int
		want  []PastDay
	}{
		// Sydney: the 5th has 25 hours, 02:00 comes twice; the 4th of October has 23
		{"Australia/Sydney", time.Date(2026, 4, 3, 13, 0, 0, 0, time.UTC), 24 + 25, []PastDay{{"2026-04-04", 24, 24}, {"2026-04-05", 25, 25}}},
		{"Australia/Sydney", time.Date(2026, 10, 2, 14, 0, 0, 0, time.UTC), 24 + 23, []PastDay{{"2026-10-03", 24, 24}, {"2026-10-04", 23, 23}}},
		// Havana: 01:00 goes back to 00:00, and 00:00 goes to 01:00, so that day has no midnight
		{"America/Havana", time.Date(2025, 11, 1, 4, 0, 0, 0, time.UTC), 24 + 25, []PastDay{{"2025-11-01", 24, 24}, {"2025-11-02", 25, 25}}},
		{"America/Havana", time.Date(2025, 3, 8, 5, 0, 0, 0, time.UTC), 24 + 23, []PastDay{{"2025-03-08", 24, 24}, {"2025-03-09", 23, 23}}},
		// Santiago: midnight goes back to 23:00 of the same day
		{"America/Santiago", time.Date(2025, 4, 5, 3, 0, 0, 0, time.UTC), 25 + 24, []PastDay{{"2025-04-05", 25, 25}, {"2025-04-06", 24, 24}}},
	} {
		loc := zone(t, c.zone)
		now := c.from.In(loc)
		l, path := newDays(t, now)
		for i := 0; i < c.hours; i++ {
			l.Add(now.Add(30*time.Minute), 1, 0, 1)
			mustSave(t, l, path)
			l = mustLoad(t, path, now.Add(31*time.Minute), 1) // a restart each hour changes nothing
			now = now.Add(time.Hour)
		}
		if got := l.Days(now); !reflect.DeepEqual(got, c.want) {
			t.Errorf("%s from %s:\n got %+v\nwant %+v", c.zone, c.from, got, c.want)
		}
	}
}

// The oldest day shown is 30 dates back across a clock change, also where a day has no midnight.
func TestPastDaysFromAcrossAClockChange(t *testing.T) {
	havana := zone(t, "America/Havana")
	for _, c := range []struct {
		now  time.Time
		want string
	}{
		{time.Date(2025, 4, 8, 0, 0, 0, 0, havana), "2025-03-09"},
		{time.Date(2025, 4, 8, 23, 59, 0, 0, havana), "2025-03-09"},
		{time.Date(2025, 12, 2, 0, 0, 0, 0, havana), "2025-11-02"},
		{time.Date(2028, 3, 30, 12, 0, 0, 0, time.UTC), "2028-02-29"},
	} {
		if got := daysFrom(c.now); got != c.want {
			t.Errorf("at %s: from %s, want %s", c.now, got, c.want)
		}
	}
}

// The PC sleeps over midnight, or over several days: what was counted before it slept is that
// day's, and what the first report after it says counts on the day it woke.
func TestPastDaysAsleepOverMidnight(t *testing.T) {
	l, path := newDays(t, dec(1, 22, 0))
	l.Add(dec(1, 22, 0), 5, 5, 2)
	l.Ended(3) // ended before the sleep, not in a report yet
	l.Add(dec(2, 7, 0), 1, 1, 3)
	one := PastDay{Date: "2026-12-01", KB: 10, Conn: 2}
	wantDays(t, l, dec(2, 7, 0), one)
	if s, _ := l.Shown(dec(2, 7, 0)); s.DayConn != 3 {
		t.Fatalf("today shows %d connections", s.DayConn)
	}
	mustSave(t, l, path)
	two := PastDay{Date: "2026-12-02", KB: 2, Conn: 3}
	wantDays(t, l, dec(6, 7, 0), one, two)
	// asleep for longer than the days are kept: hidden at once, deleted an hour after it woke
	woke := dec(1, 7, 0).AddDate(0, 3, 0)
	wantDays(t, l, woke)
	if len(l.days) != 2 {
		t.Fatalf("deleted at once: %+v", l.days)
	}
	mustSave(t, l, path)
	l.Days(woke.Add(time.Hour))
	if len(l.days) != 0 {
		t.Fatalf("still kept: %+v", l.days)
	}
	mustSave(t, l, path)
	if l = mustLoad(t, path, woke.Add(time.Hour), 1); len(l.days) != 0 {
		t.Fatalf("still in the file: %+v", l.days)
	}
}

// After a clock that was ahead, state.json counts every day until then into one. That one day's entry
// is still only what was shared on it, with a restart each morning too.
func TestPastDaysAfterAClockAhead(t *testing.T) {
	for _, restart := range []bool{false, true} {
		l, path := newDays(t, dec(1, 8, 0))
		l.Add(dec(20, 8, 0), 5, 0, 1) // the wrong clock, for one report
		mustSave(t, l, path)
		var want []PastDay
		for d := 1; d <= 25; d++ {
			if restart {
				l = mustLoad(t, path, dec(d, 8, 0), 1)
			}
			l.Add(dec(d, 9, 0), 100, 0, 1)
			mustSave(t, l, path)
			l.Add(dec(d, 10, 0), 100, 0, 1)
			mustSave(t, l, path)
			want = append(want, PastDay{Date: dec(d, 0, 0).Format(dayLayout), KB: 200, Conn: 2})
		}
		want[19].KB, want[19].Conn = 205, 3 // and what the wrong clock counted there
		if restart {
			l = mustLoad(t, path, dec(26, 8, 0), 1)
		}
		wantDays(t, l, dec(26, 8, 0), want...)
		if s, _ := l.Snapshot(dec(26, 8, 0)); s.MonthInKB != 25*200+5 {
			t.Fatalf("the month: %+v", s)
		}
	}
}

// Once state.json's day is over, the file is written when a day ends again, not at each save.
func TestPastDaysWrittenLessAgainAfterAClockAhead(t *testing.T) {
	l, path := newDays(t, dec(1, 8, 0))
	l.Add(dec(2, 8, 0), 1, 0, 1)
	l.Add(dec(1, 9, 0), 1, 0, 1)
	l.Add(dec(3, 8, 0), 1, 0, 1)
	mustSave(t, l, path)
	before, err := os.ReadFile(DaysPath(path))
	if err != nil {
		t.Fatal(err)
	}
	l = mustLoad(t, path, dec(3, 9, 0), 1)
	l.Add(dec(3, 9, 0), 1, 0, 1)
	mustSave(t, l, path)
	if after, _ := os.ReadFile(DaysPath(path)); string(after) != string(before) {
		t.Fatalf("written again on the same day:\n%s", after)
	}
	wantDays(t, mustLoad(t, path, dec(4, 9, 0), 1), dec(4, 9, 0), PastDay{"2026-12-01", 1, 1}, PastDay{"2026-12-02", 1, 1}, PastDay{"2026-12-03", 2, 2})
}

// state.json is lost during a day whose first part is in past-days.json: the day is both parts,
// however often the service starts.
func TestPastDaysStateLostDuringADay(t *testing.T) {
	l, path := newDays(t, dec(1, 8, 0))
	l.Add(dec(1, 8, 0), 1, 0, 1)
	l.Add(dec(2, 8, 0), 500, 0, 5)
	mustSave(t, l, path)
	if err := os.Remove(path); err != nil {
		t.Fatal(err)
	}
	l = mustLoad(t, path, dec(2, 9, 0), 1)
	l.Add(dec(2, 9, 0), 400, 0, 4)
	mustSave(t, l, path)
	l = mustLoad(t, path, dec(2, 10, 0), 1)
	l.Add(dec(2, 10, 0), 30, 0, 3)
	mustSave(t, l, path)
	wantDays(t, mustLoad(t, path, dec(3, 8, 0), 1), dec(3, 8, 0), PastDay{"2026-12-01", 1, 1}, PastDay{"2026-12-02", 930, 12})
}

// Weeks counted by a clock a year ahead do not keep the real days out, however short the runs.
func TestPastDaysManyAhead(t *testing.T) {
	l, path := newDays(t, dec(1, 8, 0))
	for i := 0; i < 70; i++ {
		l.Add(dec(1, 8, 0).AddDate(1, 0, i), 1, 0, 1)
	}
	mustSave(t, l, path)
	for i := 0; i < 40; i++ {
		now := dec(1, 8, 0).AddDate(0, 0, i)
		l = mustLoad(t, path, now, 1)
		if n := len(l.Days(now)); n != min(i, 30) {
			t.Fatalf("%d real days shown after %d", n, i)
		}
		l.Add(now, 1, 0, 1)
		mustSave(t, l, path)
	}
}

// A clock that starts years behind, in a full file and with runs too short to delete old days by
// date, costs none of the days shown.
func TestPastDaysFullAndTheClockStartsBehind(t *testing.T) {
	l, path := newDays(t, dec(1, 8, 0))
	day := func(i int) time.Time { return dec(1, 8, 0).AddDate(0, 0, i) }
	for i := 0; i < 80; i++ {
		if i >= 70 { // the clock is put right after one report
			behind := time.Date(2020, 1, 1, 0, 0, 0, 0, time.Local)
			l = mustLoad(t, path, behind, 1)
			l.Add(behind, 1, 0, 1)
			mustSave(t, l, path)
		} else {
			l = mustLoad(t, path, day(i), 1)
		}
		l.Add(day(i), 1, 0, 1)
		mustSave(t, l, path)
	}
	if n := len(l.Days(day(80))); n != 30 {
		t.Fatalf("%d days shown, want 30", n)
	}
}

// A day in state.json that is no date is damage, so its count is lost; neither it nor a clock in the
// year 10000 ever reaches the file, which could not be read again.
func TestPastDaysNoSuchDate(t *testing.T) {
	l, path := newDays(t, dec(1, 8, 0))
	l.Add(dec(1, 8, 0), 1, 0, 1)
	l.Add(dec(2, 8, 0), 2, 0, 1)
	mustSave(t, l, path)
	data, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	bad := strings.Replace(string(data), "2026-12-02", "2026-19-02", 1)
	if err := os.WriteFile(path, []byte(bad), 0o600); err != nil {
		t.Fatal(err)
	}
	for i := 0; i < 3; i++ {
		if l, err = LoadLedger(path, dec(3, 8+i, 0), 0, 1); l.Lost() != (i == 0) {
			t.Fatalf("load %d: lost %v, %v", i+1, l.Lost(), err)
		}
		l.LetGo()
		l.Add(dec(3, 8+i, 0), 4, 0, 1)
		l.Add(time.Date(10000, 2, 1, 0, i, 0, 0, time.Local), 8, 0, 1)
		mustSave(t, l, path)
	}
	wantDays(t, mustLoad(t, path, dec(4, 8, 0), 1), dec(4, 8, 0), PastDay{"2026-12-01", 1, 1}, PastDay{"2026-12-02", 2, 1}, PastDay{"2026-12-03", 36, 6})
}

// Travel west over midnight: the date comes again and its entry goes on.
func TestPastDaysTimeZoneChange(t *testing.T) {
	syd, la := zone(t, "Australia/Sydney"), zone(t, "America/Los_Angeles")
	l, path := newDays(t, at(syd, 2026, 12, 9))
	l.Add(at(syd, 2026, 12, 9), 1, 0, 1)
	l.Add(at(syd, 2026, 12, 10), 2, 0, 1)
	mustSave(t, l, path)
	l = mustLoad(t, path, at(syd, 2026, 12, 10).Add(time.Hour).In(la), 1) // the 9th there
	l.Add(at(syd, 2026, 12, 10).Add(time.Hour).In(la), 4, 0, 1)
	mustSave(t, l, path)
	l = mustLoad(t, path, at(syd, 2026, 12, 10).Add(2*time.Hour).In(la), 1)
	l.Add(at(la, 2026, 12, 10), 8, 0, 1)
	mustSave(t, l, path)
	l = mustLoad(t, path, at(la, 2026, 12, 10).Add(time.Hour), 1)
	wantDays(t, l, at(la, 2026, 12, 11), PastDay{Date: "2026-12-09", KB: 5, Conn: 2}, PastDay{Date: "2026-12-10", KB: 10, Conn: 2})
}

// The connections kept when the service stops are in the day too.
func TestPastDaysCountWhatAStopKeeps(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Ended(2)
	l.Keep(dec(1, 12, 0), 2)
	mustSave(t, l, path)
	one := PastDay{Date: "2026-12-01", Conn: 2}
	wantDays(t, l, dec(2, 12, 0), one)
	wantDays(t, mustLoad(t, path, dec(2, 12, 0), 1), dec(2, 12, 0), one)
}

// A day's entry is what the page showed as that day's totals: the rounding to whole KB is the same.
func TestPastDayIsWhatTodayShowed(t *testing.T) {
	l, _ := newDays(t, dec(1, 12, 0))
	for i := 0; i < 50; i++ {
		l.AddBytes(dec(1, 12, i), 333, 1501, 1)
	}
	s, _ := l.Snapshot(dec(1, 23, 0))
	wantDays(t, l, dec(2, 0, 0), PastDay{Date: "2026-12-01", KB: s.DayInKB + s.DayOutKB, Conn: 50})
}

// A new CapDay, a cap and new months leave the days alone, and the days leave the cap alone.
func TestPastDaysAndTheCap(t *testing.T) {
	l, _ := newDays(t, dec(1, 12, 0))
	l.SetCap(dec(1, 12, 0), 1, 1)
	l.SetSpread(true)
	l.Add(dec(1, 12, 0), 40000, 0, 1)
	if l.CapHit(dec(1, 12, 0)) != CapDay {
		t.Fatal("the day's allowance is not reached")
	}
	if l.CapHit(dec(2, 0, 0)) != CapNone {
		t.Fatal("the new day has no allowance")
	}
	l.SetCap(dec(2, 12, 0), 1, 15)
	day := PastDay{Date: "2026-12-01", KB: 40000, Conn: 1}
	wantDays(t, l, dec(16, 12, 0), day)
}

// A file that cannot be used starts the chart again and is written over; the error says so, and
// the totals are unaffected.
func TestPastDaysFileUnusable(t *testing.T) {
	good := `{"date": "2026-12-01", "kb": 1, "connections": 1}`
	for name, data := range map[string]string{
		"empty":        "",
		"cut short":    `{"version": 1, "days": [`,
		"a new field":  `{"version": 1, "days": [], "x": 1}`,
		"version 0":    `{"version": 0, "days": []}`,
		"no such date": `{"version": 1, "days": [{"date": "2026-02-30", "kb": 1, "connections": 1}]}`,
		"a time":       `{"version": 1, "days": [{"date": "2026-12-01T10", "kb": 1, "connections": 1}]}`,
		"below zero":   `{"version": 1, "days": [{"date": "2026-12-01", "kb": -1, "connections": 1}]}`,
		"conn below":   `{"version": 1, "days": [{"date": "2026-12-01", "kb": 1, "connections": -1}]}`,
		"too large":    `{"version": 1, "days": [{"date": "2026-12-01", "kb": 9007199254740993, "connections": 1}]}`,
		"no such own":  `{"version": 1, "ownTo": "2026-19-02", "days": []}`,
		"twice":        `{"version": 1, "days": [` + good + `,` + good + `]}`,
		"out of order": `{"version": 1, "days": [{"date": "2026-12-02", "kb": 1, "connections": 1},` + good + `]}`,
		"too long":     `{"version": 1, "days": []}` + strings.Repeat(" ", pastMaxSize),
	} {
		l, path := newDays(t, dec(5, 12, 0))
		l.Add(dec(5, 12, 0), 1, 2, 3)
		mustSave(t, l, path)
		damage := func() {
			if err := os.WriteFile(DaysPath(path), []byte(data), 0o600); err != nil {
				t.Fatal(err)
			}
		}
		damage()
		l, _ = LoadLedger(path, dec(5, 13, 0), 0, 1)
		mustSave(t, l, path)
		mustLoad(t, path, dec(5, 14, 0), 1) // written over on the same day too
		damage()
		l, err := LoadLedger(path, dec(6, 12, 0), 0, 1)
		if err == nil || !strings.Contains(err.Error(), "past days") || errors.Is(err, errPastUnread) || errors.Is(err, errPastNewer) {
			t.Errorf("%s: error %v", name, err)
		}
		day := PastDay{Date: "2026-12-05", KB: 3, Conn: 3}
		wantDays(t, l, dec(6, 12, 0), day)
		if s, _ := l.Snapshot(dec(6, 12, 0)); s.MonthConn != 3 {
			t.Errorf("%s: the totals: %+v", name, s)
		}
		mustSave(t, l, path)
		wantDays(t, mustLoad(t, path, dec(6, 13, 0), 1), dec(6, 13, 0), day)
	}
}

// A newer host's file stays as it is, whatever this one counts.
func TestPastDaysNewerFileIsLeftAlone(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	const newer = `{"version": 2, "days": [], "more": true}`
	if err := os.WriteFile(DaysPath(path), []byte(newer), 0o600); err != nil {
		t.Fatal(err)
	}
	l, err := LoadLedger(path, dec(1, 12, 0), 0, 1)
	if !errors.Is(err, errPastNewer) || !strings.Contains(err.Error(), "the past days were written by a newer version") {
		t.Fatalf("error %v", err)
	}
	l.Add(dec(1, 12, 0), 1, 1, 1)
	l.Days(dec(2, 12, 0))
	mustSave(t, l, path)
	if data, _ := os.ReadFile(DaysPath(path)); string(data) != newer {
		t.Fatalf("the file was changed:\n%s", data)
	}
}

// A file that is there and cannot be read (here a folder in its place) is not written over and not
// a failed save. Once it can be read, its days and the ones counted meanwhile are together. The
// host says each of the two once.
func TestPastDaysUnreadFileIsNotWrittenOver(t *testing.T) {
	now := dec(3, 12, 0)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	h.lastSummary = now
	path := h.statePath()
	l := mustLoad(t, path, dec(1, 12, 0), 1)
	l.Add(dec(1, 12, 0), 1, 0, 1)
	l.Add(dec(2, 12, 0), 2, 0, 1)
	l.Add(dec(3, 11, 0), 4, 0, 1)
	mustSave(t, l, path)
	away := DaysPath(path) + ".away"
	if err := errors.Join(os.Rename(DaysPath(path), away), os.Mkdir(DaysPath(path), 0o700)); err != nil {
		t.Fatal(err)
	}
	out := logTo(t)
	var err error
	h.ledger, err = LoadLedger(path, now, 0, 1)
	if !errors.Is(err, errPastUnread) {
		t.Fatalf("LoadLedger: %v", err)
	}
	log.Printf("host: %v", err) // as NewHost says it
	h.ledger.Add(now, 8, 0, 1)
	h.saveTotals(true)
	now = dec(4, 12, 0)
	h.ledger.Add(now, 16, 0, 1)
	h.saveTotals(true)
	h.saveTotals(true)
	if n := strings.Count(out.String(), "past days"); n != 1 || strings.Contains(out.String(), "could not save") {
		t.Fatalf("while it cannot be read, want one line:\n%s", out)
	}
	if err := errors.Join(os.Remove(DaysPath(path)), os.Rename(away, DaysPath(path))); err != nil {
		t.Fatal(err)
	}
	h.saveTotals(true)
	h.saveTotals(true)
	if n := strings.Count(out.String(), "the past days can be read again"); n != 1 {
		t.Fatalf("read again is said %d times:\n%s", n, out)
	}
	now = dec(5, 12, 0)
	wantDays(t, mustLoad(t, path, now, 1), now, PastDay{"2026-12-01", 1, 1}, PastDay{"2026-12-02", 2, 1}, PastDay{"2026-12-03", 12, 2}, PastDay{"2026-12-04", 16, 1})
}

// folderAt makes a folder that is not empty at path, so that nothing can delete or replace it, and
// returns what takes it away.
func folderAt(t *testing.T, path string) (back func()) {
	t.Helper()
	if err := os.MkdirAll(filepath.Join(path, "held"), 0o700); err != nil {
		t.Fatal(err)
	}
	return func() {
		if err := os.RemoveAll(path); err != nil {
			t.Fatal(err)
		}
	}
}

// unreadable puts a folder in the file's place, and returns what puts the file back.
func unreadable(t *testing.T, path string) (back func()) {
	t.Helper()
	away := path + ".away"
	if err := errors.Join(os.Rename(path, away), os.Mkdir(path, 0o700)); err != nil {
		t.Fatal(err)
	}
	return func() {
		if err := errors.Join(os.Remove(path), os.Rename(away, path)); err != nil {
			t.Fatal(err)
		}
	}
}

// After a clock that was ahead, a start that cannot read the file does not take state.json's day,
// which holds every day's traffic, for that one day, whether it is that day already or not.
func TestPastDaysUnreadAfterAClockAhead(t *testing.T) {
	for _, unread := range []int{10, 20} {
		l, path := newDays(t, dec(1, 8, 0))
		l.Add(dec(20, 8, 0), 5, 0, 1) // the wrong clock, for one report
		mustSave(t, l, path)
		var want []PastDay
		for d := 1; d <= 22; d++ {
			back := func() {}
			if d == unread {
				back = unreadable(t, DaysPath(path))
			}
			l, err := LoadLedger(path, dec(d, 8, 0), 0, 1)
			if errors.Is(err, errPastUnread) != (d == unread) {
				t.Fatalf("day %d: %v", d, err)
			}
			l.Add(dec(d, 9, 0), 100, 0, 1)
			mustSave(t, l, path)
			back()
			l.Add(dec(d, 10, 0), 100, 0, 1)
			mustSave(t, l, path)
			want = append(want, PastDay{Date: dec(d, 0, 0).Format(dayLayout), KB: 200, Conn: 2})
		}
		want[19].KB, want[19].Conn = 205, 3
		wantDays(t, mustLoad(t, path, dec(23, 8, 0), 1), dec(23, 8, 0), want...)
	}
}

// A day partly in the file, as after a lost state.json, and partly counted while the file cannot be
// read, is both parts.
func TestPastDaysUnreadDayIsTheSum(t *testing.T) {
	l, path := newDays(t, dec(1, 8, 0))
	l.Add(dec(1, 8, 0), 1, 0, 1)
	l.Add(dec(2, 8, 0), 500, 0, 5)
	mustSave(t, l, path)
	if err := os.Remove(path); err != nil {
		t.Fatal(err)
	}
	back := unreadable(t, DaysPath(path))
	l, err := LoadLedger(path, dec(2, 9, 0), 0, 1)
	if !errors.Is(err, errPastUnread) {
		t.Fatal(err)
	}
	l.Add(dec(2, 9, 0), 40, 0, 4)
	mustSave(t, l, path)
	back()
	mustSave(t, l, path)
	wantDays(t, mustLoad(t, path, dec(3, 8, 0), 1), dec(3, 8, 0), PastDay{"2026-12-01", 1, 1}, PastDay{"2026-12-02", 540, 9})
}

// The host dies just after midnight, with the new day in past-days.json and not yet in state.json:
// the day keeps what the file had of it, through a second start too.
func TestPastDaysDiedBetweenTheFiles(t *testing.T) {
	l, path := newDays(t, dec(1, 8, 0))
	l.Add(dec(1, 8, 0), 10, 0, 1)
	mustSave(t, l, path)
	old, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	l.Add(dec(2, 0, 1), 50, 0, 1)
	mustSave(t, l, path)
	if err := os.WriteFile(path, old, 0o600); err != nil {
		t.Fatal(err)
	}
	l = mustLoad(t, path, dec(2, 0, 2), 1)
	mustSave(t, l, path)
	l.Add(dec(2, 9, 0), 510, 0, 2)
	mustSave(t, l, path)
	wantDays(t, mustLoad(t, path, dec(3, 8, 0), 1), dec(3, 8, 0), PastDay{"2026-12-01", 10, 1}, PastDay{"2026-12-02", 560, 3})
}

// A write that fails is said and tried again, and state.json is still written.
func TestPastDaysWriteIsRetried(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), 1, 0, 1)
	l.Days(dec(2, 12, 0))
	if err := os.Mkdir(DaysPath(path), 0o700); err != nil {
		t.Fatal(err)
	}
	if err := l.Save(path, true); err == nil || !strings.Contains(err.Error(), "the past days") {
		t.Fatalf("error %v", err)
	}
	if _, err := os.Stat(path); err != nil {
		t.Fatalf("state.json: %v", err)
	}
	if err := os.Remove(DaysPath(path)); err != nil {
		t.Fatal(err)
	}
	mustSave(t, l, path)
	wantDays(t, mustLoad(t, path, dec(2, 13, 0), 1), dec(2, 13, 0), PastDay{Date: "2026-12-01", KB: 1, Conn: 1})
}

func TestPastDaysCountsDoNotOverflow(t *testing.T) {
	l, path := newDays(t, dec(1, 12, 0))
	l.Add(dec(1, 12, 0), math.MaxInt64, math.MaxInt64, math.MaxInt64)
	l.Add(dec(1, 13, 0), 1, 1, 1)
	day := PastDay{Date: "2026-12-01", KB: pastMaxCount, Conn: pastMaxCount}
	wantDays(t, l, dec(2, 12, 0), day)
	if err := l.writeDays(path, mustData(t, l)); err != nil {
		t.Fatal(err)
	}
	if got, err := readDays(DaysPath(path)); err != nil || !reflect.DeepEqual(got.Days, []PastDay{day}) {
		t.Fatalf("%+v, %v", got, err)
	}
}

func mustData(t *testing.T, l *Ledger) []byte {
	t.Helper()
	data, err := l.daysData()
	if err != nil || data == nil {
		t.Fatalf("data %q, %v", data, err)
	}
	return data
}

func TestMetricsPastDays(t *testing.T) {
	now := dec(10, 12, 0)
	hc, up := testCollector(now)
	hc.now = func() time.Time { return now }
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	hc.ledger.Add(now, 30, 70, 2)
	if _, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics"); strings.Contains(page, "past_day") {
		t.Fatalf("past days before one is over:\n%s", page)
	}
	now = dec(11, 0, 0)
	hc.ledger.Add(now, 1, 1, 1)
	now = dec(12, 0, 0)
	code, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics")
	if code != 200 {
		t.Fatalf("status %d", code)
	}
	for _, w := range []string{
		`sgc_snowflake_past_day_kb{day="2026-12-10"} 100`,
		`sgc_snowflake_past_day_connections{day="2026-12-10"} 2`,
		`sgc_snowflake_past_day_kb{day="2026-12-11"} 2`,
		`sgc_snowflake_past_day_connections{day="2026-12-11"} 1`,
	} {
		if !strings.Contains(page, w+"\n") {
			t.Errorf("the page lacks %q", w)
		}
	}
	if n := strings.Count(page, "\nsgc_snowflake_past_day_"); n != 4 {
		t.Errorf("%d lines of past days, want 4", n)
	}
}
