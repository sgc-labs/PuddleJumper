// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"os"
	"time"

	"golang.org/x/sys/windows/registry"
	"golang.org/x/sys/windows/svc"
	"golang.org/x/sys/windows/svc/eventlog"
)

type service struct {
	path string
	// tests only: replaces startHost, and sees the host before it runs
	newHost func(path string) (*Host, error)
	onHost  func(*Host)
}

// runAsService returns ok=false when this process was not started by the service manager.
func runAsService(path string) (ok bool, code int) {
	is, err := svc.IsWindowsService()
	if err != nil || !is {
		return false, 0
	}
	s := &service{path: path}
	if err := svc.Run("", s); err != nil {
		return true, 1
	}
	return true, 0
}

const accepted = svc.AcceptStop | svc.AcceptShutdown | svc.AcceptPauseAndContinue | svc.AcceptParamChange

// defaultServiceName names the event log source when the service manager gave no name.
const defaultServiceName = "SgcSnowflake"

// lastLook is how long controls are still read once Windows knows that no more are taken: one may be on its way.
const lastLook = 250 * time.Millisecond

// Execute ignores any control it does not name: every signed-in account can send the user-defined ones.
// It ignores any start argument but startStoppedArg too.
func (s *service) Execute(args []string, req <-chan svc.ChangeRequest, st chan<- svc.Status) (bool, uint32) {
	st <- svc.Status{State: svc.StartPending, WaitHint: 10000}
	// The log may not be open yet. The source is this service's own name, so a test service never writes under the real one's.
	name := defaultServiceName
	if len(args) > 0 && args[0] != "" {
		name = args[0]
	}
	report := func(text string) {
		if el, e := eventlog.Open(name); e == nil {
			el.Error(1, text)
			el.Close()
		}
	}
	// The person's last word was a stop that could not be saved. The service then ends cleanly: after a failure
	// Windows would start a process that shares against it.
	stopLost := false
	startStopped := false
	for _, a := range args[min(1, len(args)):] {
		startStopped = startStopped || a == startStoppedArg
	}
	if startStopped {
		// Saved before the host is made: if that fails, the start Windows tries next has no argument.
		dir := dataDirOf(s.path)
		err := os.MkdirAll(dir, 0o750)
		if err == nil {
			err = writeStopped(dir, time.Now().Unix(), true)
		}
		if err != nil {
			report("sgc-snowflake could not keep the stop it was started with: " + err.Error())
			stopped, _, _ := readStopped(dir, time.Now())
			stopLost = !stopped
		}
	}
	newHost := s.newHost
	if newHost == nil {
		newHost = func(path string) (*Host, error) {
			return startHost(path, nil)
		}
	}
	h, err := newHost(s.path)
	if err != nil {
		report("sgc-snowflake could not start: " + err.Error())
		if stopLost {
			return false, 0
		}
		return true, 1
	}
	// only for a service, not for a run in a console
	h.putSummary = registrySummary(registry.LOCAL_MACHINE, summaryKey(name))
	h.putWaiting = registryWaiting(registry.LOCAL_MACHINE, summaryKey(name))
	h.askName = lookUpBroker
	if s.onHost != nil {
		s.onHost(h)
	}
	if startStopped {
		h.StartStopped()
	}
	stopped := h.Stopped()
	stopLost = false // the host has the stop now, and does not end by itself while it stands
	keep := func(cmd string) {
		err := h.AfterRun(cmd)
		stopLost = false
		if err != nil {
			if cmd == "pause" {
				// a file that is there counts, even if it could not be written to the disk
				stopped, _, _ := readStopped(dataDirOf(s.path), time.Now())
				stopLost = !stopped
			}
			report("sgc-snowflake could not keep the last " + cmd + ": " + err.Error())
		}
	}
	// ended is for a host that ended by itself. Windows is told first that no more controls are taken: a later sender then
	// gets an error (ERROR_SERVICE_CANNOT_ACCEPT_CTRL), where a control after the last look would be lost.
	ended := func(code int) (bool, uint32) {
		st <- svc.Status{State: svc.StopPending, WaitHint: 10000}
		if drainControls(req, keep, lastLook) {
			return false, 0
		}
		if stopLost {
			report("sgc-snowflake ended by itself with a stop it could not keep; " +
				"it stays stopped until somebody starts it, or Windows starts again")
			return false, 0
		}
		return code != 0, uint32(code)
	}
	done := make(chan int, 1)
	go func() { done <- h.Run() }()
	// Running first, also for a host that starts stopped: any other state after StartPending may be read as a failed start
	// (Microsoft Learn, "Service State Transitions").
	st <- svc.Status{State: svc.Running, Accepts: accepted}
	if stopped {
		st <- svc.Status{State: svc.PausePending, Accepts: accepted, WaitHint: 10000}
		st <- svc.Status{State: svc.Paused, Accepts: accepted}
	}
	for {
		select {
		case c := <-req:
			switch c.Cmd {
			case svc.Interrogate:
				st <- c.CurrentStatus
			case svc.Stop, svc.Shutdown:
				// the host waits up to 10 s for the proxy's connections to close
				st <- svc.Status{State: svc.StopPending, WaitHint: 20000}
				select {
				case h.ctl <- "stop":
					<-done
				case <-done: // it was ending by itself
				}
				// Nothing to drain: after a stop Windows sends no other control (Microsoft Learn, LPHANDLER_FUNCTION_EX).
				// Always a clean stop, even when the host was about to recycle: a failure would have Windows start it again.
				return false, 0
			case svc.Pause, svc.Continue:
				// Windows is told Paused or Running only once the host has tried to save the choice: a PC that loses
				// power just after Paused is to come up stopped.
				cmd, pending := "pause", svc.PausePending
				if c.Cmd == svc.Continue {
					cmd, pending = "continue", svc.ContinuePending
				}
				st <- svc.Status{State: pending, Accepts: accepted, WaitHint: 10000}
				select {
				case paused := <-h.Ask(cmd):
					after := svc.Running
					if paused {
						after = svc.Paused
					}
					st <- svc.Status{State: after, Accepts: accepted}
				case code := <-done:
					// the host may not have taken the choice, and the next process could then share against a stop
					keep(cmd)
					return ended(code)
				}
			case svc.ParamChange:
				// a host that is ending takes no more commands: with their queue full this would wait for ever
				select {
				case h.ctl <- "reload":
					st <- c.CurrentStatus
				case code := <-done:
					return ended(code)
				}
			}
		case <-h.Changed():
			// asked again before Windows is told: the person may have stopped it since
			select {
			case paused := <-h.Ask("state"):
				if !paused {
					st <- svc.Status{State: svc.ContinuePending, Accepts: accepted, WaitHint: 10000}
					st <- svc.Status{State: svc.Running, Accepts: accepted}
				}
			case code := <-done:
				return ended(code)
			}
		case code := <-done:
			return ended(code)
		}
	}
}

// drainControls reads controls until none has come for the time quiet, and says whether a stop or shutdown was among them.
func drainControls(req <-chan svc.ChangeRequest, keep func(cmd string), quiet time.Duration) (stop bool) {
	for {
		select {
		case c := <-req:
			switch c.Cmd {
			case svc.Pause:
				keep("pause")
			case svc.Continue:
				keep("continue")
			case svc.Stop, svc.Shutdown:
				stop = true
			}
		case <-time.After(quiet):
			return stop
		}
	}
}
