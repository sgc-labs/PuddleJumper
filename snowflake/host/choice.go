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
// argument below) and deletes it when they continue (the Continue control), unless it holds the
// helper's word (resetText). It reads it as it starts, before any run: a host that finds it starts
// stopped and stays so. A Continue reads it again.
//
// The host makes the file itself in one case (PuddleJumper#317): the totals were lost (state.go)
// while a data limit is set. Nobody can then say how much of the month's limit is used, so sharing
// waits for the person, through every restart, until they start it, once. The file then holds the
// word lostText in place of a time. An older host and the app's helper read that as a stop with no
// time, so going back to an older version stays stopped, and removing sharing removes this file as
// before.
//
// The app's helper makes it with a word of its own, resetText, when the settings could not be read
// back: sharing would then run without the limits the person had set. That stop is not ended by a
// Continue. This host neither deletes the file nor writes over it while it says so (startHeld), and
// reads it at each Continue. The helper ends it, once somebody who may has saved the settings, by
// making the file an empty one, which is an ordinary stop: the next Continue starts sharing, with no
// restart of the service. So this program must not be released without that helper.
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

// lostText is what the file holds when the host made it because the totals were lost.
const lostText = "totals-lost\n"

// resetText is what the app's helper puts in the file when the settings could not be read back.
const resetText = "settings-reset\n"

var errSettingsReset = errors.New("the settings were reset and have not been saved since")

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
// file does not say, or says a time before 2026 or later than now). err is why it, or whether it
// says that the totals were lost, could not be told for certain; stopped is true then.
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

// stoppedForLost says whether the file that is there holds lostText.
func stoppedForLost(dataDir string) bool { return stopSays(dataDir, lostText) }

// stopSays says whether the file that is there holds this text. One that cannot be read is a stop
// all the same (readStopped); only the reason is not known then.
func stopSays(dataDir, text string) bool {
	path := stoppedPath(dataDir)
	fi, err := lstat(path)
	if err != nil || !fi.Mode().IsRegular() || fi.Size() != int64(len(text)) {
		return false
	}
	data, err := os.ReadFile(path)
	return err == nil && string(data) == text
}

// startHeld says why a start may not end the stop in the data folder: it says that the settings were
// reset, or it cannot be asked about or read, so that it may say so. nil is an ordinary stop, or none.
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
// written is not an error: one cut short reads as not known (stoppedFloor). A file that says the
// totals were lost keeps saying so: a stop on top of it changes nothing until sharing is started. One
// that says the settings were reset is never written over, by any of these (writeStop).
func writeStopped(dataDir string, since int64, fresh bool) error {
	return writeStop(dataDir, stopTime(since), fresh && !stoppedForLost(dataDir))
}

// writeStoppedAnew is writeStopped for a stop made while sharing was started: whatever a file that
// could not be deleted at that start says is over.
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

// writeStoppedLost is writeStopped for totals that were lost, over a stop of the person's too: that
// one stands as well, and what they are to know first is this. Here the word matters, not only the
// name: without it the damaged file must stay, so an error says that it is not there.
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
		if !fresh || !fi.Mode().IsRegular() || startHeld(dataDir) != nil {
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
	f.WriteString(text)
	err = fsync(f)
	if cerr := f.Close(); err == nil {
		err = cerr
	}
	return err
}

// clearStopped deletes the file. One that is not there is not an error. One that a start may not end
// stays, and the error says why.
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
