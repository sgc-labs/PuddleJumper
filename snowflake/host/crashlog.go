// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"errors"
	"fmt"
	"io"
	"math/rand/v2"
	"os"
	"path/filepath"
	"runtime/debug"
	"strconv"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil/safelog"
)

// The Go runtime prints a crash to standard error, which a service does not have, so
// debug.SetCrashOutput also sends a copy to data\crash.log. When the host starts, it scrubs
// crash.log and crash.log.1 and caps crash.log at maxCrashLogSize (256 KB).
// See docs/snowflake-host-design-notes.md, "Crash log".

const maxCrashLogSize = 256 * 1024

// maxCrashScrub is how much of a crash log is kept when it is scrubbed: its last 1 MB,
// four times the cap plus far more than one crash writes. The scrubber reads about 2 MB a
// second, so a start never waits long for it. A longer file loses everything before that,
// up to the first whole line (all of it, if that part has no newline), so nothing that was
// not scrubbed is kept.
const maxCrashScrub = 4 * maxCrashLogSize

// setCrashLog follows the KeepLogs setting: on, crash output goes to path as openCrashLog
// arranges; off, crash output goes to standard error only, and the runtime lets go of the file
// at once, so it can be deleted.
func setCrashLog(path string, keep bool) error {
	if keep {
		return openCrashLog(path)
	}
	return debug.SetCrashOutput(nil, debug.CrashOptions{})
}

// startCrashLog is what a start does with the crash logs. A reload that switches logging
// follows it (setCrashLog). With KeepLogs=0 no crash output goes to a file, but one left
// from before is still scrubbed and given the private list.
func startCrashLog(path string, keep bool) error {
	if keep {
		return openCrashLog(path)
	}
	return scrubCrashLogs(path)
}

// scrubCrashLogs scrubs crash.log and crash.log.1.
func scrubCrashLogs(path string) error {
	return errors.Join(scrubCrashLog(path), scrubCrashLog(path+".1"))
}

// openCrashLog scrubs the crash logs, moves one that is too big aside, and sends crash
// output to path.
func openCrashLog(path string) error {
	scrubErr := scrubCrashLogs(path)
	if st, err := os.Stat(path); err == nil && st.Size() > maxCrashLogSize {
		if err := os.Rename(path, path+".1"); err != nil {
			if err := os.Truncate(path, 0); err != nil {
				return errors.Join(scrubErr, err)
			}
		}
	}
	// a file that is there with another list (emptied when it could not be scrubbed) is
	// deleted, so the one crash output goes to is made private
	if private, err := isPrivate(path); err == nil && !private {
		if err := os.Remove(path); err != nil {
			return errors.Join(scrubErr, err)
		}
	} else if err != nil && !errors.Is(err, os.ErrNotExist) {
		return errors.Join(scrubErr, err)
	}
	f, err := openPrivate(path)
	if err != nil {
		return errors.Join(scrubErr, err)
	}
	// SetCrashOutput keeps its own duplicate of the handle, so f can be closed here
	err = debug.SetCrashOutput(f, debug.CrashOptions{})
	return errors.Join(scrubErr, err, f.Close())
}

// scrubCrashLog replaces the addresses in the crash log at path with [scrubbed], through a
// temporary file and a rename, and keeps only its last maxCrashScrub bytes. A missing file
// is fine, and a short clean one with the private list is left as it is. If the scrubbed
// text cannot be written, the file is emptied rather than left raw.
func scrubCrashLog(path string) error {
	data, cut, err := readTail(path, maxCrashScrub)
	if errors.Is(err, os.ErrNotExist) {
		return nil
	}
	if err == nil {
		if cut {
			// the first line may have lost its start, and an address with it: drop it. With
			// no newline the whole tail is that line, so nothing is kept
			if i := bytes.IndexByte(data, '\n'); i >= 0 {
				data = data[i+1:]
			} else {
				data = nil
			}
		}
		clean := safelog.Scrub(data)
		if !cut && bytes.Equal(clean, data) {
			if private, perr := isPrivate(path); perr == nil && private {
				return nil
			}
		}
		if err = writeReplace(path, clean); err == nil {
			return nil
		}
	}
	if terr := os.Truncate(path, 0); terr != nil {
		return fmt.Errorf("crash log %s could not be scrubbed or emptied: %w", filepath.Base(path), errors.Join(err, terr))
	}
	return fmt.Errorf("crash log %s could not be scrubbed and was emptied: %w", filepath.Base(path), err)
}

// readTail reads the last limit bytes of path, and says whether anything before them was
// left out.
func readTail(path string, limit int64) ([]byte, bool, error) {
	f, err := os.Open(path)
	if err != nil {
		return nil, false, err
	}
	defer f.Close()
	st, err := f.Stat()
	if err != nil {
		return nil, false, err
	}
	cut := st.Size() > limit
	if cut {
		if _, err := f.Seek(st.Size()-limit, io.SeekStart); err != nil {
			return nil, false, err
		}
	}
	data, err := io.ReadAll(io.LimitReader(f, limit))
	return data, cut, err
}

// writeReplace writes data to path through a temporary file in the same folder, made with
// the crash logs' own list (crashacl_windows.go), which the rename keeps.
func writeReplace(path string, data []byte) error {
	var tmp *os.File
	var name string
	var err error
	for range 100 {
		name = filepath.Join(filepath.Dir(path), ".crash-"+strconv.FormatUint(rand.Uint64(), 36)+".tmp")
		if tmp, err = createPrivateNew(name); !errors.Is(err, os.ErrExist) {
			break
		}
	}
	if err != nil {
		return err
	}
	_, err = tmp.Write(data)
	if err == nil {
		err = tmp.Sync()
	}
	if cerr := tmp.Close(); err == nil {
		err = cerr
	}
	if err == nil {
		err = os.Rename(name, path)
	}
	if err != nil {
		os.Remove(name)
	}
	return err
}
