# Soaking the sharing program

Issue #10: run Puddle Jumper's sharing program (`sgc-snowflake.exe`, built from `snowflake\host`) for days with people connecting, sending and leaving, and see whether its memory, handles, threads or goroutines climb. The harness is `snowflake\host\soak` (Go), started by `snowflake\soak.ps1`. Everything it talks to is on this PC: a test broker, a test relay, a STUN server and the people are in the harness, on 127.0.0.1, and the whole run is shut in a Windows AppContainer with no network capability.

It covers the sharing program only. The window and the tray (`PuddleJumper.App`) are not soaked by it.

## Running it

Once, so that the pinned Go toolchain and module cache are in `.build\snowflake` and `snowflake\sgc-snowflake.exe` is built:

```
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1
```

Then, as yourself (not as administrator), one run per number of people. Two runs side by side are fine; each has its own ports.

```
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Out D:\soak\10 -People 10 -Hours 72
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Out D:\soak\50 -People 50 -Hours 72
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Out D:\soak\quiet -Profile quiet -Hours 72
```

| Option | Default | What it does |
|---|---|---|
| `-Out` | (needed) | A new or empty folder for the results. |
| `-People` | 10 | The program's `Capacity`; the harness keeps two more people than that trying, so someone is always waiting. |
| `-Hours` | 72 | How long. |
| `-Profile` | `mixed` | `mixed`: each cycle is busy for 9 twelfths, quiet for one, silent for one, and down and up by turns for one (below). `busy`, `quiet` (days with nobody), `silent` (a broker that takes every request and answers none) and `flapping` (the network goes and comes back all the time, a quarter of the cycle each way) hold one condition for the whole run. `quiet` and `silent` start with a twelfth of the cycle that is quiet, and `flapping` with one that is busy, so that the program has started first. |
| `-Cycle` | `60m` | One round of the mixed profile; also the checker's block. |
| `-Every` | `1m` | How often a row is written. |
| `-Exe` | `snowflake\sgc-snowflake.exe` | Another copy, for example one taken out of the installer. It must still match `snowflake\SHA256SUMS`. |

The run keeps Windows awake until it ends. To stop early and still get a clean ending, create an empty file named `stop` in the results folder; Ctrl+C does the same. `-Check <folder>` judges a run, finished or still going, and `-Forget <folder>` takes away the container's registration after a run that was killed (Task Manager, a power cut).

Exit codes, the same for the run and `-Check`: 0 nothing climbs, 1 something climbs, 2 too short to say, 3 the run is not valid (the program ended without being asked, a connection off loopback, too many readings missing, too few people).

### The mixed cycle

| Twelfths | Phase | What happens |
|---|---|---|
| 1-4, 6-7, 9-10, 12 | busy | People come every few seconds, stay 10 s to 5 minutes (60 s on average), send about 2 KB every 0.8 s and now and then 200 KB at once, and leave: 8 in 100 take the proxy's answer and never connect, 22 in 100 vanish without a word (their socket closes), the rest close politely. One in ten of those connected sends one message and then nothing, which the program ends after 30 s. |
| 5 | quiet | Everyone leaves politely; the broker answers every poll with "nobody". |
| 8 | silent | The broker takes every poll and every answer and never replies; the program gives up on each after 30 s. People already connected stay. |
| 11 | down, up, down, up (a quarter each) | Down: the broker and relay close their ports and cut every connection, STUN stops answering, and everyone connected vanishes. Up: the same ports come back. |

Each person's offer claims to come from a documentation address (198.51.100.x, RFC 5737) in its `c=` line, so the program's country lookup and the `client_ip` it gives the relay are used. No packet goes there: WebRTC takes addresses only from the candidates, which are 127.0.0.1.

## What it writes

| File | What is in it |
|---|---|
| `samples.csv` | One row every `-Every`: the process, the program's state and people connected, private bytes, working set, handles, threads (from Windows), goroutines, Go heap allocated, in use and from the system, garbage collections (from the program's own metrics page on 127.0.0.1; the program puts Go's own series there for a test run only, `TestRun=1`, which the soak is), the harness's counts of people who connected, left, vanished, were dropped by the program, never connected, got no answer, could not open, or got nothing back, the broker's polls, the relay's connections and bytes, the program's data folder size, and the people's refused packets. A number that could not be read is left empty, never 0, and `error` says why. |
| `events.csv` | Each phase change, each start and end of the program with its exit code, and the container's proof. |
| `connections.csv` | Each different kind of TCP connection, listening port and UDP socket the container's processes had, once, with whether it was loopback. |
| `network.json`, `inside.json` | The totals of the watch and of the run. |
| `check.txt` | The checker's report. |
| `soak.log` | The harness's own output. |
| `program\data` | The program's own `snowflake.log`, `crash.log`, `state.json`, `totals-since.json` and `status.key`, as a person's PC would have them. The recorder reads the key from there for each reading. |

