// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// Handover tests what a person connected through Puddle Jumper's sharing program sees when that
// program is stopped and started again, as Update Snowflake does (sgc-labs/PuddleJumper#125).
// Everything is on this PC: a stand-in broker (the proxy's side as the soak's, and the client's
// side of the real protocol), STUN, the real Snowflake bridge code (server/lib, v2.15.4) echoing
// everything back, the real Snowflake client code (client/lib, v2.15.4) sending a numbered stream,
// and the shipped sgc-snowflake.exe as the proxy, one copy or two.
package main

import (
	"bufio"
	"context"
	"encoding/binary"
	"errors"
	"flag"
	"fmt"
	"io"
	"log"
	"net"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"sort"
	"strings"
	"sync"
	"sync/atomic"
	"time"

	sfclient "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/client/lib"
	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/messages"
	sfserver "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/server/lib"
)

var loopbackIP = net.IPv4(127, 0, 0, 1)

// ---- STUN (as snowflake/host/internal/testnet) ----

const (
	stunCookie          = 0x2112A442
	stunBindingRequest  = 0x0001
	stunBindingResponse = 0x0101
	stunXorMapped       = 0x0020
)

func startStun() (string, error) {
	conn, err := net.ListenUDP("udp4", &net.UDPAddr{IP: loopbackIP})
	if err != nil {
		return "", err
	}
	go func() {
		buf := make([]byte, 1500)
		for {
			n, from, err := conn.ReadFromUDP(buf)
			if errors.Is(err, net.ErrClosed) {
				return
			}
			if err != nil {
				continue
			}
			req := buf[:n]
			ip := from.IP.To4()
			if len(req) < 20 || ip == nil || binary.BigEndian.Uint16(req) != stunBindingRequest || binary.BigEndian.Uint32(req[4:]) != stunCookie {
				continue
			}
			a := make([]byte, 32)
			binary.BigEndian.PutUint16(a, stunBindingResponse)
			binary.BigEndian.PutUint16(a[2:], 12)
			copy(a[4:20], req[4:20])
			binary.BigEndian.PutUint16(a[20:], stunXorMapped)
			binary.BigEndian.PutUint16(a[22:], 8)
			a[25] = 1
			binary.BigEndian.PutUint16(a[26:], uint16(from.Port)^uint16(stunCookie>>16))
			binary.BigEndian.PutUint32(a[28:], binary.BigEndian.Uint32(ip)^stunCookie)
			conn.WriteToUDP(a, from)
		}
	}()
	return fmt.Sprintf("stun:127.0.0.1:%d", conn.LocalAddr().(*net.UDPAddr).Port), nil
}

// ---- the broker ----

type offer struct {
	sdp    string
	answer chan string
}

type broker struct {
	offers  chan *offer
	mu      sync.Mutex
	pending map[string]*offer
	matched atomic.Int64
	url     string
}

func startBroker() (*broker, error) {
	b := &broker{offers: make(chan *offer), pending: map[string]*offer{}}
	mux := http.NewServeMux()
	mux.HandleFunc("/proxy", b.poll)
	mux.HandleFunc("/answer", b.answerHandler)
	mux.HandleFunc("/client", b.client)
	mux.HandleFunc("/probe", func(w http.ResponseWriter, r *http.Request) { http.Error(w, "no NAT probe", http.StatusServiceUnavailable) })
	ln, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		return nil, err
	}
	go http.Serve(ln, mux)
	b.url = "http://" + ln.Addr().String() + "/"
	return b, nil
}

func (b *broker) poll(w http.ResponseWriter, r *http.Request) {
	body, _ := io.ReadAll(io.LimitReader(r.Body, 100000))
	req, err := messages.DecodeProxyPollRequest(body)
	if err != nil {
		http.Error(w, err.Error(), http.StatusBadRequest)
		return
	}
	resp := messages.ProxyPollResponse{Status: messages.ProxyClientNoMatch, NextPoll: 1000}
	select {
	case o := <-b.offers:
		b.mu.Lock()
		b.pending[req.Sid] = o
		b.mu.Unlock()
		b.matched.Add(1)
		resp = messages.ProxyPollResponse{Status: messages.ProxyClientMatch, Offer: o.sdp, NAT: "unknown", NextPoll: 1000}
	case <-time.After(5 * time.Second): // as the real broker, which holds a poll a while
	case <-r.Context().Done():
		return
	}
	data, _ := resp.Encode()
	w.Write(data)
}

