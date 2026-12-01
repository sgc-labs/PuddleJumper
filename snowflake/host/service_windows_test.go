// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"fmt"
	"net"
	"os"
	"path/filepath"
	"testing"
	"time"

	"golang.org/x/sys/windows/svc"
)

// The service's control loop, driven the way the service manager drives it, without the
// service manager. The proxy is off (Enabled=0), and the test endpoints all point at
// 127.0.0.1:9, so nothing runs and nothing is contacted.

type svcHarness struct {
	t    *testing.T
	conf string
	req  chan svc.ChangeRequest
	st   chan svc.Status
	host *Host
	ret  chan [2]uint64
}

func startSvc(t *testing.T, onHost func(*Host)) *svcHarness {
	t.Helper()
	ln, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	port := ln.Addr().(*net.TCPAddr).Port
	ln.Close()
	x := &svcHarness{t: t, conf: filepath.Join(t.TempDir(), "snowflake.conf"),
		req: make(chan svc.ChangeRequest), st: make(chan svc.Status, 16), ret: make(chan [2]uint64, 1)}
	x.write(fmt.Sprintf("MetricsPort=%d\nEnabled=0\n", port))
	got := make(chan *Host, 1)
	s := &service{path: x.conf,
		newHost: func(p string) (*Host, error) { return NewHost(p, nil) },
		onHost: func(h *Host) {
			if onHost != nil {
				onHost(h)
			}
			got <- h
		}}
	go func() {
		specific, code := s.Execute([]string{"MidwaySnowflakeUnitTest"}, x.req, x.st)
		b := uint64(0)
		if specific {
			b = 1
		}
		x.ret <- [2]uint64{b, uint64(code)}
	}()
	x.expect(svc.StartPending)
	x.host = <-got
	x.expect(svc.Running)
	return x
}

func (x *svcHarness) write(conf string) {
	x.t.Helper()
	if err := os.WriteFile(x.conf, []byte(conf), 0o600); err != nil {
		x.t.Fatal(err)
	}
}

func (x *svcHarness) expect(want svc.State) {
	x.t.Helper()
	select {
	case s := <-x.st:
		if s.State != want {
			x.t.Fatalf("service status %d, want %d", s.State, want)
		}
		if want == svc.Running || want == svc.Paused {
			if s.Accepts != accepted {
				x.t.Fatalf("accepts %v, want %v", s.Accepts, accepted)
			}
		}
	case <-time.After(10 * time.Second):
		x.t.Fatalf("no service status %d", want)
	}
}

func (x *svcHarness) result() (bool, uint32) {
	x.t.Helper()
	select {
	case r := <-x.ret:
		return r[0] == 1, uint32(r[1])
	case <-time.After(30 * time.Second):
		x.t.Fatal("Execute did not return")
		return false, 0
	}
}

func TestServiceControls(t *testing.T) {
	x := startSvc(t, nil)
	x.req <- svc.ChangeRequest{Cmd: svc.Interrogate, CurrentStatus: svc.Status{State: svc.Running, Accepts: accepted}}
	x.expect(svc.Running)
	x.req <- svc.ChangeRequest{Cmd: svc.Pause}
	x.expect(svc.Paused)
	x.req <- svc.ChangeRequest{Cmd: svc.Continue}
	x.expect(svc.Running)
	x.req <- svc.ChangeRequest{Cmd: svc.Pause}
	x.expect(svc.Paused)
	// a new cap, read again on ParamChange
	port := x.host.cfg.MetricsPort
	x.write(fmt.Sprintf("MetricsPort=%d\nEnabled=0\nCapGB=5\n", port))
	x.req <- svc.ChangeRequest{Cmd: svc.ParamChange, CurrentStatus: svc.Status{State: svc.Paused, Accepts: accepted}}
	x.expect(svc.Paused)
	x.req <- svc.ChangeRequest{Cmd: svc.Stop}
	x.expect(svc.StopPending)
	if specific, code := x.result(); specific || code != 0 {
		t.Fatalf("a stop returned (%v, %d), want a clean stop", specific, code)
	}
	// Run has returned, so the controller's fields can be read
	if !x.host.userPaused || x.host.cfg.CapGB != 5 {
		t.Fatalf("after pause, continue, pause and a reload: paused %v, CapGB %d", x.host.userPaused, x.host.cfg.CapGB)
	}
}

// A stop that comes as the host is about to recycle is still a clean stop.
func TestServiceStopDuringRecycle(t *testing.T) {
	x := startSvc(t, func(h *Host) {
		h.exitCode = exitRecycle // as if a recycle had been decided as the stop came
		h.tickEvery = time.Hour
	})
	x.req <- svc.ChangeRequest{Cmd: svc.Shutdown}
	x.expect(svc.StopPending)
	if specific, code := x.result(); specific || code != 0 {
		t.Fatalf("a shutdown returned (%v, %d), want a clean stop", specific, code)
	}
}

// The host ending by itself with code 3 is reported as a service-specific failure, so the
// service manager's failure actions start a clean process.
func TestServiceRecycleExit(t *testing.T) {
	x := startSvc(t, func(h *Host) {
		for i := 0; i < maxHTTPErrors; i++ {
			h.status.httpError()
		}
		h.tickEvery = 20 * time.Millisecond
	})
	if specific, code := x.result(); !specific || code != exitRecycle {
		t.Fatalf("a recycle returned (%v, %d), want (true, %d)", specific, code, exitRecycle)
	}
}

// While the person has paused, a recycle waits until they continue (the pause would be
// lost in a new process).
func TestServiceRecycleWaitsForPause(t *testing.T) {
	x := startSvc(t, func(h *Host) { h.tickEvery = 20 * time.Millisecond })
	x.req <- svc.ChangeRequest{Cmd: svc.Pause}
	x.expect(svc.Paused)
	time.Sleep(300 * time.Millisecond) // the controller takes the pause before the errors
	for i := 0; i < maxHTTPErrors; i++ {
		x.host.status.httpError()
	}
	select {
	case r := <-x.ret:
		t.Fatalf("the host recycled while paused: %v", r)
	case <-time.After(500 * time.Millisecond):
	}
	x.req <- svc.ChangeRequest{Cmd: svc.Continue}
	x.expect(svc.Running)
	if specific, code := x.result(); !specific || code != exitRecycle {
		t.Fatalf("after continue: (%v, %d), want (true, %d)", specific, code, exitRecycle)
	}
}
