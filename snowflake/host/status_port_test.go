// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"fmt"
	"net"
	"net/http"
	"os"
	"path/filepath"
	"testing"
	"time"
)

func TestSharingStartsWhileAnotherProgramHasTheStatusPort(t *testing.T) {
	old := statusRetry
	statusRetry = 20 * time.Millisecond
	defer func() { statusRetry = old }()

	other, err := net.Listen("tcp4", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	defer other.Close()
	port := other.Addr().(*net.TCPAddr).Port
	conf := filepath.Join(t.TempDir(), "snowflake.conf")
	text := fmt.Sprintf("MetricsPort=%d\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/probe\n", port)
	if err := os.WriteFile(conf, []byte(text), 0o600); err != nil {
		t.Fatal(err)
	}
	h, err := NewHost(conf, nil)
	if err != nil {
		t.Fatalf("NewHost with the port taken: %v", err)
	}
	defer h.logFile.Close()
	defer h.stopStatus()

	other.Close()
	client := &http.Client{Timeout: time.Second, Transport: &http.Transport{DisableKeepAlives: true}}
	for until := time.Now().Add(10 * time.Second); ; time.Sleep(20 * time.Millisecond) {
		resp, err := client.Get(fmt.Sprintf("http://127.0.0.1:%d/metrics", port))
		if err == nil {
			resp.Body.Close()
			if resp.StatusCode == http.StatusOK {
				return
			}
		}
		if time.Now().After(until) {
			t.Fatalf("the status page did not take the port once it was free: %v", err)
		}
	}
}
