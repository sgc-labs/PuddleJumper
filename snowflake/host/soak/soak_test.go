// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"encoding/binary"
	"fmt"
	"math"
	"math/rand/v2"
	"net/netip"
	"strings"
	"testing"
	"time"

	"golang.org/x/sys/windows"
)

// series makes readings every minute for hours, of one process, with a value per minute. As in a
// run, the process starts at 0, the first reading is a minute later and the last at the end.
func series(hours float64, value func(minute int, rng *rand.Rand) float64) []reading {
	rng := rand.New(rand.NewPCG(1, 2))
	var rows []reading
	for m := 1; float64(m) <= hours*60; m++ {
		rows = append(rows, reading{seconds: float64(m * 60), start: 1, v: map[string]float64{"handles": value(m, rng)}})
	}
	return rows
}

var handleLimit = limits[4]

func judgeSeries(rows []reading) trend {
	hours, low := floors(rows, "handles", 0, time.Hour, time.Hour)
	return judge(hours, low, handleLimit)
}

// The load makes the numbers swing within each hour; only what is left at the floor counts.
func busy(m int, rng *rand.Rand) float64 {
	load := 0.0
	if m%60 < 48 { // busy for most of the hour, quiet for the rest
		load = 60 + 40*rng.Float64()
	}
	return 300 + load + 4*rng.Float64()
}

func TestCheckerSteady(t *testing.T) {
	tr := judgeSeries(series(72, busy))
	if tr.climbs || tr.blocks != 71 {
		t.Fatalf("a steady run: %+v", tr)
	}
}

func TestCheckerLeak(t *testing.T) {
	// one handle an hour, under the swing of the load: 24 a day, the limit
	tr := judgeSeries(series(72, func(m int, rng *rand.Rand) float64 { return busy(m, rng) + float64(m)/60*1.1 }))
	if !tr.climbs {
		t.Fatalf("a leak of 1.1 an hour was not seen: %+v", tr)
	}
	// half of the limit is let through
	tr = judgeSeries(series(72, func(m int, rng *rand.Rand) float64 { return busy(m, rng) + float64(m)/60*0.5 }))
	if tr.climbs {
		t.Fatalf("a rise of 12 a day was called a climb: %+v", tr)
	}
}

func TestCheckerStepIsNotAClimb(t *testing.T) {
	// a one-time step of 30 handles at hour 20, flat before and after
	tr := judgeSeries(series(72, func(m int, rng *rand.Rand) float64 {
		if m > 20*60 {
			return busy(m, rng) + 30
		}
		return busy(m, rng)
	}))
	if tr.climbs {
		t.Fatalf("a step was called a climb: %+v", tr)
	}
	// a staircase is a climb: 10 more every 8 hours
	tr = judgeSeries(series(72, func(m int, rng *rand.Rand) float64 { return busy(m, rng) + 10*float64(m/480) }))
	if !tr.climbs {
		t.Fatalf("a staircase was not seen: %+v", tr)
	}
}

func TestCheckerTooShort(t *testing.T) {
	tr := judgeSeries(series(6.5, func(m int, rng *rand.Rand) float64 { return busy(m, rng) + float64(m) }))
	if tr.blocks >= minBlocks || tr.climbs {
		t.Fatalf("five hours after the first were judged: %+v", tr)
	}
}

// Seven hours is the shortest run with a verdict, as docs\dev\soak.md says: hours 1 to 7 are its
// six blocks.
func TestCheckerSevenHoursGiveAVerdict(t *testing.T) {
	s := settings{People: 10, Profile: "busy", Cycle: time.Hour, Every: time.Minute}
	flat := func(int, *rand.Rand) float64 { return 300 }
	var b strings.Builder
	if tr := judgeSeries(series(7, flat)); tr.blocks != minBlocks {
		t.Fatalf("seven hours gave %d blocks, want %d", tr.blocks, minBlocks)
	}
	if code := report(&b, s, series(7, flat), checkOptions{Settle: time.Hour, Block: time.Hour}); code != exitSteady {
		t.Fatalf("seven flat hours gave %d:\n%s", code, b.String())
	}
	b.Reset()
	if code := report(&b, s, series(6.9, flat), checkOptions{Settle: time.Hour, Block: time.Hour}); code != exitTooShort {
		t.Fatalf("6.9 flat hours gave %d:\n%s", code, b.String())
	}
}

