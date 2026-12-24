# Snowflake host design notes

Why the sharing program in `snowflake/host` works as it does, and what it does not cover. For most sections, a comment in the code names them. What the app relies on is in [the facts page](proxy-host-facts.md). "The library" is the Tor Project's proxy library, `proxy/lib` v2.15.5.

## Counting bridge traffic

The PC moves each person's data twice: over WebRTC to or from the person, and over a WebSocket to or from the Tor bridge. The library's report counts only the WebRTC side, in whole KB rounded down. The data limit counts both.

- **The bridge side is exact:** the bytes of the TCP connection that the library opens, TLS and WebSocket framing included. The host sets `NetDialContext` of the library's dialer (`websocket.DefaultDialer`) once, before any run, to one that counts. A proxy from the environment still applies.
- **The people's side** is the larger of the library's report and the bridge's bytes in the other direction. It is the same data, copied one to one.

The library also opens the bridge connection with nobody there, to check that the bridge answers: before each run's first poll, every 24 hours, and after a failure. That is about 7 KB that carried nothing for anyone. Counted, it made a new PC show "14 KB data used" beside 0 connections. `noteCheck` tells a check by the address asked for: the library adds `client_ip` only for a person. The dialer's Proxy function is the one place that sees the whole address, so it gives a check a proxy address with a scheme of the host's own, which goes straight to the bridge and marks the connection. A check that goes through a real proxy is not marked, so it counts. A connection taken for a check that carries more than `checkMost` counts after all, so a mistake never leaves out a person's use of the limit.

## The person's stop

Stop sharing is kept as the file `data\stopped` (`choice.go`). Its name is the state; what is in it says only when or why.

- **Who can change it.** Only the service, administrators and SYSTEM can write in the data folder. The one account that may see sharing's numbers can read it. Administrators, SYSTEM, that account and everyone signed in at the PC can start, pause and continue the service.
- **Every doubt is read as stopped:** a name that is there and is not a file, a file that cannot be read, a folder that cannot be asked. Sharing against a person's stop is the failure that matters.
- **The file is made under its own name,** not beside it and renamed. An empty file can be made even on a full disk, and writing a stop never takes the name away. A stop that cannot be flushed to the disk stays, and the next try flushes it again.
- **Its time** changes only when the stop is a new one. The word for a settings reset is never written over. A time that was cut short reads as one long past, so a time before 2026 counts as not known.

## Crash log

A crash is an unrecovered panic, in the host or in the library. Go prints it to standard error, which a service does not have, so `debug.SetCrashOutput` also sends it to `data\crash.log`.

- **Scrubbing.** The text can hold a client's or a relay's address, and nothing can scrub it as it is written, because the process is ending. So the host scrubs `crash.log` and `crash.log.1` at each start, with the log's own scrubber (`safelog.Scrub`), logging on or off, before any run. Where only the end of a file is kept, everything up to its first whole line is dropped: a piece of an address there would be missed.
- **Access.** Until that start the newest crash is on the disk as it was written. So only administrators, SYSTEM and the service can open the two files (`crashacl_windows.go`), unlike the rest of the folder. The list inherits nothing. The service can read, write and delete the file, but not change its list, and the entry for OWNER RIGHTS (S-1-3-4) holds the owner to reading it. "The service" is its own SID, S-1-5-80 and five numbers. A program run by a developer or a test has none, so its user stands in. A file from before gets the same list when it is scrubbed, or is deleted and made again. One that can only be emptied keeps the folder's list and holds nothing. Nothing in Puddle Jumper reads them.
- **Size.** Go writes only the goroutine that crashed, a few KB. At a start, a `crash.log` over 256 KB becomes `crash.log.1`, and at most the last 1 MB of each is kept.

## Compact country lists

`countryList` (`geolist.go`) answers exactly what the Tor Project's `geoip` package answers, which this host used before. That package takes about 100 bytes for each of 684,000 ranges: 101 MB in a program that otherwise idles. Here a range takes 10 bytes (IPv4) or 34 (IPv6), about 14 MB in all. The old package stays as the oracle of `geolist_test.go`.

