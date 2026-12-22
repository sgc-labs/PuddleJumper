// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bytes"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/tc-hib/winres/version"
)

func TestTheVersionComesFromTheHostsOwnFiles(t *testing.T) {
	product, file, err := versions(filepath.Join("..", "host"))
	if err != nil {
		t.Fatal(err)
	}
	if !strings.HasPrefix(file, product+".") || strings.Count(product, ".") != 2 || strings.Count(file, ".") != 3 {
		t.Fatalf("product %q, file %q", product, file)
	}
}

func TestOnlyOneUpstreamLineAndOneHostVersionAreTaken(t *testing.T) {
	dir := t.TempDir()
	write := func(name, text string) {
		if err := os.WriteFile(filepath.Join(dir, name), []byte(text), 0o644); err != nil {
			t.Fatal(err)
		}
	}
	write("go.mod", "require (\n\t"+upstreamModule+" v2.15.4\n)\n")
	write("host.go", "const (\n\thostVersion = \"7\"\n)\n")
	if p, f, err := versions(dir); err != nil || p != "2.15.4" || f != p+".7" {
		t.Fatalf("%q %q %v", p, f, err)
	}
	write("go.mod", "\t"+upstreamModule+" v2.16.0-rc1\n")
	if _, _, err := versions(dir); err == nil {
		t.Fatal("a pre-release version was taken")
	}
	write("go.mod", "\t"+upstreamModule+" v2.15.4\n\t"+upstreamModule+" v2.15.5\n")
	if _, _, err := versions(dir); err == nil {
		t.Fatal("two versions were taken")
	}
	write("go.mod", "\t"+upstreamModule+" v2.15.4 // indirect\n")
	write("host.go", "hostVersion = \"x\"\n")
	if _, _, err := versions(dir); err == nil {
		t.Fatal("a host version that is not a number was taken")
	}
	// Windows keeps each number in 16 bits
	for _, c := range []struct {
		upstream, host string
		ok             bool
	}{{"2.15.65535", "65535", true}, {"2.15.65536", "7", false}, {"65536.15.4", "7", false}, {"2.99999.4", "7", false}, {"2.15.4", "65536", false}} {
		write("go.mod", "\t"+upstreamModule+" v"+c.upstream+"\n")
		write("host.go", "hostVersion = \""+c.host+"\"\n")
		if p, f, err := versions(dir); (err == nil) != c.ok || (c.ok && (p != c.upstream || f != p+"."+c.host)) {
			t.Errorf("%s and %s: %q %q %v", c.upstream, c.host, p, f, err)
		}
	}
}

// the file version is built up, so no four-number literal appears (the repository's personal-data check reads one as an address)
const testProduct, testFile = "2.15.4", testProduct + ".1"

func TestTheObjectIsTheSameEveryTimeAndSaysWhatItShould(t *testing.T) {
	a, err := object(testProduct, testFile)
	if err != nil {
		t.Fatal(err)
	}
	b, err := object(testProduct, testFile)
	if err != nil {
		t.Fatal(err)
	}
	if !bytes.Equal(a, b) {
		t.Fatal("two runs gave different bytes")
	}
	if a[0] != 0x64 || a[1] != 0x86 { // IMAGE_FILE_MACHINE_AMD64
		t.Fatalf("machine %#x%02x", a[1], a[0])
	}
	if a[4]|a[5]|a[6]|a[7] != 0 { // the COFF header's time stamp
		t.Fatal("the object has a time stamp")
	}

	utf16 := func(s string) []byte {
		var b []byte
		for _, r := range s {
			b = append(b, byte(r), byte(r>>8))
		}
		return b
	}
	for _, d := range append(details, [2]string{version.FileVersion, testFile}, [2]string{version.ProductVersion, testProduct}) {
		if !bytes.Contains(a, utf16(d[1])) {
			t.Errorf("%s %q is not in the object", d[0], d[1])
		}
	}
	vi := version.Info{}
	vi.SetProductVersion(testProduct)
	vi.SetFileVersion(testFile)
	if vi.FileVersion != [4]uint16{2, 15, 4, 1} || vi.ProductVersion != [4]uint16{2, 15, 4, 0} {
		t.Errorf("fixed versions %v and %v", vi.FileVersion, vi.ProductVersion)
	}
}
