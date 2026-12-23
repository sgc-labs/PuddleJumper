// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// Package testnet is the network the Snowflake host is tested on: a broker, a relay and a STUN
// server on 127.0.0.1 (STUN on [::1] too), and a WebRTC client (client.go) that talks to nothing
// else. The [verify]
// measurements (verify_test.go) and the soak harness (soak) share it. It is never part of
// sgc-snowflake.exe: only tests and the soak program import it.
package testnet

import (
	"context"
	"encoding/binary"
	"errors"
	"fmt"
	"io"
	"log"
	"math/rand/v2"
	"net"
	"net/http"
	"sync"
	"sync/atomic"
	"time"

	"github.com/gorilla/websocket"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/messages"
)

// loopbackIP and loopbackIP6 are the only addresses anything here listens on.
var (
	loopbackIP  = net.IPv4(127, 0, 0, 1)
	loopbackIP6 = net.IPv6loopback
)

// server is an HTTP server on 127.0.0.1 that can go down, taking its open connections with it,
// and come back on the same port, as a network that comes and goes.
type server struct {
	handler http.Handler
	port    int

	mu  sync.Mutex
	srv *http.Server
}

// start listens on a random port below Windows' usual dynamic range, so that no other program's
// outgoing connection takes the port while the server is down.
func (s *server) start() error {
	var err error
	for range 50 {
		s.port = 20000 + rand.IntN(20000)
		if err = s.Up(); err == nil {
			return nil
		}
	}
	return err
}

// Up starts the server on its port. It does nothing when the server is already up.
func (s *server) Up() error {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.srv != nil {
		return nil
	}
	ln, err := net.ListenTCP("tcp4", &net.TCPAddr{IP: loopbackIP, Port: s.port})
	if err != nil {
		return err
	}
	srv := &http.Server{Handler: s.handler, ReadHeaderTimeout: 10 * time.Second, ErrorLog: log.New(io.Discard, "", 0)}
	s.srv = srv
	go srv.Serve(ln)
	return nil
}

// Down closes the port and every connection on it. Connections that were upgraded (the relay's
// WebSockets) are the owner's to close.
func (s *server) Down() {
	s.mu.Lock()
	defer s.mu.Unlock()
	if s.srv != nil {
		s.srv.Close()
		s.srv = nil
	}
}

func (s *server) addr() string { return fmt.Sprintf("127.0.0.1:%d", s.port) }

// ---- the broker (and the NAT probe) ----

// ErrNoAnswer is returned by Offer when the proxy did not answer in time.
var ErrNoAnswer = errors.New("no answer from the proxy through the broker")

type offer struct {
	sdp    string
	answer chan string
}

// Broker is a stand-in for the Tor Project's broker. It hands each polling proxy one waiting
// offer, or none, and gives the proxy's answer to whoever made that offer.
type Broker struct {
	server
	offers chan *offer

	mu      sync.Mutex
	pending map[string]*offer // by the proxy's session ID, from the poll to the answer

	Polls    atomic.Int64 // polls received
	Answered atomic.Int64 // answers received

	PollStatus atomic.Int64 // when not 0, every poll is answered with this HTTP status
	Silent     atomic.Bool  // when set, nothing is answered: each request waits until the proxy gives up
}

// NewBroker starts a broker.
func NewBroker() (*Broker, error) {
	b := &Broker{offers: make(chan *offer), pending: map[string]*offer{}}
	mux := http.NewServeMux()
	mux.HandleFunc("/proxy", b.poll)
	mux.HandleFunc("/answer", b.answer)
	mux.HandleFunc("/probe", func(w http.ResponseWriter, r *http.Request) {
		http.Error(w, "no NAT probe in this test", http.StatusServiceUnavailable)
	})
	b.handler = mux
	return b, b.start()
}

// URL is the broker's address, with a trailing slash.
func (b *Broker) URL() string { return "http://" + b.addr() + "/" }

