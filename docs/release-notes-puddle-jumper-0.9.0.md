# Puddle Jumper 0.9.0 (pre-release): draft release notes

**Draft.** Written 2 Dec 2026 against main at bf491e4; the installing section and the update claim were re-read on 3 Dec 2026 against main at 0488104. Everything between the two rules below is the text for the release page; everything outside them is for whoever publishes it. A sentence marked `[to check]` depends on a check or a fix that is not done yet (named in `docs\release-puddle-jumper.md`): fix or test it, then take the marker out, or delete the sentence. The table at the end names the code or source behind each sentence. The word "Stargate" is never used in release text (`docs\decisions.md` line 6). Wording: Puddle Jumper is the thing that shares, so the text never says "the proxy" (that word stays in the table of sources and in developer documents). "Snowflake" is said wherever it helps in the text (decided 4 Dec 2026, sgc-labs/Chappaai#234, `docs\decisions.md`): not in titles or names, no Tor or Snowflake logo, never "official", and the "not made by the Tor Project" sentence stays.

---

## Puddle Jumper 0.9.0

Puddle Jumper lets you help people in countries that block the open internet. While it is running, they can connect to the Tor network through your PC. It makes your PC a Tor Snowflake volunteer, and is not made by the Tor Project. You do not have to run a Tor relay, open ports on your router or keep a browser tab open.

Puddle Jumper is free software (GNU General Public License, version 3 or later). It is not made or endorsed by the Tor Project, which owns the name Tor.

**This is a pre-release and it is not code-signed.** Windows may show "Windows protected your PC" when you run it: choose More info, then Run anyway. A PC with Smart App Control switched on will block it, and Smart App Control has no exception for one program. `[to check against a downloaded copy]`

### Installing it

Download `PuddleJumper-win.msi` and run it. It installs Puddle Jumper for everyone who uses the PC, in `C:\Program Files\PuddleJumper`, and adds one entry to the Start menu (no desktop icon). Windows may ask for permission first. The first page after the welcome says what Puddle Jumper is for. To update, install the next release's file over this one. Removing Puddle Jumper stops sharing and removes its settings too. Puddle Jumper only sets itself up from this installed copy: a copy run from your Downloads folder, or unzipped anywhere you can change, tells you so and offers a button. `[to check on the signed release build: the installer and the removal were run in a virtual machine and, from Settings > Apps, once on a real PC, unsigned; an upgrade only in the virtual machine (docs\packaging-puddle-jumper.md)]`

### What it does

- **Sets itself up with one button, Set up.** Windows asks for your permission first. Puddle Jumper itself never runs as an administrator.
- **Says what Puddle Jumper is doing in a few words**, in its window and in the tray's tooltip: for example "Ready to share", "Helping 3 people" or "Paused". Where it helps, the window adds one short line on what to do or what happens next, and a button when one fits (Start sharing, for example); the reason, when there is one, is kept behind Learn more. The tray icon carries a small mark for each state: a circle when it is working, a ring when it is paused, a triangle for a warning and a diamond for a problem. The colour is never the only signal.
- **Start sharing, Pause sharing, Continue sharing and Switch sharing on**, in the window and in the tray menu.
- **Shows what it has done** in two figures: how many connections have finished, and how much data has passed through, today and since the current period began. Once connections have finished, it also says which countries they came from, since Puddle Jumper last started up.
- **Settings**: how many people at once (1 to 200), a monthly data limit (1 GB and up, sent and received together, with the day of the month it starts again, 1 to 28), a speed limit (1 megabit a second and up), and, on a PC that has a battery, pausing while it runs on battery (a desktop PC is not shown the choice). **Update sharing** shows there, and in the main window, only when the sharing program needs updating: it says what it does first (it takes a few seconds, and anyone being helped reconnects). If Puddle Jumper is updated while Settings is open, the window says so and offers **Open the new version**. **Remove Puddle Jumper** and **Remove sharing but keep the app** are there too.
- **Starts with Windows**: sharing does, once it is set up, a short while after Windows starts. Puddle Jumper itself starts when you sign in only if you tick "Start when I sign in to Windows" in the tray menu; it then sits in the tray without opening its window. For its first three minutes after it starts, the tray icon of a Puddle Jumper that cannot yet reach sharing says "Checking…" and not "Not running", because sharing starts a minute or two after Windows does; after that it says so. If you open the window in those minutes, it says "Not running" with Start sharing at once when Windows says sharing is stopped (and, under Learn more, that sharing may still start by itself, because Windows starts it a minute or two after the PC starts), and otherwise "Sharing is not ready yet" with Start sharing after 15 seconds; when Windows then says sharing is starting, "Not running" gives way to "Checking…" in the first 15 seconds and to "Sharing is not ready yet" after them (sgc-labs/Chappaai#274).
- Follows Windows' light and dark colours, works with high contrast and with Windows' animation settings, and runs one copy at a time. Closing the window hides it to the tray; "Close Puddle Jumper" in the tray menu ends the app. Sharing carries on either way.
- Follows Windows' Settings > Accessibility > Text size (100% to 225%): the text in every window and in the tray menu, and the windows themselves, grow with it, and keep following it while the app runs. Drawn at the scale of each screen it is on. Windows' own permission question, its box for saving a file and its notification from the tray are Windows' to draw and are not covered. Not tested with a screen reader or on a 200% display.

When you press Set up, Puddle Jumper starts with these choices: 10 people at once, no monthly limit, no speed limit, and paused while on battery (a choice Settings shows only on a PC that has a battery). You can change these in Settings.

### What it shares, and with whom

Read this before you set it up.

- **The people you help can see your PC's network address.** That is how this kind of sharing works.
- **The Tor Project's servers know it too.** Puddle Jumper contacts the Tor Project's server that matches people with proxies, a server that checks your network, and the Tor Project's Snowflake server, which receives the data you pass on. Two more servers help set up each connection by finding your PC's public address: one run by Google and one by BlackBerry.
- **What passes through is other people's data.** It goes from them, through your PC, to the Tor Project's Snowflake server, and it is set to refuse any other destination. Puddle Jumper does not show it to you.
- **Your internet provider carries it like any other traffic, and it counts against your data.** Check your provider's terms, and if the connection is a work, school or shared one, whose it is.
- **It does not change how your own programs use the internet**, and it does not make your own browsing private.
- **If a Tor bridge runs on the same PC, don't set Puddle Jumper up there.** A bridge works best when its address stays hidden, and sharing shows that address to everyone it helps. Puddle Jumper warns you and recommends against it; you can still go ahead.

What is kept on your PC: Puddle Jumper keeps its totals (connection and data counts) and a short log, about 2 MB at most, in which network addresses are scrubbed, in its own folder, with a log of crashes and a short note of what was done each time Windows asked for your permission. **Keep logs** in Settings turns the logs and the note off, and **Delete logs** deletes what is kept; the totals stay. It keeps no list of the people it helped. It counts the connections by country, using Tor's list of countries that ships in the install, and its window says which countries they came from. Its window and tray write no log and no settings file; the only things they write are one value in your own Windows sign-in list, and only if you tick the tray menu entry, and the file you choose to save with **Save a record for troubleshooting** in About.

What its window and tray contact: only the sharing on your own PC. It opens a web page only when you press a button for one: Source code in the About window, Licence or Other software there when the file is not beside the program, and Open the download page when a copy that is not installed is refused. There are no accounts, no analytics and, in this version, no update check: to update, install the next release.

### How it is kept safe

- Sharing runs as its own Windows service under the low-privilege LocalService account, with its own identity and with every privilege but one taken away. Its folder can be changed only by administrators.
- Windows is asked for permission once for each set-up, change of settings or removal. The part that runs with administrator rights does one of five jobs, one at a time, and nothing else can ask it for more. A job that fails part-way puts back what it changed, newest first, and says so.
- The sharing program is built from the Tor Project's own library (version 2.15.4, used unchanged) with a pinned Go toolchain, built twice to the same bytes on GitHub, and Puddle Jumper installs only the program whose SHA-256 it was built with.

### Known limits

- **Not signed** (above).
- **Setting up needs an administrator account.** If you are signed in with a standard account, Puddle Jumper says so before Windows asks anything, and changes nothing; it works when you are signed in as an administrator and answer Yes. `[to check on a real PC: a standard account was refused in the virtual machine]`
- **Pausing, or lowering how many people can use it at once, disconnects anyone Puddle Jumper is helping.** It then waits at least 3 minutes before it helps again. Raising the number, or removing the limit, disconnects nobody who is connected: the new number takes effect the next time nobody is connected, and sharing then stops for at least 3 minutes while it starts again (#51). A pause lasts until you press Continue sharing or the PC restarts: after a restart, sharing starts again by itself. `[to check on a real restart]`
- **What Puddle Jumper says about your network** (whether it limits who you can help) has been checked against pages made by the sharing program's own code, not yet on a live run. `[remove this line when step 8 of the release checklist has seen it on a live proxy]`
- **The speed limit** is a Windows rule for Puddle Jumper's own sharing program. Whether it holds all of what that program sends has not been measured. `[to check in step 8 of the release checklist]`
- **The countries start again from nothing** each time Windows starts sharing again (after a restart of the PC, say; a pause does not reset them), and they count connections that have finished, not people. `[to check against the release build: sgc-labs/Chappaai#178]`
- **One set-up per PC, shared with Chappa'ai.** Puddle Jumper and the Chappa'ai app share one set-up: if Chappa'ai set sharing up, Puddle Jumper shows and controls that one, and Remove Puddle Jumper or Remove sharing but keep the app removes it (removing Puddle Jumper from Windows' list of apps leaves it as it is). Because it belongs to neither app, Windows' own lists show it under SGC Labs, who make both: a service called SgcSnowflake, shown as "SGC Labs Snowflake proxy", in `C:\ProgramData\SGC Labs\Snowflake`.
- **Remove Puddle Jumper** in Settings asks first, stops sharing, deletes its files and settings, and then Windows removes the app. If Puddle Jumper cannot tell for certain which installed package it is, it opens Windows' list of installed apps instead and says what to press; if Windows' removal cannot be started, or you say no to Windows, it says how to remove the app from that list. `[to check on a real install: run only in a virtual machine]`
- **Removing it from Windows' list of apps stops sharing too**, and removes its settings, with no question asked: Windows' own removal cannot ask. Because nobody is asked, it removes only sharing Puddle Jumper set up; sharing the Chappa'ai app set up is left as it is. Updating to a newer version keeps sharing as it is, with the sharing program it had; **Update sharing** in Settings puts the newer one in when you press it. If sharing cannot be stopped in time (about a minute), Windows removes the app anyway and sharing is left running; installing Puddle Jumper again and pressing Remove sharing but keep the app, then removing the app, clears it. If Puddle Jumper is still open when it is removed this way with no window shown, it is ended first, before sharing is removed, and only that one program. `[to check: a quiet removal was run in a virtual machine (sgc-labs/Chappaai#222, #25); leaving Chappa'ai's sharing is written and tested with stand-ins (sgc-labs/Chappaai#229), not seen there; the part that ends an open app is written and tested with stand-ins and has not been seen there yet; an upgrade is not checked; on a real PC, a removal from Settings > Apps took the sharing Puddle Jumper had set up with it and left the PC's Tor bridge running (5 Dec 2026)]`
- **Remove sharing but keep the app** is also in Settings, for when you want to stop sharing and keep Puddle Jumper installed.
- **Tested on** Windows 11, 64-bit: one PC, and a Windows 11 virtual machine for the installer; Windows 10 and other versions have not been tried. `[fill from the real-PC checks: on 5 Dec 2026 the installer, sharing and the removal, the tray, a sign-in start and Narrator were looked at on the one PC (docs\release-puddle-jumper.md, steps 7 and 8); the rest of step 8 is still to run]`

### Check the download

The SHA-256 of `PuddleJumper-win.msi` is in `SHA256SUMS.txt` on this page. In PowerShell: `Get-FileHash PuddleJumper-win.msi -Algorithm SHA256`. `[add the values]`

### Licence and source

GPL-3.0-or-later. The source, the licence and the notices for the other software Puddle Jumper contains (including the Tor Project's own library that does the sharing, BSD-3-Clause, and its Go modules) are in the repository and on the About window's buttons: https://github.com/sgc-labs/PuddleJumper

---

## For the person publishing: where each sentence comes from

| Sentence or fact | Source |
|---|---|
| What Puddle Jumper is (the opening sentence); no ports, relay or browser needed | `src\PuddleJumper.App\README.md` (opening); `Wording.cs` `SharingNotice.What` (the same sentence in the window shown before Set up; About says a shorter one, `AboutWindow.Sentence`); the Tor Project's proxy README ("standalone (not browser-based)", `proxy/README.md` in the library) |
| Not affiliated; Tor is the Tor Project's name | `AboutWindow.xaml` `ASnowflake` (`AboutWindow.SnowflakeText`) and `ANotAffiliated`, behind Legal, and what is shared; `docs\decisions.md` |
| Unsigned; SmartScreen and Smart App Control behaviour | sgc-labs/Chappaai#98 (checked 1 Dec 2026 against Microsoft's pages); to be re-tested with a downloaded copy (sgc-labs/Chappaai#60) |
| Set up with one button, Windows' prompt, app never elevated | `MainWindow.xaml.cs` `SetUpWithHelper`; `RunAsHelperStarter` (`runas`) |
| A few words, a line and Learn more; the tray shapes; colour never the only signal | `SnowflakeSummary.cs` (headline, line, `More`); `TrayModel.cs` (the tooltip is `Puddle Jumper - ` and the headline); #35 comment (circle, ring, triangle, diamond); `MainWindow.xaml.cs` (screen-reader names) |
| Start, Pause, Continue in window and tray | `SnowflakeServiceControl.ActionFor`; `TrayModel.Of` |
| Connections finished and data, today and since the period began; the countries | `SnowflakeSummary.Figures`; `CountryNames.Sentence` (`MainWindow` `ACountries`, only while counts are on); host `sgc_snowflake_day_*` and `month_*` (`docs\proxy-host-facts.md`) |
| Settings ranges, defaults, sent and received together (finding 16 of #32: the switch's help and the box's name say it, and the note behind the "i" says "Sent and received count together.") | `SnowflakeSettingsForm.cs`; `snowflake\host\config.go:28-34` (in and out together); `SnowflakeConf.cs:11` (1 GB is 1,000,000 KB) |
| Setup defaults: 10, none, none, battery on | `MainWindow.xaml.cs` `SetupArguments`; no `rateMbit` is sent |
| The proxy starts with Windows | `SnowflakeServiceCommands.DelayedStart`, which set-up runs (`SnowflakeSetup`) |
| Start when I sign in: off until ticked, tray only | `StartWithWindows.cs`; `AppShell.StartsInTray` |
| Light and dark, high contrast, animation settings, one copy, close to tray | `App.xaml` (`ThemeMode="System"`); `MotionPreference.cs`; `AppShell.cs`; `SingleInstance` |
| Follows Windows' Text size; per-monitor DPI | `TextScale.cs` (reads `HKCU\Software\Microsoft\Accessibility\TextScaleFactor`, read only); `app.manifest` (`PerMonitorV2`); `EdgeRow.cs` (footer) |
| Address visible to the people helped | `AboutWindow.ShareText` (`SharingNotice.Both`, behind Legal, and what is shared); library help text `proxy/main.go:39`; #38. Not read from a Tor Project web page |
| The Tor Project's servers and the two STUN servers | `proxy/lib/snowflake.go:62-66` (broker, network check, Snowflake server, STUN); `snowflake\host\host.go:583-586` (the host always uses these) |
| Data goes only to the Tor Project's Snowflake server | `host.go:589` (pattern `snowflake.torproject.net$`), `snowflake.go:724` (`checkIsRelayURLAcceptable`); `snowflake\host\UPSTREAM.txt` (private addresses and non-TLS refused) |
| Does not change your own programs' internet use | The only network policy made is the speed limit for the proxy's program (`SnowflakeSetup.MakeLimit`) |
| Bridge advice | `TorOnPc.cs:53`; library help `proxy/main.go:39`; #38 |
| What is kept: totals, a log of about 2 MB with addresses scrubbed, a crash log, the helper's note, no visitor list; Keep logs and Delete logs; country counts with the shipped list, shown in the window | `UPSTREAM.txt` (log capped at 2 x 1 MB, addresses scrubbed, never unsafe logging; `data\crash.log`); `SupportLogStore` (the note, `docs\elevated-helper.md`, section Support log); `SettingsWindow` `AKeepLogs`, `ADeleteLogs`; `MainWindow.ApplyView` (`ACountries`); `docs\proxy-host-facts.md`; `docs\decisions.md` (country lists ship, sgc-labs/Chappaai#178); `src\PuddleJumper.App\README.md` "Countries". The earlier draft said `BundledGeoIpPin` is null: re-read it at release |
| Puddle Jumper writes no log or settings file; one Run value; the record the person saves | A search of `src\PuddleJumper.App` and `src\Sgc.Shell` finds one file write, `SupportReportFile.Write`, to the path the person chooses; `StartWithWindows.cs` |
| Contacts only the proxy on this PC; links only when pressed; no update check | `SnowflakeProxy.cs` (`http://127.0.0.1`), `AboutWindow.xaml.cs` `OnSource`, `StartFor` (the file beside the program first), `RefusalFixes.Apply` (`DownloadPage`); the app references Velopack for its install hooks only, with no update manager or source and the library told not to apply a package at start: test `NoUpdateCheckIsInTheAppSoTheNoUpdateCheckClaimStaysTrue`, `docs\packaging-puddle-jumper.md` "Updates: absent, on purpose" (re-check at release) |
| Installing: one MSI, for everyone, Program Files, one Start menu entry, no desktop icon, Windows may ask first, first page says what Puddle Jumper is and how to remove it; to update install over it; the refusal for a copy elsewhere | `tools\PjPack` (`PackPlan.cs`, `ReleaseInspector.cs`: `--instLocation PerMachine`, `--shortcuts StartMenuRoot`, `--msi --noPortable`, Setup.exe deleted), `tools\PjPack\InstallerReadme.txt`, `docs\packaging-puddle-jumper.md` "What the MSI does" (read from the MSI's tables, not run), `RefusalFixes.cs` |
| An app still open at a quiet removal is ended first, before sharing is removed, and only that program | `Sgc.Core\ElevatedUninstall.cs` (`RunForUninstallAsync`), `InstalledAppEnder.cs`; tests `TheAppLeftOpenIsEndedFirstBefore...`, `AnotherHelperAtWorkMeansTheAppIsNotEnded...`; `docs\elevated-helper.md`; not yet seen in a VM |
| Remove Puddle Jumper: asks first, sharing then the app; the list of installed apps when the package is not certain; what is said when Windows' removal cannot start or is refused | `SettingsWindow.RemoveAllAsync`; `AppUninstall` (`Plan`, `Question`, `PressUninstall`, `Declined`, `CouldNotStart`); seen in the virtual machine (`docs\packaging-puddle-jumper.md`) |
| What it says about the network; checked with pages from the program's own code | `SnowflakeSummary.Running` (`LimitLine`, `Network`); `docs\proxy-host-facts.md` (NAT type); `HostGoldenPageTests` (the `host-metrics-nat-*.txt` pages) |
| LocalService, own identity, one privilege, folder administrators-only | `SnowflakeServiceCommands.cs` (`obj=`, `sidtype`, `privs`); `SnowflakeSetup.MakeFolder` (`AdminOnly.Check` in the lifecycle test) |
| Five jobs, one at a time, undo newest first | `SnowflakeOperations.Allowlist`; `ElevatedRunner.cs`; `docs\elevated-helper.md` |
| Library 2.15.4 unchanged; built twice to the same bytes; the pinned hash | `snowflake\host\UPSTREAM.txt`; `snowflake\build.ps1`; `.github\workflows\snowflake.yml`; `SnowflakeOperations.PinnedExeSha256` |
| Standard account refused | `WindowsElevation.CanApproveItself` and `ElevatedLauncher.NeedsAdministrator` (said before Windows' prompt); `ElevatedPeers.cs` (a helper run as another account is refused); `docs\elevated-helper.md`; seen in the virtual machine (`docs\packaging-puddle-jumper.md`), not on a real PC |
| Pause and a lower people limit disconnect; a higher limit waits until nobody is connected; 3 minutes at least; pause not kept across restarts | `host.go`: `restartGap`, `reload`, `checkLimit`, `reconcile`, `stopRun`, `runEvent` (#51) |
| Speed limit is a Windows policy; not measured | `WindowsSpeedLimits.cs`; #38 last comments |
| One proxy per PC, named for SGC Labs | `SnowflakeProxy.cs:17,43`; `SnowflakeSetup.cs:37`; `SnowflakeSetup.CheckBesideThisPc` (refuses another proxy) |
| Sharing outlives the app | `README.md:16-17`; `AppShell.ClosedToTrayNote` |
| Licence and source | `LICENSE`; `AboutWindow` (`LicenceOnline`, `SourceOnline`, `NoticesOnline`); `THIRD-PARTY-NOTICES.md` |
