// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"errors"
	"io"
	"log"
	"reflect"
	"strings"
	"testing"
	"time"
)

// summaryHost has a host whose summary goes to the returned slice, and a clock to move.
func summaryHost(t *testing.T, now *time.Time) (*Host, *[][]string) {
	t.Helper()
	h := testHost(t, "Capacity=5\nMetricsPort=9999\n", *now)
	h.now = func() time.Time { return *now }
	var got [][]string
	h.putSummary = func(lines []string) error { got = append(got, lines); return nil }
	return h, &got
}

func TestSummaryLines(t *testing.T) {
	loc := time.FixedZone("half", 5*3600+1800) // the hour of the clock is not UTC's
	now := time.Date(2026, 12, 23, 9, 59, 55, 0, loc)
	h, got := summaryHost(t, &now)
	h.ledger.Ended(3) // two of them in a traffic report, one not yet
	h.ledger.AddBytes(now, 3_000_000, 4_000_000, 2)
	h.writeSummary(now)
	now = now.Add(10 * time.Second)
	h.writeSummary(now)
	want := []string{"version=1", "written=1798000200", "day=2026-12-23", "day_connections=3", "day_kb=7000",
		"month_start=2026-12-01", "month_connections=3", "month_kb=7000"}
	if len(*got) != 1 || !reflect.DeepEqual((*got)[0], want) {
		t.Fatalf("got %q, want one %q", *got, want)
	}
	if w := time.Unix(1798000200, 0).In(loc); w.Minute() != 0 || w.Hour() != 10 {
		t.Fatalf("the test's own time is wrong: %v", w)
	}
}

// The line on the servers, from the library's own log lines, over IPv4 and IPv6 alike.
func TestSummaryServers(t *testing.T) {
	const pollOK, relayOK = "Poll interval set to 5s", "Connected to relay: wss://snowflake.torproject.net/"
	for _, at := range []string{"192.0.2.7:443", "[2001:db8::7]:443"} {
		noPoll := "Error polling broker: dial tcp " + at + ": connectex: refused"
		noRelay := "Connection to bridge at wss://" + at + "/ failed: bridge relay is unreachable"
		type line struct {
			ago  time.Duration // before the hour's look
			text string
		}
		const long, just = 5 * time.Minute, 5 * time.Second
		for _, c := range []struct {
			what, state, want string
			people            int
			log               []line
		}{
			{"both answered", StateRunning, "servers=1", 0, []line{{long, relayOK}, {just, pollOK}}},
			{"both answered, somebody connected", StateRunning, "servers=1", 1, []line{{long, relayOK}, {just, pollOK}}},
			{"nothing tried", StateRunning, "", 0, nil},
			{"only the relay tried", StateRunning, "", 0, []line{{just, relayOK}}},
			{"one poll failed", StateRunning, "", 0, []line{{long, relayOK}, {long, noPoll}}},
			{"two polls failed just now", StateRunning, "", 0,
				[]line{{long, relayOK}, {long, pollOK}, {59 * time.Second, noPoll}, {just, noPoll}}},
			{"polls failed for a minute", StateRunning, "servers=0", 0,
				[]line{{long, relayOK}, {long, pollOK}, {time.Minute, noPoll}, {just, noPoll}}},
			{"polls failed, somebody connected", StateRunning, "", 1, []line{{long, relayOK}, {long, noPoll}, {just, noPoll}}},
			{"polls failed, not in a row", StateRunning, "", 0,
				[]line{{long, relayOK}, {long, noPoll}, {long, noPoll}, {just, pollOK}, {just, noPoll}, {just, noPoll}}},
			{"polls answered again", StateRunning, "servers=1", 0, []line{{long, relayOK}, {long, noPoll}, {long, noPoll}, {just, pollOK}}},
			{"the relay failed once", StateRunning, "", 0, []line{{long, noRelay}}},
			{"the relay failed twice", StateRunning, "servers=0", 0, []line{{long, noRelay}, {just, noRelay}}},
			{"each failed once", StateRunning, "", 0, []line{{long, noRelay}, {long, noPoll}}},
			{"the relay answered again", StateRunning, "servers=1", 0,
				[]line{{long, noRelay}, {long, noRelay}, {just, relayOK}, {just, pollOK}}},
			{"starting", StateStarting, "", 0, []line{{long, noRelay}, {just, noRelay}}},
			{"stopped", StatePausedUser, "", 0, []line{{long, noRelay}, {just, noRelay}}},
			{"stopped after both answered", StatePausedUser, "", 0, []line{{long, relayOK}, {just, pollOK}}},
			{"stopped at this look", "stop", "", 0, []line{{long, relayOK}, {just, pollOK}}},
		} {
			now := time.Date(2026, 12, 23, 9, 59, 55, 0, time.UTC)
			h, got := summaryHost(t, &now)
			h.writeSummary(now)
			now = now.Add(10 * time.Second)
			if c.state == "stop" {
				h.status.setState(StateRunning)
				h.userPaused = true // the loop sets the state after the look
			} else {
				h.status.setState(c.state)
			}
			h.status.connected = int64(c.people)
			var when time.Time
			sink := &logSink{out: io.Discard, st: h.status, now: func() time.Time { return when }}
			for _, l := range c.log {
				when = now.Add(-l.ago)
				sink.Write([]byte("2026/12/23 09:00:00 " + l.text + "\n"))
			}
			h.writeSummary(now)
			if len(*got) != 1 {
				t.Fatalf("%s, %s: written %d times", at, c.what, len(*got))
			}
			if line := strings.Join((*got)[0][8:], " "); line != c.want {
				t.Errorf("%s, %s: %q, want %q", at, c.what, line, c.want)
			}
		}
	}
	for _, fail := range []func(*Status, bool, time.Time){(*Status).brokerResult, (*Status).bridgeResult} {
		now := time.Date(2026, 12, 23, 10, 0, 5, 0, time.UTC)
		st := newStatus()
		st.setState(StateRunning)
		fail(st, false, now.Add(-time.Hour))
		fail(st, false, now.Add(-time.Hour))
		st.newRun()
		fail(st, false, now.Add(-2*time.Minute))
		if got := serversLine(st.View(), now); got != nil {
			t.Errorf("a new run counts from its own start: %q", got)
		}
	}
}

