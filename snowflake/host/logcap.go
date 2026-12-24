// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"errors"
	"io"
	"os"
	"regexp"
	"strings"
	"sync"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil/safelog"
)

// Everything the library and the host print goes through safelog.LogScrubber, where addresses become
// [scrubbed], then logSink, then cappedFile. logSink also reads a few fixed prefixes to learn whether
// the broker and the bridge answer, as the library has no events for those.

const (
	maxLogSize    = 1 << 20
	maxLogLineLen = 1000
)

// cappedFile is a log of at most max bytes. A full one becomes <path>.1, in place of the older one.
type cappedFile struct {
	mu     sync.Mutex
	path   string
	max    int64
	f      *os.File
	size   int64
	closed bool
	off    bool // KeepLogs=0: no file is open, and writes go nowhere
}

func openCappedFile(path string, max int64) (*cappedFile, error) {
	c := &cappedFile{path: path, max: max}
	if err := c.open(); err != nil {
		return nil, err
	}
	return c, nil
}

// newCappedFile opens nothing when keep is off. A file that cannot be opened now comes back with the
// error, and the first write that can opens it: a missing log must not stop sharing.
func newCappedFile(path string, max int64, keep bool) (*cappedFile, error) {
	if !keep {
		return &cappedFile{path: path, max: max, off: true}, nil
	}
	c, err := openCappedFile(path, max)
	if err != nil {
		c = &cappedFile{path: path, max: max}
	}
	return c, err
}

// setKeep switches the log off or on. Off closes the file at once, so that it can be deleted. On, the
// next write opens it.
func (c *cappedFile) setKeep(keep bool) {
	c.mu.Lock()
	defer c.mu.Unlock()
	c.off = !keep
	if !keep && c.f != nil {
		_ = c.f.Close() // there is nowhere to say it
		c.f = nil
	}
}

func (c *cappedFile) open() error {
	f, err := os.OpenFile(c.path, os.O_CREATE|os.O_WRONLY|os.O_APPEND, 0o640)
	if err != nil {
		return err
	}
	st, err := f.Stat()
	if err != nil {
		return errors.Join(err, f.Close())
	}
	c.f, c.size = f, st.Size()
	return nil
}

func (c *cappedFile) rotate() error {
	if c.f != nil {
		_ = c.f.Close() // the log goes on in a new file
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
	if c.closed || c.off {
		return len(p), nil
	}
	if int64(len(p)) > c.max {
		p = p[:c.max]
	}
	if c.f == nil {
		if err := c.open(); err != nil {
			return 0, err
		}
	}
	if c.size+int64(len(p)) > c.max {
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

// laterLineIndent starts every line of a message after its first.
const laterLineIndent = "  "

var logTimestamp = regexp.MustCompile(`^[0-9]{4}/[0-9]{2}/[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2} `)

// dropPrefixes are the headers of multi-line SDP dumps, whose indented bodies Write drops.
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

// Write takes the text of one log call. Lines after the first may carry client or network text, so they
// are indented, not to pass for the host's own, and never change the state.
func (s *logSink) Write(p []byte) (int, error) {
	s.mu.Lock()
	defer s.mu.Unlock()
	var buf bytes.Buffer
	for i, line := range strings.Split(string(p), "\n") {
		line = strings.TrimRight(line, "\r")
		if line == "" || line[0] == '\t' || line[0] == ' ' {
			continue // the body of an SDP dump
		}
		msg := logTimestamp.ReplaceAllString(line, "")
		if s.st != nil && i == 0 {
			s.sniff(msg)
		}
		if dropLine(msg) {
			continue
		}
		// again, for a writer that reached the sink without the scrubber
		line = string(safelog.Scrub([]byte(line)))
		if len(line) > maxLogLineLen {
			line = line[:maxLogLineLen] + "..."
		}
		if i > 0 {
			buf.WriteString(laterLineIndent)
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

// What upstream's proxy/lib (v2.15.5) prints for an HTTP status other than 200, which can leave a
// connection open in it (host.go). Matched whole: a line that quotes a client's input must not count.
var httpErrorLines = []*regexp.Regexp{
	regexp.MustCompile(`^Error polling broker: remote returned status code [0-9]{3}$`),
	regexp.MustCompile(`^error sending answer to client through broker: ` +
		`error sending answer to broker: remote returned status code [0-9]{3}$`),
	regexp.MustCompile(`^Error checking NAT type: an error occurred during connectivity evaluation ` +
		`with (strict|moderate) connectivity helper: ` +
		`Error polling probe: remote returned status code [0-9]{3}$`),
	regexp.MustCompile(`^Periodic probetest failed: an error occurred during connectivity evaluation ` +
		`with (strict|moderate) connectivity helper: ` +
		`Error polling probe: remote returned status code [0-9]{3}, retaining current NAT type: [a-z]+$`),
}

func isHTTPErrorLine(msg string) bool {
	for _, re := range httpErrorLines {
		if re.MatchString(msg) {
			return true
		}
	}
	return false
}

// sniff reads the fixed message prefixes upstream's proxy/lib prints (v2.15.5).
func (s *logSink) sniff(msg string) {
	now := time.Now
	if s.now != nil {
		now = s.now
	}
	if isHTTPErrorLine(msg) {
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
