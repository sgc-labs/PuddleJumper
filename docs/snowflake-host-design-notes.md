# Snowflake host design notes

Longer explanations for rules in `snowflake/host`. Most sections are named in a short comment next to the code they describe. The sections are in the order of the files they come from.

## Counting bridge traffic

The PC moves each person's data twice. What they send comes in over WebRTC and goes out again to the Tor bridge over a WebSocket. What the bridge sends back comes in over the WebSocket and goes out again over WebRTC.

The library's traffic report counts only the WebRTC side. It counts only the data inside it, in whole KB rounded down (proxy/lib, v2.15.5: bytesSyncLogger, formatTraffic). So the data cap counts both sides:

- The bridge side is counted exactly. It is the bytes that pass through the TCP connection the library opens to the bridge, TLS and WebSocket framing included. The library dials it with websocket.DefaultDialer (snowflake.go, connectToRelay). The host sets that dialer's NetDialContext once, before any run, to a dialer that counts what each connection reads and writes. A proxy from the environment still applies, because gorilla dials the proxy through the same function.
- The people's side is the larger of the library's report and the bridge's bytes in the other direction. It is the same data: the library's copy loop copies it one to one.

The library also opens the bridge connection with nobody there. This is its check that the bridge can be reached (checkBridgeReachability). It runs before each run's first poll, every 24 hours, and after a failure. It sets up TLS and a WebSocket, then closes. That is about 7 KB that carried nothing for anyone, so it is not counted. Counting it made a new PC show "14 KB data used" beside 0 connections, because the check's bytes were counted for both sides.

noteCheck tells the check from a person's connection by the address asked for. If a connection taken for a check carries more than a check does, checkConn counts it after all. So a mistake can only leave out checkMost bytes. It never leaves out a person's use of the data cap.

The library adds `client_ip` to the address for a person's connection (connectToRelay), but not for the check. The dialer's Proxy function is the one place that sees the whole address, so the host looks there. For a check it returns a proxy address with a scheme of the host's own, `sgc-bridge-check`. The dialer registered for that scheme goes straight to the bridge and only marks the connection as a check. A check that goes through a real proxy is not marked, so it counts.

The counts are taken at each traffic report (relayTraffic), and also when no run is left and when the host stops, so nothing is left uncounted.

## The person's stop

Stop sharing is kept as the file `data\stopped` (choice.go). Its name is the state; what is in it says only when or why.

**Who can change it.** Whoever can write the file or send the service's controls. Only the service, administrators and SYSTEM can write in the data folder. The one account that may see sharing's numbers can read it. A start, a pause and a continue are for administrators, SYSTEM, that account and everyone signed in at the PC. A program that runs as none of these can neither stop sharing nor start it again.

**Every doubt is read as stopped:** a name that is there and is not a file, a file that cannot be read, a folder that cannot be asked. Sharing against a person's stop is the failure that matters. A host that stays stopped by mistake shows it on its status page.

**How it is written:**

- The file is made under its own name, not beside it and renamed. An empty file can be made even on a full disk, and writing a stop never takes the name away.
- When a person's stop cannot be flushed to the disk, the file stays, and the next try writes and flushes it again.
- A file that is there takes a new time only when the stop is a new one: an earlier start may not have been able to delete it. Otherwise it keeps its time. The word for a settings reset is never written over.
- A time that could not be written is no error, because the name is there. One cut short leaves its first digits, which read as a time long past. So a time before 2026 counts as not known.

A stopped host starts no run, and only a run connects to anything but this PC, over IPv4 or IPv6. So the stop needs no rule for either of them.

## Crash log

A crash is an unrecovered panic, in the host or in the Snowflake library. One example is the library's "duplicate calls to tokens.ret()" panic. The Go runtime prints a crash to standard error, which a service does not have. `debug.SetCrashOutput` sends a copy to `data\crash.log` as well. A crash then leaves a trace that the service's failure actions do not wipe.

### Scrubbing

The runtime writes the panic's own text. That text can hold a client's or a relay's address, for example in an error from the library. Nothing can scrub the text as it is written, because the process is ending.

So the host scrubs `crash.log` and `crash.log.1` when it starts. It uses the same scrubber as its log (`safelog.Scrub`). It does this with logging on or off. It scrubs before it sends crash output to the file and before any run starts. Nothing in the host reads the file.

Only the end of a long file is kept (Size, below). The first line of that part may have lost its start, and with it a piece of an address that the scrubber would then miss. So everything up to the first whole line is dropped, and all of it when there is no line break.

### Access list

Until the host starts again, the newest crash sits raw on disk. So the two files are not readable the way the rest of the data folder is. Each file is made with its own access list (`crashacl_windows.go`). Only Administrators, SYSTEM and the service can open it. The account that may read the data folder cannot.

