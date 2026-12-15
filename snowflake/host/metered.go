// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import "time"

// Pause on a metered connection (issue sgc-labs/PuddleJumper#23): with PauseOnMetered=1 the host asks Windows how
// the PC's connection is charged (GetNetworkConnectivityHint, metered_windows.go) at every
// tick (tickEvery, 10 s). A metered answer pauses the proxy at once; it resumes only after
// meteredSettle of answers that are not metered in a row, as it does after battery, so 60 to
// 70 s after Windows stops saying metered.
//
// What each answer does:
//   - metered (Windows says the connection is charged by the amount used, Fixed or Variable,
//     or is roaming): pause.
//   - unmetered: counts towards resuming.
//   - unknown (Windows gave no cost, the call failed, or this Windows does not have it):
//     counts towards resuming too, so a PC that cannot say is never kept paused by it. The
//     call gives no cost, without an error, to a caller it does not let see the answer
//     (measured: a token whose every group is deny-only gets level 0, cost 0), so "unknown"
//     can also mean that.
//   - no network (Windows says there is none): keeps whatever was decided and starts the
//     wait again, so the moment between leaving a phone's hotspot and joining it again does
//     not count as time on an unmetered connection.
const meteredSettle = 60 * time.Second

// The answers, as sgc_snowflake_connection_cost{cost} shows them. CostUnchecked is shown
// while PauseOnMetered is off: Windows is not asked then.
const (
	CostUnchecked = "unchecked"
	CostUnmetered = "unmetered"
	CostMetered   = "metered"
	CostNoNetwork = "no_network"
	CostUnknown   = "unknown"
)

// connectionHint is NL_NETWORK_CONNECTIVITY_HINT (netioapi.h): 12 bytes, BOOLEANs as bytes.
type connectionHint struct {
	Level       int32 // NL_NETWORK_CONNECTIVITY_LEVEL_HINT
	Cost        int32 // NL_NETWORK_CONNECTIVITY_COST_HINT
	Approaching byte
	OverLimit   byte
	Roaming     byte
}

// nldef.h; a cost of 0 is NetworkConnectivityCostHintUnknown
const (
	levelNone    = 1 // NetworkConnectivityLevelHintNone (0 is unknown)
	costFree     = 1 // NetworkConnectivityCostHintUnrestricted
	costFixed    = 2 // NetworkConnectivityCostHintFixed: a plan with a data limit
	costVariable = 3 // NetworkConnectivityCostHintVariable: charged by the amount used
)

// costOf turns one reading into an answer.
func costOf(h connectionHint, err error) string {
	switch {
	case err != nil:
		return CostUnknown
	case h.Level == levelNone:
		return CostNoNetwork
	case h.Cost == costFixed || h.Cost == costVariable || h.Roaming != 0:
		return CostMetered
	case h.Cost == costFree:
		return CostUnmetered
	}
	return CostUnknown
}

type meteredDebounce struct {
	paused   bool
	freeFrom time.Time
}

// Update takes one answer and returns whether the proxy should be paused for a metered
// connection. now should carry Go's monotonic clock (time.Now does).
func (d *meteredDebounce) Update(now time.Time, cost string) bool {
	switch cost {
	case CostMetered:
		d.paused, d.freeFrom = true, time.Time{}
		return true
	case CostNoNetwork:
		d.freeFrom = time.Time{}
		return d.paused
	}
	if !d.paused {
		return false
	}
	if d.freeFrom.IsZero() {
		d.freeFrom = now
	}
	if now.Sub(d.freeFrom) >= meteredSettle {
		d.paused, d.freeFrom = false, time.Time{}
	}
	return d.paused
}

// Reset forgets the state (pause on a metered connection was switched off).
func (d *meteredDebounce) Reset() { *d = meteredDebounce{} }
