// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestConfigValid(t *testing.T) {
	c, err := ParseConfig([]byte("# Chappa'ai\r\nCapacity=20\r\nMetricsPort=9981\r\nCapGB=100\r\nCapDay=15\r\nPauseOnBattery=1\r\nGeoIP=geoip\r\nGeoIPv6=geoip6\r\nEnabled=0\r\n\r\n"))
	if err != nil {
		t.Fatal(err)
	}
	want := Config{Capacity: 20, MetricsPort: 9981, CapGB: 100, CapDay: 15, PauseOnBattery: true, GeoIP: "geoip", GeoIPv6: "geoip6", Enabled: false, KeepLogs: true}
	if c != want {
		t.Fatalf("got %+v, want %+v", c, want)
	}
}

func TestConfigDefaults(t *testing.T) {
	c, err := ParseConfig([]byte("MetricsPort=9981\n"))
	if err != nil {
		t.Fatal(err)
	}
	if c.Capacity != 10 || c.CapDay != 1 || !c.Enabled || c.CapGB != 0 || c.PauseOnBattery || c.TestRun || c.Broker != "" {
		t.Fatalf("defaults: %+v", c)
	}
}

// KeepLogs is on when it is not there, and only 0 or 1 are taken; off is written (and read
// back) as KeepLogs=0, and on is not written at all, so a conf from before the key is unchanged.
func TestConfigKeepLogs(t *testing.T) {
	c, err := ParseConfig([]byte("MetricsPort=9981\n"))
	if err != nil || !c.KeepLogs {
		t.Fatalf("absent: %+v, %v", c, err)
	}
	for text, want := range map[string]bool{"KeepLogs=1\n": true, "KeepLogs=0\r\n": false} {
		c, err := ParseConfig([]byte("MetricsPort=9981\n" + text))
		if err != nil || c.KeepLogs != want {
			t.Fatalf("%q: %+v, %v", text, c, err)
		}
	}
	for _, bad := range []string{"KeepLogs=2\n", "KeepLogs=\n", "KeepLogs=true\n", "KeepLogs=00\n", "KeepLogs= 0\n", "KeepLogs=0\nKeepLogs=0\n", "keeplogs=0\n"} {
		if _, err := ParseConfig([]byte("MetricsPort=9981\n" + bad)); err == nil {
			t.Errorf("%q was taken", bad)
		}
	}
	off := defaultConfig()
	off.MetricsPort, off.KeepLogs = 9981, false
	back, err := ParseConfig([]byte(off.Format()))
	if err != nil || back != off || !strings.Contains(off.Format(), "KeepLogs=0\n") {
		t.Fatalf("round trip: %+v, %v", back, err)
	}
	on := off
	on.KeepLogs = true
	if strings.Contains(on.Format(), "KeepLogs") {
		t.Fatalf("a conf that keeps logs names the key: %q", on.Format())
	}
}

func TestConfigCapSpread(t *testing.T) {
	c, err := ParseConfig([]byte("MetricsPort=9981\nCapGB=30\nCapSpread=1\n"))
	if err != nil || !c.CapSpread || c.CapGB != 30 {
		t.Fatalf("%+v, %v", c, err)
	}
	c2, err := ParseConfig([]byte(c.Format()))
	if err != nil || c2 != c {
		t.Fatalf("round trip: %+v, %v", c2, err)
	}
	// it is off unless the file says so, and written only when on, so an old file reads back the same
	c, err = ParseConfig([]byte("MetricsPort=9981\nCapSpread=0\n"))
	if err != nil || c.CapSpread || strings.Contains(c.Format(), "CapSpread") {
		t.Fatalf("%+v, %v", c, err)
	}
}

// The test STUN server may be on both of this PC's own addresses, and on no other.
func TestConfigStunBothFamilies(t *testing.T) {
	conf := func(stun string) []byte {
		return []byte("MetricsPort=9981\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\nStun=" + stun + "\nNatProbe=http://127.0.0.1:9/\n")
	}
	both := "stun:127.0.0.1:9,stun:[::1]:65535"
	if c, err := ParseConfig(conf(both)); err != nil || c.Stun != both {
		t.Fatalf("%q, %v", c.Stun, err)
	}
	for _, s := range []string{
		"stun:[::1]:9", "stun:127.0.0.1:9,", "stun:127.0.0.1:9,stun:[::1]", "stun:127.0.0.1:9,stun:[::1]:0",
		"stun:127.0.0.1:9,stun:[2001:db8::1]:9", "stun:127.0.0.1:9,stun:[::]:9", "stun:127.0.0.1:9,stun:[::1%1]:9",
		"stun:127.0.0.1:9,stun:[::ffff:192.0.2.1]:9", "stun:192.0.2.1:9,stun:[::1]:9", "stun:127.0.0.1:9,turn:[::1]:9",
		"stun:127.0.0.1:9,stun:[::1]:9,stun:192.0.2.1:9", "stun:127.0.0.1:9,stun:[::1]:9.example", "stun:127.0.0.1:9 ,stun:[::1]:9",
	} {
		if _, err := ParseConfig(conf(s)); err == nil {
			t.Errorf("%s: accepted", s)
		}
	}
}

