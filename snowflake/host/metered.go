// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import "time"

// meteredSettle is how long answers must stay not metered before the proxy resumes. An unknown one counts as not metered,
// so that a PC that cannot tell is never kept paused.
const meteredSettle = 60 * time.Second

// The answers, as sgc_snowflake_connection_cost{cost} shows them.
const (
	CostUnchecked = "unchecked" // PauseOnMetered is off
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

// Update needs a now with Go's monotonic clock, so that setting the PC's clock does not change the wait.
func (d *meteredDebounce) Update(now time.Time, cost string) bool {
	switch cost {
	case CostMetered:
		d.paused, d.freeFrom = true, time.Time{}
		return true
	case CostNoNetwork: // the gap while a PC joins a phone's hotspot again is not time unmetered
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

func (d *meteredDebounce) Reset() { *d = meteredDebounce{} }
