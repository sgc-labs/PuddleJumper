// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"context"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"io"
	"math"
	"math/rand/v2"
	"net"
	"net/url"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"sync"
	"sync/atomic"
	"syscall"
	"time"

	"golang.org/x/sys/windows"

	"sgc-snowflake/internal/testnet"
)

// ---- what happens when ----

// The phases. "down" is a network that is gone: the broker and the relay refuse connections, the
// ones they had are cut, STUN does not answer, and everyone connected vanishes without a word.
const (
	phaseBusy   = "busy"   // people come, send and leave all the time
	phaseQuiet  = "quiet"  // the broker answers, and has nobody
	phaseSilent = "silent" // the broker takes every request and answers none
	phaseDown   = "down"
)

// mixed is one cycle of the mixed profile, in twelfths. The slot "flap" is down, up, down, up.
var mixed = [12]string{phaseBusy, phaseBusy, phaseBusy, phaseBusy, phaseQuiet, phaseBusy, phaseBusy, phaseSilent, phaseBusy, phaseBusy, "flap", phaseBusy}

func knownProfile(p string) bool {
	switch p {
	case "mixed", "flapping", phaseBusy, phaseQuiet, phaseSilent:
		return true
	}
	return false
}

// phaseAt is the phase at a time since the start.
func phaseAt(profile string, cycle, t time.Duration) string {
	in := t % cycle
	flap := func(in, length time.Duration) string {
		if (in*4/length)%2 == 0 {
			return phaseDown
		}
		return phaseBusy
	}
	switch profile {
	case "mixed":
		slot := in * 12 / cycle
		if p := mixed[slot]; p != "flap" {
			return p
		}
		return flap(in-slot*cycle/12, cycle/12)
	case "flapping":
		// the first twelfth is up, so that the program starts with a network
		if t < cycle/12 {
			return phaseBusy
		}
		return flap(in, cycle)
	case phaseQuiet, phaseSilent:
		if t < cycle/12 {
			return phaseQuiet
		}
	}
	return profile
}

// ---- the program under test ----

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
	// started again after the delay the service's failure actions give. An end with code 0 is
	// no failure to the service manager, which would leave the service stopped; it is started
	// again after a minute all the same, so that the run goes on (it is not valid anyway). A
	// start that fails is tried again each minute.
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

// The service's failure actions, as Puddle Jumper and Snowflake-Setup.ps1 set them
// (SnowflakeServiceCommands.FailureActions): restart after a minute, after a minute again, then
// after five minutes; the count of failures goes back to 0 after a day without one. With
// failureflag 1 the service manager counts every end with a code other than 0 as a failure, the
// designed recycle (code 3, service_windows.go) included.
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

// events writes what happened, with the time, to events.csv.
type events struct {
	mu sync.Mutex
	f  *os.File
}

func (e *events) add(format string, a ...any) {
	e.mu.Lock()
	defer e.mu.Unlock()
	fmt.Fprintf(e.f, "%s,\"%s\"\r\n", time.Now().UTC().Format(time.RFC3339), strings.ReplaceAll(fmt.Sprintf(format, a...), `"`, "'"))
}

// ---- the run ----

// counts are the people's totals since the start.
type counts struct {
	now                                                atomic.Int64 // connected now
	connected, connected6, noAnswer, notOpened, ghosts atomic.Int64 // connected6: those over IPv6, also in connected
	left, vanished, droppedByProxy, mute, offersFailed atomic.Int64
}

type driver struct {
	s      settings
	dir    string
	start  time.Time
	broker *testnet.Broker
	relay  *testnet.Relay
	stun   *testnet.Stun
	guard  testnet.Guard
	prog   *program
	events *events
	n      counts

	mu      sync.Mutex
	phase   string
	changed chan struct{} // closed, and replaced, at each change of phase
	taken   bool          // a server's port was taken at the last try
}

func (d *driver) now() (string, <-chan struct{}) {
	d.mu.Lock()
	defer d.mu.Unlock()
	return d.phase, d.changed
}

func (d *driver) setPhase(p string) {
	d.mu.Lock()
	if p == d.phase {
		d.mu.Unlock()
		return
	}
	d.phase = p
	close(d.changed)
	d.changed = make(chan struct{})
	d.mu.Unlock()
	d.events.add("phase %s", p)
	d.broker.Silent.Store(p == phaseSilent)
	d.stun.Silent.Store(p == phaseDown)
	if p == phaseDown {
		d.broker.Down()
		d.relay.Down()
	}
}

// raise brings the servers back; a port another program took meanwhile is tried again at each
// tick of the run's loop, every 250 ms.
func (d *driver) raise() {
	err := errors.Join(d.broker.Up(), d.relay.Up())
	switch {
	case err != nil && !d.taken:
		d.events.add("a server's port is taken, trying again each 250 ms: %v", err)
	case err == nil && d.taken:
		d.events.add("the servers are up again")
	}
	d.taken = err != nil
}

