// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"fmt"
	"log"
	"path/filepath"
	"runtime/debug"
	"sync"
	"time"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/covertdtls"
	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/event"
	sf "gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/proxy/lib"
)

type proxyRun struct {
	gen       int
	proxy     *sf.SnowflakeProxy
	disp      event.SnowflakeEventDispatcher
	lis       *runListener
	em        *sf.EventMetrics
	startedAt time.Time
	stoppable bool
	stopped   bool
	stoppedAt time.Time
	capacity  uint // people at once it started with (0: no limit), fixed while it runs
}

type runEvent struct {
	gen  int
	kind int
	err  error
}

// runListener receives one run's events. It must not block: the dispatcher holds its lock while calling it.
type runListener struct {
	h       *Host
	gen     int
	mu      sync.Mutex
	stopped bool // told to stop, or ended by itself: its client events no longer count
	retired bool // nothing more counts
	// connections that ended but are in no traffic report yet; retire gives them back, as the report may never come
	pending int64
}

// retire ends the run's counting and takes back what is pending. The caller holds mu.
func (l *runListener) retire() {
	if l.retired {
		return
	}
	l.h.ledger.Ended(-l.pending)
	l.pending = 0
	l.retired = true
}

func (l *runListener) OnNewSnowflakeEvent(e event.SnowflakeEvent) {
	l.mu.Lock()
	stopped, retired := l.stopped, l.retired
	l.mu.Unlock()
	if retired {
		return
	}
	switch ev := e.(type) {
	case event.EventOnCurrentNATTypeDetermined:
		l.h.status.setNAT(ev.CurNATType)
		go func() { l.h.runEv <- runEvent{gen: l.gen, kind: evStoppable} }()
	case event.EventOnProxyClientConnected:
		l.client(true)
	case event.EventOnProxyConnectionOver:
		l.client(false)
	case event.EventOnProxyConnectionFailed:
		l.mu.Lock()
		if !l.stopped && !l.retired {
			l.h.status.connectionFailed()
		}
		l.mu.Unlock()
	case event.EventOnProxyStats:
		l.report(ev, stopped)
	}
}

// client counts a person who connected or left.
func (l *runListener) client(connected bool) {
	h := l.h
	if h.onClientEvent != nil {
		h.onClientEvent(l.gen, connected)
	}
	// under the lock, so that no event lands after detach has set people now to 0
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.stopped || l.retired {
		return
	}
	h.status.clientEvent(connected)
	if !connected {
		// counted here until a report has it, so that today's count does not dip
		h.ledger.Ended(1)
		l.pending++
	}
}

// report adds the library's traffic report. The run ends with the first one after the stop that leaves nobody uncounted: one can come
// before the connections are closed, without their people.
func (l *runListener) report(ev event.EventOnProxyStats, stopped bool) {
	l.mu.Lock()
	defer l.mu.Unlock()
	if l.retired {
		return
	}
	if ev.InboundUnit == "KB" && ev.OutboundUnit == "KB" {
		h := l.h
		conns := int64(ev.ConnectionCount)
		// the report has only the people's side: the bridge's is counted apart (bridgecount.go)
		bIn, bOut := bridgeBytes.take()
		in, out := relayTraffic(ev.InboundBytes, ev.OutboundBytes, bIn, bOut)
		h.ledger.AddBytes(h.now(), in, out, conns)
		if conns > 0 { // as AddBytes counts them
			l.pending -= conns
		}
		h.hourIn.Add(in)
		h.hourOut.Add(out)
		h.hourConn.Add(conns)
	}
	if stopped && l.pending <= 0 {
		l.retire()
	}
}

