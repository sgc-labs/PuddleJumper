// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"golang.org/x/sys/windows/svc"
)

const (
	saysReset = "version=1 reason=settings-reset"
	saysLost  = "version=1 reason=totals-lost"
)

// reasons has the reason of h go to the returned slice, one string a write: its lines, or "gone".
func reasons(h *Host) *[]string {
	got := &[]string{}
	h.putWaiting = func(lines []string) error {
		if len(lines) == 0 {
			*got = append(*got, "gone")
		} else {
			*got = append(*got, strings.Join(lines, " "))
		}
		return nil
	}
	return got
}

func wrote(t *testing.T, what string, got *[]string, want ...string) {
	t.Helper()
	if strings.Join(*got, "; ") != strings.Join(want, "; ") {
		t.Fatalf("%s: wrote %q, want %q", what, *got, want)
	}
	*got = nil
}

// waitingHost is a host whose stop file holds stop ("-" for no file), as it is after its start.
func waitingHost(t *testing.T, now *time.Time, stop string) (*Host, *[]string) {
	t.Helper()
	h := testHost(t, "MetricsPort=9981\n", *now)
	h.now = func() time.Time { return *now }
	if stop != "-" {
		put(t, stoppedPath(h.dataDir), stop)
	}
	h.readChoice(*now)
	return h, reasons(h)
}

// The value is written as a wait begins and at each start while it lasts, and removed as it ends
// and at each start without one; not by the hour, and not at a stop or start of no wait.
func TestTheReasonFollowsTheWait(t *testing.T) {
	logTo(t)
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	for _, c := range []struct{ what, stop, want string }{
		{"a start that shares", "-", "gone"},
		{"a start with a person's stop", "1798000200\n", "gone"},
		{"a start with a stop of no time", "", "gone"},
		{"a start after a reset", resetText, saysReset},
		{"a start after lost totals", lostText, saysLost},
	} {
		h, got := waitingHost(t, &now, c.stop)
		h.showWaiting()
		wrote(t, c.what, got, c.want)
		ticks(h, &now, 3*time.Hour)
		h.command("reload")
		wrote(t, c.what+", three hours on", got)
	}

	// a Continue ends the wait for a lost count, and a stop after it is only a stop
	h, got := waitingHost(t, &now, lostText)
	h.command("pause")
	wrote(t, "a stop on top of a lost count", got, saysLost)
	h.command("continue")
	wrote(t, "the start that ends it", got, "gone")
	h.command("pause")
	h.command("continue")
	wrote(t, "a stop and a start", got)

	// a reset is not ended by a Continue: the helper's empty file ends it, seen at the next look
	h, got = waitingHost(t, &now, resetText)
	h.command("continue")
	wrote(t, "a start over a reset", got, saysReset)
	put(t, stoppedPath(h.dataDir), "")
	ticks(h, &now, tickEvery)
	wrote(t, "the settings were saved", got, "gone")
	if h.desired() {
		t.Fatal("the save started sharing")
	}
	h.command("continue")
	wrote(t, "the start after it", got)

	// one that comes while the person has sharing stopped is seen too
	h.command("pause")
	put(t, stoppedPath(h.dataDir), resetText)
	ticks(h, &now, tickEvery)
	wrote(t, "a reset that comes later", got, saysReset)

	// but not one that comes while it shares: nothing waits then
	h, got = waitingHost(t, &now, "-")
	h.showWaiting()
	put(t, stoppedPath(h.dataDir), resetText)
	ticks(h, &now, time.Minute)
	wrote(t, "a reset while it shares", got, "gone")
}

// The value is there from the start, before the first command or tick.
func TestTheReasonIsWrittenAsTheHostStarts(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	put(t, stoppedPath(dataOf(t, dir)), resetText)
	h, _ := newTestHost(t, dir)
	got := reasons(h)
	h.quit = true
	h.Run() // which closes what newTestHost made
	wrote(t, "a start", got, saysReset)
}

// Both at once: the reset is said, and the lost count once the settings are saved, if sharing
// waits for that as well.
func TestTheReasonSaysTheResetFirst(t *testing.T) {
	logTo(t)
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, got := waitingHost(t, &now, lostText)
	put(t, stoppedPath(h.dataDir), resetText)
	h.showWaiting()
	wrote(t, "both", got, saysReset)
	put(t, stoppedPath(h.dataDir), "")
	ticks(h, &now, tickEvery)
	wrote(t, "the settings were saved", got, saysLost)
	h.command("continue")
	wrote(t, "and sharing was started", got, "gone")
}

