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

// A service has no standard error, so crash output also goes to data\crash.log. It can hold addresses,
// and nothing can scrub it as it is written: the next start does, and caps the file.
// See docs/snowflake-host-design-notes.md, "Crash log".

const maxCrashLogSize = 256 * 1024

// maxCrashScrub is how much of a crash log's end is scrubbed and kept. The scrubber reads about 2 MB a
// second, so a start never waits long for it.
const maxCrashScrub = 4 * maxCrashLogSize

// setCrashLog with keep off makes the runtime let go of the file at once, so that it can be deleted.
func setCrashLog(path string, keep bool) error {
	if keep {
		return openCrashLog(path)
	}
	return debug.SetCrashOutput(nil, debug.CrashOptions{})
}

// startCrashLog scrubs what is left from before even with keep off.
func startCrashLog(path string, keep bool) error {
	if keep {
		return openCrashLog(path)
	}
	return scrubCrashLogs(path)
}

func scrubCrashLogs(path string) error {
	return errors.Join(scrubCrashLog(path), scrubCrashLog(path+".1"))
}

// openCrashLog scrubs the crash logs, moves one that is too big aside, and sends crash output to path.
func openCrashLog(path string) error {
	scrubErr := scrubCrashLogs(path)
	if st, err := os.Stat(path); err == nil && st.Size() > maxCrashLogSize {
		if err := os.Rename(path, path+".1"); err != nil {
			if err := os.Truncate(path, 0); err != nil {
				return errors.Join(scrubErr, err)
			}
		}
	}
	// a file with another access list is deleted, so that the one crash output goes to is made private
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

// scrubCrashLog replaces the addresses in a crash log and keeps only its end. If the scrubbed text cannot
// be written, the file is emptied rather than left raw.
func scrubCrashLog(path string) error {
	data, cut, err := readTail(path, maxCrashScrub)
	if errors.Is(err, os.ErrNotExist) {
		return nil
	}
	if err == nil {
		if cut {
			// the first line may have lost its start, and the scrubber would miss an address cut in two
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

// readTail reads the last limit bytes of path, and says whether anything before them was left out.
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

// writeReplace is writeReplacing with the crash logs' own access list, which the rename keeps.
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