Reading the files leaves about 90 MB of garbage, which Go would keep for some minutes. `debug.FreeOSMemory`, once after the load, gives it back.

Kept, so that every answer is the same:
- The binary search, on whatever order the file had.
- An IPv4 address, also one in IPv6 form, goes to the IPv4 list. Addresses on an IPv6 line are compared in their 16-byte form.
- The country is any text without a comma, not checked. A line that does not parse, or is longer than 64 KB, fails the whole load.
- The two log lines of a load.

Different:
- A blank line made the old package panic. Here it fails the load.
- More than 65,535 different country texts fail the load. The lists have about 250.
- There is no lock, since the arrays never change after the load.

## Gap between runs

The library keeps some state in package variables. A client session that was being set up when a run stopped finishes in its own time, and then returns its capacity token to whatever run is current. With a limit on people at once, the library panics on a token it did not hand out (measured: `TestVerifyTokenAcrossRuns`).

Such a session starts no later than the moment the run's Start returns, and lasts at most about 130 s: 3.75 s to gather addresses, about 61 s for the answer to the broker (connect 21, TLS 10, reply 30), 20 s for the data channel and 45 s for the relay's handshake. So a new run starts no sooner than 180 s after that (`restartGap`), which leaves 50 s for what the sum leaves out, such as a slow name lookup.

## The first NAT check

A run begins with the library's NAT check. Until it ends, the run shares nothing and cannot be stopped: the library's Stop closes a channel that Start makes only after the check.

- **A check that never ends.** Gathering the addresses and reading the probe's answer have no time limit. A check that ends takes at most about 200 s. After ten minutes (`stuckStart`, time asleep not counted) the host exits with code 3, since only a new process gets rid of the run. A pause for the limit, the battery or a metered connection does not hold that back, because the new process pauses again by itself. The person's own stop does, and the host then exits at the first tick after they start sharing again.
- **A pause during the check.** Nothing is noted: `reconcile` looks again after every event, and the end of the check is one. A stop that was noted used to end a run although sharing was wanted again, and the 180 s gap followed.

IPv4 and IPv6 are settled in the same check.

## When the program ends by itself

A run that cannot be stopped, a check that never ends and connections the library left open go only with the process. The host exits with code 3, and Windows starts a clean one after one minute, one minute, and five minutes from the third time in a day on.

- **The restarts do not run out.** Windows repeats the last action, and forgets the count after a day without a failure (Microsoft Learn, SERVICE_FAILURE_ACTIONSW). A network on which the check never ends gets one try about every 15 minutes, with one line in the log each time.
- **A Stop at that moment.** The service first tells Windows that it takes no more controls, and then looks once more for one that was on its way. A stop makes the end a clean one, which Windows does not follow with a start. A pause is kept for the next process. Whoever comes later is refused with an error, and the app asks again.
- **A stop that cannot be kept.** When its file cannot be written and the program ends by itself as well, the next process would share against it. So the service ends cleanly instead, says so in the event log, and stays stopped until somebody starts it or Windows starts again. Nothing covers a crash at that moment.
- **A start that could not be saved** does not hold the end back. The next process may then come up stopped, which is the safe way round.
- **A settings reload at that moment.** Every signed-in account may send one, so the host's queue of commands can be filled on purpose. The service never waits for a place in it once the host has ended.
- **Error answers.** 200 of them (`maxHTTPErrors`) are about 17 minutes of a broker that fails every poll.
- **An error before the log is open** goes to Windows' event log, under the name the service manager gave.

## Looking up the broker's name

The lookup asks for the broker's name as it is, never with a company's own ending added (`DNS_QUERY_TREAT_AS_FQDN`, `brokername_windows.go`). No test covers that: it takes a PC with such an ending.

## Log lines the host reads

Only the first line of a log call can change what the status page says of the broker and the bridge (`logcap.go`, `logSink.Write`). Later lines can repeat what a client or the network sent. If they counted, a stranger could set the state.

## Requests to the status page

A web page in the person's browser can point a name of its own at 127.0.0.1. Its requests then carry that name as their Host, so they are refused. A wrong Host and a missing key get the same answer, before the method and the path are looked at (`metrics.go`, `metricsHandler`).

