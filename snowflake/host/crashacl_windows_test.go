// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"os"
	"path/filepath"
	"runtime/debug"
	"strings"
	"testing"
	"unsafe"

	"golang.org/x/sys/windows"
)

const sidUsers = "S-1-5-32-545"

func stopCrashOutput() { debug.SetCrashOutput(nil, debug.CrashOptions{}) }

// daclOf reads back the file's access list: whether it is protected, and each entry's type
// and SID.
func daclOf(t *testing.T, path string) (protected bool, entries []string) {
	t.Helper()
	sd, err := windows.GetNamedSecurityInfo(path, windows.SE_FILE_OBJECT, windows.DACL_SECURITY_INFORMATION)
	if err != nil {
		t.Fatal(err)
	}
	ctl, _, err := sd.Control()
	if err != nil {
		t.Fatal(err)
	}
	dacl, _, err := sd.DACL()
	if err != nil || dacl == nil {
		t.Fatalf("%s: no access list (%v)", filepath.Base(path), err)
	}
	for i := uint16(0); i < dacl.AceCount; i++ {
		var ace *windows.ACCESS_ALLOWED_ACE
		if err := windows.GetAce(dacl, uint32(i), &ace); err != nil {
			t.Fatal(err)
		}
		sid := (*windows.SID)(unsafe.Pointer(&ace.SidStart))
		entries = append(entries, string('0'+rune(ace.Header.AceType))+" "+sid.String())
	}
	return ctl&windows.SE_DACL_PROTECTED != 0, entries
}

// A folder whose list lets signed-in users read what is made in it, as the data folder's
// does (SnowflakeSetupPieces.DataSddl).
func usersReadableDir(t *testing.T) string {
	t.Helper()
	dir := t.TempDir()
	self, err := crashSelf()
	if err != nil {
		t.Fatal(err)
	}
	sd, err := windows.SecurityDescriptorFromString("D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;FA;;;" + self[0] +
		")(A;OICI;0x1200a9;;;BU)")
	if err != nil {
		t.Fatal(err)
	}
	dacl, _, err := sd.DACL()
	if err != nil {
		t.Fatal(err)
	}
	if err := windows.SetNamedSecurityInfo(dir, windows.SE_FILE_OBJECT,
		windows.DACL_SECURITY_INFORMATION|windows.PROTECTED_DACL_SECURITY_INFORMATION, nil, nil, dacl, nil); err != nil {
		t.Fatal(err)
	}
	return dir
}

func wantPrivate(t *testing.T, path string) {
	t.Helper()
	self, _ := crashSelf()
	protected, entries := daclOf(t, path)
	want := map[string]bool{"0 " + sidAdministrators: true, "0 " + sidSystem: true, "0 " + sidOwnerRights: true}
	for _, s := range self {
		want["0 "+s] = true
	}
	if !protected || len(entries) != len(want) {
		t.Errorf("%s: protected %v, entries %v", filepath.Base(path), protected, entries)
	}
	for _, e := range entries {
		if !want[e] || strings.HasSuffix(e, sidUsers) {
			t.Errorf("%s: unexpected entry %s (all: %v)", filepath.Base(path), e, entries)
		}
	}
	if ok, err := isPrivate(path); err != nil || !ok {
		t.Errorf("%s: isPrivate %v, %v", filepath.Base(path), ok, err)
	}
}

// The crash logs the host makes, rotates and scrubs have their own list without Users, in a
// folder whose list lets Users read; files left with the folder's list are made private.
func TestCrashLogsArePrivate(t *testing.T) {
	dir := usersReadableDir(t)
	path := filepath.Join(dir, "crash.log")
	// openCrashLog sends this process's crash output to the file: back to standard error
	// before the folder goes
	t.Cleanup(stopCrashOutput)

	// made new
	f, err := openPrivate(path)
	if err != nil {
		t.Fatal(err)
	}
	f.Close()
	wantPrivate(t, path)
	os.Remove(path)

	// the check sees the folder's list on a file made the ordinary way
	if err := os.WriteFile(path, []byte("goroutine 1 [running]:\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	if ok, err := isPrivate(path); err != nil || ok {
		t.Fatalf("a file with the folder's list counted as private (%v)", err)
	}
	_, entries := daclOf(t, path)
	if !strings.Contains(strings.Join(entries, ","), sidUsers) {
		t.Fatalf("the test folder does not pass Users on: %v", entries)
	}

	// left from before: one clean (crash.log), one with an address and oversized (crash.log.1)
	big := strings.Repeat("goroutine 7 [running]:\n", maxCrashLogSize/23+10)
	if err := os.WriteFile(path, []byte(big), 0o600); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path+".1", []byte("panic: "+crashTestAddr+"\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	if err := openCrashLog(path); err != nil { // scrubs, moves the big one aside, opens a new one
		t.Fatal(err)
	}
	wantPrivate(t, path)
	wantPrivate(t, path+".1")
	if got, _ := os.ReadFile(path + ".1"); string(got) != big {
		t.Errorf("crash.log.1 is not the old crash.log: %d bytes", len(got))
	}

	// with logging off, leftovers with the folder's list are still scrubbed and made private
	stopCrashOutput()
	for _, p := range []string{path, path + ".1"} {
		os.Remove(p)
		if err := os.WriteFile(p, []byte("panic: "+crashTestAddr+"\n"), 0o600); err != nil {
			t.Fatal(err)
		}
	}
	if err := startCrashLog(path, false); err != nil {
		t.Fatal(err)
	}
	for _, p := range []string{path, path + ".1"} {
		wantPrivate(t, p)
		if got, _ := os.ReadFile(p); strings.Contains(string(got), crashTestAddr) || !strings.Contains(string(got), "panic:") {
			t.Errorf("%s with logging off: %q", filepath.Base(p), got)
		}
	}

	// an emptied leftover with the folder's list (a scrub that could only empty it) is made
	// again, private
	stopCrashOutput()
	os.Remove(path)
	if err := os.WriteFile(path, nil, 0o600); err != nil {
		t.Fatal(err)
	}
	if err := openCrashLog(path); err != nil {
		t.Fatal(err)
	}
	wantPrivate(t, path)
	entries2, _ := os.ReadDir(dir)
	if len(entries2) != 2 {
		t.Errorf("files left: %v", entries2)
	}
}
