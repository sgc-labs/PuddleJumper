// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"fmt"
	"io/fs"
	"log"
	"net"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"
)

// What each thing found under the name says: only a name that is not there means sharing.
func TestStoppedFileReadings(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	then := now.Add(-48 * time.Hour).Unix()
	cases := []struct {
		name        string
		make        func(path string) error
		wantStopped bool
		wantSince   int64
	}{
		{"nothing there", func(string) error { return nil }, false, 0},
		{"an empty file", func(p string) error { return os.WriteFile(p, nil, 0o600) }, true, 0},
		{"a time", func(p string) error { return os.WriteFile(p, []byte(fmt.Sprintf("%d\n", then)), 0o600) }, true, then},
		{"a time without its line end", func(p string) error { return os.WriteFile(p, []byte(fmt.Sprint(then)), 0o600) }, true, then},
		{"a time later than now", func(p string) error { return os.WriteFile(p, []byte(fmt.Sprint(now.Unix()+60)), 0o600) }, true, 0},
		{"words", func(p string) error { return os.WriteFile(p, []byte("no"), 0o600) }, true, 0},
		{"a negative time", func(p string) error { return os.WriteFile(p, []byte("-5"), 0o600) }, true, 0},
		{"a time cut short", func(p string) error { return os.WriteFile(p, []byte(fmt.Sprint(then)[:9]), 0o600) }, true, 0},
		{"a time before 2026", func(p string) error { return os.WriteFile(p, []byte("1767225599"), 0o600) }, true, 0},
		{"a long file", func(p string) error { return os.WriteFile(p, []byte(strings.Repeat("1", 4096)), 0o600) }, true, 0},
		{"a folder", func(p string) error { return os.Mkdir(p, 0o700) }, true, 0},
	}
	for _, c := range cases {
		dir := t.TempDir()
		if err := c.make(stoppedPath(dir)); err != nil {
			t.Fatal(err)
		}
		stopped, since, err := readStopped(dir, now)
		if stopped != c.wantStopped || since != c.wantSince || err != nil {
			t.Errorf("%s: stopped %v since %d (%v), want %v since %d", c.name, stopped, since, err, c.wantStopped, c.wantSince)
		}
	}
}

// A name Windows will not answer about is read as stopped: the host starts stopped, says why
// in its log, and the status page says the choice is not saved.
func TestAStopThatCannotBeReadIsTakenAsStopped(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	refused := &fs.PathError{Op: "CreateFile", Path: "stopped", Err: fs.ErrPermission}
	lstat = func(string) (fs.FileInfo, error) { return nil, refused }
	t.Cleanup(func() { lstat = os.Lstat })
	if stopped, since, err := readStopped(t.TempDir(), now); !stopped || since != 0 || !errors.Is(err, fs.ErrPermission) {
		t.Fatalf("a refusal: stopped %v since %d (%v)", stopped, since, err)
	}
	h := testHost(t, "MetricsPort=9981\n", now)
	out := logTo(t)
	h.readChoice(now)
	if h.desired() || h.state() != StatePausedUser || h.choiceSaved || h.status.View().ChoiceSaved {
		t.Fatalf("the host: wants to share %v, state %s, saved %v", h.desired(), h.state(), h.choiceSaved)
	}
	if !strings.Contains(out.String(), "could not be read, so it is taken as stopped") || !strings.Contains(out.String(), "host: paused\n") {
		t.Fatalf("the log:\n%s", out)
	}
}