The program is started again when it ends without being asked to, after the delays of the service's failure actions as Puddle Jumper sets them (`SnowflakeServiceCommands.FailureActions`): a minute, a minute again, then five minutes, with the count going back to 0 after a day without a failure. The service manager counts every end with a code other than 0 as a failure, code 3 (the designed recycle) included. An end with code 0 is not a failure to the service manager, which would leave the service stopped; the harness starts it again after a minute so that the run goes on. Any end other than code 3 makes the run not valid. While the program is down no numbers are read. Each start is judged on its own.

## How the checker decides

The question is whether anything climbs steadily after the first hour, when every number swings with the people connected and with Go's garbage collector. For each of private bytes, working set, Go heap, goroutines, handles and threads, and for each process the program ran as:

1. The first hour of the process is left out. For the process the run began with it is counted from the run's start (the harness starts the program before its first reading, which comes one `-Every` later); for one started again, from its first reading.
2. The rest is cut into whole cycles, counted from the run's start, so that every block has the same mix of busy, quiet, silent and down. A block counts with three readings or more.
3. A block's value is its floor, the lowest reading in it. People and garbage not yet collected lift a reading; what has leaked is still there at the lowest one.
4. The trend over the floors is the Theil-Sen slope (the median of the slopes between every two blocks), which one odd block cannot move.
5. A number climbs when all of these hold: the Mann-Kendall test finds the floors rising (z at least 2.33, about 1 chance in 100 if they were in random order); the slope is at least the number's limit a day; the slope over the later half of the blocks is at least half of that, so that a step that happened once and then stayed is not a climb; and the rise over the time measured is at least the number's smallest rise.

| Number | Limit a day | Smallest rise |
|---|---|---|
| Private bytes | 5 MB | 2 MB |
| Working set | 20 MB | 5 MB |
| Go heap | 2 MB | 1 MB |
| Goroutines | 24 | 6 |
| Handles | 24 | 8 |
| Threads | 6 | 3 |

Six blocks are needed, so a verdict takes seven hours with the shipped settings: hours 1 to 7 of the run are the six blocks, and the last reading is taken at the end. Anything shorter is "too short to say", never "steady". A process started again during the run is judged from the first whole cycle that begins an hour or more after its first reading, so it needs seven to eight hours of its own for a verdict; a 72-hour run without a restart has 71 blocks. The limits are a leak of one handle or goroutine an hour, and about 15 MB of memory over three days. `-Settle` and the run's `-Cycle` shorten everything for a trial of the harness (below). A trial is never a verdict: when less than the first hour is left out, or less than six hours are judged, the report shows what each row would say, then calls it a trial, and the exit code is 2 whatever the rows say.

The method's own tests are `soak_test.go`: steady swinging numbers over 72 hours (71 blocks), a leak of 1.1 handles an hour under the swing (found), half the limit (let through), a one-time step (not a climb), a staircase (a climb), too short (6.9 hours), seven hours (a verdict), and a process started again (its first hour left out from its first reading).

## Nothing reaches the internet

How each address is set:

- The broker, relay and STUN server listen on 127.0.0.1 only (`internal\testnet`); the people's sockets are on 127.0.0.1, offer only 127.0.0.1, and drop any packet to or from another address, counting it (`clientPacketsRefused` and `clientPacketsIgnored` in `inside.json`).
- The program reads its endpoints from `snowflake.conf`. It accepts the test keys only with `TestRun=1`, and only on 127.0.0.1 (`config.go`); the harness checks the same before writing them. The NAT probe is 127.0.0.1:9, where nothing listens. The program's metrics page is on 127.0.0.1 (`metrics.go`).
- The broker never names a relay, so the program uses the one in its settings.

The checks:

- **The container.** The harness starts itself, and so the program, in a Windows AppContainer with no capabilities. Windows' own filters then refuse that container every address but loopback, for TCP and UDP, whatever the program asks for. Before anything runs, the harness checks its token (an AppContainer, 0 capabilities) and that Windows refuses it a TCP connection to 192.0.2.1 with WSAEACCES (refused on this PC, nothing sent); if not, it stops. It then tries TCP to 2001:db8::1 and goes on only when Windows refuses that with WSAEACCES too, or when the connection fails with WSAENETUNREACH or WSAEHOSTUNREACH and Windows has no route to that address (`GetBestRoute2`): then nothing could be sent to it, but the container's IPv6 filter was not tried, and the proof in `events.csv` and `inside.json` says so. On a PC with no global IPv6 route, such as the one the trials below ran on, it is the second. Both are documentation addresses, nobody's.
- **The watch.** Once a second, from outside the container, the harness reads Windows' TCP tables for every process in it and counts any connection or listening port that is not on loopback. `check.txt` and `network.json` say how many rows were seen and how many were not loopback; any is a fault.

