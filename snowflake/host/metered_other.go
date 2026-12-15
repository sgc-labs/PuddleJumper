// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build !windows

package main

import "errors"

// The host is a Windows program; this lets its portable parts build and be tested elsewhere.
func readConnectionHint() (connectionHint, error) {
	return connectionHint{}, errors.New("only Windows says whether a connection is metered")
}
