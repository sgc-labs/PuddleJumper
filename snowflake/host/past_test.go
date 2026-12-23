// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"encoding/json"
	"errors"
	"math"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"testing"
	"time"
)

// at is midday on a day, in loc.
func at(loc *time.Location, y int, m time.Month, d int) time.Time {
	return time.Date(y, m, d, 12, 0, 0, 0, loc)
}

// brief is the months without their period starts: what the metrics page shows.
func brief(months []PastMonth) []PastMonth {
	var b []PastMonth
	for _, m := range months {
		m.PeriodStart = 0
		b = append(b, m)
	}
	return b
}

func wantPast(t *testing.T, l *Ledger, now time.Time, want ...PastMonth) {
	t.Helper()
	if got := brief(l.Past(now)); !reflect.DeepEqual(got, want) {
		t.Fatalf("past months at %s:\n got %+v\nwant %+v", now.Format(dayLayout), got, want)
	}
}

func mustLoad(t *testing.T, path string, now time.Time, capDay int) *Ledger {
	t.Helper()
	l, err := LoadLedger(path, now, 0, capDay)
	if err != nil {
		t.Fatal(err)
	}
	return l
}

func mustSave(t *testing.T, l *Ledger, path string) {
	t.Helper()
	if err := l.Save(path, false); err != nil {
		t.Fatal(err)
	}
}

// A month that ends is kept, through a restart, and the running one is never shown as past.
func TestPastMonthKept(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 20), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	wantPast(t, l, at(time.Local, 2026, 10, 31))
	// the first month began on the day the totals were made, not on the 1st
	oct := PastMonth{From: "2026-10-20", To: "2026-10-31", InKB: 10, OutKB: 20, Conn: 3}
	l.Add(at(time.Local, 2026, 11, 2), 1, 2, 1)
	wantPast(t, l, at(time.Local, 2026, 11, 2), oct)
	mustSave(t, l, path)
	l = mustLoad(t, path, at(time.Local, 2026, 11, 30), 1)
	l.Add(at(time.Local, 2026, 11, 30), 4, 5, 6)
	mustSave(t, l, path)
	// the host is off while the month ends
	l = mustLoad(t, path, at(time.Local, 2027, 1, 5), 1)
	nov := PastMonth{From: "2026-11-01", To: "2026-11-30", InKB: 5, OutKB: 7, Conn: 7}
	// nothing was shared in December, so it has no entry
	wantPast(t, l, at(time.Local, 2027, 1, 5), oct, nov)
	if s, _ := l.Snapshot(at(time.Local, 2027, 1, 5)); s.MonthInKB != 0 || s.MonthConn != 0 {
		t.Fatalf("the new month did not start at zero: %+v", s)
	}
	l.Add(at(time.Local, 2027, 1, 6), 1, 1, 1)
	wantPast(t, l, at(time.Local, 2027, 2, 1), oct, nov, PastMonth{From: "2027-01-01", To: "2027-01-31", InKB: 1, OutKB: 1, Conn: 1})
}

// Only the file's own fields are kept, and no time of day: what PRIVACY.md says.
func TestPastFileHoldsDaysAndTotalsOnly(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	l.Past(at(time.Local, 2026, 11, 1))
	mustSave(t, l, path)
	data, err := os.ReadFile(PastPath(path))
	if err != nil {
		t.Fatal(err)
	}
	for _, w := range []string{`"from": "2026-10-01"`, `"to": "2026-10-31"`, `"inKB": 10`, `"outKB": 20`, `"connections": 3`} {
		if !strings.Contains(string(data), w) {
			t.Errorf("the file lacks %s:\n%s", w, data)
		}
	}
	if n := strings.Count(string(data), ":"); n != 11 { // version, the running period's start, day and first day, months, and six in the entry
		t.Errorf("%d fields, want 11:\n%s", n, data)
	}
}

func TestPastKeepsTheNewest(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2024, 1, 1), 1)
	now := at(time.Local, 2024, 1, 1)
	for i := 0; i < pastMost+3; i++ {
		l.Add(now, int64(i), 1, 1)
		now = now.AddDate(0, 1, 0)
	}
	got := l.Past(now)
	if len(got) != pastMost || got[0].InKB != 3 || got[pastMost-1].InKB != pastMost+2 {
		t.Fatalf("%d months, %+v to %+v", len(got), got[0], got[len(got)-1])
	}
	mustSave(t, l, path)
	if again := mustLoad(t, path, now, 1).Past(now); !reflect.DeepEqual(again, got) {
		t.Fatalf("not the same after a restart: %+v", again)
	}
}

