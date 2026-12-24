# The Snowflake host

`snowflake\host` builds `sgc-snowflake.exe`, a Windows service that runs a Tor Snowflake proxy. The proxy itself is the Tor Project's `proxy/lib` package, v2.15.5 (commit `2a60d8d2`), used as a module dependency and not changed. Nothing from it is copied into this repository. `go.mod` and `go.sum` pin it. The host replaces only upstream's `proxy/main.go`: it starts and stops the library, reads the settings, counts traffic, keeps a log and serves a status page. `UPSTREAM.txt` lists which upstream flags map to what.

The main package is 18,861 lines of Go: 6,443 of program and 12,418 of tests (every line of the `.go` files directly in `snowflake/host`, blank lines and comments included; `internal` and `soak` not counted). The Tor Project did not make this program. It is Windows-only; a few `_other.go` files stub the Windows calls so the portable parts build and test elsewhere.

## Where to start reading

1. `main.go`: flags, service or console mode, exit codes.
2. `host.go`: `Host.Run`, `reconcile`, `startRun`, `stopRun`. Almost everything else is called from here.
3. `config.go`: the settings file.
4. `state.go`: the traffic totals and the data cap.

The rest can wait until a question sends you there.

## Files

| File | What it owns |
|---|---|
| `main.go` | Command line (`-config`, `-console`), starts the host, wraps it as a service or a console program. |
| `host.go` | The controller: one goroutine that decides when the proxy runs. |
| `proxyrun.go` | One run of the proxy: starting and stopping it, what it reports, and its limits. |
| `commands.go` | Stop, continue and reload, and the saved choice at a start. |
| `pauses.go` | Battery, metered connection, data cap, and totals that cannot be saved. |
| `statuspage.go` | Serves the status page, and tries again when its port is taken. |
| `service_windows.go` | Maps service manager commands (stop, pause, continue, parameter change) to `Host.Control`, and answers a pause or continue once the host has saved it (`Host.Ask`). |
| `choice.go` | The person's stop, kept through a restart: the file `data\stopped`. After a settings reset it holds sharing until the settings are saved. |
| `config.go` | Parses `snowflake.conf` and checks every value. |
| `state.go` | `Ledger`: totals in and out, the day and month periods, the data cap. |
| `statefile.go` | Reads and writes `state.json`, and puts a damaged one aside. |
| `since.go` | When the totals began, `totals-since.json`. |
| `past.go` | Up to 24 finished months, `past-months.json`. |
| `days.go` | The last 30 days, `past-days.json`. |
| `clockback.go` | Takes the month and the day back when the clock was ahead and has been put right. |
| `leftover.go` | Clears the passing files that a write cut short left in `data`. |
| `status.go` | `Status`: what the host knows now (state, NAT type, clients, errors). |
| `metrics.go` | What the status page says: its own HTTP server and Prometheus registry. |
| `brokername.go`, `brokername_windows.go` | While the broker cannot be reached: whether its name leads nowhere on this PC. |
| `summary.go`, `summary_windows.go` | The day's and the month's numbers, and whether the servers answered, for every account on the PC, written to the registry once an hour. |
| `waiting.go` | Which of two things sharing waits for, a settings reset or lost totals, for every account on the PC, in a second registry value. |
| `network.go` | A network that was away and is back: asks for a fresh run when a check of the current one has not worked. |
| `statuskey.go` | The status page's key: made at each start, saved to `data\status.key`, checked on each request. |
| `bridgecount.go` | Counts bytes on the connection to the Tor bridge, which the library does not report. |
| `ratelimit.go` | The speed limit, on the connection to the Tor bridge. |
| `logcap.go` | The log: scrubbing and two files of at most 1 MB. |
| `crashlog.go`, `crashacl_*.go` | Copies Go's crash output to a file and locks the file's access list. |
| `power*.go`, `metered*.go` | Pause on battery, pause on a metered connection. |
| `geolist.go` | Country lookup from the two GeoIP files, so a run does not load Tor's `geoip` package. |
| `verify_test.go` | Measures what the unchanged library does across runs. Runs only when asked. |
| `internal\testnet` | A fake broker, relay, STUN server and WebRTC client on 127.0.0.1 or `[::1]`. Not in the exe. |
| `soak\` | Long-run driver. Docs in `docs\dev\soak.md`. Not in the exe. |
| `testdata\` | Sample settings files for the tests. |

## A run's life

`Host.Run` is the only goroutine that decides anything. It waits on three things: a command (`Control`), an event from the running proxy, and a ten-second tick. After each one it calls `reconcile`.

`reconcile` asks `desired`: the proxy should run when `Enabled` is on and nothing has paused it. Six things can pause it: the person (Stop sharing, which is the service manager's pause, kept through a restart by `choice.go`, and after a settings reset not ended by a Continue until the settings are saved), totals that were lost while a data cap is set (kept the same way, until a person starts sharing), the battery, a metered connection, the data cap, and totals that could not be saved for five minutes while a data cap is set. If a run exists and is no longer wanted, `stopRun` stops it. If none exists and one is wanted, and the restart gap is over, `startRun` builds a fresh `SnowflakeProxy` and calls its `Start` in a goroutine. When `Start` returns, the controller gets an event.

`stopRun` waits until the library has finished its first NAT check, because its `Stop` closes a channel that `Start` creates late. A pause that is over by then stops nothing. Then it stops counting for that run and calls `Stop`.

**The restart gap.** After the host stops a run, it waits 180 seconds before it starts the next one (`restartGap`, `host.go`). The 180 seconds are counted from the moment the stopped run's `Start` returns, and only inside one running program. A new process has no gap. The number is our own safety margin: the library keeps some state in package variables, and a client session that was being set up when a run stopped can finish after the next run has started. `verify_test.go` (`TestVerifyTokenAcrossRuns`) measures the 20-second part of that. The rest of the 180 seconds comes from adding up the library's own timeouts and leaving room.

**A run that dies on its own** puts the state at `error` and is retried after five minutes (`errorRetry`).

**Recycling.** In four cases the host exits with code 3, so the service manager starts a clean process. The first is after 50 runs (`maxRunsPerProcess`). The second is after 200 HTTP error answers from the broker or the NAT probe (`maxHTTPErrors`). The third is when a stopped run has not returned after five minutes (`stuckStop`). The fourth is when a run's first NAT check has not ended after ten minutes (`stuckStart`). A recycle waits while the person has stopped sharing: nothing runs meanwhile, and a stop that could not be saved yet is not lost to a new process. It waits in the same way, once nothing runs, while the totals cannot be saved and a data cap is set.

**Capacity.** A lower `Capacity` restarts the run at once. A higher one, or none, waits for the first moment nobody is connected (`checkLimit`, `reload`). Either way the stop starts the gap.

**Stopping.** `shutdown` waits up to ten seconds for the run to return and saves the totals first.

## Settings and status

`snowflake.conf` sits beside the exe. It is `Key=Value`, at most 4096 bytes, printable ASCII. Unknown keys, repeated keys and out-of-range values are refused, and `MetricsPort` is required (`config.go`, `ParseConfig`). The host reads it at start and when the service manager sends a parameter change (`reload` in `host.go`). A bad file on reload is refused and the old settings stay. `MetricsPort`, `TestRun` and the test endpoints change only at the next start. The host never writes the file; `Config.Format` exists for the tests.

The status page is Prometheus text on `127.0.0.1:<MetricsPort>`, at `/metrics` (`metrics.go`, `listenMetrics`). It accepts a request only when its `Host` header is `127.0.0.1:<port>` or `localhost:<port>` and it carries the key in `data\status.key` as `Authorization: Bearer <key>` (`statuskey.go`). The key is new at each start. If another program holds the port, or the key cannot be saved, the host runs without the page and starts it once both are in place (`serveStatus`). A page that stops by itself is served again. `docs\proxy-host-facts.md` lists the states and series.

The host writes two registry values for the other accounts on the PC (`summary.go`, `waiting.go`). Everything else it writes goes to a `data` folder beside the settings file:

- `state.json`: totals in KB, saved every minute and at stop (`Ledger.Save`, written through a temporary file and a rename).
- `totals-since.json`, `past-months.json`, `past-days.json`: when the totals began, the finished months and the last 30 days.
- `snowflake.log`, `snowflake.log.1`: the log. `KeepLogs=0` creates no file.
- `crash.log`, `crash.log.1`: crash output: `crash.log` is moved aside as `crash.log.1` past 256 KB, and scrubbing keeps the last 1 MB of each, so about 1.3 MB at most together.
- `status.key`: the status page's key, written at each start (`saveStatusKey`, through a temporary file and a rename).

If `state.json` exists but cannot be read, `NewHost` returns an error and the service exits, so Windows restarts it. Starting with empty totals would reset the data cap (`state.go`, `loadLedgerPatiently`, `errStateUnread`). If it can be read but not used, the totals start at zero, and with a data cap set sharing waits for a person (`pauseForLost` in `host.go`).

## What it does not do

- It does not talk to any broker, relay, STUN server or NAT probe except Tor's defaults. With `TestRun=1` the four can be changed, and then each must be on 127.0.0.1, or for STUN also on `[::1]` (`config.go`; `startRun` in `host.go`).
- It does not listen on anything but `127.0.0.1` (`metrics.go`, `tcp4`). It never calls upstream's own metrics server.
- It does not write visitor addresses to the log. Output from the standard `log` package and from the library goes through Tor's `safelog` scrubber. A second pass then drops candidate lines and indented SDP text (`NewHost` in `host.go`, `logcap.go`). Output from the `pion` WebRTC library is captured and scrubbed the same way (`main.go`, `capturePionLog`). The status page has no addresses: connections are counted by country (`status.go`, `metrics.go`).
- One gap: the newest crash in `crash.log` is written raw, as Go prints it, and scrubbed at the next start (`crashlog.go`). The file is readable only by Administrators, SYSTEM and the service (`crashacl_windows.go`).
- It does not start on a `state.json` it cannot read, as above.

## Things that look odd

- **Traffic counting.** The library reports only the WebRTC side, in whole KB rounded down. `bridgecount.go` wraps `websocket.DefaultDialer` once, before any run, to count the bridge side. The library's own reachability check uses the same dialer, and the code tells it apart because its address has no `client_ip`. If the library stops doing that, the check is counted as traffic.
- **Log sniffing.** `logSink.sniff` (`logcap.go`) learns the broker and bridge state from the start of the library's log messages. A library update can change those messages without a compile error. `UPSTREAM.txt` says to check them on every update.
- **Recycle logic** is in two places: `tick` and `reconcile` both call `recycleIfDue`.
- **`hostVersion`** (`host.go`) is a plain string, unrelated to the app's version. It shows as `sgc_snowflake_info{version}`.
- **Comments** in `host.go`, `state.go` and a few other files are long and carry history. Where the comment and the code disagree, trust the code.

## Build and test

From the repository root:

```
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1
```

This builds with the pinned Go toolchain (1.27.5). It checks the exe's hash against `snowflake\SHA256SUMS`. Then it runs `go vet ./...`, `go test -count=1 ./...` and Go's vulnerability scanner (govulncheck v1.11.0, which looks up vuln.go.dev) in `snowflake\host`. `-NoTest` skips the vet, the tests and the vulnerability scan. `snowflake\SOURCES.sha256` holds a hash of the sources `host` and `verinfo`. A unit test (`SnowflakeSourcesPinTests`) fails when they change without a rebuild.

With Go installed you can also run the tests directly:

```
cd snowflake\host
go test -count=1 ./...
```

The measurements in `verify_test.go` run only when `CHAPPAAI_SNOWFLAKE_VERIFY=1` is set, and take minutes. The soak run is described in `docs\dev\soak.md`.

## Taking an update

An update to the library, another module or Go changes the program's bytes. So it always needs a new pin, and then a new soak. An automatic pull request can do neither, and its check always fails. Take several together, by hand:

1. In `snowflake\host`, with the pinned Go: `go get <module>@<version>`, then `go mod tidy`. Keep `github.com/pion/webrtc` and `github.com/pion/ice` at versions the proxy library compiles with.
2. For the proxy library, compare `proxy/` in the two versions. Check every point under "Library behaviour the host depends on" in `UPSTREAM.txt` again. Put the new tag, commit and date there, and the commit in `host.go`.
3. For Go, change the version and the zip's hash in `build.ps1`, and the `go` line of both `go.mod` files.
4. Raise `hostVersion`.
5. Run `snowflake\build.ps1 -Update`. It builds twice, tests, scans for known security holes and writes the new pins. Then make the list in `THIRD-PARTY-NOTICES.md` again, as that file says.
6. Run the measurements in `verify_test.go`, and the soak.

A security update to a module in the program is taken the same way, at once.
