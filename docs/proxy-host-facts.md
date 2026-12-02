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

## Country lists (`GeoIP` and `GeoIPv6` in `snowflake.conf`)
Source: `snowflake\host\host.go` (`geoIP`, `reload`), `config.go`, and the pinned upstream libraries (`gitlab.torproject.org/tpo/anti-censorship/geoip` at v0.0.0-20210928150955-7ce4b3d98d01, `snowflake/v2` v2.15.4 `proxy/lib/snowflake.go`).
- The two keys name files **beside the conf** (a plain file name, no path); Midway writes only `GeoIP=geoip` and `GeoIPv6=geoip6`. The host uses the lists only when **both** are named; with one or none it logs "no GeoIP files set: countries show as ??" and carries on.
- A visitor's country is looked up when its connection ends and counted in upstream's `tor_snowflake_proxy_connections_total{country}`. With no lists (or lists that cannot be read) the country is `??` for everyone; proxying itself is not affected.
- The lists are read **when a run starts**, and are kept while the two names stay the same: a changed `geoip` file is not seen by a running proxy, and a settings reload does not read it again (`geoKey` is the two names). The service has to start again.
- Format (the library's own comment): `INTIPLOW,INTIPHIGH,CC` for IPv4 (whole numbers), `IPV6LOW,IPV6HIGH,CC` for IPv6, lines starting `#` skipped. The comment says blank lines are skipped too; the code indexes the first character of every line, so **a blank line makes the library panic**. Lookup is a binary search on the high end of each range, so the lines must be in order. The country is not checked (any text).
- A list that cannot be read or has a line that does not split into three fields makes the host log "the GeoIP files could not be read, countries show as ??" and carry on without lists. Midway checks every line before it writes a list (`GeoIpLists.Problem`) so neither can happen.
- The lists Tor ships are made from the IPFire Location database (CC BY-SA 4.0), about 10 MB (IPv4, about 400,000 lines) and 16 MB (IPv6, about 280,000 lines); `GeoIpLists` takes 0.4 s to check both.
