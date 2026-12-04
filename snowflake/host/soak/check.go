// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

//go:build windows

package main

import (
	"encoding/csv"
	"encoding/json"
	"flag"
	"fmt"
	"io"
	"math"
	"os"
	"path/filepath"
	"slices"
	"strconv"
	"strings"
	"time"
)

// The checker. The question is whether anything climbs steadily after the first hour, in a
// program whose numbers go up and down all the time with the people connected and with Go's
// garbage collector. The method, for each number and each process the program ran as:
//
//  1. The first hour of the process is left out (-settle), counted from the run's start for the
//     process the run began with (the harness starts it before the first reading) and from its
//     first reading for one started again.
//  2. What is left is cut into whole cycles (one hour as shipped), counted from the run's start,
//     so that every block holds the same mix of busy, quiet, silent and down. A block counts
//     with at least three readings.
//  3. A block's value is its floor: the lowest reading in it. People and uncollected garbage
//     lift a reading; what has leaked is still there at the lowest one.
//  4. The trend over the floors is the Theil-Sen slope (the median of the slopes between every
//     two blocks), which one odd block cannot move.
//  5. A number climbs steadily when all of these hold: the Mann-Kendall test says the floors rise
//     (z at least 2.33, about 1 chance in 100 for floors in random order); the slope is at least
//     the number's limit a day; the slope over the later half of the blocks is at least half of
//     that (a step that happened once and then stayed is not a climb); and the rise over the
//     time measured is at least the number's smallest rise (so that a short run is not judged
//     by noise made large by a day's worth).
//
// Six blocks are needed, so with the shipped settings a verdict takes seven hours of one process
// (hours 1 to 7 are the blocks; the last reading is taken at the end, -for after the start);
// anything shorter is "too short to say", never "steady". A process started again during the
// run is judged from the first whole cycle that begins an hour or more after its first reading.

const (
	exitSteady   = 0
	exitClimbing = 1
	exitTooShort = 2
	exitInvalid  = 3

	minBlocks   = 6
	minInBlock  = 3
	mannKendall = 2.33
)

// limit is a number the checker judges.
type limit struct {
	column  string
	perDay  float64 // a climb slower than this is not one
	minRise float64 // nor is one that has not come to this much
	unit    float64 // what to divide by to print it
	label   string
}

const mb = 1e6

var limits = []limit{
	{"private_bytes", 5 * mb, 2 * mb, mb, "private MB"},
	{"working_set", 20 * mb, 5 * mb, mb, "working set MB"},
	{"heap_alloc", 2 * mb, 1 * mb, mb, "Go heap MB"},
	{"goroutines", 24, 6, 1, "goroutines"},
	{"handles", 24, 8, 1, "handles"},
	{"threads", 6, 3, 1, "threads"},
}

type checkOptions struct {
	Settle time.Duration // left out at the start of each process
	Block  time.Duration // 0: the run's cycle
}

func checkCommand(args []string) (int, error) {
	fs := flag.NewFlagSet("check", flag.ExitOnError)
	var o checkOptions
	fs.DurationVar(&o.Settle, "settle", time.Hour, "leave out this much at the start of each process")
	fs.DurationVar(&o.Block, "block", 0, "the block's length (0: the run's cycle)")
	fs.Parse(args)
	if fs.NArg() != 1 {
		usage()
	}
	return checkFolder(fs.Arg(0), o, os.Stdout)
}

// reading is one row of samples.csv.
type reading struct {
	seconds float64
	phase   string
	start   int // which start of the program it is from
	v       map[string]float64
}

// readSamples reads samples.csv. A row with a missing number keeps the ones it has.
func readSamples(r io.Reader) ([]reading, error) {
	c := csv.NewReader(r)
	c.FieldsPerRecord = -1 // the last row of a run that was cut off may be short
	head, err := c.Read()
	if err != nil {
		return nil, err
	}
	var out []reading
	for {
		rec, err := c.Read()
		if err == io.EOF {
			return out, nil
		}
		if err != nil {
			return out, nil // cut off in the middle of the last row
		}
		if len(rec) != len(head) {
			continue
		}
		x := reading{v: map[string]float64{}}
		for i, name := range head {
			switch name {
			case "phase":
				x.phase = rec[i]
			default:
				if f, err := strconv.ParseFloat(rec[i], 64); err == nil {
					x.v[name] = f
				}
			}
		}
		x.seconds, x.start = x.v["seconds"], int(x.v["start"])
		out = append(out, x)
	}
}

