// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"testing"
	"time"
)

func TestBatteryDebounce(t *testing.T) {
	var d batteryDebounce
	t0 := time.Now()
	at := func(s int) time.Time { return t0.Add(time.Duration(s) * time.Second) }
	steps := []struct {
		s         int
		onBattery bool
		paused    bool
	}{
		{0, false, false},   // on mains: runs
		{30, true, true},    // on battery: pauses at once
		{60, false, true},   // back on mains: still paused
		{90, false, true},   // 30 s on mains
		{100, true, true},   // a dip: the 60 s start again
		{130, false, true},  // mains again
		{160, false, true},  // 30 s
		{189, false, true},  // 59 s
		{190, false, false}, // 60 s on mains in a row: resumes
		{220, false, false},
	}
	for _, s := range steps {
		if got := d.Update(at(s.s), s.onBattery); got != s.paused {
			t.Fatalf("at %d s (battery %v): paused %v, want %v", s.s, s.onBattery, got, s.paused)
		}
	}
	d.Update(at(300), true)
	d.Reset()
	if d.Update(at(301), false) {
		t.Fatal("still paused after Reset")
	}
}

// readPower must work on this PC (a desktop says mains; a laptop says either).
func TestReadPower(t *testing.T) {
	onBattery, err := readPower()
	if err != nil {
		t.Fatal(err)
	}
	t.Logf("on battery now: %v", onBattery)
}
