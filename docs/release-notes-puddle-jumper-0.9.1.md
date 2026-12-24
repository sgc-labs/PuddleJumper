# Puddle Jumper 0.9.1 (pre-release): release notes

Released 22 Dec 2026. The text between the two rules is the release page. The source of each sentence is in [an earlier version of this file](https://github.com/sgc-labs/PuddleJumper/blob/fc612d0c9df44dc2c3fe4f042cfd48e27dab44d2/docs/release-notes-puddle-jumper-0.9.1.md).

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
- It uses your internet data. There is no limit until you set one.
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
