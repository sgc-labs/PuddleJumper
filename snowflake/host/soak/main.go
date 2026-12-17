// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

// soak runs the built sgc-snowflake.exe for hours or days against a broker, a relay, a STUN
// server and people, all on this PC. It writes the program's memory, handles, threads and
// goroutines to a CSV file every minute by default (-every), and reports whether any of them
// climbs. docs\dev\soak.md says how to run it and what its numbers mean.
//
//	soak run   -out <new folder> -exe <sgc-snowflake.exe> -sums <SHA256SUMS> -geoip <folder> [...]
//	soak check [-settle 1h] [-block 0] <folder>
//	soak forget <folder>     (after a run that was killed)
//
// "run" copies the program and itself into the folder, then starts itself there again as
// "inside", in a Windows AppContainer with no capabilities. Windows then refuses every packet
// to any address except the container's own loopback, whatever the program asks for (see
// contain.go). The program under test is a child of "inside", so it runs in the same container.
package main

import (
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"io"
	"os"
	"os/signal"
	"path/filepath"
	"runtime"
	"strings"
	"time"
)

const exeName = "sgc-snowflake.exe"

// settings is what a run was asked to do; run.json keeps it beside the results.
type settings struct {
	People    int           `json:"people"`
	For       time.Duration `json:"for"`
	Cycle     time.Duration `json:"cycle"`
	Every     time.Duration `json:"every"`
	Profile   string        `json:"profile"`
	GeoIP     bool          `json:"geoip"`
	Seed      uint64        `json:"seed"`
	ExeSHA    string        `json:"exeSha256"`
	Started   time.Time     `json:"started"`
	Container string        `json:"container"`
}

func main() {
	if len(os.Args) < 2 {
		usage()
	}
	var err error
	code := 0
	switch os.Args[1] {
	case "run":
		code, err = run(os.Args[2:])
	case "inside":
		err = inside(os.Args[2:])
	case "forget":
		var s settings
		if len(os.Args) != 3 {
			usage()
		}
		if err = readJSON(filepath.Join(os.Args[2], "run.json"), &s); err == nil {
			err = forgetContainer(s.Container)
		}
	case "check":
		code, err = checkCommand(os.Args[2:])
	default:
		usage()
	}
	if err != nil {
		fmt.Fprintln(os.Stderr, "soak:", err)
		os.Exit(exitInvalid)
	}
	os.Exit(code)
}

func usage() {
	fmt.Fprintln(os.Stderr, "usage: soak run -out <folder> -exe <sgc-snowflake.exe> -sums <SHA256SUMS> [options]\n"+
		"       soak check [-settle 1h] [-block 0] <folder>\n"+
		"       soak forget <folder>     (after a run that was killed)")
	os.Exit(exitInvalid)
}

