// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"io/fs"
	"os"
	"strings"
	"syscall"
	"testing"
	"time"

	"golang.org/x/sys/windows/svc"
)

// While the stop says the settings were reset, no Continue starts sharing or takes the file away,
// however it comes, and none does after the service has started again. Once the app's helper has made
// it an ordinary, empty stop, the next Continue starts sharing in the same process.
func TestNoContinueEndsASettingsReset(t *testing.T) {
	out := logTo(t)
	dir := t.TempDir()
	stop := stoppedPath(dataOf(t, dir))
	put(t, stop, resetText)
	var h *Host
	for i := 0; i < 2; i++ {
		var end func()
		h, end = newTestHost(t, dir)
		h.command("continue")
		if h.desired() || !h.userPaused || !h.choiceSaved {
			t.Fatalf("start %d: wants to share %v, stopped %v, saved %v", i+1, h.desired(), h.userPaused, h.choiceSaved)
		}
		holds(t, stop, resetText)
		h.saveChoice()
		if err := h.AfterRun("continue"); err == nil {
			t.Fatal("a Continue that came as the host ended is said to be kept")
		}
		holds(t, stop, resetText)
		end()
	}
	if strings.Contains(out.String(), "host: resumed") {
		t.Fatalf("the log says it resumed:\n%s", out)
	}
	// the file is read at each Continue, not only at the start
	put(t, stop, "")
	h.command("continue")
	if !h.desired() || h.userPaused || !h.choiceSaved {
		t.Fatalf("after the settings were saved: wants to share %v, stopped %v, saved %v", h.desired(), h.userPaused, h.choiceSaved)
	}
	absent(t, stop)
}

// Only the word holds a start: a Continue ends a stop with any other text of the same length.
func TestAContinueEndsAnotherTextOfTheSameLength(t *testing.T) {
	logTo(t)
	n := len(resetText)
	for _, text := range []string{strings.Repeat("1", n-1) + "\n", strings.ToUpper(resetText), resetText[:n-2] + "x\n"} {
		dir := t.TempDir()
		stop := stoppedPath(dataOf(t, dir))
		put(t, stop, text)
		h, end := newTestHost(t, dir)
		if h.desired() {
			t.Errorf("%q in the file did not stop sharing", text)
		}
		h.command("continue")
		if !h.desired() || !h.choiceSaved {
			t.Errorf("%q in the file: wants to share %v, saved %v", text, h.desired(), h.choiceSaved)
		}
		absent(t, stop)
		end()
	}
}

// The word may come while the host runs: a person's stop that turns into it holds as well, and a
// Continue that came as the host ended is kept once the word is gone.
func TestASettingsResetThatComesLaterHolds(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	stop := stoppedPath(dataOf(t, dir))
	h, end := newTestHost(t, dir)
	defer end()
	h.command("pause")
	put(t, stop, resetText)
	h.command("continue")
	if h.desired() {
		t.Fatal("sharing started over a settings reset that came while the host ran")
	}
	holds(t, stop, resetText)
	put(t, stop, "")
	if err := h.AfterRun("continue"); err != nil {
		t.Fatal(err)
	}
	absent(t, stop)

	// sharing, with the file made beside it: a Continue then takes nothing away
	h.command("continue")
	put(t, stop, resetText)
	h.command("continue")
	holds(t, stop, resetText)
	if h.choiceSaved {
		t.Fatal("a start that a restart will not keep is said to be kept")
	}
}

// No stop writes over the word: not a pause, whichever way sharing stands, not the start argument,
// and not a count that was lost.
func TestNoStopReplacesASettingsReset(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	stop := stoppedPath(data)
	h, end := newTestHost(t, dir)
	defer end()
	now := time.Now().Unix()
	for name, try := range map[string]func() error{
		"a pause while sharing":           func() error { h.command("pause"); return nil },
		"a pause while stopped":           func() error { h.command("pause"); h.command("pause"); return nil },
		"a pause as the host ended":       func() error { h.userPaused = true; return h.AfterRun("pause") },
		"the start argument":              func() error { return writeStopped(data, now, true) },
		"a stop made anew":                func() error { return writeStoppedAnew(data, now, true) },
		"a pause as a sharing host ended": func() error { h.userPaused = false; return h.AfterRun("pause") },
	} {
		h.userPaused = false
		put(t, stop, resetText)
		if err := try(); err != nil {
			t.Fatalf("%s: %v", name, err)
		}
		holds(t, stop, resetText)
	}
	if err := writeStoppedLost(data); err != errLostNotKept {
		t.Fatalf("the lost count over a reset: %v", err)
	}
	holds(t, stop, resetText)
}

