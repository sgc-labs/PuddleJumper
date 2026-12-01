// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import "time"

// Pause on battery: the host reads the power status every powerPoll. Running on battery
// pauses the proxy at once; it resumes only after mainsSettle on mains in a row, so a loose
// plug or a short dip does not restart it again and again.
const (
	powerPoll   = 30 * time.Second
	mainsSettle = 60 * time.Second
)

type batteryDebounce struct {
	paused      bool
	onMainsFrom time.Time
}

// Update takes one reading and returns whether the proxy should be paused for battery.
// now should carry Go's monotonic clock (time.Now does), so moving the wall clock does
// not shorten or stretch the wait.
func (d *batteryDebounce) Update(now time.Time, onBattery bool) bool {
	if onBattery {
		d.paused, d.onMainsFrom = true, time.Time{}
		return true
	}
	if !d.paused {
		return false
	}
	if d.onMainsFrom.IsZero() {
		d.onMainsFrom = now
	}
	if now.Sub(d.onMainsFrom) >= mainsSettle {
		d.paused, d.onMainsFrom = false, time.Time{}
	}
	return d.paused
}

// Reset forgets the battery state (pause on battery was switched off).
func (d *batteryDebounce) Reset() { *d = batteryDebounce{} }
