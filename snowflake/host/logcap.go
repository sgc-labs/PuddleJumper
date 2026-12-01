// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"io"
	"os"
	"regexp"
	"strings"
	"sync"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil/safelog"
)

// The log. Everything the library and the host print goes:
//
//	log -> safelog.LogScrubber (addresses become [scrubbed]) -> logSink -> cappedFile
//
// logSink sees only scrubbed text. It reads a few fixed prefixes to learn whether the broker
// and the bridge answer (the library has no events for those), then writes a filtered copy:
// no SDP dumps, no indented continuation lines, no pion candidate lines. cappedFile keeps at
// most two files of maxLogSize: snowflake.log and snowflake.log.1.

const (
	maxLogSize    = 1 << 20 // 1 MB
	maxLogLineLen = 1000
)

// cappedFile is an append-only file that, before passing max bytes, is renamed to
// <path>.1 (replacing the older one) and started again.
type cappedFile struct {
	mu     sync.Mutex
	path   string
	max    int64
	f      *os.File
	size   int64
	closed bool
}

func openCappedFile(path string, max int64) (*cappedFile, error) {
	c := &cappedFile{path: path, max: max}
	if err := c.open(); err != nil {
		return nil, err
	}
	return c, nil
}

func (c *cappedFile) open() error {
	f, err := os.OpenFile(c.path, os.O_CREATE|os.O_WRONLY|os.O_APPEND, 0o640)
	if err != nil {
		return err
	}
	st, err := f.Stat()
	if err != nil {
		f.Close()
		return err
	}
	c.f, c.size = f, st.Size()
	return nil
}

func (c *cappedFile) rotate() error {
	if c.f != nil {
		c.f.Close()
		c.f = nil
	}
	if err := os.Rename(c.path, c.path+".1"); err != nil && !os.IsNotExist(err) {
		// cannot rotate: start the file again rather than grow past the cap
		if err := os.Truncate(c.path, 0); err != nil {
			return err
		}
	}
	return c.open()
}

func (c *cappedFile) Write(p []byte) (int, error) {
	c.mu.Lock()
	defer c.mu.Unlock()
	if c.closed {
		return len(p), nil
	}
	if int64(len(p)) > c.max {
		p = p[:c.max]
	}
	if c.f == nil || c.size+int64(len(p)) > c.max {
		if err := c.rotate(); err != nil {
			return 0, err
		}
	}
	n, err := c.f.Write(p)
	c.size += int64(n)
	return n, err
}

func (c *cappedFile) Close() error {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.closed = true
	if c.f == nil {
		return nil
	}
	err := c.f.Close()
	c.f = nil
	return err
}

var logTimestamp = regexp.MustCompile(`^[0-9]{4}/[0-9]{2}/[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2} `)

// Lines left out of the file: the headers of multi-line SDP dumps (their bodies are
// indented and dropped as continuation lines) and pion's candidate chatter.
var dropPrefixes = []string{
	"Answer:", "Received offer from broker:", "Probetest offer:", "Probetest answer:",
}

// logSink filters scrubbed log text into out and feeds the broker and bridge state to st.
type logSink struct {
	mu  sync.Mutex
	out io.Writer
	st  *Status
	now func() time.Time
}

func (s *logSink) Write(p []byte) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	var buf bytes.Buffer
	for _, line := range strings.Split(string(p), "\n") {
		line = strings.TrimRight(line, "\r")
		if line == "" || line[0] == '\t' || line[0] == ' ' {
			continue // continuation of a multi-line message (SDP bodies)
		}
		msg := logTimestamp.ReplaceAllString(line, "")
		if s.st != nil {
			s.sniff(msg)
		}
		if dropLine(msg) {
			continue
		}
		// the scrubber already ran; this second pass costs little and covers any writer
		// that reached the sink some other way
		line = string(safelog.Scrub([]byte(line)))
		if len(line) > maxLogLineLen {
			line = line[:maxLogLineLen] + "..."
		}
		buf.WriteString(line)
		buf.WriteByte('\n')
	}
	if buf.Len() > 0 && s.out != nil {
		if _, err := s.out.Write(buf.Bytes()); err != nil {
			return len(p), nil // a full disk must not stop the proxy
		}
	}
	return len(p), nil
}

func dropLine(msg string) bool {
	for _, p := range dropPrefixes {
		if strings.HasPrefix(msg, p) {
			return true
		}
	}
	return strings.Contains(msg, "Removed candidate") || strings.Contains(msg, "a=candidate")
}

// sniff reads the fixed message prefixes upstream's proxy/lib prints (v2.15.4).
func (s *logSink) sniff(msg string) {
	now := time.Now
	if s.now != nil {
		now = s.now
	}
	// every error answer from the broker or the probe leaves a connection open (host.go)
	if strings.Contains(msg, "remote returned status code") {
		s.st.httpError()
	}
	switch {
	case strings.HasPrefix(msg, "Error polling broker"):
		s.st.brokerResult(false, now())
	case strings.HasPrefix(msg, "Poll interval set to"):
		s.st.brokerResult(true, now())
	case strings.HasPrefix(msg, "Connection to bridge at") && strings.Contains(msg, "failed"):
		s.st.bridgeResult(false, now())
	case strings.HasPrefix(msg, "Connected to relay"):
		s.st.bridgeResult(true, now())
	}
}
