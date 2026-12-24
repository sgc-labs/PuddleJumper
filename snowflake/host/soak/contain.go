// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"errors"
	"fmt"
	"math/rand/v2"
	"net"
	"net/netip"
	"os"
	"strings"
	"time"
	"unsafe"

	"golang.org/x/sys/windows"
)

// An AppContainer with no capabilities: Windows' kernel refuses it every address, the LAN's included, and leaves
// only loopback within the container, with no administrator needed. Each run registers a container for this account
// (a registry name and a folder under %LOCALAPPDATA%\Packages) and removes it; after a kill, "soak forget <folder>" does.

var (
	userenv  = windows.NewLazySystemDLL("userenv.dll")
	kernel32 = windows.NewLazySystemDLL("kernel32.dll")

	procCreateAppContainerProfile = userenv.NewProc("CreateAppContainerProfile")
	procDeleteAppContainerProfile = userenv.NewProc("DeleteAppContainerProfile")
	procSetThreadExecutionState   = kernel32.NewProc("SetThreadExecutionState")
)

const (
	attributeSecurityCapabilities = 0x00020009 // PROC_THREAD_ATTRIBUTE_SECURITY_CAPABILITIES
	attributeHandleList           = 0x00020002 // PROC_THREAD_ATTRIBUTE_HANDLE_LIST

	tokenIsAppContainer = 29
	tokenCapabilities   = 30
)

type securityCapabilities struct {
	AppContainerSid *windows.SID
	Capabilities    uintptr
	CapabilityCount uint32
	Reserved        uint32
}

type container struct {
	name string
	sid  *windows.SID
}

// containerPrefix begins the name of every container a soak makes, so that "forget" removes no other.
const containerPrefix = "sgc.soak."

func newContainer() (*container, error) {
	c := &container{name: fmt.Sprintf("%s%016x", containerPrefix, rand.Uint64())}
	name, err := windows.UTF16PtrFromString(c.name)
	if err != nil {
		return nil, err
	}
	about, _ := windows.UTF16PtrFromString("Soak run of sgc-snowflake.exe (no network)")
	hr, _, _ := procCreateAppContainerProfile.Call(uintptr(unsafe.Pointer(name)), uintptr(unsafe.Pointer(about)),
		uintptr(unsafe.Pointer(about)), 0, 0, uintptr(unsafe.Pointer(&c.sid)))
	if hr != 0 {
		return nil, fmt.Errorf("CreateAppContainerProfile: 0x%08x", uint32(hr))
	}
	return c, nil
}

// forgetContainer removes a container's registration and its empty folder.
func forgetContainer(name string) error {
	if !strings.HasPrefix(name, containerPrefix) {
		return fmt.Errorf("%q is not a soak's container", name)
	}
	p, err := windows.UTF16PtrFromString(name)
	if err != nil {
		return err
	}
	if hr, _, _ := procDeleteAppContainerProfile.Call(uintptr(unsafe.Pointer(p))); hr != 0 {
		return fmt.Errorf("DeleteAppContainerProfile: 0x%08x", uint32(hr))
	}
	return nil
}

// grant lets the container read, write and run what is in folder, and nothing else of the
// user's. The folder must still be empty: what is put there later inherits it.
func (c *container) grant(folder string) error {
	sd, err := windows.GetNamedSecurityInfo(folder, windows.SE_FILE_OBJECT, windows.DACL_SECURITY_INFORMATION)
	if err != nil {
		return err
	}
	old, _, err := sd.DACL()
	if err != nil {
		return err
	}
	acl, err := windows.ACLFromEntries([]windows.EXPLICIT_ACCESS{{
		AccessPermissions: windows.FILE_GENERIC_READ | windows.FILE_GENERIC_WRITE | windows.FILE_GENERIC_EXECUTE | windows.DELETE,
		AccessMode:        windows.GRANT_ACCESS,
		Inheritance:       windows.SUB_CONTAINERS_AND_OBJECTS_INHERIT,
		Trustee:           windows.TRUSTEE{TrusteeForm: windows.TRUSTEE_IS_SID, TrusteeValue: windows.TrusteeValueFromSID(c.sid)},
	}}, old)
	if err != nil {
		return err
	}
	return windows.SetNamedSecurityInfo(folder, windows.SE_FILE_OBJECT, windows.DACL_SECURITY_INFORMATION, nil, nil, acl, nil)
}

// contained is a process running in the container, and everything it starts.
type contained struct {
	job  windows.Handle
	proc windows.Handle
	done chan struct{}
	code uint32 // once done is closed
}

