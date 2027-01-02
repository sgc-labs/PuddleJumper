<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-pj/lockup-animated.svg">
    <img src="assets/logo-pj/lockup-light-animated.svg" alt="Puddle Jumper" width="320">
  </picture>
</h1>

**Share some of your PC's internet with people whose own is censored.**

Puddle Jumper is a Windows app for [Snowflake](https://snowflake.torproject.org/), the Tor Project's volunteer network. While it runs, people in countries that censor the internet can reach the Tor network through your PC. The sites they visit see a Tor server's address, not yours. Your PC is not a Tor exit.

It runs a standalone Snowflake proxy in the background, so you don't need to keep a browser open. You press one button: no relay to run, no router to set up. It is free and has no accounts or telemetry.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/main-window-dark.png">
  <img src="docs/images/main-window-light.png" alt="Puddle Jumper's main window: Helping 3 people now. Sharing is working. A Stop sharing button, and buttons for 8 connections today, Settings and About" width="420">
</picture>

[Is it safe for me?](#questions-before-you-share)

Puddle Jumper is a pre-release. It is not made, endorsed or supported by the Tor Project.

One person makes this app, and AI writes most of the code.

## Install

1. Download `PuddleJumperSetup-<version>.exe` from the newest [release](https://github.com/sgc-labs/PuddleJumper/releases) and run it.
2. It is not signed yet, so Windows may say "Windows protected your PC" for each new version. Choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on.
3. Open Puddle Jumper from the Start menu and press **Start sharing**. Nothing is shared until you do. Its icon is by the clock, or behind the **^** arrow.

Installing it, changing its settings and removing it need an administrator account. Starting and stopping does not.

It works on 64-bit Windows 10 and Windows 11, on an Intel or AMD processor. It also ran on Windows 11 on Arm, in a virtual machine. Install the latest Windows updates first.

**To update,** press **Update** in the app (0.9.3 or later), or run the new version's installer. Sharing is updated too, and stays on or stopped as it was. If sharing was removed, it is set up again and left stopped.

**To close it completely,** right-click its icon and choose **Close Puddle Jumper**. If sharing is on, it stays on: press **Stop sharing** first to end that too.

**To remove it,** press **Remove Puddle Jumper…** in its Settings, or use Windows Settings > Apps.

## Features

- Shares in the background and carries on after a restart. **Stop sharing** keeps it off until you start it again
- Every account on the PC can start and stop sharing, and see today's and this month's numbers while it is on. At most one account sees the rest, and the settings
- Shows how many people you are helping and how much data it has used
- Limits people at once, data each month and speed. There is no data limit until you set one
- Pauses on battery or a limited-data connection
- Keeps the people you help off your home network with a Windows Firewall rule, [with some exceptions](docs/for-it-departments.md#the-local-network)
- Tells you when a new version is out

It runs the Tor Project's own Snowflake library, unchanged. The sharing program does not browse or open your files.

## Questions before you share

All but the last are also in the app: About, under **Is it safe for me?**

- **Do I use Tor myself?** No. Other people use Tor through this PC. Your own browsing does not go through Tor.
- **Can I see what they send?** No. It is encrypted, and goes only to the Tor Project's server. Puddle Jumper cannot read it.
- **How much data does it use?** As much as the people you help need, unless you set a limit in Settings.
- **Who can see my internet address?** The people you help, the Tor Project's servers, and GitHub, for new versions. So can two servers run by Google and BlackBerry, which tell this PC its address. Sites those people visit cannot. Your internet provider sees these connections, but not what passes through.
- **Which networks can I share on?** Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Stop sharing while a VPN is connected.
- **Is it legal where I live?** Puddle Jumper cannot tell you: laws differ by country. The Tor Project's legal FAQ covers United States law only. It is not legal advice. [The Legal FAQ for Tor Relay Operators](https://community.torproject.org/relay/community-resources/eff-tor-legal-faq/)
- **What if I take this PC to work, school or abroad?** Press Stop sharing before you go. It stays off, even after a restart.
- **Can I run a Tor bridge at home too?** Not on the same internet connection. Everyone you help can see your internet address, and a censor that blocks it can block your bridge too.

To report a problem, [open a public issue](https://github.com/sgc-labs/PuddleJumper/issues/new/choose), or press **Report a problem** in About.

If you like Puddle Jumper, a star helps other people find it.

[PRIVACY.md](PRIVACY.md) lists what it shares, keeps and contacts. IT departments have [their own page](docs/for-it-departments.md).

## Build it

On Windows, with the .NET SDK named in `global.json`:

```powershell
git clone --recurse-submodules https://github.com/sgc-labs/PuddleJumper.git
```
```powershell
cd PuddleJumper
```
```powershell
dotnet build PuddleJumper.sln -c Release
```

- [CONTRIBUTING.md](CONTRIBUTING.md): the tests, the sharing program (written in Go) and sending a change
- [SECURITY.md](SECURITY.md): reporting a security problem in private
- [For security reviewers](docs/security-reviewers.md): what runs with which rights, and what was checked
- [How SGC Labs apps are built](https://github.com/sgc-labs/sgc-shared/blob/main/docs/how-apps-are-built.md): who writes the code and how it is checked

## Licence

[GPL-3.0-or-later](LICENSE), with no warranty. An [extra permission](LICENSE-EXCEPTION.md) allows shipping it with Microsoft's .NET files. [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists the software it uses.

The licence covers the code, not the name Puddle Jumper or its logo: give a changed version its own. Tor is a trademark of [The Tor Project](https://www.torproject.org/), Inc.
