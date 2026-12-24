// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

// What the app reads from this program, written here by the program's own code and read by the
// app's tests (HostWrittenTests.cs), so that a name or a number changed on one side alone fails.
// After a change that is meant, run the test once with SGC_WRITE_TESTDATA=1 and look at the diff.
func TestWhatTheAppReads(t *testing.T) {
	loc := time.FixedZone("half", 5*3600+1800) // a day here is not UTC's
	at := func(m time.Month, d, h int) time.Time { return time.Date(2026, m, d, h, 0, 5, 0, loc) }
	now := at(12, 23, 10)

	l := NewLedger(at(11, 28, 9), 100, 1)
	l.Add(at(11, 28, 9), 1000, 2000, 5)
	l.Add(at(12, 10, 9), 400, 600, 7)
	l.Add(now, 30, 70, 1)

	st := newStatus()
	st.newRun()
	st.setState(StateRunning)
	st.setNAT("open")
	st.setCost(CostUnmetered)
	st.setSettings("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")
	st.bridgeResult(true, now)
	answered := now.Add(-10 * time.Minute)
	st.brokerResult(true, answered)
	st.brokerResult(false, now.Add(-5*time.Minute))
	st.brokerResult(false, now)
	st.setNameBlocked(true, answered)
	st.connectionFailed()
	st.connectionFailed()
	bridgeLimit.Set(20)
	t.Cleanup(func() { bridgeLimit.Set(0) })

	hc := &hostCollector{status: st, ledger: l, now: func() time.Time { return now }, version: "test", commit: "test", up: "test"}
	code, page := getPage(t, metricsHandler(newMetricsRegistry(sf.NewMetrics(), hc, false), 9981, testKey), "GET", "127.0.0.1:9981", "/metrics")
	if code != 200 {
		t.Fatalf("status %d", code)
	}
	var own []string
	for _, line := range strings.Split(page, "\n") {
		if strings.HasPrefix(line, "sgc_snowflake_") {
			own = append(own, line)
		}
	}
	sameAsKept(t, "app-page.txt", own)

	totals, _ := l.Shown(now)
	sameAsKept(t, "app-summary.txt", append(summaryLines(totals, now, now.Truncate(time.Minute).Unix()), serversLine(st.View(), now)...))
}

// sameAsKept compares lines with a file in testdata, or writes it when asked to.
func sameAsKept(t *testing.T, name string, lines []string) {
	t.Helper()
	path, text := filepath.Join("testdata", name), strings.Join(lines, "\n")+"\n"
	if os.Getenv("SGC_WRITE_TESTDATA") == "1" {
		if err := os.WriteFile(path, []byte(text), 0o644); err != nil {
			t.Fatal(err)
		}
		return
	}
	kept, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	if string(kept) != text {
		t.Errorf("%s is not what the program writes now. It holds\n%s\nand the program writes\n%s", name, kept, text)
	}
}
