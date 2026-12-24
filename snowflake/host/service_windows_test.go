// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"errors"
	"fmt"
	"io/fs"
	"net"
	"os"
	"path/filepath"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	"golang.org/x/sys/windows/svc"
)

// The service's control loop, driven as the service manager drives it, without it. The proxy is off (Enabled=0)
// and the test endpoints all point at 127.0.0.1:9, so nothing runs and nothing is contacted.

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
	x := startSvcIn(t, t.TempDir(), nil, onHost)
	x.expect(svc.Running)
	return x
}

// startSvcIn starts the service in dir with the start arguments args, as far as the host
// being made: the caller reads the states that follow StartPending.
func startSvcIn(t *testing.T, dir string, args []string, onHost func(*Host)) *svcHarness {
	t.Helper()
	return startSvcWith(t, dir, args, "Enabled=0\n", onHost)
}

// startSvcWith is startSvcIn with these settings after the port.
func startSvcWith(t *testing.T, dir string, args []string, conf string, onHost func(*Host)) *svcHarness {
	t.Helper()
	ln, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	port := ln.Addr().(*net.TCPAddr).Port
	ln.Close()
	x := &svcHarness{t: t, conf: filepath.Join(dir, "snowflake.conf"),
		req: make(chan svc.ChangeRequest), st: make(chan svc.Status, 16), ret: make(chan [2]uint64, 1)}
	x.write(fmt.Sprintf("MetricsPort=%d\n%s", port, conf))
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
		specific, code := s.Execute(append([]string{"SgcSnowflakeUnitTest"}, args...), x.req, x.st)
		b := uint64(0)
		if specific {
			b = 1
		}
		x.ret <- [2]uint64{b, uint64(code)}
	}()
	x.expect(svc.StartPending)
	x.host = <-got
	return x
}

// pause and resume send the control and read the two states Windows is told.
func (x *svcHarness) pause() {
	x.t.Helper()
	x.send(svc.ChangeRequest{Cmd: svc.Pause})
	x.expect(svc.PausePending)
	x.expect(svc.Paused)
}

func (x *svcHarness) resume() {
	x.t.Helper()
	x.send(svc.ChangeRequest{Cmd: svc.Continue})
	x.expect(svc.ContinuePending)
	x.expect(svc.Running)
}

// stop sends Stop and checks that it was a clean one.
func (x *svcHarness) stop() {
	x.t.Helper()
	x.send(svc.ChangeRequest{Cmd: svc.Stop})
	x.expect(svc.StopPending)
	if specific, code := x.result(); specific || code != 0 {
		x.t.Fatalf("a stop returned (%v, %d), want a clean stop", specific, code)
	}
}

func (x *svcHarness) write(conf string) {
	x.t.Helper()
	if err := os.WriteFile(x.conf, []byte(conf), 0o600); err != nil {
		x.t.Fatal(err)
	}
}

// send fails when nobody reads the control: a plain send would hold the test up for ever.
func (x *svcHarness) send(c svc.ChangeRequest) {
	x.t.Helper()
	select {
	case x.req <- c:
	case <-time.After(10 * time.Second):
		x.t.Fatalf("control %d was not read", c.Cmd)
	}
}

