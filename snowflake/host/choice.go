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

// The person's Stop sharing outlasts the process (PuddleJumper#278).
//
// The choice is one file in the data folder, stopped. That the name is there is the whole
// state: sharing is stopped. What is in it is only when (unix seconds), and may be nothing.
// The host makes it when the person pauses (the service's Pause control, or the start
// argument below) and deletes it when they continue (the Continue control). It reads it once,
// as it starts, before any run: a host that finds it starts stopped and stays so.
//
// Who can change it is who can change the file or send those controls. The data folder lets
// only this service, administrators and SYSTEM write; the one account that may see sharing's
// numbers can read it, and nobody else can. The controls and a start are for administrators,
// SYSTEM, that account and everyone signed in at the PC (the app's ServiceSddl). So a program
// that runs as none of these can neither stop sharing for good nor start it again.
//
// Every doubt is read as stopped: a name that is there and is not a file, a file that cannot
// be read, a folder that cannot be asked. A host that shares when the person said stop is the
// failure that matters; one that stays stopped says so on its status page and waits for them.
//
// IPv4 and IPv6 are the same here: a stopped host starts no proxy run, and a run is the only
// thing in this program that connects to anywhere but this PC, over either (the status page
// listens on the IPv4 loopback address only). So there is no address family to treat apart
// (TestAStoppedHostStartsNoRun).

// stoppedName is the file's name in the data folder. The app and its elevated helper know it
// too (the helper makes it before an update starts a host that should come up stopped).
const stoppedName = "stopped"

// startStoppedArg is the one start argument the service takes: the person stopped sharing
// while the service was not running, so there was nothing to pause. It can only turn sharing
// off; any other argument is ignored.
const startStoppedArg = "stopped"

// maxStoppedSize is more than a time in seconds needs; a longer file's time is not read.
const maxStoppedSize = 32

// stoppedFloor is 1 January 2026 (UTC), before this program could keep a stop. An earlier time
// in the file is not a time: a write cut short leaves the first digits of one, which read as
// a year long past.
const stoppedFloor = 1767225600

// dataDirOf is the data folder of the host whose settings file is confPath.
func dataDirOf(confPath string) string { return filepath.Join(filepath.Dir(confPath), "data") }

func stoppedPath(dataDir string) string { return filepath.Join(dataDir, stoppedName) }

// lstat asks Windows about the name, openStopped makes or opens the file, and fsync has Windows
// write a file to the disk (the tests put a refusal in their place). Lstat, not Stat: a link that leads nowhere is still a name
// that is there.
var (
	lstat       = os.Lstat
	openStopped = os.OpenFile
	fsync       = func(f *os.File) error { return f.Sync() }
)

// readStopped says whether the person stopped sharing, and when (unix seconds; 0 when the
// file does not say, or says a time before 2026 or later than now). err is why it could not
// be told for certain; stopped is true then.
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
	if err != nil {
		return true, 0, nil // it is there: only the time is not known
	}
	n, err := strconv.ParseInt(strings.TrimSpace(string(data)), 10, 64)
	if err != nil || n < stoppedFloor || n > now.Unix() {
		return true, 0, nil
	}
	return true, n, nil
}

// writeStopped makes the file, if it is not there, and has Windows write it to the disk
// before it returns. The file is made under its own name, not written beside and renamed:
// the name is the state, and an empty file is made even on a full disk. Nothing here ever
// takes the name away: a file that could not be written to the disk stays, and the error
// says so, so that the next try has it written.
//
// The time goes into a file this call makes, and into one that is there when fresh is true:
// a stop the person has just made, over a file an earlier start could not delete or an
// earlier try could not have written to the disk. Otherwise a file that is there is left as
// it is, with its time: the name is there, which is the state. So is a name that is not a
// file, and a file that cannot be opened to take a new time. A time that could not be
// written is not an error: one cut short reads as not known (stoppedFloor).
func writeStopped(dataDir string, since int64, fresh bool) error {
	path := stoppedPath(dataDir)
	flags := os.O_WRONLY | os.O_CREATE | os.O_EXCL
	there := false
	if fi, err := lstat(path); err == nil {
		if !fresh || !fi.Mode().IsRegular() {
			return nil
		}
		there, flags = true, os.O_WRONLY|os.O_TRUNC
	}
	f, err := openStopped(path, flags, 0o640)
	if err != nil {
		if there {
			return nil
		}
		return err
	}
	if since > 0 {
		f.WriteString(strconv.FormatInt(since, 10) + "\n")
	}
	err = fsync(f)
	if cerr := f.Close(); err == nil {
		err = cerr
	}
	return err
}

// clearStopped deletes the file. One that is not there is not an error.
func clearStopped(dataDir string) error {
	err := os.Remove(stoppedPath(dataDir))
	if errors.Is(err, fs.ErrNotExist) {
		return nil
	}
	return err
}
