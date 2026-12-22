// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"net/netip"
	"slices"
	"strings"
	"testing"
	"time"

	"golang.org/x/sys/windows"
)

func addrs(s ...string) (a []netip.Addr) {
	for _, x := range s {
		a = append(a, netip.MustParseAddr(x))
	}
	return a
}

func TestLookUpBrokerName(t *testing.T) {
	none, noName, slow := error(windows.DNS_INFO_NO_RECORDS), error(dnsNoSuchName), errors.New("timed out")
	for _, c := range []struct {
		what       string
		v4, v6     []netip.Addr
		err4, err6 error
		want       nameAnswer
	}{
		{"0.0.0.0 alone", addrs("0.0.0.0"), nil, nil, none, nameDead},
		{":: alone", nil, addrs("::"), none, nil, nameDead},
		{"both, both dead", addrs("0.0.0.0"), addrs("::"), nil, nil, nameDead},
		{"this PC", addrs("127.0.0.1", "127.9.9.9"), addrs("::1"), nil, nil, nameDead},
		{"IPv4 inside IPv6", nil, addrs("::ffff:0.0.0.0", "::ffff:127.0.0.1"), none, nil, nameDead},
		{"a network with only IPv6", nil, addrs("64:ff9b::", "64:ff9b::7f00:1"), none, nil, nameDead},
		{"no such name for the other kind", addrs("0.0.0.0"), nil, nil, noName, nameDead},
		{"both real", addrs("203.0.113.7"), addrs("2001:db8::7"), nil, nil, nameReal},
		{"only IPv4 real", addrs("203.0.113.7"), addrs("::"), nil, nil, nameReal},
		{"only IPv6 real", addrs("0.0.0.0"), addrs("2001:db8::7"), nil, nil, nameReal},
		{"one real among dead", addrs("0.0.0.0", "203.0.113.7"), nil, nil, none, nameReal},
		{"real behind IPv6 only", nil, addrs("64:ff9b::cb00:7107"), none, nil, nameReal},
		{"real, the other failed", addrs("203.0.113.7"), nil, nil, slow, nameReal},
		{"private 10", addrs("10.0.0.1"), nil, nil, none, nameReal},
		{"private 172", addrs("172.16.0.1"), nil, nil, none, nameReal},
		{"private 192", addrs("192.168.1.1"), addrs("::"), nil, nil, nameReal},
		{"private IPv6", addrs("0.0.0.0"), addrs("fd00::1"), nil, nil, nameReal},
		{"dead, the other failed", addrs("0.0.0.0"), nil, nil, slow, nameNothing},
		{"dead IPv6, IPv4 failed", nil, addrs("::"), slow, nil, nameNothing},
		{"no such name", nil, nil, noName, noName, nameNothing},
		{"no addresses", nil, nil, none, none, nameNothing},
		{"both failed", nil, nil, slow, slow, nameNothing},
	} {
		got := lookUp("broker.example", func(name string, q uint16) ([]netip.Addr, error) {
			if name != "broker.example" {
				t.Fatalf("%s: asked for %q", c.what, name)
			}
			if q == windows.DNS_TYPE_A {
				return c.v4, c.err4
			}
			return c.v6, c.err6
		})
		if got != c.want {
			t.Errorf("%s: got %d, want %d", c.what, got, c.want)
		}
	}
	if n := brokerName(); n != "snowflake-broker.torproject.net" {
		t.Errorf("the broker's name is %q", n)
	}
}

// Windows' own answer for localhost never leaves the PC. It shows that the records are read right.
func TestWindowsAnswersForLocalhost(t *testing.T) {
	// a hosts file may name others beside these
	v4, err := dnsAddresses("localhost", windows.DNS_TYPE_A)
	if err != nil || !slices.Contains(v4, netip.MustParseAddr("127.0.0.1")) {
		t.Errorf("IPv4: %v, %v", v4, err)
	}
	v6, err := dnsAddresses("localhost", windows.DNS_TYPE_AAAA)
	if err != nil || !slices.Contains(v6, netip.MustParseAddr("::1")) {
		t.Errorf("IPv6: %v, %v", v6, err)
	}
}

// names stands for Windows: it counts the lookups and answers each when told to.
type names struct {
	h     *Host
	now   *time.Time
	asked chan struct{}
	say   chan nameAnswer
	n     int
}

