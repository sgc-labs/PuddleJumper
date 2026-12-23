// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"fmt"
	"io"
	"net"
	"net/http"
	"net/http/httptest"
	"strconv"
	"strings"
	"testing"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/event"
	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

func testCollector(now time.Time) (*hostCollector, *sf.Metrics) {
	st := newStatus()
	l := NewLedger(now, 100, 1)
	return &hostCollector{status: st, ledger: l, now: func() time.Time { return now }, version: hostVersion, commit: upstreamCommit, up: "2.15.5"}, sf.NewMetrics()
}

// seriesValue reads one unlabelled series from a metrics page.
func seriesValue(page, name string) (float64, bool) {
	for _, line := range strings.Split(page, "\n") {
		if v, ok := strings.CutPrefix(line, name+" "); ok {
			f, err := strconv.ParseFloat(strings.TrimSpace(v), 64)
			return f, err == nil
		}
	}
	return 0, false
}

// testKey stands in for the status page's key in the tests.
const testKey = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff"

// getPage asks h for a page with the right key, as Puddle Jumper does.
func getPage(t *testing.T, h http.Handler, method, host, path string) (int, string) {
	t.Helper()
	return getPageWith(t, h, method, host, path, []string{"Bearer " + testKey})
}

// getPageWith asks h for a page sending each of auth as an Authorization header.
func getPageWith(t *testing.T, h http.Handler, method, host, path string, auth []string) (int, string) {
	t.Helper()
	req := httptest.NewRequest(method, "http://"+host+path, nil)
	req.Host = host
	for _, a := range auth {
		req.Header.Add("Authorization", a)
	}
	w := httptest.NewRecorder()
	h.ServeHTTP(w, req)
	body, _ := io.ReadAll(w.Result().Body)
	return w.Code, string(body)
}

