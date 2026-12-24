// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"net"
	"net/http"
	"path/filepath"
	"strings"
	"testing"
	"time"
)

// Totals that cannot be saved (saveTotals, checkUnsaved). Both address families are one count.

// unsavedHost is a host with a clock the test moves, and its state.json's path.
func unsavedHost(t *testing.T, limited bool) (h *Host, state string, on func(time.Duration)) {
	t.Helper()
	h, stop := limitedHost(t, t.TempDir(), limited)
	t.Cleanup(stop)
	now := time.Now()
	h.now = func() time.Time { return now }
	h.readHint = func() (connectionHint, error) { return connectionHint{}, errors.New("not asked") }
	h.lastSave = now
	return h, h.statePath(), func(d time.Duration) { now = now.Add(d); h.tick() }
}

func wantSaved(t *testing.T, h *Host, want float64) {
	t.Helper()
	if v, ok := seriesValue(pageOf(h), "sgc_snowflake_totals_saved"); !ok || v != want {
		t.Fatalf("the page says totals_saved %v (%v), want %v", v, ok, want)
	}
}

// With a data limit set, sharing waits once the totals could not be saved for five minutes, and goes
// on by itself when they can be; the page says so all the while.
func TestSharingWaitsForTotalsThatCannotBeSaved(t *testing.T) {
	out := logTo(t)
	h, state, on := unsavedHost(t, true)
	wantSaved(t, h, 1)
	back := unreadable(t, state)
	h.ledger.Add(h.now(), 1000, 0, 1)
	on(time.Minute) // the first save that fails
	wantSaved(t, h, 0)
	if !h.desired() {
		t.Fatal("one failed save stopped sharing")
	}
	on(4 * time.Minute)
	if !h.desired() {
		t.Fatal("stopped after four minutes")
	}
	on(time.Minute)
	if h.desired() || h.state() != StatePausedUnsaved || h.Stopped() {
		t.Fatalf("after five minutes: wants to share %v, state %s", h.desired(), h.state())
	}
	for range maxHTTPErrors { // a clean process would count from the last save
		h.status.httpError()
	}
	on(2 * time.Hour)
	if h.desired() || h.quit {
		t.Fatalf("two hours later: wants to share %v, ends %v", h.desired(), h.quit)
	}
	back()
	h.status = newStatus()
	h.ledger.Add(h.now(), 1000, 0, 1)
	on(time.Minute)
	on(10 * time.Second)
	if !h.desired() || h.unsavedPaused {
		t.Fatalf("the totals are saved: wants to share %v, state %s", h.desired(), h.state())
	}
	l, err := LoadLedger(state, h.now(), 100, 1)
	if err != nil {
		t.Fatal(err)
	}
	s, _ := l.Snapshot(h.now())
	kb := s.MonthInKB
	for _, m := range l.past { // the test's clock can pass the end of a month
		kb += m.InKB
	}
	if kb != 2000 {
		t.Fatalf("saved %d KB, want 2000", kb)
	}
	// the app reads these two lines whole (SharingRecord.cs)
	for _, line := range []string{"host: the totals could not be saved for 5m0s, with a data cap set: paused until they are\n",
		"host: sharing no longer waits for the totals to be saved: resuming\n"} {
		if n := strings.Count(out.String()+logOf(t, h.dataDir), line); n != 1 {
			t.Errorf("%q is said %d times", line, n)
		}
	}
}

// Saves that fail and work by turns reach the limit of lines, and the last line is true all the same.
func TestTheLastLineAboutAWaitIsTrue(t *testing.T) {
	logTo(t)
	h, state, on := unsavedHost(t, true)
	last := func() string {
		text := logOf(t, h.dataDir)
		paused, resumed := strings.LastIndex(text, "paused until they are"), strings.LastIndex(text, "to be saved: resuming")
		if paused > resumed {
			return "paused"
		}
		return "resumed"
	}
	fail := func() (back func()) {
		back = unreadable(t, state)
		h.ledger.Add(h.now(), 1, 0, 1)
		on(time.Minute)
		on(5 * time.Minute)
		return back
	}
	for range 3 { // the six lines of an hour
		fail()()
		on(time.Minute)
	}
	fail()
	if !h.unsavedPaused || last() != "resumed" {
		t.Fatalf("this test says nothing: waits %v, and the last line says %s", h.unsavedPaused, last())
	}
	on(time.Hour)
	if !h.unsavedPaused || last() != "paused" {
		t.Fatalf("an hour later: waits %v, and the last line says %s", h.unsavedPaused, last())
	}
}

