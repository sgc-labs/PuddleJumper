// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"encoding/binary"
	"math/rand"
	"net"
	"os"
	"path/filepath"
	"runtime"
	"runtime/debug"
	"strconv"
	"strings"
	"testing"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/geoip"
)

// The old reader (the Tor Project's geoip package, still a dependency for this test only) is the
// oracle: every answer of the compact lists must be its answer (issue sgc-labs/Chappaai#227).

func realLists(t *testing.T) (string, string) {
	t.Helper()
	v4 := filepath.Join("..", "..", "assets", "geoip", "geoip")
	v6 := filepath.Join("..", "..", "assets", "geoip", "geoip6")
	for _, p := range []string{v4, v6} {
		if _, err := os.Stat(p); err != nil {
			t.Fatalf("the shipped list is missing, so nothing would be compared: %v", err)
		}
	}
	return v4, v6
}

func sameAnswer(t *testing.T, old *geoip.Geoip, nw *countryList, ip net.IP, what string) {
	t.Helper()
	wc, wok := old.GetCountryByAddr(ip)
	gc, gok := nw.GetCountryByAddr(ip)
	if wc != gc || wok != gok {
		t.Fatalf("%s %v: old (%q, %v), new (%q, %v)", what, ip, wc, wok, gc, gok)
	}
}

func v4IP(n uint32) net.IP {
	var b [4]byte
	binary.BigEndian.PutUint32(b[:], n)
	return net.IP(b[:])
}

// add1 adds delta (+1 or -1) to a 16-byte address, wrapping.
func add1(a [16]byte, delta int) net.IP {
	out := a
	if delta > 0 {
		for i := 15; i >= 0; i-- {
			out[i]++
			if out[i] != 0 {
				break
			}
		}
	} else {
		for i := 15; i >= 0; i-- {
			out[i]--
			if out[i] != 0xff {
				break
			}
		}
	}
	return net.IP(out[:])
}

func TestCountryListMatchesTheOldPackageOnTheRealLists(t *testing.T) {
	p4, p6 := realLists(t)
	old, err := geoip.New(p4, p6)
	if err != nil {
		t.Fatal(err)
	}
	nw, err := loadCountryLists(p4, p6)
	if err != nil {
		t.Fatal(err)
	}
	if len(nw.v4Lo) < 300000 || len(nw.v6Lo) < 200000 {
		t.Fatalf("the lists look short: %d and %d ranges", len(nw.v4Lo), len(nw.v6Lo))
	}
	found := 0
	// every range boundary: start, start-1, end, end+1
	for i := range nw.v4Lo {
		for _, n := range []uint32{nw.v4Lo[i], nw.v4Lo[i] - 1, nw.v4Hi[i], nw.v4Hi[i] + 1} {
			sameAnswer(t, old, nw, v4IP(n), "IPv4 boundary")
		}
		if _, ok := nw.GetCountryByAddr(v4IP(nw.v4Lo[i])); ok {
			found++
		}
	}
	for i := range nw.v6Lo {
		for _, ip := range []net.IP{net.IP(nw.v6Lo[i][:]), add1(nw.v6Lo[i], -1), net.IP(nw.v6Hi[i][:]), add1(nw.v6Hi[i], 1)} {
			sameAnswer(t, old, nw, ip, "IPv6 boundary")
		}
		if _, ok := nw.GetCountryByAddr(net.IP(nw.v6Lo[i][:])); ok {
			found++
		}
	}
	if found < 500000 {
		t.Fatalf("only %d range starts were found in the lists: the comparison would be vacuous", found)
	}
	// a random sample: any address, and an address inside or near a random range
	r := rand.New(rand.NewSource(227))
	for i := 0; i < 300000; i++ {
		sameAnswer(t, old, nw, v4IP(r.Uint32()), "IPv4 random")
		k := r.Intn(len(nw.v4Lo))
		sameAnswer(t, old, nw, v4IP(nw.v4Lo[k]+uint32(r.Int63n(int64(nw.v4Hi[k]-nw.v4Lo[k])+1))), "IPv4 inside")
		var a [16]byte
		r.Read(a[:])
		sameAnswer(t, old, nw, net.IP(a[:]), "IPv6 random")
		k = r.Intn(len(nw.v6Lo))
		in := nw.v6Lo[k]
		copy(in[8:], a[8:]) // same top half as the range's start: usually inside or near it
		sameAnswer(t, old, nw, net.IP(in[:]), "IPv6 near")
	}
	// the odd forms of an address
	for _, s := range []string{"::ffff:8.8.8.8", "::ffff:192.0.2.1", "127.0.0.1", "::1", "2001:db8::1", "0.0.0.0", "255.255.255.255", "::", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff"} {
		sameAnswer(t, old, nw, net.ParseIP(s), "form "+s)
		sameAnswer(t, old, nw, net.ParseIP(s).To16(), "16-byte "+s)
	}
	for _, bad := range []net.IP{nil, {}, {1}, {1, 2, 3, 4, 5}} {
		sameAnswer(t, old, nw, bad, "malformed")
	}
}

