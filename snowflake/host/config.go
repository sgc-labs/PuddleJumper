// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"fmt"
	"net/url"
	"regexp"
	"strconv"
	"strings"
)

// snowflake.conf holds the host's settings. Every value is checked, and an unknown or repeated key is
// refused. Broker, Relay, Stun and NatProbe are for tests only: they need TestRun=1 and must point at
// this PC, so a proxy can reach only the Tor Project's servers or this PC.

const maxConfigSize = 4096

// Config is the parsed snowflake.conf.
type Config struct {
	Capacity       uint  // people at once; 0 = no limit
	MetricsPort    int   // on 127.0.0.1
	CapGB          int64 // a month, in and out together; 0 = none
	CapDay         int   // the day the month starts again, 1 to 28
	CapSpread      bool  // also stop for the day at DailyShareKB
	RateMbit       int   // the most the PC sends for people; 0 = no limit
	PauseOnBattery bool
	PauseOnMetered bool   // while Windows says that the connection is metered
	GeoIP          string // file name beside the conf, "" for none
	GeoIPv6        string
	Enabled        bool
	KeepLogs       bool // snowflake.log and crash.log; state.json is always kept

	TestRun  bool
	Broker   string // http://127.0.0.1:<port>/...
	Relay    string // ws://127.0.0.1:<port>/...
	Stun     string // stun:127.0.0.1:<port>, and ,stun:[::1]:<port> after it for IPv6
	NatProbe string // http://127.0.0.1:<port>/...
}

func defaultConfig() Config {
	return Config{Capacity: 10, CapDay: 1, Enabled: true, KeepLogs: true}
}

var (
	keyPattern  = regexp.MustCompile(`^[A-Za-z0-9]{1,32}$`)
	uintPattern = regexp.MustCompile(`^(0|[1-9][0-9]{0,8})$`)
	boolPattern = regexp.MustCompile(`^[01]$`)
	// a plain file name in the conf's own folder; a Windows device name would open a device, not a file
	fileNamePattern = regexp.MustCompile(`^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$`)
	deviceName      = regexp.MustCompile(`(?i)^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\..*)?$`)
	stunPattern     = regexp.MustCompile(`^stun:127\.0\.0\.1:[1-9][0-9]{0,4}(,stun:\[::1\]:[1-9][0-9]{0,4})?$`)
)

var testOnlyKeys = map[string]bool{"Broker": true, "Relay": true, "Stun": true, "NatProbe": true}

func ParseConfig(data []byte) (Config, error) {
	c := defaultConfig()
	if len(data) > maxConfigSize {
		return c, fmt.Errorf("the configuration is %d bytes; at most %d are allowed", len(data), maxConfigSize)
	}
	for i, b := range data {
		if b != '\r' && b != '\n' && (b < 0x20 || b > 0x7e) {
			return c, fmt.Errorf("byte %d is not printable ASCII", i)
		}
	}
	seen := map[string]bool{}
	for n, line := range strings.Split(string(data), "\n") {
		line = strings.TrimSuffix(line, "\r")
		if line == "" || strings.HasPrefix(line, "#") {
			continue
		}
		where := fmt.Sprintf("line %d", n+1)
		key, value, ok := strings.Cut(line, "=")
		if !ok {
			return c, fmt.Errorf("%s: expected Key=Value", where)
		}
		if !keyPattern.MatchString(key) {
			return c, fmt.Errorf("%s: the key is not a plain name", where)
		}
		if seen[key] {
			return c, fmt.Errorf("%s: %s is given twice", where, key)
		}
		seen[key] = true
		if err := c.set(key, value); err != nil {
			return c, fmt.Errorf("%s: %s: %w", where, key, err)
		}
	}
	if !seen["MetricsPort"] {
		return c, errors.New("MetricsPort is missing")
	}
	if !c.TestRun {
		for k := range testOnlyKeys {
			if seen[k] {
				return c, fmt.Errorf("%s is allowed only with TestRun=1", k)
			}
		}
	} else {
		for _, k := range []string{"Broker", "Relay", "Stun", "NatProbe"} {
			if !seen[k] {
				return c, fmt.Errorf("TestRun=1 needs %s, so that a test proxy reaches only this PC", k)
			}
		}
	}
	return c, nil
}