// Totals that cannot be written at the start are said on the page at once.
func TestTotalsNotSavedAtTheStartAreSaid(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	state := filepath.Join(data, "state.json")
	put(t, state, "{")
	folderAt(t, state+badSuffix) // the damaged file cannot be put aside, so the new one has no place
	h, stop := limitedHost(t, dir, false)
	defer stop()
	wantSaved(t, h, 0)
	if !strings.Contains(logOf(t, data), "could not save the totals: putting the damaged state.json aside") {
		t.Fatal("the log does not say why")
	}
}

// Without a limit there is nothing to go over: sharing goes on, and only the page and the log say it.
// A limit that is set meanwhile waits at once, and one that is taken away ends the wait.
func TestTotalsThatCannotBeSavedWithoutALimit(t *testing.T) {
	logTo(t)
	h, state, on := unsavedHost(t, false)
	unreadable(t, state)
	h.ledger.Add(h.now(), 1000, 0, 1)
	on(time.Minute)
	on(time.Hour)
	wantSaved(t, h, 0)
	if !h.desired() {
		t.Fatal("sharing stopped with no limit set")
	}
	h.cfg.CapGB = 100
	h.checkUnsaved(h.now())
	if h.desired() {
		t.Fatal("a limit that was set does not wait")
	}
	h.cfg.CapGB = 0
	h.checkUnsaved(h.now())
	if !h.desired() {
		t.Fatal("still waits with no limit")
	}
}

// Past months or days that cannot be written are no reason to wait: the limit is counted in
// state.json, and so is what the days lack when the totals follow the clock (lostDays).
func TestOnlyTheTotalsThemselvesAreWaitedFor(t *testing.T) {
	logTo(t)
	h, state, on := unsavedHost(t, true)
	h.saveTotals(true)
	unreadable(t, PastPath(state))
	h.ledger.pastDirty = true
	for range 10 {
		h.ledger.Add(h.now(), 1, 0, 1) // so that state.json is written each time
		on(time.Minute)
	}
	wantSaved(t, h, 1)
	if !h.desired() {
		t.Fatal("sharing waits for the past months")
	}
}

// A newer host's totals stay as they are, so this one's are never saved, and the page says so.
func TestTotalsBesideANewerHostsAreNotSaved(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	put(t, filepath.Join(dataOf(t, dir), "state.json"), `{"version":99}`)
	h, stop := limitedHost(t, dir, false)
	defer stop()
	wantSaved(t, h, 0)
	h.saveTotals(true)
	wantSaved(t, h, 0)
}

// The time the count began is recorded as soon as it can be, when that failed at the start.
func TestWhenTheTotalsWereMadeIsRecordedLater(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	since := SincePath(filepath.Join(dataOf(t, dir), "state.json"))
	back := folderAt(t, since) // it can be neither deleted nor replaced
	h, stop := limitedHost(t, dir, false)
	defer stop()
	h.saveTotals(false)
	back()
	made := h.ledger.Since()
	h.saveTotals(false)
	l, err := LoadLedger(h.statePath(), time.Now(), 0, 1)
	if err != nil || l.Since() != made || made == 0 {
		t.Fatalf("after a restart: counted since %d (%v), want %d", l.Since(), err, made)
	}
}

// brokenListener is a port that stops by itself.
type brokenListener struct{ net.Listener }

func (brokenListener) Accept() (net.Conn, error) { return nil, errors.New("planted") }

// A status page that stops by itself is served again on the same port.
func TestTheStatusPageIsServedAgain(t *testing.T) {
	out := logTo(t)
	port := freePort(t)
	conf := writeTestConf(t, port)
	ln, err := listenMetrics(port)
	if err != nil {
		t.Fatal(err)
	}
	h := &Host{confPath: conf, dataDir: dataOf(t, filepath.Dir(conf)), statusKey: newStatusKey(), srvDone: make(chan struct{}),
		srvStop: make(chan struct{})}
	h.srv = newMetricsServer(http.HandlerFunc(func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusOK) }))
	go h.serveStatus(brokenListener{ln}, port, 20*time.Millisecond)
	waitForStatus(t, port, conf, http.StatusOK)
	h.stopStatus()
	for _, line := range []string{"the status page stopped, and is tried again: planted", "the status page is on"} {
		if n := strings.Count(out.String(), line); n != 1 {
			t.Errorf("%q is said %d times:\n%s", line, n, out)
		}
	}
}