// A new CapDay moves the period and keeps its traffic: the entry's days are the ones the
// traffic was counted on, and no two entries share a day.
func TestPastAcrossANewCapDay(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 9, 1), 1)
	l.Add(at(time.Local, 2026, 9, 10), 1, 1, 1)
	l.Add(at(time.Local, 2026, 10, 10), 2, 2, 2)
	l.SetCap(at(time.Local, 2026, 10, 12), 0, 15) // the period now starts 15 September
	mustSave(t, l, path)
	l = mustLoad(t, path, at(time.Local, 2026, 10, 13), 15)
	l.Add(at(time.Local, 2026, 10, 14), 2, 2, 2)
	l.Add(at(time.Local, 2026, 10, 20), 3, 3, 3)
	sep := PastMonth{From: "2026-09-01", To: "2026-09-30", InKB: 1, OutKB: 1, Conn: 1}
	oct := PastMonth{From: "2026-10-01", To: "2026-10-14", InKB: 4, OutKB: 4, Conn: 4}
	wantPast(t, l, at(time.Local, 2026, 10, 20), sep, oct)
	// and forward again: the period from 15 October becomes one from 1 November, with its traffic
	l.SetCap(at(time.Local, 2026, 11, 3), 0, 1)
	l.Add(at(time.Local, 2026, 11, 4), 1, 1, 1)
	wantPast(t, l, at(time.Local, 2026, 12, 1), sep, oct, PastMonth{From: "2026-10-15", To: "2026-11-30", InKB: 4, OutKB: 4, Conn: 4})
}

// The host died after past-months.json was written and before state.json was: the month is
// ended again and kept once.
func TestPastNotEnteredTwice(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	mustSave(t, l, path)
	before, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	l.Add(at(time.Local, 2026, 11, 1), 1, 1, 1)
	mustSave(t, l, path)
	if err := os.WriteFile(path, before, 0o600); err != nil {
		t.Fatal(err)
	}
	l = mustLoad(t, path, at(time.Local, 2026, 11, 1), 1)
	wantPast(t, l, at(time.Local, 2026, 11, 1), PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 10, OutKB: 20, Conn: 3})
}

// past-months.json cannot be written: Save says so, state.json is still written (the data cap
// counts on it), and the next Save writes the month.
func TestPastWriteIsRetried(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	l.Add(at(time.Local, 2026, 11, 2), 7, 7, 7)
	if err := os.MkdirAll(filepath.Join(PastPath(path), "in the way"), 0o700); err != nil {
		t.Fatal(err)
	}
	if err := l.Save(path, false); err == nil || !strings.Contains(err.Error(), "past months") {
		t.Fatalf("error %v", err)
	}
	if data, err := os.ReadFile(path); err != nil || !strings.Contains(string(data), `"monthInKB": 7`) {
		t.Fatalf("state.json was not written: %v\n%s", err, data)
	}
	if err := os.RemoveAll(PastPath(path)); err != nil {
		t.Fatal(err)
	}
	mustSave(t, l, path)
	wantPast(t, mustLoad(t, path, at(time.Local, 2026, 11, 3), 1), at(time.Local, 2026, 11, 3), PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 10, OutKB: 20, Conn: 3})
}

