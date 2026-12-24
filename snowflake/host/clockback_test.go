// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"testing"
	"time"
)

// A clock that was ahead or is behind (clockback.go; PuddleJumper#318). The totals count IPv4 and
// IPv6 together, so there is one case for both.

// clockPC is a PC with a data limit of 1 GB from the 1st, whose clock says what the test says. With
// restart, the service starts again before each reading.
type clockPC struct {
	t       *testing.T
	path    string
	l       *Ledger
	restart bool
	capDay  int
}

func newClockPC(t *testing.T, first time.Time, restart bool) *clockPC {
	p := &clockPC{t: t, path: filepath.Join(t.TempDir(), "state.json"), restart: restart, capDay: 1}
	p.load(first)
	if err := errors.Join(p.l.RecordSince(p.path), p.l.Save(p.path, false)); err != nil {
		t.Fatal(err)
	}
	return p
}

func (p *clockPC) load(now time.Time) {
	p.t.Helper()
	l, err := LoadLedger(p.path, now, 1, p.capDay)
	if err != nil {
		p.t.Fatal(err)
	}
	p.l = l
}

// at is one reading of the clock, with this many KB counted.
func (p *clockPC) at(now time.Time, kb int64) {
	p.t.Helper()
	if p.restart {
		p.load(now)
	}
	p.l.Add(now, kb, 0, min(kb, 1))
	if err := errors.Join(p.l.RecordSince(p.path), p.l.Save(p.path, false)); err != nil {
		p.t.Fatal(err)
	}
}

func (p *clockPC) want(now time.Time, reached bool, period, day string, monthKB int64) {
	p.t.Helper()
	got := p.l.CapReached(now)
	s, _ := p.l.Snapshot(now)
	start := time.Unix(s.PeriodStart, 0).In(now.Location()).Format(dayLayout)
	if got != reached || start != period || s.Day != day || s.MonthInKB != monthKB {
		p.t.Fatalf("at %s: limit reached %v, period %s, day %s, %d KB; want %v, %s, %s, %d",
			now.Format("2006-01-02 15:04"), got, start, s.Day, s.MonthInKB, reached, period, day, monthKB)
	}
}

func june(d, h int) time.Time { return time.Date(2026, 6, d, h, 0, 0, 0, time.Local) }

func bothWays(t *testing.T, f func(t *testing.T, restart bool)) {
	t.Run("running", func(t *testing.T) { f(t, false) })
	t.Run("restarted", func(t *testing.T) { f(t, true) })
}

// A clock set ahead and put right holds a used limit to the end of the real month and no longer, and
// what the real month had before counts too.
func TestAClockThatWasAheadHoldsTheLimitForTheRealMonthOnly(t *testing.T) {
	for name, ahead := range map[string]time.Time{
		"one month":  time.Date(2026, 7, 10, 12, 0, 0, 0, time.Local),
		"six months": time.Date(2026, 12, 3, 12, 0, 0, 0, time.Local),
		"ten years":  time.Date(2036, 1, 1, 0, 0, 0, 0, time.Local),
	} {
		t.Run(name, func(t *testing.T) {
			bothWays(t, func(t *testing.T, restart bool) {
				p := newClockPC(t, june(1, 8), restart)
				for d := 1; d <= 5; d++ {
					p.at(june(d, 9), 10_000)
				}
				p.at(ahead, 700_000)
				p.at(ahead.Add(2*24*time.Hour), 300_000) // two days with the wrong clock
				p.want(ahead.Add(2*24*time.Hour), true, ahead.Format("2006-01")+"-01", ahead.AddDate(0, 0, 2).Format(dayLayout), 1_000_000)
				p.at(june(7, 10), 0) // put right
				p.want(june(7, 11), true, ahead.Format("2006-01")+"-01", ahead.AddDate(0, 0, 2).Format(dayLayout), 1_000_000)
				p.at(june(8, 10), 0)
				p.at(june(9, 9), 0) // not two whole days yet
				p.want(june(9, 9), true, ahead.Format("2006-01")+"-01", ahead.AddDate(0, 0, 2).Format(dayLayout), 1_000_000)
				p.at(june(9, 10), 0)
				p.want(june(9, 10), true, "2026-06-01", "2026-06-09", 1_050_000)
				if !p.l.TakeFollowed() || p.l.TakeFollowed() {
					t.Fatal("the host is not told once")
				}
				wantPast(t, p.l, june(9, 11)) // June is the running month again
				p.at(june(30, 23), 0)
				p.want(june(30, 23), true, "2026-06-01", "2026-06-30", 1_050_000)
				july := time.Date(2026, 7, 1, 0, 0, 0, 0, time.Local)
				p.at(july, 0)
				p.want(july, false, "2026-07-01", "2026-07-01", 0)
				wantPast(t, p.l, july, PastMonth{From: "2026-06-01", To: "2026-06-30", InKB: 1_050_000, Conn: 7})
				if p.l.Since() != june(1, 8).Unix() {
					t.Fatalf("counted since %d, want %d", p.l.Since(), june(1, 8).Unix())
				}
			})
		})
	}
}