## The numbers every account may see

Every account can read when the registry key was last changed. So the numbers are written on the hour and at no other time: a write at a start or a wake would tell everybody when that was (`summary.go`). The first look after either only notes the hour. So does one after the clock was set back by hours.

- An hour that comes twice, at the end of summer time or with the clock put back a little, is written once at most.
- Go reads the time zone once, so after a change of zone the hours are the old zone's until the program starts again.
- The value is in the service's `Parameters` key, which Windows deletes with the service (Microsoft Learn, DeleteService). The right to set values in a key is also the one to delete them (Microsoft Learn, RegDeleteValueW).

## A network that comes back

The library asks the broker for people only while its last check of the relay worked, and repeats a failed check late: the relay's after 5 minutes, doubling to a day; the NAT type's after a day. So a run that started without a network could idle for hours after it was back. Neither wait can be cut short from outside. A fresh run does both checks at once.

- **When.** The network was away and has been back for 30 seconds, and the run has no NAT type or no relay. A PC whose relay is blocked while its network never went away is left to the library's own waits.
- **Away** is Windows' answer "none" or "local access only" (GetNetworkConnectivityHint), or a gap of more than two minutes between two looks: the PC slept. A connection Windows calls limited, such as one with a sign-in page, counts as away until Windows says more. Before Windows 10 version 2004, only the gap counts. A PC that Windows always calls limited, or local access only, gets no fresh run this way, and is no worse off than before.
- **Held back.** Only a run that is wanted is replaced. It waits until nobody is connected and for 15 minutes after the last fresh run. When the library's own check comes sooner than the 180 s gap, that is left to do the work.
- **IPv4 and IPv6.** The answer is one for the whole PC, so either of them coming back alone is a network that came back. One of the two lost while the other stays is not seen.
- **A filter that is gone** (`brokername.go`, `over`) leaves the same wait behind with nothing to see: the page no longer says that the name is blocked, and no people come. So it gets the same fresh run, also on a network that Windows calls limited. Only a block that this run saw counts, and only two real addresses or good polls in a row end it. The second lookup can come from Windows' cache, so a stray answer can cost a needless run, one in 15 minutes at most.

**Not covered:** an outage beyond the PC's own network that Windows does not notice, or the relay itself being down. The library's own waits end those.

## Changing people at once

The library fixes the limit when a run starts, so only a new run can take a new one, and stopping a run drops everyone on it.

- A smaller limit restarts the run at once.
- A larger one, or none, waits for the first moment nobody is connected, so that nobody is dropped to let more people in. Until then the run's own limit holds.

"Connected" is the host's own count. A person whose connection is still being set up is not in it, and a restart drops that attempt. `checkLimit` acts only on a run that can be stopped, with the setting as it is at that moment, so one that was changed and changed back restarts nothing.

## Past months file

A period that ends is one entry in `past-months.json`. It is a file of its own, because an older host refuses a `state.json` with a field it does not know. An older host leaves this file alone, and the months it ends are missing.

- **`from`** is the first day counted in the running period. A new `CapDay` moves the period's start and keeps its traffic, so an entry's days are the ones its traffic was counted on, and no two entries share a day. The file records which period `from` is for; with another period in `state.json` it is not used.
- **Order.** `past-months.json` is written before `state.json`. If the host dies between the two, the next start ends the period again, and the same entry keeps the larger counts. The other order would lose the month. If this file cannot be written, `state.json` still is, since the limit counts on it, and each save tries again.
- A file that cannot be read just then is not written over: each save reads it first and then adds what ended meanwhile. A newer host's file is left as it is. A damaged one is replaced, and the log says so.
- Two entries for the same days, after a change of time zone, are added into one. An entry is shown only once its last day is over.

## Past days file

The app shows the last 30 days as a chart, one entry a day in `past-days.json`.