The list is protected, so nothing is inherited from the folder. The service can read, write and delete the file, but not change its list. Windows lets a file's owner change its list unless the list limits OWNER RIGHTS (S-1-3-4), so that entry allows the owner only to read it.

"The service" is its own SID in the process's token: S-1-5-80 and five numbers, the same one as in the data folder's list. S-1-5-80-0 means all services and does not count. A program run by a developer or a test has no such SID, so its user stands in.

Nothing in Puddle Jumper reads these files. The app's log clean-up deletes them through its elevated helper.

A file left from before may still have the folder's list. It is rewritten with the private list when it is scrubbed, or it is deleted and made again. A file that can only be emptied keeps the folder's list, but holds nothing.

### Size

By default the runtime writes only the crashing goroutine (`GOTRACEBACK=single`), which is a few KB.

The host caps the file when it starts. Past `maxCrashLogSize` (256 KB), `crash.log` becomes `crash.log.1` and replaces the older one. Scrubbing keeps at most the last 1 MB (`maxCrashScrub`) of each file, and a `crash.log` over 256 KB is moved aside, so the two files are about 1.3 MB at most together (1 MB and 256 KB), plus what one more crash writes.

Nothing but crash output is written to the file. An empty or missing file means no crash.

## Compact country lists

`countryList` (snowflake/host/geolist.go) holds the two country lists, IPv4 and IPv6, as compact, sorted arrays. It answers exactly what the Tor Project's geoip package answers (module `gitlab.torproject.org/tpo/anti-censorship/geoip`, which this host used before). The proxy library calls it through its GeoIP interface: `GetCountryByAddr` in `proxy/lib/snowflake.go`, once for each connection that ends. The library does not load the lists. The host does, in `geoIP()`.

Why it exists: the upstream package keeps every range as two net.IP slices and a country string. Each slice costs a 24-byte slice header plus a 16-byte array, and 8 more bytes of rounding. That comes to about 100 bytes a range. The lists have 684,000 ranges, so they took 101 MB of live heap in a program that otherwise idles. Here a range takes 10 bytes (IPv4) or 34 bytes (IPv6), and the 250 or so country names are stored once. The total is about 14 MB.

Why memory is given back once: reading the files leaves about 90 MB of garbage (the lines read and the arrays that grew while the lists were built). Go keeps freed memory for itself for some minutes before it returns it to Windows, so without the call (`debug.FreeOSMemory`, once after the lists load) the program would stay several times the size of its lists while it idles. Nothing else about the collector is changed.

These behaviours are kept on purpose, so that every answer is the same:

- The lookup is the same binary search. `sort.Search` finds the first range whose high end is not below the address. The lookup then checks that the address is not below that range's low end. It runs on whatever order the file had, so even an unsorted list gives the answer the old package gave.
- An IPv4 address (`net.IP.To4` not nil, which includes IPv4 in IPv6 form) is looked up in the IPv4 list. Anything else goes to the IPv6 list. Addresses on an IPv6 line are compared in their 16-byte form, as the old package did. So an IPv4 address written on an IPv6 line is kept in its IPv4-in-IPv6 form.
- The country is any text without a comma. It is not checked or changed.
- A line is `low,high,country`. For IPv4, low and high are base-10 whole numbers that fit in 32 bits (`strconv.ParseUint`, as before). For IPv6 they are text that `net.ParseIP` reads. A line starting with `#` is skipped. A line that is not three fields, or has an address that does not parse, fails the whole load. The host then carries on without lists. A line longer than 64 KB fails the load (the `bufio.Scanner` limit, as before).
- The two log lines of a load are the same text: "Using geoip file ... with checksum <SHA-1>" and "Loaded N entries into table".

What differs, and why it is safe:

- A blank line made the old package panic, because it read the first character of an empty line. This code fails the load on a blank line like any other bad line, so the host logs "could not be read" and carries on. The app checks every line before it installs a list (`GeoIpLists.Problem`), so neither case can happen on a list the app installed.
- More than 65,535 different country texts fail the load. The lists have about 250.
- The old package's lock is gone. The arrays never change after the load, so readers need no lock.

## Gap between runs

The library keeps some state in package variables, such as the capacity tokens and the broker. A client session that was being set up when a run stopped finishes on its own time. It then returns its capacity token to whatever run is current.

With Capacity > 0, that breaks a run started in between: the library panics on a token it did not hand out. This was measured in verify_test.go, TestVerifyTokenAcrossRuns.

A session starts no later than the moment the run's Start returns. It lasts at most about 130 s:

- 3.75 s gathering.
- The answer to the broker: the TCP connect (about 21 s on Windows), the default transport's 10 s TLS handshake timeout, and 30 s for the reply headers.
- 20 s for the client's data channel.
- 45 s for the relay's WebSocket handshake.

