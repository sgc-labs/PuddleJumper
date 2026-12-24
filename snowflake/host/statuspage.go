// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"log"
	"net"
	"net/http"
	"time"
)

// statusRetry is how often the host tries again for a status page port that was taken.
var statusRetry = 5 * time.Second

// serveStatus serves the status page until stopStatus, first waiting for the port when
// ln is nil and for the key to be saved. A page that stops by itself is served again.
func (h *Host) serveStatus(ln net.Listener, port int, retry time.Duration) {
	defer close(h.srvDone)
	// The key is saved before the page serves anyone: until it is, nobody could send it.
	saved := h.saveKey(true)
	var lines sayLimit
	say := ln == nil || !saved // that the page is on: only after a line that it is not
	for {
		for ln == nil || !saved {
			select {
			case <-h.srvStop:
				if ln != nil {
					ln.Close()
				}
				return
			case <-time.After(retry):
			}
			if !saved {
				saved = h.saveKey(false)
			}
			if ln == nil {
				if l, err := listenMetrics(port); err == nil {
					ln = l
				}
			}
		}
		if say {
			log.Printf("host: the status page is on")
		}
		err := h.srv.Serve(ln) // closes ln
		if err == nil || errors.Is(err, http.ErrServerClosed) {
			return
		}
		if say = lines.ok(time.Now()); say {
			log.Printf("host: the status page stopped, and is tried again: %v", rootCause(err))
		}
		ln = nil
	}
}

// saveKey saves this run's key for the status page in the data folder. A first failure is
// logged (the error names the file, never the key); the tries after it are not.
func (h *Host) saveKey(first bool) bool {
	err := saveStatusKey(h.dataDir, h.statusKey)
	if err != nil && first {
		log.Printf("host: the status page is off until its key can be saved: %v", err)
	}
	return err == nil
}

// stopStatus ends the status page and waits for it to have ended. Call it once.
func (h *Host) stopStatus() {
	close(h.srvStop)
	h.srv.Close()
	<-h.srvDone
}