func TestConfigTestRun(t *testing.T) {
	text := "MetricsPort=9981\nTestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9981/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/probe\n"
	c, err := ParseConfig([]byte(text))
	if err != nil {
		t.Fatal(err)
	}
	if !c.TestRun || c.Broker != "http://127.0.0.1:9/" || c.Relay != "ws://127.0.0.1:9981/" || c.Stun != "stun:127.0.0.1:9" || c.NatProbe != "http://127.0.0.1:9/probe" {
		t.Fatalf("got %+v", c)
	}
	// Format writes what ParseConfig reads
	c2, err := ParseConfig([]byte(c.Format()))
	if err != nil || c2 != c {
		t.Fatalf("round trip: %+v, %v", c2, err)
	}
}

func TestConfigRefusals(t *testing.T) {
	base := "MetricsPort=9981\n"
	test := "TestRun=1\nBroker=http://127.0.0.1:9/\nRelay=ws://127.0.0.1:9/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/\n"
	cases := map[string]string{
		"unknown key":                 base + "Verbose=1\n",
		"lower-case key":              base + "capacity=5\n",
		"key twice":                   base + "Capacity=5\nCapacity=6\n",
		"no equals":                   base + "Capacity\n",
		"space before value":          base + "Capacity= 5\n",
		"space after key":             base + "Capacity =5\n",
		"trailing space":              base + "Capacity=5 \n",
		"MetricsPort missing":         "Capacity=5\n",
		"Capacity too high":           base + "Capacity=201\n",
		"Capacity negative":           base + "Capacity=-1\n",
		"Capacity plus sign":          base + "Capacity=+5\n",
		"Capacity leading zero":       base + "Capacity=05\n",
		"Capacity not a number":       base + "Capacity=ten\n",
		"MetricsPort too low":         "MetricsPort=80\n",
		"MetricsPort too high":        "MetricsPort=65536\n",
		"CapGB too high":              base + "CapGB=1000000\n",
		"CapDay zero":                 base + "CapDay=0\n",
		"CapDay 29":                   base + "CapDay=29\n",
		"CapSpread 2":                 base + "CapSpread=2\n",
		"CapSpread yes":               base + "CapSpread=yes\n",
		"CapSpread twice":             base + "CapSpread=1\nCapSpread=1\n",
		"PauseOnBattery 2":            base + "PauseOnBattery=2\n",
		"Enabled yes":                 base + "Enabled=yes\n",
		"GeoIP relative path":         base + "GeoIP=..\\geoip\n",
		"GeoIP dots":                  base + "GeoIP=a..b\n",
		"GeoIP absolute path":         base + "GeoIP=C:\\geoip\n",
		"GeoIP forward slash":         base + "GeoIP=data/geoip\n",
		"GeoIP drive stream":          base + "GeoIP=geoip:stream\n",
		"GeoIP device name":           base + "GeoIP=NUL\n",
		"GeoIP device with extension": base + "GeoIPv6=com1.txt\n",
		"GeoIP trailing dot":          base + "GeoIP=geoip.\n",
		"Broker without TestRun":      base + "Broker=http://127.0.0.1:9/\n",
		"Relay without TestRun":       base + "Relay=ws://127.0.0.1:9/\n",
		"Stun without TestRun":        base + "Stun=stun:127.0.0.1:9\n",
		"NatProbe without TestRun":    base + "NatProbe=http://127.0.0.1:9/\n",
		"test keys with TestRun=0":    base + strings.Replace(test, "TestRun=1", "TestRun=0", 1),
		"TestRun without endpoints":   base + "TestRun=1\n",
		"TestRun missing Stun":        base + strings.Replace(test, "Stun=stun:127.0.0.1:9\n", "", 1),
		"Broker not loopback":         base + strings.Replace(test, "Broker=http://127.0.0.1:9/", "Broker=http://192.0.2.1:9/", 1),
		"Broker by name":              base + strings.Replace(test, "Broker=http://127.0.0.1:9/", "Broker=http://localhost:9/", 1),
		"Broker real":                 base + strings.Replace(test, "Broker=http://127.0.0.1:9/", "Broker=https://snowflake-broker.torproject.net/", 1),
		"Broker without port":         base + strings.Replace(test, "Broker=http://127.0.0.1:9/", "Broker=http://127.0.0.1/", 1),
		"Broker with user":            base + strings.Replace(test, "Broker=http://127.0.0.1:9/", "Broker=http://u@127.0.0.1:9/", 1),
		"Broker other loopback":       base + strings.Replace(test, "Broker=http://127.0.0.1:9/", "Broker=http://127.0.0.2:9/", 1),
		"Relay http scheme":           base + strings.Replace(test, "Relay=ws://127.0.0.1:9/", "Relay=http://127.0.0.1:9/", 1),
		"Relay not loopback":          base + strings.Replace(test, "Relay=ws://127.0.0.1:9/", "Relay=wss://snowflake.torproject.net:443/", 1),
		"Stun not loopback":           base + strings.Replace(test, "Stun=stun:127.0.0.1:9", "Stun=stun:stun.l.google.com:19302", 1),
		"Stun two servers":            base + strings.Replace(test, "Stun=stun:127.0.0.1:9", "Stun=stun:127.0.0.1:9,stun:192.0.2.1:9", 1),
		"NatProbe ws scheme":          base + strings.Replace(test, "NatProbe=http://127.0.0.1:9/", "NatProbe=ws://127.0.0.1:9/", 1),
		"byte-order mark":             "\xef\xbb\xbf" + base,
		"non-ASCII":                   base + "GeoIP=g\xc3\xa9oip\n",
		"NUL byte":                    base + "Capacity=5\x00\n",
		"tab":                         base + "Capacity=\t5\n",
		"too big":                     base + strings.Repeat("# padding\n", 410),
	}
	for name, text := range cases {
		if _, err := ParseConfig([]byte(text)); err == nil {
			t.Errorf("%s: accepted", name)
		}
	}
}