After that the copy loop sees the stop at once.

So a new run starts no sooner than `restartGap` after the last run's Start returned. At 180 s, that leaves 50 s for anything the sum above leaves out, such as a slow name lookup.

## The first NAT check

A run begins with the library's NAT check. Until it ends, the run shares nothing and cannot be stopped: the library's Stop closes a channel that Start makes only after the check (proxy/lib, v2.15.5: Start, checkNATType).

**A check that never ends.** The check asks for its addresses, sends one request to the NAT probe and tries one connection. Two of its steps have no time limit: gathering the addresses and reading the probe's answer. One that ends by itself takes at most about 200 s. After ten minutes (stuckStart) the host exits with code 3, because only a new process gets rid of a run that cannot be stopped. Time the PC slept does not count. A cap, battery or metered pause does not hold that back: the new process pauses again by itself. The person's own stop does, like any other recycle, and the host exits at the first tick after they start sharing again.

**A pause during the check.** Nothing is noted when a run cannot be stopped yet. `reconcile` looks again after every event, and the end of the check is one. So a pause that is over by then changes nothing, and one that is not stops the run at that moment. A stop that was noted used to end the run although sharing was wanted again, and the 180 s gap followed.

It is the same for IPv4 and IPv6: both are settled in the one check.

## When the program ends by itself

A run that cannot be stopped, a first check that never ends and connections left open by the library go only with the process. The host then exits with code 3, and Windows' failure actions start a clean one: after one minute, one minute, and five minutes from the third time in a day on.

**The restarts do not run out.** Windows repeats the last action for every failure past the list, and forgets the count after a day without one (Microsoft Learn, SERVICE_FAILURE_ACTIONSW). So a network on which the first check never ends gives one try about every 15 minutes, with one line in the log each time, for as long as it lasts.

**A Stop at that moment.** The service first tells Windows that it takes no more controls, and then looks once more for one that was already on its way. A stop makes the end a clean one, which Windows does not follow with a start. A pause is kept for the next process. Whoever comes later is refused with an error that says why, and the app asks again.

**A stop that cannot be kept.** When the file of the stop cannot be written and the program ends by itself as well, the next process would share against it. So the service ends cleanly instead, says so in the event log, and stays stopped until somebody starts it or Windows starts again. Nothing covers a crash at that moment: the file is tried again at every tick, so it takes both faults within the same ten seconds, or a disk that refuses for longer.

**A start that could not be saved** does not hold the end back, as a stop does: ending is how a stuck run is got rid of. The next process may then come up stopped, which is the safe way round, and the person starts sharing again.

**A settings reload at that moment.** Every signed-in account may send one, so the host's queue of commands can be filled on purpose. The service therefore never waits for a place in it once the host has ended. It ignores the controls that Windows leaves for a service to define, which every signed-in account can send too.

**Error answers.** 200 of them (maxHTTPErrors) are about 17 minutes of a broker that fails every poll, at one poll in 5 seconds.

**An error before the log is open** goes to Windows' event log, under the name the service manager gave. So a test service's errors never appear under the real one's name.

## Looking up the broker's name

The lookup asks for the broker's name as it is, never with a company's own ending added (DNS_QUERY_TREAT_AS_FQDN, brokername_windows.go). No test covers that: it takes a PC with such an ending.

## Log lines the host reads

Only the first line of a log call can change what the status page says of the broker and the bridge (logcap.go, `logSink.Write`). Later lines can repeat what a client or the network sent, as an error about bad input does. If they counted, a stranger could set the state.

## Requests to the status page

The page is on 127.0.0.1, and a web page in the person's browser can point a name of its own there. Its requests then carry that name as their Host, so they are refused. A wrong Host and a missing key get the same answer, before the method and the path are looked at. So a request without the key learns nothing about the page (metrics.go, `metricsHandler`).

## The numbers every account may see

Every account can read when the registry key was last changed. So the numbers are written on the hour and at no other time: a write at a start or a wake would tell everybody when that was (summary.go). The first look after either only notes the hour. So does one after the clock was set back by hours.

An hour that comes twice, at the end of summer time or with the clock put back a little, is written once at most. If it had only been noted, it is left out. Go reads the time zone once, so after a change of zone the hours are the old zone's until the program starts again.

The value is in the service's Parameters key because that is where Windows has a service keep its own data. Windows deletes the key with the service (Microsoft Learn, DeleteService). The right to set values in a key is also the one to delete them (Microsoft Learn, RegDeleteValueW).

## A network that comes back

The library checks the NAT type and the relay when a run starts, and asks the broker for people only while the relay's last check worked. A check that fails is repeated late: the relay's after 5 minutes, then twice as long each time, up to a day; the NAT type's after a day (proxy/lib, v2.15.5: Start). So a run that started, or was checked, without a network could sit idle for hours after the network was back. Neither wait can be cut short from outside. A fresh run does both checks at once.

