// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"path/filepath"
	"strings"
)

// leftoverNames begin the names of the temporary files (writeReplacing, writeReplace). All end in .tmp.
var leftoverNames = []string{".state-", ".totals-since-", ".past-months-", ".past-days-", ".status-key-", ".crash-"}

// clearLeftovers deletes the temporary files of a host that ended in the middle of a write. Call it
// before anything is written to the folder.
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