What these do not prove: Windows drops a refused UDP datagram without telling the sender, and the tables have no UDP destinations, so UDP to another address is stopped by the container but not observed. Seeing it would need a packet capture or kernel tracing, which need an administrator. A TCP connection shorter than a second can fall between two looks; the container still stops it. The program also binds UDP sockets on the PC's own addresses (WebRTC gathers every interface); the watch lists them as "one of this PC's" without the address.

## How close it is to a person's PC

- **The same bytes.** The harness refuses a program that does not match `snowflake\SHA256SUMS`, and checks the copy it runs.
- **Not the same start.** A person's PC runs it as a Windows service under the LocalService account; the soak runs it with `-console` as you, inside the container. The proxy, the host's controller, the metrics page, the log, the totals and the recycle are the same code; only `service_windows.go`'s control loop is not used, and console mode reads stdin for its commands.
- **Not the same network.** On loopback nothing is lost or delayed. The broker answers at once and asks for a poll every second, where the real one is slower: the program sees more polls and connections in a day than it would.
- **Not covered:** the NAT probe answering (it is a closed port, so the type stays "unknown" and the daily retest fails each time), a broker answering with errors (which the program counts and recycles at 200, `host.go`), a pause or a change of settings while people are connected, battery, the data cap, and the window and the tray.

## Runs so far

One soak so far, of 8 hours at 10 people (below); the runs of days at 10 and 50 people, and the quiet, silent and flapping ones, are still to do. The first runs, of 20 minutes, were trials of the harness on 4 Dec 2026, on the program `943a34ad...` (the pinned build), with a cycle of 2m30s and a reading every 15 s so that each phase came round eight times. On those settings the checker can only give a trial's reading (`-Settle 2m30s`): the floors of seven blocks of 2m30s, not hours. The floors below are from the checker as it is now. (The 10- and 50-person mixed runs' `inside.json` was written by an earlier build of the harness, which wrote `ran` as a number, so checking them again also reports that file as unreadable.)

| Run | People at once while busy (median, most) | Connections | Private MB, floors of the 7 blocks, first and last | Handles, same | Goroutines, same | Threads, same | Off loopback | Program ended by itself |
|---|---|---|---|---|---|---|---|---|
| 10 people, mixed | 9, 10 | 319 | 113.5, 115.2 | 407, 422 (z 1.37) | 74, 43 | 31, 34 | 0 of 22,450 TCP rows | no |
| 50 people, mixed | 21, 42 | 820 | 132.3, 132.3 | 721, 1,034 (z 2.10) | 133, 127 | 39, 91 (z 2.58: "climbs" on trial settings) | 0 of 45,867 | no |
| 50 people, busy | 47, 50 | 897 | 176.2, 174.3 | 1,216, 1,173 | 1,944, 1,877 | 31, 32 | 0 of 114,246 | no |

What they show: the harness runs the pinned program in the container, the program served 300 to 900 connections in 20 minutes without a crash, a recycle or a reading lost, and stopped cleanly when asked; Windows' tables never showed a TCP connection or listening port off loopback, and the people's sockets never had a packet to refuse. At 50 people the mixed cycle of 2m30s never filled up (a median of 21): the program takes at most one new person a second (the test broker asks for a poll every second, the library's shortest interval), and each quiet or down twelfth empties it. With the shipped cycle of an hour each busy stretch lasts 5 to 20 minutes, and the busy 50-person run had a median of 47 at once and at most 50.

What they do not show: anything about days. The thread floor of the 50-person mixed run rose from 39 to 91 in the 17.5 minutes judged, which the checker's rule calls a climb, and its handle floor rose from 721 to 1,034 at the same time (Go keeps every thread it starts, each with a few handles); the 10-person run's floors rose less, and the 50-person busy run's did not rise. Threads that Go starts while the program fills up for the first time and then keeps would look the same; it is a lead for the long runs, not a finding.

### 8 hours at 10 people, mixed (8 to 9 Dec 2026, issue #112)

The program `18817669...` (the module updates of #112), with the shipped cycle of an hour and a reading a minute: 480 readings over 7 h 59 min, judged on the floors of seven blocks of an hour after the first hour (`soak.ps1 -Check`: steady, nothing climbs).

| People at once while busy (median, most) | Connections | Private MB, floors first and last | Handles, same | Goroutines, same | Threads, same | Off loopback | Program ended by itself |
|---|---|---|---|---|---|---|---|
| 10, 10 | 3,726 opened, 1,443 MB through the relay | 94.0, 95.3 | 364, 376 (z 2.21, steady) | 13, 13 | 29, 30 | 0 of 581,000 TCP rows | no (1 start, 0 recycles) |

Of the 3,726 connections, 2,527 left, 952 vanished, 239 were ended by the program, 346 never connected on purpose and 581 had no answer; none failed to open and none got nothing back. The goroutine floor was 13 in every hour judged, and the handle and thread floors rose by 12 and 1 over the 7 hours, where the 20-minute trials left that question open.