func writeList(t *testing.T, name, text string) string {
	t.Helper()
	p := filepath.Join(t.TempDir(), name)
	if err := os.WriteFile(p, []byte(text), 0o600); err != nil {
		t.Fatal(err)
	}
	return p
}

func TestCountryListMatchesTheOldPackageOnOddLists(t *testing.T) {
	// not in order, overlapping, odd country text, IPv4 on an IPv6 line, CRLF endings, comments
	v4 := "# header\r\n3221225984,3221226239,AU\r\n1,5,zz\r\n100,200,Hello World\r\n150,160,XX\r\n4294967000,4294967295,ZZ\r\n0,0,??\r\n"
	v6 := "# c\n2001:db8::,2001:db8::ffff,AU\n::1,::1,LO\n192.0.2.4,192.0.2.9,V4\nffff::,ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff,TOP\n10::,5::,BACKWARDS\n"
	p4, p6 := writeList(t, "a", v4), writeList(t, "b", v6)
	old, err := geoip.New(p4, p6)
	if err != nil {
		t.Fatal(err)
	}
	nw, err := loadCountryLists(p4, p6)
	if err != nil {
		t.Fatal(err)
	}
	r := rand.New(rand.NewSource(1))
	for _, n := range []uint32{0, 1, 3, 5, 6, 99, 100, 150, 155, 160, 161, 200, 201, 3221225983, 3221225984, 3221226239, 3221226240, 4294966999, 4294967000, 4294967295} {
		sameAnswer(t, old, nw, v4IP(n), "odd v4")
	}
	for i := 0; i < 2000; i++ {
		sameAnswer(t, old, nw, v4IP(uint32(r.Intn(300))), "odd v4 small")
	}
	for _, s := range []string{"2001:db8::", "2001:db8::ffff", "2001:db8::10000", "::1", "::", "::2", "10::", "6::", "ffff::", "ffff:1::", "::ffff:192.0.2.5", "192.0.2.4"} {
		sameAnswer(t, old, nw, net.ParseIP(s), "odd v6 "+s)
	}
	for i := 0; i < 2000; i++ {
		var a [16]byte
		r.Read(a[:2])
		sameAnswer(t, old, nw, net.IP(a[:]), "odd v6 random")
	}
}

func TestCountryListRefusesWhatTheOldPackageRefused(t *testing.T) {
	good4, good6 := writeList(t, "g4", "1,2,AA\n"), writeList(t, "g6", "::1,::2,AA\n")
	cases := map[string][2]string{
		"two fields":        {"1,2\n", "::1,::2,AA\n"},
		"four fields":       {"1,2,AA,BB\n", "::1,::2,AA\n"},
		"not a number":      {"a,2,AA\n", "::1,::2,AA\n"},
		"second not number": {"1,b,AA\n", "::1,::2,AA\n"},
		"too big":           {"1,4294967296,AA\n", "::1,::2,AA\n"},
		"negative":          {"-1,2,AA\n", "::1,::2,AA\n"},
		"plus sign":         {"+1,2,AA\n", "::1,::2,AA\n"},
		"empty number":      {",2,AA\n", "::1,::2,AA\n"},
		"v6 two fields":     {"1,2,AA\n", "::1,::2\n"},
		"v6 bad low":        {"1,2,AA\n", "nope,::2,AA\n"},
		"v6 bad high":       {"1,2,AA\n", "::1,nope,AA\n"},
		"v6 four fields":    {"1,2,AA\n", "::1,::2,AA,B\n"},
		"line over 64 KB":   {"1,2," + strings.Repeat("A", 70000) + "\n", "::1,::2,AA\n"},
	}
	for name, c := range cases {
		p4, p6 := writeList(t, "x4", c[0]), writeList(t, "x6", c[1])
		_, oldErr := geoip.New(p4, p6)
		_, newErr := loadCountryLists(p4, p6)
		if oldErr == nil || newErr == nil {
			t.Errorf("%s: old error %v, new error %v: both must refuse", name, oldErr, newErr)
		}
	}
	if _, err := loadCountryLists(filepath.Join(t.TempDir(), "missing"), good6); err == nil {
		t.Error("a missing IPv4 list loaded")
	}
	if _, err := loadCountryLists(good4, filepath.Join(t.TempDir(), "missing")); err == nil {
		t.Error("a missing IPv6 list loaded")
	}
	// the one difference, on purpose: a blank line made the old package panic
	blank := writeList(t, "blank", "1,2,AA\n\n3,4,BB\n")
	func() {
		defer func() {
			if recover() == nil {
				t.Error("the old package no longer panics on a blank line: the documented difference has gone, update the notes")
			}
		}()
		geoip.New(blank, good6)
	}()
	if _, err := loadCountryLists(blank, good6); err == nil {
		t.Error("a blank line loaded")
	}
	// and the happy case
	l, err := loadCountryLists(good4, good6)
	if err != nil {
		t.Fatal(err)
	}
	if c, ok := l.GetCountryByAddr(net.ParseIP("0.0.0.1")); !ok || c != "AA" {
		t.Errorf("got %q %v", c, ok)
	}
}