// While the stop cannot be read, the value stays as it is, and is put right once it can be.
func TestTheReasonWaitsForAStopThatCanBeRead(t *testing.T) {
	logTo(t)
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h, got := waitingHost(t, &now, resetText)
	h.showWaiting()
	wrote(t, "a reset", got, saysReset)
	refuseLstat(t, true)
	ticks(h, &now, time.Minute)
	wrote(t, "a stop that cannot be read", got)
	put(t, stoppedPath(h.dataDir), "")
	refuseLstat(t, false)
	ticks(h, &now, tickEvery)
	wrote(t, "it can be read again", got, "gone")
}

// A start that finds the word for lost totals and may not read it asks again, and changes neither the
// reason nor the stop until it can.
func TestAReasonThatCannotBeReadAtTheStartIsAskedAgain(t *testing.T) {
	logTo(t)
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	h := testHost(t, "MetricsPort=9981\n", now)
	h.now = func() time.Time { return now }
	stop := stoppedPath(h.dataDir)
	put(t, stop, lostText)
	got := reasons(h)
	letGo := keepUnread(t, stop)
	h.readChoice(now)
	h.showWaiting()
	ticks(h, &now, time.Minute)
	if h.desired() {
		t.Error("sharing started over a stop that could not be read")
	}
	wrote(t, "a start that cannot read it", got)
	letGo()
	ticks(h, &now, tickEvery)
	wrote(t, "it can be read again", got, saysLost)
	if h.desired() || !h.totalsLost || !h.choiceSaved {
		t.Fatalf("wants to share %v, totals lost %v, saved %v", h.desired(), h.totalsLost, h.choiceSaved)
	}
	holds(t, stop, lostText)
}

// A write or a removal that fails changes nothing about sharing. It is tried again at every tick, and
// said once until it has worked, and again by the hour and as logs come on, a few times an hour at most.
func TestAReasonThatCannotBeWrittenIsTriedAgain(t *testing.T) {
	out := logTo(t)
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	said := func() int { return strings.Count(out.String(), "could not be changed: refused") }
	for _, stop := range []string{lostText, "-"} {
		out.Reset()
		h, _ := waitingHost(t, &now, stop)
		tries, refuse := 0, true
		h.putWaiting = func([]string) error {
			tries++
			if refuse {
				return errors.New("refused")
			}
			return nil
		}
		shares := h.desired()
		ticks(h, &now, 10*tickEvery)
		if tries < 10 || said() != 1 || h.desired() != shares {
			t.Fatalf("stop %q: %d tries, said %d times, wants to share %v, before %v", stop, tries, said(), h.desired(), shares)
		}
		h.sayAgain() // each hour, and as logs come on
		ticks(h, &now, 2*tickEvery)
		if said() != 2 {
			t.Fatalf("stop %q: said %d times, want once more", stop, said())
		}
		refuse, tries = false, 0
		ticks(h, &now, 10*tickEvery)
		if tries != 1 {
			t.Fatalf("stop %q: written %d times once it worked", stop, tries)
		}
		h.command("continue")
		if !h.desired() || !h.choiceSaved {
			t.Fatalf("stop %q: a start wants to share %v, saved %v", stop, h.desired(), h.choiceSaved)
		}
		// works and fails by turns, within the hour
		for i := 0; i < 40; i++ {
			refuse, h.waitingShown = i%2 == 0, false
			h.showWaiting()
		}
		if said() != maxSaidAnHour {
			t.Fatalf("stop %q: said %d times in an hour, want %d", stop, said(), maxSaidAnHour)
		}
	}
	h, _ := waitingHost(t, &now, lostText)
	h.putWaiting = nil // a console run has none
	h.showWaiting()
}

// In the service: there before a pause is answered, there again after a start again, and gone
// before the start that ends it is answered.
func TestTheServiceSaysTheReason(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	put(t, filepath.Join(data, "state.json"), "{")
	for i := 0; i < 2; i++ {
		var got *[]string
		x := startSvcWith(t, dir, nil, "CapGB=100\n", func(h *Host) { got = reasons(h) })
		x.expect(svc.Running)
		x.expect(svc.PausePending)
		x.expect(svc.Paused)
		x.pause()
		want := []string{saysLost}
		if i == 1 {
			x.resume()
			want = append(want, "gone")
		}
		x.stop()
		wrote(t, "the service", got, want...)
	}
}