// The first hour is left out and part blocks are not counted.
func TestCheckerFloorsSkipSettleAndPartBlocks(t *testing.T) {
	rows := series(3.5, func(m int, _ *rand.Rand) float64 { return float64(m) })
	hours, low := floors(rows, "handles", 0, time.Hour, time.Hour)
	// blocks 1 and 2 are whole and after the first hour; block 3 is half
	if fmt.Sprint(hours, low) != "[1.5 2.5] [60 120]" {
		t.Fatalf("hours %v, floors %v", hours, low)
	}
}

// A process started again is judged on its own: the restart's drop is not a fall, and its first
// hour, from its first reading, is left out.
func TestCheckerProcessStartedAgain(t *testing.T) {
	rows := series(10, func(m int, _ *rand.Rand) float64 { return float64(m) })
	for i := range rows {
		if rows[i].seconds > 5000 {
			rows[i].start = 2
		}
	}
	rows[0].start = 0 // a first reading without the program does not move the run's start
	rows = append([]reading{{seconds: 0}}, rows...)
	starts, began := byProcess(rows)
	if len(starts[1]) != 82 || len(starts[2]) != 517 || began[1] != 120 || began[2] != 5040 {
		t.Fatalf("processes %d and %d readings, began %v", len(starts[1]), len(starts[2]), began)
	}
	rows = rows[1:]
	rows[0].start = 1
	starts, began = byProcess(rows)
	if began[1] != 0 || began[2] != 5040 {
		t.Fatalf("began %v", began)
	}
	// 5040 + 3600 = 8640: block 2 begins before it, block 3 (10800) is the first after
	if hours, _ := floors(starts[2], "handles", began[2], time.Hour, time.Hour); len(hours) != 7 || hours[0] != 3.5 {
		t.Fatalf("process 2: blocks at %v", hours)
	}
}

// Minutes of readings judged with short blocks are a trial: never "steady", whatever the rows say.
func TestReportTrialIsNotAVerdict(t *testing.T) {
	s := settings{People: 10, Profile: "busy", Cycle: 150 * time.Second, Every: 15 * time.Second}
	rows := series(1.33, func(m int, _ *rand.Rand) float64 { return 300 })
	for i := range rows {
		rows[i].seconds /= 4 // a reading every 15 s, for 20 minutes
	}
	var b strings.Builder
	if code := report(&b, s, rows, checkOptions{Settle: 150 * time.Second, Block: 150 * time.Second}); code != exitTooShort {
		t.Fatalf("a 20-minute trial gave %d:\n%s", code, b.String())
	}
	if !strings.Contains(b.String(), "a trial, not a soak") {
		t.Errorf("the report does not say it is a trial:\n%s", b.String())
	}
	rows = series(10, func(m int, _ *rand.Rand) float64 { return 300 })
	if code := report(&b, s, rows, checkOptions{Settle: time.Hour, Block: time.Hour}); code != exitSteady {
		t.Fatalf("ten flat hours gave %d", code)
	}
}

// A run with hardly anyone over IPv6 shows only half of what it says. Too few connections to tell,
// and a run from before the count, are let be.
func TestLoadFaultsIPv6(t *testing.T) {
	for _, profile := range []string{"mixed", phaseBusy, "flapping"} {
		for _, c := range []struct {
			all, six float64
			want     int
		}{{300, -1, 0}, {300, 0, 1}, {300, 29, 1}, {300, 30, 0}, {300, 100, 0}, {29, 0, 0}, {30, 0, 1}, {0, 0, 0}} {
			v := map[string]float64{"private_bytes": 1, "goroutines": 1, "people": 10, "connected_total": c.all}
			if c.six >= 0 {
				v["connected6_total"] = c.six
			}
			got := loadFaults(settings{People: 10, Profile: profile}, []reading{{phase: phaseBusy, v: v}})
			if len(got) != c.want {
				t.Errorf("%s, %v of %v over IPv6: faults %q, want %d", profile, c.six, c.all, got, c.want)
			}
		}
	}
}

func TestMannKendallAndTheilSen(t *testing.T) {
	x := []float64{1, 2, 3, 4, 5, 6}
	if z := mannKendallZ([]float64{1, 2, 3, 4, 5, 6}); math.Abs(z-2.63) > 0.01 {
		t.Errorf("z of six rising values %.3f, want 2.63", z)
	}
	if z := mannKendallZ([]float64{5, 5, 5, 5, 5, 5}); z != 0 {
		t.Errorf("z of equal values %.3f", z)
	}
	if s := theilSen(x, []float64{0, 2, 4, 6, 100, 10}); s != 2 {
		t.Errorf("slope %.3f, want 2 (one odd point does not move it)", s)
	}
}

