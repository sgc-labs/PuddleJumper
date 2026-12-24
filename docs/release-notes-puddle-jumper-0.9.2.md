# Puddle Jumper 0.9.2 (pre-release): release notes

**Released 24 Dec 2026** as a pre-release. Everything between the two rules below is the text of the release page. Everything outside the rules is for whoever publishes it.

---

## Puddle Jumper 0.9.2

Puddle Jumper lets people in countries that censor the internet reach the Tor network through your PC. This is a pre-release: [tell us](https://github.com/sgc-labs/PuddleJumper/issues) what goes wrong.

### What's new

- Installing Puddle Jumper gets sharing ready. Nothing is shared until you press **Start sharing**
- **Stop sharing** keeps it off, even after a restart
- Every account on the PC can start and stop sharing, with no administrator needed
- Installing a new version updates sharing too
- Removing Puddle Jumper asks for Windows' permission once, not twice
- **What's new** and **Report a problem**, in About
- Fewer words in every window

The [changelog](https://github.com/sgc-labs/PuddleJumper/blob/main/CHANGELOG.md) has the rest.

This version fixes a security flaw in earlier versions, on PCs that also run Tor as a Windows service, such as a relay.

[Security advisories](https://github.com/sgc-labs/PuddleJumper/security/advisories) say more.

### Before you share

- The people you help can see your internet address. So can the Tor Project's servers, and two servers run by Google and BlackBerry.
- GitHub sees it too, when Puddle Jumper checks for a newer version: after each start, then about once a day. You can turn that off in Settings, or under **Options** when you first install.
- It uses your internet data. There is no limit until you set one.
- Share only on your own connection, if your provider's terms allow it: not on a work, school or public network, and not while a VPN is connected.
- Sharing goes on after the PC restarts. Before you take the PC to work, school or a country that blocks Tor, press **Stop sharing**.
- Don't use it on a PC that runs a Tor bridge. A bridge's address should stay secret.

[PRIVACY.md](https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md) lists what it shares, keeps and contacts.

### Install

1. Download `PuddleJumperSetup-0.9.2.exe` below and run it. You need an administrator account. On Windows 10, install the latest Windows updates first.
2. It is not signed yet, so Windows may warn you: choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on.
3. Open Puddle Jumper and press **Start sharing**.

### Update from an older version

Run the new installer. Sharing stops for a moment, then stays on or stopped as it was. Your settings and totals are kept. If sharing was removed, it is set up again and left stopped.

From 0.9.0 or the 0.8.0 beta, pausing on a metered connection stays off until you switch it on in Settings.

### Known limits

- It doesn't update itself.
- At most one account sees the numbers and settings in the app. Every account can start and stop sharing.
- There is no speed limit on Windows Home.
- A Microsoft Entra work or school account can't change the settings.
- It has been tested on one Windows 11 PC, and in virtual machines on Windows 10 22H2, Windows 11 Home and Windows 11 Enterprise. Microsoft and .NET no longer support Windows 10 Home and Pro.
- An antivirus may wrongly flag it. Take it out of quarantine only if your download matches the SHA-256 below.

`Get-FileHash "$HOME\Downloads\PuddleJumperSetup-0.9.2.exe"` in PowerShell should print:
`7E84B94BC138AD09E604DD6E0EFC17F6443BF19C5DA1F0051B79EA12BBC86BE4`

Made by SGC Labs. Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---

## The sharing program

It is the same Snowflake library as in 0.9.1, 2.15.4, unchanged. What is ours around it changed, so its own version is build 6 (it was 5):

- A stop is kept in a file in its data folder, so sharing that was stopped starts stopped after a restart.
- A save that keeps failing is written in its log once an hour at most, not every minute.

An update puts it in place of the old one, so sharing that is on stops for a moment and anyone connected moves to another volunteer's computer.

## For the person publishing: where each new or changed sentence comes from

| Sentence or fact | Source |
|---|---|
| Installing gets sharing ready, and nothing is shared before Start sharing | `installer\Package.wxs`; `SnowflakeInstall`; `SnowflakeSetup.LeaveStopped` (#278) |
| A stop lasts through a restart | `snowflake\host\choice.go` |
| Every account can start and stop; at most one sees the numbers and settings | `ServiceSddl.EveryoneRule`; `SnowflakeLayoutRights` |
| An update takes sharing along, and leaves it on or stopped, or stopped when it was removed | `SnowflakeUpdate.PlanForInstall`; `docs\packaging-puddle-jumper.md`, on an upgrade and the sharing program |
| Removing asks once | `AppUninstall`; `installer\Package.wxs` |
| What's new; Report a problem | `WhatsNew.cs`; `AboutWindow.xaml` (#308) |
| Pausing on a metered connection stays off after an update from 0.9.0 | A settings file without the key never pauses (`docs\proxy-host-facts.md`, on metered connections) |
| A Microsoft Entra account can't change the settings | `docs\for-it-departments.md`; `AppPeerRule.HasUserSidShape` |
| The library is unchanged; build 6 | `snowflake\host\go.mod`; `hostVersion` in `snowflake\host\host.go` |
| The security flaw in earlier versions | The security advisory GHSA-698x-rp5h-xprm |
| Where it was tested | 0.9.1's sources, and 0.9.2's installer test, which passed on the published setup program in both virtual machines |
