<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-pj/lockup-animated.svg">
    <img src="assets/logo-pj/lockup-light-animated.svg" alt="Puddle Jumper" width="320">
  </picture>
</h1>

**Lend a little of your PC's internet to people whose own is censored.** Puddle Jumper is a Windows app for Snowflake, the
Tor Project's volunteer network: while it is running, people in countries that block the open internet can connect to the Tor
network through your PC. You do not need to run a Tor relay, open ports on your router or keep a browser tab open.

**Is it safe for me?** Nobody browses from your address. Your PC passes on encrypted traffic to the Tor Project's Snowflake bridge and nowhere else, so the sites people visit see a Tor address, not yours. Puddle Jumper cannot see what they do, and they cannot reach your files or your home network. You choose how much data, how many people at once and (except on Windows Home) how fast. As with every Snowflake proxy, your address is seen by the person you help, by Tor's Snowflake servers and by the two servers that tell it its own address (Google's and BlackBerry's).

**Why not Tor's own Snowflake?** This is Tor's Snowflake proxy: Puddle Jumper runs the Tor Project's standalone proxy code. Their browser extension runs inside your browser, and their standalone proxy is set up from the command line, with Docker or from a package. Puddle Jumper makes it a Windows app: one button to set up, sharing that starts with Windows, a window and an icon by the clock, limits, and one button to remove it.

> Status: early development. A beta (0.8.0), an early version for testing, is on the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases); 0.9.0 will follow.

Puddle Jumper is not made, endorsed or supported by the Tor Project.

## Download

Get the installer, `PuddleJumper-<version>-win.msi`, from the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases), for Windows 11 or Windows 10 (64-bit). On Windows 10, install the latest Windows updates first: without them Puddle Jumper cannot start, so the installer says so and stops ([#92](https://github.com/sgc-labs/PuddleJumper/issues/92)). Windows 10 has so far been tried only in a virtual machine ([#16](https://github.com/sgc-labs/PuddleJumper/issues/16)). On Windows Home the speed limit is not available ([#93](https://github.com/sgc-labs/PuddleJumper/issues/93)); Windows Home has so far been tried only in a virtual machine. Windows in S mode runs only apps from the Microsoft Store, so Puddle Jumper cannot run there.

1. Download the `.msi` file and open it.
2. Windows may say "Windows protected your PC", because this beta is not signed yet. Choose **More info**, then **Run anyway**.
3. When it is installed, open Puddle Jumper and press **Set up**.
4. Its icon is by the clock. If you can't see it, press **^** there. To keep it in view, turn Puddle Jumper on in Settings > Personalisation > Taskbar > **Other system tray icons** (Windows 10: **Select which icons appear on the taskbar**).

To remove it, use Settings > Apps.

For IT departments: silent install and removal commands, exit codes and what is installed are in [Puddle Jumper for IT departments](docs/for-it-departments.md).

## What it does

- **One button to set it up.** Press **Set up**; Windows asks for your permission. While you use it, its window and tray run with your normal rights, and only its helper gets administrator rights, after you say yes. (From 0.9.0 the installer starts the app from none of its own steps; two starts are left, an upgrade from the 0.8.0 beta and the installer's last page, which opens the app as it closes. When the installer was run with administrator rights, that start has them too (seen in a virtual machine), so the app starts itself again with your normal rights and ends the first copy, before it opens a window (seen in a virtual machine: one copy left, with normal rights, its window in front). If it cannot, it carries on and says so once, unless the PC is set to run every program with administrator rights, where it says nothing: [#73](https://github.com/sgc-labs/PuddleJumper/issues/73).)
- **Says what it is doing in plain words**, in its window and in the tray, and gives a button when something needs fixing.
- **Pauses and limits.** How many people at once, data each month, speed (not on Windows Home), and pausing on battery.
- **Keeps going in the background.** Sharing runs as its own Windows service under a low-privilege account, and carries on when
  you close the window.
- **One button to remove it**, with everything it set up.

## What it shares, and with whom

- The people you help can see your PC's network address. So can the Tor Project's servers it talks to, and two servers, one
  run by Google and one by BlackBerry, that help it find that address. The websites the people visit see the address of a Tor
  server, not yours. If you look at Resource Monitor or your firewall's log, you may see addresses you do not recognise. Many will be
  the people being helped and the servers sharing uses, which is normal for sharing like this. The sharing program
  does not browse or open your files. Puddle Jumper does not show who they are and does not save a list of them.
- What passes through is other people's data, on its way to the Tor Project's Snowflake server. Puddle Jumper does not show it
  to you. Check your internet provider's terms, and whose connection it is, before you start.
- No accounts and no analytics.

Everything it does, the limits of each setting and what was and was not checked: [the app's README](src/PuddleJumper.App/README.md).

## Building from source

Needs Windows, and the .NET SDK named in `global.json`. The shared library is a git submodule, so clone with it:

```powershell
git clone --recurse-submodules https://github.com/sgc-labs/PuddleJumper.git
```
```powershell
dotnet build PuddleJumper.sln -c Release -warnaserror
```

In a clone you already have, run `git submodule update --init` first. The sharing program is in `snowflake` and is built
separately with Go: see [docs/release-puddle-jumper.md](docs/release-puddle-jumper.md).

A clone of your own fork looks for the library beside it, under your account, because `.gitmodules` gives its address
relative to the repository's own. If you have not forked sgc-shared too, point your clone at ours (this changes no file):

```powershell
git submodule init
git config submodule.lib/sgc-shared.url https://github.com/sgc-labs/sgc-shared.git
git submodule update
```

## Taking part

[CONTRIBUTING.md](CONTRIBUTING.md) for changes and problems, [SECURITY.md](SECURITY.md) for a security problem (private, please).

## Licence

Free software under the GNU General Public License, version 3 or later (GPL-3.0-or-later): see [LICENSE](LICENSE). It comes
with no warranty. The software it uses, and under which licences, is in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

The licence covers the code. The name Puddle Jumper and its logo say who made this app: if you pass on a changed version,
please give it a name and logo of its own. Tor and Snowflake are names the Tor Project uses for its own software; no Tor or
Snowflake logo is used here.
