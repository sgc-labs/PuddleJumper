# Puddle Jumper 0.9.3 (pre-release): release notes

A draft, not published. Everything between the two rules below is the text of the release page; the checksum goes into the copy that is published, not here. Everything outside the rules is for whoever publishes it.

---

## Puddle Jumper 0.9.3

Puddle Jumper lets people in countries that censor the internet reach the Tor network through your PC. This is a pre-release: [tell us](https://github.com/sgc-labs/PuddleJumper/issues) what goes wrong.

### What's new

- From this version on, **Update** in the app downloads a new version and starts its setup
- A smaller main window, and Connections in a window of its own, with the last 30 days as bars
- Windows line up when you drop them near each other, and a title bar button sends one to a corner
- In Settings, choose light or dark, and whether the windows stay on top
- The tray menu answers the keyboard after a right click
- Every account on the PC sees the numbers for today and this month while sharing is on
- The speed limit works on Windows Home, and holds what is received too
- Messages when this PC is offline, or when Windows Firewall or a filter blocks sharing
- Sharing goes on by itself sooner after the internet was away

The [changelog](https://github.com/sgc-labs/PuddleJumper/blob/main/CHANGELOG.md) has the rest.

### Before you share

- The people you help can see your internet address. So can the Tor Project's servers, and two servers run by Google and BlackBerry.
- GitHub sees it too, when Puddle Jumper checks for a newer version (after each start, then about once a day) and when you press **Update**. You can turn the check off in Settings, or under **Options** when you first install.
- It uses your internet data. There is no limit until you set one.
- Share only on your own connection, if your provider's terms allow it: not on a work, school or public network, and not while a VPN is connected.
- Sharing goes on after the PC restarts. Before you take the PC to work, school or a country that blocks Tor, press **Stop sharing**.
- Don't use it on a PC that runs a Tor bridge. A bridge's address should stay secret.

[PRIVACY.md](https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md) lists what it shares, keeps and contacts.

### Install

1. Download `PuddleJumperSetup-0.9.3.exe` below and run it. You need an administrator account. On Windows 10, install the latest Windows updates first.
2. It is not signed yet, so Windows may warn you: choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on.
3. Open Puddle Jumper and press **Start sharing**.

### Update from an older version

Run the new installer. Sharing stops for a moment, then stays on or stopped as it was. Your settings and totals are kept. If sharing was removed, it is set up again and left stopped.

From 0.9.0 or the 0.8.0 beta, pausing on a metered connection stays off until you switch it on in Settings.

### Known limits

- Nothing updates by itself: you press **Update**, and an administrator says yes.
- At most one account sees all the numbers, and the settings. Every account can start and stop sharing.
- The speed limit is only a guide: many very small messages can go past it.
- A Microsoft Entra work or school account can't change the settings.
- It has been tested on one Windows 11 PC, and in virtual machines on Windows 10 22H2, Windows 11 Home and Windows 11 Enterprise. Microsoft and .NET no longer support Windows 10 Home and Pro.
- An antivirus may wrongly flag it. Take it out of quarantine only if your download matches the SHA-256 below.

`Get-FileHash "$HOME\Downloads\PuddleJumperSetup-0.9.3.exe"` in PowerShell should print:
`<SHA-256 of PuddleJumperSetup-0.9.3.exe>`

Made by SGC Labs. Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---

## Before this is final

- Two lines for the changelog wait until they have been tried on Windows 10 and 11: today's connections and data on pointing at the tray icon, and the keys on it in Windows 10.
- The line on a clock that was ahead is read again with the final sharing program.
- The sentence on where it was tested is 0.9.2's. It is put right from 0.9.3's own installer test record.
- `Directory.Build.props` still says 0.9.2: the version line is a commit of its own, after the audit.

## The sharing program

The Tor Project's Snowflake library is 2.15.5 (it was 2.15.4), unchanged. What is ours around it changed, so its own version is build 7 (it was 6):

- It holds the speed limit itself, both ways, on every edition of Windows.
- It starts afresh when the network is back after an outage, and after a first check that never ends.
- With a data limit set, it waits for a start when the totals were lost. After a settings reset it waits until the settings are saved.
- With a data limit set, sharing waits after 5 minutes when the totals cannot be saved, and the app says so.
- From this version on, a clock that was ahead and is put right no longer holds the data limit for months. If sharing already waits for a later month, raise the data limit or take it away.
- It keeps the totals of the last 30 days, and writes the day's and the month's numbers once an hour for every account to read.

An update puts it in place of the old one, so sharing that is on stops for a moment and anyone connected moves to another volunteer's computer.

## For the person publishing: where each new or changed sentence comes from

| Sentence or fact | Source |
|---|---|
| Update downloads a new version and starts its setup, and an administrator says yes | `lib\sgc-shared\src\Sgc.Core\Updates`; `docs\for-it-departments.md`, on updates |
| Connections, and the last 30 days as bars | `ConnectionsWindow.xaml.cs`; the design page, section 11 (#282) |
| Windows line up; the title bar button | the library's `WindowSnap.cs`, `MoveWindowButton.cs` and `WindowCorner.cs` |
| Theme and staying on top | `SettingsWindow.xaml` (`ATheme`, `AOnTop`) |
| The tray menu answers the keyboard | the library's `TrayKeys.cs` (sgc-shared#302); tried on Windows 10 and 11, with 0.9.2 and with this version |
| GitHub sees the address when Update is pressed | `PRIVACY.md`; the same page for IT departments, on addresses |
| Every account sees the numbers for today and this month while sharing is on | `snowflake\host\summary.go`; `SharedNumbers.cs` (#293) |
| The speed limit works on Windows Home, holds both ways, and is a guide | `snowflake\host\ratelimit.go`; `docs\snowflake-host-design-notes.md` (#94) |
| The messages about this PC | `PcState.cs`; `SnowflakeSummary.cs` (#82) |
| Sharing goes on sooner after an outage | `snowflake\host\network.go` |
| The library is 2.15.5; build 7 | `snowflake\host\go.mod`; `hostVersion` in `snowflake\host\host.go` |
| Where it was tested | 0.9.2's sources until 0.9.3 has its own record |
