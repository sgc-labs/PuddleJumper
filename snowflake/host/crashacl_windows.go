// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"errors"
	"os"
	"strings"
	"sync"
	"unsafe"

	"golang.org/x/sys/windows"
)

// Crash logs get their own access list, not the data folder's (see crashlog.go).
// Administrators and SYSTEM get full control. The service gets read, write and delete.
// No one else gets access, not even the account that set sharing up, which can read the data folder.
// The list is protected, so nothing is inherited from the folder. OWNER RIGHTS limits
// the file's owner to reading the list.
//
// "The service" is its own service SID (S-1-5-80- plus five numbers), which
// sc sidtype unrestricted puts in the token. The data folder's list uses the same SID.
// Run as a plain program (tests, a developer), the token has no such SID, so the
// token's user is used instead.

const (
	sidAdministrators = "S-1-5-32-544"
	sidSystem         = "S-1-5-18"
	sidOwnerRights    = "S-1-3-4"
	// the data folder's rights for the service (SnowflakeSetupPieces.DataSddl): read, write
	// and delete, but not changing the access list
	crashSelfRights = "0x1301bf"
)

// crashSelf is the SID (or SIDs) that stands for this process in a crash log's list.
var crashSelf = sync.OnceValues(func() ([]string, error) {
	tok, err := windows.OpenCurrentProcessToken()
	if err != nil {
		return nil, err
	}
	defer tok.Close()
	groups, err := tok.GetTokenGroups()
	if err != nil {
		return nil, err
	}
	var sids []string
	for _, g := range groups.AllGroups() {
		// a service's own SID: S-1-5-80 and five numbers (S-1-5-80-0 is all services)
		if s := g.Sid.String(); strings.HasPrefix(s, "S-1-5-80-") && g.Sid.SubAuthorityCount() == 6 {
			sids = append(sids, s)
		}
	}
	if len(sids) == 0 {
		u, err := tok.GetTokenUser()
		if err != nil {
			return nil, err
		}
		sids = append(sids, u.User.Sid.String())
	}
	return sids, nil
})

// privateAttributes gives the security attributes a new crash log is created with.
func privateAttributes() (*windows.SecurityAttributes, error) {
	self, err := crashSelf()
	if err != nil {
		return nil, err
	}
	var b strings.Builder
	b.WriteString("D:P(A;;FA;;;" + sidAdministrators + ")(A;;FA;;;" + sidSystem + ")")
	for _, s := range self {
		b.WriteString("(A;;" + crashSelfRights + ";;;" + s + ")")
	}
	b.WriteString("(A;;RC;;;" + sidOwnerRights + ")")
	sd, err := windows.SecurityDescriptorFromString(b.String())
	if err != nil {
		return nil, err
	}
	sa := &windows.SecurityAttributes{SecurityDescriptor: sd}
	sa.Length = uint32(unsafe.Sizeof(*sa))
	return sa, nil
}

// openPrivate opens path for appending, creating it with the crash logs' own list if it is
// not there. An existing file keeps the list it has (see crashlog.go, openCrashLog).
func openPrivate(path string) (*os.File, error) {
	return createWith(path, windows.FILE_APPEND_DATA|windows.SYNCHRONIZE, windows.OPEN_ALWAYS)
}

// createPrivateNew creates path, which must not exist, for writing, with the crash logs'
// own list.
func createPrivateNew(path string) (*os.File, error) {
	f, err := createWith(path, windows.GENERIC_WRITE, windows.CREATE_NEW)
	if errors.Is(err, windows.ERROR_FILE_EXISTS) {
		err = errors.Join(err, os.ErrExist)
	}
	return f, err
}

func createWith(path string, access, disposition uint32) (*os.File, error) {
	sa, err := privateAttributes()
	if err != nil {
		return nil, &os.PathError{Op: "open", Path: path, Err: err}
	}
	name, err := windows.UTF16PtrFromString(path)
	if err != nil {
		return nil, &os.PathError{Op: "open", Path: path, Err: err}
	}
	h, err := windows.CreateFile(name, access, windows.FILE_SHARE_READ|windows.FILE_SHARE_WRITE|windows.FILE_SHARE_DELETE,
		sa, disposition, windows.FILE_ATTRIBUTE_NORMAL, 0)
	if err != nil {
		return nil, &os.PathError{Op: "open", Path: path, Err: err}
	}
	return os.NewFile(uintptr(h), path), nil
}

// isPrivate says whether the file at path has a protected list that names no one but
// Administrators, SYSTEM, this process (crashSelf) and OWNER RIGHTS.
func isPrivate(path string) (bool, error) {
	self, err := crashSelf()
	if err != nil {
		return false, err
	}
	allowed := map[string]bool{sidAdministrators: true, sidSystem: true, sidOwnerRights: true}
	for _, s := range self {
		allowed[s] = true
	}
	sd, err := windows.GetNamedSecurityInfo(path, windows.SE_FILE_OBJECT, windows.DACL_SECURITY_INFORMATION)
	if err != nil {
		return false, err
	}
	ctl, _, err := sd.Control()
	if err != nil {
		return false, err
	}
	if ctl&windows.SE_DACL_PROTECTED == 0 {
		return false, nil
	}
	dacl, _, err := sd.DACL()
	if err != nil {
		return false, err
	}
	if dacl == nil { // no list at all: everyone may
		return false, nil
	}
	for i := uint16(0); i < dacl.AceCount; i++ {
		var ace *windows.ACCESS_ALLOWED_ACE
		if err := windows.GetAce(dacl, uint32(i), &ace); err != nil {
			return false, err
		}
		switch ace.Header.AceType {
		case windows.ACCESS_DENIED_ACE_TYPE:
			continue // takes away only
		case windows.ACCESS_ALLOWED_ACE_TYPE:
		default:
			return false, nil
		}
		if sid := (*windows.SID)(unsafe.Pointer(&ace.SidStart)); !allowed[sid.String()] {
			return false, nil
		}
	}
	return true, nil
}