// floors returns the lowest reading of a column in each whole block that begins settle or more
// after began (the process's start, in seconds since the run's start), with the block's middle
// in hours since the run's start.
func floors(rows []reading, column string, began float64, settle, block time.Duration) (hours, low []float64) {
	if len(rows) == 0 {
		return nil, nil
	}
	b := block.Seconds()
	from := began + settle.Seconds()
	last := rows[len(rows)-1].seconds
	type acc struct {
		n   int
		min float64
	}
	blocks := map[int]*acc{}
	for _, r := range rows {
		v, ok := r.v[column]
		k := int(r.seconds / b)
		// whole blocks only: the mix of phases must be the same in each
		if !ok || float64(k)*b < from-1 || float64(k+1)*b > last+1 {
			continue
		}
		a := blocks[k]
		if a == nil {
			a = &acc{min: math.Inf(1)}
			blocks[k] = a
		}
		a.n++
		a.min = min(a.min, v)
	}
	var keys []int
	for k, a := range blocks {
		if a.n >= minInBlock {
			keys = append(keys, k)
		}
	}
	slices.Sort(keys)
	for _, k := range keys {
		hours = append(hours, (float64(k)+0.5)*b/3600)
		low = append(low, blocks[k].min)
	}
	return hours, low
}

// theilSen is the median of the slopes between every two points.
func theilSen(x, y []float64) float64 {
	var s []float64
	for i := range x {
		for j := i + 1; j < len(x); j++ {
			if x[j] != x[i] {
				s = append(s, (y[j]-y[i])/(x[j]-x[i]))
			}
		}
	}
	if len(s) == 0 {
		return 0
	}
	slices.Sort(s)
	if n := len(s); n%2 == 0 {
		return (s[n/2-1] + s[n/2]) / 2
	}
	return s[len(s)/2]
}

// mannKendallZ is the Mann-Kendall statistic, normal approximation, corrected for ties: how far
// the values are from being in random order, above 0 when they rise.
func mannKendallZ(y []float64) float64 {
	n := float64(len(y))
	s := 0.0
	ties := map[float64]float64{}
	for i := range y {
		ties[y[i]]++
		for j := i + 1; j < len(y); j++ {
			switch {
			case y[j] > y[i]:
				s++
			case y[j] < y[i]:
				s--
			}
		}
	}
	v := n * (n - 1) * (2*n + 5)
	for _, t := range ties {
		v -= t * (t - 1) * (2*t + 5)
	}
	if v <= 0 || s == 0 {
		return 0
	}
	return (s - math.Copysign(1, s)) / math.Sqrt(v/18)
}

// trend is the judgment of one number in one process.
type trend struct {
	blocks      int
	first, last float64 // the first and the last block's floor
	perDay      float64
	laterPerDay float64
	z           float64
	climbs      bool
}

func judge(hours, low []float64, l limit) trend {
	t := trend{blocks: len(low)}
	if t.blocks == 0 {
		return t
	}
	t.first, t.last = low[0], low[len(low)-1]
	if t.blocks < minBlocks {
		return t
	}
	half := t.blocks / 2
	t.perDay = theilSen(hours, low) * 24
	t.laterPerDay = theilSen(hours[half:], low[half:]) * 24
	t.z = mannKendallZ(low)
	rise := t.perDay / 24 * (hours[len(hours)-1] - hours[0])
	t.climbs = t.z >= mannKendall && t.perDay >= l.perDay && t.laterPerDay >= l.perDay/2 && rise >= l.minRise
	return t
}

func readJSON(path string, v any) error {
	data, err := os.ReadFile(path)
	if err != nil {
		return err
	}
	return json.Unmarshal(data, v)
}