// Put right at the end of a month: the next month has what was shared in it, not zero and not the lot.
func TestAClockPutRightJustBeforeTheMonthEnds(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(20, 8), restart)
		p.at(time.Date(2026, 9, 9, 12, 0, 0, 0, time.Local), 300_000)
		p.at(june(30, 10), 50_000)
		p.at(june(31, 9), 200_000) // 1 July
		p.at(june(32, 9), 100_000)
		p.at(june(32, 10), 0)
		p.want(june(32, 10), false, "2026-07-01", "2026-07-02", 300_000)
		if s, _ := p.l.Snapshot(june(32, 10)); s.DayInKB+s.DayOutKB != 100_000 || s.MonthConn != 2 {
			t.Fatalf("the day and the month's connections: %+v", s)
		}
		wantPast(t, p.l, june(32, 10), PastMonth{From: "2026-06-20", To: "2026-06-30", InKB: 350_000, Conn: 2})
	})
}

// A clock that goes back within one month: the month was never left, and only the day follows.
func TestADayThatWasAheadFollows(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(5, 8), restart)
		p.at(june(5, 9), 10_000)
		p.at(june(25, 8), 40_000) // over a thirtieth of 1 GB
		p.at(june(5, 10), 0)
		p.at(june(6, 10), 0)
		p.at(june(7, 9), 5_000)
		p.l.SetSpread(true)
		if p.l.CapHit(june(7, 9)) != CapDay {
			t.Fatal("the day's share came back too soon")
		}
		p.at(june(7, 10), 0)
		p.l.SetSpread(true)
		if hit := p.l.CapHit(june(7, 10)); hit != CapNone {
			t.Fatalf("still held two days later: %d", hit)
		}
		p.want(june(7, 10), false, "2026-06-01", "2026-06-07", 55_000)
		if s, _ := p.l.Snapshot(june(7, 10)); s.DayInKB+s.DayOutKB != 5_000 {
			t.Fatalf("today: %+v", s)
		}
	})
}

// Every month counted under a wrong date comes back into the real one, also with another CapDay since.
func TestEveryWrongMonthComesBack(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 8), restart)
		p.at(june(5, 9), 100_000)
		at := func(m time.Month, d int) time.Time { return time.Date(2026, m, d, 9, 0, 0, 0, time.Local) }
		p.at(at(8, 30), 200_000)
		p.at(at(8, 31), 300_000)
		p.at(at(9, 3), 100_000) // off on the first two days of the month
		p.at(june(8, 9), 0)
		p.at(june(9, 9), 0)
		p.at(june(10, 9), 0)
		p.want(june(10, 9), false, "2026-06-01", "2026-06-10", 700_000)
		p.at(at(9, 1), 0) // the real one: nothing of the wrong ones is left in it
		wantPast(t, p.l, at(9, 1), PastMonth{From: "2026-06-01", To: "2026-06-30", InKB: 700_000, Conn: 4})
	})
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 8), restart)
		p.at(june(25, 9), 100_000)
		p.at(june(26, 9), 800_000)
		wrong := time.Date(2026, 9, 9, 9, 0, 0, 0, time.Local)
		p.at(wrong, 50_000)
		p.capDay = 20
		p.l.SetCap(wrong, 1, 20)
		p.at(wrong.Add(time.Hour), 0)
		p.at(june(27, 9), 0)
		p.at(june(28, 9), 0)
		p.at(june(29, 9), 0)
		p.want(june(29, 9), false, "2026-06-20", "2026-06-29", 950_000)
	})
}