func TestHostGeoIPUsesTheCompactListsAndKeepsItsRules(t *testing.T) {
	dir := t.TempDir()
	for name, text := range map[string]string{"geoip": "3221225984,3221226239,AU\n", "geoip6": "2001:db8::,2001:db8::ffff,AU\n"} {
		if err := os.WriteFile(filepath.Join(dir, name), []byte(text), 0o600); err != nil {
			t.Fatal(err)
		}
	}
	h := &Host{confPath: filepath.Join(dir, "snowflake.conf"), cfg: Config{GeoIP: "geoip", GeoIPv6: "geoip6"}}
	g := h.geoIP()
	l, ok := g.(*countryList)
	if !ok {
		t.Fatalf("the host's lists are %T, not the compact lists", g)
	}
	if c, found := l.GetCountryByAddr(net.ParseIP("192.0.2.4")); !found || c != "AU" {
		t.Errorf("192.0.2.4: %q %v", c, found)
	}
	if h.geoIP() != g {
		t.Error("the same two names read the lists again")
	}
	h.cfg.GeoIPv6 = ""
	if h.geoIP() != nil {
		t.Error("one name only: the host must carry on without lists")
	}
	h.cfg = Config{GeoIP: "nope", GeoIPv6: "nope6"}
	if h.geoIP() != nil {
		t.Error("lists that cannot be read: the host must carry on without lists")
	}
}

// Lists that cannot be read when one run starts are read again when the next one starts:
// a failed load does not settle the two names (a list being replaced, say).
func TestHostGeoIPTriesAgainAfterAFailedLoad(t *testing.T) {
	dir := t.TempDir()
	h := &Host{confPath: filepath.Join(dir, "snowflake.conf"), cfg: Config{GeoIP: "geoip", GeoIPv6: "geoip6"}}
	if h.geoIP() != nil {
		t.Fatal("lists that are not there loaded")
	}
	if err := os.WriteFile(filepath.Join(dir, "geoip"), []byte("3221225984,3221226239,AU\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	if h.geoIP() != nil {
		t.Fatal("one list of two loaded")
	}
	if err := os.WriteFile(filepath.Join(dir, "geoip6"), []byte("2001:db8::,2001:db8::ffff,AU\n"), 0o600); err != nil {
		t.Fatal(err)
	}
	g := h.geoIP()
	if g == nil {
		t.Fatal("the lists were not read again once they could be")
	}
	if c, found := g.GetCountryByAddr(net.ParseIP("192.0.2.4")); !found || c != "AU" {
		t.Errorf("192.0.2.4: %q %v", c, found)
	}
	if h.geoIP() != g {
		t.Error("lists read once were read again")
	}
}

// Measurement for issue sgc-labs/Chappaai#227, not a check: CHAPPAAI_GEO_MEASURE=old|new|tuned go test -run
// TestMeasureGeoMemory -v. It reads the two real lists the way each reader does and prints the
// live heap (after a collection) and what the program holds from the system.
func TestMeasureGeoMemory(t *testing.T) {
	mode := os.Getenv("CHAPPAAI_GEO_MEASURE")
	if mode == "" {
		t.Skip("a measurement, run with CHAPPAAI_GEO_MEASURE=old|new|tuned")
	}
	p4, p6 := realLists(t)
	var keep any
	var before runtime.MemStats
	runtime.GC()
	runtime.ReadMemStats(&before)
	start := time.Now()
	switch mode {
	case "old":
		g, err := geoip.New(p4, p6)
		if err != nil {
			t.Fatal(err)
		}
		keep = g
	default:
		l, err := loadCountryLists(p4, p6)
		if err != nil {
			t.Fatal(err)
		}
		keep = l
	}
	took := time.Since(start)
	var after, settled runtime.MemStats
	runtime.ReadMemStats(&after)
	if mode == "new" || mode == "tuned" {
		debug.FreeOSMemory()
	}
	if mode == "old" {
		runtime.GC()
	}
	runtime.ReadMemStats(&settled)
	t.Logf("%s: load %v; right after the load HeapAlloc %d MB HeapSys %d MB Sys %d MB; after one collection HeapAlloc %d MB HeapInuse %d MB HeapReleased %d MB Sys %d MB",
		mode, took, (after.HeapAlloc-before.HeapAlloc)>>20, after.HeapSys>>20, after.Sys>>20, settled.HeapAlloc>>20, settled.HeapInuse>>20, settled.HeapReleased>>20, settled.Sys>>20)
	if s := os.Getenv("CHAPPAAI_GEO_HOLD"); s != "" {
		n, _ := strconv.Atoi(s)
		time.Sleep(time.Duration(n) * time.Second)
	}
	runtime.KeepAlive(keep)
}