// The file is made once: a second stop keeps the first one's time, and a start deletes it.
func TestStoppedFileIsMadeOnceAndDeleted(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	dir := t.TempDir()
	if err := clearStopped(dir); err != nil {
		t.Fatalf("deleting a file that is not there: %v", err)
	}
	first := now.Add(-time.Hour).Unix()
	if err := writeStopped(dir, first, false); err != nil {
		t.Fatal(err)
	}
	if err := writeStopped(dir, now.Unix(), false); err != nil {
		t.Fatal(err)
	}
	if stopped, since, err := readStopped(dir, now); !stopped || since != first || err != nil {
		t.Fatalf("after two stops: stopped %v since %d (%v), want the first, %d", stopped, since, err, first)
	}
	// a stop the person has just made, over a file an earlier start could not delete, has its own time
	if err := writeStopped(dir, now.Unix(), true); err != nil {
		t.Fatal(err)
	}
	if stopped, since, err := readStopped(dir, now); !stopped || since != now.Unix() || err != nil {
		t.Fatalf("after a new stop over an old file: stopped %v since %d (%v), want %d", stopped, since, err, now.Unix())
	}
	left, err := os.ReadDir(dir)
	if err != nil || len(left) != 1 || left[0].Name() != stoppedName {
		t.Fatalf("the folder holds %v (%v), want only %q", left, err, stoppedName)
	}
	if err := clearStopped(dir); err != nil {
		t.Fatal(err)
	}
	if stopped, _, err := readStopped(dir, now); stopped || err != nil {
		t.Fatalf("after a start: stopped %v (%v)", stopped, err)
	}
	// a stop with no time known makes an empty file
	if err := writeStopped(dir, 0, false); err != nil {
		t.Fatal(err)
	}
	if fi, err := os.Stat(stoppedPath(dir)); err != nil || fi.Size() != 0 {
		t.Fatalf("a stop with no time: %v, %v", fi, err)
	}
}

// newTestHost starts a host as the service does, on a free loopback port, with every endpoint
// on this PC's loopback address; stop ends its status page.
func newTestHost(t *testing.T, dir string) (h *Host, stop func()) {
	t.Helper()
	return newTestHostWith(t, dir, "")
}

// newTestHostWith is newTestHost with more lines in the settings.
func newTestHostWith(t *testing.T, dir, more string) (h *Host, stop func()) {
	t.Helper()
	ln, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	port := ln.Addr().(*net.TCPAddr).Port
	ln.Close()
	conf := filepath.Join(dir, "snowflake.conf")
	text := fmt.Sprintf("MetricsPort=%d\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/probe\n%s", port, more)
	if err := os.WriteFile(conf, []byte(text), 0o600); err != nil {
		t.Fatal(err)
	}
	h, err = NewHost(conf, nil)
	if err != nil {
		t.Fatal(err)
	}
	return h, func() {
		h.srv.Close()
		<-h.srvDone
		h.logFile.Close()
	}
}

// The person's stop outlasts the process: a host that starts after it wants no run and says
// paused_user, however often it starts, until they start sharing again (PuddleJumper#278).
// It is the same for IPv4 and IPv6: with no run, nothing connects over either.
func TestAStopOutlastsTheProcess(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	h, stop := newTestHost(t, dir)
	if !h.desired() {
		t.Fatal("a new host does not want to share")
	}
	h.command("pause")
	stop()
	for i := 0; i < 2; i++ { // a restart of the service, then of the PC
		h, stop = newTestHost(t, dir)
		if h.desired() || h.state() != StatePausedUser {
			t.Fatalf("start %d after a stop: wants to share %v, state %s", i+1, h.desired(), h.state())
		}
		stop()
	}
	h, stop = newTestHost(t, dir)
	h.command("continue")
	stop()
	h, stop = newTestHost(t, dir)
	defer stop()
	if !h.desired() || h.state() == StatePausedUser {
		t.Fatalf("after starting again: wants to share %v, state %s", h.desired(), h.state())
	}
}

// A host that starts stopped starts no proxy run, at its start and at every tick after, so
// it opens no connection to anywhere over IPv4 or IPv6; the status page says so, and when.
// The log says "paused" after the start line, as it does after a pause.
func TestAStoppedHostStartsNoRun(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	if err := os.Mkdir(filepath.Join(dir, "data"), 0o700); err != nil {
		t.Fatal(err)
	}
	then := time.Now().Add(-72 * time.Hour).Unix()
	if err := writeStopped(filepath.Join(dir, "data"), then, false); err != nil {
		t.Fatal(err)
	}
	h, stop := newTestHost(t, dir)
	defer stop()
	if !h.Stopped() {
		t.Fatal("the host did not start stopped")
	}
	now := h.now()
	h.checkPower(now, true)
	for i := 0; i < 5; i++ {
		h.reconcile()
		h.tick()
	}
	if h.cur != nil || h.status.View().Starts != 0 {
		t.Fatalf("a stopped host started a run: %v, %d starts", h.cur, h.status.View().Starts)
	}
	v := h.status.View()
	if v.State != StatePausedUser || !v.ChoiceSaved || v.StoppedSince != then {
		t.Fatalf("the status page's view: %+v", v)
	}
	out, err := os.ReadFile(filepath.Join(dir, "data", "snowflake.log"))
	if err != nil {
		t.Fatal(err)
	}
	began := strings.Index(string(out), "host: SGC Labs Snowflake host ")
	paused := strings.Index(string(out), "host: paused\n")
	if began < 0 || paused < began {
		t.Fatalf("the log does not say paused after the start line:\n%s", out)
	}
}

