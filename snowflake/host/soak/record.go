// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"fmt"
	"io"
	"net/http"
	"os"
	"path/filepath"
	"runtime"
	"strconv"
	"strings"
	"time"
	"unsafe"

	"golang.org/x/sys/windows"
)

// The recorder. Memory and handles come from Windows; the Go heap, the goroutines, the state and
// the people connected come from the metrics page the program already serves on 127.0.0.1.

var (
	procGetProcessHandleCount = kernel32.NewProc("GetProcessHandleCount")
	procGetProcessMemoryInfo  = kernel32.NewProc("K32GetProcessMemoryInfo")
)

type processMemoryCountersEx struct {
	CB, PageFaultCount                                                 uint32
	PeakWorkingSetSize, WorkingSetSize                                 uintptr
	QuotaPeakPagedPool, QuotaPagedPool, QuotaPeakNonPaged, QuotaNonPag uintptr
	PagefileUsage, PeakPagefileUsage, PrivateUsage                     uintptr
}

// columns is the header of samples.csv. The checker reads columns by these names.
var columns = []string{"utc", "seconds", "phase", "pid", "start", "state",
	"private_bytes", "working_set", "handles", "threads", "goroutines", "heap_alloc", "heap_inuse", "heap_sys", "gc_count",
	"people", "people_harness", "connected_total", "connected6_total", "left_total", "vanished_total", "dropped_total", "ghosts_total",
	"no_answer_total", "not_opened_total", "mute_total", "offer_errors_total",
	"broker_polls", "relay_conns", "relay_bytes", "month_kb", "data_bytes", "guard_refused", "guard_ignored",
	"harness_go_sys_bytes", "error"}

type recorder struct {
	d    *driver
	f    *os.File
	http *http.Client
	page string
	// key is the program's status page key file, read for each sample: a restarted program
	// makes a new key
	key string

	samples, failed int
}

func newRecorder(d *driver, path string, port int, key string) (*recorder, error) {
	f, err := os.Create(path)
	if err != nil {
		return nil, err
	}
	fmt.Fprint(f, strings.Join(columns, ",")+"\r\n")
	return &recorder{d: d, f: f, page: fmt.Sprintf("http://127.0.0.1:%d/metrics", port), key: key,
		http: &http.Client{Timeout: 10 * time.Second, Transport: &http.Transport{Proxy: nil, DisableKeepAlives: true}}}, nil
}

func (r *recorder) close() { r.f.Close() }

// metrics reads the program's page with its key, as Puddle Jumper does: the value of each
// series without labels, and each series with them under its whole name.
func (r *recorder) metrics() (map[string]string, error) {
	key, err := os.ReadFile(r.key)
	if err != nil {
		return nil, fmt.Errorf("the status page's key: %w", err)
	}
	req, err := http.NewRequest("GET", r.page, nil)
	if err != nil {
		return nil, err
	}
	req.Header.Set("Authorization", "Bearer "+strings.TrimSpace(string(key)))
	resp, err := r.http.Do(req)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	body, err := io.ReadAll(io.LimitReader(resp.Body, 4<<20))
	if err != nil || resp.StatusCode != http.StatusOK {
		return nil, fmt.Errorf("status %d, %v", resp.StatusCode, err)
	}
	return parseMetrics(string(body)), nil
}

func parseMetrics(page string) map[string]string {
	m := map[string]string{}
	for _, line := range strings.Split(page, "\n") {
		if strings.HasPrefix(line, "#") {
			continue
		}
		if i := strings.LastIndexByte(line, ' '); i > 0 {
			m[line[:i]] = strings.TrimSpace(line[i+1:])
		}
		if s, ok := strings.CutPrefix(line, `sgc_snowflake_state{state="`); ok {
			m["state"], _, _ = strings.Cut(s, `"`)
		}
	}
	return m
}

// processNumbers is what Windows says about a process.
func processNumbers(h windows.Handle, pid int) (private, working uint64, handles uint32, threads int, err error) {
	var pm processMemoryCountersEx
	pm.CB = uint32(unsafe.Sizeof(pm))
	if ok, _, e := procGetProcessMemoryInfo.Call(uintptr(h), uintptr(unsafe.Pointer(&pm)), uintptr(pm.CB)); ok == 0 {
		return 0, 0, 0, 0, fmt.Errorf("memory: %w", e)
	}
	if ok, _, e := procGetProcessHandleCount.Call(uintptr(h), uintptr(unsafe.Pointer(&handles))); ok == 0 {
		return 0, 0, 0, 0, fmt.Errorf("handles: %w", e)
	}
	snap, err := windows.CreateToolhelp32Snapshot(windows.TH32CS_SNAPTHREAD, 0)
	if err != nil {
		return 0, 0, 0, 0, fmt.Errorf("threads: %w", err)
	}
	defer windows.CloseHandle(snap)
	var te windows.ThreadEntry32
	te.Size = uint32(unsafe.Sizeof(te))
	for err := windows.Thread32First(snap, &te); err == nil; err = windows.Thread32Next(snap, &te) {
		if te.OwnerProcessID == uint32(pid) {
			threads++
		}
	}
	return uint64(pm.PrivateUsage), uint64(pm.WorkingSetSize), handles, threads, nil
}