func (b *broker) answerHandler(w http.ResponseWriter, r *http.Request) {
	body, _ := io.ReadAll(io.LimitReader(r.Body, 100000))
	req, err := messages.DecodeProxyAnswerRequest(body)
	if err != nil {
		http.Error(w, err.Error(), http.StatusBadRequest)
		return
	}
	b.mu.Lock()
	o := b.pending[req.Sid]
	delete(b.pending, req.Sid)
	b.mu.Unlock()
	if o != nil {
		o.answer <- req.Answer
	}
	data, _ := (&messages.ProxyAnswerResponse{Status: "success"}).Encode()
	w.Write(data)
}

func (b *broker) client(w http.ResponseWriter, r *http.Request) {
	body, _ := io.ReadAll(io.LimitReader(r.Body, 100000))
	req, err := messages.DecodeClientPollRequest(body)
	if err != nil {
		http.Error(w, err.Error(), http.StatusBadRequest)
		return
	}
	o := &offer{sdp: req.Offer, answer: make(chan string, 1)}
	reply := func(resp messages.ClientPollResponse) {
		data, _ := resp.EncodePollResponse()
		w.Write(data)
	}
	ctx, cancel := context.WithTimeout(r.Context(), 10*time.Second) // the real broker's ClientTimeout
	defer cancel()
	select {
	case b.offers <- o:
	case <-ctx.Done():
		reply(messages.ClientPollResponse{Error: "no snowflake proxies currently available"})
		return
	}
	select {
	case a := <-o.answer:
		reply(messages.ClientPollResponse{Answer: a})
	case <-ctx.Done():
		b.mu.Lock()
		for sid, p := range b.pending {
			if p == o {
				delete(b.pending, sid)
			}
		}
		b.mu.Unlock()
		reply(messages.ClientPollResponse{Error: "timed out waiting for answer!"})
	}
}

// ---- the bridge: the real server code, echoing ----

func startBridge() (string, error) {
	ln, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		return "", err
	}
	addr := ln.Addr().(*net.TCPAddr)
	ln.Close()
	l, err := sfserver.NewSnowflakeServer(nil).Listen(addr, 1)
	if err != nil {
		return "", err
	}
	go func() {
		for {
			c, err := l.Accept()
			if err != nil {
				return
			}
			go func() { defer c.Close(); io.Copy(c, c) }()
		}
	}()
	return fmt.Sprintf("ws://127.0.0.1:%d/", addr.Port), nil
}

// ---- the proxy: the shipped program ----

type proxy struct {
	name, exe, dir, conf string
	cmd                  *exec.Cmd
	stdin                io.WriteCloser
	done                 chan struct{}
}

func freePort() int {
	ln, _ := net.Listen("tcp4", "127.0.0.1:0")
	defer ln.Close()
	return ln.Addr().(*net.TCPAddr).Port
}

func newProxy(name, exe, root, brokerURL, relay, stun string) (*proxy, error) {
	dir := filepath.Join(root, name)
	if err := os.MkdirAll(dir, 0o755); err != nil {
		return nil, err
	}
	conf := filepath.Join(dir, "snowflake.conf")
	text := fmt.Sprintf("Capacity=10\nMetricsPort=%d\nCapGB=0\nCapDay=1\nPauseOnBattery=0\nEnabled=1\nTestRun=1\nBroker=%s\nRelay=%s\nStun=%s\nNatProbe=http://127.0.0.1:9/probe\n",
		freePort(), brokerURL, relay, stun)
	if err := os.WriteFile(conf, []byte(text), 0o644); err != nil {
		return nil, err
	}
	return &proxy{name: name, exe: exe, dir: dir, conf: conf}, nil
}

func (p *proxy) start() error {
	cmd := exec.Command(p.exe, "-console", "-config", p.conf)
	cmd.Dir = p.dir
	out, _ := os.OpenFile(filepath.Join(p.dir, "console.txt"), os.O_CREATE|os.O_APPEND|os.O_WRONLY, 0o644)
	cmd.Stdout, cmd.Stderr = out, out
	in, err := cmd.StdinPipe()
	if err != nil {
		return err
	}
	if err := cmd.Start(); err != nil {
		return err
	}
	p.cmd, p.stdin, p.done = cmd, in, make(chan struct{})
	go func() {
		cmd.Wait()
		if err := out.Close(); err != nil {
			fmt.Fprintln(os.Stderr, "log not closed:", err)
		}
		close(p.done)
	}()
	return nil
}

// stop asks the program to stop, as the service manager's stop does, and says how long it took.
func (p *proxy) stop() (time.Duration, error) {
	t := time.Now()
	io.WriteString(p.stdin, "stop\n")
	select {
	case <-p.done:
		return time.Since(t), nil
	case <-time.After(40 * time.Second):
		p.cmd.Process.Kill()
		<-p.done
		return time.Since(t), errors.New("did not stop within 40 s; killed")
	}
}