// A choice that cannot be saved still holds for this process, is said once, shows on the
// status page, and is saved as soon as it can be.
func TestAChoiceThatCannotBeSavedHoldsAndIsTriedAgain(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	h.lastSummary = now // no hourly lines in these minutes
	h.choiceSaved = true
	out := logTo(t)
	data := filepath.Join(h.dataDir, "not-there-yet")
	h.dataDir = data
	h.command("pause")
	minutes(h, &now, 3)
	if h.desired() || h.choiceSaved || h.status.View().ChoiceSaved {
		t.Fatalf("a stop that could not be saved: wants to share %v, saved %v", h.desired(), h.choiceSaved)
	}
	if n := strings.Count(out.String(), "not kept through a restart yet"); n != 1 {
		t.Fatalf("not saved is said %d times:\n%s", n, out)
	}
	if err := os.Mkdir(data, 0o700); err != nil {
		t.Fatal(err)
	}
	minutes(h, &now, 1)
	if stopped, since, err := readStopped(data, now); !stopped || since == 0 || err != nil || !h.status.View().ChoiceSaved {
		t.Fatalf("once it could be saved: stopped %v since %d (%v), saved %v", stopped, since, err, h.status.View().ChoiceSaved)
	}
	if n := strings.Count(out.String(), "host: this choice is kept through a restart\n"); n != 1 {
		t.Fatalf("saved is said %d times:\n%s", n, out)
	}

	// a start whose file cannot be deleted (here a folder that is not empty) shares now, and
	// the page says a restart would not keep it
	holdStopped(t, data)
	h.command("continue")
	if !h.desired() || h.status.View().ChoiceSaved || h.status.View().StoppedSince != 0 {
		t.Fatalf("a start that could not be saved: wants to share %v, view %+v", h.desired(), h.status.View())
	}
	if err := os.Remove(filepath.Join(stoppedPath(data), "held")); err != nil {
		t.Fatal(err)
	}
	minutes(h, &now, 1)
	if stopped, _, err := readStopped(data, now); stopped || err != nil || !h.status.View().ChoiceSaved {
		t.Fatalf("once it could be deleted: stopped %v (%v), saved %v", stopped, err, h.status.View().ChoiceSaved)
	}
}

// holdStopped puts a folder that is not empty where the file goes: it reads as stopped and
// cannot be deleted until the folder in it is.
func holdStopped(t *testing.T, data string) {
	t.Helper()
	if err := os.Remove(stoppedPath(data)); err != nil && !os.IsNotExist(err) {
		t.Fatal(err)
	}
	if err := os.MkdirAll(filepath.Join(stoppedPath(data), "held"), 0o700); err != nil {
		t.Fatal(err)
	}
}

// A host that ends with a choice not yet saved tries once more: the next process reads it.
func TestAHostThatEndsSavesTheChoice(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := filepath.Join(dir, "data")
	h, _ := newTestHost(t, dir)
	h.tickEvery = time.Hour
	holdStopped(t, data)
	h.command("continue")
	if h.choiceSaved {
		t.Fatal("the start was saved over a folder that cannot be deleted")
	}
	if err := os.Remove(filepath.Join(stoppedPath(data), "held")); err != nil {
		t.Fatal(err)
	}
	h.shutdown()
	if stopped, _, err := readStopped(data, time.Now()); stopped || err != nil {
		t.Fatalf("after the host ended: stopped %v (%v)", stopped, err)
	}
}

// The status page says whether the choice is saved, and when sharing was stopped only while
// it is and the time is known.
func TestMetricsChoice(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	hc, up := testCollector(now)
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	page := func() string {
		_, p := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics")
		return p
	}
	if v, ok := seriesValue(page(), "sgc_snowflake_choice_saved"); !ok || v != 0 {
		t.Errorf("before the choice is read: choice_saved %v, %v", v, ok)
	}
	hc.status.setChoice(true, 0)
	p := page()
	if v, ok := seriesValue(p, "sgc_snowflake_choice_saved"); !ok || v != 1 {
		t.Errorf("sharing, saved: choice_saved %v, %v", v, ok)
	}
	if _, ok := seriesValue(p, "sgc_snowflake_stopped_since_seconds"); ok {
		t.Error("not stopped, and the page says since when")
	}
	then := now.Add(-time.Hour).Unix()
	hc.status.setChoice(true, then)
	if v, ok := seriesValue(page(), "sgc_snowflake_stopped_since_seconds"); !ok || int64(v) != then {
		t.Errorf("stopped: since %v, %v, want %d", v, ok, then)
	}
}