func TestMetricsPage(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	hc, up := testCollector(now)
	reg := newMetricsRegistry(up, hc, false)
	h := metricsHandler(reg, 9981, testKey)

	// a run: running, NAT moderate, broker and bridge answering, two people connected
	// and one gone, 30 KB in and 70 KB out, a failed connection
	st := hc.status
	st.newRun()
	st.setState(StateRunning)
	st.setSettings("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")
	st.setNAT("restricted")
	st.brokerResult(true, now.Add(-5*time.Second))
	st.bridgeResult(true, now)
	for _, c := range []bool{true, true, true, false} {
		st.clientEvent(c)
	}
	st.connectionFailed() // two people matched since the last connect could not reach it (PJ#85)
	st.connectionFailed()
	em := sf.NewEventMetrics(up)
	em.OnNewSnowflakeEvent(event.EventOnProxyConnectionOver{Country: "??"})
	em.OnNewSnowflakeEvent(event.EventOnProxyConnectionFailed{})
	em.OnNewSnowflakeEvent(event.EventOnProxyStats{InboundBytes: 30, InboundUnit: "KB", OutboundBytes: 70, OutboundUnit: "KB"})
	hc.ledger.Add(now, 30, 70, 1)

	code, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics")
	if code != 200 {
		t.Fatalf("status %d", code)
	}
	want := []string{
		fmt.Sprintf(`sgc_snowflake_info{commit="%s",upstream="2.15.5",version="%s"} 1`, upstreamCommit, hostVersion),
		"sgc_snowflake_clients 2",
		"sgc_snowflake_unopened_in_a_row 2",
		`sgc_snowflake_nat_type{type="restricted"} 1`,
		"sgc_snowflake_broker_ok 1",
		"sgc_snowflake_broker_name_blocked 0",
		"sgc_snowflake_bridge_ok 1",
		"sgc_snowflake_bridge_retry_at_seconds 0",
		`sgc_snowflake_state{state="running"} 1`,
		`sgc_snowflake_month_kb{dir="in"} 30`,
		`sgc_snowflake_month_kb{dir="out"} 70`,
		`sgc_snowflake_day_kb{dir="in"} 30`,
		`sgc_snowflake_day_kb{dir="out"} 70`,
		"sgc_snowflake_day_connections 1",
		"sgc_snowflake_month_connections 1",
		"sgc_snowflake_cap_kb 1e+08",
		"sgc_snowflake_rate_limit_mbit 0",
		"sgc_snowflake_proxy_starts 1",
		`sgc_snowflake_connection_cost{cost="unchecked"} 1`,
		`sgc_snowflake_settings{sha256="0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"} 1`,
		// upstream's four
		`tor_snowflake_proxy_connections_total{country="??"} 1`,
		"tor_snowflake_proxy_connection_timeouts_total 1",
		"tor_snowflake_proxy_traffic_inbound_bytes_total 30",
		"tor_snowflake_proxy_traffic_outbound_bytes_total 70",
	}
	for _, w := range want {
		if !strings.Contains(page, w) {
			t.Errorf("page lacks %q", w)
		}
	}
	// outside a test run the page has the host's series and upstream's, and no others
	for _, line := range strings.Split(page, "\n") {
		if line != "" && !strings.HasPrefix(line, "#") && !strings.HasPrefix(line, "sgc_snowflake_") && !strings.HasPrefix(line, "tor_snowflake_") {
			t.Errorf("a series the app does not read: %q", line)
		}
	}
	// a test run adds Go's and the process's, which the soak harness records
	_, soak := getPage(t, metricsHandler(newMetricsRegistry(up, hc, true), 9981, testKey), "GET", "127.0.0.1:9981", "/metrics")
	for _, w := range []string{"process_start_time_seconds ", "go_goroutines ", "go_memstats_heap_alloc_bytes ", "go_gc_duration_seconds_count "} {
		if !strings.Contains(soak, w) {
			t.Errorf("a test run's page lacks %q", w)
		}
	}
	times := map[string]time.Time{
		"sgc_snowflake_broker_last_ok_seconds": now.Add(-5 * time.Second),
		"sgc_snowflake_period_start_seconds":   time.Date(2026, 12, 1, 0, 0, 0, 0, time.Local),
		"sgc_snowflake_totals_since_seconds":   now, // new totals, made by testCollector
	}
	for name, w := range times {
		if v, ok := seriesValue(page, name); !ok || int64(v) != w.Unix() {
			t.Errorf("%s = %v, want %d", name, v, w.Unix())
		}
	}
	// what Windows last said about the connection's cost, one series
	st.setCost(CostMetered)
	if _, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics"); !strings.Contains(page, `sgc_snowflake_connection_cost{cost="metered"} 1`) || strings.Count(page, "sgc_snowflake_connection_cost{") != 1 {
		t.Error("the connection's cost is not shown once")
	}
	if strings.Count(page, "sgc_snowflake_state{") != 1 || strings.Count(page, "sgc_snowflake_nat_type{") != 1 {
		t.Error("more than one state or NAT type series")
	}
	for _, line := range strings.Split(page, "\n") {
		if strings.HasPrefix(line, "sgc_") || strings.HasPrefix(line, "tor_") {
			if m := addressLike.FindString(line); m != "" {
				t.Errorf("an address on the page (%q): %s", m, line)
			}
		}
	}
	// upstream's path gives the same page
	if code, page2 := getPage(t, h, "GET", "127.0.0.1:9981", "/internal/metrics"); code != 200 || !strings.Contains(page2, "sgc_snowflake_info") {
		t.Errorf("/internal/metrics: %d", code)
	}
}

// Totals from an older host have no time they were first made: the page leaves the series
// out rather than give 0 (issue sgc-labs/PuddleJumper#55).
func TestMetricsTotalsSinceAbsentWhenNotKnown(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	hc, up := testCollector(now)
	hc.ledger.since = 0
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	code, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics")
	if code != 200 {
		t.Fatalf("status %d", code)
	}
	if strings.Contains(page, "sgc_snowflake_totals_since_seconds") {
		t.Error("the series is on the page with no time to give")
	}
	if _, ok := seriesValue(page, "sgc_snowflake_period_start_seconds"); !ok {
		t.Error("the period's start is missing")
	}
}

