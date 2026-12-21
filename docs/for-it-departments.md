# Puddle Jumper for IT departments

For the people in a company who decide whether Puddle Jumper may be used, and who install it, limit it or block it: IT, security, network, privacy and legal.

Written for version 0.9.1. The check for new versions (under "Updates") came in 0.9.1: 0.9.0 does not have it. From 0.9.0 Puddle Jumper is installed with a setup program built with WiX. The 0.8.0 beta was a Velopack MSI, released on 5 Dec 2026 as a pre-release. 0.9.0 and later replace it in place: its MSI removes the beta in the same install, and sharing and its settings stay. **Nothing is signed.** "Tested" on this page means run in a virtual machine from unsigned test builds. For the setup program, these were builds numbered 0.8.0, made before the version number was raised to 0.9.0. They were run on 13 Dec 2026 on Windows 10 Pro 22H2 and Windows 11 Enterprise (evaluation, 26H2). They were also run on Windows 10 1607, for the .NET Framework check only. Before those runs, builds numbered 0.9.0 to 0.9.8 of the earlier MSI were run on Windows 11 Enterprise with no network. Those setup builds are not the published one. The setup program published as 0.9.0 on 14 Dec 2026 was installed, repaired, upgraded and removed in virtual machines on Windows 10 22H2 and Windows 11. Not everything this page says of earlier builds was repeated with it, or with 0.9.1. "By the code" means read from the source and not tried. Where something is not known, the page says so.

## What it is, and is not

Puddle Jumper is a Windows app and a Windows service that make a PC a volunteer proxy in Snowflake, the Tor Project's volunteer network. While it is sharing, people in countries that censor the internet connect to the Tor network through that PC. It is not made or endorsed by the Tor Project.

- It carries other people's internet traffic on the connection it is installed on. If your rules do not allow that, see "How to block it".
- It is not a VPN, and does not send the PC's own traffic anywhere.
- It is not a Tor relay or exit. The PC connects to the Tor Project's Snowflake servers, not to the websites people visit.
- It is for 64-bit Windows. It was tried on Windows 11, and in virtual machines on Windows 10 22H2 and Windows 11 Home. Windows 10 22H2, in every edition, left Microsoft's support on 14 Oct 2025, and .NET's lists of supported Windows (for .NET 10 and 11, read 10 Dec 2026) name for Windows 10 only its Enterprise and IoT Enterprise long-term versions (1607, 1809 and 21H2). Of those, 1607 was tried for the setup program's .NET Framework check only; 1809 and 21H2 have not been tried. The setup program refuses no Windows 10 edition by name. It refuses any Windows older than Windows 10 version 1607 (build 14393, the oldest the app's .NET runs on) and installs nothing: 0.9.0 with a page of its own, ending with 1150; from 0.9.1 with Windows' own message (none in a quiet or passive run), ending with `0x8007047E`. It also refuses Windows 10 2004 to 22H2 without the updates the app needs to start (an update number below 5007), with a page of its own and 1150. The .NET the app runs on comes inside it; the setup window runs on .NET Framework 4.8, which Windows 11 and Windows 10 from version 1903 have built in. Windows 10 LTSC 1607 and 1809 may lack .NET Framework 4.8. There the setup program checks for it itself before its window. In a virtual machine with Windows 10 1607 and .NET Framework 4.6.2 (13 Dec 2026): a double-click showed Windows' own message, whose Yes opened Microsoft's 4.8 page without administrator rights; `/quiet` and `/passive`, signed in and as the system, showed nothing; each run ended with 1654 and changed nothing. A removal goes on without 4.8. Install .NET Framework 4.8 first on those versions.
- It has no accounts, no analytics and no central management: no Group Policy template, no remote control, no reporting.

## What is installed, and where

The installer is one file, `PuddleJumperSetup-<version>.exe` (for example `PuddleJumperSetup-0.9.1.exe`), for everyone who uses the PC: WiX's setup engine, with Puddle Jumper's setup window and its MSI inside it. It makes:

