// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import "time"

// Battery pauses the proxy at once. It resumes only after mainsSettle on mains in a row, so a loose plug does not
// restart it again and again.
const (
	powerPoll   = 30 * time.Second
	mainsSettle = 60 * time.Second
)

type batteryDebounce struct {
	paused      bool
	onMainsFrom time.Time
}

// Update needs a now with Go's monotonic clock, so that setting the PC's clock does not change the wait.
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

func (d *batteryDebounce) Reset() { *d = batteryDebounce{} }
