// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"io/fs"
	"os"
	"path/filepath"
	"strconv"
	"strings"
	"time"
)

// The person's Stop sharing outlasts the process as one file in the data folder. That its name is there is the whole
// state: sharing is stopped. In it is when that was, or a word for why (lostText, resetText), or nothing.
// Every doubt is read as stopped: a host that shares when the person said stop is the failure that matters.

// stoppedName is known to the app and its elevated helper too.
const stoppedName = "stopped"

// startStoppedArg says that the person stopped sharing while the service was not running. It can only turn sharing off.
const startStoppedArg = "stopped"

// lostText is in a file that the host made because the totals were lost.
const lostText = "totals-lost\n"

// resetText is the app helper's, for settings that could not be read back. Only the helper ends that stop, not a Continue.
const resetText = "settings-reset\n"

var errSettingsReset = errors.New("the settings were reset and have not been saved since")

// maxStoppedSize is more than a time needs. A longer file's time is not read.
const maxStoppedSize = 32

// stoppedFloor is 1 January 2026 (UTC), before any stop was kept: an earlier time is what a write cut short left of one.
const stoppedFloor = 1767225600

func dataDirOf(confPath string) string { return filepath.Join(filepath.Dir(confPath), "data") }

func stoppedPath(dataDir string) string { return filepath.Join(dataDir, stoppedName) }

// The tests replace these. Lstat, not Stat: a link that leads nowhere is still a name that is there.
var (
	lstat       = os.Lstat
	openStopped = os.OpenFile
	fsync       = func(f *os.File) error { return f.Sync() }
)

// readStopped says whether the person stopped sharing, and when (unix seconds, 0 for not known).
// An error means that it could not tell for certain; stopped is true then.
func readStopped(dataDir string, now time.Time) (stopped bool, since int64, err error) {
	path := stoppedPath(dataDir)
	fi, err := lstat(path)
	if errors.Is(err, fs.ErrNotExist) {
		return false, 0, nil
	}
	if err != nil {
		return true, 0, err
	}
	if !fi.Mode().IsRegular() || fi.Size() == 0 || fi.Size() > maxStoppedSize {
		return true, 0, nil
	}
	data, err := os.ReadFile(path)
	if err != nil && fi.Size() == int64(len(lostText)) {
		return true, 0, err // it may say why sharing waits, so it is asked again
	}
	if err != nil {
		return true, 0, nil // it is there: only the time is not known
	}
	n, err := strconv.ParseInt(strings.TrimSpace(string(data)), 10, 64)
	if err != nil || n < stoppedFloor || n > now.Unix() {
		return true, 0, nil
	}
	return true, n, nil
}

func stoppedForLost(dataDir string) bool { return stopSays(dataDir, lostText) }

// stopSays is false for a file that cannot be read: that is a stop all the same (readStopped), for a reason not known.
func stopSays(dataDir, text string) bool {
	path := stoppedPath(dataDir)
	fi, err := lstat(path)
	if err != nil || !fi.Mode().IsRegular() || fi.Size() != int64(len(text)) {
		return false
	}
	data, err := os.ReadFile(path)
	return err == nil && string(data) == text
}

// startHeld says why a start may not end the stop: the settings were reset, or the file may say so and cannot be read.
func startHeld(dataDir string) error {
	path := stoppedPath(dataDir)
	fi, err := lstat(path)
	if errors.Is(err, fs.ErrNotExist) {
		return nil
	}
	if err != nil {
		return err
	}
	if !fi.Mode().IsRegular() || fi.Size() != int64(len(resetText)) {
		return nil
	}
	data, err := os.ReadFile(path)
	if errors.Is(err, fs.ErrNotExist) {
		return nil
	}
	if err != nil {
		return err
	}
	if string(data) == resetText {
		return errSettingsReset
	}
	return nil
}

// writeStopped makes the file under its own name, not beside it and renamed: an empty one can be made even on a full disk.
// With fresh, a file that is there takes the new time, unless it says that the totals were lost.
func writeStopped(dataDir string, since int64, fresh bool) error {
	return writeStop(dataDir, stopTime(since), fresh && !stoppedForLost(dataDir))
}

// writeStoppedAnew is for a stop made while sharing was started: what a file left behind says of lost totals is over.
func writeStoppedAnew(dataDir string, since int64, fresh bool) error {
	return writeStop(dataDir, stopTime(since), fresh)
}

func stopTime(since int64) string {
	if since > 0 {
		return strconv.FormatInt(since, 10) + "\n"
	}
	return ""
}

var errLostNotKept = errors.New("why sharing waits could not be written")

// writeStoppedLost needs the word in the file, not only the name: the damaged totals file has to stay until it is there.
func writeStoppedLost(dataDir string) error {
	if stoppedForLost(dataDir) {
		return nil
	}
	if err := writeStop(dataDir, lostText, true); err != nil {
		return err
	}
	if !stoppedForLost(dataDir) {
		return errLostNotKept
	}
	return nil
}

func writeStop(dataDir, text string, fresh bool) error {
	path := stoppedPath(dataDir)
	flags := os.O_WRONLY | os.O_CREATE | os.O_EXCL
	there := false
	if fi, err := lstat(path); err == nil {
		// a file that says the settings were reset is never written over
		if !fresh || !fi.Mode().IsRegular() || startHeld(dataDir) != nil {
			return nil
		}
		there, flags = true, os.O_WRONLY|os.O_TRUNC
	}
	f, err := openStopped(path, flags, 0o640)
	if err != nil {
		if there {
			return nil // the name is there, which is the state
		}
		return err
	}
	f.WriteString(text) // no error to report: a time cut short reads as not known (stoppedFloor)
	err = fsync(f)
	if cerr := f.Close(); err == nil {
		err = cerr
	}
	return err
}

// clearStopped fails on a file that a start may not end (startHeld). One that is not there is no error.
func clearStopped(dataDir string) error {
	if err := startHeld(dataDir); err != nil {
		return err
	}
	err := os.Remove(stoppedPath(dataDir))
	if errors.Is(err, fs.ErrNotExist) {
		return nil
	}
	return err
}