**When.** The network was away and has been back for 30 seconds, and the current run has no NAT type or no relay. Both are needed: a PC whose relay is blocked, with a network that never went away, is left to the library's own waits, unless a filter was why (below).

**Away** is Windows' answer "none" or "local access only" (GetNetworkConnectivityHint, Microsoft Learn), or a gap of more than two minutes between two looks: the PC slept or the virtual machine was paused. A sign-in page, or another connection that Windows calls limited, counts as away until Windows says more: the checks fail behind it too. Where both had worked, nothing starts again. Where Windows cannot answer (before Windows 10 version 2004), only the gap counts. A PC that Windows always calls "local access only" or "limited" never gets a fresh run for a network that is back, and is no worse off than before. "Limited" can be a filter that blocks Windows' own internet check while the internet works. There the fresh run after a blocked broker name (below) still comes.

**IPv4 and IPv6.** The answer is one for the whole PC, so either of them coming back alone is a network that came back. One of the two lost while the other stays is not seen.

**What holds it back.** Stop, a pause, battery, a metered connection and the data limit all go first: only a run that is wanted is replaced. It waits until nobody is connected, and for 15 minutes after the last fresh run, so a network that comes and goes does not restart it over and over. A relay check of the library's own that comes sooner than a fresh run could (the gap between runs, 180 s) is left to do the work.

**A filter that is gone** leaves the same wait behind, with nothing for a person to see: the page no longer says that the name is blocked, and no people come. So it gets the same fresh run (`brokername.go`, `over`). Only a block that the current run saw counts, and only two real addresses or good polls end it, with no other answer between them. The second lookup comes a minute after the first and may get the same answer from Windows' cache, so a stray one can still cost a needless run, one in 15 minutes at most. While the fresh run is held back, the name is looked up each minute, so that a filter that is on again stops it. A filter that goes on and off is held to the same 15 minutes. IPv4 and IPv6 are judged together, as for the block itself: a real address of either kind is a real answer.

**Not covered.** An outage beyond the PC's own network that Windows does not notice, or the relay itself being down. The library's own waits end those.

## Changing people at once

`checkLimit` asks for a new run when the people-at-once setting differs from the limit the current run started with.

The library fixes the limit when a run starts, so only a new run can take a new limit. Stopping a run drops everyone on it. The library cannot drop only the people over a smaller limit.

So the host handles the two directions differently:

- A smaller limit restarts the run at once.
- A larger limit, or no limit, waits for the first moment nobody is connected. The host checks again at every tick. This way nobody who is connected gets dropped just to let more people in. Until then the run's own limit holds.

"Connected" here is the host's own count. A person whose connection is still being set up is not in that count, and a restart drops that attempt.

A pause, Continue or a new process starts the next run with the current setting anyway.

`checkLimit` acts only on a run that can be stopped at once. Before that point the run is still testing the network, and nobody can be connected yet. So the first look after the run becomes stoppable decides, using the setting as it is at that moment. A setting that was changed and changed back meanwhile restarts nothing.

## Past months file

When a cap period ends, its totals are kept as one entry: its first and last day, KB in, KB out, and connections. The app uses these entries to show what was shared over time. Nothing finer is kept here: no times of day, no countries. The last 30 days have a file of their own (next section). Only the newest pastMost entries stay. A period in which nothing was shared gets no entry.

The entries live in a file of their own beside state.json: past-months.json (pastName). The reason is the same as for totals-since.json (see state.go): an older host refuses a state.json with a field it does not know. If an older host runs over this host's totals, it leaves the file alone, and the months it ends are missing.

The file also holds the first day counted in the running period (from). This is the period's first day, or the day the totals were first made if that is later. A new CapDay moves the period's start but keeps its traffic (setCapDay), and the first day stays what it was. This way an entry's days are the ones its traffic was counted on, and no two entries share a day. The file records which period that first day is for, by the period's start and CapDay. If state.json has a different period (because an older host ended periods in between), the first day is not used.

Save takes what both files are to hold at one moment, and writes past-months.json before state.json. If the host dies between the two writes, state.json still has the period that was already entered, and the next start ends it again. An entry made from the same period start is that same entry: it keeps the larger counts instead of being made twice. Writing in the other order would lose the month. A new CapDay is saved at once (commands.go, reload), because it changes the period start. If past-months.json cannot be written, state.json is still written, since the data cap counts on it, and each Save tries again.

A file that is there but cannot be read (for example, another program has it open) is not written over. Each Save tries to read it first, then adds the months that ended meanwhile. A file written by a newer host is left as it is. A damaged file is replaced, and the host says so.

