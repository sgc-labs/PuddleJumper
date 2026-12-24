// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"unsafe"

	"golang.org/x/sys/windows"
)

// GetNetworkConnectivityHint is there from Windows 10 version 2004 on. A caller that Windows does not tell (a token whose
// groups are all deny-only) gets level 0, cost 0 and no error, which costOf reads as unknown.
var procGetNetworkConnectivityHint = windows.NewLazySystemDLL("iphlpapi.dll").NewProc("GetNetworkConnectivityHint")

func readConnectionHint() (connectionHint, error) {
	var h connectionHint
	// Call panics on a Windows without the function
	if err := procGetNetworkConnectivityHint.Find(); err != nil {
		return h, err
	}
	r, _, _ := procGetNetworkConnectivityHint.Call(uintptr(unsafe.Pointer(&h)))
	if r != 0 {
		return h, windows.Errno(r)
	}
	return h, nil
}