func TestMetricsStates(t *testing.T) {
	now := time.Date(2026, 12, 10, 12, 0, 0, 0, time.Local)
	hc, up := testCollector(now)
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	_, page := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics")
	for _, w := range []string{`sgc_snowflake_state{state="starting"} 1`, `sgc_snowflake_nat_type{type="unknown"} 1`,
		"sgc_snowflake_broker_ok -1", "sgc_snowflake_bridge_ok -1", "sgc_snowflake_broker_last_ok_seconds 0"} {
		if !strings.Contains(page, w) {
			t.Errorf("before the first run, the page lacks %q", w)
		}
	}
	// people now shows 0 while paused, whatever the counters say
	hc.status.clientEvent(true)
	for _, s := range []string{StatePausedUser, StatePausedBattery, StatePausedMetered, StatePausedCap, StatePausedTotals, StateOff, StateError} {
		hc.status.setState(s)
		_, page = getPage(t, h, "GET", "127.0.0.1:9981", "/metrics")
		if !strings.Contains(page, "sgc_snowflake_clients 0") || !strings.Contains(page, `sgc_snowflake_state{state="`+s+`"} 1`) {
			t.Errorf("%s: clients or state wrong", s)
		}
	}
}

func TestClientsNeverBelowZero(t *testing.T) {
	st := newStatus()
	st.newRun()
	st.setState(StateRunning)
	st.clientEvent(false)
	st.clientEvent(false)
	if v := st.View(); v.Clients != 0 {
		t.Fatalf("clients %d", v.Clients)
	}
	st.clientEvent(true)
	if v := st.View(); v.Clients != 0 {
		t.Fatalf("clients %d after 1 connect and 2 closes", v.Clients)
	}
	st.clientEvent(true)
	st.clientEvent(true)
	if v := st.View(); v.Clients != 1 {
		t.Fatalf("clients %d, want 1", v.Clients)
	}
	// a new run starts from zero
	st.newRun()
	if v := st.View(); v.Clients != 0 || v.Starts != 2 {
		t.Fatalf("after a new run: %+v", v)
	}
}

func TestMetricsHandlerRefusals(t *testing.T) {
	now := time.Now()
	hc, up := testCollector(now)
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	cases := []struct {
		method, host, path string
		code               int
	}{
		{"GET", "127.0.0.1:9981", "/metrics", 200},
		{"HEAD", "localhost:9981", "/metrics", 200},
		{"GET", "evil.example:9981", "/metrics", 403}, // DNS rebinding: the page's own name
		{"GET", "127.0.0.1:9982", "/metrics", 403},    // another port
		{"GET", "192.168.1.5:9981", "/metrics", 403},  // a LAN name
		{"GET", "127.0.0.1", "/metrics", 403},         // no port
		{"POST", "127.0.0.1:9981", "/metrics", 405},   // not a read
		{"GET", "127.0.0.1:9981", "/", 404},           // nothing else is served
		{"GET", "127.0.0.1:9981", "/debug/pprof/", 404},
		{"GET", "127.0.0.1:9981", "/metrics/x", 404},
	}
	for _, c := range cases {
		if code, _ := getPage(t, h, c.method, c.host, c.path); code != c.code {
			t.Errorf("%s %s%s: %d, want %d", c.method, c.host, c.path, code, c.code)
		}
	}
}