// A damaged file loses the past months and says so; the totals are not touched.
func TestPastFileUnusable(t *testing.T) {
	head := `{"version":1,"periodStart":1,"capDay":1,"from":"2026-10-01",`
	entry := `{"periodStart":1,"from":"2026-09-01","to":"2026-09-30","inKB":1,"outKB":1,"connections":1}`
	for name, data := range map[string]string{
		"cut short":      head + `"mon`,
		"empty":          ``,
		"no version":     strings.Replace(head, `"version":1`, `"version":0`, 1) + `"months":[]}`,
		"unknown field":  head + `"months":[],"more":1}`,
		"no such day":    strings.Replace(head, "10-01", "02-30", 1) + `"months":[]}`,
		"no such CapDay": strings.Replace(head, `"capDay":1`, `"capDay":29`, 1) + `"months":[]}`,
		"no period":      strings.Replace(head, `"periodStart":1`, `"periodStart":0`, 1) + `"months":[]}`,
		"ends first":     head + `"months":[{"periodStart":1,"from":"2026-09-30","to":"2026-09-01","inKB":1,"outKB":1,"connections":1}]}`,
		"negative":       head + `"months":[{"periodStart":1,"from":"2026-09-01","to":"2026-09-30","inKB":-1,"outKB":1,"connections":1}]}`,
		"too much":       head + `"months":[{"periodStart":1,"from":"2026-09-01","to":"2026-09-30","inKB":9223372036854775807,"outKB":1,"connections":1}]}`,
		"the same twice": head + `"months":[` + entry + `,` + entry + `]}`,
		"too many":       head + `"months":[` + strings.Repeat(entry+",", pastMost) + entry + `]}`,
		"too long":       head + `"months":[]}` + strings.Repeat(" ", pastMaxSize),
	} {
		path := filepath.Join(t.TempDir(), "state.json")
		l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
		l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
		mustSave(t, l, path)
		if err := os.WriteFile(PastPath(path), []byte(data), 0o600); err != nil {
			t.Fatal(err)
		}
		l, err := LoadLedger(path, at(time.Local, 2026, 10, 26), 0, 1)
		if err == nil || !strings.Contains(err.Error(), "past months") {
			t.Errorf("%s: error %v", name, err)
		}
		if s, _ := l.Snapshot(at(time.Local, 2026, 10, 26)); s.MonthInKB != 10 || s.MonthOutKB != 20 || s.MonthConn != 3 {
			t.Errorf("%s: the totals changed: %+v", name, s)
		}
		// the next Save puts a good file in its place, and the running month is kept when it ends
		mustSave(t, l, path)
		l, err = LoadLedger(path, at(time.Local, 2026, 11, 1), 0, 1)
		if err != nil {
			t.Errorf("%s: still unusable: %v", name, err)
		}
		wantPast(t, l, at(time.Local, 2026, 11, 1), PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 10, OutKB: 20, Conn: 3})
	}
}

// Totals from a host that had no such file: their first day is the day they were made, from
// totals-since.json, or the period's when that is not known.
func TestPastFirstRunOverOldTotals(t *testing.T) {
	for _, known := range []bool{true, false} {
		path := filepath.Join(t.TempDir(), "state.json")
		l := mustLoad(t, path, at(time.Local, 2026, 10, 9), 1)
		if err := l.RecordSince(path); err != nil {
			t.Fatal(err)
		}
		l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
		mustSave(t, l, path)
		gone := []string{PastPath(path)}
		from := "2026-10-09"
		if !known {
			gone, from = append(gone, SincePath(path)), "2026-10-01"
		}
		for _, f := range gone {
			if err := os.Remove(f); err != nil {
				t.Fatal(err)
			}
		}
		l = mustLoad(t, path, at(time.Local, 2026, 11, 2), 1)
		wantPast(t, l, at(time.Local, 2026, 11, 2), PastMonth{From: from, To: "2026-10-31", InKB: 10, OutKB: 20, Conn: 3})
	}
}

// An older host ran in between, ended a month and left the file as it was: the months here
// stay, the one it ended is missing, and the running one has its own first day.
func TestPastAfterAnOlderHost(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 8, 1), 1)
	l.Add(at(time.Local, 2026, 8, 5), 1, 1, 1)
	l.Add(at(time.Local, 2026, 9, 5), 2, 2, 2)
	mustSave(t, l, path)
	kept, err := os.ReadFile(PastPath(path))
	if err != nil {
		t.Fatal(err)
	}
	l.Add(at(time.Local, 2026, 11, 5), 5, 5, 5)
	mustSave(t, l, path)
	if err := os.WriteFile(PastPath(path), kept, 0o600); err != nil {
		t.Fatal(err)
	}
	l = mustLoad(t, path, at(time.Local, 2026, 12, 1), 1)
	wantPast(t, l, at(time.Local, 2026, 12, 1),
		PastMonth{From: "2026-08-01", To: "2026-08-31", InKB: 1, OutKB: 1, Conn: 1},
		PastMonth{From: "2026-11-01", To: "2026-11-30", InKB: 5, OutKB: 5, Conn: 5})
}

