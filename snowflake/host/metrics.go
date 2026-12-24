// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"net"
	"net/http"
	"strconv"
	"time"

	"github.com/prometheus/client_golang/prometheus"
	"github.com/prometheus/client_golang/prometheus/collectors"
	"github.com/prometheus/client_golang/prometheus/promhttp"
)

// The metrics page. The host serves it from its own HTTP server and registry, on
// 127.0.0.1 only. It never calls upstream's Metrics.Start: that registers on Go's
// global DefaultServeMux (a second call panics) and binds any address it is given.
//
// Series: upstream's four (tor_snowflake_proxy_*) and sgc_snowflake_*, plus Go's and
// the process's in a test run. The page holds no addresses: upstream counts connections by
// country, and every other series is a count or a state.

const metricsHost = "127.0.0.1"

// listenMetrics is the only place the metrics address is made: loopback, IPv4, the port.
func listenMetrics(port int) (net.Listener, error) {
	return net.Listen("tcp4", net.JoinHostPort(metricsHost, strconv.Itoa(port)))
}

// hostCollector turns the host's status and totals into sgc_snowflake_* series.
type hostCollector struct {
	status  *Status
	ledger  *Ledger
	now     func() time.Time
	version string
	commit  string
	up      string
}

var (
	descInfo        = prometheus.NewDesc("sgc_snowflake_info", "SGC Labs' Snowflake host: its version and the upstream proxy library it runs.", []string{"version", "upstream", "commit"}, nil)
	descClients     = prometheus.NewDesc("sgc_snowflake_clients", "People connected through this proxy now (client data channels open).", nil, nil)
	descUnopened    = prometheus.NewDesc("sgc_snowflake_unopened_in_a_row", "People matched with this proxy whose connection did not open, in a row since the last one that did (this proxy run).", nil, nil)
	descNAT         = prometheus.NewDesc("sgc_snowflake_nat_type", "The NAT type the proxy found (unknown until tested).", []string{"type"}, nil)
	descBrokerOK    = prometheus.NewDesc("sgc_snowflake_broker_ok", "1 if the last poll of the Tor Project's broker succeeded, 0 if it failed, -1 before the first poll.", nil, nil)
	descBrokerLast  = prometheus.NewDesc("sgc_snowflake_broker_last_ok_seconds", "When a broker poll last succeeded (unix seconds, 0 never).", nil, nil)
	descNameBlocked = prometheus.NewDesc("sgc_snowflake_broker_name_blocked", "1 if name lookups on this PC give only addresses that lead nowhere for the broker, several in a row while the broker or the Snowflake bridge cannot be reached. 0 says only that nothing was found.", nil, nil)
	descBridgeOK    = prometheus.NewDesc("sgc_snowflake_bridge_ok", "1 if the Snowflake bridge answered the last check, 0 if not, -1 before the first check.", nil, nil)
	descBridgeRetry = prometheus.NewDesc("sgc_snowflake_bridge_retry_at_seconds", "When the proxy checks the bridge again after a failure (unix seconds, 0 none due).", nil, nil)
	descState       = prometheus.NewDesc("sgc_snowflake_state", "The host's state.", []string{"state"}, nil)
	descMonthKB     = prometheus.NewDesc("sgc_snowflake_month_kb", "Traffic relayed in this cap period, in KB.", []string{"dir"}, nil)
	descDayKB       = prometheus.NewDesc("sgc_snowflake_day_kb", "Traffic relayed today (local time), in KB.", []string{"dir"}, nil)
	descDayConn     = prometheus.NewDesc("sgc_snowflake_day_connections", "Client connections that ended today (local time), those not yet in a traffic report included.", nil, nil)
	descMonthConn   = prometheus.NewDesc("sgc_snowflake_month_connections", "Client connections that ended in this cap period, those not yet in a traffic report included.", nil, nil)
	descPeriod      = prometheus.NewDesc("sgc_snowflake_period_start_seconds", "When this cap period started (unix seconds).", nil, nil)
	descTotalsSince = prometheus.NewDesc("sgc_snowflake_totals_since_seconds", "When this host's totals (state.json) were first made (unix seconds). Absent when not known: totals from an older host.", nil, nil)
	descPastKB      = prometheus.NewDesc("sgc_snowflake_past_month_kb", "Traffic relayed in a cap period that is over, in KB, by its first day counted and its last day (local dates). None before the first one ends.", []string{"from", "to", "dir"}, nil)
	descPastConn    = prometheus.NewDesc("sgc_snowflake_past_month_connections", "Client connections that ended in a cap period that is over, by its first day counted and its last day (local dates).", []string{"from", "to"}, nil)
	descPastDayKB   = prometheus.NewDesc("sgc_snowflake_past_day_kb", "Traffic relayed on a day that is over, in and out together, in KB, by its local date (YYYY-MM-DD). The last 30 days; none for a day with nothing shared.", []string{"day"}, nil)
	descPastDayConn = prometheus.NewDesc("sgc_snowflake_past_day_connections", "Client connections that ended on a day that is over, by its local date (YYYY-MM-DD).", []string{"day"}, nil)
	descCapKB       = prometheus.NewDesc("sgc_snowflake_cap_kb", "The monthly data cap, in and out together, in KB (0 none).", nil, nil)
	descRate        = prometheus.NewDesc("sgc_snowflake_rate_limit_mbit", "The speed limit in force on what is relayed, in Mbit/s (0 none).", nil, nil)
	descStarts      = prometheus.NewDesc("sgc_snowflake_proxy_starts", "Proxy runs started in this process (1, plus one per resume).", nil, nil)
	descCost        = prometheus.NewDesc("sgc_snowflake_connection_cost", "What Windows last said about how this PC's connection is charged: unmetered, metered, no_network or unknown; unchecked while pause on a metered connection is off.", []string{"cost"}, nil)
	descSettings    = prometheus.NewDesc("sgc_snowflake_settings", "The SHA-256 of the settings file the host uses: the last one it read and took.", []string{"sha256"}, nil)
	descChoiceSaved = prometheus.NewDesc("sgc_snowflake_choice_saved", "1 if the person's last stop or start of sharing is saved, so that a restart of the service or the PC keeps it; 0 if it holds only until then.", nil, nil)
	descTotalsSaved = prometheus.NewDesc("sgc_snowflake_totals_saved", "1 if the last save of the totals worked; 0 if they are in memory only, so that a restart of the service or the PC loses what was counted since the last one.", nil, nil)
	descStoppedAt   = prometheus.NewDesc("sgc_snowflake_stopped_since_seconds", "When the person stopped sharing (unix seconds). Absent when they have not, or when it is not known.", nil, nil)
)

