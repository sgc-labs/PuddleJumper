// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"net"
	"net/url"
	"strings"
	"testing"

	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

// The servers the program talks to are the library's own (startRun). They are named here, so an
// update of the library cannot change one unseen: docs/for-it-departments.md lists the same. They
// are names and no addresses, so the list is the same for IPv4 and IPv6.
func TestTheServersAreTheKnownOnes(t *testing.T) {
	for _, c := range []struct{ what, got, want string }{
		{"STUN", sf.DefaultSTUNURL, "stun:stun.l.google.com:19302,stun:stun.voip.blackberry.com:3478"},
		{"broker", sf.DefaultBrokerURL, "https://snowflake-broker.torproject.net/"},
		{"NAT probe", sf.DefaultNATProbeURL, "https://snowflake-broker.torproject.net:8443/probe"},
		{"relay", sf.DefaultRelayURL, "wss://snowflake.torproject.net/"},
	} {
		if c.got != c.want {
			t.Errorf("the library's %s is %s, not %s: change docs/for-it-departments.md with it", c.what, c.got, c.want)
		}
		for _, server := range strings.Split(c.got, ",") {
			host := strings.TrimPrefix(server, "stun:")
			if u, err := url.Parse(server); err == nil && u.Host != "" {
				host = u.Host
			}
			if h, _, err := net.SplitHostPort(host); err == nil {
				host = h
			}
			if net.ParseIP(host) != nil || !strings.Contains(host, ".") {
				t.Errorf("%s: %q is no name", c.what, host)
			}
		}
	}
}
