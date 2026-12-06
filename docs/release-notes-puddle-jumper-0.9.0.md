# Puddle Jumper 0.9.0 (pre-release): draft release notes

**Draft.** Written 2 Dec 2026 against main at bf491e4; the installing section and the update claim were re-read on 3 Dec 2026 against main at 0488104. Everything between the two rules below is the text for the release page, cut on 6 Dec 2026 to what a beginner needs before installing, the shape of the 0.8.0 beta's page (#67): what it is, how to install it, what a beta user does, what it shares, its known problems and how to check the download. Every sentence in it is taken from the long text below the second rule, which keeps the detail and the table naming the source of each sentence; nothing in the short text is claimed that the long text does not say. Everything outside the rules is for whoever publishes it. A sentence marked `[to check]` depends on a check or a fix that is not done yet (named in `docs\release-puddle-jumper.md`): fix or test it, then take the marker out, or delete the sentence. The table at the end names the code or source behind each sentence. The word "Stargate" is never used in release text (`docs\decisions.md` line 6). Wording: Puddle Jumper is the thing that shares, so the text never says "the proxy" (that word stays in the table of sources and in developer documents). "Snowflake" is said wherever it helps in the text (decided 4 Dec 2026, sgc-labs/Chappaai#234, `docs\decisions.md`): not in titles or names, no Tor or Snowflake logo, never "official", and the "not made by the Tor Project" sentence stays.

---

## Puddle Jumper 0.9.0