func (x *svcHarness) expect(want svc.State) {
	x.t.Helper()
	select {
	case s := <-x.st:
		if s.State != want {
			x.t.Fatalf("service status %d, want %d", s.State, want)
		}
		if want == svc.Running || want == svc.Paused || want == svc.PausePending || want == svc.ContinuePending {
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
	x.send(svc.ChangeRequest{Cmd: svc.Interrogate, CurrentStatus: svc.Status{State: svc.Running, Accepts: accepted}})
	x.expect(svc.Running)
	x.pause()
	x.resume()
	x.pause()
	// a new cap, read again on ParamChange
	port := x.host.cfg.MetricsPort
	x.write(fmt.Sprintf("MetricsPort=%d\nEnabled=0\nCapGB=5\n", port))
	x.send(svc.ChangeRequest{Cmd: svc.ParamChange, CurrentStatus: svc.Status{State: svc.Paused, Accepts: accepted}})
	x.expect(svc.Paused)
	x.send(svc.ChangeRequest{Cmd: svc.Stop})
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
	x.send(svc.ChangeRequest{Cmd: svc.Shutdown})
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
	x.expect(svc.StopPending) // Windows is told that no more controls are taken
	if specific, code := x.result(); !specific || code != exitRecycle {
		t.Fatalf("a recycle returned (%v, %d), want (true, %d)", specific, code, exitRecycle)
	}
}

// While the person has paused, a recycle waits until they continue (the pause would be
// lost in a new process).
func TestServiceRecycleWaitsForPause(t *testing.T) {
	x := startSvc(t, func(h *Host) { h.tickEvery = 20 * time.Millisecond })
	x.pause() // the controller has taken it before Paused is said
	for i := 0; i < maxHTTPErrors; i++ {
		x.host.status.httpError()
	}
	select {
	case r := <-x.ret:
		t.Fatalf("the host recycled while paused: %v", r)
	case <-time.After(500 * time.Millisecond):
	}
	x.send(svc.ChangeRequest{Cmd: svc.Continue})
	x.expect(svc.ContinuePending)
	// the host may recycle before Running is said, or just after
	select {
	case s := <-x.st:
		if s.State != svc.Running && s.State != svc.StopPending {
			t.Fatalf("after continue: service status %d", s.State)
		}
	case r := <-x.ret:
		x.ret <- r
	case <-time.After(10 * time.Second):
		t.Fatal("after continue: nothing")
	}
	if specific, code := x.result(); !specific || code != exitRecycle {
		t.Fatalf("after continue: (%v, %d), want (true, %d)", specific, code, exitRecycle)
	}
}

// Windows is told Paused only once the stop is written to disk, so a PC that loses power just after keeps it,
// and Running only once the file is deleted.
func TestServiceSavesTheChoiceBeforeItAnswers(t *testing.T) {
	x := startSvc(t, func(h *Host) { h.tickEvery = time.Hour })
	data := filepath.Join(filepath.Dir(x.conf), "data")
	x.pause()
	if stopped, since, err := readStopped(data, time.Now()); !stopped || since == 0 || err != nil {
		t.Fatalf("as Windows was told Paused: stopped %v since %d (%v)", stopped, since, err)
	}
	x.resume()
	if stopped, _, err := readStopped(data, time.Now()); stopped || err != nil {
		t.Fatalf("as Windows was told Running: stopped %v (%v)", stopped, err)
	}
	x.pause()
	x.stop()
	if stopped, _, _ := readStopped(data, time.Now()); !stopped {
		t.Fatal("a stop of the service deleted the person's stop")
	}
}

// A service that starts after the person stopped sharing tells Windows Running, then Paused
// at once, and Start sharing (Continue) works from there.
func TestServiceStartsStopped(t *testing.T) {
	dir := t.TempDir()
	data := filepath.Join(dir, "data")
	if err := os.Mkdir(data, 0o700); err != nil {
		t.Fatal(err)
	}
	if err := writeStopped(data, time.Now().Add(-time.Hour).Unix(), false); err != nil {
		t.Fatal(err)
	}
	x := startSvcIn(t, dir, nil, func(h *Host) { h.tickEvery = time.Hour })
	x.expect(svc.Running)
	x.expect(svc.PausePending)
	x.expect(svc.Paused)
	x.resume()
	if stopped, _, err := readStopped(data, time.Now()); stopped || err != nil {
		t.Fatalf("after Start sharing: stopped %v (%v)", stopped, err)
	}
	x.stop()
	if x.host.userPaused {
		t.Fatal("the host is still stopped after Continue")
	}
}

// The start argument "stopped" is the person's Stop sharing for a service that was not
// running: it starts stopped and stays so. Any other argument is ignored.
func TestServiceStartArgument(t *testing.T) {
	dir := t.TempDir()
	x := startSvcIn(t, dir, []string{startStoppedArg}, func(h *Host) { h.tickEvery = time.Hour })
	x.expect(svc.Running)
	x.expect(svc.PausePending)
	x.expect(svc.Paused)
	x.stop()
	if stopped, since, err := readStopped(filepath.Join(dir, "data"), time.Now()); !stopped || since == 0 || err != nil {
		t.Fatalf("after a start with %q: stopped %v since %d (%v)", startStoppedArg, stopped, since, err)
	}

	dir = t.TempDir()
	x = startSvcIn(t, dir, []string{"Stopped", "start", "-stopped", ""}, func(h *Host) { h.tickEvery = time.Hour })
	x.expect(svc.Running)
	x.send(svc.ChangeRequest{Cmd: svc.Interrogate, CurrentStatus: svc.Status{State: svc.Running, Accepts: accepted}})
	x.expect(svc.Running) // and no Paused before it
	x.stop()
	if x.host.userPaused {
		t.Fatal("another start argument stopped sharing")
	}
	if stopped, _, _ := readStopped(filepath.Join(dir, "data"), time.Now()); stopped {
		t.Fatal("another start argument left a stop behind")
	}
}

// Controls the service does not name change nothing: the user-defined ones (128 to 255) can
// be sent by every account that is signed in, so none of them may stop or start sharing.
func TestServiceIgnoresOtherControls(t *testing.T) {
	x := startSvc(t, func(h *Host) { h.tickEvery = time.Hour })
	data := filepath.Join(filepath.Dir(x.conf), "data")
	for _, c := range []svc.Cmd{128, 129, 200, 255, svc.NetBindAdd, svc.SessionChange, svc.PreShutdown} {
		x.send(svc.ChangeRequest{Cmd: c})
	}
	x.send(svc.ChangeRequest{Cmd: svc.Interrogate, CurrentStatus: svc.Status{State: svc.Running, Accepts: accepted}})
	x.expect(svc.Running) // the next thing Windows is told is the answer to Interrogate
	if stopped, _, _ := readStopped(data, time.Now()); stopped {
		t.Fatal("a control the service does not name stopped sharing")
	}
	x.pause()
	for _, c := range []svc.Cmd{128, 255} {
		x.send(svc.ChangeRequest{Cmd: c})
	}
	x.send(svc.ChangeRequest{Cmd: svc.Interrogate, CurrentStatus: svc.Status{State: svc.Paused, Accepts: accepted}})
	x.expect(svc.Paused)
	x.stop()
	if !x.host.userPaused {
		t.Fatal("a control the service does not name started sharing")
	}
	if stopped, _, _ := readStopped(data, time.Now()); !stopped {
		t.Fatal("a control the service does not name deleted the person's stop")
	}
}

// Windows is not told Paused while the stop is still being saved: here the save is held, and
// Paused comes only when it is let go.
func TestServiceAnswersOnlyOnceTheChoiceIsSaved(t *testing.T) {
	var hold atomic.Bool
	asked, release := make(chan struct{}, 1), make(chan struct{})
	lstat = func(p string) (fs.FileInfo, error) {
		if hold.Load() {
			asked <- struct{}{}
			<-release
		}
		return os.Lstat(p)
	}
	t.Cleanup(func() { lstat = os.Lstat })
	x := startSvc(t, func(h *Host) { h.tickEvery = time.Hour })
	hold.Store(true)
	x.send(svc.ChangeRequest{Cmd: svc.Pause})
	x.expect(svc.PausePending)
	<-asked // the controller is saving
	select {
	case s := <-x.st:
		t.Fatalf("Windows was told %d while the stop was being saved", s.State)
	case <-time.After(300 * time.Millisecond):
	}
	hold.Store(false)
	close(release)
	x.expect(svc.Paused)
	x.stop()
}

// A pause that comes as the host is ending by itself (a recycle) is kept: the controller never takes it,
// so the service loop writes it down, and the next process starts stopped.
func TestServiceKeepsAPauseThatComesAsTheHostEnds(t *testing.T) {
	dir := t.TempDir()
	x, end := endingSvc(t, dir) // stands for the wait, of up to 10 s, for the run to end
	x.send(svc.ChangeRequest{Cmd: svc.Pause})
	x.expect(svc.PausePending)
	end()
	if specific, code := x.result(); !specific || code != exitRecycle {
		t.Fatalf("the service returned (%v, %d), want (true, %d)", specific, code, exitRecycle)
	}
	if stopped, since, err := readStopped(filepath.Join(dir, "data"), time.Now()); !stopped || since == 0 || err != nil {
		t.Fatalf("after a pause that came as the host ended: stopped %v since %d (%v)", stopped, since, err)
	}
	logTo(t)
	h2, stop2 := newTestHost(t, dir) // the process the failure action starts
	defer stop2()
	if !h2.Stopped() || h2.desired() {
		t.Fatal("the next process shares against the stop")
	}
}

// The start argument is kept even when the host cannot start: the start Windows tries next
// has no argument, and must still find the stop.
func TestServiceKeepsTheStartArgumentWhenTheHostCannotStart(t *testing.T) {
	dir := t.TempDir()
	s := &service{path: filepath.Join(dir, "snowflake.conf"),
		newHost: func(string) (*Host, error) { return nil, errors.New("the totals could not be read") }}
	st := make(chan svc.Status, 4)
	if specific, code := s.Execute([]string{"SgcSnowflakeUnitTest", startStoppedArg}, make(chan svc.ChangeRequest),
		st); !specific || code != 1 {
		t.Fatalf("a host that cannot start returned (%v, %d), want (true, 1)", specific, code)
	}
	if stopped, since, err := readStopped(filepath.Join(dir, "data"), time.Now()); !stopped || since == 0 || err != nil {
		t.Fatalf("after a start with %q that failed: stopped %v since %d (%v)", startStoppedArg, stopped, since, err)
	}
	// without the argument a failed start leaves nothing behind
	dir = t.TempDir()
	s.path = filepath.Join(dir, "snowflake.conf")
	s.Execute([]string{"SgcSnowflakeUnitTest"}, make(chan svc.ChangeRequest), st)
	if _, err := os.Stat(filepath.Join(dir, "data")); !os.IsNotExist(err) {
		t.Fatalf("a failed start without the argument made the data folder: %v", err)
	}
}

// Controls nobody read before the host ended are taken in their order, and a stop among
// them makes the ending a clean stop.
func TestDrainControls(t *testing.T) {
	req := make(chan svc.ChangeRequest, 8)
	var kept []string
	keep := func(cmd string) { kept = append(kept, cmd) }
	const quiet = 20 * time.Millisecond
	if drainControls(req, keep, quiet) || len(kept) != 0 {
		t.Fatalf("nothing waiting: %v", kept)
	}
	for _, c := range []svc.Cmd{svc.Continue, svc.Interrogate, svc.Pause, 200, svc.ParamChange} {
		req <- svc.ChangeRequest{Cmd: c}
	}
	if drainControls(req, keep, quiet) || len(kept) != 2 || kept[0] != "continue" || kept[1] != "pause" {
		t.Fatalf("continue then pause: %v", kept)
	}
	kept = nil
	for _, c := range []svc.Cmd{svc.Pause, svc.Stop} {
		req <- svc.ChangeRequest{Cmd: c}
	}
	if !drainControls(req, keep, quiet) || len(kept) != 1 || kept[0] != "pause" {
		t.Fatalf("pause then stop: %v", kept)
	}
	req <- svc.ChangeRequest{Cmd: svc.Shutdown}
	if !drainControls(req, keep, quiet) {
		t.Fatal("a shutdown is not a stop")
	}
}

// endingSvc is a service whose host is ending by itself and waits, with Windows not yet told:
// end lets it go on. A control sent before that is one the controller never takes.
func endingSvc(t *testing.T, dir string) (x *svcHarness, end func()) {
	t.Helper()
	ending, release := make(chan struct{}), make(chan struct{})
	var once sync.Once
	x = startSvcIn(t, dir, nil, func(h *Host) {
		h.tickEvery = 20 * time.Millisecond
		for i := 0; i < maxHTTPErrors; i++ {
			h.status.httpError()
		}
		realNow := h.now
		h.now = func() time.Time {
			if h.quit { // on the controller's goroutine only
				once.Do(func() { close(ending) })
				<-release
			}
			return realNow()
		}
	})
	x.expect(svc.Running)
	<-ending
	return x, func() { close(release) }
}

// A control that Windows let through just before it was told that no more are taken is still read:
// a pause is kept for the next process, and a stop is a clean stop.
func TestServiceTakesAControlOnItsWayAsItEnds(t *testing.T) {
	for _, c := range []struct {
		cmd      svc.Cmd
		specific bool
		code     uint32
	}{{svc.Pause, true, exitRecycle}, {svc.Stop, false, 0}} {
		dir := t.TempDir()
		x, end := endingSvc(t, dir)
		end()
		s := <-x.st
		if s.State != svc.StopPending || s.Accepts != 0 {
			t.Fatalf("the host ended: Windows was told state %d, accepts %d, want StopPending and none", s.State, s.Accepts)
		}
		x.send(svc.ChangeRequest{Cmd: c.cmd})
		if specific, code := x.result(); specific != c.specific || code != c.code {
			t.Fatalf("control %d: the service returned (%v, %d), want (%v, %d)", c.cmd, specific, code, c.specific, c.code)
		}
		stopped, _, err := readStopped(filepath.Join(dir, "data"), time.Now())
		if stopped != (c.cmd == svc.Pause) || err != nil {
			t.Fatalf("control %d: stopped %v (%v)", c.cmd, stopped, err)
		}
	}
}

// Reloads sent while the host ends by itself fill the queue nobody reads any more: the service
// still ends, and a stop after them is still a clean one.
func TestServiceEndsHoweverManyReloadsCome(t *testing.T) {
	for _, stop := range []bool{false, true} {
		x, end := endingSvc(t, t.TempDir())
		reload := svc.ChangeRequest{Cmd: svc.ParamChange, CurrentStatus: svc.Status{State: svc.Running, Accepts: accepted}}
		for range cap(x.host.ctl) {
			x.send(reload)
			x.expect(svc.Running)
		}
		last, want := reload, uint32(exitRecycle)
		if stop {
			last, want = svc.ChangeRequest{Cmd: svc.Stop}, 0
		}
		x.send(last) // finds no place in the queue
		end()
		x.expect(svc.StopPending)
		if _, code := x.result(); code != want {
			t.Fatalf("stop %v: the service returned %d, want %d", stop, code, want)
		}
	}
}

// noStopFile has every try to make the file of the stop refused, as a full or a locked disk may.
func noStopFile(t *testing.T) {
	openStopped = func(p string, _ int, _ fs.FileMode) (*os.File, error) {
		return nil, &fs.PathError{Op: "open", Path: p, Err: fs.ErrPermission}
	}
	t.Cleanup(func() { openStopped = os.OpenFile })
}

// A stop that comes as the host ends by itself and cannot be written down ends the service cleanly, as Windows would
// follow a failure with a process that shares against it. A continue after it is the last word.
func TestServiceStaysStoppedWhenTheStopCannotBeKept(t *testing.T) {
	noStopFile(t)
	for _, again := range []bool{false, true} {
		x, end := endingSvc(t, t.TempDir())
		x.send(svc.ChangeRequest{Cmd: svc.Pause})
		x.expect(svc.PausePending)
		end()
		x.expect(svc.StopPending)
		wantSpecific, wantCode := false, uint32(0)
		if again {
			x.send(svc.ChangeRequest{Cmd: svc.Continue})
			wantSpecific, wantCode = true, exitRecycle
		}
		if specific, code := x.result(); specific != wantSpecific || code != wantCode {
			t.Fatalf("continued %v: the service returned (%v, %d), want (%v, %d)", again, specific, code, wantSpecific, wantCode)
		}
	}
}

// The same for the stop it was started with, when the host cannot start either.
func TestServiceStaysStoppedWhenTheStartArgumentCannotBeKept(t *testing.T) {
	noStopFile(t)
	s := &service{path: filepath.Join(t.TempDir(), "snowflake.conf"),
		newHost: func(string) (*Host, error) { return nil, errors.New("the totals could not be read") }}
	st := make(chan svc.Status, 4)
	if specific, code := s.Execute([]string{"SgcSnowflakeUnitTest", startStoppedArg}, make(chan svc.ChangeRequest), st); specific ||
		code != 0 {
		t.Fatalf("a host that cannot start or keep its stop returned (%v, %d), want (false, 0)", specific, code)
	}
}

// A start that could not tell whether sharing was stopped tells Windows Paused; when it can
// tell, and there was no stop, Windows is told Running again.
func TestServiceTellsWindowsWhenADoubtIsOver(t *testing.T) {
	var calls atomic.Int32
	lstat = func(p string) (fs.FileInfo, error) {
		if calls.Add(1) == 1 {
			return nil, &fs.PathError{Op: "GetFileAttributesEx", Path: p, Err: fs.ErrPermission}
		}
		return os.Lstat(p)
	}
	t.Cleanup(func() { lstat = os.Lstat })
	x := startSvcIn(t, t.TempDir(), nil, func(h *Host) { h.tickEvery = 20 * time.Millisecond })
	x.expect(svc.Running)
	x.expect(svc.PausePending)
	x.expect(svc.Paused)
	x.expect(svc.ContinuePending)
	x.expect(svc.Running)
	x.stop()
	if x.host.userPaused || x.host.choiceUnread {
		t.Fatalf("after the doubt: stopped %v, unread %v", x.host.userPaused, x.host.choiceUnread)
	}
}