// ---- the person: the real client code ----

type person struct {
	conn     net.Conn
	sent     atomic.Uint64
	mu       sync.Mutex
	next     uint64    // the next number expected back
	last     time.Time // when the last one came back
	gaps     []gap
	broken   error
	disorder int
}

type gap struct {
	from, to time.Time
}

const record = 16
const every = 50 * time.Millisecond

func (p *person) run(ctx context.Context) {
	go func() {
		buf := make([]byte, record)
		var n uint64
		for ctx.Err() == nil {
			binary.BigEndian.PutUint64(buf, n)
			binary.BigEndian.PutUint64(buf[8:], uint64(time.Now().UnixNano()))
			if _, err := p.conn.Write(buf); err != nil {
				p.mu.Lock()
				if p.broken == nil {
					p.broken = fmt.Errorf("write: %w", err)
				}
				p.mu.Unlock()
				return
			}
			n++
			p.sent.Store(n)
			time.Sleep(every)
		}
	}()
	go func() {
		buf := make([]byte, record)
		for {
			if _, err := io.ReadFull(p.conn, buf); err != nil {
				p.mu.Lock()
				if p.broken == nil && ctx.Err() == nil {
					p.broken = fmt.Errorf("read: %w", err)
				}
				p.mu.Unlock()
				return
			}
			now := time.Now()
			got := binary.BigEndian.Uint64(buf)
			p.mu.Lock()
			if got != p.next {
				p.disorder++
			}
			p.next = got + 1
			if !p.last.IsZero() && now.Sub(p.last) > 500*time.Millisecond {
				p.gaps = append(p.gaps, gap{p.last, now})
			}
			p.last = now
			p.mu.Unlock()
		}
	}()
}

func (p *person) state() (last time.Time, next uint64, gaps []gap, broken error, disorder int) {
	p.mu.Lock()
	defer p.mu.Unlock()
	return p.last, p.next, append([]gap(nil), p.gaps...), p.broken, p.disorder
}

// waitFlowing waits until numbers come back again after since, and says when.
func (p *person) waitFlowing(since time.Time, limit time.Duration) (time.Time, bool) {
	end := time.Now().Add(limit)
	for time.Now().Before(end) {
		last, _, _, broken, _ := p.state()
		if broken != nil {
			return time.Time{}, false
		}
		if last.After(since) {
			return last, true
		}
		time.Sleep(20 * time.Millisecond)
	}
	return time.Time{}, false
}

// ---- the runs ----

type result struct {
	scenario   string
	stopTook   time.Duration
	restartIn  time.Duration
	carriedOn  bool
	stall      time.Duration // the longest time nothing came back
	lost       bool          // a number missing or out of order: the session's order broken
	note       string
}

func main() {
	exe := flag.String("exe", "", "the shipped sgc-snowflake.exe")
	out := flag.String("out", "", "a new folder for the results")
	runs := flag.Int("runs", 3, "runs of each scenario")
	only := flag.String("only", "", "run only the cases whose name holds this")
	flag.Parse()
	if *exe == "" || *out == "" {
		log.Fatal("give -exe and -out")
	}
	// each copy of the program runs in a folder of its own, so relative paths would not be found
	for _, p := range []*string{exe, out} {
		if abs, err := filepath.Abs(*p); err == nil {
			*p = abs
		}
	}
	if err := os.MkdirAll(*out, 0o755); err != nil {
		log.Fatal(err)
	}
	lf, _ := os.Create(filepath.Join(*out, "client-and-harness.log"))
	log.SetOutput(lf)
	log.SetFlags(log.LstdFlags | log.Lmicroseconds)
	say := func(format string, a ...any) {
		s := fmt.Sprintf(format, a...)
		fmt.Println(time.Now().Format("15:04:05.000"), s)
		log.Println("HARNESS:", s)
	}

	stun, err := startStun()
	if err != nil {
		log.Fatal(err)
	}
	br, err := startBroker()
	if err != nil {
		log.Fatal(err)
	}
	relay, err := startBridge()
	if err != nil {
		say("bridge: %v", err)
		os.Exit(1)
	}
	say("broker %s, bridge %s, STUN %s", br.url, relay, stun)

	var results []result
	for i := 1; i <= *runs; i++ {
		for n, sc := range []struct {
			name    string
			restart time.Duration // -1: never; the other proxy carries on
			other   bool
			pause   bool // paused, as the Pause button does, not stopped
		}{
			{"this PC only, started again at once", 0, false, false},
			{"this PC only, started again after 10 s", 10 * time.Second, false, false},
			{"another volunteer there, this PC not back", -1, true, false},
			{"another volunteer there, this PC paused", -1, true, true},
		} {
			if !strings.Contains(sc.name, *only) {
				continue
			}
			r := one(say, *exe, filepath.Join(*out, fmt.Sprintf("run%d-case%d", i, n)), br, relay, stun, sc.name, sc.restart, sc.other, sc.pause)
			results = append(results, r)
			say("RESULT %-45s carried on %-5v stall %6.1f s  stop took %4.1f s  order kept %v  %s", r.scenario, r.carriedOn, r.stall.Seconds(), r.stopTook.Seconds(), !r.lost, r.note)
		}
	}
	sort.SliceStable(results, func(a, b int) bool { return results[a].scenario < results[b].scenario })
	f, _ := os.Create(filepath.Join(*out, "results.tsv"))
	w := bufio.NewWriter(f)
	fmt.Fprintln(w, "scenario\tcarried_on\tstall_s\tstop_s\torder_kept\tnote")
	for _, r := range results {
		fmt.Fprintf(w, "%s\t%v\t%.1f\t%.1f\t%v\t%s\n", r.scenario, r.carriedOn, r.stall.Seconds(), r.stopTook.Seconds(), !r.lost, r.note)
	}
	w.Flush()
	f.Close()
}