func (c *hostCollector) Describe(ch chan<- *prometheus.Desc) {
	prometheus.DescribeByCollect(c, ch)
}

func unixOrZero(t time.Time) float64 {
	if t.IsZero() {
		return 0
	}
	return float64(t.Unix())
}

func (c *hostCollector) Collect(ch chan<- prometheus.Metric) {
	gauge := func(d *prometheus.Desc, v float64, labels ...string) {
		ch <- prometheus.MustNewConstMetric(d, prometheus.GaugeValue, v, labels...)
	}
	v := c.status.View()
	now := c.now()
	t, capKB := c.ledger.Shown(now) // with the connections not yet in a report (PJ#83)
	gauge(descInfo, 1, c.version, c.up, c.commit)
	gauge(descClients, float64(v.Clients))
	gauge(descUnopened, float64(v.Unopened))
	gauge(descNAT, 1, v.NAT)
	gauge(descBrokerOK, float64(v.BrokerOK))
	gauge(descBrokerLast, unixOrZero(v.BrokerLastOK))
	nameBlocked := 0.0
	if v.NameBlocked {
		nameBlocked = 1
	}
	gauge(descNameBlocked, nameBlocked)
	gauge(descBridgeOK, float64(v.BridgeOK))
	gauge(descBridgeRetry, unixOrZero(v.BridgeRetryAt))
	gauge(descState, 1, v.State)
	gauge(descMonthKB, float64(t.MonthInKB), "in")
	gauge(descMonthKB, float64(t.MonthOutKB), "out")
	gauge(descDayKB, float64(t.DayInKB), "in")
	gauge(descDayKB, float64(t.DayOutKB), "out")
	gauge(descDayConn, float64(t.DayConn))
	gauge(descMonthConn, float64(t.MonthConn))
	gauge(descPeriod, float64(t.PeriodStart))
	if since := c.ledger.Since(); since > 0 {
		gauge(descTotalsSince, float64(since))
	}
	for _, m := range c.ledger.Past(now) {
		gauge(descPastKB, float64(m.InKB), m.From, m.To, "in")
		gauge(descPastKB, float64(m.OutKB), m.From, m.To, "out")
		gauge(descPastConn, float64(m.Conn), m.From, m.To)
	}
	for _, d := range c.ledger.Days(now) {
		gauge(descPastDayKB, float64(d.KB), d.Date)
		gauge(descPastDayConn, float64(d.Conn), d.Date)
	}
	gauge(descCapKB, float64(capKB))
	gauge(descRate, float64(bridgeLimit.Mbit()))
	gauge(descStarts, float64(v.Starts))
	gauge(descCost, 1, v.Cost)
	if v.Settings != "" {
		gauge(descSettings, 1, v.Settings)
	}
	saved := 0.0
	if v.ChoiceSaved {
		saved = 1
	}
	gauge(descChoiceSaved, saved)
	totals := 1.0
	if v.TotalsUnsaved {
		totals = 0
	}
	gauge(descTotalsSaved, totals)
	if v.StoppedSince > 0 {
		gauge(descStoppedAt, float64(v.StoppedSince))
	}
}

