// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"fmt"

	"golang.org/x/sys/windows/registry"
)

// summaryValue is in the service's Parameters key, where Windows has a service keep its own data. Every
// account may read it. The service never does, and nothing may decide by it.
const summaryValue = "Summary"

// waitingValue says why sharing waits (waiting.go). The right to set values is also the one to delete
// them.
const waitingValue = "Waiting"

func summaryKey(service string) string {
	return `SYSTEM\CurrentControlSet\Services\` + service + `\Parameters`
}

// registrySummary writes the lines in one call, so a reader sees the old ones or the new ones. Without
// the key, which only set-up makes, the write fails.
func registrySummary(root registry.Key, path string) func(lines []string) error {
	return func(lines []string) error {
		k, err := registry.OpenKey(root, path, registry.SET_VALUE)
		if err != nil {
			return fmt.Errorf("%s: %w", path, err)
		}
		defer k.Close()
		return k.SetStringsValue(summaryValue, lines)
	}
}

// registryWaiting is registrySummary for the reason; no lines delete the value.
func registryWaiting(root registry.Key, path string) func(lines []string) error {
	return func(lines []string) error {
		k, err := registry.OpenKey(root, path, registry.SET_VALUE)
		if err == nil {
			defer k.Close()
			if len(lines) > 0 {
				return k.SetStringsValue(waitingValue, lines)
			}
			err = k.DeleteValue(waitingValue)
		}
		if err == nil || len(lines) == 0 && errors.Is(err, registry.ErrNotExist) {
			return nil
		}
		return fmt.Errorf("%s: %w", path, err)
	}
}