- **Traffic is entered under the date the clock shows when it is counted,** and not taken from `state.json`'s day, which does not follow a clock back at once. "Today" on the page is `state.json`'s, so after a clock that was ahead it is wrong for two days at least.
- **Old days are deleted only once they have been too old for an hour of one run** (`daysWait`), measured by a clock that setting the PC's clock does not move. A clock years ahead makes every day too old. One that stays wrong for longer costs those days. Days dated after today are hidden until their date is past, and then shown with what was counted under it. A service that never runs for an hour deletes nothing by date, so the file also has a largest size (`daysMost`): the first day after today goes, or else the oldest.
- **The file is written when a day ends, not each minute.** Until then `state.json` has the day, and a start enters it again, keeping the larger counts.
- **Sometimes the file holds the running day itself** (`ownTo`): while the clock is behind `state.json`'s day, on a day `state.json` was lost, and for a day only this file had when the host died. Until that day is over the file is written at each save, and `state.json`'s day is not taken. Otherwise the traffic of many days could stand on one.
- A file that cannot be read, is damaged or is a newer host's is treated as the months' file is.

**Not covered:** days that end while the file cannot be read are only in memory, and a restart loses them. If the file is damaged or missing while the clock is behind, one bar can hold the traffic of many days. What an older host counted is only in the chart for the day it last ran on. A change of time zone can make a day longer or shorter.

## Soak checker method

The checker (`snowflake/host/soak`) asks whether anything climbs steadily after the first hour. The numbers go up and down with the people connected and with Go's garbage collector. For each number, and each process the program ran as:

1. Leave out the process's first hour (`-settle`), counted from the run's start for the first process and from its first reading for a later one.
2. Cut the rest into whole cycles of an hour, counted from the run's start. Each then holds the same mix of busy, quiet, silent and down. A block needs at least three readings.
3. A block's value is its lowest reading. People and garbage lift a reading; what has leaked is still there at the lowest.
4. The trend is the Theil-Sen slope, the median of the slopes between every two blocks. One odd block cannot move it.
5. A number climbs steadily only when all of these hold:
   - the Mann-Kendall test says the floors rise: z of at least 2.33, about 1 chance in 100 for a random order;
   - the slope is at least the number's limit a day, and at least half of it over the later half, since a step that happened once is not a climb;
   - the rise is at least the number's smallest rise, so that a short run is not judged by noise scaled up to a day.

Six blocks are needed, so a verdict takes seven hours of one process. Anything shorter is "too short to say", never "steady".

## Handles over many runs

`TestVerifyRestartCycles` (`verify_test.go`) starts and stops the library many times and asks whether each run leaves something behind.

- **Handles.** The count also rises in steps without a leak: Go keeps every OS thread it starts, and some handles are made once and kept. So the bar is on the trend, the least-squares slope over the runs: under 0.5 a run, halfway between no leak and the smallest one. With at most 50 runs in a process (`maxRunsPerProcess`), that is fewer than 25 handles before the host starts afresh.
- **Goroutines.** The library itself leaves one a run, its bytes logger. So the bar is 1.5 a run.

## Speed limit

Windows' own limit (a QoS policy) is not there on every edition, needs an administrator, and holds only what a program sends. The host holds back what it relays by itself (`ratelimit.go`).

- **Where.** On the connections to the bridge, where the traffic is already counted. Everything relayed passes there once in each direction and leaves the PC once, so one budget for both directions limits what the PC sends, the scarce side of most home connections. The library is unchanged.
- **How.** Each piece takes the next place in one line, measured in bytes, and passes once the line has moved that far. A person has at most one piece waiting in each direction, so one who asks for much waits like everybody else. Unused budget is kept for 50 ms, or 16 KB where that is more. A wait that ends early keeps its place, so the others may wait once for a piece that never went. Reading more slowly makes TCP slow the bridge down; writing more slowly holds back the person's data channel.
- **What counts.** The bytes to and from the bridge, and 150 bytes for each started 1200 for the headers the network adds. That covers a full packet over IPv6, whose headers are 113 bytes, and a little more over IPv4; the rest is for the receipts. Data alone therefore moved at 85 to 91 % of the limit, in tests with real connections on this PC at 1, 10 and 100 Mbit/s, IPv4 and IPv6, plain and TLS.
- **Small messages can go faster.** Inside TLS the program cannot see how many messages the bridge's data holds, and each goes on with headers of its own. Measured on loopback with real WebRTC, what left the PC was within 3 % of the limit for messages of 300 bytes and more, 1.3 times it at 60 bytes and 3 times it at 10. Only a bridge can send streams of those, and the program connects only to bridges that the library allows.
- **What is not held:** the broker polls, the NAT check, the check of the relay, and setting up a person's connection with its first 16 KB (`rateSetup`). A slow answer there would look like a fault. Those 16 KB take their place in the line without waiting, so the limit holds. Data sent again after a loss is not seen.
- **A small limit with many people.** A person's Snowflake leaves a proxy it has heard nothing from for 20 seconds, and the library closes a connection with nothing to pass on for 30. At 1 Mbit/s with 200 people busy both ways, a turn for everybody takes up to about 11. So waiting alone drops nobody, but it is slow for all of them.
- **A change** holds at once, also for pieces that wait already. No run is restarted.

