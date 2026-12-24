// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"log"
	"time"
)

// Control sends "pause", "continue", "reload" or "stop" to the controller.
func (h *Host) Control(cmd string) { h.ctl <- cmd }

// ctlAsk is a command whose sender waits until the controller has taken it.
type ctlAsk struct {
	cmd  string
	done chan bool
}

// Ask sends a command as Control does. Once it is carried out, the channel gives whether sharing is stopped.
// "state" only asks. A controller that has ended never answers.
func (h *Host) Ask(cmd string) <-chan bool {
	done := make(chan bool, 1)
	h.ask <- ctlAsk{cmd: cmd, done: done}
	return done
}

// Changed is told when sharing turns out not to be stopped, after a start that took it as stopped.
func (h *Host) Changed() <-chan struct{} { return h.changed }

// readChoice logs "paused" after the start line, as a pause does, so that the log shows a start that did not share.
func (h *Host) readChoice(now time.Time) {
	if h.totalsLost { // pauseForLost has just decided it
		log.Printf("host: paused")
		h.status.setChoice(h.choiceSaved, 0)
		return
	}
	stopped, since, err := readStopped(h.dataDir, now)
	h.totalsLost = stopped && err == nil && stoppedForLost(h.dataDir)
	h.userPaused, h.stoppedSince, h.choiceSaved, h.choiceUnread = stopped, since, err == nil, err != nil
	if err != nil {
		h.choiceSaid = err.Error()
		log.Printf("host: whether sharing was stopped could not be read, so it is taken as stopped: %v", err)
	}
	if stopped {
		log.Printf("host: paused")
	}
	h.status.setChoice(h.choiceSaved, h.stoppedSince)
}

// pauseForLost stops sharing because the totals were lost with a data cap set, until the person starts it.
// A stop that says the settings were reset is left as it is: that is to be known first, and sharing waits already.
func (h *Host) pauseForLost() {
	if stopSays(h.dataDir, resetText) {
		return
	}
	log.Printf("host: how much of the data limit is used is not known any more: sharing waits until it is started")
	h.userPaused, h.totalsLost, h.stoppedSince = true, true, 0
	h.saveChoice()
}

// rereadChoice asks again after a start that could not tell whether sharing was stopped. The doubt is never saved as a stop.
func (h *Host) rereadChoice() {
	stopped, since, err := readStopped(h.dataDir, h.now())
	if err != nil {
		if h.choiceAgain && h.choiceLines.ok(h.now()) { // each hour, and when logs come on
			log.Printf("host: whether sharing was stopped still cannot be read, so it stays stopped: %v", err)
			h.choiceAgain = false
		}
		return
	}
	h.choiceUnread, h.choiceSaved, h.choiceSaid = false, true, ""
	h.userPaused, h.stoppedSince = stopped, since
	h.totalsLost = stopped && stoppedForLost(h.dataDir)
	if stopped {
		log.Printf("host: whether sharing was stopped can be read now: it was")
	} else {
		log.Printf("host: whether sharing was stopped can be read now: it was not")
		log.Printf("host: resumed")
		select { // Windows was told Paused
		case h.changed <- struct{}{}:
		default:
		}
	}
	h.status.setChoice(true, since)
}

// StartStopped is the service's start argument "stopped". Call it before Run.
func (h *Host) StartStopped() { h.command("pause") }

// AfterRun keeps, for the next process, a pause or continue that came as the controller ended.
// Call it only once Run has returned. It logs nothing: the log is closed by then.
func (h *Host) AfterRun(cmd string) error {
	switch cmd {
	case "pause":
		if !h.userPaused {
			return writeStoppedAnew(h.dataDir, h.now().Unix(), true)
		}
		return writeStopped(h.dataDir, h.now().Unix(), false)
	case "continue":
		return clearStopped(h.dataDir)
	}
	return nil
}

// sayAgain has a failure that still stands logged once more, at its next try.
func (h *Host) sayAgain() { h.saveAgain, h.choiceAgain, h.waitingSaid = true, true, false }

// sayLimit keeps the lines about something that fails and works by turns from filling the capped log.
type sayLimit struct {
	from time.Time
	n    int
}

const maxSaidAnHour = 6

// ok says whether one more line may be written now, and counts it.
func (s *sayLimit) ok(now time.Time) bool {
	if now.Before(s.from) || now.Sub(s.from) >= time.Hour {
		s.from, s.n = now, 0
	}
	if s.n >= maxSaidAnHour {
		return false
	}
	s.n++
	return true
}

// Stopped says whether the person has stopped sharing. Call it before Run.
func (h *Host) Stopped() bool { return h.userPaused }