**A pre-release.** Please try it and tell us what goes wrong on the [issues page](https://github.com/sgc-labs/PuddleJumper/issues). Report security problems privately, as `SECURITY.md` says.

Puddle Jumper lets people in countries that block the internet reach the Tor network through your PC. You press **Set up** once and it runs in the background. You don't need to run a Tor relay, open ports on your router or keep a browser tab open.

### Install

1. Download `PuddleJumper-win.msi` below and run it. `[to check on the signed release build: the installer was run in a virtual machine and, from Settings > Apps, once on a real PC, unsigned]`
2. This release is not signed, so Windows may warn you. Choose **More info**, then **Run anyway**. `[to check against a downloaded copy]`
3. Open Puddle Jumper from the Start menu and press **Set up**. You need an administrator account. `[to check on a real PC: a standard account was refused in the virtual machine]`

It can't be installed if Smart App Control is switched on. `[to check against a downloaded copy]` To remove it, use **Remove Puddle Jumper** in its own Settings: it removes sharing too. `[to check on a real install: run only in a virtual machine]` Removing it from Settings > Apps stops only the sharing Puddle Jumper set up, not sharing the Chappa'ai app set up. If sharing can't be stopped in time, it is left running: install Puddle Jumper again, press **Remove sharing but keep the app** in Settings, then remove the app. `[to check: as the long text's removal line says]`

### If you have the 0.8.0 beta

Install 0.9.0 over it. Then press **Update sharing** in Settings. Until you do, sharing keeps the beta's older program, which disconnects people at once when you raise **Limit people at once**. `[to check: an upgrade from the beta in a virtual machine shows Update sharing]` Puddle Jumper also has a new picture, a small spaceship that has just come out of a ring, in its window, in the tray and as the program's icon.

### Before you set it up

- The people you help, and the Tor Project's servers, can see your PC's internet address. Google's and BlackBerry's servers also help set up each connection.
- It uses your internet data. Check your provider's terms, and ask first if the connection belongs to work, school or someone else.
- It doesn't make your own browsing private.
- If you run a Tor bridge on this PC (a different way of helping, which you would have set up yourself), don't use Puddle Jumper there.

### Known problems

- It doesn't update itself. To update, install the next version over this one. `[to check: an upgrade was run only in the virtual machine]`
- It has only been tested on Windows 11, on one PC and in a virtual machine. `[fill from the real-PC checks]`
- Antivirus programs may wrongly flag it (#3).
- More problems are on the [issues page](https://github.com/sgc-labs/PuddleJumper/issues).

### Check the download (optional)

If you saved it in Downloads, run `Get-FileHash "$HOME\Downloads\PuddleJumper-win.msi"` in PowerShell. The result must match `SHA256SUMS.txt` below. `[add the values]`

Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---

## The long text

Checked against the code, with the detail the short text leaves out; the table below names the source of each sentence. Its `[to check]` markers are resolved here first, then in the short text where a sentence comes from it.

Puddle Jumper lets you help people in countries that block the open internet. While it is running, they can connect to the Tor network through your PC. It makes your PC a Tor Snowflake volunteer, and is not made by the Tor Project. You do not have to run a Tor relay, open ports on your router or keep a browser tab open.

Puddle Jumper is free software (GNU General Public License, version 3 or later). It is not made or endorsed by the Tor Project, which owns the name Tor.

**This is a pre-release and it is not code-signed.** Windows may show "Windows protected your PC" when you run it: choose More info, then Run anyway. A PC with Smart App Control switched on will block it, and Smart App Control has no exception for one program. `[to check against a downloaded copy]`

Report problems on the issues page of this project (https://github.com/sgc-labs/PuddleJumper/issues), and report anything about security privately, as `SECURITY.md` describes.

### Installing it

Download `PuddleJumper-win.msi` and run it. It installs Puddle Jumper for everyone who uses the PC, in `C:\Program Files\PuddleJumper`, and adds one entry to the Start menu (no desktop icon). Windows may ask for permission first. The first page says what Puddle Jumper is for, and the last where to see whether it is sharing. To update, install the next release's file over this one. Removing Puddle Jumper stops sharing and removes its settings too. Puddle Jumper only sets itself up from this installed copy: a copy run from your Downloads folder, or unzipped anywhere you can change, tells you so and offers a button. `[to check on the signed release build: the installer and the removal were run in a virtual machine and, from Settings > Apps, once on a real PC, unsigned; an upgrade only in the virtual machine (docs\packaging-puddle-jumper.md)]`

### What it does

- **Sets itself up with one button, Set up.** Windows asks for your permission first. Puddle Jumper itself does not run as an administrator, with two cases to know about: installing the 0.9.0 file over the 0.8.0 beta from an administrator's prompt, because the beta's own removal step still starts the old app, and the installer's last page, which opens the app from the installer as it closes. `[to check in a virtual machine: what rights the app has when the installer was run from an administrator's prompt]`
- **Says what Puddle Jumper is doing in a few words**, in its window and in the tray's tooltip: for example "Ready to share", "Helping 3 people" or "Paused". Where it helps, the window adds one short line on what to do or what happens next, and a button when one fits (Start sharing, for example); the reason, when there is one, is kept behind Learn more. The tray icon carries a small mark for each state: a circle when it is working, a ring when it is paused, a triangle for a warning and a diamond for a problem. The colour is never the only signal.
- **Start sharing, Pause sharing, Continue sharing and Switch sharing on**, in the window and in the tray menu.
- **Shows what it has done** in two figures: how many connections there have been, those still open included, and how much data has passed through, today and since the current period began, or since sharing was set up if that was later. Where the 0.8.0 beta or Chappa'ai set up sharing, the second figure still names the day the period began. Once connections have finished, it also says which countries they came from, since Puddle Jumper last started up.
- **Settings**: how many people at once (1 to 200), a monthly data limit (1 GB and up, sent and received together, with the day of the month it starts again, 1 to 28), a speed limit (1 megabit a second and up), and, on a PC that has a battery, pausing while it runs on battery (a desktop PC is not shown the choice). **Update sharing** shows there, and in the main window, only when the sharing program needs updating: it says what it does first (it takes a few seconds, and anyone being helped reconnects). If Puddle Jumper is updated while Settings is open, the window says so and offers **Open the new version**. **Remove Puddle Jumper** and **Remove sharing but keep the app** are there too. **Close** leaves without saving; if you changed something and did not save it, it asks first.
- **Starts with Windows**: sharing does, once it is set up, a short while after Windows starts. Puddle Jumper itself starts when you sign in only if you tick "Start when I sign in to Windows" in the tray menu; it then sits in the tray without opening its window. For its first three minutes after it starts, the tray icon of a Puddle Jumper that cannot yet reach sharing says "Checking…" and not "Not running", because sharing starts a minute or two after Windows does; after that it says so. If you open the window in those minutes, it says "Not running" with Start sharing at once when Windows says sharing is stopped (and, under Learn more, that sharing may still start by itself, because Windows starts it a minute or two after the PC starts), and otherwise "Sharing is not ready yet" with Start sharing after 15 seconds; when Windows then says sharing is starting, "Not running" gives way to "Checking…" in the first 15 seconds and to "Sharing is not ready yet" after them (sgc-labs/Chappaai#274).
- Follows Windows' light and dark colours, works with high contrast and with Windows' animation settings, and runs one copy at a time. Closing the window hides it to the tray; "Close Puddle Jumper" in the tray menu ends the app. Sharing carries on either way.
- Follows Windows' Settings > Accessibility > Text size (100% to 225%): the text in every window and in the tray menu, and the windows themselves, grow with it, and keep following it while the app runs. Drawn at the scale of each screen it is on. Windows' own permission question, its box for saving a file and its notification from the tray are Windows' to draw and are not covered. Not tested with a screen reader or on a 200% display.

When you press Set up, Puddle Jumper starts with these choices: 10 people at once, no monthly limit, no speed limit, and paused while on battery (a choice Settings shows only on a PC that has a battery). You can change these in Settings.

### What it shares, and with whom

Read this before you set it up.

- **The people you help can see your PC's network address.** That is how this kind of sharing works.
- **The Tor Project's servers know it too.** Puddle Jumper contacts the Tor Project's server that matches people with proxies, a server that checks your network, and the Tor Project's Snowflake server, which receives the data you pass on. Two more servers help set up each connection by finding your PC's public address: one run by Google and one by BlackBerry.
- **Resource Monitor and your firewall's log may show addresses you do not recognise.** Many will be the people being helped and the servers sharing uses (the Tor Project's, Google's and BlackBerry's), which is normal for sharing like this. The sharing program does not browse or open your files. Puddle Jumper does not show who the people are and does not save a list of them. The same words are behind Learn more in the main window while sharing works.
- **What passes through is other people's data.** It goes from them, through your PC, to the Tor Project's Snowflake server, and it is set to refuse any other destination. Puddle Jumper does not show it to you.
- **Your internet provider carries it like any other traffic, and it counts against your data.** Check your provider's terms, and if the connection is a work, school or shared one, whose it is.
- **It does not change how your own programs use the internet**, and it does not make your own browsing private.
- **If a Tor bridge runs on the same PC, don't set Puddle Jumper up there.** A bridge is a different way of helping, which you would have set up yourself. It works best when its address stays hidden, and sharing shows that address to everyone it helps. Puddle Jumper warns you and recommends against it; you can still go ahead.

What is kept on your PC: Puddle Jumper keeps its totals (connection and data counts) and a short log, about 2 MB at most, in which network addresses are scrubbed, in its own folder, with a log of crashes and a short note of what was done each time Windows asked for your permission. **Keep logs** in Settings turns the logs and the note off, and **Delete logs** deletes what is kept; the totals stay. It keeps no list of the people it helped. It counts the connections by country, using Tor's list of countries that ships in the install, and its window says which countries they came from. Its window and tray write no log and no settings file; the only things they write are one value in your own Windows sign-in list, and only if you tick the tray menu entry, and the file you choose to save with **Save a record for troubleshooting** in About.

What its window and tray contact: only the sharing on your own PC. It opens a web page only when you press a button for one: Source code in the About window, Licence or Other software there when the file is not beside the program, and Open the download page when a copy that is not installed is refused. There are no accounts, no analytics and, in this version, no update check: to update, install the next release.

### How it is kept safe

- Sharing runs as its own Windows service under the low-privilege LocalService account, with its own identity and with every privilege but one taken away. Its folder can be changed only by administrators.
- Windows is asked for permission once for each set-up, change of settings or removal. The part that runs with administrator rights does one of five jobs, one at a time, and nothing else can ask it for more. A job that fails part-way puts back what it changed, newest first, and says so.
- The sharing program is built from the Tor Project's own library (version 2.15.4, used unchanged) with a pinned Go toolchain, built twice to the same bytes on GitHub, and Puddle Jumper installs only the program whose SHA-256 it was built with.

### Known limits

- **Not signed** (above).
- **Antivirus programs may wrongly flag it.** Windows Security or another antivirus may wrongly flag Puddle Jumper's helper or its sharing program, which are small and unsigned. Please report the name your antivirus gave it in an issue (#3).
- **Setting up needs an administrator account.** If you are signed in with a standard account, Puddle Jumper says so before Windows asks anything, and changes nothing; it works when you are signed in as an administrator and answer Yes. `[to check on a real PC: a standard account was refused in the virtual machine]`
- **Pausing, or lowering how many people can use it at once, disconnects anyone Puddle Jumper is helping.** It then waits at least 3 minutes before it helps again. Raising the number, or removing the limit, disconnects nobody who is connected: the new number takes effect the next time nobody is connected, and sharing then stops for at least 3 minutes while it starts again (#51). A pause lasts until you press Continue sharing or the PC restarts: after a restart, sharing starts again by itself. `[to check on a real restart]`
- **If you installed the 0.8.0 beta:** its sharing program was built from older code, so raising the number there disconnects people at once. Installing 0.9.0 over the beta keeps that older sharing program until you press **Update sharing** in Settings. `[to check: an upgrade from the beta in a virtual machine shows Update sharing]`
- **What Puddle Jumper says about your network** (whether it limits who you can help) has been checked against pages made by the sharing program's own code, not yet on a live run. `[remove this line when step 8 of the release checklist has seen it on a live proxy]`
- **The speed limit** is a Windows rule for Puddle Jumper's own sharing program. Whether it holds all of what that program sends has not been measured. `[to check in step 8 of the release checklist]`
- **The countries start again from nothing** each time Windows starts sharing again (after a restart of the PC, say; a pause does not reset them), and they count connections that have finished, not people. `[to check against the release build: sgc-labs/Chappaai#178]`
- **One set-up per PC, shared with Chappa'ai.** Puddle Jumper and the Chappa'ai app share one set-up: if Chappa'ai set sharing up, Puddle Jumper shows and controls that one, and Remove Puddle Jumper or Remove sharing but keep the app removes it (removing Puddle Jumper from Windows' list of apps leaves it as it is). Because it belongs to neither app, Windows' own lists show it under SGC Labs, who make both: a service called SgcSnowflake, shown as "SGC Labs Snowflake proxy", in `C:\ProgramData\SGC Labs\Snowflake`.
- **Remove Puddle Jumper** in Settings asks first, stops sharing, deletes the sharing program and its settings, logs and totals, and then Windows removes the app. If Puddle Jumper cannot tell for certain which installed package it is, it opens Windows' list of installed apps instead and says what to press; if Windows' removal cannot be started, or you say no to Windows, it says how to remove the app from that list. `[to check on a real install: run only in a virtual machine]`
- **Removing it from Windows' list of apps stops sharing too**, and removes its settings, with no question asked: Windows' own removal cannot ask. Because nobody is asked, it removes only sharing Puddle Jumper set up; sharing the Chappa'ai app set up is left as it is. Updating to a newer version keeps sharing as it is, with the sharing program it had; **Update sharing** in Settings puts the newer one in when you press it. If sharing cannot be stopped in time (about a minute), Windows removes the app anyway and sharing is left running; installing Puddle Jumper again and pressing Remove sharing but keep the app, then removing the app, clears it. If Puddle Jumper is still open when it is removed this way with no window shown, it is ended first, before sharing is removed, and only that one program. `[to check: a quiet removal was run in a virtual machine (sgc-labs/Chappaai#222, #25); leaving Chappa'ai's sharing is written and tested with stand-ins (sgc-labs/Chappaai#229), not seen there; the part that ends an open app is written and tested with stand-ins and has not been seen there yet; an upgrade is not checked; on a real PC, a removal from Settings > Apps took the sharing Puddle Jumper had set up with it and left the PC's Tor bridge running (5 Dec 2026)]`
- **Remove sharing but keep the app** is also in Settings, for when you want to stop sharing and keep Puddle Jumper installed.
- **Tested on** Windows 11, 64-bit: one PC, and a Windows 11 virtual machine for the installer; Windows 10 and other versions have not been tried. `[fill from the real-PC checks: on 5 Dec 2026 the installer, sharing and the removal, the tray, a sign-in start and Narrator were looked at on the one PC (docs\release-puddle-jumper.md, steps 7 and 8); the rest of step 8 is still to run]`

### Check the download

The SHA-256 of `PuddleJumper-win.msi`, and of each of the six programs inside it, is in `SHA256SUMS.txt` on this page, so if your antivirus holds one of them back you can check that file. In PowerShell, if you saved the file in Downloads: `Get-FileHash "$HOME\Downloads\PuddleJumper-win.msi"` (it gives the SHA-256 unless told otherwise). `[add the values]`

### Licence and source

GPL-3.0-or-later. The source, the licence and the notices for the other software Puddle Jumper contains (including the Tor Project's own library that does the sharing, BSD-3-Clause, and its Go modules) are in the repository and on the About window's buttons: https://github.com/sgc-labs/PuddleJumper

---

## For the person publishing: where each sentence comes from

| Sentence or fact | Source |
|---|---|
| What Puddle Jumper is (the opening sentence); no ports, relay or browser needed | `src\PuddleJumper.App\README.md` (opening); `Wording.cs` `SharingNotice.What` (the same sentence in the window shown before Set up; About says a shorter one, `AboutWindow.Sentence`); the Tor Project's proxy README ("standalone (not browser-based)", `proxy/README.md` in the library) |
| Where to report; security privately | `SECURITY.md`; private vulnerability reporting is on (`gh api repos/sgc-labs/PuddleJumper/private-vulnerability-reporting` gave `enabled: true` on 6 Dec 2026) |
| Not affiliated; Tor is the Tor Project's name | `AboutWindow.xaml` `ASnowflake` (`AboutWindow.SnowflakeText`) and `ANotAffiliated`, behind Legal, and what is shared; `docs\decisions.md` |
| Unsigned; SmartScreen and Smart App Control behaviour | sgc-labs/Chappaai#98 (checked 1 Dec 2026 against Microsoft's pages); to be re-tested with a downloaded copy (sgc-labs/Chappaai#60) |
| Set up with one button, Windows' prompt, app never elevated | `MainWindow.xaml.cs` `SetUpWithHelper`; `RunAsHelperStarter` (`runas`) |
| A few words, a line and Learn more; the tray shapes; colour never the only signal | `SnowflakeSummary.cs` (headline, line, `More`); `TrayModel.cs` (the tooltip is `Puddle Jumper - ` and the headline); #35 comment (circle, ring, triangle, diamond); `MainWindow.xaml.cs` (screen-reader names) |
| Start, Pause, Continue in window and tray | `SnowflakeServiceControl.ActionFor`; `TrayModel.Of` |
| Connections finished and data, today and since the period began or sharing was set up, whichever is later (#55); sharing the beta or Chappa'ai set up keeps the period's start (their programs keep no such time, and an updated program does not guess one); `state.json` keeps the beta's format, so the beta's program, or the one Chappa'ai installs, still reads the totals if it runs over them again; the countries | `SnowflakeSummary.Figures`; `CountryNames.Sentence` (`MainWindow` `ACountries`, only while counts are on); host `sgc_snowflake_day_*` and `month_*`, and `sgc_snowflake_totals_since_seconds`, set only when the host makes new totals (`state.go` `RecordSince`: a missing `state.json`, which set-up leaves, or one that cannot be used), kept in `data\totals-since.json`, given only while `state.json` can be the totals it was made with (`sinceMatches`), and absent from the beta's program and from totals it made (`docs\proxy-host-facts.md`) |
| Settings ranges, defaults, sent and received together (finding 16 of #32: the switch's help and the box's name say it, and the note behind the "i" says "Sent and received count together.") | `SnowflakeSettingsForm.cs`; `snowflake\host\config.go:28-34` (in and out together); `SnowflakeConf.cs:11` (1 GB is 1,000,000 KB) |
| Settings' Close leaves without saving and asks first when Save would change something (#46, #69) | `SettingsWindow.OnClosing`, `HasUnsavedChanges`; `SettingsCloseTests` |
| Setup defaults: 10, none, none, battery on | `MainWindow.xaml.cs` `SetupArguments`; no `rateMbit` is sent |
| The proxy starts with Windows | `SnowflakeServiceCommands.DelayedStart`, which set-up runs (`SnowflakeSetup`) |
| Start when I sign in: off until ticked, tray only | `StartWithWindows.cs`; `AppShell.StartsInTray` |
| Light and dark, high contrast, animation settings, one copy, close to tray | `App.xaml` (`ThemeMode="System"`); `MotionPreference.cs`; `AppShell.cs`; `SingleInstance` |
| Follows Windows' Text size; per-monitor DPI | `TextScale.cs` (reads `HKCU\Software\Microsoft\Accessibility\TextScaleFactor`, read only); `app.manifest` (`PerMonitorV2`); `EdgeRow.cs` (footer) |
| Addresses a person may see in Resource Monitor or a firewall log (sgc-labs/PuddleJumper#8): many of them the people helped and the servers sharing uses; that it is normal for sharing like this is a judgement, not something observed; the sharing program does not browse or open files; the app does not show who they are and saves no list | `SnowflakeSummary.AddressesMore` (behind Learn more while sharing works) and the app README; the library's `proxy/lib/snowflake.go` (v2.15.4: `makePeerConnectionFromOffer` and `webrtcconn.go` `remoteIPFromSDP` for a person's address from their offer, UDP by WebRTC; `pollOffer`/`sendAnswer` to the Tor Project's server that matches people (TCP 443); `connectToRelay` to the Snowflake server with the address as `client_ip`; `DefaultSTUNURL` for Google and BlackBerry; the network check at `checkNATType`); `snowflake\host\host.go` (default servers; log through the address scrubber), `logcap.go` (SDP and candidate lines dropped), `state.go` `Totals` (counts only, no address, no country), `metrics.go` (no addresses on the page; country counts in memory); `docs\for-it-departments.md` (hosts and ports; line 79, nothing opens the PC's files; line 81, UDP checks go to whatever addresses the other side offers, private ones included, so an address may be on the person's own network, which is why the text says many); `snowflake\host\crashlog.go` (the crash record is written unscrubbed and scrubbed when sharing next starts, so a crash record can hold an address; the README says so); `snowflake.go:395-413` (`client_ip` sent to the Tor Project's server, held in memory while connected, not saved); `snowflake.go:479-615` (the offer); `logcap.go:140-144` (dropped lines). Not seen in a live Resource Monitor or firewall log: the process name `sgc-snowflake.exe` and the UDP appearance are read from the code. Nothing says the traffic cannot be read, only that Puddle Jumper does not show it |
| Address visible to the people helped | `AboutWindow.ShareText` (`SharingNotice.Both`, behind Legal, and what is shared); library help text `proxy/main.go:39`; #38. Not read from a Tor Project web page |
| The Tor Project's servers and the two STUN servers | `proxy/lib/snowflake.go:62-66` (broker, network check, Snowflake server, STUN); `snowflake\host\host.go:583-586` (the host always uses these) |
| Data goes only to the Tor Project's Snowflake server | `host.go:589` (pattern `snowflake.torproject.net$`), `snowflake.go:724` (`checkIsRelayURLAcceptable`); `snowflake\host\UPSTREAM.txt` (private addresses and non-TLS refused) |
| Does not change your own programs' internet use | The only network policy made is the speed limit for the proxy's program (`SnowflakeSetup.MakeLimit`) |
| Bridge advice | `TorOnPc.cs:53`; library help `proxy/main.go:39`; #38 |
| What is kept: totals, a log of about 2 MB with addresses scrubbed, a crash log, the helper's note, no visitor list; Keep logs and Delete logs; country counts with the shipped list, shown in the window | `UPSTREAM.txt` (log capped at 2 x 1 MB, addresses scrubbed, never unsafe logging; `data\crash.log`); `SupportLogStore` (the note, `docs\elevated-helper.md`, section Support log); `SettingsWindow` `AKeepLogs`, `ADeleteLogs`; `MainWindow.ApplyView` (`ACountries`); `docs\proxy-host-facts.md`; `docs\decisions.md` (country lists ship, sgc-labs/Chappaai#178); `src\PuddleJumper.App\README.md` "Countries". The earlier draft said `BundledGeoIpPin` is null: re-read it at release |
| Puddle Jumper writes no log or settings file; one Run value; the record the person saves | A search of `src\PuddleJumper.App` and `src\Sgc.Shell` finds one file write, `SupportReportFile.Write`, to the path the person chooses; `StartWithWindows.cs` |
| Contacts only the proxy on this PC; links only when pressed; no update check | `SnowflakeProxy.cs` (`http://127.0.0.1`), `AboutWindow.xaml.cs` `OnSource`, `StartFor` (the file beside the program first), `RefusalFixes.Apply` (`DownloadPage`); the app references Velopack for its install hooks only, with no update manager or source and the library told not to apply a package at start: test `NoUpdateCheckIsInTheAppSoTheNoUpdateCheckClaimStaysTrue`, `docs\packaging-puddle-jumper.md` "Updates: absent, on purpose" (re-check at release) |
| Installing: one MSI, for everyone, Program Files, one Start menu entry, no desktop icon, Windows may ask first, its pages carry Puddle Jumper's own picture, the first says what it is and that nobody who connects can reach your files (the sentence Set up gives, held by a test) (what makes it true: the section of `docs\proxy-host-facts.md` on what the people who connect can reach, the library's `datachannelHandler` and `copyLoop`), and the last where to see whether it is sharing; to update install over it; the refusal for a copy elsewhere | `tools\PjPack` (`PackPlan.cs`, `ReleaseInspector.cs`: `--instLocation PerMachine`, `--shortcuts StartMenuRoot`, `--msi --noPortable`, Setup.exe deleted), `tools\PjPack\InstallerReadme.txt`, `InstallerWelcome.txt`, `InstallerConclusion.txt` and `InstallerArt.cs` (#26), `docs\packaging-puddle-jumper.md` "What the MSI does" (read from the MSI's tables, not run), `RefusalFixes.cs` |
| An app still open at a quiet removal is ended first, before sharing is removed, and only that program | `Sgc.Core\ElevatedUninstall.cs` (`RunForUninstallAsync`), `InstalledAppEnder.cs`; tests `TheAppLeftOpenIsEndedFirstBefore...`, `AnotherHelperAtWorkMeansTheAppIsNotEnded...`; `docs\elevated-helper.md`; not yet seen in a VM |
| Remove Puddle Jumper: asks first, sharing then the app; the list of installed apps when the package is not certain; what is said when Windows' removal cannot start or is refused | `SettingsWindow.RemoveAllAsync`; `ConfirmCopy.RemoveApp` (the question, line and buttons); `AppUninstall` (`Plan`, `PressUninstall`, `Declined`, `CouldNotStart`); seen in the virtual machine (`docs\packaging-puddle-jumper.md`) |
| What it says about the network; checked with pages from the program's own code | `SnowflakeSummary.Running` (`LimitLine`, `Network`); `docs\proxy-host-facts.md` (NAT type); `HostGoldenPageTests` (the `host-metrics-nat-*.txt` pages) |
| LocalService, own identity, one privilege, folder administrators-only | `SnowflakeServiceCommands.cs` (`obj=`, `sidtype`, `privs`); `SnowflakeSetup.MakeFolder` (`AdminOnly.Check` in the lifecycle test) |
| Five jobs, one at a time, undo newest first | `SnowflakeOperations.Allowlist`; `ElevatedRunner.cs`; `docs\elevated-helper.md` |
| Library 2.15.4 unchanged; built twice to the same bytes; the pinned hash | `snowflake\host\UPSTREAM.txt`; `snowflake\build.ps1`; `.github\workflows\snowflake.yml`; `SnowflakeOperations.PinnedExeSha256` |
| Antivirus may wrongly flag the helper or the sharing program | #3, open on 6 Dec 2026 (the release check of antivirus false alarms); both programs unsigned (above) |
| Check the download: `Get-FileHash` gives SHA-256 unless told otherwise; the path is an example for a file saved in Downloads, where browsers save by default | `tools\Get-ReleaseSums.ps1` and step 13 of `docs\release-puddle-jumper.md` (the six programs, each taken out of the MSI); Microsoft's `Get-FileHash` reference (`-Algorithm` defaults to SHA256); the sentence says "if you saved the file in Downloads", so it claims no more than the example |
| Standard account refused | `WindowsElevation.CanApproveItself` and `ElevatedLauncher.NeedsAdministrator` (said before Windows' prompt); `ElevatedPeers.cs` (a helper run as another account is refused); `docs\elevated-helper.md`; seen in the virtual machine (`docs\packaging-puddle-jumper.md`), not on a real PC |
| Pause and a lower people limit disconnect; a higher limit waits until nobody is connected; 3 minutes at least; pause not kept across restarts | `host.go`: `restartGap`, `reload`, `checkLimit`, `reconcile`, `stopRun`, `runEvent` (#51) |
| The 0.8.0 beta's sharing program is older; Update sharing puts this version's in | The beta shipped the program built from bd35185's sources (SHA-256 7c491aaa…), without #51's host change; 0.9.0 pins d54fad0e…, built from its own tag (#75). `SharingProgramReader` / `SharingProgramUpdate.CheckAsync` offer Update sharing when the installed program differs from `SnowflakeOperations.PinnedExeSha256`; an upgrade keeps the installed program (`docs\packaging-puddle-jumper.md`) |
| Speed limit is a Windows policy; not measured | `WindowsSpeedLimits.cs`; #38 last comments |
| One proxy per PC, named for SGC Labs | `SnowflakeProxy.cs:17,43`; `SnowflakeSetup.cs:37`; `SnowflakeSetup.CheckBesideThisPc` (refuses another proxy) |
| Sharing outlives the app | `README.md:16-17`; `AppShell.ClosedToTrayNote` |
| Licence and source | `LICENSE`; `AboutWindow` (`LicenceOnline`, `SourceOnline`, `NoticesOnline`); `THIRD-PARTY-NOTICES.md` |
| Puddle Jumper has a new picture: a small spaceship that has just come out of a ring (the 0.8.0 beta had the old mark) | sgc-labs/PuddleJumper#53: `assets\logo-pj` (the icon, `mark.svg`, the tray's pixel maps), drawn in the windows by `src\PuddleJumper.App\PuddleJumperMark.cs` |
