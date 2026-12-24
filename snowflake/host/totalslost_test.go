// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"errors"
	"fmt"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"golang.org/x/sys/windows/svc"
)

// Totals that are lost (state.go, choice.go; PuddleJumper#317). A stopped host connects nowhere,
// so what holds here holds for IPv4 and IPv6 alike.

// limitedHost is newTestHost with a data limit of 100 GB, or none.
func limitedHost(t *testing.T, dir string, limited bool) (*Host, func()) {
	t.Helper()
	h, stop := newTestHostWith(t, dir, map[bool]string{true: "CapGB=100\nCapDay=1\n"}[limited])
	if (h.cfg.CapGB == 100) != limited {
		t.Fatalf("the limit is %d", h.cfg.CapGB)
	}
	return h, stop
}

func goodTotals(now time.Time) string {
	first := time.Date(now.Year(), now.Month(), 1, 0, 0, 0, 0, time.Local)
	return fmt.Sprintf(`{"version":2,"capDay":1,"periodStart":%d,"monthInKB":700,"monthOutKB":0,"monthConnections":3,"day":"%s","dayInKB":5,"dayOutKB":0,"dayConnections":1}`,
		first.Unix(), now.Format(dayLayout))
}

// damagedTotals is every kind of state.json that is there and holds no totals this host can use.
func damagedTotals(now time.Time) map[string]string {
	good := goodTotals(now)
	day := now.Format(dayLayout)
	return map[string]string{
		"empty":                  "",
		"zeros":                  strings.Repeat("\x00", 300),
		"cut short":              good[:len(good)/2],
		"too long":               good + strings.Repeat(" ", 70*1024),
		"an unknown field":       strings.Replace(good, `"day"`, `"extra":1,"day"`, 1),
		"a day that is no day":   strings.Replace(good, day, "2026-13-45", 1),
		"a day not in the month": strings.Replace(good, day, "2026-02-30", 1),
		"a negative count":       strings.Replace(good, "700", "-1", 1),
		"a month too large":      strings.Replace(good, "700", "9007199254740993", 1),
		"a day's count too large": strings.Replace(good, `"dayConnections":1`,
			`"dayConnections":9223372036854775807`, 1),
		"a period far away": strings.Replace(good, `"periodStart":`, `"periodStart":9999`, 1),
	}
}

func put(t *testing.T, path, text string) {
	t.Helper()
	if err := os.WriteFile(path, []byte(text), 0o600); err != nil {
		t.Fatal(err)
	}
}

func holds(t *testing.T, path, want string) {
	t.Helper()
	if data, err := os.ReadFile(path); err != nil || string(data) != want {
		t.Fatalf("%s holds %.80q (%v), want %.80q", filepath.Base(path), data, err, want)
	}
}

func logOf(t *testing.T, data string) string {
	t.Helper()
	text, err := os.ReadFile(filepath.Join(data, "snowflake.log"))
	if err != nil {
		t.Fatal(err)
	}
	return string(text)
}

func absent(t *testing.T, path string) {
	t.Helper()
	if _, err := os.Lstat(path); !errors.Is(err, os.ErrNotExist) {
		t.Fatalf("%s is there (%v)", filepath.Base(path), err)
	}
}

func dataOf(t *testing.T, dir string) string {
	t.Helper()
	data := filepath.Join(dir, "data")
	if err := os.MkdirAll(data, 0o700); err != nil {
		t.Fatal(err)
	}
	return data
}