A change of time zone does not end the running month (see state.go). If two entries are still made for the same days, they are added into one. An entry is shown only once its last day is over.

## Past days file

The app shows the last 30 days as a chart, so each day's totals are kept as one entry: its date, KB in and out together, and connections. They are in past-days.json (daysName), apart from state.json for the reason the months are.

**Traffic is entered under the date the clock shows, when it is counted.** The entry is not taken from state.json's day when that day ends, because that day does not follow the clock back at once. After a clock was set ahead by mistake and put right, state.json stays at the wrong day for two days at least (see "Data cap and totals", at the clock that was ahead), and everything meanwhile counts as that one day. The chart goes on at the right dates instead. "Today" on the page is state.json's, so it is wrong for as long.

**Old days are deleted only after an hour.** A clock years ahead makes every day too old. Days that are too old are hidden at once, but they are deleted only when they have been too old for an hour (daysWait) of one run of the service. The hour is measured by Go's monotonic clock, which setting the PC's clock does not move, and which goes on while the PC sleeps. A clock that stays wrong for longer costs the days that are too old by it. Days dated after today, counted while the clock was ahead, are hidden until their date is past, and then shown with what was counted under it. A service that never runs for an hour deletes nothing by date, so the file also has a most (daysMost). The first day after today goes, or else the oldest: whether the clock was ahead before or is behind now, that is not a day the chart needs.

**The file is written when a day ends, not each minute.** Until then state.json has the day, and at start its day is entered into the days again, keeping the larger counts. So neither a host that dies between the two files nor one updated in the middle of a day loses the day or counts it twice.

**Sometimes the file has the running day itself.** While the clock is behind state.json's day, state.json counts everything into that later day, which in the end holds the traffic of many. Taking it at a start would put all of that into one day of the chart. So the file names that day (ownTo), and until it is over the file is written at each save and state.json's day is not taken. The same goes for a day in which state.json was lost, as its count began again in the middle, and for one that only this file had when the host died.

A file that cannot be read, is damaged or is from a newer host is treated as the months' file is (above).

What it does not cover: days that end while the file cannot be read are only in memory, and a restart before it can be read loses them. Until it can be read again, the chart has only what was counted since the start. If it is damaged or missing while the clock is behind state.json's day, the name of that day is lost too, and that day's bar can hold the traffic of many. Traffic counted by an older host is only in the chart for the day it last ran on. The date is the PC's own, so a change of time zone can make a day longer or shorter.

## Soak checker method

The checker asks whether anything climbs steadily after the first hour. The program's numbers go up and down all the time with the people connected and with Go's garbage collector. The checker works on each number and each process the program ran as, in five steps.

1. Leave out the first hour of the process (the -settle flag). For the process the run began with, count it from the run's start, because the harness starts that process before the first reading. For a process started again, count it from its first reading.
2. Cut what is left into whole cycles (one hour as shipped), counted from the run's start. Every block then holds the same mix of busy, quiet, silent and down. A block counts only if it has at least three readings.
3. A block's value is its floor: the lowest reading in it. People and uncollected garbage lift a reading. Whatever has leaked is still there at the lowest one.
4. The trend over the floors is the Theil-Sen slope: the median of the slopes between every two blocks. One odd block cannot move it.
5. A number climbs steadily only when all of these hold:
   - The Mann-Kendall test says the floors rise: z is at least 2.33, about 1 chance in 100 for floors in random order.
   - The slope is at least the number's limit per day.
   - The slope over the later half of the blocks is at least half of that limit. A step that happened once and then stayed is not a climb.
   - The rise over the time measured is at least the number's smallest rise. This stops a short run from being judged by noise made large by scaling it up to a day.

Six blocks are needed. With the shipped settings a verdict therefore takes seven hours of one process: hours 1 to 7 are the blocks, and the last reading is taken at the end, -for after the start. Anything shorter is "too short to say", never "steady".

A process started again during the run is judged from the first whole cycle that begins an hour or more after its first reading.

## Handles over many runs

`TestVerifyRestartCycles` (verify_test.go) starts and stops the library many times and asks whether each run leaves something behind. A leaked socket, event, thread or file adds at least one handle a run.

The handle count also rises in steps without a leak. Go keeps every OS thread it starts, each with a few handles, and some handles are made once and kept. The count at the end cannot tell such a step from a leak. So the bar is on the trend, the least-squares slope over the measured runs: under 0.5 a run, halfway between no leak and the smallest one. With at most 50 runs in a process (maxRunsPerProcess), a trend under the bar adds fewer than 25 handles before the host starts afresh.

The library itself leaves one goroutine a run, its bytes logger. So the bar for goroutines is 1.5 a run, halfway to a second one.

## Speed limit

