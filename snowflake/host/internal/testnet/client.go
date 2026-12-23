// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package testnet

import (
	"context"
	"errors"
	"fmt"
	"net"
	"regexp"
	"sync"
	"sync/atomic"
	"time"

	"github.com/pion/ice/v4"
	"github.com/pion/logging"
	"github.com/pion/webrtc/v4"

	"gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2/common/util"
)

// Guard counts what the clients' sockets were asked to do with any address but loopback. The
// packets themselves are dropped, never sent.
type Guard struct {
	Refused atomic.Int64 // packets not sent, because their address was not loopback
	Ignored atomic.Int64 // packets received from an address that is not loopback

	// what the refused packets were for; no address is kept
	RefusedIPv4, RefusedIPv6 atomic.Int64 // together Refused
	RefusedOwn               atomic.Int64 // of both, those to one of this PC's own addresses
}

func (g *Guard) refuse(a net.Addr) {
	g.Refused.Add(1)
	u, ok := a.(*net.UDPAddr)
	if !ok {
		return
	}
	if u.IP.To4() != nil {
		g.RefusedIPv4.Add(1)
	} else {
		g.RefusedIPv6.Add(1)
	}
	// asked each time: Windows changes the temporary IPv6 addresses during a long run
	own, err := net.InterfaceAddrs()
	if err != nil {
		return
	}
	for _, o := range own {
		if n, ok := o.(*net.IPNet); ok && n.IP.Equal(u.IP) {
			g.RefusedOwn.Add(1)
			return
		}
	}
}

// guardedConn is a UDP socket on 127.0.0.1 or [::1] that sends only to loopback.
type guardedConn struct {
	*net.UDPConn
	g *Guard
}

var errNotLoopback = errors.New("testnet: not a loopback address")

func loopback(a net.Addr) bool {
	u, ok := a.(*net.UDPAddr)
	return ok && u.IP.IsLoopback()
}

func (c *guardedConn) WriteTo(p []byte, a net.Addr) (int, error) {
	if !loopback(a) {
		c.g.refuse(a)
		return 0, errNotLoopback
	}
	return c.UDPConn.WriteTo(p, a)
}

func (c *guardedConn) ReadFrom(p []byte) (int, net.Addr, error) {
	for {
		n, a, err := c.UDPConn.ReadFrom(p)
		if err != nil {
			var t net.Error
			if errors.Is(err, net.ErrClosed) || errors.As(err, &t) && t.Timeout() {
				return n, a, err
			}
			continue // Windows: the port an earlier packet went to has closed (WSAECONNRESET)
		}
		if !loopback(a) {
			c.g.Ignored.Add(1)
			continue
		}
		return n, a, nil
	}
}

// Client is a WebRTC client whose only socket is on 127.0.0.1 or [::1].
type Client struct {
	pc     *webrtc.PeerConnection
	dc     *webrtc.DataChannel
	sock   *net.UDPConn
	mux    ice.UDPMux
	once   sync.Once
	opened chan struct{}
	closed chan struct{}

	Received atomic.Int64 // bytes that came back through the proxy
}

// connectionLine is the SDP's "c=" line. WebRTC takes addresses from the candidates and ignores
// it; the proxy reads it for the client's address (the country count, and the client_ip it
// tells the relay) when no candidate is public.
var connectionLine = regexp.MustCompile(`(?m)^c=IN IP[46] [^\r\n]*`)

// NewClient makes a client and its offer. publicIP, if not "", is the address the offer claims
// to come from (never contacted). An IPv6 one makes a client that uses IPv6 only.
func NewClient(g *Guard, publicIP string) (*Client, string, error) {
	network, own, kind, line := "udp4", loopbackIP, webrtc.NetworkTypeUDP4, "c=IN IP4 "
	if ip := net.ParseIP(publicIP); ip != nil && ip.To4() == nil {
		network, own, kind, line = "udp6", loopbackIP6, webrtc.NetworkTypeUDP6, "c=IN IP6 "
	}
	sock, err := net.ListenUDP(network, &net.UDPAddr{IP: own})
	if err != nil {
		return nil, "", err
	}
	c := &Client{sock: sock, opened: make(chan struct{}), closed: make(chan struct{})}
	// pion's own lines (a closed socket after a client vanishes, mostly) would fill a long run's
	// log: the mux too, which falls back to pion's default logger when given none
	quiet := logging.NewDefaultLoggerFactory()
	quiet.DefaultLogLevel = logging.LogLevelDisabled
	c.mux = webrtc.NewICEUDPMux(quiet.NewLogger("ice"), &guardedConn{sock, g})
	se := webrtc.SettingEngine{}
	se.SetICEMulticastDNSMode(ice.MulticastDNSModeDisabled)
	se.SetNetworkTypes([]webrtc.NetworkType{kind})
	se.SetIncludeLoopbackCandidate(true)
	se.SetIPFilter(func(ip net.IP) bool { return ip.IsLoopback() })
	se.SetICEUDPMux(c.mux)
	se.LoggerFactory = quiet
	fail := func(err error) (*Client, string, error) {
		c.Close()
		return nil, "", err
	}
	if c.pc, err = webrtc.NewAPI(webrtc.WithSettingEngine(se)).NewPeerConnection(webrtc.Configuration{}); err != nil {
		return fail(err)
	}
	if c.dc, err = c.pc.CreateDataChannel("snowflake", nil); err != nil {
		return fail(err)
	}
	var once sync.Once
	c.dc.OnOpen(func() { close(c.opened) })
	c.dc.OnClose(func() { once.Do(func() { close(c.closed) }) })
	c.dc.OnMessage(func(m webrtc.DataChannelMessage) { c.Received.Add(int64(len(m.Data))) })
	o, err := c.pc.CreateOffer(nil)
	if err != nil {
		return fail(err)
	}
	gathered := webrtc.GatheringCompletePromise(c.pc)
	if err := c.pc.SetLocalDescription(o); err != nil {
		return fail(err)
	}
	select {
	case <-gathered:
	case <-time.After(15 * time.Second):
		return fail(errors.New("ICE gathering did not finish"))
	}
	d := *c.pc.LocalDescription()
	if publicIP != "" {
		d.SDP = connectionLine.ReplaceAllString(d.SDP, line+publicIP)
	}
	s, err := util.SerializeSessionDescription(&d)
	if err != nil {
		return fail(err)
	}
	return c, s, nil
}

// Accept applies the proxy's answer and waits for the data channel to open.
func (c *Client) Accept(ctx context.Context, answer string) error {
	d, err := util.DeserializeSessionDescription(answer)
	if err != nil {
		return fmt.Errorf("the answer: %w", err)
	}
	if err := c.pc.SetRemoteDescription(*d); err != nil {
		return err
	}
	select {
	case <-c.opened:
		return nil
	case <-ctx.Done():
		return errors.New("the data channel did not open")
	}
}

// Send sends one message.
func (c *Client) Send(p []byte) error { return c.dc.Send(p) }

// Buffered is how much is waiting to be sent.
func (c *Client) Buffered() uint64 { return c.dc.BufferedAmount() }

// Closed is closed when the proxy ends the connection.
func (c *Client) Closed() <-chan struct{} { return c.closed }

// Close leaves politely: the proxy is told.
func (c *Client) Close() {
	c.once.Do(func() {
		if c.pc != nil {
			c.pc.Close()
		}
		c.mux.Close()
		c.sock.Close()
	})
}

// Vanish leaves without a word, as a client whose network drops: the socket closes first, so
// nothing more reaches the proxy.
func (c *Client) Vanish() {
	c.sock.Close()
	c.Close()
}