// With a data limit set, damaged totals stop sharing until the person starts it, through every
// restart, and once; the damaged file is kept under its other name.
func TestLostTotalsWithALimitWaitForThePerson(t *testing.T) {
	for name, text := range damagedTotals(time.Now()) {
		t.Run(name, func(t *testing.T) {
			logTo(t)
			dir := t.TempDir()
			data := dataOf(t, dir)
			state := filepath.Join(data, "state.json")
			put(t, state, text)
			for i := 0; i < 3; i++ { // a restart of the service, then of the PC
				h, stop := limitedHost(t, dir, true)
				if h.desired() || h.state() != StatePausedTotals || !h.Stopped() || h.capPaused {
					t.Fatalf("start %d: wants to share %v, state %s", i+1, h.desired(), h.state())
				}
				h.command("pause") // a stop on top of it changes nothing
				h.saveTotals(true)
				stop()
				holds(t, stoppedPath(data), lostText)
				holds(t, state+badSuffix, text)
				if _, err := LoadLedger(state, time.Now(), 100, 1); err != nil {
					t.Fatalf("no new totals: %v", err)
				}
			}
			h, stop := limitedHost(t, dir, true)
			h.command("continue")
			if !h.desired() {
				t.Fatalf("after a start: state %s", h.state())
			}
			stop()
			absent(t, stoppedPath(data))
			h, stop = limitedHost(t, dir, true)
			defer stop()
			if !h.desired() || h.state() == StatePausedTotals {
				t.Fatalf("the start did not end it: state %s", h.state())
			}
			if n := strings.Count(logOf(t, data), "how much of the data limit is used is not known"); n != 1 {
				t.Errorf("said %d times", n)
			}
		})
	}
}

// Without a limit nothing waits: the file is kept under its other name and sharing goes on.
func TestLostTotalsWithoutALimitGoOn(t *testing.T) {
	logTo(t)
	for name, text := range damagedTotals(time.Now()) {
		dir := t.TempDir()
		data := dataOf(t, dir)
		put(t, filepath.Join(data, "state.json"), text)
		h, stop := limitedHost(t, dir, false)
		if !h.desired() {
			t.Errorf("%s: state %s", name, h.state())
		}
		stop()
		holds(t, filepath.Join(data, "state.json"+badSuffix), text)
		absent(t, stoppedPath(data))
	}
}

// A first start, totals that can be used, and a power cut that left a good copy beside a half
// written one are no loss.
func TestWhatIsNoLossOfTheTotals(t *testing.T) {
	logTo(t)
	now := time.Now()
	for name, files := range map[string]map[string]string{
		"a first start":               {},
		"good totals":                 {"state.json": goodTotals(now)},
		"a power cut":                 {"state.json": goodTotals(now), ".state-123.tmp": "{"},
		"a power cut, nothing before": {".state-123.tmp": "{"},
		"the past months damaged":     {"state.json": goodTotals(now), pastName: "{"},
		"the last days damaged":       {"state.json": goodTotals(now), daysName: "{"},
	} {
		dir := t.TempDir()
		data := dataOf(t, dir)
		for f, text := range files {
			put(t, filepath.Join(data, f), text)
		}
		h, stop := limitedHost(t, dir, true)
		if !h.desired() {
			t.Errorf("%s: state %s", name, h.state())
		}
		tot, _ := h.ledger.Snapshot(now)
		if _, good := files["state.json"]; good && tot.MonthInKB != 700 {
			t.Errorf("%s: %+v", name, tot)
		}
		stop()
		absent(t, stoppedPath(data))
		absent(t, filepath.Join(data, "state.json"+badSuffix))
	}
}

// A newer host's totals file is never moved or written over, with a limit or without, nor is
// the file that says when its totals were made.
func TestANewerHostsTotalsAreLeftAlone(t *testing.T) {
	logTo(t)
	for _, limited := range []bool{true, false} {
		dir := t.TempDir()
		data := dataOf(t, dir)
		state := filepath.Join(data, "state.json")
		newer := `{"version":3,"periods":[{"kb":5}]}`
		put(t, state, newer)
		put(t, SincePath(state), "since")
		for i := 0; i < 2; i++ {
			h, stop := limitedHost(t, dir, limited)
			if h.desired() == limited || limited && h.state() != StatePausedTotals {
				t.Fatalf("limit %v: state %s", limited, h.state())
			}
			h.command("continue")
			h.ledger.Add(time.Now(), 5000, 5000, 1)
			h.saveTotals(true)
			stop()
			holds(t, state, newer)
			holds(t, SincePath(state), "since")
			absent(t, state+badSuffix)
		}
	}
}

