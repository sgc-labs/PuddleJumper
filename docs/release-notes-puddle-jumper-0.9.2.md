# Puddle Jumper 0.9.2 (pre-release): release notes

Released 24 Dec 2026. The text between the two rules is the release page. The source of each sentence is in [an earlier version of this file](https://github.com/sgc-labs/PuddleJumper/blob/04dc34e96328acae03ee9ebcbf8853c252d630f4/docs/release-notes-puddle-jumper-0.9.2.md).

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