// A file that Windows could not write to the disk stays where it is, so the doubt reads as
// stopped; the host says the stop is not saved, and has it written at the next try.
func TestAStopThatCouldNotBeWrittenToTheDiskStays(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	h.choiceSaved = true
	logTo(t)
	fails := true
	fsync = func(f *os.File) error {
		if fails {
			return errors.New("the disk did not answer")
		}
		return f.Sync()
	}
	t.Cleanup(func() { fsync = func(f *os.File) error { return f.Sync() } })
	h.command("pause")
	if h.choiceSaved || h.status.View().ChoiceSaved {
		t.Fatal("a stop that was not written to the disk is called saved")
	}
	if stopped, since, err := readStopped(h.dataDir, now); !stopped || since != now.Unix() || err != nil {
		t.Fatalf("the file after a failed write to the disk: stopped %v since %d (%v)", stopped, since, err)
	}
	minutes(h, &now, 1)
	if h.choiceSaved {
		t.Fatal("still failing, and called saved")
	}
	fails = false
	minutes(h, &now, 1)
	if !h.choiceSaved || !h.status.View().ChoiceSaved {
		t.Fatal("not saved once the disk answered")
	}
}

// A start that could not tell whether sharing was stopped stays stopped, and never writes
// that doubt down as the person's stop: once Windows answers, the answer is taken. Here
// there was no stop, so sharing goes on and the next start shares too.
func TestAReadDoubtIsNotWrittenAsAStop(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	calls := 0
	lstat = func(p string) (fs.FileInfo, error) {
		if calls++; calls == 1 {
			return nil, &fs.PathError{Op: "GetFileAttributesEx", Path: p, Err: fs.ErrPermission}
		}
		return os.Lstat(p)
	}
	t.Cleanup(func() { lstat = os.Lstat })
	h, stop := newTestHost(t, dir)
	if !h.Stopped() || h.choiceSaved {
		stop()
		t.Fatalf("the doubt was not taken as stopped: stopped %v, saved %v", h.Stopped(), h.choiceSaved)
	}
	h.checkPower(h.now(), true)
	h.saveChoice() // the tick's retry
	_, err := os.Lstat(stoppedPath(h.dataDir))
	wants, saved := h.desired(), h.status.View().ChoiceSaved
	stop()
	if !os.IsNotExist(err) {
		t.Fatalf("the doubt was written down as a stop: %v", err)
	}
	if !wants || !saved {
		t.Fatalf("once Windows answered that there was no stop: wants to share %v, saved %v", wants, saved)
	}
	out, _ := os.ReadFile(filepath.Join(dir, "data", "snowflake.log"))
	if !strings.Contains(string(out), "host: paused\n") || !strings.Contains(string(out), "host: resumed\n") {
		t.Fatalf("the log does not say paused, then resumed:\n%s", out)
	}
	h2, stop2 := newTestHost(t, dir)
	defer stop2()
	if h2.Stopped() {
		t.Fatal("the next start is stopped")
	}
}