// While the wait cannot be put in the data folder it holds in memory and the damaged file stays
// in its place, so the next start finds it; once it can be, both are done.
func TestLostTotalsStayInPlaceUntilTheWaitIsKept(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	state := filepath.Join(data, "state.json")
	put(t, state, "{")
	put(t, SincePath(state), "since")
	was := openStopped
	t.Cleanup(func() { openStopped = was })
	openStopped = func(string, int, os.FileMode) (*os.File, error) { return nil, errors.New("planted") }
	for i := 0; i < 2; i++ {
		h, stop := limitedHost(t, dir, true)
		if h.state() != StatePausedTotals || h.choiceSaved {
			t.Fatalf("state %s, saved %v", h.state(), h.choiceSaved)
		}
		h.saveTotals(true)
		h.tick()
		h.saveTotals(true)
		stop()
		holds(t, state, "{")
		holds(t, SincePath(state), "since")
		absent(t, state+badSuffix)
	}
	if !strings.Contains(logOf(t, data), "not kept through a restart yet") {
		t.Error("the failure is not in the log")
	}
	h, stop := limitedHost(t, dir, true)
	openStopped = was
	h.tick()
	h.saveTotals(true)
	stop()
	holds(t, stoppedPath(data), lostText)
	holds(t, state+badSuffix, "{")
	// the damaged totals' own since-file went with them, and the new ones have theirs
	if l, err := LoadLedger(state, time.Now(), 100, 1); err != nil || l.Since() == 0 {
		t.Fatalf("counted since %d (%v)", l.Since(), err)
	}
}

// Over a stop of the person's the name is there whatever happens; the word may not be. A file that
// cannot be opened, or that takes only a part of it, is not the word: the damaged totals stay, and
// it is tried again.
func TestTheWordHasToBeThereBeforeTheTotalsGo(t *testing.T) {
	was := openStopped
	t.Cleanup(func() { openStopped = was })
	for name, open := range map[string]func(string, int, os.FileMode) (*os.File, error){
		"cannot be opened": func(string, int, os.FileMode) (*os.File, error) { return nil, errors.New("planted") },
		"cannot be written": func(p string, f int, m os.FileMode) (*os.File, error) {
			made, err := was(p, f, m)
			if err != nil {
				return nil, err
			}
			made.Close()
			return os.Open(p) // cut to nothing, and it takes no text now
		},
	} {
		t.Run(name, func(t *testing.T) {
			logTo(t)
			dir := t.TempDir()
			data := dataOf(t, dir)
			state := filepath.Join(data, "state.json")
			put(t, state, "{")
			if err := writeStopped(data, time.Now().Unix()-60, false); err != nil {
				t.Fatal(err)
			}
			openStopped, fsync = open, func(*os.File) error { return nil }
			t.Cleanup(func() { openStopped, fsync = was, func(f *os.File) error { return f.Sync() } })
			h, stop := limitedHost(t, dir, true)
			h.saveTotals(true)
			stop()
			if h.state() != StatePausedTotals || h.choiceSaved {
				t.Fatalf("state %s, saved %v", h.state(), h.choiceSaved)
			}
			holds(t, state, "{")
			absent(t, state+badSuffix)
			openStopped = was
			h, stop = limitedHost(t, dir, true)
			h.saveTotals(true)
			stop()
			if h.state() != StatePausedTotals {
				t.Fatalf("state %s", h.state())
			}
			holds(t, stoppedPath(data), lostText)
			holds(t, state+badSuffix, "{")
		})
	}
}

