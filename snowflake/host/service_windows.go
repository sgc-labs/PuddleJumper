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

type service struct{ path string }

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

// Execute is the service's control loop. Stop and Shutdown stop the host; Pause and
// Continue are the user's pause; ParamChange reads snowflake.conf again.
func (s *service) Execute(_ []string, req <-chan svc.ChangeRequest, st chan<- svc.Status) (bool, uint32) {
	st <- svc.Status{State: svc.StartPending, WaitHint: 10000}
	h, err := NewHost(s.path, nil)
	if err != nil {
		// nothing else can say why: the log may not be open
		if el, e := eventlog.Open("MidwaySnowflake"); e == nil {
			el.Error(1, "midway-snowflake could not start: "+err.Error())
			el.Close()
		}
		return true, 1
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
				code := <-done
				return code != 0, uint32(code)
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
