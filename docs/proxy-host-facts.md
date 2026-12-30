# Snowflake proxy host: facts the app relies on

What the app may count on from the sharing program, each with its source. Why it is done this way is in [the design notes](snowflake-host-design-notes.md). Unless a line says otherwise, the source is in `snowflake\host` and the proxy library is `snowflake/v2` v2.15.5, `proxy/lib/snowflake.go`. If the host changes, change this file in the same commit. `SnowflakeMetricsTests` holds the C# side, and `PjQuotedSentencesTests` fails when a sentence quoted here is not what the app says.

## Where and how
- The Windows service is `SgcSnowflake`. Its status page is Prometheus text on `127.0.0.1:<MetricsPort>` (1024 to 65535), at `/metrics`, for GET and HEAD. It answers only a request whose Host is `127.0.0.1:<port>` or `localhost:<port>` and that carries the page's key as `Authorization: Bearer <key>`. The key is compared in constant time, and two such headers are refused. Any other request gets 403 and the one word `forbidden`, whichever check failed (`metrics.go`, `statuskey.go`).
- The key is 32 random bytes, made new each time the program starts, and written as 64 lower-case hex characters to `data\status.key`. Administrators, SYSTEM and the service can read that file, and the one account that may see sharing's numbers. The key is never in an address or a log. Until the file is written the page is off, and the host tries again every 5 seconds.
- The app reads the key for each fetch, through handles that follow no link, and sends it only after Windows says that the service's own process holds the connection (`SnowflakeProxy.FetchAsync`, `ReadStatusKey`). Without a valid key it sends no header, gets no reading, and says that sharing's status cannot be read, as when the page does not answer.
- When another program has the port, or the key cannot be written, the host shares without the page and keeps trying (`status_port_test.go`). The app then offers Stop sharing. When Windows says the service is paused, the app says so.
- Everyone signed in at the PC (the Interactive group) may start, pause and continue the service and ask its state. They may not stop it, configure it or delete it (`ServiceSddl`, #278). Start sharing and Stop sharing use only those rights.

## The settings file
- `snowflake.conf` is `key=value`, one a line, with no duplicates. Every value has a pattern and a range, and a key the host does not know is refused (`config.go`). A program that refuses the file at its start does not start; one that is running keeps its settings and logs it. So the app checks the file with its own reader of the same rules first (`SnowflakeConf.TryParse`). It writes `PauseOnMetered` and `RateMbit` only for a program known to read them. `CapSpread` is written without that check: an older program refuses the file and keeps its settings, the helper sees that they were not taken, and puts the old file back.
- **`MetricsPort` and the keys for tests (`TestRun`, `Broker`, `Relay`, `Stun`, `NatProbe`) are read at the start only.** The rest is read again on a reload (`sc control <service> paramchange`).

| Key | What it does |
|---|---|
| `Capacity` | people at once. 0 is no limit |
| `CapGB`, `CapDay` | the data limit of a month, and the day the month starts. 0 is no limit |
| `CapSpread=1` | also holds each local day to a thirtieth of the limit, rounded down (`state.go`, `DailyShareKB`). Off unless given. It counts what the day has carried already |
| `RateMbit` | the speed limit in Mbit/s (1,000,000 bits), 1 to 10000. 0, or no line, is no limit (`ratelimit.go`, #94) |
| `PauseOnBattery=1` | pauses while the PC runs on battery (`power.go`) |
| `PauseOnMetered=1` | pauses while Windows calls the connection metered (`metered.go`, #23) |
| `KeepLogs=0` | writes no log and no crash log. The totals are written either way |
| `GeoIP`, `GeoIPv6` | the names of the two country lists, beside the settings file. They are used only when both are named |
| `Enabled=0` | no sharing |

## States (`sgc_snowflake_state{state}`)
| State | Meaning |
|---|---|
| `starting` | a run is starting, or the gap between two runs or the first network check is on |
| `running` | asking the broker, and helping whoever is sent |
| `paused_user` | stopped by the person; kept through a restart |
| `paused_battery` | on battery; goes on by itself about 60 s after mains power returns |
| `paused_metered` | `PauseOnMetered=1` on a metered connection; goes on by itself 60 to 70 s after it is unmetered |
| `paused_cap` | the month's limit or the day's share is used; goes on at the next period or day, or when the limit is raised |
| `paused_totals` | the totals were lost with a limit set; goes on only when a person starts sharing |
| `paused_unsaved` | a limit is set and the totals could not be saved for 5 minutes; goes on by itself after a save that works |
| `off` | `Enabled=0`; also for an instant at the end |
| `error` | the run died; the host tries again after 5 minutes, in the same process |

The app tells the month's limit from the day's share by the totals on the same page. When neither is reached there (a new day or month has just begun), it says both: "Sharing continues at midnight, or when the next month starts." Just after a change in Settings the page can hold the old state and the new limit, so the wrong one can be named until the next reading.

## Timings
- A new run starts **no sooner than** 3 minutes after the last one stopped (`restartGap`), and then does its network check. So 3 minutes is the least a person waits. That is why the app says "Sharing can stop for at least 3 minutes." before it saves a lower number of people at once. A higher number, or none, asks nothing: it waits until nobody is connected. For Start sharing the app says "It can take a few minutes to start." (`SnowflakeSettingsForm.Warning`, `SwitchNotes.StartHelp`).
- A check of the Snowflake server that fails is tried again after 5 minutes, doubling to at most 24 hours. `sgc_snowflake_bridge_retry_at_seconds` is the host's estimate and may already be past.
- The program ends with code 3 to be started anew by Windows: after 200 HTTP errors or 50 runs, when a run cannot be stopped, or when a run never gets past its first network check. Windows does not start it again after `error`.
- It does not start (code 1) when `data\state.json` is there but cannot be opened or read after 10 tries about half a second apart (`loadLedgerPatiently`). So totals it cannot read are never replaced by zero.

## Stop and Start
- **Stop sharing is the service manager's pause.** It ends the run, so everyone connected is dropped. Continue starts a new run after the gap above.
- **From host version 6 a stop is kept** (`choice.go`, #278). Pause makes the file `data\stopped` and Continue deletes it. A program that starts and finds the file shares nothing until Continue. A start that cannot tell whether the file is there stays stopped and looks again every 10 seconds. Tested in `choice_test.go` and `service_windows_test.go`; not yet on a real restart of Windows.
- Windows is told Paused or Running only once the choice is saved, or could not be. One that could not be saved holds for that process and is tried again every 10 seconds and at the end; `sgc_snowflake_choice_saved` is 0 meanwhile. `sgc_snowflake_stopped_since_seconds` is when the person stopped, and is absent when they have not or when it is not known.
- The argument `stopped` starts the service stopped, and keeps it so.
- **After a settings reset** `data\stopped` holds the word `settings-reset`, which the app's helper writes while the service is stopped. No Continue starts sharing then, whoever sends it: the host reads the file each time and answers Paused. A Stop and a restart leave the word. It ends when the helper has saved the settings and, as its last step, emptied the file. It does so only when the file holds that word and nothing else, and, while the program is up, only once the program shows that it has those settings; a stopped one reads them at its next start. That is an ordinary stop, so the next Continue shares (`startHeld`, `SnowflakeSettingsChange.EndWait`, `ProxyStopFile.EndReset`; `resethold_test.go`). The helper never deletes the file and makes it again: cut short between the two, the next start would share by itself. A Continue is also refused when the word may be there and cannot be read. If the word is written while sharing runs, sharing goes on, and the next start waits.
- **This host and the helper that saves the settings after a reset go out in the same release, or neither does.** Without that helper nothing ends the wait.
- **Lost totals** (`totalslost_test.go`, #317). When `data\state.json` is damaged, too large, holds values that cannot be true or is from a newer host, the count starts at zero. With a limit set the host then stops as a person's stop does, with the word `totals-lost` in `data\stopped`, until one Continue. Without a limit sharing goes on. A missing `state.json` is a first start and not a loss. The damaged file is kept as `state.json.bad`; there is one, and a later one takes its place. A newer host's file is not moved or written.
- **Totals that cannot be saved** (`checkUnsaved`, `unsaved_test.go`). `sgc_snowflake_totals_saved` is 0 from the first save that fails until one works, and always beside a newer host's file. A restart meanwhile loses what was not saved.
- An update takes no stop away, whatever the file says: sharing that ran beside one comes up stopped (`SnowflakeUpdate`).

**Known gaps**
- A Stop that could not be saved is lost if the program crashes or ends before it can be, and the next start shares again.
- Over a newer host's `state.json` the totals are only in memory, so with a limit set every restart is a new loss and sharing waits again.
- A `state.json` that was deleted looks like a first start, and the limit's count starts again.
- When a reset and a lost count come together, the reset is said first. The lost count may then never be said: when the settings are saved and Continue comes before the program starts again, or when the count was lost first and the settings were reset while sharing still waited for that.
- While the stop file cannot be read, a refused Continue is explained only in the log.

## Limits
- **Data limit.** The month's limit holds with or without `CapSpread`. A 31-day period can use one more day's share, and then the month's limit ends it. When both are reached, the log names the month's.
- **A clock that was ahead** (`clockback.go`, #318). A jump into another month starts that month. Once the clock has been right for two days, the month and the day follow it back, with everything that was counted. A clock that is behind changes nothing. What that does not cover is in the design notes, "A clock that was ahead". The main one: until two days after the clock is put right, the limit has started again.
- **Speed limit.** It holds what the PC sends for people, with an allowance for the headers of its packets, on every edition of Windows, over IPv4 and IPv6. What the PC receives for them is the same data, so it is limited too. The host's own checks are not. A change holds within a moment and drops nobody. `sgc_snowflake_rate_limit_mbit` is the limit in force, 0 for none. Data alone moves at 85 to 91 % of the limit. **Known gap:** many very small messages can go faster than the limit.
- **A program from before `RateMbit` refuses a file with it and does not start.** So an update that is undone puts the old settings file back together with the old program. A Windows speed limit rule from before goes only after the status page shows the new limit in force. Until then the lower of the two counts.
- **Metered.** The host asks Windows (`GetNetworkConnectivityHint`) at its start, at a reload and every 10 seconds. A fixed or variable cost, or roaming, counts as metered. `sgc_snowflake_connection_cost{cost}` is the last answer: `unmetered`, `metered`, `no_network`, `unknown`, or `unchecked` while the setting is off. `unknown` never keeps sharing paused, and before Windows 10 version 2004 it is the only answer.
  - Tried on 19 Dec 2026 in Windows 10 (19045) and Windows 11 (26300) virtual machines, set as metered by hand in Windows Settings: paused within about 8 seconds, and went on 70 seconds after it was put back. Not tried: a phone's hotspot, and Windows 10 before version 2004.
- **A network that comes back** (`network.go`, #38). When the network was away and has been back for 30 seconds, a run that could not reach the Snowflake server or find its NAT type is replaced by a fresh one: when nobody is connected, and at most every 15 minutes. It never starts sharing that is stopped or paused.

## Files in `data`
The files with totals are written to a temporary file and renamed. Removing sharing deletes the whole folder. Delete logs leaves all of these.

| File | What it holds |
|---|---|
| `state.json` | the totals of the running day and period. The host of the 0.8.0 beta can read it: it refuses a file with a field it does not know, so new facts go in files of their own |
| `totals-since.json` | when these totals were first made (#55) |
| `past-months.json` | one entry for each period that ended: first and last day, KB in and out, connections. The newest 24 (`past.go`, #22) |
| `past-days.json` | one entry for each of the 30 days before today: local date, KB in and out in one number, connections (`days.go`, #315). Also `ownTo`, a day that the file counts itself, and `skipped`, the largest jump of the date (`clockback.go`) |
| `stopped` | a stop (above) |

- Nothing finer is kept: no times of day, no countries in the days or months, no addresses. A day or month in which nothing was shared has no entry.
- The page shows them as `sgc_snowflake_past_month_kb{from,to,dir}`, `sgc_snowflake_past_month_connections{from,to}`, `sgc_snowflake_past_day_kb{day}` and `sgc_snowflake_past_day_connections{day}`. Today is never among the days.
- A day that is too old leaves the page at once. It leaves the file once it has been too old for an hour of one run of the service, so a clock set far ahead by mistake deletes nothing when it is put right within the hour.
- A connection is entered on the day its traffic report comes, up to 10 seconds after it ends. So one that ends just before midnight can be in the next day.

## Numbers
- `KB` means 1000 bytes: a limit of N GB is N times 1,000,000 KB. `sgc_snowflake_day_*` is today in local time. `month_*` is the period that starts at local midnight on `CapDay`, whether or not a limit is set. A change of time zone does not start it again (`state.go`, `roll`).
- `day_connections` and `month_connections` count client connections that have **ended**, not people and not connections still open. `sgc_snowflake_clients` is the connections open now. The app adds the two, so its count is never lower than the headline's "Helping N people now" (#47); it can be one lower for up to 10 seconds, until the library's next report. A stop of the service loses none (#241). A host that is killed loses those not yet in a report.
- `day_kb` and `month_kb` are what the PC received and sent for the people helped, on both sides of the relay, **connections still open included** (`bridgecount.go`, `state.go`). The host's own checks of the Snowflake server are left out (#211). So "N connections finished, X traffic" must not be read as the traffic of those N: the window shows the count, and the data under it as a detail of its own, such as "350 KB data used" (`SnowflakeSummary.Figures`).
- `sgc_snowflake_totals_since_seconds` is when the totals were first made, by the PC's clock at that moment. The app labels its second figure with the later of this and `period_start_seconds`, and with the period's start when the line is missing or later than the app's clock. The line is missing while the PC's clock is before that time. An older host's page never has the line, and none is guessed. It can be wrong in two cases: a clock that was ahead then gives a time later than counting began, and an older host that made new totals itself leaves one that is earlier.
- `sgc_snowflake_unopened_in_a_row` (#85, host version 3) is how many people in a row the broker matched with this run whose connection did not open in time. A person who connects, or a new run, sets it to 0. An older host's page does not have it, and the app reads that as 0. With outbound UDP blocked every match fails this way; the app warns from 6 (`SnowflakeSummary.UnreachableAfter`).
- `broker_ok` and `bridge_ok` are 1, 0, or -1 before the first check. `broker_ok = 0` follows any log line that starts "Error polling broker", an HTTP error from the broker included. So it does not prove that the Tor Project could not be reached. A program that cannot get out from the start has `bridge_ok = 0` after about 5 seconds where connections are refused, and about 80 where nothing answers, 45 of them already as `running`; `broker_ok` stays -1 (measured on loopback, IPv4 and IPv6, `TestVerifyBlockedFromTheStart`).

### A filter on the broker's name
`sgc_snowflake_broker_name_blocked` (`brokername.go`, #82, host version 7) is 1 when name lookups on this PC give only addresses that lead nowhere for the broker's name, as a filter's do: `0.0.0.0`, `127.0.0.0/8`, `::`, `::1`, and those IPv4 addresses inside IPv6.
- It looks up that one name, through Windows' own DNS service, only while sharing is on, a check or a poll has failed, and Windows names a network. Three lookups in a row must agree, so it is 1 about three minutes after the first failure at the soonest. A lookup that fails counts neither way.
- A private address counts as real: a company's name server may answer that way on purpose.
- When the filter is gone, a fresh run repeats the checks that failed, within about ten minutes. It is later while somebody is connected, or when a fresh run was less than 15 minutes ago.
- **Known gaps.** 0 says only that nothing was found, never that nothing blocks sharing. Not seen: a filter that answers that there is no such name or gives the address of its own page; one that answers for only one kind of address; one that lets the name through and blocks the connection; one that blocks only the Snowflake server's name; one that makes Windows say the PC has no internet; and a short block, of under about three minutes, or up to half an hour where sharing had failed for some time already. Where Windows' environment sends the program through a web proxy, the proxy looks the name up, and this PC's answer may not be the cause.

### NAT type
- It is `unknown` until tested, then one of **`open`, `moderate` or `strict`** (the library, lines 1001 to 1021, passed on unchanged by `setNAT`). The older names `unrestricted` (now open) and `restricted` (now moderate or strict) are marked deprecated in `common/nat/nat.go` and are not set by this version. The app reads all five (`SnowflakeReading.Reach`). The test is repeated every 24 hours, and one that fails keeps the last answer.
- Who can be sent to the proxy, from the broker's source in the same module (`broker/ipc.go`, `matchSnowflake`; the live broker's version was not checked): to an `open` proxy any visitor, to a `moderate` one visitors whose own network is moderate or open, to a `strict` one only visitors on an open network.
- For `moderate` and `strict` the window shows "Your network limits who you can help." and says under Learn more "Most home routers do this. You can still help some people, and nothing needs changing." The sentence about a VPN (`SnowflakeSummary.VpnMore`) follows it. It is never a warning by itself. While a Tor Project server does not answer, the window says only that. For `open` and `unknown` it says nothing of the network, and never "works with everyone": an open network can serve any visitor, which does not mean that every visitor is sent.
- `HostGoldenPageTests` reads pages that the host's own page code wrote for each type (`host-metrics-nat-*.txt`). The library's event was fed in by hand; they are not from a live run on the network.

## The numbers every account may see (#293)
In `HKLM\SYSTEM\CurrentControlSet\Services\<service>\Parameters`. Setting sharing up makes the key and lets this service alone set values in it. The host never reads them (`summary.go`, `waiting.go`).

**`Summary`** (`REG_MULTI_SZ`), one `name=value` a string, in this order: `version=1`, `written` (Unix seconds, a whole hour), `day`, `day_connections`, `day_kb`, `month_start`, `month_connections`, `month_kb`, and `servers` when it is known. The dates are local.
- It is written at the first look after each hour while the program runs, sharing or stopped. It is not written at a start, for an hour the PC slept through, or while the totals are ahead of the clock.
- `servers` says what was so at that hour, not now. `1`: the last check of each of the Tor Project's servers was good. The Snowflake server is checked when a run starts and then once a day, so this can stand for up to a day after it is gone. A person's connection that reaches it counts as a good check; one that does not is not counted. `0`: nobody is connected, and one server had failed for a minute or longer, with two tries or more in a row. No line, or any other value: not known, because sharing did not run, a server was not tried yet or had only just failed, or one failed while people were connected. A PC that is blocked from the start reaches `0` about 5 minutes after the first failure.
- A reader shows the numbers and nothing more, and only when every line before `servers` is valid, `day` is today, and `written` is not in the future and at most two hours old.

**`Waiting`** (`REG_MULTI_SZ`): `version=1`, then `reason=settings-reset` or `reason=totals-lost`; the reset when both are so. It is there only while such a wait lasts.
- **A reader shows it only while Windows says that the service is paused,** because a crash can leave an old one behind. Any other version or word is no reason. Nothing may decide by it: the host and the helper read `data\stopped`.
- It holds no time and no number. Any account that can read the key can read when Windows last changed it, so it shows about when a wait began or ended, or when the program last started during one.

## Logs
- The host's log is `data\snowflake.log` and its crash log `data\crash.log`. `KeepLogs` is read again on a reload: the log is closed at once, so it can be deleted while the host runs. The status page does not change with it, since the host reads the library's lines before anything is written (`logcap.go`, `sniff`).
- A line that starts with a time is the first line of one log call. Later lines of a call are indented by two spaces, and can carry a client's text. So Puddle Jumper's log file counts only lines that start with a time and then `host: ` (`SharingRecord`). The 0.9.0 host does not indent them.

## Country lists
- A visitor's country is looked up when its connection ends, and counted in `tor_snowflake_proxy_connections_total{country="XX"}`: the list's own two letters, or `??` for not known. The lists also use letters that are not countries, such as `AP` and `EU`. Without lists, or with lists that cannot be read, the country is `??` for everyone and sharing is not affected (`geolist.go`).
- **It counts connections that have ended, since the service process started,** not people and not the month. It is kept only in memory: a stop and start of sharing leaves it, a new process starts at zero. So the window says, for example, "Recent connections came from 1 country: Australia." (`CountryNames.Sentence`), and nothing before any connection has ended.
- `host-metrics-countries.txt` is a page that the host's own code wrote after the library's event was fed in by hand. A page with countries from a live run was not captured.
- The lists are read when a run starts, and kept while the two names stay the same. A changed file is seen only after the service starts again. A load that failed is tried again at the next run (`TestHostGeoIPTriesAgainAfterAFailedLoad`).
- A line is `low,high,country`: whole numbers for IPv4, addresses for IPv6, in order. `#` starts a comment. A blank line, a line over 64 KB or one that does not parse fails the whole load. The app checks every line before a list is written (`GeoIpLists.Problem`).
- They come from Tor, made from the IPFire Location database (CC BY-SA 4.0): see [the page on the lists](geoip-lists.md).

## Replacing the program
- The service's command line does not change, because the program keeps its name and path. The service's permissions, start type and failure actions stay, and so do the totals.
- Windows does not let a running program be renamed or deleted, so the service is stopped first. It takes a stop while it runs and while it is paused, and waits up to 10 seconds for connections to close. The people being helped at that moment are dropped.
- A new program that refuses the settings file does not start. The update sees that as the status page not answering, and puts the old program back.
- Sharing that was stopped stays stopped: the helper makes `data\stopped` before the new program starts (`SnowflakeUpdate`, `SnowflakeUpdateStopTests`). A failure leaves the file as it was found. An earlier program that kept a stop only in memory is started and paused again. A service that is not running is replaced and left so, and then the update cannot have tested the new program.
- Which program is in use is told by its SHA-256 against `SnowflakeOperations.PinnedExeSha256` (`SharingProgramUpdate`). The settings file's hash on the status page says nothing about the program, and neither does the hash in the marker file, which an update does not rewrite.

## What the people who connect can reach
The sentence is "They cannot reach your files." (#12). The app says it behind Learn more before the first start (`SnowflakeSummary.FirstStartMore`). The setup window's first page says the same in fewer words (`NoFiles` in `src\PuddleJumper.Setup\SetupWording.cs`).
- A connection is a WebRTC data channel to this PC. The library hands it to `datachannelHandler`, which opens one WebSocket to the relay (`connectToRelay`, held to the Tor Project's relay name by `checkIsRelayURLAcceptable`) and copies bytes both ways until either ends (`copyLoop`). Nothing else is done with what the person sends.
- None of the library's files in `proxy/lib` imports `os`, `io/ioutil` or `os/exec`, so it has no code that opens a file or runs a program. The host opens only the files its own settings folder names, and its status page serves no files. Re-read both functions when the library changes (`UPSTREAM.txt`).
- **The home network** (#107). To set up a connection the library sends UDP checks to the addresses the other side offers, private ones included. So getting sharing ready adds a Windows Firewall rule that blocks the program from the PC's own subnets and the private, link-local, shared, multicast and broadcast ranges (`SnowflakeProxy.HomeNetworkAddresses`). Name lookups go through Windows' DNS service, so the rule leaves them alone. What it does not cover is in [the IT page](for-it-departments.md). The README's sentence about the home network rests on this rule.
- So the sentence is as strong as this: the program only passes bytes between the person and the Tor Project's relay. It says nothing of what the person does at the other end, which is not on this PC.

## Addresses a person may see
- The app's words for it are `SnowflakeSummary.AddressesMore`. That these addresses stand under `sgc-snowflake.exe` in Resource Monitor and in the firewall log is read from the code. It has not been seen in a live Resource Monitor or firewall log.
- Where they come from, in the library: the people helped (`makePeerConnectionFromOffer`, `remoteIPFromSDP`, over UDP), the server that matches them (`pollOffer`, `sendAnswer`), the Snowflake server (`connectToRelay`, which is sent the person's address as `client_ip`), Google's and BlackBerry's servers (`DefaultSTUNURL`) and the network check (`checkNATType`). That this is normal for sharing is a judgement, not something observed.
- Nothing kept names an address: the totals are counts only, the log drops the lines that carry one and goes through the library's scrubber, and a crash record is scrubbed at the next start (`logcap.go`, `crashlog.go`). Until that start, a crash record is unscrubbed and only administrators, SYSTEM and the service can open it.

## Sources of the safety answers
What About and the README say under "Is it safe for me?" rests on these:
- The sharing program only passes on other people's traffic (`snowflake\host\host.go`), so the person at this PC does not use Tor.
- Helpers reach the PC over WebRTC, whose data channels are always encrypted with DTLS. Data goes on to the Tor Project's server only over TLS (`RelayDomainNamePattern`, and no `AllowNonTLSRelay`, in `host.go`). Tor's own encryption sits inside both. That the internet provider sees connections and not content follows from this. No Tor Project page says it.
- The people helped see the PC's address, as the library's help for its outbound address says. Sites they visit see a Tor exit relay's address (the Tor Project's page on the types of relays). What is said of Tor follows the Tor Project's own page on it.
- Not sharing while a VPN is connected is asked for on the Tor Project's support page on running a Snowflake proxy.
- The answer about the law points to the Tor Project's legal FAQ for relay operators. It covers United States law and is not legal advice.
- The answer about travel says Stop sharing, because a stop is kept in a file and stays through a restart ([Stop and Start](#stop-and-start)).