// A second wrong date during the wait is no time that has passed, and the wait starts anew.
func TestASecondWrongDateDoesNotEndTheWait(t *testing.T) {
	september := time.Date(2026, 9, 9, 10, 0, 0, 0, time.Local)
	for name, second := range map[string]time.Time{
		"in a later month":  time.Date(2026, 7, 20, 11, 0, 0, 0, time.Local),
		"in the same month": june(20, 11),
		"two days on":       june(7, 11),
	} {
		t.Run(name, func(t *testing.T) {
			bothWays(t, func(t *testing.T, restart bool) {
				p := newClockPC(t, june(1, 9), restart)
				p.at(june(5, 9), 900_000)
				p.at(september, 20_000)
				p.at(june(5, 10), 0)
				p.at(second, 1_000)
				p.want(second, false, "2026-09-01", "2026-09-09", 21_000)
				p.at(june(5, 12), 0)
				p.at(june(6, 12), 0)
				p.at(june(7, 11), 0)
				p.want(june(7, 11), false, "2026-09-01", "2026-09-09", 21_000)
				p.at(june(7, 12), 0)
				p.want(june(7, 12), false, "2026-06-01", "2026-06-07", 921_000)
			})
		})
	}
}

// A second wrong date at the end of the wait is not followed for a day, however long it was before.
func TestASecondWrongDateLateInTheWait(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 9), restart)
		p.at(june(5, 9), 900_000)
		p.at(time.Date(2026, 9, 9, 10, 0, 0, 0, time.Local), 20_000)
		p.at(june(5, 10), 0)
		p.at(june(6, 10), 0)
		p.at(june(7, 9), 0) // 47 hours
		for h := 0; h < 24; h += 5 {
			p.at(time.Date(2026, 7, 20, 11+h, 0, 0, 0, time.Local), 0)
		}
		p.at(june(8, 7), 0)
		p.at(june(9, 7), 0)
		p.want(june(10, 6), false, "2026-09-01", "2026-09-09", 20_000)
		p.at(june(10, 7), 0)
		p.want(june(10, 7), false, "2026-06-01", "2026-06-10", 920_000)
	})
}

// A second wrong date that stays is followed too, and the totals come back from it as from the first.
func TestTheTotalsComeBackFromASecondWrongDate(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 9), restart)
		p.at(june(5, 9), 900_000)
		p.at(time.Date(2026, 9, 9, 10, 0, 0, 0, time.Local), 20_000)
		p.at(june(5, 10), 0)
		p.at(june(6, 10), 0)
		wrong := func(h int) time.Time { return time.Date(2026, 7, 20, h, 0, 0, 0, time.Local) }
		for h := 0; h <= 25; h += 5 {
			p.at(wrong(h), 0)
		}
		p.want(wrong(26), false, "2026-09-01", "2026-09-09", 20_000)
		p.at(wrong(30), 5_000)
		p.want(wrong(30), false, "2026-07-01", "2026-07-21", 5_000)
		p.load(wrong(31))
		p.at(june(7, 17), 0)
		p.at(june(8, 17), 0)
		p.want(june(9, 16), false, "2026-07-01", "2026-07-21", 5_000)
		p.at(june(9, 17), 0)
		p.want(june(9, 17), false, "2026-06-01", "2026-06-09", 925_000)
		wantPast(t, p.l, june(9, 17))
		p.at(june(31, 9), 0)
		p.want(june(31, 9), false, "2026-07-01", "2026-07-01", 0)
	})
}

// Of several gaps in one wait the largest is kept.
func TestTheLargestGapIsKept(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 9), restart)
		p.at(june(5, 9), 0)
		p.at(time.Date(2026, 9, 9, 10, 0, 0, 0, time.Local), 0)
		p.at(june(5, 10), 0)
		p.at(june(8, 10), 0) // off
		for _, d := range []int{20, 23, 24, 25} {
			p.at(time.Date(2026, 7, d, 10, 0, 0, 0, time.Local), 0)
		}
		if s := p.l.skip; s == nil || s.From != "2026-06-08" || s.To != "2026-07-20" {
			t.Fatalf("the skip that is left: %+v", s)
		}
	})
}

// A wait in a file that stayed behind state.json says nothing about a jump.
func TestAnOldWaitDoesNotMakeAJumpLonger(t *testing.T) {
	p := aheadAndBack(t)
	old := contents(t, DaysPath(p.path))[0]
	for d := 9; d <= 20; d++ {
		p.at(time.Date(2026, 9, d, 15, 0, 0, 0, time.Local), 0)
	}
	put(t, DaysPath(p.path), old)
	p.load(time.Date(2026, 11, 5, 9, 0, 0, 0, time.Local))
	if s := p.l.skip; s == nil || s.From != "2026-06-05" || s.To != "2026-09-09" {
		t.Fatalf("the skip: %+v", s)
	}
}

