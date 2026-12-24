// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"sync"
	"time"
)

// Host states, as sgc_snowflake_state{state} shows them.
const (
	StateStarting      = "starting"
	StateRunning       = "running"
	StatePausedUser    = "paused_user"
	StatePausedTotals  = "paused_totals"
	StatePausedBattery = "paused_battery"
	StatePausedMetered = "paused_metered"
	StatePausedCap     = "paused_cap"
	StatePausedUnsaved = "paused_unsaved"
	StateOff           = "off"
	StateError         = "error"
)

// The library's bridge check backs off like this after failures (task.ExpBackoff in
// proxy/lib Start: 5 min, doubling, at most 24 h).
const (
	bridgeRetryMin = 5 * time.Minute
	bridgeRetryMax = 24 * time.Hour
)

// Status is what the metrics page shows besides the totals. Safe for concurrent use.
type Status struct {
	mu            sync.Mutex
	state         string
	nat           string
	brokerOK      int       // 1, 0, or -1 before the first poll of this proxy run
	brokerFails   int       // failed polls since the last good one, or since this proxy run began
	brokerBad     time.Time // the first of them
	brokerLastOK  time.Time
	nameBlocked   bool // the broker's name leads nowhere on this PC (brokername.go)
	bridgeOK      int  // 1, 0, or -1 before the first check of this proxy run
	bridgeFails   int
	bridgeBad     time.Time // the first of the failed checks in a row
	bridgeRetryAt time.Time
	connected     int64  // this proxy run: EventOnProxyClientConnected
	over          int64  // this proxy run: EventOnProxyConnectionOver
	unopened      int64  // this proxy run: people matched with it whose connection did not open (EventOnProxyConnectionFailed), in a row since the last one that did (PJ#85)
	starts        int64  // proxy runs started in this process
	httpErrors    int64  // "remote returned status code" lines in this process
	settings      string // SHA-256 (hex) of the settings file in use; "" before one is read
	cost          string // Windows' last answer about the connection's cost (metered.go)
	choiceSaved   bool   // the person's stop or start is in the data folder (choice.go)
	stoppedSince  int64  // when the person stopped sharing (unix seconds, 0 not known or not stopped)
	totalsUnsaved bool   // the last save of the totals failed, or the file there is to stay (saveTotals)
}

// natUnknown is what the library reports when a run's NAT check failed (nat.NATUnknown), and what
// is shown before the first check.
const natUnknown = "unknown"

func newStatus() *Status {
	return &Status{state: StateStarting, nat: natUnknown, brokerOK: -1, bridgeOK: -1, cost: CostUnchecked}
}

// StatusView is a copy of Status for the metrics page.
type StatusView struct {
	State         string
	NAT           string
	BrokerOK      int
	BrokerLastOK  time.Time
	NameBlocked   bool
	BridgeOK      int
	ServerDown    time.Time // when a server that has failed twice or more in a row first did; zero for none
	BridgeRetryAt time.Time
	Clients       int64
	Unopened      int64
	Starts        int64
	HTTPErrors    int64
	Settings      string
	Cost          string
	ChoiceSaved   bool
	StoppedSince  int64
	TotalsUnsaved bool
}

func (s *Status) View() StatusView {
	s.mu.Lock()
	defer s.mu.Unlock()
	v := StatusView{State: s.state, NAT: s.nat, BrokerOK: s.brokerOK, BrokerLastOK: s.brokerLastOK, NameBlocked: s.nameBlocked,
		BridgeOK: s.bridgeOK, BridgeRetryAt: s.bridgeRetryAt, Starts: s.starts, HTTPErrors: s.httpErrors, Settings: s.settings, Cost: s.cost,
		ChoiceSaved: s.choiceSaved, StoppedSince: s.stoppedSince, TotalsUnsaved: s.totalsUnsaved}
	if s.bridgeFails > 1 {
		v.ServerDown = s.bridgeBad
	} else if s.brokerFails > 1 {
		v.ServerDown = s.brokerBad
	}
	if s.state == StateRunning || s.state == StateStarting {
		v.Clients = max(0, s.connected-s.over)
		v.Unopened = s.unopened
	}
	return v
}

