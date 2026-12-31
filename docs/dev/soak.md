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
- **Judge a finished run:** `-Check <folder>`. A run still going, or cut off, is always "not valid".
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

A verdict needs six blocks and six hours after the first hour, so seven hours with the default settings. `-Check` with a `-Settle` under an hour is a trial of the harness, never a verdict.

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

## Handles that climb at 50 people

At 50 people the checker says CLIMBING, for the handles alone. That is a filling up for each thread, not a leak for each connection: in two runs of 26 hours (#10) every further handle belonged to a live thread.

- Go and Windows keep up to 3 thread handles, 4 events, 2 timers and 1 wait packet for a thread. Some come only when the thread first opens a socket or first asks for this PC's addresses, so it takes hours until each has them all. A new thread brings about 10.
- A handle to an ended thread, or a fourth thread handle for one thread, would be a leak. Handles that rise while the threads stay level are not.
- Not proven: where the number of threads ends. In two runs of 26 hours it was at most 85 and 99. The second went from 79 to 98 in one step after three hours, then rose by one more.

At 10 people nothing climbs. Still to do (#10): the quiet, silent and flapping profiles.
