// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"fmt"
	"net"
	"net/http"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"
)

// getStatus asks the running host on port for its page the way Puddle Jumper does: it reads
// the key from the data folder beside conf and sends it in the Authorization header. With no
// key file yet, it sends no header.
func getStatus(client *http.Client, port int, conf string) (*http.Response, error) {
	req, err := http.NewRequest("GET", fmt.Sprintf("http://127.0.0.1:%d/metrics", port), nil)
	if err != nil {
		return nil, err
	}
	if key, err := os.ReadFile(statusKeyPath(filepath.Join(filepath.Dir(conf), "data"))); err == nil {
		req.Header.Set("Authorization", "Bearer "+string(key))
	}
	return client.Do(req)
}

// writeTestConf writes a test run's conf with the status page on port, in a new folder.
func writeTestConf(t *testing.T, port int) string {
	t.Helper()
	conf := filepath.Join(t.TempDir(), "snowflake.conf")
	text := fmt.Sprintf("MetricsPort=%d\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/probe\n", port)
	if err := os.WriteFile(conf, []byte(text), 0o600); err != nil {
		t.Fatal(err)
	}
	return conf
}

// waitForStatus waits up to 10 seconds for the page to answer want.
func waitForStatus(t *testing.T, port int, conf string, want int) {
	t.Helper()
	client := &http.Client{Timeout: time.Second, Transport: &http.Transport{DisableKeepAlives: true}}
	var last string
	for until := time.Now().Add(10 * time.Second); ; time.Sleep(20 * time.Millisecond) {
		resp, err := getStatus(client, port, conf)
		if err == nil {
			resp.Body.Close()
			if resp.StatusCode == want {
				return
			}
			last = resp.Status
		} else {
			last = err.Error()
		}
		if time.Now().After(until) {
			t.Fatalf("the status page did not answer %d: %s", want, last)
		}
	}
}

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
	conf := writeTestConf(t, port)
	h, err := NewHost(conf, nil)
	if err != nil {
		t.Fatalf("NewHost with the port taken: %v", err)
	}
	defer h.logFile.Close()
	defer h.stopStatus()

	other.Close()
	waitForStatus(t, port, conf, http.StatusOK)
}

// Each start makes a new key and saves it in the data folder, replacing the last one; the
// page answers the new key only.
func TestStatusKeyIsNewEachStart(t *testing.T) {
	conf := writeTestConf(t, freePort(t))
	keyFile := statusKeyPath(filepath.Join(filepath.Dir(conf), "data"))
	var keys []string
	for i := 0; i < 2; i++ {
		port := freePort(t)
		if err := os.WriteFile(conf, []byte(fmt.Sprintf("MetricsPort=%d\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/probe\n", port)), 0o600); err != nil {
			t.Fatal(err)
		}
		h, err := NewHost(conf, nil)
		if err != nil {
			t.Fatal(err)
		}
		waitForStatus(t, port, conf, http.StatusOK)
		key, err := os.ReadFile(keyFile)
		if err != nil {
			t.Fatal(err)
		}
		if string(key) != h.statusKey || len(key) != 2*statusKeyBytes {
			t.Fatalf("start %d: the saved key is not the running key", i)
		}
		keys = append(keys, string(key))
		h.stopStatus()
		h.logFile.Close()
	}
	if keys[0] == keys[1] {
		t.Fatal("the second start kept the first key")
	}
	// The key is not in the log.
	logText, err := os.ReadFile(filepath.Join(filepath.Dir(keyFile), "snowflake.log"))
	if err != nil {
		t.Fatal(err)
	}
	for _, k := range keys {
		if strings.Contains(string(logText), k) {
			t.Fatal("the log holds a key")
		}
	}
	// No temporary files are left.
	left, _ := filepath.Glob(filepath.Join(filepath.Dir(keyFile), ".status-key-*"))
	if len(left) != 0 {
		t.Fatalf("left behind: %v", left)
	}
}

// While the key cannot be saved, the page answers nobody; once it can, the page answers it.
func TestStatusPageWaitsForItsKeyToBeSaved(t *testing.T) {
	old := statusRetry
	statusRetry = 20 * time.Millisecond
	defer func() { statusRetry = old }()

	port := freePort(t)
	conf := writeTestConf(t, port)
	keyFile := statusKeyPath(filepath.Join(filepath.Dir(conf), "data"))
	// a folder where the key goes: the key cannot be saved
	if err := os.MkdirAll(filepath.Join(keyFile, "x"), 0o700); err != nil {
		t.Fatal(err)
	}
	h, err := NewHost(conf, nil)
	if err != nil {
		t.Fatalf("NewHost with the key file blocked: %v", err)
	}
	defer h.logFile.Close()
	defer h.stopStatus()

	client := &http.Client{Timeout: time.Second, Transport: &http.Transport{DisableKeepAlives: true}}
	for _, auth := range []string{"", "Bearer " + h.statusKey} {
		req, _ := http.NewRequest("GET", fmt.Sprintf("http://127.0.0.1:%d/metrics", port), nil)
		if auth != "" {
			req.Header.Set("Authorization", auth)
		}
		if resp, err := client.Do(req); err == nil {
			resp.Body.Close()
			if resp.StatusCode == http.StatusOK {
				t.Fatal("the page answered before its key was saved")
			}
		}
	}
	if err := os.RemoveAll(keyFile); err != nil {
		t.Fatal(err)
	}
	waitForStatus(t, port, conf, http.StatusOK)
	logText, _ := os.ReadFile(filepath.Join(filepath.Dir(keyFile), "snowflake.log"))
	if !strings.Contains(string(logText), "the status page is off until its key can be saved") {
		t.Error("the log does not say the page is off")
	}
	if strings.Contains(string(logText), h.statusKey) {
		t.Error("the log holds the key")
	}
}
