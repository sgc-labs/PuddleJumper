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

// The status page answers only a request that carries this run's key, as
// "Authorization: Bearer <key>" (RFC 6750, section 2.1). The program makes a new key each
// time it starts and keeps it in memory; it saves a copy in its data folder, which only
// administrators, the system, the service and the account that set sharing up can read, and
// Puddle Jumper reads it from there for each request. The key is never written to the log.

// statusKeyName is the key's file in the data folder.
const statusKeyName = "status.key"

// statusKeyBytes is the key's length before it is written as hex: 256 bits.
const statusKeyBytes = 32

// newStatusKey returns statusKeyBytes from the system's cryptographic random source, as
// lower-case hex. crypto/rand.Read never returns an error: Go ends the program if the
// system cannot give random bytes.
func newStatusKey() string {
	b := make([]byte, statusKeyBytes)
	rand.Read(b)
	return hex.EncodeToString(b)
}

// statusKeyPath is where the key is saved, beside the totals.
func statusKeyPath(dataDir string) string { return filepath.Join(dataDir, statusKeyName) }

// saveStatusKey writes the key through a temporary file, so a reader never sees half of it.
// The file takes the data folder's permissions.
func saveStatusKey(dataDir, key string) error {
	return writeReplacing(statusKeyPath(dataDir), ".status-key-*.tmp", []byte(key))
}

// keyMatcher returns whether a request carries the key: exactly one Authorization header,
// "Bearer " and the key. Both sides are hashed before they are compared, so the comparison
// takes the same time whatever was sent, its length included. An empty key matches nothing.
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
