// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"fmt"
	"log"
	"os"
	"path/filepath"
	"regexp"
	"strings"
	"testing"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil/safelog"
)

func fileSize(t *testing.T, path string) int64 {
	t.Helper()
	st, err := os.Stat(path)
	if err != nil {
		t.Fatal(err)
	}
	return st.Size()
}

func TestCappedFileRotates(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "snowflake.log")
	c, err := openCappedFile(path, maxLogSize)
	if err != nil {
		t.Fatal(err)
	}
	line := strings.Repeat("x", 99) + "\n" // 100 bytes
	n := 0
	for written := 0; written < 5*maxLogSize; written += len(line) {
		if _, err := fmt.Fprintf(c, "%08d%s", n, line[8:]); err != nil {
			t.Fatal(err)
		}
		n++
	}
	c.Close()
	cur, old := fileSize(t, path), fileSize(t, path+".1")
	if cur > maxLogSize || old > maxLogSize || cur+old > 2*maxLogSize {
		t.Fatalf("sizes %d and %d: over the cap", cur, old)
	}
	if old < maxLogSize-100 {
		t.Fatalf("the older file was rotated early: %d bytes", old)
	}
	entries, _ := os.ReadDir(dir)
	if len(entries) != 2 {
		t.Fatalf("files: %v", entries)
	}
	// the newest line is in the current file, and the older file holds the lines just before it
	data, _ := os.ReadFile(path)
	if !bytes.HasSuffix(data, []byte(fmt.Sprintf("%08d%s", n-1, line[8:]))) {
		t.Fatal("the newest line is not at the end of snowflake.log")
	}
	first := string(data[:8])
	data1, _ := os.ReadFile(path + ".1")
	lines1 := strings.Split(strings.TrimSuffix(string(data1), "\n"), "\n")
	var a, b int
	fmt.Sscanf(lines1[len(lines1)-1][:8], "%d", &a)
	fmt.Sscanf(first, "%d", &b)
	if b != a+1 {
		t.Fatalf("lines lost at the rotation: .1 ends at %d, the log starts at %d", a, b)
	}
}

func TestCappedFileGoesOnAfterAFailedClose(t *testing.T) {
	path := filepath.Join(t.TempDir(), "s.log")
	c, err := openCappedFile(path, 10)
	if err != nil {
		t.Fatal(err)
	}
	defer c.Close()
	if _, err := c.Write([]byte("12345678")); err != nil {
		t.Fatal(err)
	}
	c.f.Close() // so that the rotation's own fails
	if _, err := c.Write([]byte("next")); err != nil {
		t.Fatal(err)
	}
	if data, err := os.ReadFile(path); err != nil || string(data) != "next" {
		t.Fatalf("%q %v", data, err)
	}
}

// A log that is switched off creates no file, writes nothing, and lets go of the file it had at
// once (so the file can be deleted while the host runs); switched on again, it adds to what is
// there. What the sink learns about the broker and the bridge does not depend on it.
func TestCappedFileOffKeepsNothing(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "snowflake.log")
	c, err := newCappedFile(path, maxLogSize, false)
	if err != nil {
		t.Fatal(err)
	}
	if n, err := c.Write([]byte("one\n")); n != 4 || err != nil {
		t.Fatalf("an off log refused a write: %d, %v", n, err)
	}
	if entries, _ := os.ReadDir(dir); len(entries) != 0 {
		t.Fatalf("an off log made files: %v", entries)
	}
	c.setKeep(true)
	c.Write([]byte("two\n"))
	c.setKeep(false)
	if err := os.Remove(path); err != nil { // fails on Windows while the file is open
		t.Fatalf("the log did not let go of its file: %v", err)
	}
	c.Write([]byte("three\n"))
	if entries, _ := os.ReadDir(dir); len(entries) != 0 {
		t.Fatalf("a log switched off wrote: %v", entries)
	}
	c.setKeep(true)
	c.Write([]byte("four\n"))
	c.Close()
	if got, _ := os.ReadFile(path); string(got) != "four\n" {
		t.Fatalf("after switching on: %q", got)
	}
	c2, err := newCappedFile(path, maxLogSize, true)
	if err != nil {
		t.Fatal(err)
	}
	c2.Write([]byte("five\n"))
	c2.setKeep(false)
	c2.setKeep(true)
	c2.Write([]byte("six\n"))
	c2.Close()
	if got, _ := os.ReadFile(path); string(got) != "four\nfive\nsix\n" {
		t.Fatalf("a log switched off and on again did not add to the file: %q", got)
	}
}