// A start ends the wait even where its file could not be deleted: a stop made after it is the
// person's own, with its time.
func TestAStopAfterTheStartIsNotTheWait(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	state := filepath.Join(data, "state.json")
	for _, ended := range []bool{false, true} { // the stop taken by the host, and after it has ended
		put(t, state, "{")
		h, stop := limitedHost(t, dir, true)
		h.command("continue")
		h.saveTotals(true)
		put(t, stoppedPath(data), lostText) // as if it could not be deleted
		if ended {
			stop()
			if err := h.AfterRun("pause"); err != nil {
				t.Fatal(err)
			}
		} else {
			h.command("pause")
			stop()
		}
		if stopped, since, err := readStopped(data, time.Now()); !stopped || since == 0 || err != nil {
			t.Fatalf("read as %v, %d, %v", stopped, since, err)
		}
		h, stop = limitedHost(t, dir, true)
		stop()
		if h.state() != StatePausedUser {
			t.Fatalf("state %s", h.state())
		}
		if err := clearStopped(data); err != nil {
			t.Fatal(err)
		}
	}
	// while it is not known what the file says, a stop takes nothing from it
	put(t, stoppedPath(data), lostText)
	h, stop := limitedHost(t, dir, true)
	h.userPaused, h.choiceUnread, h.totalsLost = true, true, false
	h.command("pause")
	stop()
	holds(t, stoppedPath(data), lostText)
}

// The damaged file keeps its name until the new one is safely on the disk: with neither there, the
// next start would be a first one, which says nothing.
func TestTheDamagedFileStaysUntilTheNewOneIsWritten(t *testing.T) {
	path := filepath.Join(t.TempDir(), "state.json")
	put(t, path, "{")
	l, err := LoadLedger(path, time.Now(), 100, 1)
	if err == nil {
		t.Fatal("not damaged")
	}
	l.LetGo()
	called := false
	if err := writeReplacingAfter(path, "no/such/*.tmp", nil, func() error { called = true; return nil }); err == nil || called {
		t.Fatalf("%v, called %v", err, called)
	}
	refused := errors.New("planted")
	if err := writeReplacingAfter(path, ".state-*.tmp", []byte("new"), func() error {
		if tmp, _ := filepath.Glob(filepath.Join(filepath.Dir(path), ".state-*.tmp")); len(tmp) != 1 {
			t.Errorf("%d new files written before the old one goes", len(tmp))
		} else {
			holds(t, tmp[0], "new")
		}
		return refused
	}); err != refused {
		t.Fatal(err)
	}
	holds(t, path, "{")
	if left, _ := filepath.Glob(filepath.Join(filepath.Dir(path), "*.tmp")); len(left) != 0 {
		t.Fatalf("left behind: %v", left)
	}
	if err := l.Save(path, true); err != nil {
		t.Fatal(err)
	}
	holds(t, path+badSuffix, "{")
	if _, err := LoadLedger(path, time.Now(), 100, 1); err != nil {
		t.Fatal(err)
	}
}

// A damaged file that cannot be put aside is not written over, and the wait holds.
func TestDamagedTotalsThatCannotBePutAsideStay(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	state := filepath.Join(data, "state.json")
	put(t, state, "{")
	if err := os.MkdirAll(filepath.Join(state+badSuffix, "x"), 0o700); err != nil {
		t.Fatal(err)
	}
	h, stop := limitedHost(t, dir, true)
	h.saveTotals(true)
	holds(t, state, "{")
	if h.state() != StatePausedTotals {
		t.Fatalf("state %s", h.state())
	}
	if err := os.RemoveAll(state + badSuffix); err != nil {
		t.Fatal(err)
	}
	h.saveTotals(false)
	stop()
	holds(t, state+badSuffix, "{")
	if _, err := LoadLedger(state, time.Now(), 100, 1); err != nil {
		t.Fatal(err)
	}
}

// A second damaged file takes the first one's place: there is one copy, however often it happens.
func TestOneDamagedCopyIsKept(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	state := filepath.Join(data, "state.json")
	for _, text := range []string{"{1", "{2"} {
		put(t, state, text)
		_, stop := limitedHost(t, dir, false)
		stop()
		holds(t, state+badSuffix, text)
	}
}

