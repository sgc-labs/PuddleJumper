// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"encoding/binary"
	"encoding/json"
	"fmt"
	"net/netip"
	"os"
	"path/filepath"
	"time"
	"unsafe"

	"golang.org/x/sys/windows"
)

// The watch is the second proof that nothing leaves the PC, beside the container's: once a
// second, from outside the container, it reads Windows' own table of TCP connections and of
// listening ports for every process in it, and counts any whose address is not loopback. Each
// different kind of row is written to connections.csv once. The tables have no UDP
// destinations (UDP has no connections), so for UDP it only counts the sockets; the container
// is what stops UDP. A TCP connection shorter than a second can be missed here too.

var (
	iphlpapi                = windows.NewLazySystemDLL("iphlpapi.dll")
	procGetExtendedTcpTable = iphlpapi.NewProc("GetExtendedTcpTable")
	procGetExtendedUdpTable = iphlpapi.NewProc("GetExtendedUdpTable")
)

const (
	tcpTableOwnerPIDAll = 5
	udpTableOwnerPID    = 1
	tcpListen           = 2
)

// tcpRow is one row of the TCP tables.
type tcpRow struct {
	state         uint32
	local, remote netip.Addr
	pid           uint32
}

func (r tcpRow) listening() bool { return r.state == tcpListen }

// outside reports whether a row reaches, or can be reached from, anywhere but this PC. A row
// without a remote address is listening, or a socket not connected yet.
func (r tcpRow) outside() bool {
	if r.listening() {
		return !r.local.IsLoopback()
	}
	return !r.remote.IsUnspecified() && !r.remote.IsLoopback()
}

// networkResult is what network.json holds.
type networkResult struct {
	Looks       int    `json:"looks"`
	LooksFailed int    `json:"looksFailed"`
	LastError   string `json:"lastError,omitempty"`
	TCPRows     int64  `json:"tcpRowsSeen"`
	Outside     int64  `json:"tcpRowsNotLoopback"`
	MaxTCP      int    `json:"mostTcpAtOnce"`
	MaxUDP      int    `json:"mostUdpSocketsAtOnce"`
}

type watch struct {
	out  *os.File
	seen map[string]bool
	networkResult
}

func newWatch(path string) (*watch, error) {
	out, err := os.Create(path)
	if err != nil {
		return nil, err
	}
	fmt.Fprint(out, "utc,protocol,kind,local,remote,loopback\r\n")
	return &watch{out: out, seen: map[string]bool{}}, nil
}

func (w *watch) close() { w.out.Close() }

func (w *watch) failed(err error) {
	w.LooksFailed++
	w.LastError = err.Error()
}

func (w *watch) note(protocol, kind, local, remote, loopback string) {
	key := fmt.Sprintf("%s,%s,%s,%s,%s", protocol, kind, local, remote, loopback)
	if !w.seen[key] {
		w.seen[key] = true
		fmt.Fprintf(w.out, "%s,%s\r\n", time.Now().UTC().Format(time.RFC3339), key)
	}
}

// look reads the tables once.
func (w *watch) look(pids map[uint32]bool) error {
	tcp, udp := 0, 0
	for _, family := range []uint32{windows.AF_INET, windows.AF_INET6} {
		rows, err := tcpRows(family)
		if err != nil {
			return err
		}
		for _, r := range rows {
			if !pids[r.pid] {
				continue
			}
			tcp++
			w.TCPRows++
			kind := "connection"
			if r.listening() {
				kind = "listening"
			}
			if r.outside() {
				w.Outside++
			}
			w.note("tcp", kind, r.local.String(), r.remote.String(), fmt.Sprint(!r.outside()))
		}
		addrs, err := udpRows(family, pids)
		if err != nil {
			return err
		}
		udp += len(addrs)
		for _, a := range addrs {
			// a UDP socket has no remote address to judge: only its own is noted, and this PC's
			// addresses are not written down
			switch {
			case a.IsUnspecified():
				w.note("udp", "socket", "any", "-", "-")
			case a.IsLoopback():
				w.note("udp", "socket", "loopback", "-", "-")
			default:
				w.note("udp", "socket", "one of this PC's", "-", "-")
			}
		}
	}
	w.Looks++
	w.MaxTCP, w.MaxUDP = max(w.MaxTCP, tcp), max(w.MaxUDP, udp)
	return nil
}

