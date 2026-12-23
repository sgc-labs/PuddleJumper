// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

package main

import (
	"errors"
	"fmt"
	"os"
	"reflect"
	"strings"
	"testing"

	"golang.org/x/sys/windows/registry"
)

// In a throwaway key of the account that runs the tests, never a service's.
func TestRegistrySummary(t *testing.T) {
	base := fmt.Sprintf(`Software\sgc-snowflake-test-%d`, os.Getpid())
	path := base + `\` + summaryKey("SgcSnowflakeTest")
	put := registrySummary(registry.CURRENT_USER, path)
	if err := put([]string{"version=1"}); !errors.Is(err, registry.ErrNotExist) {
		t.Fatalf("with no key: %v", err)
	}
	if k, err := registry.OpenKey(registry.CURRENT_USER, base, registry.READ); err == nil {
		k.Close()
		t.Fatal("the key was made by the write")
	}
	k, _, err := registry.CreateKey(registry.CURRENT_USER, path, registry.READ)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		k.Close()
		for p := path; len(p) >= len(base); p = p[:lastSlash(p)] {
			if err := registry.DeleteKey(registry.CURRENT_USER, p); err != nil {
				t.Errorf("%s: %v", p, err)
			}
		}
	})
	for _, want := range [][]string{{"version=1", "day_kb=70000"}, {"version=1", "day_kb=8"}} {
		if err := put(want); err != nil {
			t.Fatal(err)
		}
		got, kind, err := k.GetStringsValue(summaryValue)
		if err != nil || kind != registry.MULTI_SZ || !reflect.DeepEqual(got, want) {
			t.Fatalf("got %q (%d, %v), want %q", got, kind, err, want)
		}
	}

	// the reason beside it: written, written over and taken away, and the numbers stay
	why := registryWaiting(registry.CURRENT_USER, path)
	for _, want := range [][]string{nil, {"version=1", "reason=totals-lost"}, {"version=1", "reason=settings-reset"}, nil, nil} {
		if err := why(want); err != nil {
			t.Fatalf("%q: %v", want, err)
		}
		got, kind, err := k.GetStringsValue("Waiting")
		if want == nil && !errors.Is(err, registry.ErrNotExist) ||
			want != nil && (err != nil || kind != registry.MULTI_SZ || !reflect.DeepEqual(got, want)) {
			t.Fatalf("got %q (%d, %v), want %q", got, kind, err, want)
		}
	}
	if got, _, err := k.GetStringsValue(summaryValue); err != nil || len(got) != 2 {
		t.Fatalf("the numbers after it: %q, %v", got, err)
	}
	none := registryWaiting(registry.CURRENT_USER, path+"-none")
	if err := none(nil); err != nil {
		t.Fatalf("nothing to take away, with no key: %v", err)
	}
	if err := none([]string{"version=1"}); !errors.Is(err, registry.ErrNotExist) {
		t.Fatalf("a reason with no key: %v", err)
	}
}

// The service gives its host the things that a run in a console does without.
func TestServiceGivesItsHostTheSummaryAndTheName(t *testing.T) {
	x := startSvc(t, func(h *Host) {
		if h.putSummary == nil || h.askName == nil {
			t.Errorf("the numbers: %v, the name: %v", h.putSummary != nil, h.askName != nil)
			return
		}
		err := h.putSummary(nil) // no such service, and the error names the key
		if !errors.Is(err, registry.ErrNotExist) || !strings.HasPrefix(err.Error(), summaryKey("SgcSnowflakeUnitTest")+":") {
			t.Errorf("the numbers of a service that is not there: %v", err)
		}
		if h.putWaiting == nil {
			t.Error("it has no way to say why sharing waits")
			return
		}
		err = h.putWaiting([]string{"version=1"})
		if !errors.Is(err, registry.ErrNotExist) || !strings.HasPrefix(err.Error(), summaryKey("SgcSnowflakeUnitTest")+":") {
			t.Errorf("the reason of a service that is not there: %v", err)
		}
	})
	x.stop()
	if got := summaryKey("SgcSnowflake"); got != `SYSTEM\CurrentControlSet\Services\SgcSnowflake\Parameters` {
		t.Errorf("the key is %s", got)
	}
}

func lastSlash(p string) int {
	for i := len(p) - 1; i > 0; i-- {
		if p[i] == '\\' {
			return i
		}
	}
	return 0
}
