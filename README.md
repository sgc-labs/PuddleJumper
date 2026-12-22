<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-pj/lockup-animated.svg">
    <img src="assets/logo-pj/lockup-light-animated.svg" alt="Puddle Jumper" width="320">
  </picture>
</h1>

**Lend a little of your PC's internet to people whose own is censored.**

Puddle Jumper is a Windows app for [Snowflake](https://snowflake.torproject.org/), the Tor Project's volunteer network. While it runs, people in countries that censor the internet can reach the Tor network through your PC. The sites they visit see a Tor address, not yours.

You press one button. There is no relay to run, no router port to open and no browser tab to keep.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/main-window-dark.png">
  <img src="docs/images/main-window-light.png" alt="Puddle Jumper's main window: Helping 3 people, with the connections and data for today and this month" width="373">
</picture>

Puddle Jumper is a pre-release. It is not made, endorsed or supported by the Tor Project.

## Install

1. Download `PuddleJumperSetup-<version>.exe` from the newest [release](https://github.com/sgc-labs/PuddleJumper/releases) and run it.
2. The installer is not signed yet, so Windows may say "Windows protected your PC". Choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on.
3. Open Puddle Jumper from the Start menu and press **Start sharing**. Nothing is shared until you do. The first time needs an administrator account.

It needs 64-bit Windows 11, or Windows 10 version 1607 or later with the latest updates. Windows 11 on Arm is untested; Windows 10 on Arm and Windows in S mode can't run it. So far it has been tested on one Windows 11 PC, and on Windows 10 22H2 and Windows 11 Home in virtual machines. Microsoft no longer supports Windows 10 Home and Pro.

To update, run the new version's installer, then press **Update Snowflake…** if Puddle Jumper offers it. To remove it, press **Remove Puddle Jumper…** in Settings.

## Features

- Shares in the background and starts with Windows
- Shows how many people you are helping and how much data it has used
- Limits people at once, data each month and speed (no speed limit on Windows Home)
- Pauses on battery, or on a limited-data connection such as a phone's hotspot
- Keeps the people you help off your home network with a Windows Firewall rule
- Tells you when a new version is out

It runs the Tor Project's own Snowflake library, unchanged. The sharing program does not browse or open your files.

## Questions before you share

These answers are also in the app, in About under **Is it safe for me?**.

- **Do I use Tor myself?** No. Other people reach the Tor network through this PC. Your own browsing does not go through Tor.
- **Can I see what they send?** No. It is encrypted, and neither you nor Puddle Jumper can read it.
- **How much data does it use?** As much as the people you help need, unless you set a limit. In Settings you can limit data each month, people at once and, except on Windows Home, speed.
- **Who can see my internet address?** The people you help, the Tor Project's servers, servers run by Google and BlackBerry that help find this address, and GitHub when Puddle Jumper checks for new versions. Your internet provider sees these connections, but not what passes through.
- **Which networks can I share on?** Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Pause sharing while a VPN is connected, as the Tor Project asks.
- **Is it legal where I live?** Puddle Jumper cannot tell you: laws differ by country. The Tor Project has a legal FAQ about United States law, for people who run parts of Tor. It is not legal advice. [The Legal FAQ for Tor Relay Operators](https://community.torproject.org/relay/community-resources/eff-tor-legal-faq/)
- **What if I take this PC to work, school or abroad?** Pausing does not last past a restart: sharing starts again wherever this PC is. Before using it on a work or school network, or in a country that blocks Tor, open Settings and press **Remove sharing…**.

[PRIVACY.md](PRIVACY.md) lists everything it shares, keeps and contacts. If you manage PCs at work, read [Puddle Jumper for IT departments](docs/for-it-departments.md).

## Build it

On Windows, with the .NET SDK named in `global.json`:

```powershell
git clone --recurse-submodules https://github.com/sgc-labs/PuddleJumper.git
```
```powershell
dotnet build PuddleJumper.sln -c Release
```

[CONTRIBUTING.md](CONTRIBUTING.md) covers the tests, the sharing program (written in Go) and sending a change. Report a security problem in private: [SECURITY.md](SECURITY.md) says how. [How SGC Labs apps are built](https://github.com/sgc-labs/sgc-shared/blob/main/docs/how-apps-are-built.md) says who writes the code and how it is checked.

## Licence

[GPL-3.0-or-later](LICENSE), with no warranty. [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists the software it uses.

The licence covers the code, not the name Puddle Jumper or its logo: give a changed version its own. Tor is a trademark of [The Tor Project](https://www.torproject.org/), Inc.
