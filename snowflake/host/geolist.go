// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"bufio"
	"bytes"
	"crypto/sha1"
	"encoding/hex"
	"fmt"
	"io"
	"log"
	"net"
	"os"
	"sort"
	"strconv"
)

// countryList is the two country lists (IPv4 and IPv6) as compact, sorted arrays. It answers
// exactly what the Tor Project's geoip package (module gitlab.torproject.org/tpo/anti-censorship/
// geoip, the one this host used before, issue sgc-labs/Chappaai#227) answers, and it is what the proxy library
// calls through its GeoIP interface (proxy/lib/snowflake.go: GetCountryByAddr, once per
// connection that ends). The library does not load the lists: this host does, in geoIP().
//
// Why it exists: the upstream package keeps every range as two net.IP slices (24 bytes of slice
// header each, plus a 16-byte array each, 8 bytes of rounding more) and a country string, about
// 100 bytes a range, and the lists have 684,000 ranges: 101 MB of live heap in a program that
// otherwise idles. Here a range is 10 bytes (IPv4) or 34 bytes (IPv6) and the 250 or so country
// names are kept once: about 14 MB.
//
// What is kept, on purpose, so that every answer is the same:
//   - the lookup is the same binary search (sort.Search on "the high end is not below the
//     address"), then a check that the address is not below the low end of the range it lands
//     on. It runs on whatever order the file had, so even an unsorted list gives the answer
//     the old package gave;
//   - an IPv4 address (net.IP.To4 not nil, which includes IPv4 in IPv6 form) is looked up in the
//     IPv4 list, anything else in the IPv6 list; an IPv6 line's addresses are compared in their
//     16-byte form, as the old package did (so an IPv4 address written on an IPv6 line is its
//     IPv4-in-IPv6 form);
//   - the country is any text without a comma, not checked or changed;
//   - a line is `low,high,country`: IPv4 low and high are base-10 whole numbers that fit 32 bits
//     (strconv.ParseUint, as before), IPv6 ones are net.ParseIP text; a line starting # is
//     skipped; a line that is not three fields, or has an address that does not parse, makes the
//     whole load fail, and the host carries on without lists; a line longer than 64 KB fails the
//     load (bufio.Scanner's limit, as before);
//   - the two log lines of a load ("Using geoip file ... with checksum <SHA-1>" and "Loaded N
//     entries into table") are the same text.
//
// What differs, and why it is safe: a blank line made the old package panic (it indexed the
// first character of an empty line); this one fails the load like any other bad line, so the
// host logs "could not be read" and carries on. Chappa'ai checks every line before it writes a
// list (GeoIpLists.Problem), so neither can happen on a list Chappa'ai wrote. More than 65,535
// different country texts fail the load (the lists have about 250). The old package's lock is
// gone: the arrays never change after the load, so readers need none.
type countryList struct {
	names []string // distinct country texts; the arrays hold indexes into it

	v4Lo, v4Hi []uint32
	v4CC       []uint16

	v6Lo, v6Hi [][16]byte
	v6CC       []uint16
}

// loadCountryLists reads the IPv4 list and then the IPv6 list. Any failure returns an error and
// no list.
func loadCountryLists(v4Path, v6Path string) (*countryList, error) {
	l := &countryList{}
	idx := map[string]uint16{}
	if err := loadCountryFile(v4Path, func(lo, hi, cc []byte) error {
		a, err := parseV4Number(lo)
		if err != nil {
			return err
		}
		b, err := parseV4Number(hi)
		if err != nil {
			return err
		}
		c, err := l.countryIndex(idx, cc)
		if err != nil {
			return err
		}
		l.v4Lo, l.v4Hi, l.v4CC = append(l.v4Lo, a), append(l.v4Hi, b), append(l.v4CC, c)
		return nil
	}); err != nil {
		return nil, err
	}
	if err := loadCountryFile(v6Path, func(lo, hi, cc []byte) error {
		a := net.ParseIP(string(lo)).To16()
		b := net.ParseIP(string(hi)).To16()
		if a == nil || b == nil {
			return fmt.Errorf("")
		}
		c, err := l.countryIndex(idx, cc)
		if err != nil {
			return err
		}
		l.v6Lo, l.v6Hi, l.v6CC = append(l.v6Lo, [16]byte(a)), append(l.v6Hi, [16]byte(b)), append(l.v6CC, c)
		return nil
	}); err != nil {
		return nil, err
	}
	l.compact()
	return l, nil
}

