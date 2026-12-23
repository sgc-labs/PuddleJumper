// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import "log"

// Why sharing waits, for every account on this PC (issue PuddleJumper#293): one of two fixed words
// beside the numbers (summary.go, summary_windows.go), and no more: no time, size or limit. It is
// written when a wait begins and at each start while it lasts, and removed when it ends and at each
// start without one; never by the hour. It is only shown. A program that ended in a hurry can leave
// an old one behind, so a reader shows it only while Windows says that the service is paused.
// Nothing is decided by it here or anywhere: the stop file is what counts (choice.go).
const (
	waitingVersion = "version=1"
	waitingReset   = "settings-reset" // the settings were reset, and wait to be saved
	waitingLost    = "totals-lost"    // the totals were lost with a data limit set
)

// showWaiting brings the value in line with what sharing waits for, if that has changed or the last
// try failed. If both hold, the reset is said, for it is to be ended first. While the stop cannot be
// read, nobody can tell which it is, and the value is left as it is. A failure changes nothing about
// sharing: it is tried again at every tick, and said once and then by the hour (sayAgain).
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
			return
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