func TestOffLogStillFeedsTheStatus(t *testing.T) {
	c, err := newCappedFile(filepath.Join(t.TempDir(), "snowflake.log"), maxLogSize, false)
	if err != nil {
		t.Fatal(err)
	}
	st := newStatus()
	now := time.Unix(1796130900, 0)
	sink := &logSink{out: c, st: st, now: func() time.Time { return now }}
	sink.Write([]byte("2026/12/01 13:15:00 Poll interval set to 5s\n"))
	if v := st.View(); v.BrokerOK != 1 {
		t.Fatalf("the broker's answer was not noticed with the log off: %+v", v)
	}
}

func TestCappedFileReopenKeepsCap(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "snowflake.log")
	if err := os.WriteFile(path, bytes.Repeat([]byte("y"), maxLogSize-10), 0o600); err != nil {
		t.Fatal(err)
	}
	c, err := openCappedFile(path, maxLogSize)
	if err != nil {
		t.Fatal(err)
	}
	c.Write([]byte("a line longer than ten bytes\n"))
	c.Close()
	if s := fileSize(t, path); s != int64(len("a line longer than ten bytes\n")) {
		t.Fatalf("an existing file near the cap was not rotated on the first write: %d bytes", s)
	}
	if s := fileSize(t, path+".1"); s != maxLogSize-10 {
		t.Fatalf(".1 is %d bytes", s)
	}
	// one write bigger than the cap is cut to the cap
	c, _ = openCappedFile(path, 1000)
	c.Write(bytes.Repeat([]byte("z"), 5000))
	c.Close()
	if s := fileSize(t, path); s != 1000 {
		t.Fatalf("an oversize write left %d bytes", s)
	}
	// writes after Close are dropped, not errors
	if n, err := c.Write([]byte("late\n")); err != nil || n != 5 {
		t.Fatalf("write after close: %d, %v", n, err)
	}
}

// addressLike finds anything that still looks like an IPv4 or IPv6 address.
var addressLike = regexp.MustCompile(`\b[0-9]{1,3}(\.[0-9]{1,3}){3}\b|[0-9A-Fa-f]{1,4}(:|%3[aA])[0-9A-Fa-f]{0,4}(:|%3[aA])[0-9A-Fa-f:]*`)

// The full chain the host sets up: log -> LogScrubber -> logSink -> file.
func newTestLogChain(t *testing.T) (*log.Logger, *bytes.Buffer, *Status) {
	t.Helper()
	var out bytes.Buffer
	st := newStatus()
	sink := &logSink{out: &out, st: st, now: func() time.Time { return time.Unix(1796130900, 0) }}
	return log.New(&safelog.LogScrubber{Output: sink}, "", log.LstdFlags|log.LUTC), &out, st
}

func TestLogKeepsNoAddresses(t *testing.T) {
	lg, out, _ := newTestLogChain(t)
	// upstream's own unscrubbed test strings (ptutil/safelog log_test.go), and the
	// library's lines with addresses in them
	inputs := []string{
		"http: TLS handshake error from 198.51.100.23:38310: ",                                     // upstream's string, with a documentation address
		"http2: panic serving [2001:db8:f000:780:9097:75b1:519f:dbb8]:58344: interface conversion", // the same
		"(1:2:3:4:c:d:e:f) {1:2:3:4:c:d:e:f}",
		"error dialing relay: wss://snowflake.torproject.net/?client_ip=6201%3ac8%3A3004%3A%3A1234",
		"http2: panic serving [fd00%3a111%3af000%3a777%3a9999%3abbbb%3affff%3adddd]:58344: xxx",
		"error dialing relay: wss://snowflake.torproject.net/?client_ip=fd00%3A8888%3Abbbb%3Acccc%3Adddd%3Aeeee%3A2222%3A123 = dial tcp xxx",
		"http2: panic serving [1%3A2%3A3%3A%3Ad%3Ae%3Af]:55: xxx",
		"Allowed stations: [10.0.1.1 10.0.1.2 10.0.1.3 10.0.1.4]",
		"Error polling broker: dial tcp 192.0.2.7:443: connectex: refused",
		"Connection to bridge at wss://198.51.100.4:443/ failed: bridge relay is unreachable",
		"error dialing relay: ws://127.0.0.1:9981/?client_ip=203.0.113.9 = dial tcp 127.0.0.1:9981: refused",
		"[::ffff:255.255.255.255]:65535 and [2001:db8:3:4::192.0.2.33] and ::1",
	}
	for _, s := range inputs {
		lg.Print(s)
	}
	text := out.String()
	if got := strings.Count(text, "\n"); got != len(inputs) {
		t.Fatalf("%d lines written, want %d:\n%s", got, len(inputs), text)
	}
	for _, line := range strings.Split(strings.TrimSpace(text), "\n") {
		body := logTimestamp.ReplaceAllString(line, "")
		if m := addressLike.FindString(body); m != "" {
			t.Errorf("an address survived (%q): %s", m, line)
		}
	}
	// the fingerprint is not an address and is kept
	fp := "a=fingerprint:sha-256 33:B6:FA:F6:94:CA:74:61:45:4A:D2:1F:2C:2F:75:8A:D9:EB:23:34:B2:30:E9:1B:2A:A6:A9:E0:44:72:CC:74"
	lg.Print(fp)
	if !strings.Contains(out.String(), fp) {
		t.Error("a fingerprint was scrubbed")
	}
}

