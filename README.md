<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-pj/lockup-animated.svg">
    <img src="assets/logo-pj/lockup-light-animated.svg" alt="Puddle Jumper" width="320">
  </picture>
</h1>

**Lend a little of your PC's internet to people whose own is censored.** Puddle Jumper is a Windows app for Snowflake, the
Tor Project's volunteer network: people in countries that censor the internet can connect to the Tor network through your PC. You do not need to run a Tor relay, open ports on your router or keep a browser tab open.

**Is it safe for me?** Nobody browses from your internet address. Your PC passes on encrypted traffic to the Tor Project's Snowflake server and nowhere else. The sites people visit see a Tor address, not yours. What passes through is other people's data, and Puddle Jumper cannot read it. They cannot reach your files. Windows Firewall keeps them off your home network (sharing the 0.8.0 beta set up gets that rule once you press **Update Snowflake…** in Settings). You choose how much data, how many people at once and (except on Windows Home) how fast. It starts with no monthly limit. If your plan charges for data, set one in Settings once you have set it up. As with every Snowflake volunteer, the person you help sees your internet address. So do the Tor Project's servers and the two servers that tell your PC its own address (Google's and BlackBerry's). More answers: [Questions before you share](#questions-before-you-share).

**Why not Tor's own Snowflake?** Puddle Jumper runs the Tor Project's own Snowflake code. Their browser extension runs inside your browser, and their standalone version needs technical setup. Puddle Jumper makes it a Windows app: one button to start sharing, sharing that starts with Windows, a window and an icon by the clock, limits, and one button to remove it.

> Status: pre-release, for testing. The newest version is on the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases).

Puddle Jumper is not made, endorsed or supported by the Tor Project, and is not affiliated with it. Tor is a
trademark of [The Tor Project](https://www.torproject.org/), Inc.

## Download

The download is the newest version on the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases). It is for most Windows 10 and 11 PCs: 64-bit, with an Intel or AMD processor. Windows 11 on a PC with an Arm processor may run it, but that has not been tested. Windows 10 on Arm, and Windows in S mode, cannot run it. On Windows 10 it needs version 1607 or later with the latest Windows updates (Windows Settings > System > About shows your version), and the setup program needs .NET Framework 4.8: if either is missing, setup says so and changes nothing. The release notes say which Windows it was tested on.

Every version so far is a pre-release. Each was tested on one real PC, running Windows 11. Windows 10 22H2 and Windows 11 Home were tested only in virtual machines (test copies of Windows), not on real PCs. Microsoft no longer supports Windows 10 Home or Pro (since October 2025), and neither does .NET, the Microsoft software Puddle Jumper is built with. Puddle Jumper still runs there. For IT departments: [Puddle Jumper for IT departments](docs/for-it-departments.md).

1. Download the file the release names and open it. From 0.9.0 that is `PuddleJumperSetup-<version>.exe`.
2. Windows may say "Windows protected your PC", because this version is not signed yet: a signature is how Windows knows who made a program. Choose **More info**, then **Run anyway**. It may say this again for each new version until Puddle Jumper is signed. If Smart App Control blocks it, it can't be installed while Smart App Control is on.
3. Open Puddle Jumper from the Start menu and press **Start sharing**. Starting sharing the first time, changing it or removing it needs an administrator account.
4. Its icon is by the clock. If you can't see it, click the **^** arrow there. To keep it in view, right-click the taskbar, choose **Taskbar settings** and turn Puddle Jumper on under **Other system tray icons** (on Windows 10, under **Select which icons appear on the taskbar**).

To remove it, press **Remove Puddle Jumper…** in its Settings, or use Windows Settings > Apps. Sharing is removed with it, but only sharing Puddle Jumper started. Sharing that another app started is left as it is. If sharing can't be stopped within about a minute, it is left running: install Puddle Jumper again, press **Remove sharing…** in Settings, then remove the app.

Puddle Jumper does not update itself: to update, you run the next version's download over it. From 0.9.1 it tells you when a newer version is out (**Check for new versions**, in Settings or under **Options** in the setup window on a first install, turns that off). **0.9.0 does not**, so with 0.9.0 look at the Releases page now and then. After you update from 0.9.0 or the 0.8.0 beta, open Puddle Jumper and press **Update Snowflake…**, in its window or in Settings. It needs an administrator account. Until you do, sharing goes on with the Snowflake program you had, without the fixes to sharing, the pause on a limited-data connection or past months.

What changed in each version is in the [changelog](CHANGELOG.md).

## What it does

- **One button to start sharing.** Press **Start sharing**, read what will be shared, press **Start sharing** again, then say yes when Windows asks for your permission.
- **Says what it is doing in plain words**, in its window and on its icon by the clock, and gives a button when something needs fixing.
- **Pauses and limits.** How many people at once, data each month, speed (not on Windows Home), and pausing on battery or on a
  limited-data connection, such as a phone's hotspot (on Windows 11, and on Windows 10 from version 2004).
- **Keeps going in the background.** Sharing carries on when you close the window, and starts with Windows. It stops while the PC sleeps. The sharing program does not browse or open
  your files.
- **One button to remove it**, with everything it set up.

## What runs on your PC

Installing Puddle Jumper starts no sharing. When you first press **Start sharing** and say yes to Windows, it adds:

- The sharing program, `sgc-snowflake.exe`, as a Windows service. It starts with Windows, even when nobody is signed in,
  and runs as Local Service, a built-in Windows account with few rights.
