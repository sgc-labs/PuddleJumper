// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import "time"

// meteredSettle is how long answers must stay not metered before the proxy resumes.
// With PauseOnMetered=1 the host asks Windows for the connection cost
// (GetNetworkConnectivityHint, metered_windows.go) every tick (tickEvery, 10 s).
// A metered answer (Fixed or Variable cost, or roaming) pauses the proxy at once.
// Unmetered and unknown answers count towards resuming, as after battery, so the proxy
// resumes 60 to 70 s after Windows stops saying metered. Unknown counts so that a PC that
// cannot tell is never kept paused. It covers no cost given, a failed call, or a Windows
// without the call. Windows also returns cost 0 with no error to a token whose groups are
// all deny-only. A no-network answer keeps the current state and restarts the wait, so the
// gap while rejoining a phone's hotspot does not count as time unmetered.
const meteredSettle = 60 * time.Second

// The answers, as sgc_snowflake_connection_cost{cost} shows them. CostUnchecked is shown
// while PauseOnMetered is off.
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
	levelLocal   = 2 // NetworkConnectivityLevelHintLocalAccess: a network, but no internet
	levelLimited = 4 // NetworkConnectivityLevelHintConstrainedInternetAccess: a sign-in page, say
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