// A PC that is on at weekends only has its totals follow too, and the month before keeps its own.
func TestAPCThatIsOnAtWeekendsFollows(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 9), restart)
		p.at(june(26, 9), 100_000)
		p.at(time.Date(2026, 9, 9, 10, 0, 0, 0, time.Local), 900_000)
		p.at(june(27, 10), 0) // put right on a Saturday
		p.at(june(28, 20), 0)
		p.at(june(34, 10), 200_000) // 4 July
		p.at(june(35, 12), 0)
		p.want(june(35, 12), true, "2026-09-01", "2026-09-09", 1_100_000)
		p.at(june(35, 13), 0)
		p.want(june(35, 13), false, "2026-07-01", "2026-07-05", 200_000)
		if s, _ := p.l.Snapshot(june(35, 13)); s.DayInKB+s.DayOutKB != 0 {
			t.Fatalf("today: %+v", s)
		}
		june := PastMonth{From: "2026-06-01", To: "2026-06-30", InKB: 1_000_000, Conn: 2}
		wantPast(t, p.l, time.Date(2026, 7, 5, 13, 0, 0, 0, time.Local), june)

		at := func(m time.Month, d, h int) time.Time { return time.Date(2026, m, d, h, 0, 0, 0, time.Local) }
		for d := 25; d <= 30; d++ { // back by more than the days off
			p.at(at(6, d-1, 13), 0)
		}
		p.want(at(7, 5, 14), false, "2026-07-01", "2026-07-05", 200_000)
		for d := 5; d <= 32; d++ {
			p.at(at(7, d, 15), 0)
		}
		if p.l.skip != nil {
			t.Fatalf("a month began in its turn, and the days off still count: %+v", p.l.skip)
		}
	})
}

// A clock that was behind before the PC was off makes the days off no longer.
func TestDaysOffAreNotCountedFromAClockThatWasBehind(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 8), restart)
		for d := 1; d <= 24; d++ {
			p.at(june(d, 9), 0)
		}
		p.at(june(35, 9), 0) // 5 July
		p.at(june(36, 9), 1_000_000)
		p.at(june(26, 9), 0) // behind
		p.at(june(55, 9), 0) // 25 July, right again
		for d := 27; d <= 30; d++ {
			p.at(june(d, 9), 0)
		}
		p.at(june(57, 9), 0)
		p.want(june(57, 9), true, "2026-07-01", "2026-07-27", 1_000_000)
	})
}

// A second jump ahead during the wait counts from the right date, not from the first wrong one.
func TestASecondJumpAheadCountsFromTheRightDate(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 9), restart)
		p.at(june(5, 9), 100_000)
		p.at(time.Date(2026, 9, 9, 10, 0, 0, 0, time.Local), 20_000)
		p.at(june(5, 10), 3_000)
		p.at(june(6, 9), 0)
		october := time.Date(2026, 10, 20, 10, 0, 0, 0, time.Local)
		p.at(october, 1_000_000)
		p.want(october, true, "2026-10-01", "2026-10-20", 1_000_000)
		p.at(june(6, 10), 0)
		p.at(june(7, 10), 0)
		p.want(june(8, 9), true, "2026-10-01", "2026-10-20", 1_000_000)
		p.at(june(8, 10), 0)
		p.want(june(8, 10), true, "2026-06-01", "2026-06-08", 1_123_000)
		p.at(june(31, 9), 0)
		p.want(june(31, 9), false, "2026-07-01", "2026-07-01", 0)
	})
}

// What was shared after a month began is in its count, also when only state.json could be written
// before the service started again.
func TestTheNewMonthHasWhatItsDaysLost(t *testing.T) {
	for name, first := range map[string]int64{"with traffic before the file was held": 50_000, "with none": 0} {
		t.Run(name, func(t *testing.T) {
			p := newClockPC(t, june(20, 8), false)
			p.at(time.Date(2026, 9, 9, 12, 0, 0, 0, time.Local), 300_000)
			p.at(june(29, 10), first)
			p.at(june(30, 10), 0)
			old := contents(t, DaysPath(p.path))[0]
			p.at(june(31, 9), 200_000) // 1 July
			put(t, DaysPath(p.path), old)
			p.load(june(31, 9))
			p.at(june(31, 10), 100_000)
			p.want(june(31, 11), false, "2026-07-01", "2026-07-01", 300_000)
			if s, _ := p.l.Snapshot(june(31, 11)); s.DayInKB+s.DayOutKB != 300_000 {
				t.Fatalf("today: %+v", s)
			}
			wantPast(t, p.l, june(31, 11), PastMonth{From: "2026-06-20", To: "2026-06-30", InKB: 300_000 + first, Conn: 1 + min(first, 1) + 1})
		})
	}
}

