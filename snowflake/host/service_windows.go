// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"golang.org/x/sys/windows/svc"
	"golang.org/x/sys/windows/svc/eventlog"
)

// The service name is whatever the service manager started us as; the setup tool names it
// (MidwaySnowflake, or MidwaySnowflakeTest for tests).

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
const defaultServiceName = "MidwaySnowflake"

// Execute is the service's control loop. Stop and Shutdown stop the host; Pause and
// Continue are the user's pause; ParamChange reads snowflake.conf again. args[0] is the
// name the service manager started us as.
func (s *service) Execute(args []string, req <-chan svc.ChangeRequest, st chan<- svc.Status) (bool, uint32) {
	st <- svc.Status{State: svc.StartPending, WaitHint: 10000}
	newHost := s.newHost
	if newHost == nil {
		newHost = func(path string) (*Host, error) { return startHost(path, nil) }
	}
	h, err := newHost(s.path)
	if err != nil {
		// Nothing else can say why: the log may not be open. The source is this service's
		// own name, so a test service's errors never appear under the real one's; the
		// setup tool registers it (DESIGN section 5).
		name := defaultServiceName
		if len(args) > 0 && args[0] != "" {
			name = args[0]
		}
		if el, e := eventlog.Open(name); e == nil {
			el.Error(1, "midway-snowflake could not start: "+err.Error())
			el.Close()
		}
		return true, 1
	}
	if s.onHost != nil {
		s.onHost(h)
	}
	done := make(chan int, 1)
	go func() { done <- h.Run() }()
	st <- svc.Status{State: svc.Running, Accepts: accepted}
	for {
		select {
		case c := <-req:
			switch c.Cmd {
			case svc.Interrogate:
				st <- c.CurrentStatus
			case svc.Stop, svc.Shutdown:
				// the host waits up to 10 s for the proxy's connections to close
				st <- svc.Status{State: svc.StopPending, WaitHint: 20000}
				h.Control("stop")
				<-done
				// A stop that was asked for is a clean stop, even if the host was about to
				// recycle (code 3) at the same moment: reporting it as a failure would make
				// the service manager start the service again (failureflag 1).
				return false, 0
			case svc.Pause:
				h.Control("pause")
				st <- svc.Status{State: svc.Paused, Accepts: accepted}
			case svc.Continue:
				h.Control("continue")
				st <- svc.Status{State: svc.Running, Accepts: accepted}
			case svc.ParamChange:
				h.Control("reload")
				st <- c.CurrentStatus
			}
		case code := <-done:
			// the host ended by itself (code 3: start a clean process; the service's
			// failure actions restart it)
			return code != 0, uint32(code)
		}
	}
}