// stall waits while the broker is silent, and reports whether the request was given up.
func (b *Broker) stall(r *http.Request) bool {
	for b.Silent.Load() {
		select {
		case <-r.Context().Done():
			return true
		case <-time.After(100 * time.Millisecond):
		}
	}
	return false
}

func (b *Broker) poll(w http.ResponseWriter, r *http.Request) {
	body, _ := io.ReadAll(io.LimitReader(r.Body, 100000))
	req, err := messages.DecodeProxyPollRequest(body)
	if err != nil {
		http.Error(w, err.Error(), http.StatusBadRequest)
		return
	}
	b.Polls.Add(1)
	if b.stall(r) {
		return
	}
	if s := b.PollStatus.Load(); s != 0 {
		http.Error(w, "busy", int(s))
		return
	}
	resp := messages.ProxyPollResponse{Status: messages.ProxyClientNoMatch, NextPoll: 1000}
	select {
	case o := <-b.offers:
		b.mu.Lock()
		b.pending[req.Sid] = o
		b.mu.Unlock()
		resp = messages.ProxyPollResponse{Status: messages.ProxyClientMatch, Offer: o.sdp, NAT: "unknown", NextPoll: 1000}
	default:
	}
	data, _ := resp.Encode()
	w.Write(data)
}

func (b *Broker) answer(w http.ResponseWriter, r *http.Request) {
	body, _ := io.ReadAll(io.LimitReader(r.Body, 100000))
	req, err := messages.DecodeProxyAnswerRequest(body)
	if err != nil {
		http.Error(w, err.Error(), http.StatusBadRequest)
		return
	}
	if b.stall(r) {
		return
	}
	b.Answered.Add(1)
	b.mu.Lock()
	o := b.pending[req.Sid]
	delete(b.pending, req.Sid)
	b.mu.Unlock()
	if o != nil {
		o.answer <- req.Answer // holds one, and is sent one
	}
	data, _ := (&messages.ProxyAnswerResponse{Status: "success"}).Encode()
	w.Write(data)
}

// Offer waits for a proxy to poll, gives it sdp and returns its answer.
func (b *Broker) Offer(ctx context.Context, sdp string) (string, error) {
	o := &offer{sdp: sdp, answer: make(chan string, 1)}
	select {
	case b.offers <- o:
	case <-ctx.Done():
		return "", ErrNoAnswer
	}
	defer b.forget(o)
	select {
	case a := <-o.answer:
		return a, nil
	case <-ctx.Done():
		return "", ErrNoAnswer
	}
}

// forget drops an offer whose answer never came.
func (b *Broker) forget(o *offer) {
	b.mu.Lock()
	defer b.mu.Unlock()
	for sid, p := range b.pending {
		if p == o {
			delete(b.pending, sid)
		}
	}
}

// ---- the relay ----

// Relay is a stand-in for the Tor Project's Snowflake server: a WebSocket server that sends
// everything back.
type Relay struct {
	server

	mu   sync.Mutex
	open map[*websocket.Conn]struct{}

	Conns atomic.Int64 // WebSocket connections accepted (bridge checks and clients)
	Bytes atomic.Int64 // bytes received
}

// NewRelay starts a relay.
func NewRelay() (*Relay, error) {
	r := &Relay{open: map[*websocket.Conn]struct{}{}}
	up := websocket.Upgrader{CheckOrigin: func(*http.Request) bool { return true }}
	r.handler = http.HandlerFunc(func(w http.ResponseWriter, req *http.Request) {
		c, err := up.Upgrade(w, req, nil)
		if err != nil {
			return
		}
		r.Conns.Add(1)
		r.track(c, true)
		defer r.track(c, false)
		defer c.Close()
		for {
			mt, data, err := c.ReadMessage()
			if err != nil {
				return
			}
			r.Bytes.Add(int64(len(data)))
			if c.WriteMessage(mt, data) != nil {
				return
			}
		}
	})
	return r, r.start()
}