// The person had stopped sharing already: that stop stands, and the loss is what is said. What
// the file then holds is a stop with no time to a host or a helper that does not know the word.
func TestLostTotalsOverAStop(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	put(t, filepath.Join(data, "state.json"), "{")
	if err := writeStopped(data, time.Now().Unix()-60, false); err != nil {
		t.Fatal(err)
	}
	h, stop := limitedHost(t, dir, true)
	if h.state() != StatePausedTotals || h.stoppedSince != 0 {
		t.Fatalf("state %s since %d", h.state(), h.stoppedSince)
	}
	stop()
	holds(t, stoppedPath(data), lostText)
	if stopped, since, err := readStopped(data, time.Now()); !stopped || since != 0 || err != nil {
		t.Fatalf("read as %v, %d, %v", stopped, since, err)
	}
	if len(lostText) > maxStoppedSize {
		t.Fatal("longer than a stop's file may be")
	}
	// a stop asked for by a start argument, or kept after the host has ended, leaves the word
	for _, fresh := range []bool{true, false} {
		if err := writeStopped(data, time.Now().Unix(), fresh); err != nil {
			t.Fatal(err)
		}
		holds(t, stoppedPath(data), lostText)
	}
	h, stop = limitedHost(t, dir, true)
	stop()
	if err := h.AfterRun("pause"); err != nil {
		t.Fatal(err)
	}
	holds(t, stoppedPath(data), lostText)
}

// A reset can take the data limit as well. The damaged totals stay all the same, so once a limit is
// saved again the next start says that the count was lost.
func TestLostTotalsOutlastAResetThatTookTheLimit(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	totals := filepath.Join(data, "state.json")
	put(t, totals, "{")
	put(t, stoppedPath(data), resetText)
	h, stop := limitedHost(t, dir, false)
	if err := h.ledger.Save(h.statePath(), true); err != nil {
		t.Fatal(err)
	}
	stop()
	holds(t, totals, "{")
	absent(t, totals+badSuffix)
	put(t, stoppedPath(data), "")
	h, stop = limitedHost(t, dir, true)
	defer stop()
	if h.desired() || !h.totalsLost {
		t.Fatalf("wants to share %v, totals lost %v", h.desired(), h.totalsLost)
	}
	holds(t, stoppedPath(data), lostText)
}

// A stop that says the settings were reset is not written over: that is said first. The damaged
// totals stay where they are until sharing is started, and it stays stopped until then.
func TestLostTotalsLeaveASettingsResetStanding(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	totals := filepath.Join(data, "state.json")
	put(t, totals, "{")
	put(t, stoppedPath(data), resetText)
	for i := 0; i < 2; i++ {
		h, stop := limitedHost(t, dir, true)
		if h.desired() || h.state() != StatePausedUser {
			t.Fatalf("start %d: wants to share %v, state %s", i+1, h.desired(), h.state())
		}
		stop()
		holds(t, stoppedPath(data), resetText)
		holds(t, totals, "{")
		absent(t, totals+badSuffix)
	}
	h, stop := limitedHost(t, dir, true)
	h.command("continue") // it ends neither: the settings come first
	if err := h.ledger.Save(h.statePath(), true); err != nil {
		t.Fatal(err)
	}
	holds(t, stoppedPath(data), resetText)
	holds(t, totals, "{")
	put(t, stoppedPath(data), "") // the settings are saved
	h.command("continue")
	if err := h.ledger.Save(h.statePath(), true); err != nil {
		t.Fatal(err)
	}
	stop()
	absent(t, stoppedPath(data))
	holds(t, totals+badSuffix, "{")
	h, stop = limitedHost(t, dir, true)
	defer stop()
	if !h.desired() {
		t.Fatalf("still waiting after a start: %s", h.state())
	}
}

// A limit set or taken away later does not end the wait: only a start does.
func TestALimitChangeDoesNotEndTheWait(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	put(t, filepath.Join(dataOf(t, dir), "state.json"), "{")
	_, stop := limitedHost(t, dir, true)
	stop()
	h, stop := limitedHost(t, dir, false)
	defer stop()
	if h.state() != StatePausedTotals {
		t.Fatalf("state %s", h.state())
	}
}