func inside(args []string) error {
	fs := flag.NewFlagSet("inside", flag.ExitOnError)
	folder := fs.String("folder", "", "")
	fs.Parse(args)
	// the program's temporary files stay in the run's folder (contain.go)
	if tmp := os.Getenv("SOAK_TEMP"); tmp != "" {
		os.Setenv("TEMP", tmp)
		os.Setenv("TMP", tmp)
	}
	proof, err := provedContained()
	if err != nil {
		return fmt.Errorf("the container: %w", err)
	}
	data, err := os.ReadFile(filepath.Join(*folder, "run.json"))
	if err != nil {
		return err
	}
	d := &driver{dir: *folder, changed: make(chan struct{})}
	if err := json.Unmarshal(data, &d.s); err != nil {
		return err
	}
	ev, err := os.Create(filepath.Join(d.dir, "events.csv"))
	if err != nil {
		return err
	}
	defer ev.Close()
	fmt.Fprint(ev, "utc,event\r\n")
	d.events = &events{f: ev}
	d.events.add("%s", proof)
	fmt.Println(proof)

	if d.broker, err = testnet.NewBroker(); err != nil {
		return err
	}
	if d.relay, err = testnet.NewRelay(); err != nil {
		return err
	}
	if d.stun, err = testnet.NewStun(); err != nil {
		return err
	}
	conf, port, err := d.writeConf()
	if err != nil {
		return err
	}
	d.start = time.Now()
	d.setPhase(phaseAt(d.s.Profile, d.s.Cycle, 0))
	programDir := filepath.Join(d.dir, "program")
	d.prog = &program{exe: filepath.Join(programDir, exeName), conf: conf, dir: programDir, events: d.events}
	if err := d.prog.start(); err != nil {
		return err
	}
	// the program keeps its key in the data folder beside its conf
	rec, err := newRecorder(d, filepath.Join(d.dir, "samples.csv"), port, filepath.Join(filepath.Dir(conf), "data", "status.key"))
	if err != nil {
		return err
	}
	defer rec.close()

	ctx, cancel := context.WithCancel(context.Background())
	var people sync.WaitGroup
	// two more than the program takes, so that someone is always waiting
	for i := range d.s.People + 2 {
		people.Add(1)
		go func() {
			defer people.Done()
			d.person(ctx, rand.New(rand.NewPCG(d.s.Seed, uint64(i))))
		}()
	}
	tick := time.NewTicker(250 * time.Millisecond)
	defer tick.Stop()
	next := d.start.Add(d.s.Every)
	for t := range tick.C {
		since := time.Since(d.start)
		if since >= d.s.For {
			break
		}
		if _, err := os.Stat(filepath.Join(d.dir, "stop")); err == nil {
			d.events.add("asked to stop")
			break
		}
		p := phaseAt(d.s.Profile, d.s.Cycle, since)
		d.setPhase(p)
		if p != phaseDown {
			d.raise()
		}
		if !t.Before(next) {
			rec.sample()
			for !next.After(time.Now()) {
				next = next.Add(d.s.Every)
			}
		}
	}
	rec.sample()
	cancel()
	people.Wait()
	ok := d.prog.stop()
	d.prog.mu.Lock()
	res := insideResult{Contained: proof, Starts: d.prog.starts, Recycles: d.prog.recycles, Unexpected: d.prog.unexpected,
		StoppedWhenAsked: ok, Connected: d.n.connected.Load(), GuardRefused: d.guard.Refused.Load(), GuardIgnored: d.guard.Ignored.Load(),
		GuardRefusedIPv4: d.guard.RefusedIPv4.Load(), GuardRefusedIPv6: d.guard.RefusedIPv6.Load(), GuardRefusedOwn: d.guard.RefusedOwn.Load(),
		Samples: rec.samples, SamplesFailed: rec.failed, Ran: time.Since(d.start).Round(time.Second).String()}
	d.prog.mu.Unlock()
	out, _ := json.MarshalIndent(res, "", "  ")
	return os.WriteFile(filepath.Join(d.dir, "inside.json"), append(out, '\n'), 0o644)
}

// insideResult is what inside.json holds.
type insideResult struct {
	Contained        string `json:"contained"`
	Ran              string `json:"ran"`
	Starts           int    `json:"programStarts"`
	Recycles         int    `json:"programRecycles"`
	Unexpected       int    `json:"programUnexpectedEnds"`
	StoppedWhenAsked bool   `json:"programStoppedWhenAsked"`
	Connected        int64  `json:"peopleConnected"`
	GuardRefused     int64  `json:"clientPacketsRefused"`
	GuardIgnored     int64  `json:"clientPacketsIgnored"`
	GuardRefusedIPv4 int64  `json:"clientPacketsRefusedIPv4"`
	GuardRefusedIPv6 int64  `json:"clientPacketsRefusedIPv6"`
	GuardRefusedOwn  int64  `json:"clientPacketsRefusedOwn"` // of both, to one of this PC's addresses
	Samples          int    `json:"samples"`
	SamplesFailed    int    `json:"samplesFailed"`
}