func (r *Relay) track(c *websocket.Conn, add bool) {
	r.mu.Lock()
	defer r.mu.Unlock()
	if add {
		r.open[c] = struct{}{}
	} else {
		delete(r.open, c)
	}
}

// Down closes the port and every connection, WebSockets included.
func (r *Relay) Down() {
	r.server.Down()
	r.mu.Lock()
	defer r.mu.Unlock()
	for c := range r.open {
		c.Close()
	}
}

// URL is the relay's address, with a trailing slash.
func (r *Relay) URL() string { return "ws://" + r.addr() + "/" }

// ---- STUN ----

// Stun answers STUN binding requests (RFC 8489) with the sender's own address, as the real
// STUN servers do; on 127.0.0.1 that address is 127.0.0.1, and on [::1] it is ::1.
type Stun struct {
	conn, conn6 *net.UDPConn

	Answers atomic.Int64
	Silent  atomic.Bool
}

const (
	stunCookie          = 0x2112A442
	stunBindingRequest  = 0x0001
	stunBindingResponse = 0x0101
	stunXorMapped       = 0x0020
)

// NewStun starts a STUN server.
func NewStun() (*Stun, error) {
	conn, err := net.ListenUDP("udp4", &net.UDPAddr{IP: loopbackIP})
	if err != nil {
		return nil, err
	}
	conn6, err := net.ListenUDP("udp6", &net.UDPAddr{IP: loopbackIP6})
	if err != nil {
		conn.Close()
		return nil, fmt.Errorf("IPv6 on this PC: %w", err)
	}
	s := &Stun{conn: conn, conn6: conn6}
	go s.serve(conn)
	go s.serve(conn6)
	return s, nil
}

// URL is the STUN server's two addresses as snowflake.conf takes them.
func (s *Stun) URL() string {
	return fmt.Sprintf("stun:127.0.0.1:%d,stun:[::1]:%d", s.conn.LocalAddr().(*net.UDPAddr).Port, s.conn6.LocalAddr().(*net.UDPAddr).Port)
}

// Close stops the server.
func (s *Stun) Close() {
	s.conn.Close()
	s.conn6.Close()
}

func (s *Stun) serve(conn *net.UDPConn) {
	buf := make([]byte, 1500)
	for {
		n, from, err := conn.ReadFromUDP(buf)
		if errors.Is(err, net.ErrClosed) {
			return
		}
		if err != nil || s.Silent.Load() || !from.IP.IsLoopback() {
			continue // an earlier answer to a port that has closed comes back as a read error
		}
		if a := stunAnswer(buf[:n], from); a != nil {
			if _, err := conn.WriteToUDP(a, from); err == nil {
				s.Answers.Add(1)
			}
		}
	}
}

// stunAnswer is the answer to a binding request, or nil.
func stunAnswer(req []byte, from *net.UDPAddr) []byte {
	family, ip := byte(1), from.IP.To4()
	if ip == nil {
		family, ip = 2, from.IP.To16()
	}
	if len(req) < 20 || ip == nil || binary.BigEndian.Uint16(req) != stunBindingRequest ||
		binary.BigEndian.Uint32(req[4:]) != stunCookie {
		return nil
	}
	a := make([]byte, 28+len(ip))
	binary.BigEndian.PutUint16(a, stunBindingResponse)
	binary.BigEndian.PutUint16(a[2:], uint16(8+len(ip))) // the attribute's length
	copy(a[4:20], req[4:20])                             // the cookie and the transaction ID
	binary.BigEndian.PutUint16(a[20:], stunXorMapped)
	binary.BigEndian.PutUint16(a[22:], uint16(4+len(ip)))
	a[25] = family
	binary.BigEndian.PutUint16(a[26:], uint16(from.Port)^uint16(stunCookie>>16))
	for i := range ip {
		a[28+i] = ip[i] ^ a[4+i] // the cookie, then for IPv6 the transaction ID
	}
	return a
}