Windows' own limit (a QoS policy) is not there on every edition, needs an administrator, and holds only what a program sends. The host can hold back what it relays by itself, the same everywhere (ratelimit.go).

**Where.** On the connections the library dials to the bridge, where the host already counts the traffic. Everything relayed passes there once, in both directions, and leaves the PC once: to the bridge, or on to the person. So one budget for both directions limits what the PC sends, which is the scarce side of most home connections. What it receives is the same data on its other side, so it is limited too. The library itself is unchanged.

**How.** Each piece takes the next place in one line, measured in bytes, and passes once the line has moved that far. First come, first served, with at most one piece of each person's waiting in each direction. A person who asks for much therefore waits like everybody else. Unused budget is kept for 50 ms, or 16 KB where that is more, so a quiet hour is not followed by a burst. A wait that ends early keeps its place, so the others may wait once for a piece that never went. Reading more slowly from the bridge makes TCP slow the bridge down. Writing more slowly to it holds back the person's data channel in the same way.

**What counts.** The bytes to and from the bridge, and an allowance for the headers the network adds: 150 bytes for each started 1200. That covers a full packet to a person over IPv6, and a little more over IPv4, whose headers are 20 bytes shorter. Over IPv6 the headers are 113 bytes (IP 40, UDP 8, DTLS 37, SCTP 28), and the rest is for the receipts. Data alone therefore stays below the limit. Tests with real connections on this PC, over IPv4 and IPv6, plain and TLS, moved between 85 % and 91 % of the limit as data at 1, 10 and 100 Mbit/s.

The allowance fits ordinary packets. The bridge's data is counted as it arrives, inside TLS, where the program cannot see how many messages it holds, and each message goes to the person with headers of its own. Measured on loopback with real WebRTC, what left the PC was within 3 % of the limit for messages of 300 bytes and more, 1.3 times it at 60 bytes and 3 times it at 10 bytes. Only a bridge can send streams of such small messages, and the program connects only to the bridges the Tor Project's library allows.

**What is not held.** The library's polls of the broker, the NAT check, the check of the relay, and setting up a person's connection: they are small, and a slow answer there would look like a fault. Setting up includes the first 16 KB of each connection to the bridge, with the headers and whether or not a limit is set (rateSetup), because the TLS and WebSocket greetings take several turns one after the other. Those bytes take their place in the line without waiting for it, so the others wait for them and the limit holds. Data sent again after a loss is not seen either.

**A small limit with many people.** A person's Snowflake leaves a proxy it has heard nothing from for 20 seconds, and the library here closes a connection with nothing to pass on for 30 (client/lib and proxy/lib, v2.15.5). At 1 Mbit/s with 200 people busy both ways at once, a turn for everybody takes up to about 11 seconds: 4 KB from the bridge and 2 KB to it for each. So waiting alone drops nobody, but it is slow for all of them.

**A change** holds at once, also for the pieces that wait already. No run is restarted and nobody is dropped. Closing a connection ends its wait; the goodbyes of the WebSocket and TLS layers can wait for up to 6 seconds first.

## Data cap and totals

The library reports traffic only as EventOnProxyStats, once every SummaryInterval. Each report gives the KB to and from the people helped, rounded down, and the connections that ended in that window. The host adds the bridge's side to each report (bridgecount.go). So in and out are what this PC received and sent, both sides together.

The host adds these up in bytes (AddBytes) and keeps them in state.json in KB. That way they survive restarts and still hold while the app is closed. Bytes are turned into KB rounded up. What the rounding counted early is taken off the next report's bytes (carryIn, carryOut). So the totals are never less than the bytes counted, and are over by less than 1 KB.

Periods are in local time. A month starts at local midnight on CapDay, and a day starts at local midnight. The period and the day move forward, with one exception (below). Totals are reset when the clock reaches a later period or day, and never because the clock moved back. While the clock is behind, traffic keeps counting into the saved period and day. For example, a PC whose clock battery died boots with an old date, and the time is synced later. The cap still holds when the clock is corrected. If the totals followed the clock back instead, the month would reset at the correction and the cap would be released.

A change of time zone does not end a period either. Local midnight on CapDay is a different moment in the new zone, so the saved start is compared by its day (periodDay). While that day is the first day of the period the clock is in, the period goes on with its totals, and its start becomes that day's midnight in the new zone.