| What | Where |
|---|---|
| Programs | `C:\Program Files\PuddleJumper\current`: `PuddleJumper.App.exe` (the app, which the Start menu runs), `PuddleJumper.Elevated.exe` (the elevated helper, which starts `PuddleJumper.Elevated.Helper.exe`) and `snowflake\sgc-snowflake.exe` (the sharing program). Beside them are the .NET runtime, WPF and the libraries the two .NET programs share: 256 `.dll` files, 272 files in all (measured on the build of 9 Dec 2026). Nothing is in the folder above `current`. The folder cannot be moved: the MSI's folder ids are private, and Windows Installer does not take a private property from the command line (Microsoft Learn, "Private Properties"; #134). The folders take their permissions from Program Files, so only administrators can change these files (tested with the earlier MSI, which made the same folders) |
| Start menu | one entry for all users |
| Desktop | a shortcut for all users only when a first install asks for one (**Add a desktop shortcut** under **Options** in the setup window). An update or a repair keeps it; removal takes it away. A quiet install makes none |
| Registry | one entry in the list of apps, under `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall`, named by the setup program's own code (WiX's engine writes it; the MSI's own entry is hidden), and markers under `HKLM\SOFTWARE\SGC Labs` |
| Setup program | a copy in `C:\ProgramData\Package Cache`, which the list of apps runs to remove Puddle Jumper. No copy of the MSI is kept |

