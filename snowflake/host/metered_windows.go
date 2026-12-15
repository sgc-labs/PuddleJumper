// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"unsafe"

	"golang.org/x/sys/windows"
)

// GetNetworkConnectivityHint (iphlpapi.dll) gives Windows' aggregate answer for the PC: how
// well it is connected and how the connection is charged. It is a plain function with no
// COM and no service of its own to start. A caller Windows does not tell gets level 0, cost 0
// and no error (measured: a token with every group deny-only), which costOf reads as
// "unknown". It came with Windows 10 2004; before that the call is not there.
var procGetNetworkConnectivityHint = windows.NewLazySystemDLL("iphlpapi.dll").NewProc("GetNetworkConnectivityHint")

// readConnectionHint asks Windows once. A Windows without the function, or a failed call, is
// an error, which costOf reads as "unknown".
func readConnectionHint() (connectionHint, error) {
	var h connectionHint
	if err := procGetNetworkConnectivityHint.Find(); err != nil {
		return h, err
	}
	r, _, _ := procGetNetworkConnectivityHint.Call(uintptr(unsafe.Pointer(&h)))
	if r != 0 {
		return h, windows.Errno(r)
	}
	return h, nil
}
