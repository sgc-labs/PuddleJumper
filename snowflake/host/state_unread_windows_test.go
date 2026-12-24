// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"syscall"
	"testing"
	"time"
)

// holdAlone opens a file as a program that lets no one else open it does, and returns how to let go.
func holdAlone(t *testing.T, path string) func() { return holdOpen(t, path, 0) }

// holdOpen opens path, letting other programs do only what share says.
func holdOpen(t *testing.T, path string, share uint32) func() {
	t.Helper()
	name, err := syscall.UTF16PtrFromString(path)
	if err != nil {
		t.Fatal(err)
	}
	h, err := syscall.CreateFile(name, syscall.GENERIC_READ, share, nil, syscall.OPEN_EXISTING, syscall.FILE_ATTRIBUTE_NORMAL, 0)
	if err != nil {
		t.Fatal(err)
	}
	return func() { _ = syscall.CloseHandle(h) }
}

func TestTotalsThatCannotBeOpenedAreNotTakenForNone(t *testing.T) {
	start := time.Date(2026, 12, 1, 0, 0, 0, 0, time.Local)
	now := start.Add(84 * time.Hour)
	path := filepath.Join(t.TempDir(), "state.json")
	saved := []byte(fmt.Sprintf(`{"version":2,"capDay":1,"periodStart":%d,"monthInKB":700,"monthOutKB":0,"monthConnections":3,`+
		`"day":"2026-12-04","dayInKB":5,"dayOutKB":0,"dayConnections":1}`, start.Unix()))
	if err := os.WriteFile(path, saved, 0o600); err != nil {
		t.Fatal(err)
	}
	release := holdAlone(t, path)
	defer func() { release() }() // the handle is let go once, by whichever release is current
	waits := 0
	if _, err := loadLedgerPatiently(path, now, 100, 1, func(time.Duration) { waits++ }); !errors.Is(err, errStateUnread) {
		t.Fatalf("a file held by another program: %v", err)
	}
	if waits != stateTries-1 {
		t.Fatalf("tried %d times", waits+1)
	}
	// let go after a moment, as a scanner does: the totals are read
	if _, err := loadLedgerPatiently(path, now, 100, 1, func(time.Duration) { release(); release = func() {} }); err != nil {
		t.Fatalf("a file let go: %v", err)
	}
	if got, err := os.ReadFile(path); err != nil || string(got) != string(saved) {
		t.Fatalf("the saved totals changed: %v", err)
	}
}

func TestTheHostDoesNotStartOverTotalsItCannotRead(t *testing.T) {
	dir := t.TempDir()
	conf := filepath.Join(dir, "snowflake.conf")
	if err := os.WriteFile(conf, []byte("MetricsPort=20000\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	// a folder where the file goes can be opened and not read
	if err := os.MkdirAll(filepath.Join(dir, "data", "state.json"), 0o700); err != nil {
		t.Fatal(err)
	}
	if h, err := NewHost(conf, nil); !errors.Is(err, errStateUnread) {
		t.Fatalf("NewHost: %v, %v", h, err)
	}
}