func folderSize(dir string) (n int64) {
	entries, _ := os.ReadDir(dir)
	for _, e := range entries {
		if i, err := e.Info(); err == nil && !e.IsDir() {
			n += i.Size()
		}
	}
	return n
}

// sample writes one row. A number that could not be read is left empty, never 0.
func (r *recorder) sample() {
	d := r.d
	phase, _ := d.now()
	v := sampleRow{"utc": time.Now().UTC().Format(time.RFC3339),
		"seconds": fmt.Sprintf("%.0f", time.Since(d.start).Seconds()), "phase": phase}
	running, problems := v.addProcess(d.prog)
	if !running {
		problems = append(problems, "the program is not running")
	} else if m, err := r.metrics(); err != nil {
		problems = append(problems, "metrics page: "+err.Error())
	} else {
		problems = append(problems, v.addMetrics(m)...)
	}
	v.addHarness(d)
	r.samples++
	if len(problems) > 0 {
		r.failed++
		v["error"] = `"` + strings.ReplaceAll(strings.Join(problems, "; "), `"`, "'") + `"`
	}
	row := make([]string, len(columns))
	for i, c := range columns {
		row[i] = v[c]
	}
	fmt.Fprint(r.f, strings.Join(row, ",")+"\r\n")
}

// sampleRow is one row of samples.csv, by column.
type sampleRow map[string]string

func (v sampleRow) set(column string, n int64) { v[column] = strconv.FormatInt(n, 10) }

// addProcess adds what Windows says about the program, if it is running.
func (v sampleRow) addProcess(p *program) (running bool, problems []string) {
	p.read(func(h windows.Handle, pid int) {
		running = true
		v.set("pid", int64(pid))
		v.set("start", int64(p.starts))
		private, working, handles, threads, err := processNumbers(h, pid)
		if err != nil {
			problems = append(problems, err.Error())
			return
		}
		v.set("private_bytes", int64(private))
		v.set("working_set", int64(working))
		v.set("handles", int64(handles))
		v.set("threads", int64(threads))
	})
	return running, problems
}

// addMetrics adds what the program's own page says, and returns what is not on it.
func (v sampleRow) addMetrics(m map[string]string) (problems []string) {
	v["state"] = m["state"]
	for column, series := range map[string]string{"goroutines": "go_goroutines", "heap_alloc": "go_memstats_heap_alloc_bytes",
		"heap_inuse": "go_memstats_heap_inuse_bytes", "heap_sys": "go_memstats_heap_sys_bytes",
		"gc_count": "go_gc_duration_seconds_count",
		"people":   "sgc_snowflake_clients"} {
		if f, err := strconv.ParseFloat(m[series], 64); err == nil {
			v.set(column, int64(f))
		} else {
			problems = append(problems, series+" is not on the page")
		}
	}
	in, errIn := strconv.ParseFloat(m[`sgc_snowflake_month_kb{dir="in"}`], 64)
	out, errOut := strconv.ParseFloat(m[`sgc_snowflake_month_kb{dir="out"}`], 64)
	if errIn == nil && errOut == nil {
		v.set("month_kb", int64(in+out))
	} else {
		problems = append(problems, "sgc_snowflake_month_kb is not on the page")
	}
	return problems
}

// addHarness adds the totals of the people, the servers and the guard, and this program's own memory.
func (v sampleRow) addHarness(d *driver) {
	v.set("people_harness", d.n.now.Load())
	v.set("connected_total", d.n.connected.Load())
	v.set("connected6_total", d.n.connected6.Load())
	v.set("left_total", d.n.left.Load())
	v.set("vanished_total", d.n.vanished.Load())
	v.set("dropped_total", d.n.droppedByProxy.Load())
	v.set("ghosts_total", d.n.ghosts.Load())
	v.set("no_answer_total", d.n.noAnswer.Load())
	v.set("not_opened_total", d.n.notOpened.Load())
	v.set("mute_total", d.n.mute.Load())
	v.set("offer_errors_total", d.n.offersFailed.Load())
	v.set("broker_polls", d.broker.Polls.Load())
	v.set("relay_conns", d.relay.Conns.Load())
	v.set("relay_bytes", d.relay.Bytes.Load())
	v.set("data_bytes", folderSize(filepath.Join(d.dir, "program", "data")))
	v.set("guard_refused", d.guard.Refused.Load())
	v.set("guard_ignored", d.guard.Ignored.Load())
	var ms runtime.MemStats
	runtime.ReadMemStats(&ms)
	v.set("harness_go_sys_bytes", int64(ms.Sys))
}