// nameHost is a host that shares while its polls fail.
func nameHost(t *testing.T, now *time.Time) (*names, *fakeCost) {
	t.Helper()
	h, win := networkHost(t, "MetricsPort=9981\n", now)
	s := &names{h: h, now: now, asked: make(chan struct{}, 9), say: make(chan nameAnswer)}
	h.askName = func() nameAnswer { s.asked <- struct{}{}; return <-s.say }
	return s, win
}

// lookup moves the clock until a lookup starts, and gives it a, or leaves it open for a below 0.
// It returns how long that took.
func (s *names) lookup(t *testing.T, a nameAnswer) time.Duration {
	t.Helper()
	from := *s.now
	for s.h.name.answer == nil {
		if s.now.Sub(from) > 2*time.Hour {
			t.Fatal("no lookup in two hours")
		}
		*s.now = s.now.Add(tickEvery)
		s.h.tick()
	}
	<-s.asked
	took := s.now.Sub(from)
	if a >= 0 {
		s.reply(a)
	}
	return took
}

// reply ends the open lookup and lets the host take the answer.
func (s *names) reply(a nameAnswer) {
	s.say <- a
	for answer := s.h.name.answer; len(answer) == 0; {
		time.Sleep(time.Millisecond)
	}
	s.h.tick()
}

func (s *names) want(t *testing.T, what string, blocked bool) {
	t.Helper()
	if got := s.h.status.View().NameBlocked; got != blocked {
		t.Fatalf("%s: blocked is %v", what, got)
	}
}

func (s *names) blocked(t *testing.T) {
	t.Helper()
	s.h.status.brokerResult(false, *s.now)
	for i := 0; i < nameAgree; i++ {
		s.want(t, "before enough lookups agree", false)
		s.lookup(t, nameDead)
	}
	s.want(t, "three lookups agree", true)
}

func TestBrokerNameBlocked(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	out := logTo(t)
	s, _ := nameHost(t, &now)
	ticks(s.h, &now, 10*time.Minute) // no poll yet
	if s.h.name.answer != nil {
		t.Fatal("a lookup before a poll failed")
	}
	s.h.status.brokerResult(false, now)
	pauses := func(a nameAnswer, want ...time.Duration) {
		t.Helper()
		for i, w := range want {
			s.want(t, "lookups so far", a == nameDead && i >= nameAgree)
			if took := s.lookup(t, a).Round(time.Minute); took != w*time.Minute {
				t.Fatalf("lookup %d after %v, want %d minutes", i+1, took, w)
			}
		}
	}
	pauses(nameDead, 0, 1, 2, 4, 5, 5)
	if n := strings.Count(out.String(), "lead nowhere for the broker"); n != 1 {
		t.Errorf("said %d times, want once", n)
	}
	s.h.status.brokerResult(true, now)
	s.want(t, "a good poll, at once", false)
	ticks(s.h, &now, time.Hour)
	if s.h.name.answer != nil {
		t.Fatal("a lookup while polls work")
	}
	s.blocked(t) // and it starts again from nothing

	// lookups that say nothing, and then the filter: the long pause ends once it is sure
	s.h.status.brokerResult(true, now)
	s.h.tick()
	s.h.status.brokerResult(false, now)
	pauses(nameNothing, 0, 1, 2, 4, 8, 16, 30, 30)
	for range nameAgree {
		s.lookup(t, nameDead)
	}
	if took := s.lookup(t, nameReal); took > namePauseDead {
		t.Errorf("the filter is gone, and that is seen after %v", took)
	}
	s.want(t, "the filter is gone", false)
}