// The status page gives the wait its own state, and Windows is told Paused.
func TestLostTotalsAreSaidToTheAppAndToWindows(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	put(t, filepath.Join(data, "state.json"), "{")
	page := ""
	x := startSvcWith(t, dir, nil, "CapGB=100\n", nil)
	x.expect(svc.Running)
	x.expect(svc.PausePending)
	x.expect(svc.Paused)
	for i := 0; i < 50 && !strings.Contains(page, `sgc_snowflake_state{state="paused_totals"} 1`); i++ {
		time.Sleep(20 * time.Millisecond)
		page = pageOf(x.host)
	}
	if !strings.Contains(page, `sgc_snowflake_state{state="paused_totals"} 1`) || strings.Contains(page, "paused_cap") {
		t.Fatalf("the page does not say it:\n%.600s", page)
	}
	x.stop()
	holds(t, stoppedPath(data), lostText)
}

func pageOf(h *Host) string {
	r := httptest.NewRequest("GET", fmt.Sprintf("http://127.0.0.1:%d/metrics", h.cfg.MetricsPort), nil)
	r.Header.Set("Authorization", "Bearer "+h.statusKey)
	w := httptest.NewRecorder()
	h.srv.Handler.ServeHTTP(w, r)
	return w.Body.String()
}

// A log that cannot be opened stops nothing: the host shares, says it where it can, and writes
// the log again once it can be opened.
func TestALogThatCannotBeOpenedStopsNothing(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	path := filepath.Join(dataOf(t, dir), "snowflake.log")
	if err := os.MkdirAll(filepath.Join(path, "x"), 0o700); err != nil {
		t.Fatal(err)
	}
	h, stop := limitedHost(t, dir, true)
	stop()
	if !h.desired() {
		t.Fatalf("state %s", h.state())
	}
	var console bytes.Buffer
	h, err := NewHost(h.confPath, &console)
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(console.String(), "the log could not be opened") {
		t.Errorf("the terminal says:\n%s", console.String())
	}
	if err := os.RemoveAll(path); err != nil {
		t.Fatal(err)
	}
	h.command("pause")
	h.srv.Close()
	<-h.srvDone
	h.logFile.Close()
	if data, _ := os.ReadFile(path); !bytes.Contains(data, []byte("host: paused")) {
		t.Errorf("the log holds %q", data)
	}
}

// A since-file that cannot be read now stays, and gives its time at the next start.
func TestASinceFileThatCannotBeReadStays(t *testing.T) {
	now := time.Now()
	dir := t.TempDir()
	state := filepath.Join(dir, "state.json")
	l, err := LoadLedger(state, now, 100, 1)
	if err != nil {
		t.Fatal(err)
	}
	if err := l.RecordSince(state); err != nil {
		t.Fatal(err)
	}
	since, _ := os.ReadFile(SincePath(state))
	release := holdAlone(t, SincePath(state))
	l, err = LoadLedger(state, now, 100, 1)
	if err != nil || l.Since() != 0 {
		t.Fatalf("held: since %d, %v", l.Since(), err)
	}
	release()
	if err := l.Save(state, true); err != nil {
		t.Fatal(err)
	}
	holds(t, SincePath(state), string(since))
	if l, err = LoadLedger(state, now, 100, 1); err != nil || l.Since() != now.Unix() {
		t.Fatalf("let go: since %d, %v", l.Since(), err)
	}
}

// Only the words themselves are a reason: another text of the same length is a stop and no more.
func TestTheWordIsReadWhole(t *testing.T) {
	data := t.TempDir()
	for _, text := range []string{lostText, resetText} {
		for _, c := range []struct {
			content string
			want    bool
		}{{text, true}, {strings.Repeat("1", len(text)-1) + "\n", false}, {strings.ToUpper(text), false}, {text[:len(text)-2] + "x\n", false}, {text[:len(text)-1], false}, {text + "\n", false}} {
			put(t, stoppedPath(data), c.content)
			if got := stopSays(data, text); got != c.want {
				t.Errorf("stopSays(%q) with %q in the file = %v", text, c.content, got)
			}
		}
	}
}
