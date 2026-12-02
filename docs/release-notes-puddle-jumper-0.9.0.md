# Puddle Jumper 0.9.0 (pre-release): draft release notes

**Draft.** Written 2 Dec 2026 against main at bf491e4; the installing section and the update claim were re-read on 3 Dec 2026 against main at 0488104. Everything between the two rules below is the text for the release page; everything outside them is for whoever publishes it. A sentence marked `[to check]` depends on a check or a fix that is not done yet (named in `docs\release-puddle-jumper.md`): fix or test it, then take the marker out, or delete the sentence. The table at the end names the code or source behind each sentence. The word "Stargate" is never used in release text (`docs\decisions.md` line 6). "Snowflake" appears only as the name of the Tor Project's tool, and is kept out of titles and tags as a suggestion of the author, not a recorded decision: the owner can overrule it.

---

## Puddle Jumper 0.9.0

Puddle Jumper helps people in countries that block Tor. It runs a Snowflake proxy on your Windows PC: a small program from the Tor Project that lets someone whose internet is censored connect through your connection for a little while, then move on. You do not have to run a Tor relay, open ports on your router or keep a browser tab open.

Puddle Jumper is free software (GNU General Public License, version 3 or later). It is not made or endorsed by the Tor Project, which owns the name Tor.

**This is a pre-release and it is not code-signed.** Windows may show "Windows protected your PC" when you run it: choose More info, then Run anyway. A PC with Smart App Control switched on will block it, and Smart App Control has no exception for one program. `[to check against a downloaded copy]`

### Installing it

Download `PuddleJumper-win.msi` and run it. It installs Puddle Jumper for everyone who uses the PC, in `C:\Program Files\PuddleJumper`, and adds one entry to the Start menu (no desktop icon). Windows may ask for permission first. The first page after the welcome says that uninstalling does not remove the proxy (see Known limits). To update, install the next release's file over this one; to remove Puddle Jumper, use Windows' Settings, Apps. Puddle Jumper only sets the proxy up from this installed copy: a copy run from your Downloads folder, or unzipped anywhere you can change, tells you so and offers a button. `[to check: nobody has run the installer yet]`

### What it does

- **Sets the proxy up with one button.** Windows asks for your permission first. Puddle Jumper itself never runs as an administrator.
- **Says what the proxy is doing in one sentence**, in its window and in the tray: ready, helping some number of people right now, paused, or what is wrong and what to press. The tray icon carries a small mark for each state: a circle when it is working, a ring when it is paused, a triangle for a warning and a diamond for a problem. The colour is never the only signal.
- **Start, Pause and Continue**, in the window and in the tray menu.
- **Shows what it has done**: how many connections have finished, and how much data has passed through, today and since the current period began.
- **Settings**: how many people at once (1 to 200), a monthly data limit (1 GB and up, sent and received together, with the day of the month it starts again, 1 to 28), a speed limit (1 megabit a second and up), and pausing while the PC runs on battery. **Remove the proxy** is there too.
- **Starts with Windows**: the proxy does, once it is set up, a short while after Windows starts. Puddle Jumper itself starts when you sign in only if you tick "Start when I sign in to Windows" in the tray menu; it then sits in the tray without opening its window.
- Follows Windows' light and dark colours, works with high contrast and with Windows' animation settings, and runs one copy at a time. Closing the window hides it to the tray; "Close Puddle Jumper" in the tray menu ends the app. The proxy carries on either way.
- Follows Windows' Settings > Accessibility > Text size (100% to 225%): the text in every window and in the tray menu, and the windows themselves, grow with it, and keep following it while the app runs. Drawn at the scale of each screen it is on. Windows' own confirmation boxes are Windows' to draw and are not covered. Not tested with a screen reader or on a 200% display.

When you press Set up, the proxy starts with these choices: 10 people at once, no monthly limit, no speed limit, and paused while on battery. You can change all four in Settings.

### What it shares, and with whom

Read this before you set it up.

- **The people you help can see your PC's network address.** That is how a Snowflake proxy works.
- **The Tor Project's servers know it too.** The proxy contacts the Tor Project's server that matches people with proxies, a server that checks your network, and the Tor Project's Snowflake server, which receives the data you pass on. Two more servers help set up each connection by finding your PC's public address: one run by Google and one by BlackBerry.
- **What passes through is other people's data.** It goes from them, through your PC, to the Tor Project's Snowflake server, and the proxy is set to refuse any other destination. Puddle Jumper does not show it to you.
- **Your internet provider carries it like any other traffic, and it counts against your data.** Check your provider's terms, and if the connection is a work, school or shared one, whose it is.
- **It does not change how your own programs use the internet**, and it does not make your own browsing private.
- **If a Tor bridge runs on the same PC, don't set a proxy up there.** A bridge works best when its address stays hidden, and a proxy shows that address to everyone it helps. Puddle Jumper warns you and recommends against it; you can still go ahead. `[to check: the wording of the warning is being changed, finding 14 of #181]`