## Data cap and totals

The library reports traffic every 10 seconds, with the connections that ended. The host adds the bridge's side, counts in bytes and keeps KB rounded up. What the rounding counted early comes off the next report. So the totals are never less than what was counted, and over by less than 1 KB.

**A period moves forward only,** with the one exception below. While the clock is behind, traffic keeps counting into the saved period and day. A PC with an empty clock battery starts with an old date and is put right later: if the totals followed the clock back, the month would start again at the correction, and the limit with it. A change of time zone does not end a period either: its start is compared by its day (`periodDay`), and becomes that day's midnight in the new zone.

**In every doubt the limit holds.** Going over a person's data allowance costs money, and sharing that waits too long does not.

### A clock that was ahead

(`clockback.go`, sgc-labs/PuddleJumper#318.) Put right, such a clock leaves the saved period in the future, and a used-up limit would pause sharing for months. A clock that is behind looks the same at that moment. The jump tells them apart: a clock that was ahead has skipped dates, and goes back by no more than it skipped. An empty battery goes back by years, with nothing skipped.

- The largest skip is kept in `past-days.json` as its two dates, until a month begins in its turn. A PC that was off for a day or more skips dates too. A skip that starts before 2026 is not kept: that is a clock that started at its maker's date.
- The clock must be behind the totals by no more than the skip and a day, not before the skip's first date, and for two days (`clockWait`). Two, because the first and the last time zone are 26 hours apart and every account may change the zone. If `state.json`'s day has moved since the wait began, the wait starts anew.
- The wait is measured by the clock that is in doubt. So the date of the last look is kept too: when the clock is more than a day past it, the dates between do not count, and at least 27 hours are still to come (`clockWaitLeft`). That goes for a second wrong date, and after days in which the PC was off.
- A second jump ahead during the wait, into another month, is measured from the last date seen.
- Then the month in which the clock was put right gets everything: the running period, and every past month that the jump ended too early or that was counted under wrong dates. When a month has begun meanwhile, it gets what its own days have, and the month before keeps the rest. What `state.json` counted since then and the days lack is added to both. That happens when `past-days.json` could not be written and the service started again, and the sum can be too high or too low.
- All three files are needed. While one cannot be read, or is a newer host's, nothing is followed.
- `state.json` is written first here, since the limit needs nothing of the others once it is there. If the power goes just then and a month has begun meanwhile, the past month before it lacks what was counted after the jump.

**Not covered:**
- A jump into another month starts that month, and the limit with it, until two days after the clock is put right. Nothing on the PC says that the date is wrong.
- These wait for their date, which can be months: totals first made while the clock was ahead, or already ahead when host version 7 first runs; two jumps with no right date between them; a clock put right in two steps, days apart; a date moved ahead one day at a time; a PC that never has two looks, on two dates in a row, that are 27 hours apart; and a wrong clock that went on into another month. Raising the limit enough, or setting `CapGB=0`, starts sharing at once.
- Two more take longer than they need: a second jump within the same wrong month, and a `past-days.json` that cannot be written on a PC that is off each night.
- A PC that was off for some days, also during a wait, and whose clock then goes back by no more than that and stays there for two days, is taken for one that was ahead. If a month has begun between the two dates, it starts at zero once more. Setting the clock takes an administrator, who can change the limit as well. If the clock was behind before those days off too, and a month began in them, they count from the date it showed.
- A second wrong date that itself stays for the 27 hours is taken as right, and the month it shows starts, with the limit. The dates it skipped are kept (`gapFrom`, `gapTo`), so the totals come back from it as from the first.
- A step to the next date counts as time that has passed. A clock that is a day ahead can end the wait up to a day early, and at the end of a month the next one begins that much early.
- A second jump to the very day after the first wrong one, on the 1st, looks like a month that began in its turn. The totals wait for that date.
- Every change of the time zone back and forth can start the wait anew, so any account can keep the totals from following. The limit holds meanwhile.
- A damaged `past-months.json` takes with it what the month had before the jump. A damaged `past-days.json` takes the skip, so nothing follows.
- The wrong date comes a second time, now as the real one. If `past-days.json` could not be written from the follow until that day, an old wait counts on that day, but for its last 27 hours.
- Dates of the wrong clock that fall into a month that has begun meanwhile are counted to it, so its count can be too high.

### Totals that are lost

(sgc-labs/PuddleJumper#317.) Counting from zero would give a person with a data limit a second month's worth, and their provider may charge for it. So with a limit set, or after a settings reset, sharing waits until a person starts it. Without a limit it goes on.

- The state is `paused_totals` and not `paused_cap`, since the limit is not known to be reached.
- The wait is kept in the file for a person's stop. Older hosts and the helper know that file, so sharing also stays stopped after an update is undone or an older version is put back.
- The stop is written first and read back. Then the new totals are written in full under a passing name, and only then is the damaged file put aside as `state.json.bad`. If the host dies before that, the next start finds the damage again. The other order could lose the wait.
- The damaged file is kept because a person may still read their numbers out of it. A newer host's file is left in its place, so that the newer version finds it again. A file over 64 KB is not read and counts as damaged. So does one with a date or a count that cannot be true.

**Not covered:** a `state.json` that is deleted cannot be told from a first start. Numbers that are wrong but could be true are taken as they are.

### Totals that cannot be saved

The next process counts from the last save, so what is shared after it could be shared again under the same limit. One failed save says nothing: a scanner holds the file for a moment, and the next try is a minute later. After five minutes without one (`unsavedMost`), and with a limit set, sharing waits, and goes on at the first save that works. While it waits, the host does not end itself to be started anew, for the count is in its memory only. A restart in that time loses it, and the new process shares for up to six minutes before it waits too.

### A new start day

A new `CapDay` moves the period's start and keeps its traffic, whether it changes while the host runs or while it is stopped. The start never goes before that of the period, for the new day, that holds the last day counted. So a clock that is behind cannot move the period back to its own date, where the correction would start it again and release the limit.

## When counting began

The app says "since" the later of the period's start and the time these totals were first made. Without that time it would name a day before anything was counted.

- It is in `totals-since.json` and never in `state.json`: an older host that runs over this host's totals would refuse a new field, and start the count, and the limit with it, at zero.
- It is set only when the host makes new totals, and never changed. The old file is deleted first, then `state.json` is written, then the new file, so a step that fails leaves no time and not a wrong one. An old file that cannot be deleted is tried again at each save, before `state.json` is written (`dropSince`). Until that works it stands beside the new totals, so a start after a run in which every try failed can give its time.
- At a start it is used only if the totals can be the ones it describes (`sinceMatches`): their day is not before the day it names, and their period starts no earlier than the one that held that day. Otherwise it is deleted. Left there, it could match later totals that have nothing to do with it.
- A file that cannot be read just then gives no time and stays. One that is missing or not in the exact form gives none either. None is guessed.
- While the clock is before the time, none is given; it comes back once the clock has passed it.

**Not covered:** a clock that was ahead when the totals were made gives a time later than counting began. And when an older host makes new totals itself while this file stays, the time is earlier than counting began. The app then still names no day before the period's start, and the limit counts from `state.json` alone.