// compact copies each array into one of exactly its length: the growing appends of the load
// leave up to a quarter of each array spare, and the old copies are garbage for the one
// collection the caller runs after the load.
func (l *countryList) compact() {
	l.v4Lo = append(make([]uint32, 0, len(l.v4Lo)), l.v4Lo...)
	l.v4Hi = append(make([]uint32, 0, len(l.v4Hi)), l.v4Hi...)
	l.v4CC = append(make([]uint16, 0, len(l.v4CC)), l.v4CC...)
	l.v6Lo = append(make([][16]byte, 0, len(l.v6Lo)), l.v6Lo...)
	l.v6Hi = append(make([][16]byte, 0, len(l.v6Hi)), l.v6Hi...)
	l.v6CC = append(make([]uint16, 0, len(l.v6CC)), l.v6CC...)
}

func (l *countryList) countryIndex(idx map[string]uint16, cc []byte) (uint16, error) {
	if i, ok := idx[string(cc)]; ok { // no allocation: the compiler special-cases map[string(b)]
		return i, nil
	}
	if len(l.names) >= 1<<16 {
		return 0, fmt.Errorf("more than 65535 different country texts")
	}
	s := string(cc)
	i := uint16(len(l.names))
	l.names = append(l.names, s)
	idx[s] = i
	return i, nil
}

// parseV4Number is strconv.ParseUint(s, 10, 32), the old package's parse.
func parseV4Number(b []byte) (uint32, error) {
	n, err := strconv.ParseUint(string(b), 10, 32)
	if err != nil {
		return 0, fmt.Errorf("error parsing IP %s", b)
	}
	return uint32(n), nil
}

// loadCountryFile reads one list line by line and hands each data line's three fields to add.
func loadCountryFile(path string, add func(lo, hi, cc []byte) error) error {
	f, err := os.Open(path)
	if err != nil {
		return err
	}
	defer f.Close()

	hash := sha1.New()
	sc := bufio.NewScanner(io.TeeReader(f, hash))
	n := 0
	for sc.Scan() {
		line := sc.Bytes()
		if len(line) == 0 {
			return fmt.Errorf("provided geoip file is incorrectly formatted. Line is: %+q", sc.Text())
		}
		if line[0] == '#' {
			continue
		}
		c1 := bytes.IndexByte(line, ',')
		if c1 < 0 {
			return fmt.Errorf("provided geoip file is incorrectly formatted. Line is: %+q", sc.Text())
		}
		c2 := bytes.IndexByte(line[c1+1:], ',')
		if c2 < 0 {
			return fmt.Errorf("provided geoip file is incorrectly formatted. Line is: %+q", sc.Text())
		}
		c2 += c1 + 1
		if bytes.IndexByte(line[c2+1:], ',') >= 0 { // a fourth field
			return fmt.Errorf("provided geoip file is incorrectly formatted. Line is: %+q", sc.Text())
		}
		if err := add(line[:c1], line[c1+1:c2], line[c2+1:]); err != nil {
			return fmt.Errorf("provided geoip file is incorrectly formatted. Line is: %+q", sc.Text())
		}
		n++
	}
	if err := sc.Err(); err != nil {
		return err
	}
	log.Println("Using geoip file ", path, " with checksum", hex.EncodeToString(hash.Sum(nil)))
	log.Println("Loaded ", n, " entries into table")
	return nil
}

// GetCountryByAddr returns the country of an address and whether the lists had it. It is the
// proxy library's GeoIP interface.
func (l *countryList) GetCountryByAddr(ip net.IP) (string, bool) {
	if v4 := ip.To4(); v4 != nil {
		k := uint32(v4[0])<<24 | uint32(v4[1])<<16 | uint32(v4[2])<<8 | uint32(v4[3])
		i := sort.Search(len(l.v4Hi), func(i int) bool { return k <= l.v4Hi[i] })
		if i == len(l.v4Hi) || k < l.v4Lo[i] {
			return "", false
		}
		return l.names[l.v4CC[i]], true
	}
	k := ip.To16()
	if k == nil {
		// the old package compared nil with every range: less than any 16-byte address, so
		// never inside one
		return "", false
	}
	i := sort.Search(len(l.v6Hi), func(i int) bool { return bytes.Compare(k, l.v6Hi[i][:]) <= 0 })
	if i == len(l.v6Hi) || bytes.Compare(k, l.v6Lo[i][:]) < 0 {
		return "", false
	}
	return l.names[l.v6CC[i]], true
}