func (h *Host) runEvent(ev runEvent) {
	r := h.cur
	if r == nil || r.gen != ev.gen {
		if ev.kind == evExited && h.onRunExit != nil {
			h.onRunExit(ev.gen, ev.err)
		}
		return
	}
	switch ev.kind {
	case evStoppable:
		if !r.stoppable {
			r.stoppable = true
			h.lastErr = nil
			if h.onRunStoppable != nil {
				h.onRunStoppable(r.gen, r.proxy)
			}
			// if it is not wanted by now, the reconcile after this event stops it
		}
	case evExited:
		if h.onRunExit != nil {
			h.onRunExit(ev.gen, ev.err)
		}
		now := h.now()
		if !r.stopped {
			if ev.err == nil {
				ev.err = errors.New("the proxy stopped by itself")
			}
			h.lastErr = ev.err
			log.Printf("host: the proxy could not run: %v (trying again in %v)", ev.err, errorRetry)
			r.stoppedAt = now
			h.notBefore = now.Add(errorRetry)
			h.detach(r)
		} else {
			h.notBefore = now.Add(h.gap)
		}
		h.retiring = append(h.retiring, r)
		h.cur = nil
	}
}

// recycleIfDue ends the process with code 3 when the library is stuck or has left too many connections open:
// only a clean process gets rid of either.
func (h *Host) recycleIfDue(now time.Time) {
	if r := h.cur; r != nil && r.stopped && now.Sub(r.stoppedAt) > stuckStop {
		log.Printf("host: the proxy has not stopped after %v; exiting so the service starts again cleanly", stuckStop)
		h.exitCode, h.quit = exitRecycle, true
		return
	}
	if r := h.cur; r != nil && !r.stoppable && !r.stopped && now.Sub(r.startedAt) > h.startMost {
		log.Printf("host: the first NAT check has not finished after %v; exiting so the service starts again cleanly", h.startMost)
		h.exitCode, h.quit = exitRecycle, true
		return
	}
	if n := h.status.View().HTTPErrors; n >= maxHTTPErrors {
		log.Printf("host: %d error answers from the broker or the NAT probe have left as many connections open; "+
			"exiting so the service starts again cleanly", n)
		h.exitCode, h.quit = exitRecycle, true
	}
}

// smallerLimit compares two limits on people at once, where 0 is no limit.
func smallerLimit(next, inForce uint) bool {
	return next != 0 && (inForce == 0 || next < inForce)
}

// checkLimit restarts the run for a smaller limit at once, and for a larger one only when nobody is connected.
// See docs/snowflake-host-design-notes.md, "Changing people at once".
func (h *Host) checkLimit() {
	r := h.cur
	if r == nil || r.stopped || !r.stoppable || h.restartWanted || h.cfg.Capacity == r.capacity {
		return
	}
	if smallerLimit(h.cfg.Capacity, r.capacity) {
		h.restartWanted = true
		return
	}
	if h.status.clientsNow() == 0 {
		log.Printf("host: nobody is connected: the proxy restarts with people at once %s", capacityText(h.cfg.Capacity))
		h.restartWanted = true
	}
}

func (h *Host) geoIP() sf.GeoIP {
	key := h.cfg.GeoIP + "|" + h.cfg.GeoIPv6
	if key == h.geoKey {
		return h.geo
	}
	h.geoKey, h.geo = "", nil
	if h.cfg.GeoIP == "" || h.cfg.GeoIPv6 == "" {
		h.geoKey = key // nothing to load: settled until the settings change
		log.Printf("host: no GeoIP files set: countries show as ??")
		return nil
	}
	dir := filepath.Dir(h.confPath)
	g, err := loadCountryLists(filepath.Join(dir, h.cfg.GeoIP), filepath.Join(dir, h.cfg.GeoIPv6))
	if err != nil {
		// the key stays unset, so the next run tries again
		log.Printf("host: the GeoIP files could not be read, countries show as ??: %v", err)
		return nil
	}
	// Loading leaves about 90 MB of garbage that Go would keep for minutes.
	// See docs/snowflake-host-design-notes.md, "Compact country lists".
	debug.FreeOSMemory()
	h.geoKey, h.geo = key, g
	return g
}

