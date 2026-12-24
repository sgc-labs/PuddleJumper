// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

// What a host that died in the middle of a write left is gone after the next start, and nothing else.
func TestLeftoversOfAWriteAreCleared(t *testing.T) {
	logTo(t)
	dir := t.TempDir()
	data := dataOf(t, dir)
	for _, first := range leftoverNames {
		put(t, filepath.Join(data, first+"123.tmp"), "{")
	}
	stay := []string{"notes.tmp", ".state-123.txt", ".other-1.tmp", "state.json.bad"}
	for _, name := range stay {
		put(t, filepath.Join(data, name), "x")
	}
	if err := os.Mkdir(filepath.Join(data, ".state-folder.tmp"), 0o700); err != nil {
		t.Fatal(err)
	}
	_, stop := newTestHost(t, dir)
	stop()
	for _, first := range leftoverNames {
		if left, _ := filepath.Glob(filepath.Join(data, first+"*.tmp")); len(left) > 0 && filepath.Base(left[0]) != ".state-folder.tmp" {
			t.Errorf("left: %v", left)
		}
	}
	for _, name := range append(stay, ".state-folder.tmp") {
		if _, err := os.Stat(filepath.Join(data, name)); err != nil {
			t.Error(err)
		}
	}
}

// Every passing name in the program is one that is cleared.
func TestEveryPassingNameIsCleared(t *testing.T) {
	files, err := filepath.Glob("*.go")
	if err != nil {
		t.Fatal(err)
	}
	found := 0
	for _, f := range files {
		if strings.HasSuffix(f, "_test.go") {
			continue
		}
		text, err := os.ReadFile(f)
		if err != nil {
			t.Fatal(err)
		}
		for _, part := range strings.Split(string(text), `"`) {
			first, passing := strings.CutSuffix(part, "*.tmp")
			if !passing {
				continue
			}
			found++
			known := false
			for _, name := range leftoverNames {
				known = known || name == first
			}
			if !known {
				t.Errorf("%s writes under %s, which is never cleared", f, part)
			}
		}
	}
	if found < 5 {
		t.Fatalf("found %d passing names: does this test still look for the right thing?", found)
	}
}