The setup program's upgrade code is `{52886EC8-B836-4757-A111-2FD85949E850}`, and the MSI's inside it `{DA699A74-CEF3-4AB4-BF24-C922A3A6926F}`. The 0.8.0 beta's MSI had `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`; the 0.9.0 MSI has an Upgrade row for that code, from 0.0.0 with no upper limit, so it removes any beta in the same install. Shown in a virtual machine on Windows 10 22H2, 10 Dec 2026, with a setup program built from the same sources (numbered 0.8.0, made before the version number was raised to 0.9.0), by the window and by `/quiet` as the system account: the beta was replaced, sharing kept its process, its settings and its pause, the sign-in value and the Start menu entry stayed, Windows' list of apps showed one Puddle Jumper, and a removal afterwards left nothing. In that run a copy of the beta that was open during the update was not closed and kept running (#139). The setup now closes it (see below): on 13 Dec 2026, in virtual machines on Windows 10 22H2 and Windows 11, an update over the beta with the beta open, by the window and quietly as the system, closed it and ended with 0 and no restart. Product codes are new for each build.

Installing starts no sharing. It makes no service, scheduled task or firewall rule. A quiet install makes no sign-in entry either (tested). A first install with the setup window adds the sign-in entry described below, unless **Open Puddle Jumper when I sign in to Windows** under **Options** is unticked. The items below are made only when a person first presses **Start sharing** in the app and Windows' permission question is answered Yes:

| What the first start of sharing makes | Detail |
|---|---|
| Service | `SgcSnowflake`, shown as "SGC Labs Snowflake proxy". Chappa'ai is a sister app from SGC Labs that uses the same service name; a PC has one sharing, whichever app set it up |
| Account | `NT AUTHORITY\LocalService`, with its own service SID and one privilege, `SeChangeNotifyPrivilege` (tested) |
| Start | with Windows, delayed. Windows restarts it if it fails (after 1 minute, 1 minute, then 5 minutes) |
| Program | `C:\ProgramData\SGC Labs\Snowflake\sgc-snowflake.exe`, a copy whose SHA-256 must be the one this version of the app was built with |
| Who may start, stop and pause it | administrators, as for any service, and the one account that first pressed Start sharing. That account may not change how the service is configured |
| Event log source | `SgcSnowflake`, in the Application log |
| Speed limit | only if one is chosen: a Windows QoS policy, `SgcLabs-SgcSnowflake`, for that one program |
| Firewall rule | one, `SgcLabs-SgcSnowflake-HomeNetwork` in the group "Puddle Jumper": outbound, block, every protocol and every profile, for that one program, to the PC's own subnets (`LocalSubnet`), 0.0.0.0/8, 10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, 169.254.0.0/16, 100.64.0.0/10, 224.0.0.0/4, 255.255.255.255, fc00::/7, fec0::/10, fe80::/10, ff00::/8 and 64:ff9b:1::/48 (`SnowflakeProxy.HomeNetworkAddresses`, #107). It allows nothing. **Update Snowflake…** adds it to sharing set up by an earlier version; removal takes it away |
| Scheduled tasks | none |

When a person does any one of three things, the app writes one value, `PuddleJumper`, in that person's own `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. The three are: setting sharing up, switching on **Open Puddle Jumper when I sign in to Windows** in Settings, or leaving it ticked in the setup window. Only the installed copy (`Program Files\PuddleJumper\current`) offers that choice or changes that value. A copy run from anywhere else leaves it alone. The choice is kept as `StartAtSignIn` (a DWORD, 1 or 0) in that person's own `HKCU\Software\SGC Labs\Puddle Jumper`. At 0, setting sharing up does not turn it on. Removing the app deletes `StartAtSignIn` and the `Run` value for every account signed in at the time. Another account keeps its own.

A person can switch off **Check for new versions** in Settings, or untick it under **Options** in the setup window on a first install. Then `CheckForNewVersions` = 0 (a DWORD) is written in that person's own `HKCU\Software\SGC Labs\Puddle Jumper`. Switching it on again deletes the value, and the two keys if they are left empty. A setup run by that person without administrator rights writes the value itself. Any other setup starts the installed app as the signed-in person, and the app writes it and ends. An update, a repair and a silent install read and write nothing. Removing the app deletes the value for every account signed in at the time, and the two keys if they are left empty. Another account keeps its own. Setting the value yourself turns the timed check off for that person.

At each start, the installed copy also removes what the 0.8.0 beta left in the profile of the person who opened it. It does this as that person. It removes `%LOCALAPPDATA%\PuddleJumper` only when the folder holds nothing but Velopack's `Update.exe` (known by its version information) and, if there, an empty `packages` folder. It also removes the folder when only what is left of that remains once `Update.exe` has gone: an empty `packages` folder, or nothing. It removes `%LOCALAPPDATA%\velopack\velopack_PuddleJumper.log`, then that `velopack` folder if it is left empty. It never follows a link or deletes recursively. It does nothing when the app runs as SYSTEM or with an administrator's full token (`EarlierBetaLeftovers`, the library's `VelopackLeftovers`). This is by the code and tests with made-up folders. It was also seen in a Windows 10 virtual machine (13 Dec 2026).

## The elevated helper

The app always runs as the signed-in person. A copy started with administrator rights, from an elevated prompt for example, starts itself again as that person (see "Installing and removing without questions"). Setting up, changing settings, removing, updating the country lists and updating the sharing program need administrator rights. For each of them the app starts `PuddleJumper.Elevated.exe`, and Windows asks for permission each time, unless UAC is set not to ask. The helper does one of those five jobs and ends. It refuses to run from a folder that others can change. It talks only to the app that started it, over a named pipe that is closed to the network. From the app it takes only one of those five jobs and its settings, never a file name or a command line. Windows Installer also starts it once, as the system, when Puddle Jumper is removed.

Three things to know:

- **A standard account is not offered Start sharing.** The app says "An administrator has to start sharing." and shows no button, so there is no prompt to type an administrator's password into (tested). Sign in as an administrator to start sharing. A standard account can then open the app, but cannot start, pause or change anything.
- **The helper accepts only accounts whose SID begins `S-1-5-21`** (local and Active Directory accounts), by the code. Accounts with another kind of SID are refused. Sign-in with a Microsoft Entra account has not been tried.
- **Two weaknesses were found, and the app's own start of the helper closes them.** The .NET runtime in the helper reads some settings from the person's environment. So another program running as the same person could have its own code loaded when that person approves the prompt. Another program of the person's could also end the helper part-way through a change. The launcher closes both. It is `PuddleJumper.Elevated.exe`, which the app starts in place of the helper (tested in the virtual machine). One gap is left. A program of the person's can start the helper directly, without the launcher. The helper then gets the person's environment. The .NET runtime also reads options of its own from the start of the helper's command line, and these can point it at files in another folder. The launcher starts the helper only on a command line of the helper's own, so it passes none of those options (sgc-shared issue 61). While nothing is signed, this gives such a program nothing it could not get by asking for a prompt for a program of its own. It is decided before anything is signed (PuddleJumper issue 13).

## Network

**Inbound.** One TCP port is open, on `127.0.0.1` only. It serves a status page, on a port from 10000 to 40000 chosen when sharing is set up and written in `snowflake.conf`. If another program has that port first, sharing runs without the page and takes the port when it is free. Until then the app says it cannot check sharing. Setting sharing up, updating it or its country lists, and saving its settings while it runs all wait for the page. No other TCP port is open (tested). The page answers only a request that carries its key. The sharing program makes a new key each time it starts and keeps it in `data\status.key`, which only administrators, SYSTEM, the service and the account that set sharing up can read. The page holds counts and states, no addresses. The sharing program also uses UDP ports that Windows picks. It uses them at start, for the daily network check (below), and while people are being connected. No router port forwarding is needed. Windows Firewall gets one rule, which only blocks (above).

**Outbound.** These are all the hosts the code names:

| Host | Port | Why |
|---|---|---|
| `snowflake-broker.torproject.net` | TCP 443 | asks, about every 5 seconds or as the server says, whether someone needs a connection. It sends a random number, its version and kind, the kind of network, the number of people connected (rounded down to a multiple of 8) and the server names it accepts, and then the details a person needs to connect to the PC |
| `snowflake-broker.torproject.net` | TCP 8443 | checks the kind of network at start and once a day. This check sends the PC's network addresses, its private ones included |
| `snowflake.torproject.net`, and names that end with it | TCP 443 (or the port the Tor Project's server names) | the Tor Project's Snowflake servers: checks that they answer, and carries people's traffic to them, encrypted with TLS. Each connection tells the server the address of the person it is for |
| `stun.l.google.com` | UDP 19302 | Google's server: finds the PC's public address |
| `stun.voip.blackberry.com` | UDP 3478 | BlackBerry's server: the same |
| the Tor Project's probe server | UDP, any port | the same network check: a short test connection (WebRTC), at start and once a day, whose address comes back from the check on 8443 |
| the people being helped | UDP, any port | the connection to each person (WebRTC) |

The app itself contacts the status page on the same PC and one internet address: `https://github.com/sgc-labs/PuddleJumper/releases.atom` (TCP 443), GitHub's public list of Puddle Jumper's releases. It asks a random 5 minutes to 6 hours after each start of the app, then every 20 to 28 hours while it runs (nothing is kept between runs, so each start brings its own first check), and when a person presses **Check for a newer version** in About. Each check is one GET with the User-Agent `PuddleJumper`, no cookies and nothing that identifies the person or PC; redirects are followed only to `github.com` over HTTPS, at most 3; the answer may be at most 1 MB and the whole check at most 20 seconds. It goes through .NET's default proxy: `HTTPS_PROXY` if set, otherwise the person's Windows proxy settings (not tested). It downloads and installs nothing: when a newer version is listed, the window offers **Open the download page**, which opens a fixed address on `github.com`. **Check for new versions** (above) turns the timed check off. It opens `github.com`, `community.torproject.org` (the Tor Project's legal FAQ, from About) and, if the licence file is missing, `www.gnu.org` in the browser, only when a person presses a button. The installer needs no network, and setting up sharing finishes without one (both tested).

**Proxies, TLS inspection and VPNs.** None of these has been tested. By the code, there is no proxy setting. The sharing program does not read Windows' proxy settings. It follows `HTTPS_PROXY` and `NO_PROXY` from the service's environment for its HTTPS and WebSocket connections. UDP never goes through them. Certificates are checked by Windows, with no pinning. So an inspecting proxy whose root certificate Windows trusts would be accepted. Puddle Jumper does not look for a VPN. The Tor Project asks volunteers not to run Snowflake sharing while connected to a VPN. The main window says it in short under Learn more while sharing works. A network that blocks all UDP, a sign-in page and an IPv6-only network have not been tried.

## People who connect

They can see the public network address of the PC, and so can the Tor Project's servers and the two address-finding servers above.

They cannot choose where their traffic goes. By the code, the sharing program copies it to a Snowflake server and nowhere else. It refuses a server whose name does not end in `snowflake.torproject.net`, a connection without TLS, and a private address given as the server. Nothing in it opens the PC's files or runs a command for them. The PC's private addresses are taken out of what is sent to them.

To set up a connection, the Snowflake library sends small UDP connection checks to the addresses the other side offers. The library does not take private addresses out of that list. So setting up sharing adds a Windows Firewall rule (above). It blocks the sharing program from sending anything to the PC's own subnets and to private, link-local, shared (100.64.0.0/10), multicast and broadcast addresses, IPv6 included. This was tried in a virtual machine. A copy of curl under the same rule was refused at once by Windows when sending to the gateway and to `fe80::1`. It still reached public websites. The real sharing program under the rule still reached the broker and helped people. Names are looked up by Windows' DNS Client service, not by the program, so the rule does not stop lookups. With that service turned off, lookups sent to a DNS server on the home network would be blocked, and sharing would not work.

What the rule does not cover:
- It works only while Windows Firewall is on. A third-party firewall that turns Windows Firewall off leaves it without effect. So does a group policy that stops Windows using rules made on the PC (local rule merging off). A Windows Firewall rule set to override block rules, or another program's own filters, can let traffic through.
- Windows Firewall does not filter traffic from the PC to itself (`127.0.0.1`, `::1`, or any of the PC's own addresses). So the rule does not cover services on the PC itself.
- Public IPv6 addresses of home devices on another subnet of the home are not in `LocalSubnet`. Nor are those on the same subnet when Windows was given a single address and not told the subnet.
- A device on the home network that the router forwards a port to can still be reached through the home's own public address (hairpin NAT).
- Addresses outside the ranges above that a home network or a VPN uses.

A network segment of its own remains the cautious place for such a PC.

The person at the PC sees counts: connections finished and open now, data, and countries. They do not see who is connected or what passes through.

## What is written, and what the logs hold

| File | Holds |
|---|---|
| `C:\ProgramData\SGC Labs\Snowflake\snowflake.conf` | the settings |
| `...\sgc-setup.txt`, `sgc-snowflake.exe`, `geoip`, `geoip6` | the marker that says which app set it up, the program and the country lists (about 41 MB in all) |
| `...\data\state.json` | totals for the day and the month: data in and out (with the people helped and with Tor), connections ended |
| `...\data\totals-since.json` | when those totals were first started, so the window does not name a day before sharing was set up |
| `...\data\status.key` | the status page's key, 64 characters, made new each time the sharing program starts |
| `...\data\past-months.json` | for each of up to 24 months that have ended: its first and last day, data in and out, connections ended |
| `...\data\snowflake.log`, `snowflake.log.1` | 1 MB each at most: when sharing started, paused and stopped, when connections opened and closed, errors. Network addresses are replaced with `[scrubbed]` |
| `...\data\crash.log`, `crash.log.1` | what a crash of the sharing program printed, checked when the program starts. `crash.log` is moved aside as `crash.log.1` once it passes 256 KB, and scrubbing keeps at most the last 1 MB of each, so the two are about 1.3 MB at most together. For a moment while a file is scrubbed there is also a `.crash-*.tmp` file. Addresses are scrubbed the next time it starts, so the newest can hold one until then; only administrators, SYSTEM and the service can open these files |
| `C:\Program Files\PuddleJumper\current\support\support.log` | 32 KB at most: what the helper did, in fixed words and numbers, with no names, paths or addresses |
| Application event log, source `SgcSnowflake` | an error if the service could not start |
| `%LOCALAPPDATA%\SGC Labs\Puddle Jumper\windows.json`, in each account | where that person left the app's windows, and their size |

The files in `ProgramData\SGC Labs\Snowflake` and in `data` can be read by administrators, the service and the account that set sharing up. The crash logs can be read by administrators and the service only. Only administrators (and, for `data`, the service) can change any of them. So under another account, the app says that sharing belongs to another account, and shows no Settings. To an administrator there it offers **Remove sharing…**, which removes sharing for every account (the same removal as Settings' **Remove sharing…**, after its own question); a standard account is told that an administrator can do that. A troubleshooting record made there says the log could not be read. An administrator account gets past this only when its programs run with full rights: the built-in Administrator, or any administrator with UAC off. With Windows' administrator protection on, **Remove sharing…** is refused before Windows asks, as the other administrator jobs are. A PC set up by 0.9.0 or earlier lets every signed-in user read these files until the account that set sharing up runs sharing's update (**Update Snowflake…**). No list of the people helped is kept. Their addresses are in memory while they are connected. Counts by country are in memory only. Logs are limited by size, not by age. They go only to these files, and nothing is sent anywhere. **Keep logs** in Settings turns off the three logs. Whether any of this is personal data for your company is for your own privacy team to decide. Nobody has made that assessment here.

## Installing and removing without questions

WiX's setup engine takes the usual switches. The basic forms are:

```
PuddleJumperSetup-0.9.1.exe /quiet /norestart
"C:\ProgramData\Package Cache\{bundle code}\PuddleJumperSetup-0.9.1.exe" /uninstall /quiet /norestart
```

The second is in the `QuietUninstallString` of the list-of-apps entry, which WiX's engine writes as the cached setup program's path followed by `/uninstall /quiet` (WiX's source, `src/burn/engine/registration.cpp`).

The switches it takes:

| Switch | Does |
|---|---|
| `/quiet` (also `/q`, `/s`, `/silent`) | no window and no question |
| `/passive` | shows the progress with nothing to answer. It closes itself when done or when it refuses to start (1638, 1150 or 1654), but stays open on a failure, a cancel or a job that needs a restart to finish, so use `/quiet` for unattended installs |
| `/norestart` | never restarts the PC; a run that needs a restart ends with 3010 |
| `/log <file>` | writes the setup's log to that file |
| `/uninstall` | removes Puddle Jumper |
| `/repair` (also `/modify`) | puts the installed version back as it should be |
| `/layout [folder]` | copies the setup program into a folder |

`/?`, `/h` and `/help` list these switches in a message box and end with 0 once it is closed; with `/quiet` they show nothing and end with 0 at once. A switch it does not know is ignored: the setup runs as if it were not there, so on its own it opens the setup window.

The exit codes (`lib\sgc-shared\src\Sgc.Setup\SetupFlow.cs`):

| Code | Means |
|---|---|
| 0 | done |
| 3010 | done, and Windows needs a restart to finish (3017: failed, and a restart is needed) |
| 1602 | cancelled, or Windows' permission question was answered No |
| 1638 | a newer version is installed; nothing changed |
| 1150 | Windows is older than Windows 10 1607, or Windows 10 lacks the updates the app needs; nothing changed. From 0.9.1 a Windows older than 1607 ends with `0x8007047E` (the same code in its longer form) |
| 1654 | .NET Framework 4.8 is missing; nothing changed |
| 1260 | Windows refused to ask for an administrator's permission, as on a standard account where this PC refuses every such request; nothing changed |
| 1621 | the setup window could not start; an install, update or repair changed nothing (a removal goes on without it) |
| 1603 | the install failed, and nothing more is known |

Any other failure ends with the Windows error's own number where there is one, or else the engine's error code as it is.

**Run with the setup program.** On 13 Dec 2026, test builds of the setup program were run in virtual machines on Windows 10 Pro 22H2 and Windows 11 Enterprise 26H2. They ran as the system account with `/quiet /norestart /log`, as a deployment tool runs it. The jobs were an install, a repair (`/repair`), an update over the 0.8.0 beta and a removal (`/uninstall`). The last three were each also run with the app open. All ended with 0 and no restart, and each removal left nothing of Puddle Jumper's that was checked. By the code, a quiet removal keeps each person's `windows.json` (below). The same jobs were done by the setup window. Removals were also done from Windows' list of apps, one of them with sharing set up. Before that, the earlier MSI was run the same way (6 and 7 Dec 2026, issue 9). An older version over a newer one was refused.

**An open copy of the app is closed first.** Every install, update, repair and removal closes `PuddleJumper.App.exe` before files are replaced or removed. This is done in `installer\Package.wxs` with WiX's `util:CloseApplication`. On the desktop of the person installing, each copy is asked to end, as at sign-out, and given up to 5 seconds. Any copy still running, in any session and under any account, is then ended as the system, with exit code 1. A copy that does not answer can hold this step longer. When a copy is open that the run cannot reach, the step waits the full 5 seconds, so the timings below will be longer. Such a copy is any copy in a run as the system, or a copy in another session. The app is matched by its file name, so a copy run from another folder is ended too. This step asks for no restart. A helper (`PuddleJumper.Elevated.exe` or `PuddleJumper.Elevated.Helper.exe`) at work during an update is not closed. It can still leave files for a restart. Sharing runs as its own process and is not closed. After a quiet or passive run the app is not started again. It starts at the next sign-in, or from the Start menu. Before that step, just before the package runs, the setup itself ends open copies of the installed program at its own path. It ends every copy its account may end, waiting up to 10 seconds. In a quiet run as the system that is every copy; with the window, it is the person's own. This matters most over the 0.8.0 beta. Its package has no closing step, and Windows Installer removes it before this package's closing step runs. So during an update with the window, a copy in another person's session is closed only after the beta's files have gone. Windows Installer moves those in use aside.

The removal also ends every running copy of the installed app, in every session and under any account. Then it removes sharing, its files and the program folder. This is by the code. In the virtual machines, a second copy run as the system account in another session was ended. A copy open under a second signed-in person has not been tried. Upgrading over an older version and repairing keep sharing as it is. Going back to an older version is refused.

**A quiet repair can restart the PC.** In the virtual machine, a quiet repair (`/fa` and `REINSTALL=ALL`, both with `/qn`) was run while the app was open. Windows Installer could not replace four of the app's files while they were in use, so it left them for the next restart. Because `/qn` allows that restart, it restarted the PC without asking (exit code 1641). With the app closed, the same repair ended with exit code 0 and nothing restarted. The repair itself worked either way, and sharing ran afterwards. An upgrade with the app open replaces the same files, so the same could happen. Those runs were before the open app was closed first (above). With the setup program, a quiet repair and a quiet update with the app open ended with 0 and no restart in the virtual machines. Their Windows Installer logs had no files in use. To keep a quiet install, upgrade or repair from ever restarting the PC, add `/norestart` (Windows Installer's own switch). If files were in use, they are then replaced at the next restart. Windows Installer's documented exit code for that is 3010.

- There is no unattended way to set up sharing: after a silent install nothing is shared until a person sets it up.
- **The setup window's last page has "Open Puddle Jumper".** It starts the app as the person who ran the setup (the setup window runs with normal rights; only WiX's engine asks for administrator rights). A quiet install shows no window and starts nothing. When the setup was itself started with administrator rights, the setup window does not pass them on: it asks Explorer to start the app, so the app runs as the signed-in person; it never falls back to a start with administrator rights. If the app is not opened, the window stays open and says "Puddle Jumper did not open. Open it from the Start menu."; if Explorer was given the start and has not answered within 10 seconds, it says "Puddle Jumper may open. If not, open it from the Start menu." and the app may still open (sgc-shared's `UnelevatedShell`; seen in a Windows 11 virtual machine: from a setup started with administrator rights the app ran without them, and with Explorer not running the page said to open it from the Start menu; the 10-second case is tested with fakes only). A copy of the app that is started with administrator rights some other way, from an elevated prompt for example, does not stay that way: at its very start, before any window, the tray icon, its one-copy lock or the helper, it starts itself again as the signed-in person through Explorer, with the extra argument `--restarted-unelevated`, and ends (`src\PuddleJumper.App\UnelevatedStart.cs`; tested with fakes, and seen in a virtual machine when it was started from an elevated prompt). If the restart cannot be done the app carries on and says once, in a notification at the tray icon, that it is running with administrator rights and should be closed from the tray menu and opened from the Start menu. With Explorer not running there is no tray icon, so that notification is not seen. A web page, a Settings page or a file that such a copy opens is still asked of Explorer, not started by the copy itself (`AsThePerson`). With UAC off, or signed in as the built-in Administrator, Explorer itself has full rights, so the app it starts has them too, and there is no normal-rights token to start with, so the app carries on and says nothing (`UnelevatedStart.Decide`). A copy that someone starts as the built-in Administrator while another account is signed in also has no such token: it keeps full rights and says nothing.
- Removing Puddle Jumper takes away only sharing that Puddle Jumper set up. Sharing that Chappa'ai set up on the same PC is left as it is, because the removal checks the sharing's marker and goes on only when the marker says Puddle Jumper made it. The Remove buttons in the app check it the same way (by the code).
- If sharing cannot be stopped in about a minute, Windows removes the app anyway and leaves the rest (by the code).
- Removal takes away the sign-in value described above, where a person made one, from every account that is signed in at that moment and whose value starts exactly the installed app. An account that is not signed in then keeps its value (by the code).
- `windows.json` (in the table above) holds only where that person left the app's windows, and their size. The removal deletes it for the person who runs the setup, and only when the setup window runs without full rights, as it does when that person removes the app from Settings or from Windows' list of apps. Every other account keeps its copy. So does every account after a quiet removal as the system account, or one run with full rights (from an elevated prompt, as the built-in Administrator, or with UAC off). An update keeps it too. To clear it, delete `windows.json` in `C:\Users\<name>\AppData\Local\SGC Labs\Puddle Jumper` for each account, and `windows.json.tmp` beside it if a save was cut short; the empty folders can go too (by the code: sgc-shared's `WindowPlacesFile`).
- Not tested: Intune, Configuration Manager, Group Policy deployment, and removal while people are being helped. These wait until someone asks for them.
- winget: not run. For an app it did not install, winget runs the quiet removal command in the list-of-apps entry, which is the `/uninstall /quiet` above. Issue 294 is where company-style installing and removing is followed.
- SmartScreen on a downloaded copy of the setup program was seen in a Windows 11 virtual machine (10 Dec 2026): "Windows protected your PC", "Microsoft Defender SmartScreen prevented an unrecognized app from starting", publisher unknown, More info, then Run anyway. Smart App Control was then turned on in Windows Security in the same machine; there it blocked neither the setup program, with or without the download mark and before and after a restart, nor the installed app, nor a new unsigned test program, and logged no block, so how it treats Puddle Jumper on a real PC is not known (issue 113). Smart App Control has no exception for one program. AppLocker, App Control and Defender have not been tested. No exclusion is asked for. The sharing program runs from `C:\ProgramData\SGC Labs\Snowflake`, which AppLocker's default rules do not allow, so a rule for that path or for its hash is needed (not tested).

## Updates

There is no automatic update. A while after each start, then about once a day while it runs, the app checks GitHub's list of releases (see "Network"). When a newer version is out, it says so and offers its download page. **Check for new versions** turns that off. It is in Settings, or under **Options** in the setup window on a first install. The registry value above turns it off too. To update, run the newer setup program. It replaces the older version in one step. That does not replace the sharing program that is already set up. For that, the account that set it up presses **Update Snowflake…** in Settings or in the main window (tested).

## Limits, and who may change them

Settings has these limits and choices. People at once: 1 to 200, or no limit; 10 at first. Data each month: none at first. Spreading it across the month. Speed: none at first. Pausing on battery: on at first. Pausing on a connection Windows calls metered: on at first when 0.9.1 or later sets sharing up, off on a PC updated from an earlier version. Keeping logs: on at first. Each change needs an administrator's approval. The speed limit is a Windows rule. Whether it holds all that the program sends has not been measured. There is no way to set or lock these from outside the PC. Nothing stops an administrator of the PC from changing them.

## How to block it

- **Network:** block `snowflake-broker.torproject.net` and every name that ends in `snowflake.torproject.net`. That includes names such as `01-snowflake.torproject.net` that are not under it, so a rule on `*.snowflake.torproject.net` is not enough. A rule on `*.torproject.net` covers all of them. By the code, without the first nobody new is sent to the PC. Without the second, nothing can be carried. With no network, the app said "New people cannot connect just now" (tested). Connections already open last until they end. The two STUN servers are used by other programs too.
- **Programs:** `PuddleJumper.App.exe`, `PuddleJumper.Elevated.exe` and `sgc-snowflake.exe`, which is in two folders (above). Also the setup program while it installs or removes; it runs `PuddleJumper.Setup.exe` from a temporary folder. An allow list needs those three and `PuddleJumper.Elevated.Helper.exe` for the app, for setting up sharing and for sharing itself. Some allow lists cover libraries too, such as AppLocker's DLL rules and App Control for Business. There it also needs every `.dll` in `current`, which the two .NET programs load. It also needs WiX's custom-action DLL (signed by FireGiant, version 7.0.1). Windows Installer loads it from a temporary file to close an open copy of the app. Where it is blocked, an install, update, repair and removal all fail. Nothing is signed, so there is no publisher to make a rule for. A rule by file hash holds for one version only. Such rules have not been tested.
- **Service:** stop and disable `SgcSnowflake`. An administrator of the PC can switch it on again.
- **Removal:** as above, or `sc query SgcSnowflake` to find PCs that have it set up.

## Licences

GPL-3.0-or-later, with no warranty: [LICENSE](../LICENSE). The other software in it, including the Tor Project's Snowflake library (BSD-3-Clause), the .NET runtime (MIT) and Tor's country lists (CC BY-SA 4.0), is in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md). Both files are installed beside the app. There is no SBOM file, and no export classification has been made.

## Signing and hashes

No file of ours is signed, so Windows' permission question for the helper says "Publisher: Unknown" (tested). Signing is planned, through the SignPath Foundation. Releases do not wait for it. Each release carries `SHA256SUMS.txt`. It lists the SHA-256 of the setup program. From 0.9.0 it also lists the programs inside it and our .dll files that hold their code, taken out of the setup program itself. The 0.8.0 beta lists the installer and two of the programs. The sharing program's SHA-256 is in `snowflake/SHA256SUMS` in the source. It is built twice from pinned sources, in the project's automated checks, and both builds must match that value. The setup program has not been shown to be reproducible.

## Security contact, support and end of life

Report a security problem through GitHub's private reporting, as [SECURITY.md](../SECURITY.md) says. There is no other contact, no phone line and no bounty. The aim is to answer within a week; it is an aim, not an agreement.

Support is the project's public issues, with no promised time. There is no contract and no long-term version. Until version 1.0 only the newest release is supported, and older ones are not patched. No end date is set and none is promised.

## Accessibility

Automated tests check names, tab order and key handling. Looked at in the virtual machine: light, dark, the black and white contrast themes, text size 225%, and 125% and 175% scaling. The faults found there were fixed or have issues; the fixes made after build 0.9.8 have not been looked at there. Narrator has been listened to on one PC for two things only: the tray menu's start-with-Windows item with its state, and the main window's headline as it changes. Nothing else has been heard, and NVDA and JAWS have not been tried. There is no VPAT or other conformance report.