func (h *Host) startRun() {
	cfg := h.cfg
	h.gen++
	h.restartWanted = false // this run takes the settings in force now
	if h.network.settled(h.now()) {
		h.network.away = false // this run does its checks with the network there
	}
	h.name.seen = false // a block that an earlier run saw (brokername.go)
	h.status.newRun()
	disp := event.NewSnowflakeEventDispatcher()
	lis := &runListener{h: h, gen: h.gen}
	em := sf.NewEventMetrics(h.upstream)
	disp.AddSnowflakeEventListener(lis)
	disp.AddSnowflakeEventListener(em)
	cdtls, err := covertdtls.ParseCovertDTLSConfigString("randomizemimic") // upstream's default
	if err != nil {
		log.Printf("host: covert DTLS settings: %v", err)
	}
	p := &sf.SnowflakeProxy{
		PollInterval:               h.pollInterval,
		Capacity:                   cfg.Capacity,
		STUNURL:                    sf.DefaultSTUNURL,
		BrokerURL:                  sf.DefaultBrokerURL,
		RelayURL:                   sf.DefaultRelayURL,
		NATProbeURL:                sf.DefaultNATProbeURL,
		NATTypeMeasurementInterval: 24 * time.Hour,
		EventDispatcher:            disp,
		RelayDomainNamePattern:     "snowflake.torproject.net$", // upstream main's default
		SummaryInterval:            summaryInterval,
		GeoIP:                      h.geoIP(),
		CovertDTLSConfig:           cdtls,
	}
	if cfg.TestRun {
		p.BrokerURL, p.RelayURL, p.STUNURL, p.NATProbeURL = cfg.Broker, cfg.Relay, cfg.Stun, cfg.NatProbe
	}
	r := &proxyRun{gen: h.gen, proxy: p, disp: disp, lis: lis, em: em, startedAt: h.now(), capacity: cfg.Capacity}
	h.cur = r
	log.Printf("host: starting the proxy (run %d, people at once %s)", r.gen, capacityText(cfg.Capacity))
	go func() {
		err := p.Start()
		h.runEv <- runEvent{gen: r.gen, kind: evExited, err: err}
	}()
}

func capacityText(c uint) string {
	if c == 0 {
		return "no limit"
	}
	return fmt.Sprint(c)
}

// stopRun does nothing until the run's first NAT check is over: the library's Stop closes a channel that Start makes,
// and only the check's end proves that it is there. reconcile asks again after every event.
func (h *Host) stopRun(r *proxyRun) {
	if r.stopped || !r.stoppable {
		return
	}
	h.detach(r)
	if r.proxy != nil { // nil only in the unit tests, which build runs by hand
		r.proxy.Stop()
	}
	h.restartWanted = false
	r.stopped = true
	r.stoppedAt = h.now()
	log.Printf("host: stopping the proxy (run %d)", r.gen)
}

// detach stops counting a run's clients and sets people now to 0: they are being dropped.
func (h *Host) detach(r *proxyRun) {
	r.lis.mu.Lock()
	r.lis.stopped = true
	if n := h.status.clearClients(); n > 0 && !r.lis.retired {
		// they stay in the counts until the run's last report has them
		h.ledger.Ended(n)
		r.lis.pending += n
	}
	r.lis.mu.Unlock()
}

// keepPending puts a run's pending connections into the totals. Only for the shutdown: otherwise retire gives them back.
func (h *Host) keepPending(r *proxyRun) {
	if r == nil || r.lis == nil {
		return
	}
	r.lis.mu.Lock()
	h.ledger.Keep(h.now(), r.lis.pending)
	r.lis.pending = 0
	r.lis.retire()
	r.lis.mu.Unlock()
}

// countBridgeLeft counts the bridge's bytes that no traffic report took: a run can stop without a last one.
func (h *Host) countBridgeLeft(now time.Time) {
	bIn, bOut := bridgeBytes.take()
	if bIn == 0 && bOut == 0 {
		return
	}
	in, out := relayTraffic(0, 0, bIn, bOut)
	h.ledger.AddBytes(now, in, out, 0)
	h.hourIn.Add(in)
	h.hourOut.Add(out)
}