func one(say func(string, ...any), exe, dir string, br *broker, relay, stun, name string, restart time.Duration, other, pause bool) (r result) {
	r.scenario = name
	r.restartIn = restart
	a, err := newProxy("this-pc", exe, dir, br.url, relay, stun)
	if err != nil {
		r.note = err.Error()
		return
	}
	if err := a.start(); err != nil {
		r.note = err.Error()
		return
	}
	defer func() {
		select {
		case <-a.done:
		default:
			a.stop()
		}
	}()
	time.Sleep(3 * time.Second) // its first poll

	t, err := sfclient.NewSnowflakeClient(sfclient.ClientConfig{BrokerURL: br.url, ICEAddresses: []string{stun}, KeepLocalAddresses: true, Max: 1})
	if err != nil {
		r.note = "client: " + err.Error()
		return
	}
	dialed := make(chan net.Conn, 1)
	go func() {
		c, err := t.Dial()
		if err != nil {
			log.Println("HARNESS: dial:", err)
			dialed <- nil
			return
		}
		dialed <- c
	}()
	var c net.Conn
	select {
	case c = <-dialed:
	case <-time.After(90 * time.Second):
	}
	if c == nil {
		r.note = "the person never connected"
		return
	}
	defer c.Close()
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()
	p := &person{conn: c}
	p.run(ctx)
	if _, ok := p.waitFlowing(time.Time{}, 60*time.Second); !ok {
		r.note = "nothing came back before the stop"
		return
	}
	time.Sleep(8 * time.Second) // flowing for a while

	var b *proxy
	if other {
		if b, err = newProxy("other-volunteer", exe, dir, br.url, relay, stun); err == nil {
			err = b.start()
		}
		if err != nil {
			r.note = "other: " + err.Error()
			return
		}
		defer func() {
			select {
			case <-b.done:
			default:
				b.stop()
			}
		}()
		time.Sleep(3 * time.Second)
	}

	before, _, gapsBefore, _, disorderBefore := p.state()
	say("%s: stopping this PC's program (numbers flowing, last back %s ago)", name, time.Since(before).Round(time.Millisecond))
	stopAt := time.Now()
	if pause {
		_, err = io.WriteString(a.stdin, "pause\n") // the program stays up; its proxy stops
	} else {
		r.stopTook, err = a.stop()
	}
	if err != nil {
		r.note = err.Error()
	}
	if restart >= 0 {
		time.Sleep(restart)
		if err := a.start(); err != nil {
			r.note = "restart: " + err.Error()
			return
		}
		say("%s: started again %.1f s after the stop", name, time.Since(stopAt).Seconds())
	}
	back, ok := p.waitFlowing(stopAt, 180*time.Second)
	_, _, _, broken, _ := p.state()
	if !ok {
		r.note = strings.TrimSpace(r.note + fmt.Sprintf(" nothing came back within 180 s of the stop; broken: %v", broken))
		return
	}
	time.Sleep(5 * time.Second) // and keeps flowing
	_, _, gaps, broken, disorder := p.state()
	r.carriedOn = broken == nil
	for _, g := range gaps[len(gapsBefore):] {
		if d := g.to.Sub(g.from); d > r.stall {
			r.stall = d
		}
	}
	r.lost = disorder != disorderBefore
	say("%s: numbers came back %.1f s after the stop", name, back.Sub(stopAt).Seconds())
	if broken != nil {
		r.note = strings.TrimSpace(r.note + " broken: " + broken.Error())
	}
	return
}
