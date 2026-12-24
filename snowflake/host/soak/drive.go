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
	"math"
	"math/rand/v2"
	"net"
	"net/url"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"sync/atomic"
	"time"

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
var mixed = [12]string{phaseBusy, phaseBusy, phaseBusy, phaseBusy, phaseQuiet, phaseBusy, phaseBusy, phaseSilent, phaseBusy,
	phaseBusy, "flap", phaseBusy}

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
	d, err := newDriver(*folder)
	if err != nil {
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

	if err := d.startServers(); err != nil {
		return err
	}
	conf, port, err := d.writeConf()
	if err != nil {
		return err
	}
	if err := d.startProgram(conf); err != nil {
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
	d.startPeople(ctx, &people)
	tick := time.NewTicker(250 * time.Millisecond)
	defer tick.Stop()
	d.followProfile(rec, tick.C)
	rec.sample()
	cancel()
	people.Wait()
	stopped := d.prog.stop()
	return d.writeResult(proof, stopped, rec)
}

// newDriver reads what the run was asked to do from the folder's run.json.
func newDriver(folder string) (*driver, error) {
	data, err := os.ReadFile(filepath.Join(folder, "run.json"))
	if err != nil {
		return nil, err
	}
	d := &driver{dir: folder, changed: make(chan struct{})}
	if err := json.Unmarshal(data, &d.s); err != nil {
		return nil, err
	}
	return d, nil
}

func (d *driver) startServers() (err error) {
	if d.broker, err = testnet.NewBroker(); err != nil {
		return err
	}
	if d.relay, err = testnet.NewRelay(); err != nil {
		return err
	}
	d.stun, err = testnet.NewStun()
	return err
}

// startProgram begins the run's clock and its first phase, then starts the program under test.
func (d *driver) startProgram(conf string) error {
	d.start = time.Now()
	d.setPhase(phaseAt(d.s.Profile, d.s.Cycle, 0))
	programDir := filepath.Join(d.dir, "program")
	d.prog = &program{exe: filepath.Join(programDir, exeName), conf: conf, dir: programDir, events: d.events}
	return d.prog.start()
}

func (d *driver) startPeople(ctx context.Context, people *sync.WaitGroup) {
	// two more than the program takes, so that someone is always waiting
	for i := range d.s.People + 2 {
		people.Add(1)
		go func() {
			defer people.Done()
			d.person(ctx, rand.New(rand.NewPCG(d.s.Seed, uint64(i))))
		}()
	}
}

// followProfile sets the phase at each tick and records when it is due, until the time is up or a stop file is there.
func (d *driver) followProfile(rec *recorder, ticks <-chan time.Time) {
	next := d.start.Add(d.s.Every)
	for t := range ticks {
		since := time.Since(d.start)
		if since >= d.s.For {
			return
		}
		if _, err := os.Stat(filepath.Join(d.dir, "stop")); err == nil {
			d.events.add("asked to stop")
			return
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
}

// writeResult writes inside.json; stopped is whether the program ended when asked.
func (d *driver) writeResult(proof string, stopped bool, rec *recorder) error {
	d.prog.mu.Lock()
	res := insideResult{Contained: proof, Starts: d.prog.starts, Recycles: d.prog.recycles, Unexpected: d.prog.unexpected,
		StoppedWhenAsked: stopped, Connected: d.n.connected.Load(),
		GuardRefused: d.guard.Refused.Load(), GuardIgnored: d.guard.Ignored.Load(),
		GuardRefusedIPv4: d.guard.RefusedIPv4.Load(), GuardRefusedIPv6: d.guard.RefusedIPv6.Load(),
		GuardRefusedOwn: d.guard.RefusedOwn.Load(),
		Samples:         rec.samples, SamplesFailed: rec.failed, Ran: time.Since(d.start).Round(time.Second).String()}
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
	text += fmt.Sprintf("TestRun=1\nBroker=%s\nRelay=%s\nStun=%s\nNatProbe=http://127.0.0.1:9/probe\n", d.broker.URL(),
		d.relay.URL(), d.stun.URL())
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

// visit is one connection: 8 in 100 never connect, 22 in 100 vanish, the rest leave politely; 1 in 10 of those connected
// goes quiet after one message, which the program ends after 30 s. 1 in 3 comes over IPv6.
func (d *driver) visit(ctx context.Context, rng *rand.Rand) {
	ip, six := visitorAddress(rng)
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
	d.stay(ctx, rng, c, how < 30)
}

// visitorAddress is a documentation address (RFC 5737, RFC 3849), so that the country lookup and client_ip are used.
func visitorAddress(rng *rand.Rand) (ip string, six bool) {
	ip = fmt.Sprintf("198.51.100.%d", 1+rng.IntN(250))
	six = rng.IntN(3) == 0
	if six {
		ip = fmt.Sprintf("2001:db8::%x", 1+rng.IntN(250))
	}
	return ip, six
}

// stay is a connected person's time: sending until it is over, the network changes or the program ends the connection.
func (d *driver) stay(ctx context.Context, rng *rand.Rand, c *testnet.Client, vanishes bool) {
	idle := rng.IntN(10) == 0
	length := time.Duration(min(10+50*rng.ExpFloat64(), 300) * float64(time.Second))
	end := time.NewTimer(length)
	defer end.Stop()
	var sent int64
	first, since := true, time.Now()
	for {
		if first || !idle && c.Buffered() < 512<<10 {
			sent += sendSome(c, rng)
		}
		first = false
		phase, changed := d.now()
		switch {
		case ctx.Err() != nil || phase == phaseQuiet:
			d.countMute(c, sent, since)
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
			d.countMute(c, sent, since)
			if vanishes {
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

// sendSome sends about 2 KB, and now and then 200 KB at once; stay calls it every 0.8 s or so.
func sendSome(c *testnet.Client, rng *rand.Rand) (sent int64) {
	size := 50 + rng.IntN(4000)
	if rng.IntN(100) < 2 {
		size = 200 << 10
	}
	for left := size; left > 0; left -= 16 << 10 {
		if c.Send(make([]byte, min(left, 16<<10))) == nil {
			sent += int64(min(left, 16<<10))
		}
	}
	return sent
}

// countMute counts a connection with nothing back after 5 s: the relay path is broken.
func (d *driver) countMute(c *testnet.Client, sent int64, since time.Time) {
	if sent > 0 && c.Received.Load() == 0 && time.Since(since) > 5*time.Second {
		d.n.mute.Add(1)
	}
}
