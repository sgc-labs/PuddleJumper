# Puddle Jumper 0.9.1 (pre-release): draft release notes

**Draft: 0.9.1 is not released.** Everything between the two rules below is the text for the release page. It follows the shape of 0.9.0's (`docs\release-notes-puddle-jumper-0.9.0.md`). Everything outside the rules is for whoever publishes it. The long text and the table of sources in the 0.9.0 notes still hold for 0.9.1, except where the list after the second rule says otherwise. The table at the end names the source of each new or changed sentence. Before publishing, fill in `[add the values]` from the build. Also check the line on where it was tested against the installer test's record for the exact file.

---

## Puddle Jumper 0.9.1

**A pre-release:** a test version before 1.0. Try it, and tell us what goes wrong on our [issues page](https://github.com/sgc-labs/PuddleJumper/issues). Report a security problem privately, as `SECURITY.md` says.

Puddle Jumper lets people in countries that censor the internet reach the Tor network through your PC. You press **Start sharing**, read a short notice, press **Start sharing** again and say yes when Windows asks. Then it runs in the background. You don't need to run a Tor relay, open ports on your router or keep a browser tab open.

Nobody browses from your internet address: what people send goes only to the Tor Project's Snowflake server, so the sites they visit see a Tor address. It runs the Tor Project's own Snowflake software in the background on Windows.

What changed in each version is in the [changelog](https://github.com/sgc-labs/PuddleJumper/blob/main/CHANGELOG.md).

### What's new

- **It tells you when a new version is out**, and offers the download page. It never downloads or installs anything.
- **It can pause on a limited-data connection**, such as a phone's hotspot, on Windows 11 and on Windows 10 from version 2004. A new setup starts with this on. If you update, first press **Update Snowflake…**, then switch on **Pause on a limited-data connection** in Settings.
- **Past months** in the main window shows the connections and data of up to 24 months that have ended.
- **Its windows open where you left them.**
- **New choices in setup.** On a first install, **Options** has **Check for new versions**, **Open Puddle Jumper when I sign in to Windows** and **Add a desktop shortcut**, and a link to the **Privacy policy**.
- **It says when an antivirus has removed or blocked Snowflake.** If one removed it, Puddle Jumper offers **Put back Snowflake…**. If one blocked it, Puddle Jumper names the file to allow and offers **Open Windows Security** and **Check again**.
- **Is it safe for me?** in About answers the questions people ask before they share.
- **The log file says more:** what the sharing program is doing, and whether Windows Firewall is on.
- **Clearer in a standard account.** It says an administrator has to start sharing, instead of offering a button that can't work.
- **Set up** is now **Start sharing**. The first time, it asks before it starts.
- Its questions before a removal say anyone using sharing moves to another volunteer's computer only while sharing is on.
- **One way to start, two ways to close.** **Continue sharing** and **Switch sharing on** are now **Start sharing**. In the minutes after the PC starts, before Windows starts sharing by itself, **Start sharing now** starts it at once. While sharing is on, the icon by the clock (the tray) has **Close Puddle Jumper (sharing stays on)** and **Pause sharing and close Puddle Jumper**. The second pauses sharing until you press **Start sharing** or the PC restarts.
- **Plainer words.** When a change is done, its window says what happened, such as "Sharing has started" or "Sharing did not start". The button in Settings that removes sharing but keeps the app is now called **Remove sharing…**. The setup window, errors and warnings say more plainly what happened and what to do, and a failed install, update or repair offers to try again. The connection figures say "Connections this month". The file you save for troubleshooting is called the log file everywhere. Under Paused, and in the tray, a line says that a restart of this PC ends the pause.
- **The warning about Tor on this PC says first what it found**, such as "This PC has a Tor bridge".
- **Buttons that always ask Windows for permission show the Windows shield.** So do the yes buttons of questions that go straight to it, and those questions say "Windows asks for your permission next."
- **Remove what is left.** When sharing's program is gone but Windows still has it, the window says "Sharing is still in Windows" and offers **Remove what is left…**, then **Start sharing**.
- **The new-version note can be put away with Later.** While a Snowflake update is ready, **Update Snowflake…** is the main button.
- **Settings does not show the list of countries for now.**
- **Fixes:**
  - The data figure is now called data used, and a PC that has helped nobody says 0.
  - The sharing program saves its crash log again.
  - Changing your PC's time zone no longer restarts the monthly data limit.
  - A wrong clock no longer loses the date your totals started.
  - Starting sharing the first time, or removing it, now handles a speed limit left behind when a removal was cut short.
  - Starting sharing the first time no longer turns on opening at sign-in when you turned it off in Windows' Startup apps.
  - On Windows Home, the notice before you start sharing no longer speaks of a speed limit. That edition does not have one.
  - The Remove buttons do not touch sharing that another app started.
  - Changing settings and removing sharing from Settings now work only on sharing that the same Windows account set up, as updating Snowflake already did. An administrator in another account can still remove sharing for every account from the main window, which says so first.
  - At the largest text size, the figures stay on one line and past months stay readable.
  - Stopping sharing no longer drops connections that had ended from the day's and month's counts.
  - Sharing starts even when another program uses the port of its status page.
  - When the window cannot read how sharing is going, it no longer says sharing is on, and it still offers **Pause sharing**.
  - If an update is undone while sharing is paused, sharing stays paused.
  - If the first start is cut short, Windows does not start sharing by itself until its files are in place.
  - The first start clears a leftover folder of its own. If another folder is in the way, it names the folder.
  - Removing the app from Windows' list of apps also removes a sharing service left by a setup that was cut short.
  - The setup program asks a running Puddle Jumper to close, and ends it only if it is still open after a short wait, so its icon no longer stays by the clock.

### Privacy: what it contacts

This is new in 0.9.1, so please read it.

Puddle Jumper asks GitHub for its list of releases a while after it starts, then about once a day while it runs, and when you press **Check for a newer version** in About. The request carries no account, no cookie and nothing that identifies you or your PC. GitHub sees your internet address, as any website does.

**Check for new versions** in Settings turns the automatic checks off. It is on unless you turn it off, also when you update from 0.9.0. A first install has it under **Options** too. The button in About still asks when you press it.

Apart from that check, its window and tray talk only to the sharing on your own PC, and open a web page only when you press a button for one. On your PC, it now also keeps the totals of up to 24 months that have ended, and where you left its windows.

There are no accounts and no analytics. The whole page: [PRIVACY.md](https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md).

### Install

1. Download `PuddleJumperSetup-0.9.1.exe` below and run it.
2. This release is not signed yet. Signing is how Windows checks who made a program, so Windows may warn you. If you downloaded it from this page, choose **More info**, then **Run anyway**.
3. Open Puddle Jumper from the Start menu and press **Start sharing**. Starting sharing the first time, changing it or removing it needs an administrator account.

On Windows 10, install the latest Windows updates first. Without them the installer says so and stops.

If Smart App Control blocks it, it can't be installed while Smart App Control is on.

### If you have 0.9.0 or the 0.8.0 beta

1. Install 0.9.1 over it. Sharing and your settings are kept.
2. Open Puddle Jumper and press **Update Snowflake…**, in its window or in Settings. You need an administrator account.

Please don't skip the second step. Until you do it, sharing goes on with the Snowflake program you have, without the fixes to sharing, the pause on a limited-data connection or past months.

After the update, only the Windows account that first started sharing can see how sharing is going. Other accounts are told that sharing belongs to another account. An administrator there can press **Remove sharing…** to take it off this PC, for every account, and then start sharing again.

### Remove it

Use **Remove Puddle Jumper…** in its own Settings: it stops sharing, then removes the app. Removing it from Windows' Settings > Apps (Add or remove programs) also stops sharing. Both remove only sharing Puddle Jumper started. If another app, such as Chappa'ai, started the sharing on this PC, **Remove Puddle Jumper…** changes nothing and says so: remove the app from Settings > Apps. If sharing doesn't stop within about a minute, the app is removed and sharing is left running. To take it off, install Puddle Jumper again, press **Remove sharing…** in Settings, then remove the app.

### Before you start sharing

- The people you help, and the Tor Project's servers, can see your PC's internet address. So can servers run by Google and BlackBerry that help find this address, and GitHub when Puddle Jumper checks for new versions. When sharing starts and once a day, a network check also sends your PC's network addresses, including the private ones used inside your home network, to the Tor Project's server that matches people with volunteers.
- It uses your internet data. Check your provider's terms, and ask first if the connection belongs to work, school or someone else.
- It doesn't make your own browsing private.
- If you take this PC to work, school or a country that blocks Tor, remove sharing in Settings first. On a PC with a battery, the notice before you start sharing says so too.
- On a PC with a battery, sharing pauses while it runs on battery. **Pause on battery** in Settings changes this.
- Pause sharing while a VPN is connected, as the Tor Project asks.
- If you run a Tor bridge on this PC (a different way of helping, which you would have set up yourself), don't use Puddle Jumper there.

### Known problems

- It doesn't update itself. To update, run the next version's installer.
- It has been tested on Windows 11, on one PC and in a virtual machine (a test copy of Windows), and on Windows 10 (version 22H2, the last one) and Windows 11 Home only in virtual machines.
- Microsoft ended support for Windows 10 Home and Pro in October 2025. The Microsoft software it is built with (.NET) doesn't support them either. Puddle Jumper still runs there, tested in a virtual machine.
- The speed limit is not available on Windows Home.
- It can't make changes from a work or school account. Use a local account (one made on this PC) or a personal Microsoft account.
- Antivirus programs may wrongly flag it, as they often do with new programs that are not signed. If one removes or blocks the sharing program, Puddle Jumper says so. Restore a file only if your download matched its SHA-256 (see Check the download).
- More problems are on the [issues page](https://github.com/sgc-labs/PuddleJumper/issues).

### Check the download (optional)

If you saved it in Downloads, run `Get-FileHash "$HOME\Downloads\PuddleJumperSetup-0.9.1.exe"` in PowerShell. The long code it prints (the file's SHA-256) must match the one in `SHA256SUMS.txt` below. `[add the values]`

Made by SGC Labs. Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---

## What differs from 0.9.0's long text

- **What its window and tray contact.** 0.9.0 had no update check. 0.9.1 asks GitHub for `https://github.com/sgc-labs/PuddleJumper/releases.atom`. `PRIVACY.md` has the full statement, under the same heading.
- **The installer.** A first install has a closed **Options** link with three choices. Checking for new versions is ticked, opening Puddle Jumper at sign-in is ticked, and a desktop shortcut is not ticked. An update, a repair and a silent install ask nothing and change none of them.
- Settings and setup use the same name for opening at sign-in. Turned off in setup, it stays off when you first start sharing.
- **A standard account** is not offered **Start sharing**. With an administrator's password, the installer itself works from one. This was tried on Windows 11 Home in a virtual machine.
- **The sharing program** is the same Snowflake library, 2.15.4, unchanged. What is ours around it changed. Its own version is build 5; in 0.9.0 it was build 3 of 2.15.4. It can pause on a metered connection. It asks Windows every 10 seconds and pauses at once. It goes on about a minute after the connection is no longer metered. This pause has not yet been tried on a real metered connection. On Windows 10 before version 2004, Windows cannot tell Puddle Jumper about a limited-data connection, so it does not pause. It keeps the totals of the newest 24 months that have ended. Its own check that the Snowflake server can be reached no longer counts as data used. A clock that was behind for a while no longer loses the date the totals started. Its status page on this PC carries only what the app reads. It no longer carries the Go runtime's own figures. The page needs a key that the sharing program makes each time it starts; only administrators and the account that set sharing up can read it. In its log, every line of a message after the first is indented. That way, text from the network can't pass for one of its own lines. An update of the app leaves the sharing program as it is. All of this applies once **Update Snowflake…** has been pressed. So does the crash log on a PC where 0.9.0 started sharing. Until then Settings shows the metered switch greyed out with "Update Snowflake first.", and the main window has no Past months. The rest of 0.9.1 works with 0.9.0's program.

## For the person publishing: where each new or changed sentence comes from

| Sentence or fact | Source |
|---|---|
| Says when a new version is out; offers the download page; never downloads or installs | `src\PuddleJumper.App\ReleaseCheck.cs`, `src\PuddleJumper.Core\ReleaseFeed.cs`; the page opened is fixed, never a link from the feed (#111) |
| When it asks, what the request carries, the switch, the button in About | `ReleaseCheck.cs`; `PRIVACY.md`, on what its window and tray contact |
| On unless turned off, after an update too | `ReleaseCheck.cs` (`ReleaseChoice`: only a choice to turn it off is stored, so an installed copy that never asked is on) |
| Pause on a limited-data connection; on at a new setup, off after an update; not before Windows 10 version 2004 | `snowflake\host\metered.go`; `SnowflakeSetup.PauseOnMeteredUnlessSaid`; a settings file without the key never pauses (`docs\proxy-host-facts.md`, on metered connections); `SettingsWindow.MeteredFirstText` (#23) |
| Past months | `snowflake\host\past.go`; `src\PuddleJumper.Core\PastMonths.cs`; `MainWindow.ShowPast` (#22) |
| Windows open where they were left | `windows.json` (#143); `PRIVACY.md`, on what it keeps |
| Data used; 0 on a PC that has helped nobody | `SnowflakeSummary.Figures` (#224); `snowflake\host\bridgecount.go` (`checkConn`, #211) |
| The crash log can be written again | `SnowflakeSetupPieces` (#193); `SnowflakeWindowsTests`, from 0.9.0's own folder (#223) |
| Options on a first install, and its three choices | `src\PuddleJumper.Setup\SetupWording.cs`; `installer\Package.wxs` (the shortcut) |
| Snowflake removed or blocked by an antivirus; Put back Snowflake, the named file, Open Windows Security, Check again | `SnowflakeSummary.cs` (`ProgramMissing`, `ProgramBlocked`); `ProxyStatus.cs` (#81, #82); `MainWindow.OnCheckAgain` |
| Start sharing in place of Continue sharing and Switch sharing on; the tray's two closes | `TrayModel.StartSharing`, `PauseAndClose`, `CloseWhileSharing` |
| Start sharing now | `MainWindow.StartNowLabel`; `SnowflakeSummary.StartingSoon` |
| A change's window says what happened | `RefusalFixes` (the headline pairs); `Sgc.Shell` `ProgressHeadlines` (#253) |
| Remove sharing… in Settings; Remove what is left | `SettingsWindow.xaml`; `SnowflakeSummary.LeftBehind`, `ControlAction.RemoveLeftover` |
| Try again in the setup window | `Sgc.Setup` `SetupFacts.TryAgainButton`, `SetupApplication` |
| A restart ends the pause, under Paused and in the tray | `SnowflakeSummary.PausedByPerson` (`LineInTooltip`) |
| The Windows shield | `Sgc.Shell` `ActionButton`, `UacShield`, `ConfirmCopy.AsksForPermission`; `ConfirmWords` |
| Later; Update Snowflake… as the main button | `MainWindow.xaml` (`AReleaseLater`, `AUpdateNow`) |
| The list of countries hidden | `SettingsWindow.ShowCountriesCard` (#249) |
| The travel line | `Wording.LineTravels`, `Wording.LinesFor` (only with a battery, or when Windows can't say) |
| The fixes added since the first draft | connections kept on stop: `ca58c97`; the status page's port: `2bc0293`; Pause while the status can't be read: `5a3a0b5` (#233); paused after an undone update: `0e5f0cf` (#232); a setup cut short: `4ef1b97`, `18ec6fc`; leftover folders: `d054c77`, `17ae58a`, `502c1cd`; the uninstall takes a leftover service: `56edb7d`; the setup program asks the app to close: sgc-shared `117dfb3` |
| Set up is now Start sharing; the first time it asks first | `SnowflakeSummary.NotSetUp`; `MainWindow` (`ControlAction.SetUp`); `SetupNotice` in `Wording.cs`; `SetupWording` (#277) |
| The Tor warning says first what it found | `TorOnPc.Headline`, `TorOnPc.LearnMore`; `ConfirmWords.TorOnPc` (#277) |
| Is it safe for me? | `Wording.cs`; `AboutWindow.xaml` (#89) |
| The log file | `SharingRecord.cs` and the Windows Firewall part beside it (#105, #108) |
| A standard account is told an administrator has to start sharing | `SnowflakeSummary.NeedsAdministrator`; `ProxyStatus.AccountCanApprove` (#201) |
| After the update only that account sees sharing; Remove sharing in another account | `SnowflakeLayoutRights.RootSddl`, `DataSddl`; `ConfirmWords.OnlyThisAccount`, `RemoveOthersSharing`; `ControlAction.RemoveSharing`; `SnowflakeSummary.SetUpByAnother`; `docs\decisions.md`, 19 Dec 2026 |
| A wrong clock keeps the date the totals started; only after Update Snowflake | `snowflake\host\state.go` (`Since`, `readSince`; #84); `Totals` is as it was, so 0.9.0's program and the new one read each other's totals. The settings have one new key, `PauseOnMetered`, written only for the program this version pins (`SnowflakeSettingsChange`), and past months are in a file of their own that 0.9.0's program never opens |
| The status page needs a key made at each start | `snowflake\host\statuskey.go`, `metrics.go`, `serveStatus` in `host.go`; `SnowflakeProxy.ReadStatusKey`; `docs\proxy-host-facts.md`, on where and how |
| Windows' Startup apps | `SignInStart.Refused` (#204) |
| The notice on Windows Home | `SetupNotice.LinesFor` and `ParagraphsFor` (#93) |
| A leftover speed limit | `SnowflakeSetup` and the removal's check before it starts (#189, #190) |
| The Remove buttons leave sharing another app started | `SnowflakeRemove.Check` and `SnowflakeLayout.MarkerProvesPuddleJumper`; `ConfirmWords` (Learn more); `SettingsWindow.RemoveAllAsync` keeps the app when the removal is refused (#222) |
| Settings' changes and its Remove only on this account's sharing; the main window's Remove sharing for every account | `SnowflakeSettingsChange.Check`, `SnowflakeService.IsThePersonsAsync` (as `SnowflakeUpdate`); `SnowflakeRemoveMode` (`PersonRemovingTheirOwn` from Settings and Remove what is left, `AdministratorRemovingForEveryone` only from `ControlAction.RemoveSharing`, after `ConfirmWords.RemoveOthersSharingFor`) (#284) |
| Sharing and settings kept by an update; Update Snowflake | `docs\packaging-puddle-jumper.md`, on an upgrade and the sharing program; its own version is the library's with `hostVersion` after it (`snowflake\verinfo`; `hostVersion` in `snowflake\host\host.go` is 5, and was 3) |
| Where it was tested | 0.9.0's records (#11, #16, #93); to be checked against 0.9.1's installer test before publishing |