// finish writes network.json.
func (w *watch) finish(path string) error {
	data, _ := json.MarshalIndent(w.networkResult, "", "  ")
	return os.WriteFile(filepath.Clean(path), append(data, '\n'), 0o644)
}

func readTable(call func(buf unsafe.Pointer, size *uint32) uintptr) ([]byte, error) {
	size := uint32(64 << 10)
	for range 8 {
		buf := make([]byte, size)
		switch e := call(unsafe.Pointer(&buf[0]), &size); windows.Errno(e) {
		case 0:
			return buf, nil
		case windows.ERROR_INSUFFICIENT_BUFFER:
			size += 16 << 10 // the table can grow in between
		default:
			return nil, windows.Errno(e)
		}
	}
	return nil, windows.ERROR_INSUFFICIENT_BUFFER
}

func addr4(b []byte) netip.Addr { return netip.AddrFrom4([4]byte(b)) }
func addr6(b []byte) netip.Addr { return netip.AddrFrom16([16]byte(b)).Unmap() }

func tcpRows(family uint32) ([]tcpRow, error) {
	buf, err := readTable(func(p unsafe.Pointer, size *uint32) uintptr {
		e, _, _ := procGetExtendedTcpTable.Call(uintptr(p), uintptr(unsafe.Pointer(size)), 0, uintptr(family), tcpTableOwnerPIDAll, 0)
		return e
	})
	if err != nil {
		return nil, err
	}
	return parseTCP(buf, family), nil
}

// parseTCP reads MIB_TCPTABLE_OWNER_PID or MIB_TCP6TABLE_OWNER_PID.
func parseTCP(buf []byte, family uint32) []tcpRow {
	u32 := func(b []byte) uint32 { return binary.LittleEndian.Uint32(b) }
	n := int(u32(buf))
	buf = buf[4:]
	var rows []tcpRow
	size := 24
	if family == windows.AF_INET6 {
		size = 56
	}
	for ; n > 0 && len(buf) >= size; n-- {
		b := buf[:size]
		buf = buf[size:]
		if family == windows.AF_INET {
			// state, local address, local port, remote address, remote port, process
			rows = append(rows, tcpRow{u32(b), addr4(b[4:8]), addr4(b[12:16]), u32(b[20:])})
		} else {
			// local address, scope, port, remote address, scope, port, state, process
			rows = append(rows, tcpRow{u32(b[48:]), addr6(b[0:16]), addr6(b[24:40]), u32(b[52:])})
		}
	}
	return rows
}

func udpRows(family uint32, pids map[uint32]bool) ([]netip.Addr, error) {
	buf, err := readTable(func(p unsafe.Pointer, size *uint32) uintptr {
		e, _, _ := procGetExtendedUdpTable.Call(uintptr(p), uintptr(unsafe.Pointer(size)), 0, uintptr(family), udpTableOwnerPID, 0)
		return e
	})
	if err != nil {
		return nil, err
	}
	u32 := func(b []byte) uint32 { return binary.LittleEndian.Uint32(b) }
	n := int(u32(buf))
	buf = buf[4:]
	size := 12 // local address, port, process
	if family == windows.AF_INET6 {
		size = 28 // local address, scope, port, process
	}
	var out []netip.Addr
	for ; n > 0 && len(buf) >= size; n-- {
		b := buf[:size]
		buf = buf[size:]
		if !pids[u32(b[size-4:])] {
			continue
		}
		if family == windows.AF_INET {
			out = append(out, addr4(b[:4]))
		} else {
			out = append(out, addr6(b[:16]))
		}
	}
	return out, nil
}