// state.json is lost: the months before it stay, and the new totals begin today.
func TestPastSurvivesNewTotals(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	l.Add(at(time.Local, 2026, 11, 2), 1, 1, 1)
	mustSave(t, l, path)
	if err := os.WriteFile(path, []byte("{"), 0o600); err != nil {
		t.Fatal(err)
	}
	l, err := LoadLedger(path, at(time.Local, 2026, 11, 10), 0, 1)
	if err == nil {
		t.Fatal("a corrupt state.json was not said")
	}
	l.LetGo()
	if err := l.RecordSince(path); err != nil {
		t.Fatal(err)
	}
	l.Add(at(time.Local, 2026, 11, 11), 4, 4, 4)
	wantPast(t, l, at(time.Local, 2026, 12, 1),
		PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 10, OutKB: 20, Conn: 3},
		PastMonth{From: "2026-11-10", To: "2026-11-30", InKB: 4, OutKB: 4, Conn: 4})
}

// Flying west does not end the running month (its midnight comes later there): what was counted
// on both sides is one entry, shown only once the month is over.
func TestPastTimeZoneChange(t *testing.T) {
	syd, la := mustZone(t, "Australia/Sydney"), mustZone(t, "America/Los_Angeles")
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(syd, 2026, 10, 1), 1)
	l.Add(at(syd, 2026, 10, 10), 10, 10, 1)
	mustSave(t, l, path)
	l = mustLoad(t, path, at(la, 2026, 10, 12), 1)
	l.Add(at(la, 2026, 10, 12), 5, 5, 1)
	wantPast(t, l, at(la, 2026, 10, 31))
	mustSave(t, l, path)
	l = mustLoad(t, path, at(la, 2026, 11, 1), 1)
	wantPast(t, l, at(la, 2026, 11, 1), PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 15, OutKB: 15, Conn: 2})
	// and back east: no month is started or ended by it
	l.Add(at(la, 2026, 11, 10), 2, 2, 2)
	wantPast(t, l, at(syd, 2026, 11, 20), PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 15, OutKB: 15, Conn: 2})
}

// A clock that is put back ends nothing and loses nothing.
func TestPastClockBack(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	l.Add(at(time.Local, 2026, 11, 5), 1, 1, 1)
	oct := PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 10, OutKB: 20, Conn: 3}
	l.Add(at(time.Local, 2020, 1, 1), 1, 1, 1)
	wantPast(t, l, at(time.Local, 2020, 1, 1), oct)
	mustSave(t, l, path)
	l = mustLoad(t, path, at(time.Local, 2020, 2, 1), 1)
	wantPast(t, l, at(time.Local, 2026, 12, 1), oct, PastMonth{From: "2026-11-01", To: "2026-11-30", InKB: 2, OutKB: 2, Conn: 2})
}

// The metrics page has the months that are over, and no such lines before one is.
func TestMetricsPastMonths(t *testing.T) {
	now := at(time.Local, 2026, 10, 10)
	hc, up := testCollector(now)
	hc.now = func() time.Time { return now }
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	hc.ledger.Add(now, 30, 70, 2)
	if _, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics"); strings.Contains(page, "past_month") {
		t.Fatalf("past months before one is over:\n%s", page)
	}
	now = at(time.Local, 2026, 11, 1)
	code, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics")
	if code != 200 {
		t.Fatalf("status %d", code)
	}
	for _, w := range []string{
		`sgc_snowflake_past_month_kb{dir="in",from="2026-10-10",to="2026-10-31"} 30`,
		`sgc_snowflake_past_month_kb{dir="out",from="2026-10-10",to="2026-10-31"} 70`,
		`sgc_snowflake_past_month_connections{from="2026-10-10",to="2026-10-31"} 2`,
	} {
		if !strings.Contains(page, w) {
			t.Errorf("the page lacks %q", w)
		}
	}
}

