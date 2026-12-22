<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-pj/lockup-animated.svg">
    <img src="assets/logo-pj/lockup-light-animated.svg" alt="Puddle Jumper" width="320">
  </picture>
</h1>

**Lend a little of your PC's internet to people whose own is censored.**

Puddle Jumper is a Windows app for [Snowflake](https://snowflake.torproject.org/), the Tor Project's volunteer network. While it runs, people in countries that censor the internet can reach the Tor network through your PC. The sites they visit see a Tor server's address, not yours.

It is free and has no accounts or telemetry. You press one button: no relay to run, no router to set up.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/main-window-dark.png">
  <img src="docs/images/main-window-light.png" alt="Puddle Jumper's main window: Helping 3 people, with the connections and data for today and this month" width="373">
</picture>

Puddle Jumper is a pre-release. It is not made, endorsed or supported by the Tor Project.

## Install

1. Download `PuddleJumperSetup-<version>.exe` from the newest [release](https://github.com/sgc-labs/PuddleJumper/releases) and run it.
2. It is not signed yet, so Windows may say "Windows protected your PC" for each new version. Choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on.
3. Open Puddle Jumper from the Start menu and press **Start sharing**. Nothing is shared until you do. Its icon is by the clock, or behind the **^** arrow.

Installing it, changing its settings and removing it need an administrator account. Starting and stopping does not.

It needs 64-bit Windows 11, or Windows 10 version 1607 or later with the latest updates, on an Intel or AMD processor. Windows 11 on Arm is untested. Windows in S mode or Windows 10 on Arm can't run it. So far it has been tested on one Windows 11 PC, and in virtual machines on Windows 10 22H2, Windows 11 Home and Windows 11 Enterprise.

**To update,** run the new version's installer. Sharing is updated too, and stays on or stopped as it was. If sharing was removed, it is set up again and left stopped.

**To remove it,** press **Remove Puddle Jumper…** in its Settings, or use Windows Settings > Apps. Sharing that another SGC Labs app set up stays.

## Features

- Shares in the background and carries on after a restart. **Stop sharing** keeps it off until you start it again
- Lets every account on the PC start and stop sharing. At most one account sees the numbers and settings in the app
- Shows how many people you are helping and how much data it has used
- Limits people at once, data each month and speed (no speed limit on Windows Home). There is no data limit until you set one
- Pauses on battery or a metered connection
- Keeps the people you help off your home network with a Windows Firewall rule
- Tells you when a new version is out

It runs the Tor Project's own Snowflake library, unchanged. The sharing program does not browse or open your files.

## Questions before you share

Also in the app: About, under **Is it safe for me?**

- **Do I use Tor myself?** No. Other people use Tor through this PC. Your own browsing does not go through Tor.
- **Can I see what they send?** No. It is encrypted, and goes only to the Tor Project's server. Puddle Jumper cannot read it.
- **How much data does it use?** As much as the people you help need, unless you set a limit in Settings.
- **Who can see my internet address?** The people you help, the Tor Project's servers, servers run by Google and BlackBerry that help find this address, and GitHub when Puddle Jumper checks for new versions. Sites those people visit cannot. Your internet provider sees these connections, but not what passes through.
- **Which networks can I share on?** Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Stop sharing while a VPN is connected.
- **Is it legal where I live?** Puddle Jumper cannot tell you: laws differ by country. The Tor Project's legal FAQ covers United States law only. It is not legal advice. [The Legal FAQ for Tor Relay Operators](https://community.torproject.org/relay/community-resources/eff-tor-legal-faq/)
- **What if I take this PC to work, school or abroad?** Press Stop sharing before you go. It stays off, even after a restart.

To report a problem, [open a public issue](https://github.com/sgc-labs/PuddleJumper/issues/new/choose), or press **Report a problem** in About.

[PRIVACY.md](PRIVACY.md) lists what it shares, keeps and contacts. For IT departments, there is [a page of its own](docs/for-it-departments.md).

## Build it

On Windows, with the .NET SDK named in `global.json`:

```powershell
git clone --recurse-submodules https://github.com/sgc-labs/PuddleJumper.git
```
```powershell
dotnet build PuddleJumper.sln -c Release
```

- [CONTRIBUTING.md](CONTRIBUTING.md): the tests, the sharing program (written in Go) and sending a change
- [SECURITY.md](SECURITY.md): reporting a security problem in private
- [How SGC Labs apps are built](https://github.com/sgc-labs/sgc-shared/blob/main/docs/how-apps-are-built.md): who writes the code and how it is checked

## Licence

[GPL-3.0-or-later](LICENSE), with no warranty. [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists the software it uses.

The licence covers the code, not the name Puddle Jumper or its logo: give a changed version its own. Tor is a trademark of [The Tor Project](https://www.torproject.org/), Inc.
