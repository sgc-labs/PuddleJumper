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
- A new proxy run starts **no sooner than** 3 minutes after the last one stopped (`restartGap`, `host.go:54, 398, 513`), then runs the network check, so 3 minutes is the least a person waits, not the most. That is why the app says "at least 3 minutes" after a change of how many people at once, and "it can take a few minutes" after Continue.
- **Pause** stops the run (`host.go:499, 616-630`), so anyone connected is dropped, and **Continue** starts a new run only after the gap above. A pause is kept only in memory (`host.go:437-439`): when the process starts again (Windows restarts, or the service is restarted) the proxy runs. Not tested on a real restart of Windows.

## Numbers
- `KB` means 1000 bytes (a cap of N GB is N times 1,000,000 KB). `midway_snowflake_day_*` is today in local time; `month_*` is the **cap period**, which starts at local midnight on `CapDay` whether or not a cap is set.
- `day_connections` and `month_connections` count client connections that have **ended**, not people, and not connections still open. `midway_snowflake_clients` is the open data channels now.
- `broker_ok` and `bridge_ok` are 1, 0, or -1 before the first check. `broker_ok = 0` is set by any log line starting "Error polling broker", which includes the broker answering with an HTTP error: it does not prove the Tor Project was unreachable.
- `midway_snowflake_day_kb` and `month_kb` are everything the proxy relayed in each 10-second report of the library, **connections still open included**; the connection counts above are only connections that have ended. So "N connections finished, X traffic" must not be read as the traffic of those N: the app says them as two sentences.
- **NAT type** is `unknown` until tested (and again if a test fails with none before it), then, in the proxy library v2.15.4 the host runs, one of **`open`, `moderate` or `strict`** (`proxy/lib/snowflake.go:1001, 1017, 1021`, sent in `EventOnCurrentNATTypeDetermined`, line 908; the host passes the text through unchanged: `host.go:165`, `status.go:105`). The library's older names `unrestricted` (now open) and `restricted` (now moderate or strict) are marked deprecated in `common/nat/nat.go:33-39` and `snowflake.go:74-80` and are not set by this version; the C# reads all five so an older or newer host cannot hide the answer (`SnowflakeReading.Reach`). The test is repeated every 24 hours (`host.go:587`); a repeat that fails keeps the last answer.
  - What it means for who can be sent to the proxy, from the broker source in the same module (`broker/ipc.go` `matchSnowflake`, `broker/broker.go` `GetPool`; the live broker's own version was not checked): an `open` proxy can be given any visitor; a `moderate` one only visitors whose own network is moderate or open; a `strict` one only visitors on an open network. The app therefore says "suits every kind of visitor" for `open` and "suits fewer kinds of visitor" for `moderate` and `strict`; it does not say "works with everyone" (an open network can serve any visitor; it does not mean every visitor is sent).
  - Captured pages from the real host's own page code, one for each of the three, are in `tests\Midway.Core.Tests\TestData\host-metrics-nat-*.txt` (made by sending the library's own `EventOnCurrentNATTypeDetermined` through the host's real run listener and metrics page, in a throwaway Go test that is not kept; not from a live run on the network, which was not done). `HostGoldenPageTests` reads them.

## Logs (`KeepLogs` in `snowflake.conf`, #202)

- `KeepLogs=0` sends the host's log (`data\snowflake.log`) and crash log (`data\crash.log`) nowhere; `KeepLogs=1`, or no key, keeps them. Midway writes the key only when logs are off. The totals (`data\state.json`) are written either way.
- Unlike `MetricsPort`, it is **read again on a reload** (`sc control <service> paramchange`): the log file is closed at once (so it can be deleted while the host runs) and crash output goes back to standard error only (`debug.SetCrashOutput(nil)`), both before the status page shows the new file's hash. Switched on again, the log adds to the file that is there and crash output is opened again (and scrubbed, as at a start). A host started with it off does not make or scrub either file.
- The log lines the host reads for the broker and the bridge (`logcap.go`, `sniff`) are read before anything is written, so the status page does not change with the switch.

## Country lists (`GeoIP` and `GeoIPv6` in `snowflake.conf`)
Source: `snowflake\host\host.go` (`geoIP`, `reload`), `config.go`, and the pinned upstream libraries (`gitlab.torproject.org/tpo/anti-censorship/geoip` at v0.0.0-20210928150955-7ce4b3d98d01, `snowflake/v2` v2.15.4 `proxy/lib/snowflake.go`).
- The two keys name files **beside the conf** (a plain file name, no path); Midway writes only `GeoIP=geoip` and `GeoIPv6=geoip6`. The host uses the lists only when **both** are named; with one or none it logs "no GeoIP files set: countries show as ??" and carries on.
- A visitor's country is looked up when its connection ends and counted in upstream's `tor_snowflake_proxy_connections_total{country}`. With no lists (or lists that cannot be read) the country is `??` for everyone; proxying itself is not affected.
- **What the page says about countries (#184).** `tor_snowflake_proxy_connections_total{country="XX"}` has one line per country that has had a connection end, the label being the list's own two letters in capitals (`??` for not known; the lines in the shipped lists use letters that are not countries too, such as `AP` and `EU`). It counts connections that have ended, not people. It is the proxy library's counter in the host's own registry, made once when the host process starts (`host.go:258`, `sf.NewMetrics()`; a new run after Pause and Continue only wraps it again, `host.go:573`) and kept only in memory: it survives Pause and Continue but starts from zero when the service process starts again, and is **not** the month's total (the month's numbers are the ledger's, which has no country). So the window says "since the proxy last started up". Before any connection has ended the page has no such line. The `country` label is checked in `metrics_test.go` (`{country="??"} 1`); a page with countries from a live run on the network was not captured, but `tests\Midway.Core.Tests\TestData\host-metrics-countries.txt` is the page the host's own page code writes after the library's `EventOnProxyConnectionOver{Country}` was fed through the host's real registry and handler (throwaway Go test, not kept; 88 connections over six codes, the numbers are the ones fed in). `HostGoldenPageTests` reads it, checks every number, and checks that the label set (`country` only) is the one this file names.
- The lists are read **when a run starts**, and are kept while the two names stay the same: a changed `geoip` file is not seen by a running proxy, and a settings reload does not read it again (`geoKey` is the two names). The service has to start again.
- Format (the library's own comment): `INTIPLOW,INTIPHIGH,CC` for IPv4 (whole numbers), `IPV6LOW,IPV6HIGH,CC` for IPv6, lines starting `#` skipped. The comment says blank lines are skipped too; the code indexes the first character of every line, so **a blank line makes the library panic**. Lookup is a binary search on the high end of each range, so the lines must be in order. The country is not checked (any text).
- A list that cannot be read or has a line that does not split into three fields makes the host log "the GeoIP files could not be read, countries show as ??" and carry on without lists. Midway checks every line before it writes a list (`GeoIpLists.Problem`) so neither can happen.
- The lists Tor ships are made from the IPFire Location database (CC BY-SA 4.0), about 10 MB (IPv4, about 400,000 lines) and 16 MB (IPv6, about 280,000 lines); `GeoIpLists` takes 0.4 s to check both.