// A file that is there and cannot be read when the host starts (here a folder in its place) is not
// written over: Save writes state.json, without calling that a failure (PuddleJumper#273), and
// takes the months once they can be read, with the ones that ended meanwhile.
func TestPastUnreadFileIsNotWrittenOver(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 9, 20), 1)
	l.Add(at(time.Local, 2026, 9, 25), 1, 1, 1)
	l.Add(at(time.Local, 2026, 10, 5), 10, 20, 3)
	l.SetCap(at(time.Local, 2026, 10, 20), 0, 15) // so the running period's first day is only in the file
	mustSave(t, l, path)
	away := PastPath(path) + ".away"
	if err := os.Rename(PastPath(path), away); err != nil {
		t.Fatal(err)
	}
	if err := os.Mkdir(PastPath(path), 0o700); err != nil {
		t.Fatal(err)
	}
	back := func() {
		t.Helper()
		if err := os.Remove(PastPath(path)); err != nil {
			t.Fatal(err)
		}
		if err := os.Rename(away, PastPath(path)); err != nil {
			t.Fatal(err)
		}
	}
	sep := PastMonth{From: "2026-09-20", To: "2026-09-30", InKB: 1, OutKB: 1, Conn: 1}
	oct := PastMonth{From: "2026-10-01", To: "2026-11-14", InKB: 10, OutKB: 20, Conn: 3}
	for _, ends := range []bool{false, true} { // does the period end while the file cannot be read
		l, err := LoadLedger(path, at(time.Local, 2026, 11, 1), 0, 15)
		if !errors.Is(err, errPastUnread) {
			t.Fatalf("error %v", err)
		}
		if ends {
			wantPast(t, l, at(time.Local, 2026, 11, 15), PastMonth{From: "2026-10-15", To: "2026-11-14", InKB: 10, OutKB: 20, Conn: 3})
		}
		state, err := os.ReadFile(path)
		if err != nil {
			t.Fatal(err)
		}
		if err := l.Save(path, true); err != nil {
			t.Fatalf("a save beside past months that cannot be read: %v", err)
		}
		if note, noted := l.TakePastNote(); noted {
			t.Fatalf("a note before the past months could be read: %v", note)
		}
		back()
		mustSave(t, l, path)
		if note, noted := l.TakePastNote(); !noted || note != nil {
			t.Fatalf("after the past months were read: noted %v, %v", noted, note)
		}
		if _, noted := l.TakePastNote(); noted {
			t.Fatal("the note was given twice")
		}
		l = mustLoad(t, path, at(time.Local, 2026, 11, 15), 15)
		want := oct
		if ends { // only the file knew that the traffic began before the 15th
			want.From = "2026-10-15"
		}
		wantPast(t, l, at(time.Local, 2026, 11, 15), sep, want)
		if ends {
			break
		}
		// and the same again from the same files
		if err := os.WriteFile(path, state, 0o600); err != nil {
			t.Fatal(err)
		}
		if err := os.Rename(PastPath(path), away); err != nil {
			t.Fatal(err)
		}
		if err := os.Mkdir(PastPath(path), 0o700); err != nil {
			t.Fatal(err)
		}
	}
}

// A newer host's file stays as it is, whatever this one counts.
func TestPastNewerFileIsLeftAlone(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	mustSave(t, l, path)
	newer := `{"version":2,"years":[]}`
	if err := os.WriteFile(PastPath(path), []byte(newer), 0o600); err != nil {
		t.Fatal(err)
	}
	l, err := LoadLedger(path, at(time.Local, 2026, 11, 2), 0, 1)
	if !errors.Is(err, errPastNewer) {
		t.Fatalf("error %v", err)
	}
	mustSave(t, l, path)
	if data, err := os.ReadFile(PastPath(path)); err != nil || string(data) != newer {
		t.Fatalf("the file was changed: %v %s", err, data)
	}
}

// An older host ended the first month, which began part-way: the month it left running does not
// take that first day.
func TestPastAfterAnOlderHostEndedTheFirstMonth(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 9, 20), 1)
	l.Add(at(time.Local, 2026, 9, 25), 1, 1, 1)
	mustSave(t, l, path)
	kept, err := os.ReadFile(PastPath(path))
	if err != nil {
		t.Fatal(err)
	}
	l.Add(at(time.Local, 2026, 10, 5), 5, 5, 5)
	mustSave(t, l, path)
	if err := os.WriteFile(PastPath(path), kept, 0o600); err != nil {
		t.Fatal(err)
	}
	l = mustLoad(t, path, at(time.Local, 2026, 11, 1), 1)
	wantPast(t, l, at(time.Local, 2026, 11, 1), PastMonth{From: "2026-10-01", To: "2026-10-31", InKB: 5, OutKB: 5, Conn: 5})
}

