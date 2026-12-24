// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"errors"
	"fmt"
	"io"
	"os/exec"
	"sync"
	"syscall"
	"time"

	"golang.org/x/sys/windows"
)

// program is the running sgc-snowflake.exe, which is started again when it ends without being
// asked to, after the delays the service's failure actions give (restartDelay).
type program struct {
	exe, conf, dir string
	events         *events

	mu       sync.Mutex
	cmd      *exec.Cmd
	stdin    io.WriteCloser
	handle   windows.Handle
	done     chan struct{}
	stopping bool

	starts, recycles, unexpected int
	failures                     int       // the service manager's count (restartDelay)
	lastFailure                  time.Time // and when it last counted one
}

const recycleCode = 3 // host.go, exitRecycle

func (p *program) start() error {
	p.mu.Lock()
	defer p.mu.Unlock()
	if p.stopping {
		return errors.New("the run is ending")
	}
	cmd := exec.Command(p.exe, "-console", "-config", p.conf)
	cmd.Dir = p.dir
	cmd.SysProcAttr = &syscall.SysProcAttr{CreationFlags: windows.DETACHED_PROCESS | windows.BELOW_NORMAL_PRIORITY_CLASS}
	in, err := cmd.StdinPipe()
	if err != nil {
		return err
	}
	// standard output and error go nowhere: the program's own log is in data
	if err := cmd.Start(); err != nil {
		return err
	}
	h, err := windows.OpenProcess(windows.PROCESS_QUERY_INFORMATION|windows.PROCESS_VM_READ, false, uint32(cmd.Process.Pid))
	if err != nil {
		cmd.Process.Kill()
		cmd.Wait()
		return fmt.Errorf("opening the program: %w", err)
	}
	p.cmd, p.stdin, p.handle, p.done = cmd, in, h, make(chan struct{})
	p.starts++
	p.events.add("program started, process %d (start %d)", cmd.Process.Pid, p.starts)
	go p.wait(cmd, h, p.done)
	return nil
}

func (p *program) wait(cmd *exec.Cmd, h windows.Handle, done chan struct{}) {
	cmd.Wait()
	code := cmd.ProcessState.ExitCode()
	p.mu.Lock()
	windows.CloseHandle(h)
	p.handle = 0
	stopping := p.stopping
	if !stopping {
		if code == recycleCode {
			p.recycles++
		} else {
			p.unexpected++
		}
	} else if code != 0 {
		p.unexpected++
	}
	p.mu.Unlock()
	p.events.add("program ended, process %d, code %d, asked to stop: %v", cmd.Process.Pid, code, stopping)
	close(done)
	if stopping {
		return
	}
	// started again after the service's failure actions' delay. Code 0 is no failure to the service manager, but it is
	// started again after a minute all the same, so the run goes on (it is not valid anyway); a failed start likewise.
	wait := time.Minute
	if code != 0 {
		wait = p.restartDelay(time.Now())
	}
	for ; ; wait = time.Minute {
		time.Sleep(wait)
		p.mu.Lock()
		stopping = p.stopping
		p.mu.Unlock()
		if stopping {
			return
		}
		err := p.start()
		if err == nil {
			return
		}
		p.events.add("program could not be started again: %v", err)
	}
}

// The service's failure actions (SnowflakeServiceCommands.FailureActions): restart after 1, 1, then 5 minutes; the count
// resets after a day without a failure. With failureflag 1 every exit code but 0 counts, the designed recycle (code 3) included.
var (
	restartDelays = []time.Duration{time.Minute, time.Minute, 5 * time.Minute}
	failuresReset = 24 * time.Hour
)

// restartDelay counts a failure at now and returns how long the service manager would wait
// before starting the program again.
func (p *program) restartDelay(now time.Time) time.Duration {
	p.mu.Lock()
	defer p.mu.Unlock()
	if now.Sub(p.lastFailure) > failuresReset {
		p.failures = 0
	}
	p.failures++
	p.lastFailure = now
	return restartDelays[min(p.failures, len(restartDelays))-1]
}

// stop asks the program to stop and reports whether it did.
func (p *program) stop() bool {
	p.mu.Lock()
	p.stopping = true
	done, in, cmd := p.done, p.stdin, p.cmd
	p.mu.Unlock()
	io.WriteString(in, "stop\n")
	select {
	case <-done:
		return true
	case <-time.After(40 * time.Second):
		cmd.Process.Kill()
		p.events.add("program did not stop within 40 s of being asked; ended")
		return false
	}
}

// read calls f with the program's handle and process ID, unless it is not running now.
func (p *program) read(f func(h windows.Handle, pid int)) {
	p.mu.Lock()
	defer p.mu.Unlock()
	if p.handle != 0 {
		f(p.handle, p.cmd.Process.Pid)
	}
}