// Nothing but the hour decides when it is written: not a start, a connection, a stop or a wake.
func TestSummaryOnlyOnTheHour(t *testing.T) {
	now := time.Date(2026, 12, 23, 10, 0, 5, 0, time.UTC)
	h, got := summaryHost(t, &now)
	look := func(what string, want int) {
		t.Helper()
		h.writeSummary(now)
		if len(*got) != want {
			t.Fatalf("%s: written %d times, want %d", what, len(*got), want)
		}
	}
	look("a start just after the hour", 0)
	for now.Before(time.Date(2026, 12, 23, 10, 59, 55, 0, time.UTC)) {
		h.ledger.Ended(1)
		now = now.Add(10 * time.Second)
		h.status.brokerResult(now.Minute()%2 == 0, now) // nor do the servers
		look("within the hour", 0)
	}
	now = now.Add(10 * time.Second)
	look("the hour", 1)
	now = now.Add(10 * time.Second)
	look("again in the same minute", 1)
	h.userPaused = true
	now = time.Date(2026, 12, 23, 11, 59, 55, 0, time.UTC)
	look("before the hour, with sharing stopped", 1)
	now = now.Add(10 * time.Second)
	look("the hour, with sharing stopped", 2)
	now = now.Add(3*time.Hour + 20*time.Minute)
	look("a wake between two hours", 2)
	now = time.Date(2026, 12, 23, 17, 0, 41, 0, time.UTC)
	look("a wake just after the hour", 2)
	now = time.Date(2026, 12, 23, 17, 59, 55, 0, time.UTC)
	look("before the next hour", 2)
	now = now.Add(10 * time.Second)
	look("the next hour", 3)
	now = now.Add(-10 * time.Second)
	look("the clock put back over the hour", 3)
	now = now.Add(10 * time.Second)
	look("the same hour again", 3)
	now = time.Date(2026, 12, 23, 16, 0, 20, 0, time.UTC)
	look("the clock set back to just after an hour", 3)
	now = time.Date(2026, 12, 23, 17, 59, 25, 0, time.UTC)
	look("before a short sleep", 3)
	now = now.Add(45 * time.Second)
	look("a wake 10 seconds after the hour", 3)
}

func TestSummaryAtMidnightAndWithAWrongClock(t *testing.T) {
	now := time.Date(2026, 12, 31, 23, 59, 55, 0, time.UTC)
	h, got := summaryHost(t, &now)
	h.ledger.AddBytes(now, 5_000_000, 0, 4)
	h.writeSummary(now)
	now = now.Add(10 * time.Second)
	h.writeSummary(now)
	if len(*got) != 1 || !strings.Contains(strings.Join((*got)[0], " "),
		"day=2027-01-01 day_connections=0 day_kb=0 month_start=2027-01-01 month_connections=0 month_kb=0") {
		t.Fatalf("a new day and month: %q", *got)
	}
	// back to the year before: the totals stay in 2027, and nothing from the future is written
	now = time.Date(2026, 6, 1, 11, 59, 55, 0, time.UTC)
	h.writeSummary(now)
	now = now.Add(10 * time.Second)
	h.writeSummary(now)
	if len(*got) != 1 {
		t.Fatalf("written with a clock set back: %q", *got)
	}
}

func TestSummaryRefusedIsSaidOnce(t *testing.T) {
	var buf bytes.Buffer
	old := log.Writer()
	log.SetOutput(&buf)
	t.Cleanup(func() { log.SetOutput(old) })
	now := time.Date(2026, 12, 23, 10, 30, 0, 0, time.UTC)
	h, _ := summaryHost(t, &now)
	h.putSummary = func([]string) error { return errors.New("refused") }
	h.writeSummary(now)
	for now = time.Date(2026, 12, 23, 11, 0, 5, 0, time.UTC); now.Hour() < 15; now = now.Add(time.Hour) {
		h.writeSummary(now.Add(-10 * time.Second))
		h.writeSummary(now)
	}
	if n := strings.Count(buf.String(), "could not be written: refused"); n != 1 {
		t.Fatalf("said %d times: %s", n, buf.String())
	}
	h.putSummary = nil // a console run has none
	h.writeSummary(now)

	// once it has worked, the next refusal is said again; the host's own look does the writing
	now = time.Date(2026, 12, 23, 16, 59, 55, 0, time.UTC)
	refuse, written := false, 0
	h.putSummary = func([]string) error {
		if refuse {
			return errors.New("refused")
		}
		written++
		return nil
	}
	h.writeSummary(now)
	ticks(h, &now, tickEvery)
	if written != 1 {
		t.Fatalf("written %d times on the hour, want once", written)
	}
	refuse = true
	ticks(h, &now, time.Hour)
	if n := strings.Count(buf.String(), "could not be written: refused"); n != 2 {
		t.Fatalf("said %d times after it had worked again, want twice: %s", n, buf.String())
	}
}