func run(args []string) (int, error) {
	fs := flag.NewFlagSet("run", flag.ExitOnError)
	out := fs.String("out", "", "the folder for the results: new, or empty")
	exe := fs.String("exe", "", "the built sgc-snowflake.exe")
	sums := fs.String("sums", "", "SHA256SUMS, which the program must match")
	geoip := fs.String("geoip", "", "the folder with geoip and geoip6 (assets\\geoip); empty runs without country lists")
	people := fs.Int("people", 10, "people at once, 1 to 200 (the program's Capacity)")
	length := fs.Duration("for", 72*time.Hour, "how long to run")
	cycle := fs.Duration("cycle", time.Hour, "how long one round of busy, quiet, silent and down takes (mixed profile)")
	every := fs.Duration("every", time.Minute, "how often to record")
	profile := fs.String("profile", "mixed", "mixed, busy, quiet, silent or flapping")
	seed := fs.Uint64("seed", uint64(time.Now().UnixNano()), "the seed of the people's random choices")
	fs.Parse(args)
	switch {
	case fs.NArg() > 0:
		return exitInvalid, fmt.Errorf("unexpected arguments: %s", strings.Join(fs.Args(), " "))
	case *out == "" || *exe == "" || *sums == "":
		return exitInvalid, errors.New("-out, -exe and -sums are needed")
	case *people < 1 || *people > 200:
		return exitInvalid, errors.New("-people must be 1 to 200")
	case *every < time.Second || *cycle < 12*time.Second || *length < *every:
		return exitInvalid, errors.New("-every must be at least 1s, -cycle at least 12s, and -for at least -every")
	case !knownProfile(*profile):
		return exitInvalid, fmt.Errorf("-profile %s is not one of mixed, busy, quiet, silent, flapping", *profile)
	}
	folder, err := filepath.Abs(*out)
	if err != nil {
		return exitInvalid, err
	}
	sum, err := pinnedSum(*exe, *sums)
	if err != nil {
		return exitInvalid, err
	}
	if err := os.MkdirAll(folder, 0o755); err != nil {
		return exitInvalid, err
	}
	if left, err := os.ReadDir(folder); err != nil || len(left) > 0 {
		return exitInvalid, fmt.Errorf("%s is not empty (or cannot be read): give a new folder", folder)
	}

	c, err := newContainer()
	if err != nil {
		return exitInvalid, err
	}
	defer func() {
		if err := forgetContainer(c.name); err != nil {
			fmt.Fprintln(os.Stderr, "soak: the container stays registered:", err)
		}
	}()
	if err := c.grant(folder); err != nil {
		return exitInvalid, fmt.Errorf("giving the container its folder: %w", err)
	}
	s := settings{People: *people, For: *length, Cycle: *cycle, Every: *every, Profile: *profile, GeoIP: *geoip != "",
		Seed: *seed, ExeSHA: sum, Started: time.Now().UTC(), Container: c.name}
	program := filepath.Join(folder, "program")
	if err := os.Mkdir(program, 0o755); err != nil {
		return exitInvalid, err
	}
	self, err := os.Executable()
	if err != nil {
		return exitInvalid, err
	}
	copies := [][2]string{{self, "soak.exe"}, {*exe, exeName}}
	if s.GeoIP {
		copies = append(copies, [2]string{filepath.Join(*geoip, "geoip"), "geoip"}, [2]string{filepath.Join(*geoip, "geoip6"), "geoip6"})
	}
	for _, p := range copies {
		if err := copyFile(p[0], filepath.Join(program, p[1])); err != nil {
			return exitInvalid, err
		}
	}
	// the bytes that will run, not the ones that were there before the copy
	if got, err := fileSum(filepath.Join(program, exeName)); err != nil || got != sum {
		return exitInvalid, fmt.Errorf("the copy of %s is not the pinned program", exeName)
	}
	data, _ := json.MarshalIndent(s, "", "  ")
	if err := os.WriteFile(filepath.Join(folder, "run.json"), append(data, '\n'), 0o644); err != nil {
		return exitInvalid, err
	}
	fmt.Printf("Soaking %s (%s...) with %d people, profile %s, for %v.\nResults: %s\nTo stop early and cleanly, create a file named stop in that folder.\n",
		exeName, sum[:12], s.People, s.Profile, s.For, folder)

	defer keepAwake()()
	logFile, err := os.Create(filepath.Join(folder, "soak.log"))
	if err != nil {
		return exitInvalid, err
	}
	defer logFile.Close()
	p, err := c.start(filepath.Join(program, "soak.exe"), []string{"inside", "-folder", folder}, program, filepath.Join(folder, "tmp"), logFile)
	if err != nil {
		return exitInvalid, fmt.Errorf("starting in the container: %w", err)
	}
	defer p.close()
	w, err := newWatch(filepath.Join(folder, "connections.csv"))
	if err != nil {
		return exitInvalid, err
	}
	defer w.close()
	interrupt := make(chan os.Signal, 1)
	signal.Notify(interrupt, os.Interrupt)
	tick := time.NewTicker(time.Second)
	defer tick.Stop()
	for running := true; running; {
		select {
		case <-interrupt:
			fmt.Println("Stopping...")
			os.WriteFile(filepath.Join(folder, "stop"), nil, 0o644)
		case <-p.done:
			running = false
		case <-tick.C:
			pids, err := p.pids()
			if err == nil {
				err = w.look(pids)
			}
			if err != nil {
				w.failed(err)
			}
		}
	}
	if err := w.finish(filepath.Join(folder, "network.json")); err != nil {
		return exitInvalid, err
	}
	if p.code != 0 {
		return exitInvalid, fmt.Errorf("the run ended with code %d; see %s", p.code, filepath.Join(folder, "soak.log"))
	}
	return checkFolder(folder, checkOptions{Settle: time.Hour}, os.Stdout)
}

// pinnedSum returns exe's SHA-256, which must be the one sums pins for sgc-snowflake.exe.
func pinnedSum(exe, sums string) (string, error) {
	got, err := fileSum(exe)
	if err != nil {
		return "", err
	}
	data, err := os.ReadFile(sums)
	if err != nil {
		return "", err
	}
	for _, line := range strings.Split(string(data), "\n") {
		if f := strings.Fields(line); len(f) == 2 && f[1] == exeName {
			if f[0] != got {
				return "", fmt.Errorf("%s has SHA-256 %s, not the pinned %s: build it with snowflake\\build.ps1", exe, got, f[0])
			}
			return got, nil
		}
	}
	return "", fmt.Errorf("%s does not name %s", sums, exeName)
}

func fileSum(path string) (string, error) {
	f, err := os.Open(path)
	if err != nil {
		return "", err
	}
	defer f.Close()
	h := sha256.New()
	if _, err := io.Copy(h, f); err != nil {
		return "", err
	}
	return hex.EncodeToString(h.Sum(nil)), nil
}

func copyFile(from, to string) error {
	in, err := os.Open(from)
	if err != nil {
		return err
	}
	defer in.Close()
	out, err := os.OpenFile(to, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if err != nil {
		return err
	}
	if _, err := io.Copy(out, in); err != nil {
		out.Close()
		return err
	}
	return out.Close()
}

// keepAwake asks Windows not to sleep while the run lasts; the screen may still turn off.
func keepAwake() (release func()) {
	const continuous, systemRequired = 0x80000000, 0x00000001
	runtime.LockOSThread() // the request is the thread's
	procSetThreadExecutionState.Call(continuous | systemRequired)
	return func() {
		procSetThreadExecutionState.Call(continuous)
		runtime.UnlockOSThread()
	}
}