// A wait in the file that lacks a part starts anew, and a jump is then measured from the saved day.
func TestAWaitThatLacksAPartStartsAnew(t *testing.T) {
	for _, part := range []string{`"seen": "2026-06-08"`, `"waitFrom": ` + strconv.FormatInt(june(7, 10).Unix(), 10)} {
		p := aheadAndBack(t)
		text := contents(t, DaysPath(p.path))[0]
		without := strings.Replace(text, part, `"day": "2026-09-09"`, 1)
		if without == text {
			t.Fatalf("this test says nothing: %s", text)
		}
		put(t, DaysPath(p.path), without)
		p.load(june(9, 11))
		p.want(june(9, 11), false, "2026-09-01", "2026-09-09", 910_000)
		if strings.Contains(part, "seen") {
			put(t, DaysPath(p.path), without)
			p.load(time.Date(2027, 2, 9, 9, 0, 0, 0, time.Local))
			if s := p.l.skip; s == nil || s.From != "2026-09-09" || s.To != "2027-02-09" {
				t.Fatalf("the skip: %+v", s)
			}
		}
	}
}

// The person's time zone is no clock that was ahead: the farthest two are 26 hours apart, and every
// account may change it.
func TestTheTimeZoneGivesNothingBack(t *testing.T) {
	first, last := time.FixedZone("first", 14*3600), time.FixedZone("last", -12*3600)
	utc := func(m time.Month, d, h, min int) time.Time { return time.Date(2026, m, d, h, min, 0, 0, time.UTC) }
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, utc(5, 28, 9, 0), restart)
		p.at(utc(5, 29, 9, 0), 600_000)
		p.at(utc(6, 1, 8, 0), 150_000)           // off since the 29th
		p.at(utc(6, 1, 10, 0).In(first), 30_000) // its midnight: the date is ahead for 26 hours
		sum := int64(180_000)
		for m := 1; m < 72*60; m += 20 {
			p.at(utc(6, 1, 10, m).In(last), 1_000)
			sum += 1_000
		}
		now := utc(6, 4, 12, 0)
		p.at(now, 0)
		p.want(now, false, "2026-06-01", "2026-06-04", sum)
	})
}

// A clock that starts at its maker's date: the correction is a skip of years, and is not taken for one.
func TestACorrectedClockIsNoSkip(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		maker := time.Date(2020, 1, 1, 0, 0, 0, 0, time.Local)
		p := newClockPC(t, maker, restart)
		p.at(maker.Add(time.Minute), 0)
		p.at(june(5, 9), 1_000_000)
		for h := 0; h < 96; h += 8 {
			now := maker.Add(time.Duration(h) * time.Hour)
			p.at(now, 0)
			p.want(now, true, "2026-06-01", "2026-06-05", 1_000_000)
		}
		p.at(june(9, 9), 0)
		p.want(june(9, 9), true, "2026-06-01", "2026-06-09", 1_000_000)
	})
}

// aheadAndBack is a PC whose clock was ahead in September and has been right since 7 June at 10.
func aheadAndBack(t *testing.T) *clockPC {
	p := newClockPC(t, june(1, 8), false)
	p.at(june(5, 9), 50_000)
	p.at(time.Date(2026, 9, 9, 12, 0, 0, 0, time.Local), 900_000)
	p.at(june(7, 10), 10_000)
	p.at(june(8, 10), 0)
	return p
}

func contents(t *testing.T, paths ...string) (all []string) {
	t.Helper()
	for _, path := range paths {
		data, err := os.ReadFile(path)
		if err != nil {
			t.Fatal(err)
		}
		all = append(all, string(data))
	}
	return all
}