// Two new CapDays in one period, with a restart after each: the first day stays.
func TestPastAcrossTwoNewCapDays(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 5), 1, 1, 1)
	l.SetCap(at(time.Local, 2026, 10, 20), 0, 15)
	mustSave(t, l, path)
	l = mustLoad(t, path, at(time.Local, 2026, 11, 12), 10) // changed while the host was off
	mustSave(t, l, path)
	l = mustLoad(t, path, at(time.Local, 2026, 11, 13), 10)
	wantPast(t, l, at(time.Local, 2026, 12, 10), PastMonth{From: "2026-10-01", To: "2026-12-09", InKB: 1, OutKB: 1, Conn: 1})
}

// A period that ends while the files are written is in neither: what both hold is from one moment.
func TestPastAndTotalsAreFromOneMoment(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	l := mustLoad(t, path, at(time.Local, 2026, 10, 1), 1)
	l.Add(at(time.Local, 2026, 10, 25), 10, 20, 3)
	stop, done := make(chan bool), make(chan bool)
	go func() { // months that end at any moment, as a look at the metrics page ends them
		defer close(done)
		for now := at(time.Local, 2026, 10, 26); ; now = now.AddDate(0, 0, 10) {
			select {
			case <-stop:
				return
			default:
				l.Add(now, 1, 1, 1)
				time.Sleep(time.Microsecond)
			}
		}
	}()
	for i := 0; i < 50; i++ {
		mustSave(t, l, path)
		var s Totals
		var p pastRecord
		readJSON(t, path, &s)
		readJSON(t, PastPath(path), &p)
		if p.PeriodStart != s.PeriodStart {
			t.Errorf("save %d: the files are from two periods: %d and %d", i, p.PeriodStart, s.PeriodStart)
			break
		}
	}
	close(stop)
	<-done
}

func readJSON(t *testing.T, path string, v any) {
	t.Helper()
	data, err := os.ReadFile(path)
	if err == nil {
		err = json.Unmarshal(data, v)
	}
	if err != nil {
		t.Fatal(err)
	}
}

// Counts at the top of their range are kept there, and the file stays one that can be read.
func TestPastCountsDoNotOverflow(t *testing.T) {
	l := NewLedger(at(time.Local, 2026, 10, 1), 0, 1)
	most := PastMonth{PeriodStart: 1, From: "2026-09-01", To: "2026-09-30", InKB: math.MaxInt64, OutKB: 1, Conn: 1}
	l.enter(most)
	most.PeriodStart = 2
	l.enter(most)
	wantPast(t, l, at(time.Local, 2026, 10, 1), PastMonth{From: "2026-09-01", To: "2026-09-30", InKB: pastMaxCount, OutKB: 2, Conn: 2})
	path := filepath.Join(t.TempDir(), "state.json")
	mustSave(t, l, path)
	if _, err := readPast(PastPath(path)); err != nil {
		t.Fatal(err)
	}
}

// Flying west in the month the totals were made: that month goes on, and the day they were made
// stays its first.
func TestPastTimeZoneChangeInTheFirstMonth(t *testing.T) {
	syd, la := mustZone(t, "Australia/Sydney"), mustZone(t, "America/Los_Angeles")
	l := NewLedger(at(syd, 2026, 10, 9), 0, 1)
	l.Add(at(syd, 2026, 10, 10), 10, 10, 1)
	l.Add(at(la, 2026, 10, 12), 5, 5, 1)
	wantPast(t, l, at(la, 2026, 11, 1), PastMonth{From: "2026-10-09", To: "2026-10-31", InKB: 15, OutKB: 15, Conn: 2})
}

// A new CapDay moves the period's start, so it is on disk as soon as it is taken.
func TestHostSavesANewCapDayAtOnce(t *testing.T) {
	now := at(time.Local, 2026, 10, 20)
	h := testHost(t, "MetricsPort=9981\nCapGB=0\nCapDay=1\n", now)
	mustSave(t, h.ledger, h.statePath())
	if err := os.WriteFile(h.confPath, []byte("MetricsPort=9981\nCapGB=0\nCapDay=15\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	h.reload()
	var s Totals
	var p pastRecord
	readJSON(t, h.statePath(), &s)
	readJSON(t, PastPath(h.statePath()), &p)
	if s.CapDay != 15 || p.CapDay != 15 || p.PeriodStart != s.PeriodStart || p.From != "2026-10-20" {
		t.Fatalf("on disk: %+v, %+v", s, p)
	}
}