func TestConfigSizeLimit(t *testing.T) {
	text := "MetricsPort=9981\n"
	text += "#" + strings.Repeat("x", maxConfigSize-len(text)-2) + "\n"
	if len(text) != maxConfigSize {
		t.Fatalf("test text is %d bytes", len(text))
	}
	if _, err := ParseConfig([]byte(text)); err != nil {
		t.Fatalf("exactly 4 KB refused: %v", err)
	}
	if _, err := ParseConfig([]byte(text + "\n")); err == nil {
		t.Fatal("4 KB + 1 accepted")
	}
}

// The files Chappa'ai's setup and settings tools write (tools\ChappaaiSnowflake.ps1, New-SnowflakeConf):
// tests\Test-Chappaai.ps1 checks that New-SnowflakeConf gives these bytes, and this test that the
// host reads them as meant, so the two sides cannot drift apart.
func TestConfigChappaaiWritten(t *testing.T) {
	for _, tc := range []struct {
		file string
		want Config
	}{
		{"chappaai-written.conf", Config{Capacity: 20, MetricsPort: 23456, CapGB: 100, CapDay: 15, PauseOnBattery: true, GeoIP: "geoip", GeoIPv6: "geoip6", Enabled: true, KeepLogs: true}},
		{"chappaai-written-nologs.conf", Config{Capacity: 20, MetricsPort: 23456, CapGB: 100, CapDay: 15, PauseOnBattery: true, GeoIP: "geoip", GeoIPv6: "geoip6", Enabled: true, KeepLogs: false}},
		{"chappaai-written-spread.conf", Config{Capacity: 10, MetricsPort: 20000, CapGB: 100, CapDay: 1, CapSpread: true, Enabled: true, KeepLogs: true}},
		{"chappaai-written-metered.conf", Config{Capacity: 10, MetricsPort: 20000, CapDay: 1, PauseOnBattery: true, PauseOnMetered: true, Enabled: true, KeepLogs: true}},
		{"chappaai-written-testrun.conf", Config{Capacity: 0, MetricsPort: 1024, CapGB: 0, CapDay: 28, PauseOnBattery: false, Enabled: false, KeepLogs: true,
			TestRun: true, Broker: "http://127.0.0.1:9/", Relay: "ws://127.0.0.1:9/", Stun: "stun:127.0.0.1:9", NatProbe: "http://127.0.0.1:9/"}},
	} {
		data, err := os.ReadFile(filepath.Join("testdata", tc.file))
		if err != nil {
			t.Fatal(err)
		}
		c, err := ParseConfig(data)
		if err != nil {
			t.Fatalf("%s: %v", tc.file, err)
		}
		if c != tc.want {
			t.Fatalf("%s: got %+v, want %+v", tc.file, c, tc.want)
		}
	}
}