// The totals follow the clock whole or not at all, wherever the program dies between its files.
func TestDyingWhileTheTotalsFollowTheClock(t *testing.T) {
	check := func(t *testing.T, p *clockPC) {
		t.Helper()
		p.load(june(9, 12))
		p.want(june(9, 12), false, "2026-06-01", "2026-06-09", 960_000)
		p.at(june(10, 9), 5_000)
		july := june(31, 9)
		p.load(july)
		wantPast(t, p.l, july, PastMonth{From: "2026-06-01", To: "2026-06-30", InKB: 965_000, Conn: 4})
	}
	t.Run("state.json cannot be written", func(t *testing.T) {
		p := aheadAndBack(t)
		others := []string{PastPath(p.path), DaysPath(p.path)}
		before := contents(t, others...)
		back := unreadable(t, p.path)
		p.l.Add(june(9, 11), 0, 0, 0)
		for range 2 {
			if err := p.l.Save(p.path, true); err == nil {
				t.Fatal("saved over a folder")
			}
		}
		if after := contents(t, others...); after[0] != before[0] || after[1] != before[1] {
			t.Fatalf("the other files went first:\n%s\n%s", after[0], after[1])
		}
		back()
		check(t, p)
	})
	t.Run("state.json is written a minute later", func(t *testing.T) {
		p := aheadAndBack(t)
		back := unreadable(t, p.path)
		p.l.Add(june(9, 11), 0, 0, 0)
		if err := p.l.Save(p.path, true); err == nil {
			t.Fatal("saved over a folder")
		}
		back()
		if err := p.l.Save(p.path, false); err != nil {
			t.Fatal(err)
		}
		files := contents(t, PastPath(p.path), DaysPath(p.path))
		if strings.Contains(files[0], "2026-06-30") || strings.Contains(files[1], "skipped") {
			t.Fatalf("the other files were forgotten:\n%s\n%s", files[0], files[1])
		}
		check(t, p)
	})
	for name, old := range map[string][]string{"before the other two": {pastName, daysName}, "before the last": {daysName}} {
		t.Run(name, func(t *testing.T) {
			p := aheadAndBack(t)
			var paths []string
			for _, o := range old {
				paths = append(paths, filepath.Join(filepath.Dir(p.path), o))
			}
			before := contents(t, paths...)
			p.at(june(9, 11), 0)
			for i, path := range paths {
				put(t, path, before[i])
			}
			check(t, p)
		})
	}
}

// While the past months or days cannot be read, nothing is followed: the count would be too low.
func TestNothingIsFollowedWithoutTheOtherFiles(t *testing.T) {
	for _, name := range []string{pastName, daysName} {
		p := aheadAndBack(t)
		back := unreadable(t, filepath.Join(filepath.Dir(p.path), name))
		l, err := LoadLedger(p.path, june(9, 11), 1, 1)
		if !errors.Is(err, errPastUnread) {
			t.Fatal(err)
		}
		skip := *p.l.skip
		l.skip = &skip // as if it had been in memory, for the days
		if s, _ := l.Snapshot(june(9, 12)); time.Unix(s.PeriodStart, 0).Month() != time.September {
			t.Fatalf("%s cannot be read, and the totals followed: %+v", name, s)
		}
		back()
		if err := l.Save(p.path, true); err != nil {
			t.Fatal(err)
		}
		p.l = l
		p.want(june(9, 13), false, "2026-06-01", "2026-06-09", 960_000)
	}
}

// A past-days.json that stayed behind state.json, because another account held it open, brings no old
// wait back: the day has moved since.
func TestAnOldFileOfDaysIsNoWait(t *testing.T) {
	first, last := time.FixedZone("first", 14*3600), time.FixedZone("last", -12*3600)
	utc := func(m time.Month, d, h int) time.Time { return time.Date(2026, m, d, h, 0, 0, 0, time.UTC) }
	p := newClockPC(t, utc(5, 10, 12), true)
	p.at(utc(5, 16, 12), 1_000)
	p.at(utc(5, 18, 11).In(first), 0) // the 19th
	p.at(utc(5, 18, 11).In(last), 0)  // the 17th
	old := contents(t, DaysPath(p.path))[0]
	if !strings.Contains(old, "backSince") {
		t.Fatalf("this test says nothing: %s", old)
	}
	for d := 19; d <= 31+20; d++ {
		p.at(utc(5, d, 12), 20_000)
	}
	june := int64(20 * 20_000)
	for range 3 {
		p.at(utc(6, 20, 13).In(first), 0)
		put(t, DaysPath(p.path), old)
		p.at(utc(6, 20, 13).In(last), 0)
		p.at(utc(6, 20, 14), 0)
		p.want(utc(6, 20, 14), false, "2026-06-01", "2026-06-21", june)
	}
}

// A month that was over before the jump stays over, also when a new CapDay has moved the running one
// to begin before that month's end.
func TestAMonthThatWasOverStaysOver(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, time.Date(2026, 5, 20, 8, 0, 0, 0, time.Local), restart)
		p.capDay = 20
		p.l.SetCap(time.Date(2026, 5, 20, 8, 0, 0, 0, time.Local), 1, 20)
		for d := 20; d <= 31+23; d++ {
			p.at(time.Date(2026, 5, d, 9, 0, 0, 0, time.Local), 10_000)
		}
		p.capDay = 1
		p.l.SetCap(june(24, 8), 1, 1)
		p.at(june(24, 9), 10_000)
		p.at(time.Date(2026, 9, 9, 9, 0, 0, 0, time.Local), 5_000)
		p.at(june(25, 9), 0)
		p.at(june(26, 9), 0)
		p.at(june(27, 9), 0)
		// the 20th to the 24th, and what stands under the wrong date
		p.want(june(27, 9), false, "2026-06-01", "2026-06-27", 55_000)
		if len(p.l.past) != 1 || p.l.past[0].InKB != 31*10_000 {
			t.Fatalf("the month that was over: %+v", p.l.past)
		}
	})
}

