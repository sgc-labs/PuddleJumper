// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"net/netip"
	"unsafe"

	"golang.org/x/sys/windows"
)

// dnsNoSuchName is DNS_ERROR_RCODE_NAME_ERROR (winerror.h), which x/sys does not have.
const dnsNoSuchName = windows.Errno(9003)

// dnsFreeRecordList is DnsFreeRecordList (DNS_FREE_TYPE, windns.h): the whole list at once.
const dnsFreeRecordList = 1

// dnsTreatAsFQDN is DNS_QUERY_TREAT_AS_FQDN (windns.h): never the name with a company's own ending.
const dnsTreatAsFQDN = 0x1000

func lookUpBroker() nameAnswer {
	return lookUp(brokerName(), dnsAddresses)
}

func lookUp(name string, ask func(name string, qtype uint16) ([]netip.Addr, error)) nameAnswer {
	var all []netip.Addr
	sure := true
	for _, qtype := range []uint16{windows.DNS_TYPE_A, windows.DNS_TYPE_AAAA} {
		addrs, err := ask(name, qtype)
		if err != nil && !errors.Is(err, windows.DNS_INFO_NO_RECORDS) && !errors.Is(err, dnsNoSuchName) {
			sure = false
		}
		all = append(all, addrs...)
	}
	return judgeName(all, sure)
}

// dnsAddresses asks through DnsQuery. Go's resolver uses getaddrinfo, which leaves out 0.0.0.0 and ::,
// and those are what most filters answer.
func dnsAddresses(name string, qtype uint16) ([]netip.Addr, error) {
	var list *windows.DNSRecord
	err := windows.DnsQuery(name, qtype, dnsTreatAsFQDN, nil, &list, nil)
	if list != nil {
		defer windows.DnsRecordListFree(list, dnsFreeRecordList)
	}
	if err != nil {
		return nil, err
	}
	var addrs []netip.Addr
	for r := list; r != nil; r = r.Next {
		if r.Type != qtype || r.Dw&windows.DnsSectionAdditional > windows.DnsSectionAnswer {
			continue // an alias on the way, or a record beside the answer
		}
		size := 4
		if qtype == windows.DNS_TYPE_AAAA {
			size = 16
		}
		if int(r.Length) != size {
			continue
		}
		// in network byte order (DNS_A_DATA, DNS_AAAA_DATA)
		if a, ok := netip.AddrFromSlice(unsafe.Slice((*byte)(unsafe.Pointer(&r.Data[0])), size)); ok {
			addrs = append(addrs, a)
		}
	}
	return addrs, nil
}