// saveChoice puts the person's choice in the data folder. When that fails the choice still holds, and every tick tries again.
func (h *Host) saveChoice() {
	if h.choiceUnread {
		h.rereadChoice()
		return
	}
	var err error
	if h.totalsLost {
		if err = writeStoppedLost(h.dataDir); err == nil {
			h.freshStop = false
			h.ledger.LetGo()
		}
	} else if h.userPaused {
		write := writeStopped
		if h.stopAnew {
			write = writeStoppedAnew
		}
		if err = write(h.dataDir, h.stoppedSince, h.freshStop); err == nil {
			h.freshStop = false
		}
	} else {
		err = clearStopped(h.dataDir)
	}
	said := ""
	if err != nil {
		said = err.Error()
	}
	// what the limit held back is said at a later try, so the last line is true
	if (said != h.choiceSaid || h.choiceAgain && err != nil) && h.choiceLines.ok(h.now()) {
		if err != nil {
			log.Printf("host: this choice is not kept through a restart yet: %v", err)
		} else {
			log.Printf("host: this choice is kept through a restart")
		}
		h.choiceSaid, h.choiceAgain = said, false
	}
	h.choiceSaved = err == nil
	h.status.setChoice(h.choiceSaved, h.stoppedSince)
}

func (h *Host) command(c string) {
	defer h.showWaiting()
	switch c {
	case "pause":
		if !h.userPaused {
			log.Printf("host: paused")
		}
		if !h.userPaused || h.choiceUnread {
			h.stoppedSince, h.freshStop, h.stopAnew = h.now().Unix(), true, !h.userPaused
		}
		h.userPaused, h.choiceUnread = true, false
		h.saveChoice()
	case "continue":
		if h.userPaused {
			if err := startHeld(h.dataDir); err != nil {
				if h.heldLines.ok(h.now()) {
					log.Printf("host: sharing stays stopped: %v", err)
				}
				return
			}
			log.Printf("host: resumed")
		}
		h.userPaused, h.stoppedSince, h.freshStop, h.choiceUnread, h.totalsLost = false, 0, false, false, false
		h.ledger.LetGo() // the person has chosen: the damaged totals file need not stay
		h.saveChoice()
	case "reload":
		h.reload()
	case "stop":
		log.Printf("host: stopping")
		h.quit = true
	}
}

func (h *Host) reload() {
	n, sum, err := readConfigFile(h.confPath)
	if err != nil {
		log.Printf("host: the new settings were refused, the previous ones stay: %v", err)
		return
	}
	o := h.cfg
	// Logging is switched before the page shows the file's hash: the settings tool waits for that hash to delete the logs.
	if n.KeepLogs && !o.KeepLogs {
		h.setKeepLogs(true)
		log.Printf("host: logs are on again")
	} else if !n.KeepLogs && o.KeepLogs {
		log.Printf("host: logs are off: nothing more is written to the log or the crash log")
		h.setKeepLogs(false)
	}
	// the file was taken, even when some of it waits for the next start
	h.status.setSettings(sum)
	if n.MetricsPort != o.MetricsPort || n.TestRun != o.TestRun || n.Broker != o.Broker || n.Relay != o.Relay ||
		n.Stun != o.Stun || n.NatProbe != o.NatProbe {
		log.Printf("host: MetricsPort, TestRun and the test endpoints change only when the service starts again")
		n.MetricsPort, n.TestRun, n.Broker, n.Relay, n.Stun, n.NatProbe = o.MetricsPort, o.TestRun, o.Broker, o.Relay, o.Stun, o.NatProbe
	}
	// a run that is stopping ends anyway, and the next one takes the new limit
	if n.Capacity != o.Capacity && h.cur != nil && !h.cur.stopped {
		if smallerLimit(n.Capacity, h.cur.capacity) {
			log.Printf("host: people at once changes from %s to %s: the proxy restarts, which drops the people connected now",
				capacityText(o.Capacity), capacityText(n.Capacity))
		} else if n.Capacity != h.cur.capacity {
			log.Printf("host: people at once changes from %s to %s: "+
				"the proxy restarts with it the first moment nobody is connected",
				capacityText(o.Capacity), capacityText(n.Capacity))
		}
	}
	if n.PauseOnBattery != o.PauseOnBattery || n.PauseOnMetered != o.PauseOnMetered || n.Enabled != o.Enabled ||
		n.CapGB != o.CapGB || n.CapDay != o.CapDay || n.CapSpread != o.CapSpread || n.RateMbit != o.RateMbit {
		log.Printf("host: settings: Enabled=%v CapGB=%d CapDay=%d CapSpread=%v RateMbit=%d PauseOnBattery=%v PauseOnMetered=%v",
			n.Enabled, n.CapGB, n.CapDay, n.CapSpread, n.RateMbit, n.PauseOnBattery, n.PauseOnMetered)
	}
	h.cfg = n
	bridgeLimit.Set(n.RateMbit) // holds at once, for the people connected now too
	h.checkLimit()
	now := h.now()
	h.ledger.SetCap(now, n.CapGB, n.CapDay)
	if n.CapDay != o.CapDay { // it moves the period's start (past.go)
		h.saveTotals(false)
	}
	h.ledger.SetSpread(n.CapSpread)
	h.checkPower(now, true)
	h.checkConnection(now)
	h.checkCap(now)
	h.checkUnsaved(now)
}

func (h *Host) setKeepLogs(keep bool) {
	if h.logFile != nil {
		h.logFile.setKeep(keep)
	}
	if keep {
		h.sayAgain() // what was said while logs were off went nowhere
	}
	if h.onKeepLogs != nil {
		h.onKeepLogs(keep)
	}
}