func (c *Config) set(key, value string) error {
	switch key {
	case "Capacity":
		v, err := parseRange(value, 0, 200)
		c.Capacity = uint(v)
		return err
	case "MetricsPort":
		v, err := parseRange(value, 1024, 65535)
		c.MetricsPort = int(v)
		return err
	case "CapGB":
		v, err := parseRange(value, 0, 999999)
		c.CapGB = v
		return err
	case "CapDay":
		v, err := parseRange(value, 1, 28)
		c.CapDay = int(v)
		return err
	case "CapSpread":
		v, err := parseBool(value)
		c.CapSpread = v
		return err
	case "RateMbit":
		v, err := parseRange(value, 0, 10000)
		c.RateMbit = int(v)
		return err
	case "PauseOnBattery":
		v, err := parseBool(value)
		c.PauseOnBattery = v
		return err
	case "PauseOnMetered":
		v, err := parseBool(value)
		c.PauseOnMetered = v
		return err
	case "Enabled":
		v, err := parseBool(value)
		c.Enabled = v
		return err
	case "KeepLogs":
		v, err := parseBool(value)
		c.KeepLogs = v
		return err
	case "TestRun":
		v, err := parseBool(value)
		c.TestRun = v
		return err
	case "GeoIP", "GeoIPv6":
		if value != "" && (!fileNamePattern.MatchString(value) || strings.Contains(value, "..") ||
			strings.HasSuffix(value, ".") || deviceName.MatchString(value)) {
			return errors.New("must be a plain file name in the configuration's folder")
		}
		if key == "GeoIP" {
			c.GeoIP = value
		} else {
			c.GeoIPv6 = value
		}
		return nil
	case "Broker":
		return setLoopbackURL(&c.Broker, value, "http", "https")
	case "NatProbe":
		return setLoopbackURL(&c.NatProbe, value, "http", "https")
	case "Relay":
		return setLoopbackURL(&c.Relay, value, "ws", "wss")
	case "Stun":
		if !stunPattern.MatchString(value) {
			return errors.New("must be stun:127.0.0.1:<port>, or that and ,stun:[::1]:<port>")
		}
		c.Stun = value
		return nil
	}
	return errors.New("unknown key")
}

func parseRange(s string, lo, hi int64) (int64, error) {
	if !uintPattern.MatchString(s) {
		return 0, errors.New("must be a whole number")
	}
	v, err := strconv.ParseInt(s, 10, 64)
	if err != nil || v < lo || v > hi {
		return 0, fmt.Errorf("must be %d to %d", lo, hi)
	}
	return v, nil
}

func parseBool(s string) (bool, error) {
	if !boolPattern.MatchString(s) {
		return false, errors.New("must be 0 or 1")
	}
	return s == "1", nil
}

func setLoopbackURL(dst *string, value string, schemes ...string) error {
	u, err := url.Parse(value)
	if err != nil || u.User != nil || u.Hostname() != "127.0.0.1" || u.Port() == "" || u.Opaque != "" {
		return errors.New("must be a URL on 127.0.0.1 with a port")
	}
	for _, s := range schemes {
		if u.Scheme == s {
			*dst = value
			return nil
		}
	}
	return fmt.Errorf("must start with %s://", schemes[0])
}

// Format writes c back as snowflake.conf text. Only the tests use it.
func (c Config) Format() string {
	b := func(v bool) int {
		if v {
			return 1
		}
		return 0
	}
	var s strings.Builder
	fmt.Fprintf(&s, "Capacity=%d\nMetricsPort=%d\nCapGB=%d\nCapDay=%d\nPauseOnBattery=%d\nEnabled=%d\n",
		c.Capacity, c.MetricsPort, c.CapGB, c.CapDay, b(c.PauseOnBattery), b(c.Enabled))
	if c.CapSpread { // only when on, as Puddle Jumper writes it
		s.WriteString("CapSpread=1\n")
	}
	if c.PauseOnMetered {
		s.WriteString("PauseOnMetered=1\n")
	}
	if c.RateMbit > 0 {
		fmt.Fprintf(&s, "RateMbit=%d\n", c.RateMbit)
	}
	if c.GeoIP != "" {
		fmt.Fprintf(&s, "GeoIP=%s\n", c.GeoIP)
	}
	if c.GeoIPv6 != "" {
		fmt.Fprintf(&s, "GeoIPv6=%s\n", c.GeoIPv6)
	}
	if !c.KeepLogs {
		s.WriteString("KeepLogs=0\n")
	}
	if c.TestRun {
		fmt.Fprintf(&s, "TestRun=1\nBroker=%s\nRelay=%s\nStun=%s\nNatProbe=%s\n", c.Broker, c.Relay, c.Stun, c.NatProbe)
	}
	return s.String()
}