What is kept on your PC: the proxy keeps its totals (connection and data counts) and a short log, about 2 MB at most, in which network addresses are scrubbed, in its own folder. It keeps no list of the people it helped. In this version it does not count them by country. Puddle Jumper itself writes no log and no settings file; the only thing it writes is one value in your own Windows sign-in list, and only if you tick the tray menu entry.

What Puddle Jumper itself contacts: only the proxy on your own PC. It opens a web page only when you press Licence, Source code or Other software in the About window and the file is not beside the program. There are no accounts, no analytics and, in this version, no update check: to update, install the next release.

### How it is kept safe

- The proxy runs as its own Windows service under the low-privilege LocalService account, with its own identity and with every privilege but one taken away. Its folder can be changed only by administrators.
- Windows is asked for permission once for each set-up, change of settings or removal. The part that runs with administrator rights does one of four jobs, one at a time, and nothing else can ask it for more. A job that fails part-way puts back what it changed, newest first, and says so.
- The proxy program is built from the Tor Project's proxy library (version 2.15.4, used unchanged) with a pinned Go toolchain, built twice to the same bytes on GitHub, and Puddle Jumper installs only the program whose SHA-256 it was built with.

### Known limits

- **Not signed** (above).
- **Setting up needs an administrator account.** If you are signed in with a standard account and Windows asks for an administrator's password, Set up is expected to refuse; it works when you are signed in as an administrator and answer Yes. `[to check]`
- **Pausing, or changing how many people at once, disconnects anyone using the proxy.** It then waits at least 3 minutes before it helps again. A pause is not remembered when Windows restarts: the proxy runs again afterwards. `[to check on a real restart]`
- **The line about your network type** (whether it works with everyone or fewer people) is not reliable in this version. `[remove this line when finding 1 of #181 is fixed and checked on a live proxy]`
- **The speed limit** is a Windows rule for the proxy's own program. Whether it holds all of the proxy's traffic has not been measured. `[to check in step 8 of the release checklist]`
- **No country figures** in this version.
- **One proxy per PC, and it is named for Midway.** Puddle Jumper and the Midway app share one proxy: if Midway set one up, Puddle Jumper shows and controls that one, and Remove removes it. Windows lists it as "Midway Snowflake proxy". `[delete if the names change before release]`
- **Remove both at once**: in the installed Puddle Jumper, press Settings, then "Remove the proxy and Puddle Jumper". It asks first, removes the proxy, and then Windows removes Puddle Jumper (if it cannot start that, it opens Windows' list of installed apps and says what to press). `[to check on a real install]`
- **Or remove the proxy before you uninstall Puddle Jumper yourself**: open it, press Settings, then "Remove the proxy". The proxy is separate from the app and keeps running after the app is closed, and uninstalling Puddle Jumper does not stop or remove it. The installer's first page says the same. `[to check on a real install and uninstall]`
- **Tested on** Windows 11 on one PC, 64-bit; Windows 10 and other versions have not been tried. `[fill from the real-PC checks]`

### Check the download

The SHA-256 of `PuddleJumper-win.msi` is in `SHA256SUMS.txt` on this page. In PowerShell: `Get-FileHash PuddleJumper-win.msi -Algorithm SHA256`. `[add the values]`

### Licence and source

GPL-3.0-or-later. The source, the licence and the notices for the other software Puddle Jumper contains (including the Tor Project's proxy library, BSD-3-Clause, and its Go modules) are in the repository and on the About window's buttons: https://github.com/sgc-labs/Midway

---

## For the person publishing: where each sentence comes from

| Sentence or fact | Source |
|---|---|
| What the proxy is; no ports, relay or browser needed | `src\PuddleJumper.App\README.md` lines 5-7; the Tor Project's proxy README ("standalone (not browser-based)", `proxy/README.md` in the library) |
| Not affiliated; Tor is the Tor Project's name | `AboutWindow.xaml:28`, `docs\decisions.md` |
| Unsigned; SmartScreen and Smart App Control behaviour | #98 (checked 1 Dec 2026 against Microsoft's pages); to be re-tested with a downloaded copy (#60) |
| Set up with one button, Windows' prompt, app never elevated | `MainWindow.xaml.cs` `SetUpWithHelper`; `RunAsHelperStarter` (`runas`) |
| One sentence; the tray shapes; colour never the only signal | `SnowflakeSummary.cs`; `TrayModel.cs`; #170 comment (circle, ring, triangle, diamond); `MainWindow.xaml.cs` (screen-reader names) |
| Start, Pause, Continue in window and tray | `SnowflakeServiceControl.ActionFor`; `TrayModel.Of` |
| Connections finished and data, today and since the period began | `SnowflakeSummary.Totals`; host `midway_snowflake_day_*` and `month_*` (`docs\proxy-host-facts.md`) |
| Settings ranges, defaults, "sent and received together" (the label does not say it yet, finding 16 of #181) | `SnowflakeSettingsForm.cs`; `snowflake\host\config.go:28-34` (in and out together); `SnowflakeConf.cs:11` (1 GB is 1,000,000 KB) |
| Setup defaults: 10, none, none, battery on | `MainWindow.xaml.cs` `SetupArguments`; no `rateMbit` is sent |
| The proxy starts with Windows | `SnowflakeServiceCommands.DelayedStart`; the "Starting it with Windows" step |
| Start when I sign in: off until ticked, tray only | `StartWithWindows.cs`; `AppShell.StartsInTray` |
| Light and dark, high contrast, animation settings, one copy, close to tray | `App.xaml` (`ThemeMode="System"`); `MotionPreference.cs`; `AppShell.cs`; `SingleInstance` |
| Follows Windows' Text size; per-monitor DPI | `TextScale.cs` (reads `HKCU\Software\Microsoft\Accessibility\TextScaleFactor`, read only); `app.manifest` (`PerMonitorV2`); `EdgeRow.cs` (footer) |
| Address visible to the people helped | `AboutWindow.xaml.cs:24`; library help text `proxy/main.go:39`; #125. Not read from a Tor Project web page |
| The Tor Project's servers and the two STUN servers | `proxy/lib/snowflake.go:62-66` (broker, network check, Snowflake server, STUN); `snowflake\host\host.go:583-586` (the host always uses these) |
| Data goes only to the Tor Project's Snowflake server | `host.go:589` (pattern `snowflake.torproject.net$`), `snowflake.go:724` (`checkIsRelayURLAcceptable`); `snowflake\host\UPSTREAM.txt` (private addresses and non-TLS refused) |
| Does not change your own programs' internet use | The only network policy made is the speed limit for the proxy's program (`SnowflakeSetup.MakeLimit`) |
| Bridge advice | `TorOnPc.cs:53`; library help `proxy/main.go:39`; #125 |
| What is kept: totals, a log of about 2 MB with addresses scrubbed, no visitor list, no country | `UPSTREAM.txt` (log capped at 2 x 1 MB, addresses scrubbed, never unsafe logging); `docs\proxy-host-facts.md`; `SnowflakeOperations.BundledGeoIpPin` is null |
| Puddle Jumper writes no log or settings file; one Run value | A search of `src\PuddleJumper.App` and `src\Midway.Shell` finds no file write; `StartWithWindows.cs` |
| Contacts only the proxy on this PC; links only when pressed; no update check | `SnowflakeProxy.cs` (`http://127.0.0.1`), `AboutWindow.xaml.cs` `Open`; the app references Velopack for its install hooks only, with no update manager or source and the library told not to apply a package at start: test `NoUpdateCheckIsInTheAppSoTheNoUpdateCheckClaimStaysTrue`, `docs\packaging-puddle-jumper.md` "Updates: absent, on purpose" (re-check at release) |
| Installing: one MSI, for everyone, Program Files, one Start menu entry, no desktop icon, Windows may ask first, first page about the proxy; to update install over it; the refusal for a copy elsewhere | `tools\PjPack` (`PackPlan.cs`, `ReleaseInspector.cs`: `--instLocation PerMachine`, `--shortcuts StartMenuRoot`, `--msi --noPortable`, Setup.exe deleted), `tools\PjPack\InstallerReadme.txt`, `docs\packaging-puddle-jumper.md` "What the MSI does" (read from the MSI's tables, not run), `RefusalFixes.cs` |
| LocalService, own identity, one privilege, folder administrators-only | `SnowflakeServiceCommands.cs` (`obj=`, `sidtype`, `privs`); `SnowflakeSetup.MakeFolder` (`AdminOnly.Check` in the lifecycle test) |
| Four jobs, one at a time, undo newest first | `SnowflakeOperations.Allowlist`; `ElevatedRunner.cs`; `docs\elevated-helper.md` |
| Library 2.15.4 unchanged; built twice to the same bytes; the pinned hash | `snowflake\host\UPSTREAM.txt`; `snowflake\build.ps1`; `.github\workflows\snowflake.yml`; `SnowflakeOperations.PinnedExeSha256` |
| Standard account refused | `ElevatedPeers.cs:55`; `docs\elevated-helper.md` (not tested) |
| Pause and settings change disconnect; 3 minutes at least; pause not kept across restarts | `host.go:54, 349-352, 398, 437-439, 499, 513` |
| Speed limit is a Windows policy; not measured | `WindowsSpeedLimits.cs`; #125 last comments |
| One proxy per PC, named Midway | `SnowflakeProxy.cs:17,43`; `SnowflakeSetup.cs:37`; `SnowflakeSetup.CheckBesideThisPc` (refuses another proxy) |
| The proxy outlives the app | `README.md:16-17`; `AppShell.ClosedToTrayNote` |
| Licence and source | `LICENSE`; `AboutWindow.xaml.cs:27-33`; `THIRD-PARTY-NOTICES.md` |