func TestLogFiltersNoise(t *testing.T) {
	data, err := os.ReadFile(filepath.Join("testdata", "broker-down-verbose.log"))
	if err != nil {
		t.Fatal(err)
	}
	var out bytes.Buffer
	st := newStatus()
	sink := &logSink{out: &out, st: st}
	// the probe's log, written the way log.Print writes: one message per call
	for _, msg := range splitMessages(string(data)) {
		sink.Write([]byte(msg))
	}
	text := out.String()
	for _, bad := range []string{"\tv=0", "a=candidate", "Probetest offer:", "ice-pwd", "a=fingerprint"} {
		if strings.Contains(text, bad) {
			t.Errorf("filtered log still has %q", bad)
		}
	}
	for _, want := range []string{"Error polling broker", "Connected to relay", "NAT type: unknown", "Proxy starting"} {
		if !strings.Contains(text, want) {
			t.Errorf("filtered log lost %q", want)
		}
	}
	t.Logf("filtered log: %d of %d bytes", len(text), len(data))
	// the sniffer: the broker is down, the bridge (the probe's fake relay) answered
	v := st.View()
	if v.BrokerOK != 0 || !v.BrokerLastOK.IsZero() {
		t.Errorf("broker: ok %d, last ok %v; want 0 and never", v.BrokerOK, v.BrokerLastOK)
	}
	if v.BridgeOK != 1 {
		t.Errorf("bridge: %d, want 1", v.BridgeOK)
	}
}

// splitMessages splits a log file into messages: a timestamped line and its indented
// continuation lines.
func splitMessages(s string) []string {
	var msgs []string
	for _, line := range strings.SplitAfter(s, "\n") {
		if line == "" {
			continue
		}
		if len(msgs) > 0 && (line[0] == '\t' || line[0] == ' ') {
			msgs[len(msgs)-1] += line
			continue
		}
		msgs = append(msgs, line)
	}
	return msgs
}