// A filter over the whole domain ends the library's check of the Snowflake server first, and then
// there is never a poll (PJ#82).
func TestBrokerNameBeforeAnyPoll(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	s, _ := nameHost(t, &now)
	for run := range 2 {
		s.h.status.newRun()
		s.want(t, "a new run, at once", false)
		s.h.tick()
		ticks(s.h, &now, 10*time.Minute)
		if s.h.name.answer != nil {
			t.Fatal("a lookup before the first check failed")
		}
		s.h.status.bridgeResult(false, now)
		for range nameAgree {
			s.want(t, "before enough lookups agree", false)
			s.lookup(t, nameDead)
		}
		s.want(t, "three lookups agree", true)
		if v := s.h.status.View(); v.BrokerOK != -1 {
			t.Fatalf("run %d: the broker was polled: %d", run, v.BrokerOK)
		}
	}
	// a run whose check fails before the host has looked once: the row starts again all the same
	s.h.status.newRun()
	s.h.status.bridgeResult(false, now)
	for range nameAgree {
		s.want(t, "the next run, before enough lookups agree", false)
		s.lookup(t, nameDead)
	}
	s.want(t, "the next run", true)

	s.h.status.bridgeResult(true, now)
	s.h.tick()
	s.want(t, "the server answers", false)
	s.blocked(t) // and the polls that follow fail

	// the polls worked, and then a later check fails: the library stops polling
	s.h.status.brokerResult(true, now)
	s.h.status.bridgeResult(true, now)
	s.h.tick()
	s.h.status.bridgeResult(false, now)
	for range nameAgree {
		s.lookup(t, nameDead)
	}
	s.want(t, "a later check failed", true)
}

func TestBrokerNameRowEnds(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	s, win := nameHost(t, &now)
	win.h.Level = levelLimited // as behind a filter that also hides Windows' own check
	s.blocked(t)
	s.lookup(t, nameNothing)
	s.want(t, "a lookup that failed says nothing", true)
	s.lookup(t, nameReal)
	s.want(t, "a real address", false)
	s.lookup(t, nameDead)
	s.lookup(t, nameNothing)
	s.lookup(t, nameDead)
	s.want(t, "two and a failed one", false)
	s.lookup(t, nameReal)
	s.lookup(t, nameDead)
	s.want(t, "a new row", false)

	for what, end := range map[string]func(over bool){
		"the network is away": func(over bool) { win.h.Level = map[bool]int32{false: levelNone, true: 3}[over] },
		"sharing is stopped":  func(over bool) { s.h.userPaused = !over },
	} {
		s.h.status.brokerResult(true, now)
		ticks(s.h, &now, tickEvery)
		s.blocked(t)
		end(false)
		s.h.tick()
		s.want(t, what, false)
		ticks(s.h, &now, time.Hour)
		if s.h.name.answer != nil {
			t.Fatalf("a lookup while %s", what)
		}
		end(true)
	}

	s.h.status.brokerResult(true, now)
	ticks(s.h, &now, tickEvery)
	s.blocked(t)
	now = now.Add(time.Hour) // the PC slept, and may be on another network
	s.h.tick()
	s.want(t, "after a sleep", false)
	<-s.asked // it asks again at once
	s.reply(nameDead)
	s.want(t, "one lookup since the sleep", false)
}

// An answer that comes after a good poll, or for a time that is over, counts for nothing, and a
// slow lookup never has a second beside it.
func TestBrokerNameLateAnswer(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	s, _ := nameHost(t, &now)
	s.h.status.brokerResult(false, now)
	s.lookup(t, nameDead)
	s.lookup(t, nameDead)
	s.lookup(t, -1)
	s.h.status.brokerResult(true, now)
	s.h.status.brokerResult(false, now) // both between two looks
	ticks(s.h, &now, time.Hour)
	if len(s.asked) != 0 {
		t.Fatal("a second lookup beside the slow one")
	}
	s.reply(nameDead)
	s.want(t, "a late answer", false)
	<-s.asked // the row that starts then
	s.reply(nameDead)
	s.want(t, "one lookup since", false)
	s.lookup(t, nameDead)
	s.want(t, "two lookups since", false)
	s.lookup(t, nameDead)
	s.want(t, "three lookups since", true)

	// a good poll that the controller has not seen yet
	s.h.status.brokerResult(true, now.Add(time.Second))
	s.h.status.setNameBlocked(true, now)
	s.want(t, "an answer from before the poll", false)
}

func TestBrokerNameNotInATestRun(t *testing.T) {
	now := time.Date(2026, 12, 23, 12, 0, 0, 0, time.Local)
	s, _ := nameHost(t, &now)
	s.h.cfg.TestRun = true
	s.h.status.brokerResult(false, now)
	ticks(s.h, &now, time.Hour)
	if s.h.name.answer != nil {
		t.Fatal("a lookup in a test run")
	}
}
