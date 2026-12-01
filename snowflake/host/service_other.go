// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build !windows

package main

func runAsService(string) (bool, int) { return false, 0 }