// checkFolder judges a finished run, or one still going (then inside.json and network.json are
// not there yet), and writes the report to w and to check.txt.
func checkFolder(folder string, o checkOptions, w io.Writer) (int, error) {
	var s settings
	if err := readJSON(filepath.Join(folder, "run.json"), &s); err != nil {
		return exitInvalid, err
	}
	f, err := os.Open(filepath.Join(folder, "samples.csv"))
	if err != nil {
		return exitInvalid, err
	}
	defer f.Close()
	rows, err := readSamples(f)
	if err != nil {
		return exitInvalid, fmt.Errorf("samples.csv: %w", err)
	}
	if o.Block == 0 {
		o.Block = s.Cycle
	}
	var b strings.Builder
	code := report(&b, s, rows, o)
	var faults []string
	var in insideResult
	if err := readJSON(filepath.Join(folder, "inside.json"), &in); os.IsNotExist(err) {
		faults = append(faults, "the run has not ended, or was cut off: inside.json is not there")
	} else if err != nil {
		faults = append(faults, "inside.json cannot be read: "+err.Error())
	} else {
		fmt.Fprintf(&b, "\nContainer: %s.\nProgram: %d starts, %d recycles (code 3, as designed), %d unexpected ends, stopped when asked: %v.\n",
			in.Contained, in.Starts, in.Recycles, in.Unexpected, in.StoppedWhenAsked)
		fmt.Fprintf(&b, "The people's sockets: %d packets to another address refused, %d from one ignored.\n", in.GuardRefused, in.GuardIgnored)
		if in.Unexpected > 0 || !in.StoppedWhenAsked {
			faults = append(faults, "the program ended when it was not asked to, or did not stop when it was (events.csv)")
		}
		if in.Contained == "" {
			faults = append(faults, "the container was not proved")
		}
	}
	var net networkResult
	if err := readJSON(filepath.Join(folder, "network.json"), &net); os.IsNotExist(err) {
		faults = append(faults, "network.json is not there: the connections were not watched to the end")
	} else if err != nil {
		faults = append(faults, "network.json cannot be read: "+err.Error())
	} else {
		fmt.Fprintf(&b, "Network: %d looks at Windows' tables (%d failed), %d TCP rows, %d not on loopback; at most %d TCP and %d UDP sockets at once.\n",
			net.Looks, net.LooksFailed, net.TCPRows, net.Outside, net.MaxTCP, net.MaxUDP)
		if net.Outside > 0 {
			faults = append(faults, "a connection or a listening port that is not on loopback (connections.csv)")
		}
		if net.Looks == 0 || net.TCPRows == 0 || net.LooksFailed*20 > net.Looks {
			faults = append(faults, "the connections were not watched often enough to say")
		}
	}
	faults = append(faults, loadFaults(s, rows)...)
	for _, p := range faults {
		fmt.Fprintf(&b, "NOT VALID: %s.\n", p)
	}
	if len(faults) > 0 {
		code = exitInvalid
	}
	fmt.Fprintf(&b, "\nVerdict: %s.\n", map[int]string{exitSteady: "steady, nothing climbs", exitClimbing: "CLIMBING",
		exitTooShort: "too short to say", exitInvalid: "not valid, see above"}[code])
	io.WriteString(w, b.String())
	text := strings.ReplaceAll(b.String(), "\n", "\r\n")
	if err := os.WriteFile(filepath.Join(folder, "check.txt"), []byte(text), 0o644); err != nil {
		return exitInvalid, err
	}
	return code, nil
}

// loadFaults says when a run cannot show anything: nobody connected, or numbers were missing.
func loadFaults(s settings, rows []reading) (faults []string) {
	missing, busy := 0, []float64{}
	for _, r := range rows {
		if _, ok := r.v["private_bytes"]; !ok {
			missing++
		} else if _, ok := r.v["goroutines"]; !ok {
			missing++
		}
		if p, ok := r.v["people"]; ok && r.phase == phaseBusy {
			busy = append(busy, p)
		}
	}
	if len(rows) == 0 || missing*10 > len(rows) {
		faults = append(faults, fmt.Sprintf("%d of %d readings have numbers missing", missing, len(rows)))
	}
	if s.Profile == "mixed" || s.Profile == phaseBusy {
		if m := median(busy); m < float64(s.People)/2 {
			faults = append(faults, fmt.Sprintf("the program had %.0f people at once while busy (the median), under half of %d", m, s.People))
		}
	}
	return faults
}

func median(v []float64) float64 {
	if len(v) == 0 {
		return 0
	}
	v = slices.Sorted(slices.Values(v))
	return v[len(v)/2]
}

