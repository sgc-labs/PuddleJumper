# Snowflake proxy host: facts the app relies on

Source: `snowflake\host\*.go` (host.go, status.go, metrics.go, state.go, logcap.go, power.go, service_windows.go), as two strict reviews read it on 2 Dec 2026. If the host changes, change this file in the same commit; `tests\Midway.Core.Tests\SnowflakeMetricsTests.cs` holds the C# side.

## Where and how
- The Windows service is `MidwaySnowflake`. Its status page is Prometheus text on `127.0.0.1:<MetricsPort>` (1024 to 65535), at `/metrics`, for GET and HEAD, and only to a request whose Host is `127.0.0.1:<port>` or `localhost:<port>`.
- `MetricsPort` is read from `snowflake.conf` **at start only**; a changed file is not seen until the service restarts. The conf is `key=value`, one per line, a key at the start of its line, no duplicates.
- The person's account may start, stop, pause and continue the service; it may not configure it.

## States (`midway_snowflake_state{state}`)
| state | meaning |
|---|---|
| starting | a run is starting (also during the restart gap and the NAT test) |
| running | polling the broker and helping whoever is sent |
| paused_user | paused through the service manager by the person |
| paused_battery | on battery; continues by itself about 60 s after mains returns |
| paused_cap | the data cap for the period is used; continues when the next period starts, or when the cap is raised |
| off | `Enabled=0` in the conf; also shown for an instant at shutdown |
| error | the run died; the host retries by itself after 5 minutes (`errorRetry`) inside the same process |

## Timings
- `errorRetry` 5 minutes. `restartGap` 180 seconds between a stopped run and the next. A bridge check that fails backs off 5 minutes, doubling, to at most 24 hours; `midway_snowflake_bridge_retry_at_seconds` is the host's estimate and may already be past.
- Windows restarts the process only when it exits with code 3 (the recycle after 200 HTTP errors), not after `error`.
- A new proxy run can take up to about 3 minutes to show as running (restart gap, then the NAT test).

## Numbers
- `KB` means 1000 bytes (a cap of N GB is N times 1,000,000 KB). `midway_snowflake_day_*` is today in local time; `month_*` is the **cap period**, which starts at local midnight on `CapDay` whether or not a cap is set.
- `day_connections` and `month_connections` count client connections that have **ended**, not people, and not connections still open. `midway_snowflake_clients` is the open data channels now.
- `broker_ok` and `bridge_ok` are 1, 0, or -1 before the first check. `broker_ok = 0` is set by any log line starting "Error polling broker", which includes the broker answering with an HTTP error: it does not prove the Tor Project was unreachable.
- NAT type is `unknown` until tested, then `restricted` or `unrestricted`.