- A Windows Firewall rule for that program. It only blocks: it keeps the people you help off your home network.
  Sharing that the 0.8.0 beta set up gets this rule only once you press **Update Snowflake…** in Settings.
- If you choose a speed limit (not on Windows Home), a Windows setting that holds that program to it.

Puddle Jumper itself shows an icon by the clock, and opens when you sign in unless you turn that off.

The sharing program keeps totals and short logs on your PC (**Keep logs** in Settings turns the logs off, and **Delete logs…** deletes
the logs already kept, not the totals). It has a status page with counts and no addresses, where Puddle Jumper's window reads its numbers. Programs on your PC can read it; nothing outside it can.
[PRIVACY.md](PRIVACY.md) lists what is kept, and [Network](docs/for-it-departments.md#network) lists every server and port.
The sharing program is the Tor Project's Snowflake library, unchanged, run as a Windows service:
[what differs from their command-line program](snowflake/host/UPSTREAM.txt).

## What it shares, and with whom

- The people you help can see your PC's internet address. So can the Tor Project's servers it talks to, and two servers, one
  run by Google and one by BlackBerry, that help it find that address. GitHub sees it when Puddle Jumper checks for new versions. The websites the people visit see the address of a Tor
  server, not yours. If you look at Resource Monitor or your firewall's log, you may see addresses you do not recognise next to `sgc-snowflake.exe`. Many will be
  the people being helped and the servers sharing uses, which is normal for sharing like this. The sharing program
  does not browse or open your files. Puddle Jumper does not show who they are and does not save a list of them.
- What passes through is other people's data, on its way to the Tor Project's Snowflake server. It is encrypted, and Puddle
  Jumper cannot read it. Check your internet provider's terms, and whose connection it is, before you start.
- No accounts and no analytics.

What it shares, keeps and contacts, in one page: [PRIVACY.md](PRIVACY.md). Everything it does, the limits of each setting and what was and was not checked: [the app's README](src/PuddleJumper.App/README.md).

## Questions before you share

The same answers are in Puddle Jumper's About window, under **Is it safe for me?**.

- **Do I use Tor myself?** No. Other people reach the Tor network through this PC. Your own browsing does not go through Tor.
- **Can I see what they send?** No. It is encrypted, and neither you nor Puddle Jumper can read it.
- **How much data does it use?** As much as the people you help need, unless you set a limit. In Settings you can limit data each month, people at once and, except on Windows Home, speed.
- **Who can see my internet address?** The people you help, the Tor Project's servers, servers run by Google and BlackBerry that help find this address, and GitHub when Puddle Jumper checks for new versions. Your internet provider sees these connections, but not what passes through.
- **Which networks can I share on?** Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Pause sharing while a VPN is connected, as the Tor Project asks.
- **Is it legal where I live?** Puddle Jumper cannot tell you: laws differ by country. The Tor Project has a legal FAQ about United States law, for people who run parts of Tor. It is not legal advice. [The Legal FAQ for Tor Relay Operators](https://community.torproject.org/relay/community-resources/eff-tor-legal-faq/)
- **What if I take this PC to work, school or abroad?** Pausing does not last past a restart: sharing starts again wherever this PC is. Before using it on a work or school network, or in a country that blocks Tor, open Settings and press **Remove sharing…**. To take the app off as well, press **Remove Puddle Jumper…** instead.

## Taking part

[CONTRIBUTING.md](CONTRIBUTING.md) for changes and problems, [SECURITY.md](SECURITY.md) for a security problem (in private). [How SGC Labs apps are built](https://github.com/sgc-labs/sgc-shared/blob/main/docs/how-apps-are-built.md) says who writes the code and how it is checked.

## Building from source (for programmers only)

Needs Windows, and the .NET SDK named in `global.json`. The shared library is a git submodule, so clone with it:

```powershell
git clone --recurse-submodules https://github.com/sgc-labs/PuddleJumper.git
```
```powershell
dotnet build PuddleJumper.sln -c Release -warnaserror
```

In a clone you already have, run `git submodule update --init` first.

Run the checks with `tests\check.ps1`. They need the .NET SDK installed for your account only, in `%LOCALAPPDATA%\Microsoft\dotnet`.

The sharing program is in `snowflake` and is built separately with Go. In a folder with a short path, run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1 -Check
```

Run it from an ordinary window, not an administrator one. It downloads the Go version it names, tests, builds the program twice, and stops unless both match `snowflake\SHA256SUMS`.
To check a release, check out its tag first: the hash of your `sgc-snowflake.exe` is then the one in the release's
`SHA256SUMS.txt`.

Package versions are locked: each project's `packages.lock.json` lists every package it uses, with its hash, and the build on
GitHub stops when a restore would take anything else. After changing a package or the SDK version in `global.json`, here or in the shared library,
refresh the lock files and commit them with the change:

```powershell
dotnet restore PuddleJumper.sln --force-evaluate
```

A clone of your own fork looks for the library beside it, under your account, because `.gitmodules` gives its address
relative to the repository's own. If you have not forked sgc-shared too, point your clone at ours (this changes no file):

```powershell
git submodule init
git config submodule.lib/sgc-shared.url https://github.com/sgc-labs/sgc-shared.git
git submodule update
```

## Licence

Free software under the GNU General Public License, version 3 or later (GPL-3.0-or-later): see [LICENSE](LICENSE). It comes
with no warranty. The software it uses, and under which licences, is in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

The licence covers the code. The name Puddle Jumper and its logo say who made this app: if you pass on a changed version,
give it a name and logo of its own. Tor and Snowflake are names the Tor Project uses for its own software; no Tor or
Snowflake logo is used here.