// newMetricsRegistry registers everything once, for the life of the process. The page
// carries what the app reads; Go's own series and the process's are added for a test run,
// for the soak harness (docs/dev/soak.md).
func newMetricsRegistry(upstream prometheus.Collector, host *hostCollector, testRun bool) *prometheus.Registry {
	reg := prometheus.NewRegistry()
	reg.MustRegister(upstream, host)
	if testRun {
		reg.MustRegister(collectors.NewGoCollector(), collectors.NewProcessCollector(collectors.ProcessCollectorOpts{}))
	}
	return reg
}

// metricsHandler serves /metrics and /internal/metrics (upstream's path) for GET and HEAD,
// and only to requests addressed to this loopback port by name that carry this run's key
// (statuskey.go). A web page that rebinds its own name to 127.0.0.1 sends its own Host header
// and is refused. Both refusals are the same, and come before the method and the path are
// looked at, so a request without the key learns nothing about the page.
func metricsHandler(reg *prometheus.Registry, port int, key string) http.Handler {
	page := promhttp.HandlerFor(reg, promhttp.HandlerOpts{})
	p := strconv.Itoa(port)
	hosts := map[string]bool{metricsHost + ":" + p: true, "localhost:" + p: true}
	hasKey := keyMatcher(key)
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if !hosts[r.Host] || !hasKey(r) {
			http.Error(w, "forbidden", http.StatusForbidden)
			return
		}
		if r.Method != http.MethodGet && r.Method != http.MethodHead {
			http.Error(w, "method not allowed", http.StatusMethodNotAllowed)
			return
		}
		if r.URL.Path != "/metrics" && r.URL.Path != "/internal/metrics" {
			http.NotFound(w, r)
			return
		}
		page.ServeHTTP(w, r)
	})
}

func newMetricsServer(h http.Handler) *http.Server {
	return &http.Server{
		Handler:           h,
		ReadHeaderTimeout: 5 * time.Second,
		ReadTimeout:       10 * time.Second,
		WriteTimeout:      10 * time.Second,
		IdleTimeout:       30 * time.Second,
		MaxHeaderBytes:    8 << 10,
	}
}