**A clock that was ahead** (sgc-labs/PuddleJumper#318, clockback.go). Put right, it leaves the saved period in the future. Held until then, a cap that is used up would pause sharing for months. A clock that is behind looks the same at that moment, and must hold the cap. The jump tells them apart. A clock that was ahead has skipped dates, and goes back by no more than it skipped. An empty clock battery goes back by years, with nothing skipped.

- The largest skip of dates is kept in past-days.json, as its two dates: the last day before it and the first day after it. A PC that was off for a day or more skips dates too. The skip is forgotten when a month begins in its turn. One that starts before 2026 is not kept: it is a clock that started at its maker's date and was corrected.
- The clock has to be behind the totals by no more than the skip and a day, not before the skip's first date, and for two days (clockWait). It is more than a day on purpose. The first and the last time zone are 26 hours apart, and every account on the PC may change the zone. The day in state.json is kept beside the start of the wait. If it has moved since, the wait starts anew, so a past-days.json that could not be written for a while brings no old wait back, but for a part in one case (below).
- The wait is measured by the clock that is in doubt, so a second wrong date could end it at once. The date of the last look is kept too. When the clock is more than a day past it, the dates between do not count, and 27 hours are still to come, whatever was waited before (clockWaitLeft). That goes for a second wrong date, and after days in which the PC was off. A clock that then goes back starts the wait anew.
- A second jump ahead during the wait, into another month, is measured from the last date seen, not from the first wrong one.
- Then the month in which the clock was put right gets everything: what the running period counted, and every past month that ends on or after its first day, and on or after the last day before the jump. Those are the one that the jump ended too early and those counted under wrong dates.
- When a month has begun meanwhile, it gets what its own days have (past-days.json is kept by the clock's date), and the month before keeps the rest. "Today", and with it the day's share of the cap, is what today's entry has. What state.json counted since the clock was put right and the days lack is added to both: past-days.json could not be written, and the service started again. That sum is too high after several wrong dates, and too low by what one of these days had before the clock went wrong.
- The other two files are needed for this. While one of them cannot be read, or one of the three is a newer host's, nothing is followed.
- state.json is written first in that one save, and the others only once it is there. They no longer have what the old state.json needs, and the limit needs nothing of them once the new one is there. If the power goes just then, and a month has begun meanwhile, the past month before it lacks what was counted after the jump.

What it does not cover:

- A jump into another month starts that month, and the cap with it, until two days after the clock is put right. Nothing on the PC says that the date is wrong.
- These wait for their date, as they always did: totals first made while the clock was ahead; totals that were already ahead when host version 7 first runs, as an earlier host kept no skip; two jumps ahead with no right date between them; a clock put right in two steps, days apart; a date moved ahead one day at a time; a PC that never has two looks, on two dates in a row, that are 27 hours apart; and a wrong clock that went on into another month in its turn. Raising the cap, or setting CapGB=0, releases them at once. Two more take longer than they need: a second jump within the same wrong month, where the first skip stays the measure, and a past-days.json that cannot be written on a PC that is off each night.
- A PC that was off for some days, also during a wait, and whose clock then goes back by no more than that and stays there for two days, is taken for one that was ahead. When its clock is right again and a month has begun between the two dates, that month starts at zero once more. Setting the clock takes an administrator, who can change the cap as well; a clock that does it by itself has to stand within those few days. If the clock was behind before those days off too, and a month began in them, they count from the date it showed.
- A second wrong date that itself stays for the 27 hours is taken as right, and the month it shows starts, with the cap. The dates it skipped are kept (gapFrom, gapTo), so the totals come back from it as from the first.
- A step to the next date counts as time that has passed. A clock that is a day ahead can end the wait up to a day early, and at the end of a month the next one then begins that much early.
- A second jump to the very day after the first wrong one, on the 1st, looks like a month that began in its turn. The totals wait for that date.
- Every change of the time zone back and forth can start the wait anew, so any account can keep the totals from following. The cap holds meanwhile.
- A past-months.json that is damaged takes with it what the month had before the jump, and a past-days.json that is damaged takes the skip, so nothing follows.
- After a follow, the wrong date comes a second time, now as the real one. If past-days.json could not be written from the follow until that day, an old wait counts on that day, but for its last 27 hours.
- Dates of the wrong clock that fall into a month that has begun meanwhile are counted to it, so its count can be too high.

In every doubt the cap holds. Going over the person's data allowance costs money, and a proxy paused for too long does not.

**Totals that are lost** (sgc-labs/PuddleJumper#317). When state.json is there and cannot be used, counting starts at zero. That alone would give a person with a data cap a second month's worth, and their provider may charge for it. So with a cap set, sharing waits until a person starts it. Without one there is nothing to go over, and it goes on.

- The wait has a state of its own (paused_totals). The cap is not known to be reached, so paused_cap would be untrue.
- It is kept in the file for a person's stop, not in a new one. Older hosts and the app's helper know that file, so an update that is undone, or an older version put back, stays stopped, and a removal deletes it as before.
- The stop is written first, and its word is read back. Then the new file is written in full under a passing name, and only then is the damaged one put aside as state.json.bad. If the host dies before that, the next start finds the damage again and waits again. The other order could lose the wait.
- The damaged file is kept because a person may still read their numbers out of it. A newer host's file is left in its place, so the newer version finds it again. One over 64 KB is not read, so it counts as damaged.
- A day is read as a date, and a count too large to be true (over pastMaxCount) is damage, as in the past months' file.

**Totals that cannot be saved.** The next process counts from the last save. So what is shared after it could be shared again under the same cap. One failed save says nothing: a scanner holds the file for a moment, and the next try is a minute later. After five minutes without one (unsavedMost), and with a cap set, sharing waits. It goes on by itself at the first save that works. The state is paused_unsaved, and sgc_snowflake_totals_saved is 0 from the first failure on, with a cap or without. Only state.json counts here: the cap is counted in it alone. While it waits and nothing runs, no recycle ends the process, for the count is in its memory only. A restart in that time still loses what was not saved, and the new process shares for up to six minutes before it waits too.

What the wait for lost totals does not cover: a state.json that is deleted cannot be told from a first start. Numbers that are wrong but could be true are taken as they are.

A new CapDay (setCapDay) moves the period's start to that day and keeps its traffic. This works the same whether CapDay changes while the host runs or while it is stopped. state.json keeps the CapDay its period was counted with, so a change found at start is treated the same way.

The move follows the clock, but never goes before the start of the new day's period that holds the last day counted (state.json's day). That start is never more than one period before the saved period's start. So a clock that is behind, or a period saved while the clock was ahead, cannot move the period back to the clock's date. There, the clock's correction would start the period again and release the cap. Instead, the period moves as it would have if the clock had been right on the last day counted.

## When counting began

The host keeps the time these totals were first made. The app uses it to say "since" the later of that time and the period's start. Without it, the app would name a period start that came before anything was counted.

The time is kept in its own file beside state.json: totals-since.json (sinceName). It is never put in state.json. Every older host reads state.json with DisallowUnknownFields. A new field there would make an older host that runs over this host's totals refuse the file and start its totals at zero, and the data cap's count with them. That happens on a downgrade, or when Chappa'ai's setup or update runs over Puddle Jumper's sharing. So state.json keeps the format older hosts read, unchanged, and older hosts never read the other file.

The time is set only when the host makes new totals: state.json is missing, or it cannot be used and the totals start again at zero. RecordSince then writes state.json at once, and only after that the since-file. It runs at start, and again with each save until it has worked: a damaged file may have to stay for longer (above). The since-file holds the time, plus the period's start, the CapDay and the day the totals had when they were made.

Any since-file from before is removed first, so a write that fails leaves none. If the old one cannot be removed, nothing more is written. It is marked for deletion (dropSince, see below), and each Save tries again to delete it before it writes state.json. Until a try succeeds, the state.json beside that old since-file holds the new totals. So a start that follows a run in which every try failed can still give the time from that since-file.

The time is never changed afterwards: not by a new period, a new CapDay, or a clock that moves forward or back.

At start the since-file is used only if the totals read from state.json can be the ones it describes (sinceMatches):

- their day is not before the day they were made (the day only moves forward);
- their period starts no earlier than the period, for their CapDay, that held that day. A new CapDay can move the period back, but never before that (see setCapDay).

If state.json fails either check, or is version 1 (older than any since-file), it does not hold the totals the since-file describes. The time is not given, and the since-file is deleted: at once, or if that fails, at the next Save, before state.json is written (dropSince). It has to go. The host moves the day and the period forward and saves them, and those saved totals could then pass the check at the next start and give a time that has nothing to do with them.

A since-file that cannot be read just then, for example because another program has it open, gives no time in this run and stays for the next start. It is not deleted: nothing says it is wrong. A since-file that is missing, or is not exactly the form of sinceRecord, gives no time either and is left as it is, since no later state.json can make it fit. No time is guessed, and the app then names the period's start, as before.

A wrong clock: the time is what the clock said when the totals were made. While the clock, at its last reading, is before that time, the host gives no time, and the since-file stays. A clock that is behind for a while says nothing against the time, so the time is given again once the clock has passed it. Examples: a flat battery before Windows has set the clock, a virtual machine put back to a checkpoint, or another system that keeps the hardware clock its own way.

The cost: a clock that was ahead when the totals were made (a wrong date) gives a time later than counting began. It is hidden while the corrected clock is before it, and given again once the clock passes it. The day in state.json comes from the same clock and only moves forward, so nothing the host keeps can tell the two cases apart.

The check also cannot see this case. If an older host makes new totals (state.json missing or unusable) while the since-file stays, those totals look like these ones carried on, so the time stays. It is then earlier than counting began. The app names the later of the time and the period's start, so the label can be no earlier than it was before the since-file existed. The data cap counts from state.json alone, so this does not touch it.

A period's totals are kept when it ends, in a third file: past.go.
