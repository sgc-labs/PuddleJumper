// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import "log"

// Why sharing waits, for every account on this PC: one of two fixed words beside the numbers (summary.go), and no more.
// Nothing is decided by it. A program that ended in a hurry can leave an old one behind, so a reader shows it only while
// Windows says that the service is paused.
const (
	waitingVersion = "version=1"
	waitingReset   = "settings-reset" // the settings were reset, and wait to be saved
	waitingLost    = "totals-lost"    // the totals were lost with a data limit set
)

// showWaiting writes only when the reason has changed or the last try failed. A reset goes before lost totals: it is to be ended first.
func (h *Host) showWaiting() {
	if h.putWaiting == nil {
		return
	}
	reason := ""
	if h.userPaused {
		switch err := startHeld(h.dataDir); {
		case err == errSettingsReset:
			reason = waitingReset
		case err != nil || h.choiceUnread:
			return // nobody can tell which it is
		case h.totalsLost:
			reason = waitingLost
		}
	}
	if h.waitingShown && h.waiting == reason {
		return
	}
	var lines []string
	if reason != "" {
		lines = []string{waitingVersion, "reason=" + reason}
	}
	err := h.putWaiting(lines)
	h.waiting, h.waitingShown = reason, err == nil
	if err == nil {
		h.waitingSaid = false
	} else if !h.waitingSaid && h.waitingLines.ok(h.now()) {
		log.Printf("host: the reason for the other accounts on this PC could not be changed: %v", err)
		h.waitingSaid = true
	}
}
