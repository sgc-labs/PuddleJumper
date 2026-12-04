// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"testing"
	"time"
)

// A panic in a child process (this test binary, run again) lands in crash.log, and an
// oversized crash.log is moved aside first. The crash output setting is process-wide, so
// only the child sets it. The panic's text holds an address: the second child's start
// scrubs the first crash, and scrubbing again (as the next start would) clears the second.
func TestCrashLog(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "crash.log")
	old := bytes.Repeat([]byte("x"), maxCrashLogSize+1)
	if err := os.WriteFile(path, old, 0o600); err != nil {
		t.Fatal(err)
	}
	for run := 1; run <= 2; run++ {
		cmd := exec.Command(os.Args[0], "-test.run=^TestCrashLogHelper$")
		cmd.Env = append(os.Environ(), "CHAPPAAI_CRASH_HELPER="+path)
		out, err := cmd.CombinedOutput()
		if err == nil {
			t.Fatalf("run %d: the helper did not crash:\n%s", run, out)
		}
		if !strings.Contains(string(out), "panic: chappaai crash test") {
			t.Fatalf("run %d: no panic on standard error:\n%s", run, out)
		}
	}
	got, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	// both crashes, each with its goroutine's stack, and nothing of the old file; the first
	// was scrubbed when the second child started, the second is still raw
	if n := strings.Count(string(got), "panic: chappaai crash test"); n != 2 || !strings.Contains(string(got), "goroutine ") ||
		bytes.Contains(got, []byte("xxxx")) || strings.Count(string(got), crashTestAddr) != 1 ||
		strings.Count(string(got), "chappaai crash test [scrubbed]") != 1 {
		t.Fatalf("crash.log (%d bytes, %d panics):\n%s", len(got), n, got)
	}
	if err := scrubCrashLog(path); err != nil {
		t.Fatal(err)
	}
	if got, _ := os.ReadFile(path); strings.Contains(string(got), crashTestAddr) ||
		strings.Count(string(got), "chappaai crash test [scrubbed]") != 2 || !strings.Contains(string(got), "goroutine ") {
		t.Fatalf("crash.log after scrubbing:\n%s", got)
	}
	if len(got) > 64*1024 {
		t.Errorf("one crash wrote %d bytes", len(got)/2)
	}
	if moved, err := os.ReadFile(path + ".1"); err != nil || !bytes.Equal(moved, old) {
		t.Fatalf("the oversized crash.log was not moved to crash.log.1 (%v)", err)
	}
}

func TestCrashLogHelper(t *testing.T) {
	path := os.Getenv("CHAPPAAI_CRASH_HELPER")
	if path == "" {
		t.Skip("run by TestCrashLog")
	}
	if err := openCrashLog(path); err != nil {
		t.Fatal(err)
	}
	go func() { panic("chappaai crash test " + crashTestAddr) }() // as a library goroutine would
	select {}
}

// With the crash log switched off (a reload with KeepLogs=0 does it with setCrashLog), a crash
// is printed to standard error as before and nothing is written to crash.log.
func TestCrashLogOff(t *testing.T) {
	path := filepath.Join(t.TempDir(), "crash.log")
	cmd := exec.Command(os.Args[0], "-test.run=^TestCrashLogOffHelper$")
	cmd.Env = append(os.Environ(), "CHAPPAAI_CRASH_OFF_HELPER="+path)
	out, err := cmd.CombinedOutput()
	if err == nil || !strings.Contains(string(out), "panic: chappaai crash test") {
		t.Fatalf("the helper did not crash as meant (%v):\n%s", err, out)
	}
	got, err := os.ReadFile(path)
	if err != nil || len(got) != 0 {
		t.Fatalf("crash.log after a crash with the log off: %d bytes, %v", len(got), err)
	}
	if err := os.Remove(path); err != nil {
		t.Fatalf("the crash log could not be deleted: %v", err)
	}
}

func TestCrashLogOffHelper(t *testing.T) {
	path := os.Getenv("CHAPPAAI_CRASH_OFF_HELPER")
	if path == "" {
		t.Skip("run by TestCrashLogOff")
	}
	if err := setCrashLog(path, true); err != nil {
		t.Fatal(err)
	}
	if err := setCrashLog(path, false); err != nil {
		t.Fatal(err)
	}
	go func() { panic("chappaai crash test " + crashTestAddr) }()
	select {}
}

const crashTestAddr = "192.0.2.10:443"

