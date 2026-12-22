// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// Command verinfo writes the Windows version information of sgc-snowflake.exe (issue
// sgc-labs/PuddleJumper#99) as a resource object, rsrc_windows_amd64.syso, that go build links
// into the program in snowflake\host. snowflake\build.ps1 runs it before each of its two builds
// and deletes the file after; nothing else uses it.
//
// The version is the program's own, not Puddle Jumper's, so that the pinned hash does not change
// at every release: the Tor Project's Snowflake version from host\go.mod, then the host's own
// hostVersion from host\host.go as a fourth number. The output holds nothing from the clock:
// tc-hib/winres writes every time stamp as zero and sorts what it writes.
package main

import (
	"bytes"
	"errors"
	"flag"
	"fmt"
	"os"
	"path/filepath"
	"regexp"
	"strconv"

	"github.com/tc-hib/winres"
	"github.com/tc-hib/winres/version"
)

const (
	upstreamModule = "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2"
	objectName     = "rsrc_windows_amd64.syso"
)

// The strings Windows shows in the program's Properties and in Task Manager. The other
// programs of Puddle Jumper give the same company, product and copyright (Directory.Build.props).
var details = [][2]string{
	{version.CompanyName, "SGC Labs"},
	{version.ProductName, "Puddle Jumper"},
	{version.FileDescription, "Tor Snowflake, run by Puddle Jumper"},
	{version.LegalCopyright, "Copyright (C) 2026 SGC Labs contributors"},
	{version.OriginalFilename, "sgc-snowflake.exe"},
	{version.InternalName, "sgc-snowflake"},
}

var (
	upstreamLine = regexp.MustCompile(`(?m)^\s*` + regexp.QuoteMeta(upstreamModule) + ` v(\d{1,5})\.(\d{1,5})\.(\d{1,5})\s*(?://.*)?$`)
	hostLine     = regexp.MustCompile(`(?m)^\s*hostVersion\s*=\s*"(\d{1,5})"`)
)

// versions reads the Snowflake version from go.mod and hostVersion from host.go, in hostDir.
func versions(hostDir string) (product, file string, err error) {
	mod, err := os.ReadFile(filepath.Join(hostDir, "go.mod"))
	if err != nil {
		return "", "", err
	}
	src, err := os.ReadFile(filepath.Join(hostDir, "host.go"))
	if err != nil {
		return "", "", err
	}
	up := upstreamLine.FindAllSubmatch(mod, -1)
	if len(up) != 1 {
		return "", "", fmt.Errorf("go.mod names %s with a plain version %d times, not once", upstreamModule, len(up))
	}
	hv := hostLine.FindAllSubmatch(src, -1)
	if len(hv) != 1 {
		return "", "", fmt.Errorf("host.go sets hostVersion to a number %d times, not once", len(hv))
	}
	// Windows keeps each number in 16 bits, and winres cuts a larger one off without an error
	for _, n := range append(up[0][1:4:4], hv[0][1]) {
		if _, err := strconv.ParseUint(string(n), 10, 16); err != nil {
			return "", "", fmt.Errorf("%s is too large for a part of a Windows version (65535 at most)", n)
		}
	}
	product = fmt.Sprintf("%s.%s.%s", up[0][1], up[0][2], up[0][3])
	return product, product + "." + string(hv[0][1]), nil
}

// object makes the resource object's bytes.
func object(product, file string) ([]byte, error) {
	vi := version.Info{}
	for _, d := range details {
		if err := vi.Set(version.LangDefault, d[0], d[1]); err != nil {
			return nil, err
		}
	}
	vi.SetProductVersion(product)
	vi.SetFileVersion(file)
	rs := winres.ResourceSet{}
	rs.SetVersionInfo(vi)
	if rs.Count() != 1 {
		return nil, errors.New("the version information did not make exactly one resource")
	}
	var b bytes.Buffer
	if err := rs.WriteObject(&b, winres.ArchAMD64); err != nil {
		return nil, err
	}
	return b.Bytes(), nil
}

func main() {
	hostDir := flag.String("host", "", "the folder holding host.go and go.mod; the object is written there")
	flag.Parse()
	if *hostDir == "" || flag.NArg() != 0 {
		fmt.Fprintln(os.Stderr, "usage: verinfo -host <snowflake\\host>")
		os.Exit(2)
	}
	product, file, err := versions(*hostDir)
	if err == nil {
		var b []byte
		if b, err = object(product, file); err == nil {
			err = os.WriteFile(filepath.Join(*hostDir, objectName), b, 0o644)
		}
	}
	if err != nil {
		fmt.Fprintln(os.Stderr, "verinfo:", err)
		os.Exit(1)
	}
	fmt.Printf("Wrote %s: version %s (product %s).\n", objectName, file, product)
}
