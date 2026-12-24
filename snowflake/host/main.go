// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// sgc-snowflake runs the Tor Project's Snowflake proxy library, unchanged, as a Windows service for Puddle Jumper.
// It replaces only upstream's proxy/main.go (see UPSTREAM.txt).
//
//	sgc-snowflake.exe [-config <path>]            run by the service manager
//	sgc-snowflake.exe -console [-config <path>]   run in a terminal: type pause, continue, reload or stop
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
		fmt.Fprintln(os.Stderr, "sgc-snowflake runs as a Windows service; use -console to run it in a terminal.")
		os.Exit(2)
	}
	os.Exit(runConsole(path))
}

// startHost is NewHost with the crash log, and with pion's log lines, which a terminal would otherwise show unscrubbed.
func startHost(path string, console io.Writer) (*Host, error) {
	h, err := NewHost(path, console)
	if err != nil {
		return nil, err
	}
	crashPath := filepath.Join(h.dataDir, "crash.log")
	if err := startCrashLog(crashPath, h.cfg.KeepLogs); err != nil {
		log.Printf("host: crash.log: %v", err)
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

// capturePionLog comes before any run: pion's default logger takes os.Stderr when a peer connection is made.
func capturePionLog() error {
	r, w, err := os.Pipe()
	if err != nil {
		return err
	}
	os.Stderr = w
	go forwardLines(r, func(line string) { log.Print("pion: " + line) })
	return nil
}

// forwardLines cuts a line to maxLogLineLen but reads all of it, so a writer to the pipe is never blocked.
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
