// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// midway-snowflake runs the Tor Project's Snowflake proxy library (proxy/lib, BSD-3-Clause,
// used unchanged as a module) as a Windows service for Midway. It replaces only upstream's
// proxy/main.go (see UPSTREAM.txt): a service or console program, a strict config file in
// place of flags, a metrics page on 127.0.0.1 only, a capped log, the data cap and pause on
// battery.
//
//	midway-snowflake.exe [-config <path>]            run by the service manager
//	midway-snowflake.exe -console [-config <path>]   run in a terminal (tests, debugging)
//
// In console mode, typing pause, continue, reload or stop does what the service controls
// do; Ctrl+C stops.
package main

import (
	"bufio"
	"flag"
	"fmt"
	"io"
	"log"
	"os"
	"os/signal"
	"path/filepath"
	"strings"
)

func main() {
	console := flag.Bool("console", false, "run in this terminal instead of as a service")
	conf := flag.String("config", "", "the configuration file (default: snowflake.conf beside the program)")
	flag.Parse()
	if flag.NArg() > 0 {
		fmt.Fprintln(os.Stderr, "unexpected arguments:", strings.Join(flag.Args(), " "))
		os.Exit(2)
	}
	path := *conf
	if path == "" {
		exe, err := os.Executable()
		if err != nil {
			fmt.Fprintln(os.Stderr, err)
			os.Exit(1)
		}
		path = filepath.Join(filepath.Dir(exe), "snowflake.conf")
	}
	if p, err := filepath.Abs(path); err == nil {
		path = p
	}
	if !*console {
		if ok, code := runAsService(path); ok {
			os.Exit(code)
		}
		fmt.Fprintln(os.Stderr, "midway-snowflake runs as a Windows service; use -console to run it in a terminal.")
		os.Exit(2)
	}
	os.Exit(runConsole(path))
}

// startHost is NewHost for the service and the console program. It also keeps crash
// output in data\crash.log (crashlog.go), scrubbing the addresses already in it first,
// and sends pion's own log lines into the host's log, where addresses are scrubbed: pion
// writes them to standard error, which in a terminal shows them unscrubbed and in a
// service goes nowhere. The tests call NewHost.
func startHost(path string, console io.Writer) (*Host, error) {
	h, err := NewHost(path, console)
	if err != nil {
		return nil, err
	}
	crashPath := filepath.Join(h.dataDir, "crash.log")
	// With KeepLogs=0 the crash log is not opened, and not scrubbed either (a file left from
	// before is the person's to delete); a reload that switches logging follows it.
	if h.cfg.KeepLogs {
		if err := openCrashLog(crashPath); err != nil {
			log.Printf("host: crash.log: %v", err)
		}
	}
	h.onKeepLogs = func(keep bool) {
		if err := setCrashLog(crashPath, keep); err != nil {
			log.Printf("host: crash.log: %v", err)
		}
	}
	if err := capturePionLog(); err != nil {
		log.Printf("host: pion's log lines cannot be kept: %v", err)
	}
	return h, nil
}

// capturePionLog replaces os.Stderr with a pipe whose lines go to the log. pion's default
// logger takes os.Stderr when each peer connection is made, which is after this.
func capturePionLog() error {
	r, w, err := os.Pipe()
	if err != nil {
		return err
	}
	os.Stderr = w
	go forwardLines(r, func(line string) { log.Print("pion: " + line) })
	return nil
}

// forwardLines passes each line of r to emit, cut to maxLogLineLen, until r ends. It keeps
// reading whatever the lines hold, so a writer to the pipe is never blocked by it.
func forwardLines(r io.Reader, emit func(string)) {
	br := bufio.NewReaderSize(r, 4096)
	for {
		var b []byte
		var err error
		for {
			var frag []byte
			frag, err = br.ReadSlice('\n')
			if room := maxLogLineLen - len(b); room > 0 {
				b = append(b, frag[:min(len(frag), room)]...)
			}
			if err != bufio.ErrBufferFull {
				break
			}
		}
		if line := strings.TrimRight(string(b), "\r\n"); line != "" {
			emit(line)
		}
		if err != nil {
			return
		}
	}
}

func runConsole(path string) int {
	con := os.Stderr // the terminal; os.Stderr becomes pion's pipe in startHost
	h, err := startHost(path, con)
	if err != nil {
		fmt.Fprintln(con, err)
		return 1
	}
	sig := make(chan os.Signal, 1)
	signal.Notify(sig, os.Interrupt)
	go func() {
		<-sig
		h.Control("stop")
	}()
	go func() {
		in := bufio.NewScanner(os.Stdin)
		for in.Scan() {
			// a .NET parent writes a UTF-8 byte-order mark before its first line
			switch c := strings.TrimSpace(strings.TrimPrefix(in.Text(), string(rune(0xFEFF)))); c {
			case "pause", "continue", "reload", "stop":
				h.Control(c)
			case "":
			default:
				fmt.Fprintln(con, "commands: pause, continue, reload, stop")
			}
		}
	}()
	return h.Run()
}