func TestReadSamples(t *testing.T) {
	csv := "utc,seconds,phase,pid,start,handles,error\r\n" +
		"x,0,busy,7,1,300,\r\n" +
		"x,60,down,7,1,,\"metrics page: refused\"\r\n" +
		"x,120,busy,9,2,280,\r\n" +
		"x,180,bu" // cut off
	rows, err := readSamples(strings.NewReader(csv))
	if err != nil || len(rows) != 3 {
		t.Fatalf("%d rows, %v", len(rows), err)
	}
	if _, ok := rows[1].v["handles"]; ok || rows[1].phase != "down" || rows[2].start != 2 || rows[2].v["handles"] != 280 {
		t.Fatalf("rows %+v", rows)
	}
}

func TestPhases(t *testing.T) {
	cycle := 12 * time.Minute
	at := func(profile string, minute float64) string {
		return phaseAt(profile, cycle, time.Duration(minute*float64(time.Minute)))
	}
	want := map[float64]string{0: phaseBusy, 4.5: phaseQuiet, 7.5: phaseSilent, 10.1: phaseDown, 10.3: phaseBusy, 10.6: phaseDown,
		10.8: phaseBusy, 11.5: phaseBusy, 16.5: phaseQuiet}
	for m, p := range want {
		if got := at("mixed", m); got != p {
			t.Errorf("mixed at %v min: %s, want %s", m, got, p)
		}
	}
	if at("quiet", 0) != phaseQuiet || at("quiet", 30) != phaseQuiet || at("silent", 0) != phaseQuiet || at("silent", 30) != phaseSilent {
		t.Error("quiet or silent")
	}
	if at("flapping", 0) != phaseBusy || at("flapping", 13) != phaseDown || at("flapping", 16) != phaseBusy {
		t.Error("flapping")
	}
}

func TestParseTCP(t *testing.T) {
	b := make([]byte, 4+24+56)
	binary.LittleEndian.PutUint32(b, 1)
	r := b[4:]
	binary.LittleEndian.PutUint32(r, 5) // established
	copy(r[4:], []byte{127, 0, 0, 1})
	copy(r[12:], []byte{192, 0, 2, 1})
	binary.LittleEndian.PutUint32(r[20:], 42)
	rows := parseTCP(b[:28], windows.AF_INET)
	if len(rows) != 1 || rows[0].pid != 42 || rows[0].remote != netip.MustParseAddr("192.0.2.1") || !rows[0].outside() {
		t.Fatalf("v4: %+v", rows)
	}
	b6 := make([]byte, 4+56)
	binary.LittleEndian.PutUint32(b6, 1)
	r = b6[4:]
	r[15] = 1 // ::1
	binary.LittleEndian.PutUint32(r[48:], 2)
	binary.LittleEndian.PutUint32(r[52:], 43)
	rows = parseTCP(b6, windows.AF_INET6)
	if len(rows) != 1 || !rows[0].listening() || rows[0].outside() || rows[0].pid != 43 {
		t.Fatalf("v6: %+v", rows)
	}
	listenAll := tcpRow{state: tcpListen, local: netip.MustParseAddr("0.0.0.0")}
	if !listenAll.outside() {
		t.Error("listening on every address passed as loopback")
	}
}

// The program is started again after the service's failure actions' delays.
func TestRestartDelayFollowsFailureActions(t *testing.T) {
	var p program
	at := time.Date(2026, 12, 4, 0, 0, 0, 0, time.UTC)
	var got []time.Duration
	for _, after := range []time.Duration{0, time.Hour, time.Hour, 23 * time.Hour, 24*time.Hour + time.Second, time.Hour} {
		at = at.Add(after)
		got = append(got, p.restartDelay(at))
	}
	// the fourth failure is within a day of the third; the fifth comes after a day without one
	if fmt.Sprint(got) != "[1m0s 1m0s 5m0s 5m0s 1m0s 1m0s]" {
		t.Fatalf("delays %v", got)
	}
}

// The container's proof asks Windows for a route before it says that nothing could be sent.
func TestRouteToLoopback(t *testing.T) {
	if route, err := routeTo(netip.MustParseAddr("::1")); err != nil || !route {
		t.Fatalf("no route to ::1: %v", err)
	}
}

func TestParseMetrics(t *testing.T) {
	m := parseMetrics("# HELP go_goroutines x\ngo_goroutines 41\nsgc_snowflake_state{state=\"running\"} 1\n" +
		"sgc_snowflake_month_kb{dir=\"in\"} 12\n")
	if m["go_goroutines"] != "41" || m["state"] != "running" || m[`sgc_snowflake_month_kb{dir="in"}`] != "12" {
		t.Fatalf("%v", m)
	}
}
