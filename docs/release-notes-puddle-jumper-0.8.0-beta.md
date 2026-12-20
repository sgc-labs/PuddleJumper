# Puddle Jumper 0.8.0 beta (pre-release): release notes

Published on 5 Dec 2026 with the long text kept below. Shortened on 6 Dec 2026 to what a beginner needs before installing: what it is, how to install it, what it shares, its known problems and how to check the download. Everything between the two rules below is the text on the release page now. Its first line says that the beta is out of date. That line was added on 16 Dec 2026 and is not in the long text. Every other sentence in it is taken from the long text. The long text was checked against the code at the tagged commit (ba207c3). The long text and the table naming the source of each of its sentences are kept below the second rule. Two sentences are left out of the short text because they are under review. One is the sign-in start sentence. The other says when the installer runs Puddle Jumper with administrator rights. The word "Stargate" is never used in release text (`docs\decisions.md` line 6).

---

**Out of date. Use [Puddle Jumper 0.9.0](https://github.com/sgc-labs/PuddleJumper/releases/tag/puddle-jumper-v0.9.0) instead.** Only the newest release is supported.

## Puddle Jumper 0.8.0 beta

**An early test version.** Please try it and tell us what goes wrong on the [issues page](https://github.com/sgc-labs/PuddleJumper/issues). Report security problems privately, as `SECURITY.md` says. Version 0.9.0 will follow.

Puddle Jumper lets people in countries that block the internet reach the Tor network through your PC. You press **Set up** once and it runs in the background. You don't need a server, router settings or an open browser tab.

What changed in each version is in the [changelog](https://github.com/sgc-labs/PuddleJumper/blob/main/CHANGELOG.md).

### Install

1. Download `PuddleJumper-win.msi` below and run it.
2. This beta is not signed, so Windows will warn you. Choose **More info**, then **Run anyway**.
3. Open Puddle Jumper from the Start menu and press **Set up**. You need an administrator account.

It can't be installed if Smart App Control is switched on. To remove it, use Settings > Apps, or **Remove Puddle Jumper** in its own Settings. Sharing is removed with it.

### Before you set it up

- The people you help, and the Tor Project's servers, can see your PC's internet address. Google's and BlackBerry's servers also help set up each connection.
- It uses your internet data. Check your provider's terms, and ask first if the connection belongs to work, school or someone else.
- It doesn't make your own browsing private.
- If you run a Tor bridge on this PC, don't use Puddle Jumper there.

### Known problems

- It has the old logo. A new one comes in 0.9.0.
- It doesn't update itself. To update, install the next version over this one.
- It has only been tested on Windows 11, on one PC and in a virtual machine.
- Antivirus programs may wrongly flag it.
- If you raise **Limit people at once** in Settings while people are connected, sharing restarts and drops them. 0.9.0 waits until nobody is connected.
- More problems are on the [issues page](https://github.com/sgc-labs/PuddleJumper/issues).

### Check the download (optional)

In PowerShell, run `Get-FileHash "$HOME\Downloads\PuddleJumper-win.msi"`. The result must match `SHA256SUMS.txt` below.

Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---

## The long text, as first published on 5 Dec 2026

Kept as it was published. One sentence in it was wrong for the beta: that raising the people limit disconnects nobody. The beta's sharing program was built before the change that sentence describes. So a higher limit drops the people connected at once, as Known problems on the short page now says.

**This is a beta: an early test version, for people who are willing to try Puddle Jumper and report what goes wrong.** Report problems on the issues page of this project (https://github.com/sgc-labs/PuddleJumper/issues). Give the version About shows: 0.8.0-beta. Windows' list of apps in Settings shows it as 0.8.0. Report anything about security privately, as `SECURITY.md` describes. Puddle Jumper 0.9.0 will follow, and its installer is meant to install over this one. So far that upgrade has been tried only between test builds.

Puddle Jumper lets you help people in countries that block the open internet. While it is running, they can connect to the Tor network through your PC. It makes your PC a Tor Snowflake volunteer. You do not have to run a Tor server of your own (a relay), open ports on your router or keep a browser tab open.

Puddle Jumper is free software (GNU General Public License, version 3 or later). It is not made or endorsed by the Tor Project, which owns the name Tor.

### Known limits of this beta

- **It is not signed.** Windows will call the publisher unknown, and may hold the file back or warn you. Download it only from this page. If you know how, you can also check that the file is exactly the one published here (see Check the download, below). If your browser holds the file back because it is not commonly downloaded, choose to keep it. When you run the installer, Windows may show "Windows protected your PC". Choose More info, then Run anyway. Windows' question about permission will say "unknown publisher", here and each time Puddle Jumper asks for permission. A PC with Smart App Control switched on will block it. Smart App Control has no exception for one program. Windows Security > App & browser control shows whether it is on. If it is, this beta cannot be installed on that PC.
- **The logo is the old one.** The picture that stands for Puddle Jumper is the first one made. A redrawn one comes in 0.9.0.
- **Some checks have not been done on a real PC.** Not looked at yet: each of Puddle Jumper's windows with Windows' high contrast switched on. Also not looked at: setting up from a standard Windows account, one that is not an administrator. A virtual machine refused one politely; a real PC has not been tried. With sharing running, these have not been tried yet: changing the settings (how many people at once, the monthly limit, pausing on battery, a speed limit), closing the window to the tray and watching the tray follow it, restarting Windows while sharing is paused, **Continue sharing** after a pause, and **Remove sharing but keep the app**. Only the ring was looked at at each display size. The ring is shown before sharing is set up. The circle, triangle and diamond were not looked at. The most recent changes have been checked by the automated tests only. They are the Close button in Settings, the figures that count the people connected now, and the Learn more text about unknown addresses.
- **Problems we know about and that you might meet:**
  - If you press Update the list of countries or Add the list of countries in Settings while sharing is paused, the main window can say connections came from places that are not known. This lasts until sharing next starts again. Sharing and the totals are not affected.
  - The second figure in the main window says Since and the start of the month, for example Since 1 Dec. The start is the 1st, or the day chosen for the monthly limit in Settings. It says this even on a PC set up later in the month. What it counts is all inside that period, but it can read as if sharing has run since then.
  - When sharing is stopped and you have not opened the window, the tray says Checking… for the first three minutes after Puddle Jumper starts. Only then does it say Not running.
  - At a Scale above 150% (Settings > System > Display), the circle in the middle of the tray icon is drawn out of shape.
  - Windows' optional administrator protection runs programs that ask for permission as a separate account. The small program Puddle Jumper uses for administrator jobs refuses that account. So with it on, setting up and the other buttons that ask Windows for permission may not work. This has not been tried.
  - Windows Security or another antivirus may wrongly flag `PuddleJumper.Elevated.exe` or `sgc-snowflake.exe`, which are small and unsigned. The first is in `C:\Program Files\PuddleJumper\current`, and the second is in the `snowflake` folder beside it. If the first is held back, Set up and the other buttons that ask for permission fail. If the second is, sharing cannot start. Before you restore one, check its SHA-256 against `SHA256SUMS.txt` on this page. Please report the name your antivirus gave it in an issue.
  - Puddle Jumper may not be able to check whether a Tor bridge is on this PC. A bridge is another way of helping, set up separately. If you then choose to go ahead, setting up goes ahead even if a bridge is there, without the bridge warning.
  - Puddle Jumper has not yet been run for several days in a row. So how much memory it and the sharing program use over days is not measured.
  - Windows may sign you out, restart or lose power while Puddle Jumper is changing the settings or the country lists. That can leave a half-written file, which sharing then refuses at its next start.
- **There are no automatic updates.** Puddle Jumper does not look for a newer version. To update, download the next version's file from the Releases page of this project and install it over this one.

### Installing it

Download `PuddleJumper-win.msi` and run it. It installs Puddle Jumper for everyone who uses the PC, in `C:\Program Files\PuddleJumper`. It adds one entry to the Start menu and no desktop icon. Windows may ask for permission first. The first page says what Puddle Jumper is for. The last page says where to see whether it is sharing. To update, install the next release's file over this one. Removing Puddle Jumper stops sharing and removes its settings too. Puddle Jumper only sets itself up from this installed copy. A copy run from your Downloads folder, or from anywhere else, says so and offers a button. The installer and the removal have been tried in a virtual machine and on one real PC.

### What it does

- **Sets itself up with one button, Set up.** Windows asks for your permission first. While you use it, Puddle Jumper's window and tray run with your normal rights. Only a small separate program gets administrator rights, after you say yes. The installer also starts Puddle Jumper briefly for its own steps. It does so with administrator rights when you remove it from Windows' list of apps.
- **Says what Puddle Jumper is doing in a few words**, in its window and in the tray's tooltip. For example: "Ready to share", "Helping 3 people" or "Paused". Where it helps, the window adds one short line on what to do or what happens next. It adds a button when one fits, such as Start sharing. The reason, when there is one, is kept behind Learn more. The tray icon carries a small mark for each state: a circle when it is working, a ring when it is paused, a triangle for a warning and a diamond for a problem. The colour is never the only signal.
- **Start sharing, Pause sharing, Continue sharing and Switch sharing on**, in the window and in the tray menu.
- **Shows what it has done** in two figures: how many connections there have been, those still open included, and how much data has passed through. It shows these for today and since the current period began. Once connections have finished, it also says which countries they came from, since Puddle Jumper last started up.
- **Settings**: how many people at once (1 to 200), and a monthly data limit of 1 GB and up. Sent and received data count together, and you choose the day of the month the limit starts again (1 to 28). There is also a speed limit of 1 megabit a second and up. On a PC that has a battery, you can pause sharing while it runs on battery. A desktop PC is not shown the choice. **Update sharing** shows there and in the main window, only when the sharing program needs updating. It first says what it does. It takes a few seconds, and anyone being helped reconnects. If sharing is paused, it runs for up to 30 seconds and is then paused again. If Puddle Jumper is updated while Settings is open, the window says so and offers **Open the new version**. **Remove Puddle Jumper** and **Remove sharing but keep the app** are there too. **Close** leaves without saving. If you changed something and did not save it, it asks first.
- **Starts with Windows**: once it is set up, sharing starts a short while after Windows starts. Puddle Jumper itself starts when you sign in only if you tick "Start when I sign in to Windows" in the tray menu. It then sits in the tray without opening its window. Sharing starts a minute or two after Windows does. So for its first three minutes, if Puddle Jumper cannot yet reach sharing, its tray icon says "Checking…" and not "Not running". After that it says "Not running". If you open the window in those minutes, there are two cases. When Windows says sharing is stopped, it says "Not running" with Start sharing at once. Learn more then adds that sharing may still start by itself, because Windows starts it a minute or two after the PC starts. Otherwise it says "Sharing is not ready yet", with Start sharing after 15 seconds. When Windows then says sharing is starting, "Not running" gives way to "Checking…" in the first 15 seconds, and to "Sharing is not ready yet" after them. Sharing coming back by itself after Windows restarts has not yet been seen on a real PC.
- Follows Windows' light and dark colours, and works with high contrast and with Windows' animation settings. It runs one copy at a time. Closing the window hides it to the tray. "Close Puddle Jumper" in the tray menu ends the app. Sharing carries on either way.
- Follows Windows' Settings > Accessibility > Text size (100% to 225%). The text in every window and in the tray menu grows with it, and so do the windows. They keep following it while the app runs. It is drawn at the scale of each screen it is on. Windows draws its own permission question, its box for saving a file and its notification from the tray, so these are not covered. Narrator was used on 5 Dec 2026 only to hear the tray menu's start-with-Windows entry and the main window's headline. Nothing else was heard with a screen reader. The windows were not looked at on a display with Scale above 150%.

When you press Set up, Puddle Jumper starts with these choices: 10 people at once, no monthly limit, no speed limit, and paused while on battery (a choice Settings shows only on a PC that has a battery). You can change these in Settings.

### What it shares, and with whom

Read this before you set it up.

- **The people you help can see your PC's network address.** That is how this kind of sharing works.
- **The Tor Project's servers know it too.** Puddle Jumper contacts the Tor Project's server that matches people with volunteers, and a server that checks your network. It also contacts the Tor Project's Snowflake server, which receives the data you pass on. Two more servers help set up each connection by finding your PC's public address. One is run by Google and one by BlackBerry.
- **Resource Monitor and your firewall's log may show addresses you do not recognise.** Many will be the people being helped and the servers sharing uses: the Tor Project's, Google's and BlackBerry's. That is normal for sharing like this. The sharing program does not browse or open your files. Puddle Jumper does not show who the people are and does not save a list of them. The same words are behind Learn more in the main window while sharing works.
- **What passes through is other people's data.** It goes from them, through your PC, to the Tor Project's Snowflake server. It is set to refuse any other destination. Puddle Jumper does not show it to you.
- **Your internet provider carries it like any other traffic, and it counts against your data.** Check your provider's terms. If the connection is a work, school or shared one, check whose it is.
- **It does not change how your own programs use the internet**, and it does not make your own browsing private.
- **If a Tor bridge runs on the same PC, don't set Puddle Jumper up there.** A bridge is a different way of helping, which you would have set up yourself. It works best when its address stays hidden. Sharing shows that address to everyone it helps. Puddle Jumper warns you and recommends against it, but you can still go ahead.

What is kept on your PC: Puddle Jumper keeps its totals (connection and data counts) in its own folder. The same folder holds a short log, about 2 MB at most, in which network addresses are scrubbed. It also holds a log of crashes and a short note of what was done each time Windows asked for your permission. Switching **Keep logs** off in Settings stops the logs and the note. **Delete logs** deletes what is kept; the totals stay. It keeps no list of the people it helped. It counts the connections by country, using Tor's list of countries that ships in the install. Its window says which countries they came from. Its window and tray write no log and no settings file. They write one value in your own Windows sign-in list, and only if you tick the tray menu entry. Apart from that, they write only the file you choose to save with **Save a log file** in About.

What its window and tray contact: only the sharing on your own PC. It opens a web page only when you press a button for one: Source code in the About window, Licence or Other software there when the file is not beside the program, and Open the download page when a copy that is not installed is refused. There are no accounts, no analytics and, in this version, no update check: to update, install the next release.

### How it is kept safe

- Sharing runs as its own Windows service under the low-privilege LocalService account. It has its own identity, and every privilege but one is taken away. Its folder can be changed only by administrators.
- Windows is asked for permission once for each time sharing is set up, settings are changed or sharing is removed. The part that runs with administrator rights does one of five jobs, one at a time. Nothing else can ask it for more. A job that fails part-way puts back what it changed, newest first, and says so.
- The sharing program is built from the Tor Project's own library, version 2.15.4, used unchanged. It is built with a pinned Go toolchain, twice to the same bytes, on GitHub. Puddle Jumper installs only the program whose SHA-256 it was built with.

### More about how it behaves

- **Setting up needs an administrator account.** If you are signed in with a standard account, Puddle Jumper says so before Windows asks anything, and changes nothing; it works when you are signed in as an administrator and answer Yes. (Tried in a virtual machine only.)
- **Pausing, or lowering how many people can use it at once, disconnects anyone Puddle Jumper is helping.** It then waits at least 3 minutes before it helps again. Raising the number, or removing the limit, disconnects nobody who is connected: the new number takes effect the next time nobody is connected, and sharing then stops for at least 3 minutes while it starts again (#51). A pause lasts until you press Continue sharing or the PC restarts: after a restart, sharing starts again by itself.
- **What Puddle Jumper says about your network** (whether it limits who you can help) has been seen on one real PC so far.
- **The speed limit** is a Windows rule for Puddle Jumper's own sharing program. Whether it holds all of what that program sends has not been measured.
- **The countries start again from nothing** each time Windows starts sharing again (after a restart of the PC, say; a pause does not reset them), and they count connections that have finished, not people.
- **One copy of sharing per PC, shared with Chappa'ai.** Puddle Jumper and the Chappa'ai app share one copy of sharing: if Chappa'ai set sharing up, Puddle Jumper shows and controls that one, and Remove Puddle Jumper or Remove sharing but keep the app removes it (removing Puddle Jumper from Windows' list of apps leaves it as it is). Because it belongs to neither app, Windows' own lists show it under SGC Labs, who make both: a service called SgcSnowflake, shown as "SGC Labs Snowflake proxy", in `C:\ProgramData\SGC Labs\Snowflake`.
- **Remove Puddle Jumper** in Settings asks first, stops sharing, deletes its files and settings, and then Windows removes the app. If Puddle Jumper cannot tell for certain which installed package it is, it opens Windows' list of installed apps instead and says what to press; if Windows' removal cannot be started, or you say no to Windows, it says how to remove the app from that list. (Tried in a virtual machine so far.)
- **Removing it from Windows' list of apps stops sharing too**, and removes its settings, with no question asked: Windows' own removal cannot ask. Because nobody is asked, it removes only sharing Puddle Jumper set up; sharing the Chappa'ai app set up is left as it is. Updating to a newer version keeps sharing as it is, with the sharing program it had; **Update sharing** in Settings puts the newer one in when you press it. If sharing cannot be stopped in time (about a minute), Windows removes the app anyway and sharing is left running; installing Puddle Jumper again and pressing Remove sharing but keep the app, then removing the app, clears it. If Puddle Jumper is still open when it is removed this way with no window shown, it is ended first, before sharing is removed, and only that one program. (Tried in a virtual machine, and once from Settings > Apps on a real PC.)
- **Remove sharing but keep the app** is also in Settings, for when you want to stop sharing and keep Puddle Jumper installed.
- **Tested on** Windows 11, 64-bit: one PC, and a Windows 11 virtual machine (a pretend PC that runs inside another) for the installer; Windows 10 and other versions have not been tried. On one real PC the installer, sharing, the removal, the tray, starting when you sign in and Narrator were looked at.

### Check the download

The SHA-256 of `PuddleJumper-win.msi`, and of `PuddleJumper.Elevated.exe` and `sgc-snowflake.exe` inside it, are in `SHA256SUMS.txt` on this page. In PowerShell: `Get-FileHash "$HOME\Downloads\PuddleJumper-win.msi" -Algorithm SHA256` (if you saved the file in Downloads). That gives the file's fingerprint, and it must be the same as the one in `SHA256SUMS.txt`. To open PowerShell: open Start, type PowerShell and press Enter.

### Licence and source

GPL-3.0-or-later. The source, the licence and the notices for the other software Puddle Jumper contains (including the Tor Project's own library that does the sharing, BSD-3-Clause, and its Go modules) are with the source code and on the About window's buttons: https://github.com/sgc-labs/PuddleJumper

## For the person publishing: where each sentence comes from

| Sentence or fact | Source |
|---|---|
| What Puddle Jumper is (the opening sentence); no ports, relay or browser needed | `src\PuddleJumper.App\README.md` (opening); `Wording.cs` `SharingNotice.What` (the same sentence in the window shown before Set up; About says a shorter one, `AboutWindow.Sentence`); the Tor Project's proxy README ("standalone (not browser-based)", `proxy/README.md` in the library) |
| Not affiliated; Tor is the Tor Project's name | `AboutWindow.xaml` `ASnowflake` (`AboutWindow.SnowflakeText`) and `ANotAffiliated`, behind Legal, and what is shared; `docs\decisions.md` |
| Unsigned; SmartScreen and Smart App Control behaviour | Checked 1 Dec 2026 against Microsoft's pages; to be re-tested with a downloaded copy |
| Set up with one button, Windows' prompt, app never elevated | `MainWindow.xaml.cs` `SetUpWithHelper`; `RunAsHelperStarter` (`runas`) |
| A few words, a line and Learn more; the tray shapes; colour never the only signal | `SnowflakeSummary.cs` (headline, line, `More`); `TrayModel.cs` (the tooltip is `Puddle Jumper - ` and the headline); #35 comment (circle, ring, triangle, diamond); `MainWindow.xaml.cs` (screen-reader names) |
| Start, Pause, Continue in window and tray | `SnowflakeServiceControl.ActionFor`; `TrayModel.Of` |
| Connections finished and data, today and since the period began; the countries | `SnowflakeSummary.Figures`; `CountryNames.Sentence` (`MainWindow` `ACountries`, only while counts are on); host `sgc_snowflake_day_*` and `month_*` (`docs\proxy-host-facts.md`) |
| Settings ranges, defaults, sent and received together (point 16 of #32: the switch's help and the box's name say it, and the note behind the "i" says "Sent and received count together.") | `SnowflakeSettingsForm.cs`; `snowflake\host\config.go:28-34` (in and out together); `SnowflakeConf.cs:11` (1 GB is 1,000,000 KB) |
| Settings' Close leaves without saving and asks first when something was changed (#46) | `SettingsWindow.OnClosing`, `HasUnsavedChanges`; `SettingsCloseTests` |
| Setup defaults: 10, none, none, battery on | `MainWindow.xaml.cs` `SetupArguments`; no `rateMbit` is sent |
| The proxy starts with Windows | `SnowflakeServiceCommands.DelayedStart`, which setting up sharing runs (`SnowflakeSetup`) |
| Start when I sign in: off until ticked, tray only | `StartWithWindows.cs`; `AppShell.StartsInTray` |
| Light and dark, high contrast, animation settings, one copy, close to tray | `App.xaml` (`ThemeMode="System"`); `MotionPreference.cs`; `AppShell.cs`; `SingleInstance` |
| Follows Windows' Text size; per-monitor DPI | `TextScale.cs` (reads `HKCU\Software\Microsoft\Accessibility\TextScaleFactor`, read only); `app.manifest` (`PerMonitorV2`); `EdgeRow.cs` (footer) |
| Addresses a person may see in Resource Monitor or a firewall log (sgc-labs/PuddleJumper#8): many of them the people helped and the servers sharing uses; that it is normal for sharing like this is a judgement, not something observed; the sharing program does not browse or open files; the app does not show who they are and saves no list | `SnowflakeSummary.AddressesMore` (behind Learn more while sharing works) and the app README; the library's `proxy/lib/snowflake.go` (v2.15.4: `makePeerConnectionFromOffer` and `webrtcconn.go` `remoteIPFromSDP` for a person's address from their offer, UDP by WebRTC; `pollOffer`/`sendAnswer` to the Tor Project's server that matches people (TCP 443); `connectToRelay` to the Snowflake server with the address as `client_ip`; `DefaultSTUNURL` for Google and BlackBerry; the network check at `checkNATType`); `snowflake\host\host.go` (default servers; log through the address scrubber), `logcap.go` (SDP and candidate lines dropped), `state.go` `Totals` (counts only, no address, no country), `metrics.go` (no addresses on the page; country counts in memory); `docs\for-it-departments.md` (hosts and ports; line 79, nothing opens the PC's files; line 81, UDP checks go to whatever addresses the other side offers, private ones included, so an address may be on the person's own network, which is why the text says many); `snowflake\host\crashlog.go` (the crash record is written unscrubbed and scrubbed when sharing next starts, so a crash record can hold an address; the README says so); `snowflake.go:395-413` (`client_ip` sent to the Tor Project's server, held in memory while connected, not saved); `snowflake.go:479-615` (the offer); `logcap.go:140-144` (dropped lines). Not seen in a live Resource Monitor or firewall log: the process name `sgc-snowflake.exe` and the UDP appearance are read from the code. Nothing says the traffic cannot be read, only that Puddle Jumper does not show it |
| Address visible to the people helped | `AboutWindow.ShareText` (`SharingNotice.Both`, behind Legal, and what is shared); library help text `proxy/main.go:39`; #38. Not read from a Tor Project web page |
| The Tor Project's servers and the two STUN servers | `proxy/lib/snowflake.go:62-66` (broker, network check, Snowflake server, STUN); `snowflake\host\host.go:583-586` (the host always uses these) |
| Data goes only to the Tor Project's Snowflake server | `host.go:589` (pattern `snowflake.torproject.net$`), `snowflake.go:724` (`checkIsRelayURLAcceptable`); `snowflake\host\UPSTREAM.txt` (private addresses and non-TLS refused) |
| Does not change your own programs' internet use | The only network policy made is the speed limit for the proxy's program (`SnowflakeSetup.MakeLimit`) |
| Bridge advice | `TorOnPc.cs:53`; library help `proxy/main.go:39`; #38 |
| What is kept: totals, a log of about 2 MB with addresses scrubbed, a crash log, the helper's note, no visitor list; Keep logs and Delete logs; country counts with the shipped list, shown in the window | `UPSTREAM.txt` (log capped at 2 x 1 MB, addresses scrubbed, never unsafe logging; `data\crash.log`); `SupportLogStore` (the note, `docs\elevated-helper.md`, section Support log); `SettingsWindow` `AKeepLogs`, `ADeleteLogs`; `MainWindow.ApplyView` (`ACountries`); `docs\proxy-host-facts.md`; `docs\decisions.md` (country lists ship); `src\PuddleJumper.App\README.md` "Countries". The earlier draft said `BundledGeoIpPin` is null: re-read it at release |
| Puddle Jumper writes no log or settings file; one Run value; the record the person saves | A search of `src\PuddleJumper.App` and `src\Sgc.Shell` finds one file write, `SupportReportFile.Write`, to the path the person chooses; `StartWithWindows.cs` |
| Contacts only the proxy on this PC; links only when pressed; no update check | `SnowflakeProxy.cs` (`http://127.0.0.1`), `AboutWindow.xaml.cs` `OnSource`, `StartFor` (the file beside the program first), `RefusalFixes.Apply` (`DownloadPage`); the app references Velopack for its install hooks only, with no update manager or source and the library told not to apply a package at start: test `NoUpdateCheckIsInTheAppSoTheNoUpdateCheckClaimStaysTrue`, `docs\packaging-puddle-jumper.md` "Updates: absent, on purpose" (re-check at release) |
| Installing: one MSI, for everyone, Program Files, one Start menu entry, no desktop icon, Windows may ask first, its pages carry Puddle Jumper's own picture, the first says what it is and the last where to see whether it is sharing; to update install over it; the refusal for a copy elsewhere | `tools\PjPack` (`PackPlan.cs`, `ReleaseInspector.cs`: `--instLocation PerMachine`, `--shortcuts StartMenuRoot`, `--msi --noPortable`, Setup.exe deleted), `tools\PjPack\InstallerReadme.txt`, `InstallerWelcome.txt`, `InstallerConclusion.txt` and `InstallerArt.cs` (#26), `docs\packaging-puddle-jumper.md` "What the MSI does" (read from the MSI's tables, not run), `RefusalFixes.cs` |
| An app still open at a quiet removal is ended first, before sharing is removed, and only that program | `Sgc.Core\ElevatedUninstall.cs` (`RunForUninstallAsync`), `InstalledAppEnder.cs`; tests `TheAppLeftOpenIsEndedFirstBefore...`, `AnotherHelperAtWorkMeansTheAppIsNotEnded...`; `docs\elevated-helper.md`; not yet seen in a VM |
| Remove Puddle Jumper: asks first, sharing then the app; the list of installed apps when the package is not certain; what is said when Windows' removal cannot start or is refused | `SettingsWindow.RemoveAllAsync`; `AppUninstall` (`Plan`, `Question`, `PressUninstall`, `Declined`, `CouldNotStart`); seen in the virtual machine (`docs\packaging-puddle-jumper.md`) |
| What it says about the network; checked with pages from the program's own code | `SnowflakeSummary.Running` (`LimitLine`, `Network`); `docs\proxy-host-facts.md` (NAT type); `HostGoldenPageTests` (the `host-metrics-nat-*.txt` pages) |
| LocalService, own identity, one privilege, folder administrators-only | `SnowflakeServiceCommands.cs` (`obj=`, `sidtype`, `privs`); `SnowflakeSetup.MakeFolder` (`AdminOnly.Check` in the lifecycle test) |
| Five jobs, one at a time, undo newest first | `SnowflakeOperations.Allowlist`; `ElevatedRunner.cs`; `docs\elevated-helper.md` |
| Library 2.15.4 unchanged; built twice to the same bytes; the pinned hash | `snowflake\host\UPSTREAM.txt`; `snowflake\build.ps1`; `.github\workflows\snowflake.yml`; `SnowflakeOperations.PinnedExeSha256` |
| Standard account refused | `WindowsElevation.CanApproveItself` and `ElevatedLauncher.NeedsAdministrator` (said before Windows' prompt); `ElevatedPeers.cs` (a helper run as another account is refused); `docs\elevated-helper.md`; seen in the virtual machine (`docs\packaging-puddle-jumper.md`), not on a real PC |
| Pause and a lower people limit disconnect; a higher limit waits until nobody is connected; 3 minutes at least; pause not kept across restarts | `host.go`: `restartGap`, `reload`, `checkLimit`, `reconcile`, `stopRun`, `runEvent` (#51). Wrong for the beta: its program (7c491aaa…) was built from bd35185's sources, before #51's host change (#75) |
| Speed limit is a Windows policy; not measured | `WindowsSpeedLimits.cs`; #38 last comments |
| One proxy per PC, named for SGC Labs | `SnowflakeProxy.cs:17,43`; `SnowflakeSetup.cs:37`; `SnowflakeSetup.CheckBesideThisPc` (refuses another proxy) |
| Sharing outlives the app | `README.md:16-17`; `AppShell.ClosedToTrayNote` |
| Licence and source | `LICENSE`; `AboutWindow` (`LicenceOnline`, `SourceOnline`, `NoticesOnline`); `THIRD-PARTY-NOTICES.md` |
| What a beta is here; where to report; 0.9.0 installs over it; About shows 0.8.0-beta; the MSI holds 0.8.0 (Windows' list of apps shows 0.8.0, which is expected) | Issue #66; `SECURITY.md` (private reporting is on: `gh api repos/sgc-labs/PuddleJumper/private-vulnerability-reporting`, 5 Dec 2026); `Directory.Build.props` (`VersionPrefix` 0.8.0, `VersionSuffix` beta); `AboutWindow.VersionOf`; `PackPlan.VersionFromProps` (the three numbers go to vpk and the MSI); `PjPackPlanTests.TheVersionTheBuildMadeIsTheOneThatIsPacked`. A pack made on 5 Dec 2026 read back the MSI's ProductVersion as 0.8.0.0, its RustAppVersion as 0.8.0 and the package as 0.8.0. The MSI's Upgrade table leaves 0.8.0.0 itself out of both rows and each pack has a new ProductCode, so a test pack of 0.8.0 or a 0.9.x test build must be removed first (`docs\release-puddle-jumper.md`). The upgrade over this one is from `ReleaseInspector` (a newer MSI replaces an older one by the upgrade code), not run |
| The known limits above | The mark: #53. Real-PC checks: `docs\release-puddle-jumper.md`, steps 7 and 8, results of 5 Dec 2026. #62: `SnowflakeGeoIpUpdate` (`_wasRunning` is true only for a running service, not a paused one). #55: `SnowflakeSummary.Figures` (the label is the period's start). #14: `ProxyStatus.SignInGrace` (3 minutes), `SnowflakeSummary.Looking`. sgc-labs/sgc-shared#16 (open). #5 and #3: the issues, not code. #2: `SnowflakeSetup.CheckBesideThisPc` (the bridge check is skipped when the person has said go ahead). #10: the issue (no soak run yet). #7: the issue (the helper rewrites the settings file and country lists in place). #57: the issue (the installer's hooks start `PuddleJumper.App.exe`; `src\PuddleJumper.App\README.md`, the entry on what is kept on this PC). No update check: the row above on contacts |
