// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"fmt"

	"golang.org/x/sys/windows/registry"
)

// summaryValue is the value's name in the service's Parameters key, which is where Windows has a
// service keep its own data (Microsoft Learn, "Tutorial: Create a Windows service app" and
// "HKLM\SYSTEM\CurrentControlSet\Services Registry Tree"). Set-up makes the key and lets this
// service alone, by its own identity, set values in it; every account may read it, and Windows
// removes it with the service. Nothing in the key decides anything: the service never reads it,
// and no other program should trust it for more than numbers to show.
const summaryValue = "Summary"

func summaryKey(service string) string {
	return `SYSTEM\CurrentControlSet\Services\` + service + `\Parameters`
}

// registrySummary writes the lines to the value in the key at path under root, in one call, so a
// reader sees the old lines or the new ones. The key is never made here: without it, as after an
// older set-up, the write fails and the host goes on.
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