// Beside a state.json that is to stay, nothing is taken out of the other files: nobody would keep it.
func TestNothingIsFollowedBesideAFileThatStays(t *testing.T) {
	p := aheadAndBack(t)
	p.l.newer = true
	if s, _ := p.l.Snapshot(june(9, 11)); time.Unix(s.PeriodStart, 0).Month() != time.September {
		t.Fatalf("the totals followed: %+v", s)
	}
	p.l.newer = false
	p.want(june(9, 12), false, "2026-06-01", "2026-06-09", 960_000)
}

// An old skip in a file that could not be read does not come back after a month began in its turn.
func TestAnOldSkipDoesNotComeBack(t *testing.T) {
	p := newClockPC(t, june(1, 8), false)
	p.at(june(20, 9), 0)
	p.at(june(30, 9), 0)
	back := unreadable(t, DaysPath(p.path))
	l, _ := LoadLedger(p.path, june(30, 10), 1, 1)
	l.Add(june(31, 9), 1, 0, 1)
	back()
	if err := l.Save(p.path, true); err != nil {
		t.Fatal(err)
	}
	if l.skip != nil {
		t.Fatalf("it is back: %+v", l.skip)
	}
	if err := l.Save(p.path, true); err != nil {
		t.Fatal(err)
	}
	if text := contents(t, DaysPath(p.path))[0]; strings.Contains(text, "skipped") {
		t.Fatalf("it is still in the file: %s", text)
	}
}

// A clock that is behind gives nothing of the limit back, while it is or once it is right again, when
// it is behind by more than was skipped, from before the skip, or for less than two days.
func TestAClockThatIsBehindKeepsTheLimit(t *testing.T) {
	battery := time.Date(2020, 1, 30, 0, 0, 0, 0, time.Local)
	every := func(from time.Time, step time.Duration, n int) (at []time.Time) {
		for i := range n {
			at = append(at, from.Add(time.Duration(i)*step))
		}
		return at
	}
	for name, c := range map[string]struct {
		off  int // days the PC was off before
		back []time.Time
	}{
		"an empty clock battery, for a week":                 {0, every(battery, 12*time.Hour, 14)},
		"an empty battery after three weeks off":             {21, every(battery, 12*time.Hour, 14)},
		"an empty battery that starts again and again":       {21, []time.Time{battery, battery.Add(time.Hour), battery, battery.Add(3 * time.Hour), battery}},
		"a day behind, with nothing skipped":                 {0, every(june(23, 9), 12*time.Hour, 3)},
		"further back than the PC was off":                   {5, every(june(10, 9), 24*time.Hour, 6)},
		"as far back as the PC was off, for almost two days": {21, every(june(20, 1), time.Hour, 48)},
	} {
		t.Run(name, func(t *testing.T) {
			bothWays(t, func(t *testing.T, restart bool) {
				p := newClockPC(t, june(1, 8), restart)
				first := 24 - c.off
				for d := 1; d < max(first, 2); d++ {
					p.at(june(d, 9), 0)
				}
				p.at(june(24, 9), 1_000_000)
				p.at(june(24, 10), 0)
				for _, now := range c.back {
					p.at(now, 0)
					p.want(now, true, "2026-06-01", "2026-06-24", 1_000_000)
				}
				p.at(june(24, 12), 0)
				p.want(june(24, 12), true, "2026-06-01", "2026-06-24", 1_000_000)
				if p.l.TakeFollowed() {
					t.Fatal("the totals followed a clock that was behind")
				}
			})
		})
	}
}

// The known gap (the design notes): back by no more than the PC was off, for two days and into the month
// before, is taken for a clock that was ahead, and the month starts at zero once more.
func TestAClockBehindByLessThanThePCWasOffIsFollowed(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 8), restart)
		for d := 1; d <= 24; d++ {
			p.at(june(d, 9), 0)
		}
		p.at(june(35, 9), 1_000_000) // 5 July
		for d := 27; d <= 29; d++ {
			p.at(june(d, 10), 0)
		}
		p.want(june(29, 11), true, "2026-06-01", "2026-06-29", 1_000_000)
		p.at(june(37, 9), 0)
		p.want(june(37, 9), false, "2026-07-01", "2026-07-07", 0)
	})
}