// The scrubber on its own: addresses in a crash log (IPv4, IPv6, with and without ports)
// become [scrubbed], the stack is kept, a missing file is fine, a clean file is not
// rewritten, and a file over maxCrashScrub keeps its newest part.
func TestScrubCrashLog(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "crash.log")
	if err := scrubCrashLog(path); err != nil {
		t.Fatalf("missing file: %v", err)
	}
	raw := "panic: dial udp 198.51.100.7:3478: i/o timeout, peer [2001:db8::1]:443 and 2001:db8:0:0:0:0:2:1\n\n" +
		"goroutine 42 [running]:\nmain.(*Host).run(0xc000123456)\n\tsgc-snowflake/host.go:310 +0x1a5\n"
	if err := os.WriteFile(path, []byte(raw), 0o600); err != nil {
		t.Fatal(err)
	}
	if err := scrubCrashLog(path); err != nil {
		t.Fatal(err)
	}
	got, _ := os.ReadFile(path)
	for _, addr := range []string{"198.51.100.7", "2001:db8"} {
		if strings.Contains(string(got), addr) {
			t.Errorf("%s left in:\n%s", addr, got)
		}
	}
	if strings.Count(string(got), "[scrubbed]") != 3 || !strings.Contains(string(got), "goroutine 42 [running]:\nmain.(*Host).run(0xc000123456)\n\tsgc-snowflake/host.go:310 +0x1a5\n") {
		t.Errorf("scrubbed text:\n%s", got)
	}
	// a clean file is left as it is
	st1, _ := os.Stat(path)
	past := st1.ModTime().Add(-time.Hour)
	if err := os.Chtimes(path, past, past); err != nil {
		t.Fatal(err)
	}
	if err := scrubCrashLog(path); err != nil {
		t.Fatal(err)
	}
	if st2, _ := os.Stat(path); !st2.ModTime().Equal(past) {
		t.Error("a clean crash log was rewritten")
	}
	// too big: the newest part is kept, scrubbed
	big := append(bytes.Repeat([]byte("old 203.0.113.9\n"), maxCrashScrub/16+10), []byte("panic: new 203.0.113.9:1\n")...)
	if err := os.WriteFile(path, big, 0o600); err != nil {
		t.Fatal(err)
	}
	if err := scrubCrashLog(path); err != nil {
		t.Fatal(err)
	}
	got, _ = os.ReadFile(path)
	if strings.Contains(string(got), "203.0.113.9") || len(got) > maxCrashScrub || !strings.HasSuffix(string(got), "panic: new [scrubbed]\n") {
		t.Errorf("big crash log: %d bytes, ends %q", len(got), got[max(0, len(got)-40):])
	}
	// too big, with the addresses only in the part that is dropped: the file is still cut,
	// so no raw head is kept, and it starts at a whole line
	head := bytes.Repeat([]byte("old 203.0.113.9:5678\n"), 1000)
	tail := bytes.Repeat([]byte("goroutine 7 [running]:\n"), maxCrashScrub/23+10) // 23 bytes a line
	big = append(head, append(tail, []byte("panic: clean\n")...)...)
	if err := os.WriteFile(path, big, 0o600); err != nil {
		t.Fatal(err)
	}
	if err := scrubCrashLog(path); err != nil {
		t.Fatal(err)
	}
	got, _ = os.ReadFile(path)
	if strings.Contains(string(got), "203.0.113.9") || strings.Contains(string(got), "old ") || len(got) > maxCrashScrub ||
		!strings.HasPrefix(string(got), "goroutine 7 [running]:\n") || !strings.HasSuffix(string(got), "panic: clean\n") {
		t.Errorf("big crash log with a raw head: %d bytes, starts %q", len(got), got[:min(40, len(got))])
	}
	// a line cut at the 1 MB mark (here inside its IPv6 address) is dropped whole, with the
	// part of an address it holds
	cutLine := []byte("x [2001:db8::7]:443 and 198.51.100.8:9\n")
	rest := append([]byte("w"), bytes.Repeat([]byte("y\n"), (maxCrashScrub-32)/2)...)
	big = append(append(bytes.Repeat([]byte("z"), 100), cutLine...), rest...)
	if c := len(big) - maxCrashScrub - 100; c != 8 {
		t.Fatalf("the cut is %d bytes into the line", c)
	}
	if err := os.WriteFile(path, big, 0o600); err != nil {
		t.Fatal(err)
	}
	if err := scrubCrashLog(path); err != nil {
		t.Fatal(err)
	}
	got, _ = os.ReadFile(path)
	if !bytes.Equal(got, rest) {
		t.Errorf("cut line kept: %d bytes, starts %q", len(got), got[:min(40, len(got))])
	}
	// a cut inside an address with no newline after it: the part kept is all one cut line,
	// and "0.113.9:5678" is too little of an address for the scrubber, so nothing is kept
	addrLine := []byte("203.0.113.9:5678")
	big = append(append(bytes.Repeat([]byte("z"), 100), addrLine...), bytes.Repeat([]byte("y"), maxCrashScrub-12)...)
	if c := len(big) - maxCrashScrub - 100; c != 4 {
		t.Fatalf("the cut is %d bytes into the address", c)
	}
	if err := os.WriteFile(path, big, 0o600); err != nil {
		t.Fatal(err)
	}
	if err := scrubCrashLog(path); err != nil {
		t.Fatal(err)
	}
	got, _ = os.ReadFile(path)
	if len(got) != 0 {
		t.Errorf("cut line with no newline kept: %d bytes, starts %q", len(got), got[:min(40, len(got))])
	}
	entries, _ := os.ReadDir(dir)
	if len(entries) != 1 {
		t.Errorf("files left: %v", entries)
	}
}
