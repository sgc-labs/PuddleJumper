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

// The service name is whatever the service manager started us as; the setup tool names it
// (SgcSnowflake, or SgcSnowflakeTest for tests).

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

// lastLook is how long the service goes on reading controls once it has told Windows that it
// takes no more: one that Windows had let through just before is still on its way.
const lastLook = 250 * time.Millisecond

// Execute is the service's control loop. Stop and Shutdown stop the host; Pause and
// Continue are the person's Stop sharing and Start sharing, which the host keeps through a
// restart (choice.go); ParamChange reads snowflake.conf again. Any other control is ignored:
// the user-defined ones can be sent by every account that is signed in. args[0] is the name
// the service manager started us as; a start argument "stopped" after it is the person's Stop
// sharing too, and any other is ignored.
func (s *service) Execute(args []string, req <-chan svc.ChangeRequest, st chan<- svc.Status) (bool, uint32) {
	st <- svc.Status{State: svc.StartPending, WaitHint: 10000}
	// Nothing else can say why something failed here: the log may not be open. The source
	// is this service's own name, so a test service's errors never appear under the real
	// one's; the setup tool registers it (DESIGN section 5).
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
	// stopLost: the person's last word was a stop, and it could not be written down. A process
	// that Windows started after this one would share against it, so this one then ends as a
	// clean stop, which Windows does not follow with a start: nothing shares, as they asked.
	stopLost := false
	startStopped := false
	for _, a := range args[min(1, len(args)):] {
		startStopped = startStopped || a == startStoppedArg
	}
	if startStopped {
		// Kept before the host is made: a host that cannot start (its totals held open by
		// another program, say) ends here, and the start Windows tries next has no argument.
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
	// What only a service does: a run in a console has none of these.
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
				// a file that is there and could not be written to the disk still counts
				stopped, _, _ := readStopped(dataDirOf(s.path), time.Now())
				stopLost = !stopped
			}
			report("sgc-snowflake could not keep the last " + cmd + ": " + err.Error())
		}
	}
	// ended is what Execute returns once the host has ended by itself with this code. A
	// pause or continue that Windows handed over as it ended is kept for the next process,
	// and a stop is a clean stop, so that Windows does not start the service again. Windows is
	// told first that no more controls are taken: whoever sends one from here on is told so
	// (ERROR_SERVICE_CANNOT_ACCEPT_CTRL; Microsoft Learn, ControlService), where one that came
	// after the last look would be lost with nobody told.
	ended := func(code int) (bool, uint32) {
		st <- svc.Status{State: svc.StopPending, WaitHint: 10000}
		if drainControls(req, keep, lastLook) {
			return false, 0
		}
		if stopLost {
			report("sgc-snowflake ended by itself with a stop it could not keep; it stays stopped until somebody starts it, or Windows starts again")
			return false, 0
		}
		return code != 0, uint32(code)
	}
	done := make(chan int, 1)
	go func() { done <- h.Run() }()
	// Running first, also for a host that starts stopped: any other state after
	// StartPending may be read as a start that failed (Microsoft Learn, "Service State
	// Transitions"). Paused follows at once, by the way a pause goes.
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
				case <-done: // it was ending by itself, and no longer takes commands
				}
				// Nothing to drain here, unlike in ended: once Windows has sent a stop or a shutdown,
				// it sends no other control (Microsoft Learn, LPHANDLER_FUNCTION_EX).
				// A stop that was asked for is a clean stop, even if the host was about to
				// recycle (code 3) at the same moment: reporting it as a failure would make
				// the service manager start the service again (failureflag 1).
				return false, 0
			case svc.Pause, svc.Continue:
				// Windows is told Paused or Running only once the host has taken the choice
				// and tried to save it: a PC that loses power just after Paused keeps the
				// stop. Stop and Shutdown stay accepted meanwhile; they wait their turn.
				// A Continue that may not end the stop (startHeld) goes back to Paused.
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
					// The host ended by itself meanwhile (a recycle), and may not have taken
					// the choice: it is kept here, or the process Windows starts next would
					// share against a stop.
					keep(cmd)
					return ended(code)
				}
			case svc.ParamChange:
				// A host that is ending by itself takes no more commands: once their queue is
				// full, waiting for a place in it would last for ever. Every signed-in account
				// may send this control.
				select {
				case h.ctl <- "reload":
					st <- c.CurrentStatus
				case code := <-done:
					return ended(code)
				}
			}
		case <-h.Changed():
			// The host found that sharing was not stopped after all (a start that could not
			// tell, rereadChoice), after Windows was told Paused. What Windows is told now
			// is what the controller says now: the person may have stopped it since.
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
			// the host ended by itself (code 3: start a clean process; the service's
			// failure actions restart it)
			return ended(code)
		}
	}
}

// drainControls takes the controls Windows has handed over and nobody has read, in their
// order, until none has come for the time quiet: keep is called for each pause and continue,
// and the answer is whether a stop or shutdown was among them.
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
