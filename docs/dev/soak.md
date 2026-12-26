# Soaking the sharing program

A soak runs the sharing program (`sgc-snowflake.exe`) for days while people connect, send and leave, and says whether its memory, handles, threads or goroutines climb (issue #10). It covers the sharing program only, not the window or the tray.

Everything it talks to is on this PC: a test broker, relay, STUN server and people, all on 127.0.0.1 or `[::1]`. The harness is `snowflake\host\soak`, started by `snowflake\soak.ps1`.

## Run it

Build once, to get the pinned Go toolchain and the program:

```
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1
```

Then, as yourself and not as administrator, start one run for each number of people. Two can run side by side.

```
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Out .build\soak-10 -People 10 -Hours 72
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Out .build\soak-quiet -Profile quiet -Hours 72
```

| Option | Default | What it does |
|---|---|---|
| `-Out` | (needed) | A new or empty folder for the results |
| `-People` | 10 | The people limit; two more than that keep trying |
| `-Hours` | 72 | How long |
| `-Profile` | `mixed` | `mixed`, `busy`, `quiet`, `silent` or `flapping` (below) |
| `-Cycle` | `60m` | One round of the mixed profile, and the checker's block |
| `-Every` | `1m` | How often a reading is written |
| `-Exe` | `snowflake\sgc-snowflake.exe` | Another copy, which must still match `snowflake\SHA256SUMS` |

- **Stop early:** create an empty file named `stop` in the results folder, or press Ctrl+C.
- **Judge a run,** finished or still going: `-Check <folder>`.
- **Clean up after a run that was killed:** `-Forget <folder>`.

The PC stays awake until the run ends.

## What a run does

| Profile | What happens |
|---|---|
| `busy` | People come every few seconds, stay a minute on average, send data, and leave. Some vanish, some never connect. |
| `quiet` | Nobody comes. |
| `silent` | The broker takes every request and answers none. |
| `flapping` | The network goes and comes back all the time. |
| `mixed` | Each cycle is busy for nine twelfths, then quiet, silent and flapping for one each. |

If the program ends by itself, the harness starts it again after the same delays as Windows would (`SnowflakeServiceCommands.FailureActions`), and judges each start on its own. Any end with a code other than 3, the planned recycle, makes the run not valid.

## Read the result

| Exit code | Meaning |
|---|---|
| 0 | Nothing climbs |
| 1 | Something climbs |
| 2 | Too short to say, or a trial |
| 3 | The run is not valid: the program ended without being asked, a connection left loopback, or there were too few readings, people, or people over IPv6 |

`check.txt` has the report. `samples.csv` has the readings, `events.csv` the phases and restarts, `connections.csv` and `network.json` the connections seen, and `program\data` the program's own logs. A number that could not be read is left empty, never 0.

The checker (`check.go`) leaves out each process's first hour, cuts the rest into whole cycles, and takes the lowest reading of each. What has leaked is still there at the lowest reading. A number climbs only when all of these hold:

- the lowest readings rise steadily (Mann-Kendall z of 2.33 or more);
- the slope (Theil-Sen) reaches the daily limit, and at least half of it over the later half, so one step up is not a climb;
- the whole rise reaches the smallest rise.

| Number | Limit a day | Smallest rise |
|---|---|---|
| Private bytes | 5 MB | 2 MB |
| Working set | 20 MB | 5 MB |
| Go heap | 2 MB | 1 MB |
| Goroutines | 24 | 6 |
| Handles | 24 | 8 |
| Threads | 6 | 3 |

A verdict needs six blocks, so seven hours with the default settings. A shorter first hour or cycle (`-Settle`, `-Cycle`) makes the run a trial of the harness, never a verdict.

## Nothing reaches the internet

- **Addresses:** every test server and person uses 127.0.0.1 or `[::1]` only. The program accepts test addresses only with `TestRun=1`, and only on 127.0.0.1, for STUN also on `[::1]`. The addresses in people's offers are documentation addresses, and nothing is sent to them.
- **Container:** the harness and the program run in a Windows AppContainer with no capabilities, so Windows refuses every address but loopback. The harness proves this with a test connection before it starts, and stops if Windows allows it.
- **Watch:** once a second it reads Windows' TCP tables from outside the container. Any row off loopback is a fault.

Not proven:

- On a PC with no IPv6 route, the container's IPv6 block is not tried. `events.csv` says so.
- UDP to another address is stopped by the container but would not be seen, because Windows' tables do not list UDP destinations.
- A TCP connection shorter than a second can fall between two looks.

## Where it differs from a person's PC

- One person in three comes over IPv6. The broker, the relay and the status page stay on IPv4.
- The program is the same, checked against `SHA256SUMS`, but runs as you with `-console`, not as a Windows service.
- Nothing is lost or delayed on loopback, and the test broker answers at once. The program sees more connections in a day than it would.
- Not covered: a network check that gets an answer, a broker that answers with errors, a pause or a settings change with people connected, battery, and the data limit.

## Runs so far

Five full runs, mixed: four of 8 hours and one of 26. None had a restart or anything off loopback. The three at 10 people were steady. In both at 50 people the checker's verdict is CLIMBING, for the handles alone.

| Run | Build | People | Connections | Through the relay | Private memory | Handles | Threads |
|---|---|---|---|---|---|---|---|
| 8 to 9 Dec 2026 (#112) | an earlier one | 10 | 3,726 | 1,443 MB | 94 to 95 MB | 364 to 376 | 29 to 30 |
| 22 Dec 2026 (#278) | `1d962ee7` | 10 | 3,669 | 1,426 MB | 96 to 97 MB | 376 to 390 | 29 to 31 |
| 23 to 24 Dec 2026 (#10) | `84990f99` | 10 | 3,702, of them 1,248 over IPv6 | 1,433 MB | 93 to 94 MB | 396 to 396 | 31 to 31 |
| 24 Dec 2026 (#10) | `84990f99` | 50 | 16,679, of them 5,581 over IPv6 | 6,292 MB | 115 to 118 MB | 997 to 1,113 | 99 to 104 |
| 25 to 26 Dec 2026 (#10), 26 hours | `34186ec9` | 50 | 56,962, of them 19,046 over IPv6 | 22,205 MB | 114 to 116 MB | 770 to 917 | 35 to 83 |

Memory, handles and threads are the lowest reading of the second hour and of the last one. The run of 23 to 24 Dec is the first with people over IPv6. It and the long run went over midnight, and the two days' totals add up to the month's.

### Why the handles climb at 50 people

The long run's verdict: CLIMBING, for the handles alone. The lowest of an hour went from 770 to 917, about 104 a day, and the limit is 24. Private memory, working set, Go heap, goroutines and threads were steady.

The reason is a filling up for each thread, not a leak for each connection. In the long run the handles were counted by type once an hour, and each thread handle was followed to its thread five times.

- All 147 further handles belong to threads: 84 thread handles, 54 events, 6 timers and 3 wait packets.
- Go and Windows keep up to 3 thread handles, 4 events, 2 timers and 1 wait packet for a thread. Some come only when the thread first opens a socket or first asks for this PC's addresses, so it takes hours until each has them all.
- No handle pointed to an ended thread, and no thread had more than 3.
- With 80 threads the handles rose from 770 to 871 and stood there for the last two hours, while 4,425 more people connected. Three more threads brought 46 more handles.

A handle to an ended thread, or a fourth for one thread, would prove this wrong. Handles that rise while the threads stay level do not: that is the filling up.

Not proven: where the number of threads ends. It was 82 after 80 minutes and at most 85 in 26 hours. Each new one brings about 10 handles.

A first try of the long run ended after 3 hours, when every process of the test ended at once. The last reading was normal, Windows logged no crash, and the cause is not known.

Still to do (#10): the quiet, silent and flapping profiles.
