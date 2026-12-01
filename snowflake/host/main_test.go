// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"strings"
	"testing"
)

// pion's lines reach the log one by one, long ones cut, the rest of them still read, and
// the last line even without a line break.
func TestForwardLines(t *testing.T) {
	long := strings.Repeat("y", 10000)
	in := "ice ERROR: 2026/12/02 10:00:00 one\r\n\n" + long + "\nsctp WARNING: two\nlast"
	var got []string
	forwardLines(strings.NewReader(in), func(s string) { got = append(got, s) })
	want := []string{"ice ERROR: 2026/12/02 10:00:00 one", long[:maxLogLineLen], "sctp WARNING: two", "last"}
	if len(got) != len(want) {
		t.Fatalf("got %d lines, want %d: %q", len(got), len(want), got)
	}
	for i := range want {
		if got[i] != want[i] {
			t.Errorf("line %d: %.60q, want %.60q", i, got[i], want[i])
		}
	}
}
