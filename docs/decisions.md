# Decisions

Puddle Jumper's own design and architecture decisions, newest first: what was decided, and why. The family's are in `lib/sgc-shared/docs/decisions.md`. A decision is changed only by a newer one. One that has been replaced is taken out; git keeps the full text of every entry.

## Sharing

**The setup program puts sharing in place; the app only starts and stops it** (22 Dec 2026, #278).
- The setup program runs the helper, which does the whole job in one reviewed order, with an undo for each step. Windows Installer's own service tables cannot make the service's restricted identity, its rules or the folder's.
- It runs as a commit custom action, so only after the rest of the install has succeeded. It runs on a first install or an update, never on a repair.
- Its failure never fails the install. **Start sharing** then wears the shield and puts it right.

**Nothing is shared until Start sharing is pressed** (22 Dec 2026, #278). The service is left running with a stop on file, put there before Windows is told to start it by itself. An update leaves sharing on or stopped, as it found it.

**Every account signed in at the PC may start and stop sharing** (22 Dec 2026, #278).
- One rule on the service gives the Interactive group start, pause and continue, and no right on any file.
- One account still sees the numbers and settings: the one already named, or the one that approved a first install and is signed in. A silent install as the system names nobody, and neither does an administrator's password typed at another person's desk.
- With none named, sharing works, and the first administrator to press **Settings** and approve Windows' prompt becomes that account. Nobody already named is replaced.
- So anyone signed in can start sharing that another person stopped. Off for everyone is the service switched off in Windows, or Puddle Jumper removed.

**A stop stays off** (22 Dec 2026, #278). The sharing program keeps the stop itself, as the file `data\stopped` (`docs\proxy-host-facts.md`). Every doubt is read as stopped. The other ways do not work: changing the service's start type needs an administrator each time, a control code of our own is open to every local account, and the app may not write in the data folder.

**What sharing does is on the window before the first start, not in a question** (22 Dec 2026, #278). A window after the button would ask for the same press twice.

**Start sharing never drops a data limit silently** (22 Dec 2026, #278). Damaged settings are written again with every one that can still be read, and the totals are kept. When the limit cannot be read, sharing waits and the window says the settings were reset. When sharing has to be made again, what is kept waits in a file beside its folder until the new one holds it. A folder with no service, no settings and no sharing program is what a removal left because a file in it was held. Nothing is lost there, so sharing is set up as for the first time.

**After a settings reset, sharing waits until the settings are saved** (23 Dec 2026, #278). A data limit may be gone, and only a look at the settings can tell. The sharing program itself refuses to start until then, whichever account or window asks, because an older window or Windows' own tools can ask too. It reads the stop at each start, so no restart is needed after the save. Where the program cannot tell whether the stop says so, it counts as one that may not be ended.

Any administrator of the PC may save then, because the one account named for sharing may be a standard one, or somebody's who never signs in, and nobody could end the wait. A save with nothing changed counts. It has to come from a window that showed the reset, and it says the data limit that window showed: one opened before the reset sends only what was changed in it, and a limit that is gone would go unseen. When the limit is lost, the repair puts the new sharing program in place before it writes the settings, because one from before 0.9.2 knows nothing of the wait and would share with no limit if the repair were cut short. Saving starts nothing. No repair, update or setup ends the wait, and sharing that has to be made again goes on waiting. A record of what was kept that cannot be read counts as a reset, because a limit may have been in it.

**An undone change leaves stopped sharing stopped** (17 Dec 2026). When a change is undone and the status page does not answer afterwards, the helper pauses it again, or else stops the service, and the failure says which.

**No Countries card in Settings** (30 Dec 2026, #347). The lists ship with the app and go in when sharing is set up or its program is replaced, so the helper has one job fewer to do as administrator. The cost: newer lists, or a repair of damaged ones, wait for the next new sharing program.

**The country lists ship inside the install, unchanged, under CC BY-SA 4.0** (2 Dec 2026, `docs\geoip-lists.md`). Nothing elevated touches the network.

**The sharing service belongs to neither app, so its names are SGC Labs'** (5 Dec 2026). The service is `SgcSnowflake`, its folder `ProgramData\SGC Labs\Snowflake` and its program `sgc-snowflake.exe`. Chappa'ai's old script could set up the same one.

## Who can see what

**The status page is read only from the sharing service's own process, with a key that is new at every start** (17 and 19 Dec 2026). What each side checks is in `docs/proxy-host-facts.md`, "Where and how".
- The key goes in a header (`Authorization: Bearer`, RFC 6750, section 2.1) and not in the address, so it is in no address and no log line. A wrong host name, a missing key and a wrong key get the same 403.
- The program's socket is left without `SO_EXCLUSIVEADDRUSE`. Windows already refuses a second account a bind to the same specific address and port, and Go sets no `SO_REUSEADDR` on Windows (Microsoft Learn, "Using SO_REUSEADDR and SO_EXCLUSIVEADDRUSE"). The check of the process is what tells the app's reading from another listener's.

**Every account may see how many connections there were and how much was passed on, today and this month, and whether the Tor Project's servers answered** (23 Dec 2026, #293).
- Nothing else is opened to them: not the folder, the settings, the logs or the status page, and not how near a limit is. Two settings can be read from the numbers: the day the month starts on, and a data limit once it is reached, because the numbers then stand still just above it.
- The app shows them only while sharing is on. The number of people connected now is left out: read again and again, it would show when somebody was helped.
- The sharing program writes the numbers to one registry value of its own service. A file would need its own folder with its own rights beside the closed one, and a rename for each write. A registry value is replaced in one call, Windows removes it with the service, and its key can be opened for writing to this one service and no other.
- Why sharing waits is a second value there, one of two fixed words: a settings reset or lost totals. Without it, an account that cannot read the stop would see only that sharing is stopped. It is shown only while the service is paused, and nothing is decided by it.
- It is written once an hour, on the hour. A number that changed as people came and went would tell anyone signed in when somebody connected. So does a write at a start or a wake, which is why there is none.
- The servers are named because an account that cannot read the status page otherwise sees "Sharing" while nothing can get through. Only the state at the hour is written, and a server counts as failed after a minute, not at the first try.
- **Known gaps.** The value does not name the servers when one fails while people are connected, and it can say for up to a day that they answer after the relay is gone, because the relay is checked at a run's start and then once a day. On a day, or in a month, with one connection, everyone can see that there was one. Whoever reads the numbers every hour sees in which hour a connection ended. For up to an hour after a start or a wake there are no fresh numbers.

**Only the account named for sharing may read its folder** (17 Dec 2026). The logs and totals are that account's business. Administrators and SYSTEM have full control and the service gets what it needs (`SnowflakeLayoutRights.RootSddl`, `DataSddl`). Sharing set up by 0.9.0, which let every account read, gets the same rights at its first update, in the first step after the checks.

## Removing

**A removal takes only sharing proven to be Puddle Jumper's** (19 Dec 2026). Chappa'ai's old script could set up the same Snowflake service and folder.
- What counts as proof is in `docs/elevated-operations.md`, "Is it Puddle Jumper's at all?". The helper leaves anything else as it is.
- The trade-off: a folder whose proof file a cut-short setup left unfinished is refused too.

**An uninstall does not leave sharing on with no app to stop it** (22 Dec 2026). After the helper, Windows Installer's own `ServiceControl` step stops and deletes the service, and the removal fails if it cannot.
- That step cannot read `sgc-setup.txt`. It goes by the service's own key, which only administrators can write: `SgcApp` is `PuddleJumper` and the command line runs our program.
- **Known gaps.** The step reads whose the service is when the removal starts, so it misses a service that another helper is making just then. Sharing that 0.9.0 set up has no `SgcApp` until an update adds it, so only the helper removes it. A removal that fails or is cancelled right after Windows deleted the service puts it back bare, without `SgcApp` and its own identity. It cannot share until Start sharing or an update puts that right; the next removal then needs the helper, which a repair puts back. With its folder gone too, nothing proves whose it is, and it is left alone.
- **Rejected:** a removal that asks for a repair first when the helper's file is gone; a second program carried in the MSI.

**A sharing program that does not stop is ended** (30 Dec 2026). It serves people it does not know, so an update, a repair or a removal cannot count on it to obey.
- It has 40 seconds to stop by itself, 20 at a removal. Then its own process is ended, and every other that carries the service's own identity, whatever its program. Its own is known by the number Windows gives, asked while it runs, before and after it is opened; the identity of the others is read from the handle that ends them.
- An update never switches the service off. One started meanwhile is a fresh one, from a file that only administrators can change.
- Where something is still there, nothing is replaced and the person is asked to choose **Restart**: with fast startup, a shutdown keeps services as they were.
- **Setup and a removal cannot end the service's own process,** only its children. They run under Windows Installer, whose processes do not have the right to debug programs (tried on Windows 10 and 11). While it still runs, an update leaves the old program, and the app offers to replace it, with an administrator's rights. Sharing is not started again beside it, so it can stay stopped. A removal fails and asks for a restart. **Rejected:** taking ownership of the process to end it, a new power at the most sensitive place for a rare case.
- **A program that does not answer a setup, an update or a removal is asked once, then waited for.** Windows gives up on the answer after 30 seconds and calls the service stopped, though the program is still there. In a test machine the program ended about 30 seconds later, each time; Microsoft does not document that part. Another stop puts that moment off. So the helper looks for the program itself, not for what Windows says of the service, and a removal may take two minutes.
- **Known gaps.** A child is not seen when Windows does not show its token and it runs from another folder, when a policy takes the right to debug programs from administrators, or when Windows put the service back without its own identity. A program of another service that was handed a file is not seen either. When Windows says a program has stopped and it still runs after that minute, Windows can finish a removal without it: it runs on until Windows restarts, and its folder stays, which setup's last page names. The home network rule, the event source, the start at sign-in and the person's own settings stay too, and nothing says so. The same can happen when the helper is refused or cut short. Up to a minute of totals is lost when a program is ended. An update also ends one that Windows still shows as starting or stopping after more than a minute, and starts sharing again even if an administrator was stopping it. When setup's update has put the new program in place and that one does not answer from its start, putting the old one back can take longer than setup waits (5 minutes): the new program then stays, with the old file beside it.

**A complete removal takes the app's own registry values with it** (15 Dec 2026). A value nobody can see is not something a person agreed to keep.
- The elevated step deletes them, and the sign-in entry, for every account signed in at the time (`PersonalValues`). It writes nothing there.
- An account that is not signed in keeps its values. An update and a repair do not touch them.

**A stopped or failed removal's page never says that nothing was changed** (10, 13 and 19 Dec 2026). Sharing may already be gone by then. A stopped one says "Sharing may be off.", a failed one "Sharing may be on.", with "Open Puddle Jumper"; a failed one also has "Try again". The exception is a removal whose package never ran, after a "no" to Windows or where Windows refuses outright (error 1260): nothing was changed.

**When Windows' removal cannot be started from Settings, the notice offers "Open installed apps"** (13 Dec 2026). The button is left out when opening that list is what failed.

**An update keeps the support log** (14 Dec 2026). The pack holds the MSI to it (`tools/PjPack/SupportLogKept.cs`). An update from a version whose own removal row named every file still loses the log, and so does an update from the 0.8.0 beta.

## The app

**What's new is read from the changelog built into the program, and offered once after an update** (22 Dec 2026, #266). `CHANGELOG.md` is a resource of the app, so About can never say something the changelog does not. About's closed **What's new** has the **Added** lines of the running version and a link to all changes. After an update the main window says "Updated to 0.9.x." in its notice strip, with **What's new** and **Hide**.
- An update that added nothing has the note too. What's new is in it, and in About, only when the version added something.
- The window does not grow for it (#282, #290). While something is wrong with sharing the note waits. It never takes the main button's place or the keyboard.
- An update is told from a new install by `VersionSeen`, the last version the person has seen started, in `HKCU\Software\SGC Labs\Puddle Jumper`. With no such value nothing is shown: a new install, the same version installed again and an update from 0.9.1 or older look the same. A removal leaves the value of an account that is not signed in, so a newer version installed later counts as an update for that person: it is newer than the one they saw last.
- The version is written once the note has been on screen, so a start in the tray keeps it for when the window is opened. An older version put back over a newer one shows nothing.

**Telling people a newer version is out reads GitHub's Atom feed of releases** (15 Dec 2026). **Open the download page** goes to a fixed address (`RefusalFixes.DownloadPage`), never to a link from the answer.
- **Why the feed.** `releases/latest` leaves out pre-releases, and every 0.9.x is one. The API's list has them, but calls without a sign-in share 60 an hour between everyone behind one internet address (https://docs.github.com/en/rest/releases/releases, read 15 Dec 2026). The feed has pre-releases, is not under that limit and leaves drafts out.
- **Known gaps.** GitHub publishes no schema for the feed. A tag pushed without a release also shows in it, so for the minutes between the tag and the release the app could name a version whose page is not up yet.
- **When.** A random 5 minutes to 6 hours after each start, then every 20 to 28 hours, and when About's button is pressed. Nothing is kept between runs.
- **What is read.** Only tags of the form `puddle-jumper-v` and a version (`ReleaseVersion`), ordered by Semantic Versioning 2.0.0, section 11. An entry's id and link must name the same tag of this repository.
- **The request.** One GET with `User-Agent: PuddleJumper`: no cookies, no sign-in, no identifier. At most 3 redirects, to `https://github.com` only; at most 1 MB and 20 seconds; no document type and no outside files in the XML. A failed timed look says nothing.
- **The choice** is each person's own: off writes `CheckForNewVersions` = 0 in `HKCU\Software\SGC Labs\Puddle Jumper`. No setting for a whole PC was added; that waits for someone to ask.

**The app downloads its own update and starts its setup, after a click** (23 Dec 2026, sgc-labs/sgc-shared#165). Nobody pays for a download they did not ask for, no setup file waits on the disk, and a withdrawn release is not installed. The code and its reasons are the library's (`lib/sgc-shared/docs/decisions.md`, 23 Dec 2026). A copy that is not the installed one, or runs as administrator, gets the download page instead.
- **What is checked** proves that the file is the one we published on GitHub, the same one a person would get by hand. It does not protect against a taken-over GitHub account.
- **The API's limit** of 60 calls an hour is met only when a newer version is out. At the limit the app offers the download page.

**The installed copy removes the 0.8.0 beta's per-user copy at each start** (12 and 13 Dec 2026). The update's setup window removes it only for the person who ran it (`EarlierBetaLeftovers`).
- Only that exact layout goes, never through a link and never recursively. It does nothing as SYSTEM or with an administrator's full token.
- It runs from the very start, before the window and tray icon, on a worker thread. It keeps no marker: that would be a new file in the profile that needs removing in turn.
- Not covered: a person who opened the beta and never opens a later version keeps the small copy, which does nothing on its own.

**"Snowflake" may be used wherever it helps in descriptions; the app's name and title stay free of "Tor" and "Snowflake"**. They are the Tor Project's names, and the app is not made by it.

## The setup program

**The setup window's choices are under Options** (15 Dec 2026, #111). SignPath's privacy terms ask the installer to say what is sent and to offer to turn it off. A switch on the page itself was far too prominent for what it asks.
- What stands there is in `docs/design/puddle-jumper-design.md`, 11.9. There is no choice of folder.
- An update, a repair and a quiet or passive run neither show, read nor save a choice.
- A choice is saved only after the job succeeded.

**Nothing elevated writes a choice into another account's registry** (15 Dec 2026). A person could plant a registry link there.
- Setup writes a value itself only when it runs as the signed-in account without elevation. Otherwise it starts the installed app as that person, through the desktop's shell, with `--check-for-new-versions=` or `--start-at-sign-in=`. Turning on starting at sign-in always goes that way.
- When that cannot be done, the last page says to set it in Settings. When Windows will not say who is signed in, **Options** is not shown.
- The desktop shortcut is the MSI's, for everyone, and is remembered in `HKLM`.

**The setup program carries no .NET of its own; the app and the helper share one** (9 Dec 2026). The setup window is built for .NET Framework 4.8, which Windows 10 (1903 and later) and Windows 11 have. The setup program went from 154 MB to 61.1 MB.
- The helper, which runs as administrator, loads loose .NET files from the install folder. Only administrators can change that folder, `AdminOnly.CheckInstall` checks every file in it first, and both programs' runtime settings name the included .NET and no other.
- The .NET host reads options of its own from the front of a command line, and `--depsfile` could load `coreclr.dll` from a folder the person can write. So the launcher starts the helper only on a line it knows (`LauncherRefusesDotNetHostOptions`).
- The setup window has no heading levels for Narrator, which WPF on 4.8 lacks: an accepted limit (`DESIGN_SYSTEM.md`, section 13).

**The setup program checks for .NET Framework 4.8 itself** (9 and 10 Dec 2026, #130). .NET's own message cannot be switched off and would hold a quiet run open with nobody to answer.
- Without 4.8, an install, update or repair changes nothing and ends with 1654. A run with a window asks once whether to open Microsoft's page, with No as the default. A quiet or passive run shows nothing. A removal goes on without the window.
- The configuration names no 4.8 version, and the build and PjPack refuse one that does.
- Seen on Windows 10 version 1607, which has no 4.8, on 13 Dec 2026: it ended with 1654. Not tried on version 1809.

**Too old a Windows is refused by the setup engine** (14 Dec 2026). The 0.9.0 setup crashed after its "needs a newer Windows" page on Windows 7 SP1. The bundle now carries `Condition="WindowsBuildNumber >= 14393"`, which WiX checks before any window. Not tried on Windows 7, 8 or 8.1.

**Windows 10 22H2 stays, and the pages say plainly that Microsoft and .NET no longer support Windows 10 Home and Pro** (10 Dec 2026). The app was tested on it in a virtual machine, and the pages say that. They never say Windows 10 is supported. The setup does not check: it would turn away PCs that run the app.

**The MSI closes an open copy of the app before its files change, with WiX's `util:CloseApplication`** (10 Dec 2026, #139). An open copy hides in the tray, so nothing a person sees asks for it.
- One row for `PuddleJumper.App.exe` with `EndSessionMessage`, `TerminateProcess` and a 5 second `Timeout`. It asks as Windows does at sign-out, then ends what is left, in any session, on every install, update, repair and removal. Sharing is its own process and is not touched.
- **A second row that only waits** (24 Dec 2026, #321). WiX goes on as soon as it has ended a copy, and a file that copy still holds would ask for a restart, as it did in MALP. The row waits up to 10 seconds for every copy to be gone.
- **By name, on purpose.** `CloseApplication` takes a file name only. Any program of that name is ended, wherever it is, and every page says so. What is lost is at most unsaved Settings changes.
- **A quiet run ends the app too,** as Windows Installer itself does in a silent run (Microsoft Learn, "Using Windows Installer with Restart Manager").
- **Its place** is after `RemoveExistingProducts` and before `RemoveFiles` and `InstallFiles`. ICE63 forbids it earlier. The pack holds the MSI to all of this (`tools/PjPack/AppClose.cs`).
- **Its DLL** is loaded by Windows Installer from a temporary file, and a failure fails the run. Where a rule blocks that DLL, the install fails; the IT page says so.
- **Rejected:** placing it before `InstallInitialize` (cannot end a copy in another session); moving `RemoveExistingProducts` after `InstallExecute` (the beta's removal would delete the new files); suppressing ICE63; an answer in the setup window (cannot reach another session or a quiet run).

**The setup window also ends the app's open copies just before its package runs** (13 Dec 2026). The beta's package has no closing step, and Windows Installer removes it first. The MSI's step stays for copies the setup's account cannot end.

**0.9.0 and later replace the 0.8.0 beta in place, and sharing and its settings stay** (10 Dec 2026).
- The MSI has an upgrade code of its own and one more Upgrade row, for every version of the beta's code, `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`. The setup window counts the beta as an earlier version and shows the update page.
- The beta's own removal action does not run when another product removes it, so sharing, settings, logs and totals stay.
- The pack refuses an MSI without exactly that row (`ReleaseInspector`).

**An install, update or repair Windows refuses its permission does not ask for a restart** (12 Dec 2026). With error 1260 no package has run, and a restart does not change the PC's settings.

## Building and releasing

**Two lines of the sharing program are marked so that the Go checker passes them, for 0.9.4 only** (31 Dec 2026).
- Both are in `snowflake/host/since.go`: gosec G304 at the opening of the file, and errcheck at its closing. Neither is a fault: the path is the program's own, and a file that is only read loses nothing when its closing fails.
- A change to the code would make a new program, which needs its 26 hour run again. A mark leaves the program byte for byte the same.
- The next change to the program mends both lines and takes the marks out.

**An installer build carries no commit id in any program's version block** (21 Dec 2026, #271). Defender's machine-learning detection (`Trojan:Win32/Bearfoos.A!ml`) quarantined `PuddleJumper.Elevated.exe`, the shared Go launcher, in a release publish.
- The code was not the cause. The .NET SDK appends the commit id to the product version, and the launcher copies the helper's version block. The same sources were clean with no id, with their own id and with eight random ids, and quarantined with one other commit's. A given id always gave the same bytes and the same verdict.
- `Release.Publish.props` sets `IncludeSourceRevisionInInformationalVersion=false` for a release publish. `PublishLayoutTests` pins it.
- It does not solve everything: each version's text is new bytes and a new guess. The exact release files are scanned before a release (`tools/Test-Defender.ps1`), and signing is the lasting cure (#3).

**Release tags need the audit check** (12 and 14 Dec 2026). The ruleset "release tags: only on an audited commit" covers `refs/tags/puddle-jumper-v*`. A tag cannot be moved or deleted, is accepted only on a commit whose `audit` check passed on GitHub Actions, and nobody can bypass it. `Start-ReleaseAttestation.ps1` starts that check before the tag. A run started by hand is not accepted.

**Code signing is through the SignPath Foundation, and no release waits for it** (6 and 8 Dec 2026).
- SignPath signs open-source projects free of charge, and Windows then shows SignPath Foundation as the publisher. A certificate of our own costs money each year and would not clear Windows' warning for a new download any sooner.
- 1.0.0 is released when it is ready, signed or not. Nothing in the code checks for a particular signer, so a later version can be signed with another certificate.
