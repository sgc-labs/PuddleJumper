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

func runConsole(path string) int {
	h, err := NewHost(path, os.Stderr)
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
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
				fmt.Fprintln(os.Stderr, "commands: pause, continue, reload, stop")
			}
		}
	}()
	return h.Run()
}
