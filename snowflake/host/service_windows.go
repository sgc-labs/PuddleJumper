// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"os"
	"slices"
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

// serviceRun is one start of the service, from its first state to its last.
type serviceRun struct {
	name string // the event log source
	dir  string
	h    *Host
	req  <-chan svc.ChangeRequest
	st   chan<- svc.Status
	done chan int
	// The person's last word was a stop that could not be saved. The service then ends cleanly: after a failure
	// Windows would start a process that shares against it.
	stopLost bool
}

// serviceEnd is what Execute returns to Windows.
type serviceEnd struct {
	failed bool
	code   uint32
}

var cleanEnd = &serviceEnd{}

// Execute ignores any control it does not name: every signed-in account can send the user-defined ones.
// It ignores any start argument but startStoppedArg too.
func (s *service) Execute(args []string, req <-chan svc.ChangeRequest, st chan<- svc.Status) (bool, uint32) {
	st <- svc.Status{State: svc.StartPending, WaitHint: 10000}
	r := &serviceRun{name: defaultServiceName, dir: dataDirOf(s.path), req: req, st: st, done: make(chan int, 1)}
	if len(args) > 0 && args[0] != "" {
		r.name = args[0]
	}
	end := r.start(s, slices.Contains(args[min(1, len(args)):], startStoppedArg))
	for end == nil {
		end = r.next()
	}
	return end.failed, end.code
}

// start makes the host and runs it. It returns nil once the service runs.
func (r *serviceRun) start(s *service, startStopped bool) *serviceEnd {
	if startStopped {
		// Saved before the host is made: if that fails, the start Windows tries next has no argument.
		r.saveFirstStop()
	}
	newHost := s.newHost
	if newHost == nil {
		newHost = func(path string) (*Host, error) {
			return startHost(path, nil)
		}
	}
	h, err := newHost(s.path)
	if err != nil {
		r.report("sgc-snowflake could not start: " + err.Error())
		if r.stopLost {
			return cleanEnd
		}
		return &serviceEnd{failed: true, code: 1}
	}
	r.h = h
	// only for a service, not for a run in a console
	h.putSummary = registrySummary(registry.LOCAL_MACHINE, summaryKey(r.name))
	h.putWaiting = registryWaiting(registry.LOCAL_MACHINE, summaryKey(r.name))
	h.askName = lookUpBroker
	if s.onHost != nil {
		s.onHost(h)
	}
	if startStopped {
		h.StartStopped()
	}
	stopped := h.Stopped()
	r.stopLost = false // the host has the stop now, and does not end by itself while it stands
	go func() { r.done <- h.Run() }()
	// Running first, also for a host that starts stopped: any other state after StartPending may be read as a failed start
	// (Microsoft Learn, "Service State Transitions").
	r.tell(svc.Running)
	if stopped {
		r.tellPending(svc.PausePending)
		r.tell(svc.Paused)
	}
	return nil
}

func (r *serviceRun) saveFirstStop() {
	err := os.MkdirAll(r.dir, 0o750)
	if err == nil {
		err = writeStopped(r.dir, time.Now().Unix(), true)
	}
	if err != nil {
		r.report("sgc-snowflake could not keep the stop it was started with: " + err.Error())
		r.stopLost = !r.stopIsKept()
	}
}

// stopIsKept: a file that is there counts, even if it could not be written to the disk.
func (r *serviceRun) stopIsKept() bool {
	stopped, _, _ := readStopped(r.dir, time.Now())
	return stopped
}

// report writes to the event log, as the program's own log may not be open yet.
func (r *serviceRun) report(text string) {
	if el, err := eventlog.Open(r.name); err == nil {
		el.Error(1, text)
		el.Close()
	}
}

func (r *serviceRun) tell(state svc.State) {
	r.st <- svc.Status{State: state, Accepts: accepted}
}

func (r *serviceRun) tellPending(state svc.State) {
	r.st <- svc.Status{State: state, Accepts: accepted, WaitHint: 10000}
}

// next takes one event and returns nil while the service goes on.
func (r *serviceRun) next() *serviceEnd {
	select {
	case c := <-r.req:
		return r.control(c)
	case <-r.h.Changed():
		return r.tellContinued()
	case code := <-r.done:
		return r.ended(code)
	}
}

func (r *serviceRun) control(c svc.ChangeRequest) *serviceEnd {
	switch c.Cmd {
	case svc.Interrogate:
		r.st <- c.CurrentStatus
	case svc.Stop, svc.Shutdown:
		return r.stop()
	case svc.Pause:
		return r.choose("pause", svc.PausePending)
	case svc.Continue:
		return r.choose("continue", svc.ContinuePending)
	case svc.ParamChange:
		// a host that is ending takes no more commands: with their queue full this would wait for ever
		select {
		case r.h.ctl <- "reload":
			r.st <- c.CurrentStatus
		case code := <-r.done:
			return r.ended(code)
		}
	}
	return nil
}

// stop always ends cleanly, even when the host was about to recycle: a failure would have Windows start it again.
// Nothing to drain: after a stop Windows sends no other control (Microsoft Learn, LPHANDLER_FUNCTION_EX).
func (r *serviceRun) stop() *serviceEnd {
	// the host waits up to 10 s for the proxy's connections to close
	r.st <- svc.Status{State: svc.StopPending, WaitHint: 20000}
	select {
	case r.h.ctl <- "stop":
		<-r.done
	case <-r.done: // it was ending by itself
	}
	return cleanEnd
}

// choose tells Windows Paused or Running only once the host has tried to save the choice: a PC that loses
// power just after Paused is to come up stopped.
func (r *serviceRun) choose(cmd string, pending svc.State) *serviceEnd {
	r.tellPending(pending)
	select {
	case paused := <-r.h.Ask(cmd):
		if paused {
			r.tell(svc.Paused)
		} else {
			r.tell(svc.Running)
		}
		return nil
	case code := <-r.done:
		// the host may not have taken the choice, and the next process could then share against a stop
		r.keep(cmd)
		return r.ended(code)
	}
}

// tellContinued asks again before Windows is told: the person may have stopped sharing since.
func (r *serviceRun) tellContinued() *serviceEnd {
	select {
	case paused := <-r.h.Ask("state"):
		if !paused {
			r.tellPending(svc.ContinuePending)
			r.tell(svc.Running)
		}
		return nil
	case code := <-r.done:
		return r.ended(code)
	}
}

// keep saves a choice that the host was too late for.
func (r *serviceRun) keep(cmd string) {
	err := r.h.AfterRun(cmd)
	r.stopLost = false
	if err != nil {
		if cmd == "pause" {
			r.stopLost = !r.stopIsKept()
		}
		r.report("sgc-snowflake could not keep the last " + cmd + ": " + err.Error())
	}
}

// ended is for a host that ended by itself. Windows is told first that no more controls are taken: a later sender then
// gets an error (ERROR_SERVICE_CANNOT_ACCEPT_CTRL), where a control after the last look would be lost.
func (r *serviceRun) ended(code int) *serviceEnd {
	r.st <- svc.Status{State: svc.StopPending, WaitHint: 10000}
	if drainControls(r.req, r.keep, lastLook) {
		return cleanEnd
	}
	if r.stopLost {
		r.report("sgc-snowflake ended by itself with a stop it could not keep; " +
			"it stays stopped until somebody starts it, or Windows starts again")
		return cleanEnd
	}
	return &serviceEnd{failed: code != 0, code: uint32(code)}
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
