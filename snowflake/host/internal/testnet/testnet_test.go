// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package testnet

import (
	"bytes"
	"context"
	"net"
	"net/http"
	"strings"
	"testing"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/messages"
)

func poll(t *testing.T, b *Broker, sid string) *messages.ProxyPollResponse {
	t.Helper()
	pattern := "snowflake.torproject.net$"
	body, err := (&messages.ProxyPollRequest{Sid: sid, Type: "standalone", NAT: "unknown", AcceptedRelayPattern: &pattern}).Encode()
	if err != nil {
		t.Fatal(err)
	}
	resp, err := http.Post(b.URL()+"proxy", "", bytes.NewReader(body))
	if err != nil {
		t.Fatal(err)
	}
	defer resp.Body.Close()
	var buf bytes.Buffer
	buf.ReadFrom(resp.Body)
	r, err := messages.DecodeProxyPollResponse(buf.Bytes())
	if err != nil {
		t.Fatal(err)
	}
	return r
}

// answerTo is a session description the broker takes as an answer, different for each offer.
func answerTo(offer string) string {
	return `{"type":"answer","sdp":"v=0\r\no=- 1 1 IN IP4 0.0.0.0\r\ns=` + offer + `\r\nt=0 0\r\n"}`
}

// Each answer goes to the client whose offer it answers, whatever order they come in.
func TestBrokerRoutesAnswers(t *testing.T) {
	b, err := NewBroker()
	if err != nil {
		t.Fatal(err)
	}
	defer b.Down()
	ctx, cancel := context.WithTimeout(context.Background(), 30*time.Second)
	defer cancel()
	if r := poll(t, b, "none"); r.Offer != "" {
		t.Fatalf("an offer from nobody: %q", r.Offer)
	}
	got := map[string]chan string{"one": make(chan string, 1), "two": make(chan string, 1)}
	for o, ch := range got {
		go func() { a, _ := b.Offer(ctx, o); ch <- a }()
	}
	var sids, offers []string
	for len(offers) < 2 && ctx.Err() == nil {
		sid := "sid" + string(rune('a'+len(offers)))
		if r := poll(t, b, sid); r.Offer != "" {
			sids, offers = append(sids, sid), append(offers, r.Offer)
		}
	}
	if len(offers) < 2 {
		t.Fatal("two offers did not arrive")
	}
	for i := 1; i >= 0; i-- {
		body, _ := (&messages.ProxyAnswerRequest{Sid: sids[i], Answer: answerTo(offers[i])}).Encode()
		resp, err := http.Post(b.URL()+"answer", "", bytes.NewReader(body))
		if err != nil {
			t.Fatal(err)
		}
		resp.Body.Close()
	}
	for o, ch := range got {
		if a := <-ch; a != answerTo(o) {
			t.Errorf("offer %q got %q", o, a)
		}
	}
}

// Down closes the port; Up brings the same one back.
func TestServerDownAndUp(t *testing.T) {
	r, err := NewRelay()
	if err != nil {
		t.Fatal(err)
	}
	defer r.Down()
	addr := strings.TrimSuffix(strings.TrimPrefix(r.URL(), "ws://"), "/")
	dial := func() error {
		c, err := net.DialTimeout("tcp4", addr, 5*time.Second)
		if err == nil {
			c.Close()
		}
		return err
	}
	if err := dial(); err != nil {
		t.Fatal(err)
	}
	r.Down()
	if dial() == nil {
		t.Fatal("still answering while down")
	}
	if err := r.Up(); err != nil {
		t.Fatal(err)
	}
	if err := dial(); err != nil {
		t.Fatal(err)
	}
}

func TestStunAnswer(t *testing.T) {
	req := []byte{0, 1, 0, 0, 0x21, 0x12, 0xa4, 0x42, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12}
	from := &net.UDPAddr{IP: net.IPv4(127, 0, 0, 1), Port: 0x1234}
	a := stunAnswer(req, from)
	want := []byte{1, 1, 0, 12, 0x21, 0x12, 0xa4, 0x42, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
		0, 0x20, 0, 8, 0, 1, 0x12 ^ 0x21, 0x34 ^ 0x12, 127 ^ 0x21, 0x12, 0xa4, 1 ^ 0x42}
	if !bytes.Equal(a, want) {
		t.Errorf("got  %x\nwant %x", a, want)
	}
	from6 := &net.UDPAddr{IP: net.IPv6loopback, Port: 0x1234}
	a = stunAnswer(req, from6)
	want = []byte{1, 1, 0, 24, 0x21, 0x12, 0xa4, 0x42, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
		0, 0x20, 0, 20, 0, 2, 0x12 ^ 0x21, 0x34 ^ 0x12, 0x21, 0x12, 0xa4, 0x42, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 ^ 1}
	if !bytes.Equal(a, want) {
		t.Errorf("IPv6: got  %x\nwant %x", a, want)
	}
	if stunAnswer(req[:19], from) != nil || stunAnswer(make([]byte, 20), from) != nil {
		t.Error("answered what is not a binding request")
	}
}

// A client's socket sends nothing to any address but loopback, and counts the attempt.
func TestGuard(t *testing.T) {
	sock, err := net.ListenUDP("udp4", &net.UDPAddr{IP: loopbackIP})
	if err != nil {
		t.Fatal(err)
	}
	defer sock.Close()
	var g Guard
	c := &guardedConn{sock, &g}
	if _, err := c.WriteTo([]byte("x"), &net.UDPAddr{IP: net.IPv4(192, 0, 2, 1), Port: 9}); err == nil {
		t.Error("sent to a documentation address")
	}
	if _, err := c.WriteTo([]byte("x"), &net.UDPAddr{IP: net.ParseIP("2001:db8::1"), Port: 9}); err == nil {
		t.Error("sent to a documentation address over IPv6")
	}
	if g.Refused.Load() != 2 || g.RefusedIPv4.Load() != 1 || g.RefusedIPv6.Load() != 1 || g.RefusedOwn.Load() != 0 {
		t.Errorf("refused %d, IPv4 %d, IPv6 %d, own %d, want 2, 1, 1, 0",
			g.Refused.Load(), g.RefusedIPv4.Load(), g.RefusedIPv6.Load(), g.RefusedOwn.Load())
	}
	own, err := net.InterfaceAddrs()
	if err != nil {
		t.Fatal(err)
	}
	for _, o := range own {
		if n, ok := o.(*net.IPNet); ok && !n.IP.IsLoopback() {
			if _, err := c.WriteTo([]byte("x"), &net.UDPAddr{IP: n.IP, Port: 9}); err == nil || g.RefusedOwn.Load() != 1 {
				t.Errorf("one of this PC's addresses: %v, counted %d times as its own, want 1", err, g.RefusedOwn.Load())
			}
			break
		}
	}
	if _, err := c.WriteTo([]byte("x"), sock.LocalAddr()); err != nil {
		t.Error(err)
	}
	buf := make([]byte, 4)
	if n, _, err := c.ReadFrom(buf); err != nil || n != 1 {
		t.Errorf("read %d, %v", n, err)
	}
}