// writeConf writes the program's settings file: the shipped settings but for the test endpoints,
// which the program itself refuses unless every one is on this PC (config.go).
func (d *driver) writeConf() (conf string, port int, err error) {
	// below Windows' dynamic range, as the servers' ports, so that it is still free at a restart
	for range 50 {
		port = 20000 + rand.IntN(20000)
		if ln, err := net.Listen("tcp4", fmt.Sprintf("127.0.0.1:%d", port)); err == nil {
			ln.Close()
			break
		}
	}
	for _, u := range []string{d.broker.URL(), d.relay.URL()} {
		if p, err := url.Parse(u); err != nil || p.Hostname() != "127.0.0.1" {
			return "", 0, fmt.Errorf("%s is not on 127.0.0.1", u)
		}
	}
	text := fmt.Sprintf("Capacity=%d\nMetricsPort=%d\nCapGB=0\nCapDay=1\nPauseOnBattery=0\nEnabled=1\n", d.s.People, port)
	if d.s.GeoIP {
		text += "GeoIP=geoip\nGeoIPv6=geoip6\n"
	}
	text += fmt.Sprintf("TestRun=1\nBroker=%s\nRelay=%s\nStun=%s\nNatProbe=http://127.0.0.1:9/probe\n", d.broker.URL(), d.relay.URL(), d.stun.URL())
	conf = filepath.Join(d.dir, "program", "snowflake.conf")
	return conf, port, os.WriteFile(conf, []byte(text), 0o644)
}

// ---- people ----

// person is one person after another, for as long as the run lasts.
func (d *driver) person(ctx context.Context, rng *rand.Rand) {
	for ctx.Err() == nil {
		phase, changed := d.now()
		if phase == phaseQuiet || phase == phaseDown {
			select {
			case <-changed:
			case <-ctx.Done():
			}
			continue
		}
		if sleep(ctx, time.Duration(rng.IntN(3000))*time.Millisecond) {
			d.visit(ctx, rng)
		}
	}
}

func sleep(ctx context.Context, t time.Duration) bool {
	select {
	case <-ctx.Done():
		return false
	case <-time.After(t):
		return true
	}
}

// visit is one connection: 8 in 100 ask and then never connect, 22 in 100 vanish without a word
// and the rest leave politely; 1 in 10 of those connected sends nothing after the first message,
// which the program ends after 30 s. 1 in 3 comes over IPv6.
func (d *driver) visit(ctx context.Context, rng *rand.Rand) {
	// a documentation address (RFC 5737, RFC 3849), so that the country lookup and client_ip are used
	ip := fmt.Sprintf("198.51.100.%d", 1+rng.IntN(250))
	six := rng.IntN(3) == 0
	if six {
		ip = fmt.Sprintf("2001:db8::%x", 1+rng.IntN(250))
	}
	c, offer, err := testnet.NewClient(&d.guard, ip)
	if err != nil {
		d.n.offersFailed.Add(1)
		sleep(ctx, time.Second)
		return
	}
	defer c.Close()
	wait, cancel := context.WithTimeout(ctx, 45*time.Second)
	defer cancel()
	answer, err := d.broker.Offer(wait, offer)
	if err != nil {
		d.n.noAnswer.Add(1)
		return
	}
	how := rng.IntN(100)
	if how < 8 {
		d.n.ghosts.Add(1)
		return
	}
	open, cancelOpen := context.WithTimeout(ctx, 20*time.Second)
	defer cancelOpen()
	if err := c.Accept(open, answer); err != nil {
		d.n.notOpened.Add(1)
		return
	}
	d.n.connected.Add(1)
	if six {
		d.n.connected6.Add(1)
	}
	d.n.now.Add(1)
	defer d.n.now.Add(-1)

	idle := rng.IntN(10) == 0
	stay := time.Duration(min(10+50*rng.ExpFloat64(), 300) * float64(time.Second))
	end := time.NewTimer(stay)
	defer end.Stop()
	var sent int64
	first, since := true, time.Now()
	for {
		// about 2 KB every 0.8 s, and now and then 200 KB at once
		if first || !idle && c.Buffered() < 512<<10 {
			size := 50 + rng.IntN(4000)
			if rng.IntN(100) < 2 {
				size = 200 << 10
			}
			for left := size; left > 0; left -= 16 << 10 {
				if c.Send(make([]byte, min(left, 16<<10))) == nil {
					sent += int64(min(left, 16<<10))
				}
			}
		}
		first = false
		phase, changed := d.now()
		leave := func() {
			// nothing back after 5 s: the relay path is broken
			if sent > 0 && c.Received.Load() == 0 && time.Since(since) > 5*time.Second {
				d.n.mute.Add(1)
			}
		}
		switch {
		case ctx.Err() != nil || phase == phaseQuiet:
			leave()
			d.n.left.Add(1)
			return
		case phase == phaseDown:
			d.n.vanished.Add(1)
			c.Vanish()
			return
		}
		select {
		case <-ctx.Done():
		case <-changed:
		case <-c.Closed():
			d.n.droppedByProxy.Add(1)
			return
		case <-end.C:
			leave()
			if how < 30 {
				d.n.vanished.Add(1)
				c.Vanish()
			} else {
				d.n.left.Add(1)
			}
			return
		case <-time.After(time.Duration((0.2 + 1.2*math.Abs(rng.Float64())) * float64(time.Second))):
		}
	}
}