// start runs exe in the container, below normal priority, in a job that ends with this process.
// Its output goes to logFile.
func (c *container) start(exe string, args []string, dir, tmp string, logFile *os.File) (*contained, error) {
	if err := os.MkdirAll(tmp, 0o755); err != nil {
		return nil, err
	}
	job, err := newKillOnCloseJob()
	if err != nil {
		return nil, err
	}
	attrs, err := windows.NewProcThreadAttributeList(2)
	if err != nil {
		windows.CloseHandle(job)
		return nil, err
	}
	defer attrs.Delete()
	out := windows.Handle(logFile.Fd())
	if err := c.setAttributes(attrs, out); err != nil {
		windows.CloseHandle(job)
		return nil, err
	}
	si := windows.StartupInfoEx{ProcThreadAttributeList: attrs.List()}
	si.Cb = uint32(unsafe.Sizeof(si))
	si.Flags = windows.STARTF_USESTDHANDLES
	si.StdOutput, si.StdErr = out, out
	pi, err := createSuspended(exe, args, dir, tmp, &si)
	if err == nil {
		err = resumeInJob(job, pi)
	}
	if err != nil {
		windows.CloseHandle(job)
		return nil, err
	}
	p := &contained{job: job, proc: pi.Process, done: make(chan struct{})}
	go func() {
		windows.WaitForSingleObject(p.proc, windows.INFINITE)
		windows.GetExitCodeProcess(p.proc, &p.code)
		close(p.done)
	}()
	return p, nil
}

// newKillOnCloseJob makes a job whose processes end when its handle is closed.
func newKillOnCloseJob() (windows.Handle, error) {
	job, err := windows.CreateJobObject(nil, nil)
	if err != nil {
		return 0, err
	}
	info := windows.JOBOBJECT_EXTENDED_LIMIT_INFORMATION{}
	info.BasicLimitInformation.LimitFlags = windows.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
	if _, err := windows.SetInformationJobObject(job, windows.JobObjectExtendedLimitInformation, uintptr(unsafe.Pointer(&info)),
		uint32(unsafe.Sizeof(info))); err != nil {
		windows.CloseHandle(job)
		return 0, err
	}
	return job, nil
}

// setAttributes puts a new process in the container, with out as the only handle it inherits.
func (c *container) setAttributes(attrs *windows.ProcThreadAttributeListContainer, out windows.Handle) error {
	caps := &securityCapabilities{AppContainerSid: c.sid}
	handles := []windows.Handle{out}
	return errors.Join(
		attrs.Update(attributeSecurityCapabilities, unsafe.Pointer(caps), unsafe.Sizeof(*caps)),
		windows.SetHandleInformation(out, windows.HANDLE_FLAG_INHERIT, windows.HANDLE_FLAG_INHERIT),
		attrs.Update(attributeHandleList, unsafe.Pointer(&handles[0]), unsafe.Sizeof(handles[0])))
}

func createSuspended(exe string, args []string, dir, tmp string, si *windows.StartupInfoEx) (pi windows.ProcessInformation, err error) {
	exe16, err := windows.UTF16PtrFromString(exe)
	if err != nil {
		return pi, err
	}
	line, err := windows.UTF16PtrFromString(windows.ComposeCommandLine(append([]string{exe}, args...)))
	if err != nil {
		return pi, err
	}
	dir16, err := windows.UTF16PtrFromString(dir)
	if err != nil {
		return pi, err
	}
	// only what Go and Windows need. Windows wants LOCALAPPDATA, which it points at the
	// container's own folder; TEMP and TMP are put back in the run's folder by "inside".
	var env []uint16
	for _, e := range []string{"SystemRoot=" + os.Getenv("SystemRoot"), "LOCALAPPDATA=" + os.Getenv("LOCALAPPDATA"),
		"SOAK_TEMP=" + tmp} {
		env = append(env, windows.StringToUTF16(e)...)
	}
	env = append(env, 0)
	err = windows.CreateProcess(exe16, line, nil, nil, true,
		windows.EXTENDED_STARTUPINFO_PRESENT|windows.CREATE_UNICODE_ENVIRONMENT|windows.CREATE_SUSPENDED|
			windows.DETACHED_PROCESS|windows.BELOW_NORMAL_PRIORITY_CLASS,
		&env[0], dir16, &si.StartupInfo, &pi)
	return pi, err
}

// resumeInJob lets a suspended process run once it is in the job, and ends it if that fails.
func resumeInJob(job windows.Handle, pi windows.ProcessInformation) error {
	err := windows.AssignProcessToJobObject(job, pi.Process)
	if err == nil {
		_, err = windows.ResumeThread(pi.Thread)
	}
	windows.CloseHandle(pi.Thread)
	if err != nil {
		windows.TerminateProcess(pi.Process, 1)
		windows.CloseHandle(pi.Process)
	}
	return err
}