// setChoice records whether the person's stop or start is saved, and when they stopped.
func (s *Status) setChoice(saved bool, since int64) {
	s.mu.Lock()
	s.choiceSaved, s.stoppedSince = saved, since
	s.mu.Unlock()
}

// setTotalsSaved records whether the totals are in the data folder.
func (s *Status) setTotalsSaved(saved bool) {
	s.mu.Lock()
	s.totalsUnsaved = !saved
	s.mu.Unlock()
}

func (s *Status) setState(state string) {
	s.mu.Lock()
	s.state = state
	s.mu.Unlock()
}

// newRun resets what belongs to one proxy run.
func (s *Status) newRun() {
	s.mu.Lock()
	s.connected, s.over, s.unopened = 0, 0, 0
	s.brokerOK, s.bridgeOK, s.brokerFails, s.bridgeFails, s.nameBlocked = -1, -1, 0, 0, false
	s.bridgeRetryAt = time.Time{}
	s.starts++
	s.mu.Unlock()
}

// clientsNow is the number of people connected to the current run, whatever the state (View
// shows it only while running or starting).
func (s *Status) clientsNow() int64 {
	s.mu.Lock()
	defer s.mu.Unlock()
	return max(0, s.connected-s.over)
}

// clearClients sets people now to 0 when a run is stopped or ends by itself: its clients
// are being dropped, and their close events are no longer counted. It returns how many there
// were.
func (s *Status) clearClients() int64 {
	s.mu.Lock()
	defer s.mu.Unlock()
	n := max(0, s.connected-s.over)
	s.connected, s.over = 0, 0
	return n
}

func (s *Status) setSettings(sum string) {
	s.mu.Lock()
	s.settings = sum
	s.mu.Unlock()
}

func (s *Status) setCost(c string) {
	s.mu.Lock()
	s.cost = c
	s.mu.Unlock()
}

func (s *Status) setNAT(t string) {
	s.mu.Lock()
	s.nat = t
	s.mu.Unlock()
}

func (s *Status) clientEvent(connected bool) {
	s.mu.Lock()
	if connected {
		s.connected++
		s.unopened = 0 // someone could reach this proxy: the run of failures is over
	} else {
		s.over++
	}
	s.mu.Unlock()
}

// connectionFailed counts a person matched with this proxy whose connection did not open in
// time: the library's "Timed out waiting for client to open data channel" (PJ#85). A run of
// them with none opening is what a network that blocks the connections sharing needs looks
// like (outbound UDP blocked: every match times out). A stricter home router alone sees some
// too, so the app warns only after several in a row.
func (s *Status) connectionFailed() {
	s.mu.Lock()
	s.unopened++
	s.mu.Unlock()
}

func (s *Status) httpError() {
	s.mu.Lock()
	s.httpErrors++
	s.mu.Unlock()
}

func (s *Status) brokerResult(ok bool, now time.Time) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if ok {
		s.brokerOK, s.brokerFails, s.brokerLastOK, s.nameBlocked = 1, 0, now, false
	} else {
		if s.brokerFails == 0 {
			s.brokerBad = now
		}
		s.brokerOK = 0
		s.brokerFails++
	}
}

// setNameBlocked records what the lookups of the broker's name say (brokername.go). A poll that
// has worked since lastOK, the last good one they knew of, counts for more.
func (s *Status) setNameBlocked(blocked bool, lastOK time.Time) {
	s.mu.Lock()
	defer s.mu.Unlock()
	s.nameBlocked = blocked && s.brokerLastOK.Equal(lastOK)
}

func (s *Status) bridgeResult(ok bool, now time.Time) {
	s.mu.Lock()
	defer s.mu.Unlock()
	if ok {
		s.bridgeOK, s.bridgeFails, s.bridgeRetryAt = 1, 0, time.Time{}
		return
	}
	if s.bridgeFails == 0 {
		s.bridgeBad = now
	}
	s.bridgeOK = 0
	s.bridgeFails++
	wait := bridgeRetryMin
	for i := 1; i < s.bridgeFails && wait < bridgeRetryMax; i++ {
		wait *= 2
	}
	s.bridgeRetryAt = now.Add(min(wait, bridgeRetryMax))
}