// The same doubt, when there was a stop: the answer is taken, with its time, and the person's
// own stop or start meanwhile ends the doubt at once.
func TestAReadDoubtTakesTheAnswerOrThePersonsChoice(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	then := now.Add(-time.Hour).Unix()
	refuse := true
	lstat = func(p string) (fs.FileInfo, error) {
		if refuse {
			return nil, &fs.PathError{Op: "GetFileAttributesEx", Path: p, Err: fs.ErrPermission}
		}
		return os.Lstat(p)
	}
	t.Cleanup(func() { lstat = os.Lstat })
	logTo(t)

	h := testHost(t, "MetricsPort=9981\n", now)
	if err := os.WriteFile(stoppedPath(h.dataDir), []byte(fmt.Sprintln(then)), 0o600); err != nil {
		t.Fatal(err)
	}
	h.readChoice(now)
	h.saveChoice()
	if !h.choiceUnread || h.choiceSaved {
		t.Fatal("still refused, and the doubt is over")
	}
	refuse = false
	h.saveChoice()
	if h.desired() || h.choiceUnread || !h.choiceSaved || h.status.View().StoppedSince != then {
		t.Fatalf("once Windows answered that there was a stop: wants to share %v, view %+v", h.desired(), h.status.View())
	}

	// a start while it cannot be read changes nothing, since the stop may say that the settings were
	// reset: the doubt goes on, and the start works once Windows answers
	refuse = true
	h = testHost(t, "MetricsPort=9981\n", now)
	if err := os.WriteFile(stoppedPath(h.dataDir), nil, 0o600); err != nil {
		t.Fatal(err)
	}
	h.readChoice(now)
	h.command("continue")
	if stopped, _, _ := readStoppedPlain(h.dataDir); !stopped || h.desired() || !h.choiceUnread {
		t.Fatalf("a start during the doubt: file there %v, wants to share %v, doubt %v", stopped, h.desired(), h.choiceUnread)
	}
	refuse = false
	h.command("continue")
	if !h.desired() || h.choiceUnread || !h.choiceSaved {
		t.Fatalf("a start once it can be read: wants to share %v", h.desired())
	}
	refuse = true
	if stopped, _, _ := readStoppedPlain(h.dataDir); stopped {
		t.Fatal("the start did not delete the file")
	}

	// and a stop during the doubt is a stop of now, written down
	h = testHost(t, "MetricsPort=9981\n", now)
	h.readChoice(now)
	refuse = false
	h.command("pause")
	if stopped, since, err := readStopped(h.dataDir, now); !stopped || since != now.Unix() || err != nil || !h.choiceSaved {
		t.Fatalf("a stop during the doubt: stopped %v since %d (%v), saved %v", stopped, since, err, h.choiceSaved)
	}
}

// readStoppedPlain asks without the tests' stand-in for Windows.
func readStoppedPlain(dataDir string) (bool, int64, error) {
	_, err := os.Lstat(stoppedPath(dataDir))
	return err == nil, 0, nil
}

// A start that could not be saved does not hold back a recycle, which is how a stuck run
// ends: the host tries once more as it ends, and if the file is still there the next process
// starts stopped.
func TestAnUnsavedStartDoesNotHoldBackARecycle(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := filepath.Join(dir, "data")
	h, _ := newTestHost(t, dir)
	h.command("pause")
	holdStopped(t, data)
	h.command("continue")
	if !h.desired() || h.choiceSaved {
		t.Fatalf("a start over a file that cannot be deleted: wants to share %v, saved %v", h.desired(), h.choiceSaved)
	}
	for i := 0; i < maxHTTPErrors; i++ {
		h.status.httpError()
	}
	h.tick()
	if !h.quit || h.exitCode != exitRecycle {
		t.Fatalf("the recycle waited: quit %v, exit code %d", h.quit, h.exitCode)
	}
	h.shutdown()
	h2, stop2 := newTestHost(t, dir)
	defer stop2()
	if !h2.Stopped() {
		t.Fatal("the next process shares though the file is there")
	}
}

// A failure that was "said" while logs were off went nowhere, so it is said once they are
// on; and a failure that lasts is said again each hour, since its one line would roll out of
// the capped log.
func TestALastingFailureIsSaidAgain(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	h.lastSummary = now
	logPath := filepath.Join(t.TempDir(), "snowflake.log")
	lf, err := newCappedFile(logPath, maxLogSize, false)
	if err != nil {
		t.Fatal(err)
	}
	h.logFile = lf
	old, flags := log.Writer(), log.Flags()
	log.SetOutput(lf)
	t.Cleanup(func() { log.SetOutput(old); log.SetFlags(flags); lf.Close() })
	if err := os.Mkdir(h.statePath(), 0o700); err != nil { // every save of the totals fails
		t.Fatal(err)
	}
	h.dataDir = filepath.Join(h.dataDir, "not-there") // and the choice cannot be saved
	h.choiceSaved = true
	h.command("pause")
	minutes(h, &now, 2)
	count := func(words string) int {
		text, err := os.ReadFile(logPath)
		if err != nil && !os.IsNotExist(err) {
			t.Fatal(err)
		}
		return strings.Count(string(text), words)
	}
	if count("host:") != 0 {
		t.Fatal("something was written while logs were off")
	}
	h.setKeepLogs(true)
	minutes(h, &now, 10)
	if a, b := count("could not save the totals"), count("not kept through a restart yet"); a != 1 || b != 1 {
		t.Fatalf("once logs were on: the totals said %d times, the choice %d, want 1 and 1", a, b)
	}
	minutes(h, &now, 3*60)
	if a, b := count("could not save the totals"), count("not kept through a restart yet"); a != 4 || b != 4 {
		t.Fatalf("three hours on: the totals said %d times, the choice %d, want 4 and 4", a, b)
	}
	// an hour's reminder is due, and both saves work again: the log's last word says so
	minutes(h, &now, 60)
	if err := os.Mkdir(h.dataDir, 0o700); err != nil { // the folder both saves lacked
		t.Fatal(err)
	}
	minutes(h, &now, 2)
	if a, b := count("the totals are saved again"), count("host: this choice is kept through a restart\n"); a != 1 || b != 1 {
		t.Fatalf("once both worked: saved again said %d times, kept said %d, want 1 and 1", a, b)
	}
}

