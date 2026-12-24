// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"path/filepath"
	"strings"
)

// leftoverNames are the first parts of the passing names the host writes its files under before each
// takes its own (writeReplacing, writeReplace); all end in .tmp.
var leftoverNames = []string{".state-", ".totals-since-", ".past-months-", ".past-days-", ".status-key-", ".crash-"}

// clearLeftovers deletes the passing files that a host which ended in the middle of a write left in
// the data folder. Call it before anything is written there. One that cannot be deleted does no harm
// and waits for the next start.
func clearLeftovers(dataDir string) {
	files, err := os.ReadDir(dataDir)
	if err != nil {
		return
	}
	for _, f := range files {
		name := f.Name()
		if !f.Type().IsRegular() || !strings.HasSuffix(name, ".tmp") {
			continue
		}
		for _, first := range leftoverNames {
			if strings.HasPrefix(name, first) {
				os.Remove(filepath.Join(dataDir, name))
				break
			}
		}
	}
}