// The key: only exactly one "Authorization: Bearer <key>" header with this run's key is
// served. Every other request gets the same refusal as a wrong address, whatever its method
// or path, so a request without the key cannot tell what the page would have answered.
func TestMetricsHandlerNeedsKey(t *testing.T) {
	now := time.Now()
	hc, up := testCollector(now)
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, testKey)
	other := "ffeeddccbbaa99887766554433221100ffeeddccbbaa99887766554433221100"
	cases := []struct {
		name, method, path string
		auth               []string
		code               int
	}{
		{"right key", "GET", "/metrics", []string{"Bearer " + testKey}, 200},
		{"right key, upstream's path", "GET", "/internal/metrics", []string{"Bearer " + testKey}, 200},
		{"no key", "GET", "/metrics", nil, 403},
		{"empty header", "GET", "/metrics", []string{""}, 403},
		{"wrong key", "GET", "/metrics", []string{"Bearer " + other}, 403},
		{"key without Bearer", "GET", "/metrics", []string{testKey}, 403},
		{"lower-case scheme", "GET", "/metrics", []string{"bearer " + testKey}, 403},
		{"Basic scheme", "GET", "/metrics", []string{"Basic " + testKey}, 403},
		{"half the key", "GET", "/metrics", []string{"Bearer " + testKey[:32]}, 403},
		{"key and more", "GET", "/metrics", []string{"Bearer " + testKey + "0"}, 403},
		{"two headers", "GET", "/metrics", []string{"Bearer " + testKey, "Bearer " + testKey}, 403},
		{"a wrong one first", "GET", "/metrics", []string{"Bearer " + other, "Bearer " + testKey}, 403},
		{"no key, not a read", "POST", "/metrics", nil, 403},
		{"no key, another path", "GET", "/debug/pprof/", nil, 403},
	}
	for _, c := range cases {
		code, body := getPageWith(t, h, c.method, "127.0.0.1:9981", c.path, c.auth)
		if code != c.code {
			t.Errorf("%s: %d, want %d", c.name, code, c.code)
		}
		if c.code == 403 && strings.TrimSpace(body) != "forbidden" {
			t.Errorf("%s: the refusal says %q", c.name, body)
		}
	}
	// The key is not in the page itself.
	if _, body := getPage(t, h, "GET", "127.0.0.1:9981", "/metrics"); strings.Contains(body, testKey) {
		t.Error("the page shows its key")
	}
	// A key in the address is not a key.
	req := httptest.NewRequest("GET", "http://127.0.0.1:9981/metrics?key="+testKey, nil)
	req.Host = "127.0.0.1:9981"
	w := httptest.NewRecorder()
	h.ServeHTTP(w, req)
	if w.Code != 403 {
		t.Errorf("a key in the address: %d, want 403", w.Code)
	}
}

// With no key, the page answers nobody.
func TestMetricsHandlerEmptyKeyRefusesAll(t *testing.T) {
	hc, up := testCollector(time.Now())
	h := metricsHandler(newMetricsRegistry(up, hc, false), 9981, "")
	for _, auth := range [][]string{nil, {""}, {"Bearer "}, {"Bearer"}} {
		if code, _ := getPageWith(t, h, "GET", "127.0.0.1:9981", "/metrics", auth); code != 403 {
			t.Errorf("%q: %d, want 403", auth, code)
		}
	}
}

func TestNewStatusKey(t *testing.T) {
	a, b := newStatusKey(), newStatusKey()
	if len(a) != 2*statusKeyBytes || strings.Trim(a, "0123456789abcdef") != "" {
		t.Fatalf("key %d characters, not lower-case hex", len(a))
	}
	if a == b {
		t.Fatal("two keys are the same")
	}
}

// The listener: 127.0.0.1 only. A connection to any other address of this PC on that
// port is refused.
func TestMetricsListenerLoopbackOnly(t *testing.T) {
	ln, err := listenMetrics(0)
	if err != nil {
		t.Fatal(err)
	}
	defer ln.Close()
	addr := ln.Addr().(*net.TCPAddr)
	if !addr.IP.Equal(net.IPv4(127, 0, 0, 1)) {
		t.Fatalf("listening on %v", addr)
	}
	go func() {
		for {
			c, err := ln.Accept()
			if err != nil {
				return
			}
			c.Close()
		}
	}()
	port := strconv.Itoa(addr.Port)
	if c, err := net.DialTimeout("tcp", "127.0.0.1:"+port, 2*time.Second); err != nil {
		t.Fatalf("127.0.0.1 refused: %v", err)
	} else {
		c.Close()
	}
	others := []string{"[::1]"}
	if addrs, err := net.InterfaceAddrs(); err == nil {
		for _, a := range addrs {
			if ipn, ok := a.(*net.IPNet); ok && !ipn.IP.IsLoopback() && ipn.IP.To4() != nil {
				others = append(others, ipn.IP.String())
			}
		}
	}
	for _, o := range others {
		if c, err := net.DialTimeout("tcp", net.JoinHostPort(strings.Trim(o, "[]"), port), 2*time.Second); err == nil {
			c.Close()
			t.Errorf("connected through %s", o)
		}
	}
	t.Logf("refused on %d other local addresses", len(others))
}
