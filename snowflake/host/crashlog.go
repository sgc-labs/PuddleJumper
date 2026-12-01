// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"runtime/debug"
)

// A crash (an unrecovered panic, in the host or in the library, such as "duplicate calls
// to tokens.ret()") is printed by the Go runtime to standard error, which a service does
// not have. debug.SetCrashOutput sends a copy to data\crash.log as well, so a crash leaves
// a trace that the service's failure actions do not wipe.
//
// The runtime writes only the crashing goroutine by default (GOTRACEBACK=single), a few KB.
// The file is capped when the host starts: past maxCrashLogSize it becomes crash.log.1,
// replacing the older one, so at most two files of about that size are kept. Nothing but
// crash output is written to it, so an empty or missing file means no crash.

const maxCrashLogSize = 256 * 1024

// openCrashLog sends crash output to path, after moving a file that is too big aside.
func openCrashLog(path string) error {
	if st, err := os.Stat(path); err == nil && st.Size() > maxCrashLogSize {
		if err := os.Rename(path, path+".1"); err != nil {
			if err := os.Truncate(path, 0); err != nil {
				return err
			}
		}
	}
	f, err := os.OpenFile(path, os.O_CREATE|os.O_WRONLY|os.O_APPEND, 0o640)
	if err != nil {
		return err
	}
	// SetCrashOutput keeps its own duplicate of the handle, so f can be closed here
	defer f.Close()
	return debug.SetCrashOutput(f, debug.CrashOptions{})
}