// A stop that Windows will not let the host ask about, or read, may be a reset: a Continue leaves
// sharing stopped and the file in place, and works once it can be read.
func TestAContinueOverAStopThatCannotBeReadWaits(t *testing.T) {
	out := logTo(t)
	dir := t.TempDir()
	stop := stoppedPath(dataOf(t, dir))
	put(t, stop, resetText)
	h, end := newTestHost(t, dir)
	defer end()

	letGo := keepUnread(t, stop)
	h.command("continue")
	h.command("pause")
	h.command("continue")
	letGo()
	if h.desired() {
		t.Fatal("sharing started over a stop that could not be read")
	}
	holds(t, stop, resetText)

	put(t, stop, "")
	refuseLstat(t, true)
	h.command("continue")
	if h.desired() {
		t.Fatal("sharing started over a stop that could not be asked about")
	}
	refuseLstat(t, false)
	h.command("continue")
	if !h.desired() || !h.choiceSaved {
		t.Fatalf("once it can be read: wants to share %v, saved %v\n%s", h.desired(), h.choiceSaved, out)
	}
	absent(t, stop)
}

// Every account may send a Continue, so the ones that are refused are said a few times an hour.
func TestRefusedContinuesDoNotFillTheLog(t *testing.T) {
	out := logTo(t)
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	put(t, stoppedPath(h.dataDir), resetText)
	h.readChoice(now)
	for i := 0; i < 50; i++ {
		h.command("continue")
	}
	if n := strings.Count(out.String(), "sharing stays stopped"); n != maxSaidAnHour {
		t.Fatalf("said %d times, want %d:\n%.900s", n, maxSaidAnHour, out)
	}
}

// Windows is told Paused after such a Continue, and Running once the settings are saved, with no
// restart of the service between them. The start argument leaves the word alone too.
func TestServiceStaysPausedOverASettingsReset(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	stop := stoppedPath(dataOf(t, dir))
	put(t, stop, resetText)
	x := startSvcIn(t, dir, []string{startStoppedArg}, nil)
	x.expect(svc.Running)
	x.expect(svc.PausePending)
	x.expect(svc.Paused)
	x.req <- svc.ChangeRequest{Cmd: svc.Continue}
	x.expect(svc.ContinuePending)
	x.expect(svc.Paused)
	holds(t, stop, resetText)
	put(t, stop, "")
	x.resume()
	absent(t, stop)
	x.stop()
	if x.host.userPaused {
		t.Fatal("still stopped")
	}
}

// A Continue that Windows hands over as the host ends does not take the word away either, and the
// process that Windows starts next stays stopped.
func TestServiceKeepsASettingsResetAsItEnds(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	stop := stoppedPath(dataOf(t, dir))
	put(t, stop, "settings-reset\n") // as the app's helper writes it
	h, end := newTestHost(t, dir)
	req := make(chan svc.ChangeRequest, 1)
	req <- svc.ChangeRequest{Cmd: svc.Continue}
	drainControls(req, func(cmd string) { h.AfterRun(cmd) }, 10*time.Millisecond)
	end()
	holds(t, stop, resetText)
	h, end = newTestHost(t, dir)
	defer end()
	if h.desired() {
		t.Fatal("the next process shares")
	}
}

// keepUnread has nobody else read the file until letGo; it can still be removed.
func keepUnread(t *testing.T, path string) (letGo func()) {
	t.Helper()
	name, err := syscall.UTF16PtrFromString(path)
	if err != nil {
		t.Fatal(err)
	}
	held, err := syscall.CreateFile(name, syscall.GENERIC_WRITE, 0x4, nil, syscall.OPEN_EXISTING, 0, 0)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := os.ReadFile(path); err == nil {
		t.Fatal("the test's own hold does not keep the file from being read")
	}
	return func() { syscall.CloseHandle(held) }
}

// refuseLstat has Windows refuse to say whether the stop is there, until it is called with false.
func refuseLstat(t *testing.T, on bool) {
	t.Helper()
	lstat = os.Lstat
	if on {
		lstat = func(p string) (fs.FileInfo, error) {
			return nil, &fs.PathError{Op: "GetFileAttributesEx", Path: p, Err: fs.ErrPermission}
		}
		t.Cleanup(func() { lstat = os.Lstat })
	}
}
