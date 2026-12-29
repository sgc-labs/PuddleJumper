<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# What Puddle Jumper does with administrator rights

The app itself does not need them; a copy started with them tries to start again without ([The app at start](packaging-puddle-jumper.md#the-app-at-start)). Its helper has them, for one job at a time. How the two talk, who checks whom and what is still open is in the shared library's page, `lib/sgc-shared/docs/elevated-helper.md`. This page is about the jobs, which are in `PuddleJumper.Core`.

Puddle Jumper's helper has two ways in without the app at the other end, `--remove-for-uninstall` and `--ready-for-install`. Only Windows Installer uses them. Everything else comes from a button and Windows' own prompt.

## The jobs
Each has its checks first. A check that refuses changes nothing. A request with anything but the arguments named here is refused.

- `snowflake-install`: makes sharing right, whatever is there ("Setting up, and putting right"). `userSid`, the account that pressed **Start sharing**, and with it `openSettings`, both optional.
- `snowflake-settings`: changes the settings. `userSid`, and any of `capacity`, `capGB`, `capDay`, `capSpread`, `rateMbit`, `pauseOnBattery`, `pauseOnMetered`, `enabled`, `keepLogs`, `deleteLogs`, and `afterReset` (only with `capGB`). It asks the running program to read them, and counts it done only when the status page shows the new file's SHA-256 without the service's process having changed. Sharing that is not running reads them at its next start. Turning sharing off stops the service and its start with Windows. It never touches the country lists.
  - **The speed limit and the pause on metered connections** are lines that an older sharing program refuses, with the whole file. A new pause is written only for a program known to read it, and a new speed limit only for the program this version came with; else `not-this-proxy`. A line that is already there stays.
  - **`keepLogs`** covers the program's log, its crash log and the helper's log. It is on unless turned off.
  - **`deleteLogs`** is accepted only together with `keepLogs: false`. It deletes the program's log and crash log, with their older copies, and the helper's log. The totals stay. The logs go last, once the program has let go of them, through handles that follow no link, and nothing else in the folder is touched. When a file is still held after six tries, the steps before it are put back, so logs are kept again until the same button is pressed again.
- `snowflake-geoip`: adds the country lists, or a newer pair ([`geoip-lists.md`](geoip-lists.md)). `userSid`, and nothing else. With no usable pair to be had it refuses with `lists-missing` and changes nothing. When a usable pair is in place, one that is the same, older, or whose age cannot be told is left out, and that counts as done. Running sharing is stopped and started again, and the people connected are dropped. Sharing the person had stopped comes up stopped, but an earlier program shares for up to 30 seconds first. Sharing that is not running is not started.
- Removal is not on this list. Only the installer's removal runs it ("Removal").

**Whose sharing it is.** Settings and country lists may be changed only by the one account named in the service's own rules; otherwise one administrator could change how much another person's sharing sends. One exception: while sharing waits after its settings were reset, any administrator may make the save that ends the wait. Everyone signed in may start and stop sharing, and that never counts as being named. In Windows' terms they may start, pause and continue the service, and not stop, change or delete it. `snowflake-install` needs no such check. Of settings that can be read it changes only three: **Start sharing** switches sharing on where it was switched off, the country lists are turned on when the program is replaced, and an earlier version's speed limit in Windows moves into the settings. The removal asks nobody whose sharing it is.

**Is it Puddle Jumper's at all?** Chappa'ai's old script sets up sharing with the same service name and folder. So every job asks for proof and otherwise refuses. Either of the first two points proves it, and the last two must hold every time:

- The folder's `sgc-setup.txt` must name this service, `kind=snowflake`, and have exactly one `app=` line, which is `app=PuddleJumper`. A file that is there but cannot be read, is over 4 KB or could be changed by others refuses; it is never taken for a missing one.
- The service's own key has the value `SgcApp` = `PuddleJumper`, written right after the service is made. Windows deletes it with the service. Only administrators and SYSTEM can write it. It proves whose the service is when the folder is gone or empty. A folder with files in it is never proved by it, except for a settings change, the country lists or a repair where `sgc-setup.txt` has no `app=` line at all.
- A record that names another app refuses, whatever the file says.
- The service must run exactly this folder's program, and the folder must be one that only administrators can change, all the way up.

Left alone for want of proof: a service from before 0.9.1, or from one cut short between making the service and writing the value, whose folder is gone; and a folder with files but no `sgc-setup.txt`.

## Setting up, and putting right
Two things may start it: the installer, once an install or an update has succeeded, and a person who presses **Start sharing** when something must be put right, or **Update sharing**, and says yes to Windows' prompt. The app never starts it by itself. The reasons are in [`packaging-puddle-jumper.md`](packaging-puddle-jumper.md), "An upgrade and the sharing program".

It looks at the PC and does the one thing that fits:

| What it finds | What it does |
|---|---|
| No service | Sets sharing up with the starting settings and leaves it stopped. A folder of ours left from before is cleared first; its settings, speed limit and totals are kept when they can be read |
| A service of ours whose folder is gone or empty, whose making was cut short, or whose data folder holds something the sharing program does not leave there | Takes it away and sets sharing up again |
| Settings that are gone or cannot be understood | Writes them again with what could be read. Only behind **Start sharing**, never from the installer. When a data limit may have been lost, sharing then waits for the person |
| A service and a folder of ours | Puts the pinned program in place if another is there, sets the permissions this version uses, and adds a missing home network rule. Sharing that was on stays on, and sharing that was stopped stays stopped |
| Anything not proved ours | Refuses |

- Every check that can refuse runs before anything is taken away. A run that fails after that says it could not be finished, and the same button finishes it. What is to be kept is first written to `ProgramData\SGC Labs\Snowflake.kept`, which only administrators and SYSTEM can read, and which goes once the new sharing holds it.
- Another Snowflake proxy on the PC refuses setting up, and so does a list of services that cannot be read (`could-not-check-pc`). Neither stops putting right sharing that is there. A Tor bridge refuses nothing: the app asks about Tor before sharing starts.
- The status page keeps off the ports that Tor relays and other proxies use, except one named only in Tor's `torrc-defaults`, which is not seen unless Tor is listening on it. The installer's run opens no other program's settings, so it does not know those ports.
- **Who may read the folder:** administrators, SYSTEM, the service, and one person. That is the person already in the service's rules, also when sharing is made again. `userSid` counts only when the rules name nobody, or more than one, and not under administrator protection. After a run that was cut short, the person is taken from `Snowflake.kept` or from the folder's own rules. Rules that cannot be read end the run with nothing changed. A run that fails after the folders were opened to a first account closes them again.
- `openSettings` is for **Settings** pressed where no account can see them yet. It sets nothing up, writes no damaged settings again and switches nothing on. It does what the row for a service and a folder of ours says, and names the person. Another person already there, administrator protection, or a run from the installer ends it with nothing changed.
- An empty folder that another account made under our name in `ProgramData` is replaced. One with anything in it is never touched.

### Replacing the sharing program
An update brings a new `sgc-snowflake.exe`, and the one in use is a copy in `ProgramData\SGC Labs\Snowflake`. The copy that comes with the app must be the pinned one (`SnowflakeOperations.PinnedExeSha256`), in an install only administrators can change. It refuses while the service is starting or stopping. When the settings cannot be read, the installer's run leaves the old program and the settings as they are.

1. The service is stopped. The people connected at that moment move to another volunteer.
2. The new program is written beside the old one as `.new` and read back. The old one is renamed to `.old`, and the new one takes its name.
3. The service is started and must answer on its status page within 30 seconds. Only then does `.old` go.

The program keeps its name and path, so the service's command line, its start type, the totals and the home network rule are not touched. A service that lost its settings in Windows gets its delayed start and its own identity back. Sharing the person had stopped is replaced and left stopped; its stop is on file (`data\stopped`) before the new program can start. Sharing that is not running is replaced, also when it is disabled, and the new program is not tested until its next start. Sharing that runs while it is switched off in Windows is refused by the installer's run.

**When a step fails,** everything but repairs is put back, newest first, and the old program is started again. Folders it closed to others stay closed, and the `SgcApp` value stays. Sharing the person had stopped is left not running, because an earlier program may share as soon as it starts.

**When the run is cut short** (a power cut), the next one goes on from what it finds:

- Only `.new` beside the old program: it is written again.
- No program, and `.old` there: `.old` gets its name back first. The service is not started.
- The new program with `.old` beside it: this counts as up to date, and `.old` (up to 64 MB) stays until the next change of the program, the removal, or a later run that finds sharing running and answering.
- The service stopped and nothing else changed: nothing shows that a run was cut short, so it stays stopped until someone presses **Start sharing**.
- The earlier program still running under its `.old` name: the run sees that the file is in use, and stops it.

**When the program is gone,** as after an antivirus took it, and there is no `.old`, the pinned copy is put back. It stays even if sharing does not answer afterwards. A service that was not running is not started.

What the app shows for each state, without administrator rights, is in `SharingProgramUpdate`. It opens the file by path and not by handle, so a name swapped for a link in between would be read through. It writes nothing, and the helper checks again by handle.

### Rules in Windows
- **Home network rule.** One outbound block rule in Windows Firewall, `SgcLabs-<service>-HomeNetwork`, keeps the sharing program off the PC's own network and the private ranges (`SnowflakeProxy.HomeNetworkAddresses`). When sharing is set up, a rule of that name for another program, or for every program, refuses with `name-in-use`. For sharing that is already there it is left alone, and that sharing then has no rule of its own. With Windows Firewall off, or a policy that ignores rules made on the PC, the rule does nothing. A firewall that does not answer refuses the run before anything is changed. The removal takes the rule only when it is for this program, and a firewall that fails never holds a removal up: the rule then stays, for a program that is gone.
- **Speed limit.** The sharing program holds it. An earlier version used a rule in Windows. Its number moves into the settings (the lower of the two is kept), and the rule goes only once the running program reports the same number. Until then both stay, the lower one holds, and the next run tries again. On Windows Home such a rule never did anything: it is taken away and the limit starts at none. Only the path and the rate of such a rule are read and put back, so other conditions someone added to it would be lost if a run is undone. A rule for another program is never touched.
- **The key for the hourly numbers.** `Parameters` under the service's key. Every account may read it. The service may write values there, but make no keys, so it cannot plant a link, and it cannot change the permissions. When it cannot be made the run goes on, and other accounts see no numbers. Windows deletes it with the service.

### Files that are rewritten
The settings file and the country lists are written to `<name>.new`, flushed, read back and then renamed over the old one (`WriteThenRename`). A cut at any moment leaves the old file or the new one, whole. The rename is tried up to five times, a tenth of a second apart, because the sharing program has its settings file open while it reads it: once when it starts and once when the app asks it to read them again, never on a timer. `SnowflakeSourcesPinTests` fails if that changes. Another program that holds the file, such as a virus scanner, makes the change fail with the old file untouched. The two country lists are written one after the other, so a cut between them leaves one new and one old; the app then offers the update again.

A `state.json` that the program cannot read stops it from starting, so totals are never written over with zeros. Windows starts it again a minute later.

## Removal
Only a complete removal of Puddle Jumper runs it, as SYSTEM, for whoever set sharing up. The MSI's rows are in [`packaging-puddle-jumper.md`](packaging-puddle-jumper.md), "Uninstall and the proxy".

- After the checks above, the service is switched off, stopped and deleted. If it cannot be, nothing else is touched: with the folder gone and the service still there, any account could make that folder again and have the service run a program of its own. A service that carries the `SgcApp` value and cannot be deleted starts as before; one without it stays switched off.
- Once the service is gone, each of the rest is done whatever became of the one before: the folder, `Snowflake.kept`, the empty folder above it, the home network rule, the event log source when it is its own, and an earlier version's speed limit. In the folder `sgc-setup.txt` goes last, so a removal cut short leaves either that file or an empty folder, and the next one can finish.
- The folder above stays when anything else is in it, when others can change it, or when it is a link. A rule for another program stays.
- An empty folder with no `sgc-setup.txt` is taken only with the `SgcApp` proof on the service.
- When Windows still holds a deleted service (error 1072), it counts as deleted. Setting sharing up again then says that one is there, until the program holding it lets go or the PC restarts.
- The support log goes with a complete removal, unless the helper ran out of time or did not get the lock, and is kept by an update, except one from the 0.8.0 beta, whose own removal deletes the whole install folder.

## Getting ready at the install
The installer runs `snowflake-install` once everything else has succeeded, for a first install and for an update. It leaves sharing as it was, or set up and stopped. The account on the command line counts only for sharing that this run sets up. What it could not do is left for **Start sharing**, and the install succeeds either way.

## What the saved log file holds
**Save a log file** in About writes what the helper did ("Support log" in the shared page) and a part on the sharing program (`SharingRecord`), and sends nothing. It is read as the person, with no prompt. That part says:

- what Windows says of the service, and whether Windows Firewall's setting makes the home network rule work;
- what the status page says: its state in words, and how often sharing started;
- from the program's log, how often and how it started, stopped or ended. Only the program's own fixed lines are counted, and none is copied;
- whether there is a crash log and when it last changed. The app cannot open it.

Every line is a number, a time or a phrase from a fixed list, so it holds no folder, name or address. Another account than the one named in the service's rules cannot read the program's log, and the file says so. With logs turned off, the logs are not read; if the helper's log is empty too, no file is made.

## What was run, and what was not
- **The administrator tests** ran on Windows 10 (19045) and Windows 11 (26300) test machines on 21 Dec 2026, on commit `455dffe`: 1,671 passed, 8 skipped by design, none failed, on each. The test that sets up, changes and removes the real sharing program passed on both on 19 Dec 2026. GitHub runs the others at every build and skips that one.
- **In a Windows 11 test machine** with the real service, the program in use was changed by one byte and put right from the app's button of that time. The settings were kept and sharing ran again. Windows' prompt was off in that machine for this run, so its question was not seen. The removal from Windows' list of apps and a quiet `/x /qn` removed everything, and an update and a repair did not run it.
- **Not run:** a replacement that fails or is cut short with the real service; the totals compared before and after; a paused sharing, or a stopped and disabled service; the check for the country lists in a real install, and its button through the real helper; that the real sharing program loads the two lists and counts a country; that an update keeps the support log; Windows' own save box for the log file.

Before each release the list in [`packaging-puddle-jumper.md`](packaging-puddle-jumper.md), "Still to run in the virtual machines", is run on the exact setup program.
