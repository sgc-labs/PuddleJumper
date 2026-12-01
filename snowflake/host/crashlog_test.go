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
)

// A panic in a child process (this test binary, run again) lands in crash.log, and an
// oversized crash.log is moved aside first. The crash output setting is process-wide, so
// only the child sets it.
func TestCrashLog(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "crash.log")
	old := bytes.Repeat([]byte("x"), maxCrashLogSize+1)
	if err := os.WriteFile(path, old, 0o600); err != nil {
		t.Fatal(err)
	}
	for run := 1; run <= 2; run++ {
		cmd := exec.Command(os.Args[0], "-test.run=^TestCrashLogHelper$")
		cmd.Env = append(os.Environ(), "MIDWAY_CRASH_HELPER="+path)
		out, err := cmd.CombinedOutput()
		if err == nil {
			t.Fatalf("run %d: the helper did not crash:\n%s", run, out)
		}
		if !strings.Contains(string(out), "panic: midway crash test") {
			t.Fatalf("run %d: no panic on standard error:\n%s", run, out)
		}
	}
	got, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	// both crashes, each with its goroutine's stack, and nothing of the old file
	if n := strings.Count(string(got), "panic: midway crash test"); n != 2 || !strings.Contains(string(got), "goroutine ") ||
		bytes.Contains(got, []byte("xxxx")) {
		t.Fatalf("crash.log (%d bytes, %d panics):\n%s", len(got), n, got)
	}
	if len(got) > 64*1024 {
		t.Errorf("one crash wrote %d bytes", len(got)/2)
	}
	if moved, err := os.ReadFile(path + ".1"); err != nil || !bytes.Equal(moved, old) {
		t.Fatalf("the oversized crash.log was not moved to crash.log.1 (%v)", err)
	}
}

func TestCrashLogHelper(t *testing.T) {
	path := os.Getenv("MIDWAY_CRASH_HELPER")
	if path == "" {
		t.Skip("run by TestCrashLog")
	}
	if err := openCrashLog(path); err != nil {
		t.Fatal(err)
	}
	go func() { panic("midway crash test") }() // as a library goroutine would
	select {}
}