func TestSniffer(t *testing.T) {
	st := newStatus()
	now := time.Unix(1796130900, 0)
	sink := &logSink{st: st, now: func() time.Time { return now }}
	write := func(s string) { sink.Write([]byte("2026/12/01 13:15:00 " + s + "\n")) }

	if v := st.View(); v.BrokerOK != -1 || v.BridgeOK != -1 {
		t.Fatalf("before any check: %+v", v)
	}
	write("Poll interval set to 5s")
	if v := st.View(); v.BrokerOK != 1 || !v.BrokerLastOK.Equal(now) {
		t.Fatalf("broker ok: %+v", v)
	}
	now = now.Add(time.Minute)
	write("Error polling broker: remote returned status code 500")
	if v := st.View(); v.BrokerOK != 0 || !v.BrokerLastOK.Equal(now.Add(-time.Minute)) {
		t.Fatalf("broker failed: %+v", v)
	}
	// the bridge check backs off 5 min, 10, 20 ... up to 24 h, as the library does
	waits := []time.Duration{5 * time.Minute, 10 * time.Minute, 20 * time.Minute}
	for _, w := range waits {
		write("Connection to bridge at wss://[scrubbed]/ failed: bridge relay is unreachable")
		if v := st.View(); v.BridgeOK != 0 || !v.BridgeRetryAt.Equal(now.Add(w)) {
			t.Fatalf("bridge failed: retry at %v, want %v", v.BridgeRetryAt, now.Add(w))
		}
	}
	for i := 0; i < 20; i++ {
		write("Connection to bridge at wss://[scrubbed]/ failed: x")
	}
	if v := st.View(); !v.BridgeRetryAt.Equal(now.Add(24 * time.Hour)) {
		t.Fatalf("bridge back-off not capped at 24 h: %v", v.BridgeRetryAt.Sub(now))
	}
	write("Connected to relay: wss://[scrubbed]/")
	if v := st.View(); v.BridgeOK != 1 || !v.BridgeRetryAt.IsZero() {
		t.Fatalf("bridge ok: %+v", v)
	}
	// a prefix in the middle of a line is not a match
	write("Poll interval set to 5s")
	write("client said: Error polling broker")
	if v := st.View(); v.BrokerOK != 1 {
		t.Fatal("matched a prefix in the middle of a line")
	}
	// error answers, each of which can leave a connection open in the library
	write("Error polling broker: remote returned status code 503")
	write("Error checking NAT type: an error occurred during connectivity evaluation with strict connectivity helper: Error polling probe: remote returned status code 502")
	write("error sending answer to client through broker: error sending answer to broker: remote returned status code 500")
	write("Periodic probetest failed: an error occurred during connectivity evaluation with moderate connectivity helper: Error polling probe: remote returned status code 429, retaining current NAT type: restricted")
	write("Error polling broker: dial tcp [scrubbed]: connectex: refused")
	if v := st.View(); v.HTTPErrors != 5 { // the 500 earlier in this test, and these four
		t.Fatalf("HTTP error answers counted: %d, want 5", v.HTTPErrors)
	}
	// Lines that only quote the text are not counted: an error repeating a client's bad
	// SDP, the text after a line break in one log call (with or without a timestamp), and
	// anything before or after the exact line.
	quoted := []string{
		"error making WebRTC connection: invalid value `b=Error polling broker: remote returned status code 500`",
		"error making WebRTC connection: x\nError polling broker: remote returned status code 500",
		"error making WebRTC connection: x\n2026/12/01 13:15:00 Error polling broker: remote returned status code 500",
		"error making WebRTC connection: x\r2026/12/01 13:15:00 Error polling broker: remote returned status code 500",
		"Error polling broker: remote returned status code 500 and more",
		"Error polling broker: remote returned status code 5000",
		"x Error polling broker: remote returned status code 500",
		"Error checking NAT type: an error occurred during connectivity evaluation with lax connectivity helper: Error polling probe: remote returned status code 502",
	}
	for _, q := range quoted {
		write(q)
	}
	if v := st.View(); v.HTTPErrors != 5 {
		t.Fatalf("quoted text counted as error answers: %d, want 5", v.HTTPErrors)
	}
	// the broker's state is read from the first line only, too
	write("Poll interval set to 5s")
	write("error making WebRTC connection: x\nError polling broker: y")
	if v := st.View(); v.BrokerOK != 1 {
		t.Fatal("a later line of one log call set the broker's state")
	}
}

func TestLogLongLineCut(t *testing.T) {
	var out bytes.Buffer
	sink := &logSink{out: &out}
	sink.Write([]byte(strings.Repeat("a", 5000) + "\n"))
	if l := len(strings.TrimSuffix(out.String(), "\n")); l != maxLogLineLen+3 {
		t.Fatalf("long line is %d bytes", l)
	}
}

// A later line of one log call can carry a client's text shaped like the host's own stamped
// line. It is written indented, so nothing reading the file for lines that start with a time
// (Puddle Jumper's record for troubleshooting, issue #105) can count it.
func TestLaterLinesOfOneCallAreIndented(t *testing.T) {
	var out bytes.Buffer
	sink := &logSink{out: &out}
	sink.Write([]byte("2026/12/13 07:00:00 error: bad offer\n2026/12/13 07:00:00 host: stopped\nhost: stopping\n"))
	want := "2026/12/13 07:00:00 error: bad offer\n" + laterLineIndent + "2026/12/13 07:00:00 host: stopped\n" + laterLineIndent + "host: stopping\n"
	if got := out.String(); got != want {
		t.Fatalf("got %q, want %q", got, want)
	}
	for i, line := range strings.Split(strings.TrimSuffix(out.String(), "\n"), "\n") {
		if i > 0 && logTimestamp.MatchString(line) {
			t.Errorf("a later line starts with a time: %q", line)
		}
	}
}
