# Puddle Jumper 0.9.3 (pre-release): release notes

Released 29 Dec 2026. The text between the two rules is the release page. Sources for the new sentences, except the audit and where it was tested, are in [an earlier version of this file](https://github.com/sgc-labs/PuddleJumper/blob/c0e51ae61c28085b5893373d67e78819319411ba/docs/release-notes-puddle-jumper-0.9.3.md).

---

## Puddle Jumper 0.9.3

Puddle Jumper lets people in countries that censor the internet reach the Tor network through your PC. It runs a Snowflake proxy in the background, so you don't need to keep a browser open. This is a pre-release: [tell us](https://github.com/sgc-labs/PuddleJumper/issues) what goes wrong.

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

### Audit

An AI auditor, not the one that writes the code, read the whole code on 28 December 2026 (commit `a145a95b`) and the fixes on 29 December (commit `b4642a51`).

- **Verdict: fail**, with no blocker. Two larger points are open and accepted for this version: a progress step says "Setting how fast it can send", though the limit can also hold what is received, and two unreleased SGC Labs apps are not yet in step with the code they share with this one. Four small points wait too.
- **Fixed:** text cut off at the largest text size, notes and errors out of line in Settings, and an incomplete sentence about the speed limit.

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
- It has been tested in virtual machines on Windows 10 Pro 22H2, Windows 11 Home and Windows 11 Enterprise. On a real PC, running Windows 11, it was installed, shared for a short time and was removed. Microsoft and .NET no longer support Windows 10 Home and Pro.
- An antivirus may wrongly flag it. Take it out of quarantine only if your download matches the SHA-256 below.

`Get-FileHash "$HOME\Downloads\PuddleJumperSetup-0.9.3.exe"` in PowerShell should print:
`67873973BB327F9CB95F4EAABAA055871A3642456CB81474E9EE9F3728A6010F`

Made by SGC Labs. Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---
