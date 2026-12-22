# Puddle Jumper 0.9.1 (pre-release): release notes

**Released 22 Dec 2026** as a pre-release. Everything between the two rules below is the text of the release page, shortened after the release. Everything outside the rules is for whoever publishes it. The long text and the table of sources in the 0.9.0 notes still hold for 0.9.1, except where the list after the second rule says otherwise. The table at the end names the source of each new or changed sentence.

---

## Puddle Jumper 0.9.1

Puddle Jumper lets people in countries that censor the internet reach the Tor network through your PC. This is a pre-release: [tell us](https://github.com/sgc-labs/PuddleJumper/issues) what goes wrong.

### What's new

- Tells you when a newer version is out
- Can pause on a metered connection
- Shows the last 24 months of connections and data
- Helps you put things right when an antivirus removes or blocks Snowflake
- Answers common safety questions, in About under **Is it safe for me?**
- **Start sharing** is now the one button for setting up, resuming and switching on
- Fixes to the monthly limit, the counts and removal

The [changelog](https://github.com/sgc-labs/PuddleJumper/blob/main/CHANGELOG.md) has the rest.

### Before you share

- The people you help can see your internet address. So can the Tor Project's servers, and two servers run by Google and BlackBerry.
- GitHub sees it too, about once a day, when Puddle Jumper checks for a newer version. You can turn that off in Settings, or under **Options** when you first install.
- It uses your internet data. There is no limit until you set one. A phone's hotspot is often not marked as metered: turn on Metered connection for it in Windows' Wi-Fi settings.
- Share only on your own connection, if your provider's terms allow it: not on a work, school or public network, and not while a VPN is connected.
- Sharing starts again when the PC restarts. Before you take the PC to work, school or a country that blocks Tor, press **Remove sharing…** in Settings.
- Don't use it on a PC that runs a Tor bridge. A bridge's address should stay secret.

[PRIVACY.md](https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md) lists what it shares, keeps and contacts.

### Install

1. Download `PuddleJumperSetup-0.9.1.exe` below and run it. On Windows 10, install the latest Windows updates first.
2. It is not signed yet, so Windows may warn you: choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on.
3. Open Puddle Jumper and press **Start sharing**. The first time needs an administrator account.

### Update from 0.9.0 or the 0.8.0 beta

1. Run the new installer. Sharing and your settings are kept.
2. Open Puddle Jumper and press **Update Snowflake…**. You need an administrator account.

Until you do step 2, sharing runs on the old program, without the fixes to limits and counts. If the beta set up your sharing and you never updated Snowflake, it also has no firewall rule to keep the people you help off your home network.

Afterwards, other Windows accounts can no longer see how sharing is going. Pausing on a limited-data connection stays off until you switch it on in Settings.

### Known limits

- It doesn't update itself.
- There is no speed limit on Windows Home.
- A Microsoft Entra work or school account can't make changes. Use a local or personal Microsoft account.
- It has been tested on one Windows 11 PC, and on Windows 10 22H2 and Windows 11 Home only in virtual machines. Microsoft and .NET no longer support Windows 10 Home and Pro.
- An antivirus may wrongly flag it. Take it out of quarantine only if your download matches the SHA-256 below.

`Get-FileHash "$HOME\Downloads\PuddleJumperSetup-0.9.1.exe"` in PowerShell should print:
`7D3754E3F22522225D0621F6E953BBEF2E9D22D5D3881EBAEAEE3043BC50DA40`

Made by SGC Labs. Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---

## What differs from 0.9.0's long text

- **What its window and tray contact.** 0.9.0 had no update check. 0.9.1 asks GitHub for `https://github.com/sgc-labs/PuddleJumper/releases.atom`. `PRIVACY.md` has the full statement, under the same heading.
- **The installer.** A first install has a closed **Options** link with three choices. Checking for new versions is ticked, opening Puddle Jumper at sign-in is ticked, and a desktop shortcut is not ticked. An update, a repair and a silent install ask nothing and change none of them.
- Settings and setup use the same name for opening at sign-in. Turned off in setup, it stays off when you first start sharing.
- **A standard account** is not offered **Start sharing**. With an administrator's password, the installer itself works from one. This was tried on Windows 11 Home in a virtual machine.
- **The sharing program** is the same Snowflake library, 2.15.4, unchanged. What is ours around it changed. Its own version is build 5; in 0.9.0 it was build 3 of 2.15.4. It can pause on a metered connection. It asks Windows every 10 seconds and pauses at once. It goes on about a minute after the connection is no longer metered. This pause was tried in Windows 10 and Windows 11 virtual machines, with the connection set as metered by hand. It has not been tried on a phone's hotspot. On Windows 10 before version 2004, Windows cannot tell Puddle Jumper about a limited-data connection, so it does not pause. It keeps the totals of the newest 24 months that have ended. Its own check that the Snowflake server can be reached no longer counts as data used. A clock that was behind for a while no longer loses the date the totals started. Its status page on this PC carries only what the app reads. It no longer carries the Go runtime's own figures. The page needs a key that the sharing program makes each time it starts; only administrators and the account that set sharing up can read it. In its log, every line of a message after the first is indented. That way, text from the network can't pass for one of its own lines. An update of the app leaves the sharing program as it is. All of this applies once **Update Snowflake…** has been pressed. So does the crash log on a PC where 0.9.0 started sharing. Until then Settings shows the metered switch greyed out with "Update Snowflake first.", and the main window has no Past months. The rest of 0.9.1 works with 0.9.0's program.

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
| Where it was tested | 0.9.0's records (#11, #16, #93), and 0.9.1's installer test record, which passed on the published setup program in the Windows 10 and Windows 11 virtual machines |