// report writes the trends of each process and returns the verdict on them.
func report(b *strings.Builder, s settings, rows []reading, o checkOptions) int {
	fmt.Fprintf(b, "Soak of %s %s...\n%d people, profile %s, cycle %v, a reading every %v; %d readings over %s.\n", exeName,
		s.ExeSHA[:min(12, len(s.ExeSHA))], s.People, s.Profile, s.Cycle, s.Every, len(rows), span(rows))
	if len(rows) == 0 {
		return exitTooShort
	}
	end := rows[len(rows)-1].v
	fmt.Fprintf(b, "Connections: %.0f opened, %.0f left, %.0f vanished, %.0f ended by the program, %.0f never connected on purpose, %.0f without an answer, %.0f that did not open, %.0f without anything coming back; %.1f MB through the relay.\n",
		end["connected_total"], end["left_total"], end["vanished_total"], end["dropped_total"], end["ghosts_total"], end["no_answer_total"], end["not_opened_total"], end["mute_total"], end["relay_bytes"]/mb)
	byPhase := map[string][]float64{}
	for _, r := range rows {
		if p, ok := r.v["people"]; ok {
			byPhase[r.phase] = append(byPhase[r.phase], p)
		}
	}
	for _, p := range []string{phaseBusy, phaseQuiet, phaseSilent, phaseDown} {
		if v := byPhase[p]; len(v) > 0 {
			fmt.Fprintf(b, "People at once while %s: median %.0f, at most %.0f (%d readings).\n", p, median(v), slices.Max(v), len(v))
		}
	}
	starts, began := byProcess(rows)
	var order []int
	for k := range starts {
		order = append(order, k)
	}
	slices.Sort(order)
	judged, climbing, longest := false, false, 0.0
	for _, k := range order {
		seg := starts[k]
		fmt.Fprintf(b, "\nProcess %d of %d: %d readings over %s. All readings, then the floors of the blocks of %v after the first %v:\n",
			k, len(order), len(seg), span(seg), o.Block, o.Settle)
		fmt.Fprintf(b, "%-15s %9s %9s %9s %9s | %6s %9s %9s %10s %10s %6s  %s\n", "", "first", "lowest", "highest", "last", "blocks", "first", "last", "per day", "later/day", "z", "verdict")
		for _, l := range limits {
			var all []float64
			for _, r := range seg {
				if v, ok := r.v[l.column]; ok {
					all = append(all, v/l.unit)
				}
			}
			if len(all) == 0 {
				fmt.Fprintf(b, "%-15s no readings\n", l.label)
				continue
			}
			hours, low := floors(seg, l.column, began[k], o.Settle, o.Block)
			t := judge(hours, low, l)
			if len(hours) > 0 {
				longest = max(longest, hours[len(hours)-1]-hours[0]+o.Block.Hours())
			}
			verdict := "too short to say"
			if t.blocks >= minBlocks {
				judged, verdict = true, "steady"
				if t.climbs {
					climbing, verdict = true, "CLIMBS"
				}
				fmt.Fprintf(b, "%-15s %9.1f %9.1f %9.1f %9.1f | %6d %9.1f %9.1f %+10.2f %+10.2f %6.2f  %s\n", l.label, all[0], slices.Min(all), slices.Max(all), all[len(all)-1],
					t.blocks, t.first/l.unit, t.last/l.unit, t.perDay/l.unit, t.laterPerDay/l.unit, t.z, verdict)
			} else {
				fmt.Fprintf(b, "%-15s %9.1f %9.1f %9.1f %9.1f | %6d %9s %9s %10s %10s %6s  %s\n", l.label, all[0], slices.Min(all), slices.Max(all), all[len(all)-1],
					t.blocks, "", "", "", "", "", verdict)
			}
		}
	}
	switch {
	case !judged:
		return exitTooShort
	case o.Settle < time.Hour || longest < trialHours:
		// a trial of the harness: the rows say what the method finds, but minutes are not days
		fmt.Fprintf(b, "\nJudged on %.1f hours after the first %v: a trial, not a soak (a verdict needs the first hour left out and %v hours judged). A climb above is a lead to follow in a long run; \"steady\" above means nothing yet.\n",
			longest, o.Settle, trialHours)
		return exitTooShort
	case climbing:
		return exitClimbing
	}
	return exitSteady
}

// byProcess splits the readings by the process they are from, and says when each process
// started, in seconds since the run's start: the one of the run's first reading at the start
// (0: the harness starts it before the first reading, which comes one -every later), one
// started again at its first reading, which is no earlier than it started.
func byProcess(rows []reading) (starts map[int][]reading, began map[int]float64) {
	starts, began = map[int][]reading{}, map[int]float64{}
	for i, r := range rows {
		if r.start <= 0 {
			continue
		}
		if _, seen := starts[r.start]; !seen && i > 0 {
			began[r.start] = r.seconds
		}
		starts[r.start] = append(starts[r.start], r)
	}
	return starts, began
}

// trialHours is the least time judged, after the first hour, for a verdict.
const trialHours = 6

func span(rows []reading) string {
	if len(rows) == 0 {
		return "no time"
	}
	return time.Duration((rows[len(rows)-1].seconds - rows[0].seconds) * float64(time.Second)).Round(time.Second).String()
}
