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

// countryList holds the IPv4 and IPv6 country lists as compact arrays. It gives the same
// answers as the Tor Project's geoip package, which this host used before, in far less memory.
// The proxy library calls it through its GeoIP interface. The host loads it in geoIP().
// See docs/snowflake-host-design-notes.md, "Compact country lists".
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