// pids are the processes in the container now.
func (p *contained) pids() (map[uint32]bool, error) {
	var list struct {
		Assigned, InList uint32
		IDs              [64]uintptr
	}
	if err := windows.QueryInformationJobObject(p.job, windows.JobObjectBasicProcessIdList, uintptr(unsafe.Pointer(&list)),
		uint32(unsafe.Sizeof(list)), nil); err != nil {
		return nil, err
	}
	out := map[uint32]bool{}
	for _, id := range list.IDs[:list.InList] {
		out[uint32(id)] = true
	}
	return out, nil
}

// close ends whatever still runs in the container.
func (p *contained) close() {
	windows.CloseHandle(p.job)
	windows.CloseHandle(p.proc)
}

// provedContained returns an error unless this process is in an AppContainer with no capabilities and Windows refuses it
// the network; only then does it try to connect, and to documentation addresses (RFC 5737, RFC 3849), which are nobody's.
func provedContained() (string, error) {
	token := windows.GetCurrentProcessToken()
	var is, n uint32
	if err := windows.GetTokenInformation(token, tokenIsAppContainer, (*byte)(unsafe.Pointer(&is)), 4, &n); err != nil || is == 0 {
		return "", fmt.Errorf("not in an AppContainer (%v)", err)
	}
	buf := make([]uint64, 512) // TOKEN_GROUPS, aligned for its pointers
	if err := windows.GetTokenInformation(token, tokenCapabilities, (*byte)(unsafe.Pointer(&buf[0])), uint32(len(buf)*8), &n); err != nil {
		return "", fmt.Errorf("the container's capabilities: %w", err)
	}
	if count := uint32(buf[0]); count != 0 {
		return "", fmt.Errorf("the container has %d capabilities, not 0", count)
	}
	// refused at once by Windows' filters, not a timeout or a missing route
	if c, err := net.DialTimeout("tcp4", "192.0.2.1:443", 10*time.Second); err == nil {
		c.Close()
		return "", errors.New("TCP to 192.0.2.1 connected")
	} else if !errors.Is(err, windows.WSAEACCES) {
		return "", fmt.Errorf("TCP to 192.0.2.1 was not refused by Windows: %w", err)
	}
	// UDP is not tried: Windows drops a refused datagram without telling the sender, so a send
	// would show nothing either way (docs\dev\soak.md)
	proof := "in an AppContainer with 0 capabilities; Windows refused TCP to 192.0.2.1 itself (WSAEACCES, nothing sent)"
	// IPv6: refused the same way, or, on a PC without an IPv6 route, failed before anything
	// could be sent; then the container's IPv6 filter is not tried, and the proof says so
	c, err := net.DialTimeout("tcp6", "[2001:db8::1]:443", 10*time.Second)
	switch {
	case err == nil:
		c.Close()
		return "", errors.New("TCP to 2001:db8::1 connected")
	case errors.Is(err, windows.WSAEACCES):
		return proof + " and TCP to 2001:db8::1 (WSAEACCES)", nil
	case errors.Is(err, windows.WSAENETUNREACH) || errors.Is(err, windows.WSAEHOSTUNREACH):
		route, rerr := routeTo(netip.MustParseAddr("2001:db8::1"))
		if rerr != nil {
			return "", fmt.Errorf("TCP to 2001:db8::1 failed (%w), and the route to it cannot be read: %v", err, rerr)
		}
		if route {
			return "", fmt.Errorf("TCP to 2001:db8::1 was not refused by Windows, and this PC has a route to it: %w", err)
		}
		name := "WSAENETUNREACH"
		if errors.Is(err, windows.WSAEHOSTUNREACH) {
			name = "WSAEHOSTUNREACH"
		}
		return proof + "; this PC has no IPv6 route to 2001:db8::1 (GetBestRoute2 found none, and TCP to it failed with " + name +
			"), so nothing could be sent to it, but the container's IPv6 filter was not tried", nil
	}
	return "", fmt.Errorf("TCP to 2001:db8::1 was not refused by Windows: %w", err)
}

var procGetBestRoute2 = iphlpapi.NewProc("GetBestRoute2") // iphlpapi: watch.go

// routeTo reports whether Windows has a route to an IPv6 address. Without one a connection to
// it fails on this PC, before any packet is sent.
func routeTo(ip netip.Addr) (bool, error) {
	dst := windows.RawSockaddrInet6{Family: windows.AF_INET6, Addr: ip.As16()}
	var row windows.MibIpForwardRow2
	var src windows.RawSockaddrInet
	r, _, _ := procGetBestRoute2.Call(0, 0, 0, uintptr(unsafe.Pointer(&dst)), 0, uintptr(unsafe.Pointer(&row)),
		uintptr(unsafe.Pointer(&src)))
	switch windows.Errno(r) {
	case 0:
		return true, nil
	case windows.ERROR_NETWORK_UNREACHABLE, windows.ERROR_HOST_UNREACHABLE:
		return false, nil
	}
	return false, fmt.Errorf("GetBestRoute2: %w", windows.Errno(r))
}
