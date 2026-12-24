// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"crypto/rand"
	"crypto/sha256"
	"crypto/subtle"
	"encoding/hex"
	"net/http"
	"path/filepath"
)

// The status page answers only a request that carries this run's key, as "Authorization: Bearer <key>" (RFC 6750,
// section 2.1). The key is new at each start and never logged. Puddle Jumper reads it from the data folder, whose
// permissions decide who can.

const statusKeyName = "status.key"

const statusKeyBytes = 32 // 256 bits

func newStatusKey() string {
	b := make([]byte, statusKeyBytes)
	rand.Read(b) // never returns an error: Go ends the program instead
	return hex.EncodeToString(b)
}

func statusKeyPath(dataDir string) string { return filepath.Join(dataDir, statusKeyName) }

// saveStatusKey writes through a temporary file, so a reader never sees half a key.
func saveStatusKey(dataDir, key string) error {
	return writeReplacing(statusKeyPath(dataDir), ".status-key-*.tmp", []byte(key))
}

// keyMatcher hashes both sides, so the comparison takes the same time whatever was sent. An empty key matches nothing.
func keyMatcher(key string) func(*http.Request) bool {
	if key == "" {
		return func(*http.Request) bool { return false }
	}
	want := sha256.Sum256([]byte("Bearer " + key))
	return func(r *http.Request) bool {
		sent := r.Header.Values("Authorization")
		if len(sent) != 1 {
			return false
		}
		got := sha256.Sum256([]byte(sent[0]))
		return subtle.ConstantTimeCompare(got[:], want[:]) == 1
	}
}