// A host that ends while it still cannot tell whether sharing was stopped writes nothing
// and does not say "resumed" on its way out.
func TestAHostThatEndsInDoubtSaysNothingOfIt(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	calls := 0
	lstat = func(p string) (fs.FileInfo, error) {
		if calls++; calls == 1 {
			return nil, &fs.PathError{Op: "GetFileAttributesEx", Path: p, Err: fs.ErrPermission}
		}
		return os.Lstat(p)
	}
	t.Cleanup(func() { lstat = os.Lstat })
	h, _ := newTestHost(t, dir)
	h.shutdown()
	out, err := os.ReadFile(filepath.Join(dir, "data", "snowflake.log"))
	if err != nil {
		t.Fatal(err)
	}
	if strings.Contains(string(out), "host: resumed") || !strings.Contains(string(out), "host: stopped\n") {
		t.Fatalf("the log of a host that ended in doubt:\n%s", out)
	}
	if _, err := os.Lstat(stoppedPath(filepath.Join(dir, "data"))); !os.IsNotExist(err) {
		t.Fatalf("the doubt was written down: %v", err)
	}
}

// A save that fails and works by turns writes a few lines an hour, not two each time, and
// the last line is true again within the hour after.
func TestASaveThatFailsByTurnsDoesNotFillTheLog(t *testing.T) {
	now := time.Date(2026, 12, 22, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	h.lastSummary = now.Add(24 * time.Hour) // no hourly summary in this test
	out := logTo(t)
	for i := 0; i < 50; i++ {
		if err := os.RemoveAll(h.statePath()); err != nil {
			t.Fatal(err)
		}
		if i%2 == 0 { // a folder where the file goes: this save fails
			if err := os.Mkdir(h.statePath(), 0o700); err != nil {
				t.Fatal(err)
			}
		}
		minutes(h, &now, 1)
	}
	lines := strings.Count(out.String(), "could not save the totals") + strings.Count(out.String(), "the totals are saved again")
	if lines != maxSaidAnHour {
		t.Fatalf("50 turns in 50 minutes wrote %d lines, want %d:\n%s", lines, maxSaidAnHour, out)
	}
	// it now works, and the log's last word was a failure or a success: an hour on it says so
	minutes(h, &now, 61)
	last := strings.LastIndex(out.String(), "the totals are saved again")
	if last < 0 || last < strings.LastIndex(out.String(), "could not save the totals") {
		t.Fatalf("the last line about the totals is not that they are saved:\n%s", out)
	}
}

// NewHost itself says, once, that the past months cannot be read, and the saves after it do
// not say it again (PuddleJumper#273).
func TestNewHostSaysOnceThatThePastMonthsCannotBeRead(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	if err := os.MkdirAll(filepath.Join(dir, "data", "past-months.json"), 0o700); err != nil {
		t.Fatal(err)
	}
	h, stop := newTestHost(t, dir)
	for i := 0; i < 5; i++ {
		h.ledger.Add(h.now(), 1, 1, 1)
		h.saveTotals(true)
	}
	stop()
	out, err := os.ReadFile(filepath.Join(dir, "data", "snowflake.log"))
	if err != nil {
		t.Fatal(err)
	}
	if n := strings.Count(string(out), "past months"); n != 1 {
		t.Fatalf("the past months are named in %d lines, want 1:\n%s", n, out)
	}
	if strings.Contains(string(out), "could not save the totals") {
		t.Fatalf("it is called a failed save:\n%s", out)
	}
}
