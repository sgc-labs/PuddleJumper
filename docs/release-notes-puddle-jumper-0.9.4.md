# Puddle Jumper 0.9.4 (pre-release): release notes

The text between the two rules is the release page. The audit's result and the setup program's SHA-256 go in when it is published.

---

## Puddle Jumper 0.9.4

Puddle Jumper lets people in countries that censor the internet reach the Tor network through your PC. This is a pre-release: [tell us](https://github.com/sgc-labs/PuddleJumper/issues) what goes wrong.

### Before you share

- Your PC is not a Tor exit: sites see a Tor server's address, not yours.
- The people you help can see your internet address. So can the Tor Project's servers, two servers run by Google and BlackBerry, and GitHub, for new versions.
- It uses your internet data. There is no limit until you set one.
- Share only on your own connection, if your provider's terms allow it: not at work or school, on a public network, or with a VPN on.
- Sharing goes on after the PC restarts. Before you take the PC to work, school or a country that blocks Tor, press **Stop sharing**.
- Don't use it on the same internet connection as a Tor bridge.

[PRIVACY.md](https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md) has the details.

### Install or update

1. Download `PuddleJumperSetup-0.9.4.exe` below and run it. You need an administrator account. Install the latest Windows updates first. An update keeps your settings and totals.
2. It is not signed yet, so Windows may warn you: choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on.
3. Open Puddle Jumper and press **Start sharing**.

### Good to know

- Before a release, its setup program is installed, repaired, updated and removed in virtual machines with Windows 10 and Windows 11. Microsoft no longer supports Windows 10 Home and Pro.
- An antivirus may wrongly flag it. Take it out of quarantine only if your download matches the SHA-256 below.

`Get-FileHash "$HOME\Downloads\PuddleJumperSetup-0.9.4.exe"` in PowerShell should print:
`<SHA-256>`

### What's new

- When a sharing program holds up **Update sharing** or a removal, Puddle Jumper ends it or asks you to restart Windows
- Settings, About and the numbers for today are buttons on the main window
- About opens without scrolling
- The ring fills while sharing starts, and while setup installs, updates or repairs
- A faint light shows where windows will line up
- The tray icon is sharper on screens at 200%

The [changelog](https://github.com/sgc-labs/PuddleJumper/blob/main/CHANGELOG.md) has the rest.

Made by SGC Labs. Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---