// Days off count for as many days as they were, also when the clock goes back to a date after them.
func TestAClockBehindByMoreThanThePCWasOffIsNotFollowed(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 8), restart)
		for d := 1; d <= 30; d++ {
			if d <= 10 || d >= 14 {
				p.at(june(d, 9), 10_000)
			}
		}
		for d := 16; d <= 20; d++ {
			p.at(june(d, 9), 0)
			p.want(june(d, 9), false, "2026-06-01", "2026-06-30", 270_000)
		}
	})
}

// A month that begins in its turn says that the clock is right: an old skip counts no more.
func TestASkipIsForgottenWhenAMonthBeginsInItsTurn(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(1, 8), restart)
		for d := 20; d <= 32; d++ { // off from the 2nd to the 19th
			p.at(june(d, 9), 0)
		}
		july := june(32, 10)
		p.at(july, 1_000_000)
		for h := 0; h < 72; h += 12 { // back by a week, for three days
			now := june(24, 9).Add(time.Duration(h) * time.Hour)
			p.at(now, 0)
			p.want(now, true, "2026-07-01", "2026-07-02", 1_000_000)
		}
		p.want(june(33, 9), true, "2026-07-01", "2026-07-03", 1_000_000)
	})
}

// The days of the chart are right before, while and after the totals follow the clock.
func TestTheDaysAreRightWhenTheTotalsFollowTheClock(t *testing.T) {
	bothWays(t, func(t *testing.T, restart bool) {
		p := newClockPC(t, june(5, 8), restart)
		p.at(june(5, 9), 10)
		p.at(time.Date(2026, 9, 9, 12, 0, 0, 0, time.Local), 500)
		p.at(june(5, 10), 20)
		p.at(june(6, 9), 40)
		p.at(june(6, 11), 80)
		p.at(june(7, 9), 160)
		p.at(june(7, 11), 5)
		p.at(june(8, 9), 0)
		wantDays(t, p.l, june(8, 10), PastDay{"2026-06-05", 30, 2}, PastDay{"2026-06-06", 120, 2}, PastDay{"2026-06-07", 165, 2})
		p.want(june(8, 10), false, "2026-06-01", "2026-06-08", 815)
	})
}

// A skip in the file that cannot be true is left out, and the days are read all the same.
func TestASkipThatCannotBeTrueIsLeftOut(t *testing.T) {
	now := june(24, 9)
	for text, good := range map[string]bool{
		`{"from":"2026-06-02","to":"2026-06-20"}`:                true,
		`{"from":"2026-06-02","to":"2026-06-20","backSince":5}`:  true,
		`{"from":"2026-06-02","to":"2026-06-20","backSince":-5}`: false,
		`{"from":"2026-06-02","to":"2026-06-25"}`:                false, // later than the totals
		`{"from":"2026-06-02","to":"2026-06-03"}`:                false,
		`{"from":"2026-06-20","to":"2026-06-02"}`:                false,
		`{"from":"2026-02-30","to":"2026-06-20"}`:                false,
		`{"from":"2020-01-01","to":"2026-06-20"}`:                false,
		`{"from":"","to":""}`:                                    false,
	} {
		l, path := newDays(t, june(24, 8))
		l.Add(june(24, 8), 5, 0, 1)
		mustSave(t, l, path)
		put(t, DaysPath(path), `{"version":1,"skipped":`+text+`,"days":[{"date":"2026-06-20","kb":7,"connections":1}]}`)
		l = mustLoad(t, path, now, 1)
		if (l.skip != nil) != good {
			t.Errorf("%s: taken %v, want %v", text, l.skip != nil, good)
		}
		wantDays(t, l, now, PastDay{"2026-06-20", 7, 1})
	}
}

// The log says it once, in one line, when the totals follow the clock.
func TestTheLogSaysThatTheTotalsFollowTheClock(t *testing.T) {
	out := logTo(t)
	now := june(5, 8)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	path := filepath.Join(t.TempDir(), "state.json")
	h.ledger = mustLoad(t, path, now, 1)
	for _, now = range []time.Time{time.Date(2026, 9, 9, 12, 0, 0, 0, time.Local), june(5, 9), june(6, 9), june(7, 8), june(7, 9), june(7, 10)} {
		h.checkCap(now)
	}
	if n := strings.Count(out.String(), "the clock was ahead and has been put right"); n != 1 {
		t.Fatalf("said %d times:\n%s", n, out)
	}
}
