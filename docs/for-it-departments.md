# Puddle Jumper for IT departments

For the people who decide whether Puddle Jumper may be used at work, and who install it, limit it or block it. It describes version 0.9.4.

## In short

- Puddle Jumper makes a PC a volunteer proxy in Snowflake, the Tor Project's volunteer network. People in countries that censor the internet reach the Tor network through that PC and the network it is on.
- It is meant for a person's own connection, not a work network. If your rules do not allow it, see [How to block it](#how-to-block-it).
- It is not a Tor relay or exit. The PC connects to the Tor Project's servers, not to the sites people visit.
- It is not a VPN. The PC's own traffic does not go through it.
- **Nothing is signed.** Every release is a pre-release until 1.0.0.
- There is no central management: no Group Policy template, no remote control, no reporting. There are no accounts and no analytics.
- It is not made or endorsed by the Tor Project.

## Which Windows

- 64-bit Windows 11, or Windows 10 version 1607 or later, on an Intel or AMD processor. Windows 11 on Arm runs it by emulation, tried in one virtual machine only. Windows 10 on Arm can't run it. Windows 10 2004 to 22H2 need an update number of 5007 or higher. Setup refuses anything older and changes nothing.
- Windows in S mode can't run Puddle Jumper.
- Setup needs .NET Framework 4.8. Windows 11, and Windows 10 from version 1903, have it. Windows 10 LTSC 1607 and 1809 may not: install it first. The .NET the app runs on comes with it.
- Version 0.9.4 was tested in virtual machines only, on Windows 10 22H2 and Windows 11 Enterprise. Earlier versions also ran on one Windows 11 PC and on Windows 11 Home. Windows 10 LTSC 1809 and 21H2 are not tested.
- On Windows 11 on Arm, version 0.9.3 was installed quietly, reached the Tor Project's servers, and was stopped, started, repaired and removed. Not tried there: an ordinary Arm PC, setup's own window, Windows' permission prompt, a restart, an update from an older version, sharing over IPv6, and a person connecting.
- Microsoft's support for Windows 10 22H2 ended on 14 October 2025. On Windows 10, .NET supports only the LTSC versions.

## What setup installs

One file, `PuddleJumperSetup-<version>.exe`, installs for everyone who uses the PC.

| What | Where |
|---|---|
| Programs | `C:\Program Files\PuddleJumper\current`. You cannot choose another folder |
| Start menu | one entry, for all users. A desktop shortcut only if a person asks for one |
| List of apps | one entry, under `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall` |
| Setup program | a copy in `C:\ProgramData\Package Cache`, used to remove it |
| Markers | under `HKLM\SOFTWARE\SGC Labs` |

Installing starts no sharing: it is made ready and left stopped. There is no scheduled task.

Upgrade codes: setup `{52886EC8-B836-4757-A111-2FD85949E850}`, and the MSI inside it `{DA699A74-CEF3-4AB4-BF24-C922A3A6926F}`.

**Each person's own registry** can hold these, under `HKCU\Software`:

| Value | Means |
|---|---|
| `Microsoft\Windows\CurrentVersion\Run`, `PuddleJumper` | opens the app at sign-in |
| `SGC Labs\Puddle Jumper`, `StartAtSignIn` | that person's choice, 1 or 0 |
| `SGC Labs\Puddle Jumper`, `CheckForNewVersions` = 0 | the timed check for new versions is off. You can set this yourself |
| `SGC Labs\Puddle Jumper`, `Theme` | that person's choice, 1 light or 2 dark. No value: the same as Windows |
| `SGC Labs\Puddle Jumper`, `KeepOnTop` = 1 | Puddle Jumper's windows stay on top of others |
| `SGC Labs\Puddle Jumper`, `StartedSharing` | 1 once that person has started sharing, 2 if they have only stopped it |
| `SGC Labs\Puddle Jumper`, `VersionSeen` | the last version that person opened: how the app knows it was updated |

The setup window turns opening at sign-in on unless the person unticks it, and so does their first **Start sharing** unless they have turned it off. A quiet install does not.

## What setup makes for sharing

Once the install has succeeded, Windows Installer runs the app's helper as the system. The helper makes these and leaves sharing stopped, also after a restart and after a quiet install:

| What | Detail |
|---|---|
| Service | `SgcSnowflake`, shown as "SGC Labs Snowflake proxy". It starts with Windows, delayed, and Windows restarts it if it fails. While sharing is stopped it connects to nothing outside the PC |
| Account | `NT AUTHORITY\LocalService`, with its own service SID and one privilege, `SeChangeNotifyPrivilege` |
| Program | `C:\ProgramData\SGC Labs\Snowflake\sgc-snowflake.exe`, whose SHA-256 must be the one this version was built with |
| Who can start and stop sharing | everyone signed in at the PC, standard accounts included. The service itself can be stopped by administrators and the one account below, and changed or deleted only by administrators |
| Who sees all the numbers, and the settings | administrators, and one account: the one that had them before an update, or the one that approved a first install while signed in. After a first install as the system, or with the password of an account that is not signed in, there is none, until an administrator presses **Settings** and approves |
| Firewall rule | `SgcLabs-SgcSnowflake-HomeNetwork`, which only blocks: see [The local network](#the-local-network) |
| Speed limit | held by the sharing program itself. A Windows QoS policy from an earlier version, `SgcLabs-SgcSnowflake`, is removed once the program holds the limit |
| Event log source | `SgcSnowflake`, in the Application log. A failed start, or a stop or pause that could not be kept, goes there even with **Keep logs** off |

If the helper cannot do this, the install still succeeds, and an administrator's first **Start sharing** does it. The same goes where a policy turns Windows Installer's rollback off, since Windows then skips this step.

There is no supported unattended way to start sharing. Nothing is shared until a person presses **Start sharing**.

## Administrator rights

The app runs as the signed-in person. For each change it starts a helper, `PuddleJumper.Elevated.exe`, and Windows asks for permission unless UAC is set not to ask. The helper does one of two jobs and ends: put sharing in place or right, or change its settings. Windows Installer also starts it, as the system, to get sharing ready, update it or remove it. Starting and stopping needs no permission.

- It takes only a job and its settings from the app, never a file name or a command line, over a pipe closed to the network.
- It refuses to run from a folder that others can change.
- A standard account can start and stop sharing, and nothing more. If something must be put right first, the app says an administrator has to start it.
- It accepts only local, Microsoft and Active Directory accounts. Microsoft Entra work or school accounts are refused, and so is every change while Windows' Administrator protection is on.

**A known gap:** another program running as the same person can start the helper itself, with .NET options that load that program's own code once the person approves the prompt. While nothing is signed, that gives it nothing it could not get by asking for a prompt of its own ([issue 13](https://github.com/sgc-labs/PuddleJumper/issues/13)). More known gaps are listed in the shared library's [page about the helper](https://github.com/sgc-labs/sgc-shared/blob/main/docs/elevated-helper.md#gaps-that-remain).

## Network

**In:** one TCP port, on `127.0.0.1` only, for a status page with counts and no addresses. It answers only a request with a key that is made new each time the sharing program starts. The port is from 10000 to 40000 and is written in `snowflake.conf`. Sharing also uses UDP ports that Windows picks. No port forwarding is needed.

**Out:**

| Host | Port | Why |
|---|---|---|
| `snowflake-broker.torproject.net` | TCP 443 | asks for people to help, about every 5 seconds. It sends the kind of network and a rounded number of people connected |
| `snowflake-broker.torproject.net` | TCP 8443 | checks the kind of network at start and once a day. It sends the PC's network addresses, private ones included |
| the Tor Project's probe server | UDP, any | the test connection of that check |
| `snowflake.torproject.net`, and names that end with it | TCP 443, or the port the Tor Project's server names | carries people's traffic, with TLS, and tells the server each person's address |
| `stun.l.google.com` | UDP 19302 | finds the PC's public address |
| `stun.voip.blackberry.com` | UDP 3478 | the same |
| the people being helped | UDP, any | the connection to each person (WebRTC) |
| `github.com` | TCP 443 | the app checks `https://github.com/sgc-labs/PuddleJumper/releases.atom` for new versions, 5 minutes to 6 hours after each start and then about once a day, and when a person asks in About. When there is one, it also reads the release's `SHA256SUMS.txt`, and **Update** starts the download here |
| `api.github.com` | TCP 443 | when a newer version is out: the size and hash of its setup program |
| `release-assets.githubusercontent.com` | TCP 443 | that list of hashes, and the new version's setup program once **Update** is pressed |

- **Proxies:** sharing does not read Windows' proxy settings. It follows `HTTPS_PROXY` and `NO_PROXY` from the service's environment for TCP. UDP never goes through a proxy. The app's own check for new versions, and its download, use the person's Windows proxy settings. Not tested.
- **IPv6 only:** GitHub has no IPv6 addresses (December 2026), so on a network without NAT64 or a proxy the app cannot check for or download a new version.
- **TLS inspection:** Windows checks the certificates and nothing is pinned, so an inspecting proxy that Windows trusts is accepted. Not tested.
- **VPNs:** the Tor Project asks volunteers not to share while connected to a VPN. Puddle Jumper says so in short under Learn more, but does not check for one.

Setup needs no network.

## The people who connect

They can see the PC's public address. They cannot choose where their traffic goes: the sharing program sends it only to a TLS server whose name ends in `snowflake.torproject.net`, and refuses a private address. It opens no files and runs no commands for them. The PC's private addresses are taken out of what is sent to them.

The person at the PC sees counts of connections and data, not who is connected or what passes through.

### The local network

To set up a connection, the Snowflake library sends small UDP checks to the addresses the other side offers, and those can be private ones. So setup adds a Windows Firewall rule. It stops the sharing program from sending to the PC's own subnets and to private, link-local, shared, multicast and broadcast addresses, IPv4 and IPv6. The exact list is in `SnowflakeProxy.HomeNetworkAddresses`.

The rule does not cover:

- a PC where Windows Firewall is off, or where policy ignores rules made on the PC. The window says when it is off for every network the PC is on
- a PC where another firewall has taken over and Windows Firewall's own setting still says on
- another rule set to override block rules, or another program's own filters
- the PC itself (`127.0.0.1`, `::1` and its own addresses)
- public IPv6 addresses of devices on another subnet, or on the same one if Windows was not told the subnet
- a device that the router forwards a port to, reached through the public address
- any other address your network or VPN uses
- any program but `sgc-snowflake.exe`. The sharing program starts no other, but someone who had taken it over might

A separate network segment is the cautious place for such a PC.

## What is kept

| File | Holds |
|---|---|
| `C:\ProgramData\SGC Labs\Snowflake\snowflake.conf` | the settings |
| `...\sgc-setup.txt`, `sgc-snowflake.exe`, `geoip`, `geoip6` | which app set it up, the program and the country lists |
| `...\data\state.json`, `totals-since.json`, `past-months.json`, `past-days.json` | totals of connections and data, with up to 24 past months and the last 30 days, by date, and the two dates of the last large jump of the date, as when the PC was off for days |
| `...\data\state.json.bad` | a totals file that was damaged, kept aside. The next one replaces it |
| `HKLM\SYSTEM\CurrentControlSet\Services\SgcSnowflake\Parameters`, value `Summary` | the day's and the month's connections and data, and whether the Tor Project's servers answered, written once an hour for every account to read |
| the same key, value `Waiting` | there only while sharing waits after a settings reset or lost totals: which of the two, for every account to read |
| `...\data\status.key` | the status page's key |
| `...\data\stopped` | there while sharing is stopped: it keeps sharing off after a restart. The sharing program makes it itself when a data limit is set and the totals were lost. After a settings reset, sharing cannot start until the settings are saved |
| `...\data\snowflake.log`, `snowflake.log.1` | starts, stops, connections and errors, 1 MB each at most. Addresses are replaced with `[scrubbed]` |
| `...\data\crash.log`, `crash.log.1` | crashes, about 1.3 MB at most together. The newest can hold addresses until the sharing program next starts |
| `C:\Program Files\PuddleJumper\current\support\support.log` | what the helper did, 32 KB at most, with no names, paths or addresses. Every account can read it |
| `%LOCALAPPDATA%\SGC Labs\Puddle Jumper\windows.json` | where that person left the app's main window; what an older version noted of its other windows stays |
| `%LOCALAPPDATA%\SGC Labs\Puddle Jumper\Updates` | a new version's setup file, until soon after the update |
| `%TEMP%\Puddle_Jumper_*.log` | setup's own logs, with the account name and the PC's name in them, in the Temp folder of the person who ran it |

- Administrators, the service and the one account that sees the numbers can read the files in `ProgramData`. Every account can see whether it is sharing, and the two registry values above. The crash logs are for administrators and the service only. Only administrators, and the service in `data`, can change any of them.
- On a PC set up by 0.9.0 or earlier, every signed-in user can read these files until Puddle Jumper is updated.
- There is no list of the people helped. Their addresses, and the counts by country, are only in memory, apart from the crash log above.
- **Keep logs** in Settings turns the logs off. The event log stays on. The logs are limited by size, not age, and nothing is sent anywhere.
- Whether any of this is personal data for your company is for your own privacy team to decide.

## Installing and removing without questions

```
PuddleJumperSetup-0.9.4.exe /quiet
"C:\ProgramData\Package Cache\{bundle code}\PuddleJumperSetup-0.9.4.exe" /uninstall /quiet
```

The second line is the `QuietUninstallString` in the list of apps.

| Switch | Does |
|---|---|
| `/quiet` | no window and no question |
| `/passive` | shows progress. It stays open on a failure or when a restart is needed, so use `/quiet` for unattended installs |
| `/log <file>` | writes setup's log to that file |
| `/repair` | puts the installed version back as it should be |
| `/uninstall` | removes Puddle Jumper |
| `/layout [folder]` | copies the setup program into a folder |

A switch it does not know is ignored.

| Exit code | Means |
|---|---|
| 0 | done |
| 3010 | done, and Windows needs a restart to finish |
| 3017 | failed, and a restart is needed |
| 350 | an earlier change still needs a restart; nothing changed |
| 1602 | cancelled, or permission was refused |
| 1638 | a newer version is installed; nothing changed |
| 1150, or `0x8007047E` | this Windows is too old or lacks updates; nothing changed |
| 1654 | .NET Framework 4.8 is missing; nothing changed |
| 1260 | Windows refused to ask for permission; nothing changed |
| 1621 | the setup window could not start |
| 1603 | the install or the removal failed, and nothing more is known |
| any other | a Windows error number, or an HRESULT |

- **An open app is closed first**, in every session, and ended if it does not answer. An update stops sharing for a moment and leaves it on or stopped as it was. Setup cannot end a sharing program that does not stop: Windows Installer does not give it the right. It waits up to two minutes for Windows to end it. If it still runs, the old program stays, sharing can stay stopped, and the exit code says neither. **Update sharing** or **Start sharing** in the app ends and replaces it, once an administrator agrees. If sharing was removed, an update sets it up again and leaves it stopped. A repair does not touch it. The app is not started again after a quiet run.
- **Setup never restarts the PC.** It ends with 3010 when Windows needs a restart to finish.
- **Removing** also stops and removes sharing, but only sharing that Puddle Jumper set up. If Windows cannot stop or remove it, the removal fails and Puddle Jumper stays: restart Windows, then remove it again. Shutting down is not enough, as it can keep the sharing program. Sharing stays switched off if its program did not close. In rare cases Windows says that the program stopped while it still runs: the removal then goes on, but `C:\ProgramData\SGC Labs\Snowflake`, the firewall rule, the event source, the start at sign-in and the person's settings can stay. A removal can take two minutes when the program does not answer, and three or more when another change to sharing is still running.
- **If something else cannot be removed,** the removal still succeeds, and one thing that stays does not keep the rest. [PRIVACY.md](../PRIVACY.md#what-removing-it-leaves-behind) lists what can stay, and how to clear it. Beside that, `sgc-setup.txt` can stay in the sharing folder. If the helper could not do its work, `current\support` in the program folder can stay too, and so can the registry values of accounts that are signed in. Setup's log names the sharing folder and `Snowflake.kept`, and nothing names the rest. Sharing from 0.9.0 or older that was never updated can stay without a failure.
- **A quiet or passive removal run as the system or as administrator leaves** each person's `windows.json`, and a setup file if an update was cut short. Any removal leaves the registry values of accounts that are not signed in, and setup's own logs.
- **Tested** in virtual machines on Windows 10 22H2 and Windows 11, as the system account: install, repair, update and removal. Not tested: Intune, Configuration Manager, Group Policy and winget.

## Updates

Nothing updates by itself. The app says when a newer version is out, and **Update** downloads its setup, checks it against the size and hash GitHub gives, and starts it, which needs an administrator. **Check for new versions**, or the registry value above, turns the automatic check off.

To update, run the newer setup program. It replaces the sharing program too, and keeps settings and totals. If it could not, the update still succeeds, and the old program stays until an administrator presses **Update sharing** in the app, or **Start sharing** while it is stopped.

## Limits

| Setting | At first |
|---|---|
| People at once, 1 to 200 or no limit | 10 |
| Data each month, and spreading it across the month | no limit |
| Speed | no limit |
| Pause on battery | on |
| Pause on a connection Windows calls metered (from Windows 10 version 2004) | on, or off on a PC updated from 0.9.0 or 0.8.0 |
| Keep logs | on |

Each change needs an administrator. The speed limit covers the data passed on for people, sent and received, over IPv4 and IPv6. It is a guide: many very small messages can go past it. You cannot set or lock these from outside the PC.

## How to block it

- **Network:** block `*.torproject.net`. That covers the broker and every Snowflake server, including names such as `01-snowflake.torproject.net`, which `*.snowflake.torproject.net` misses. Connections already open last until they end.
- **Programs:** `PuddleJumper.App.exe`, `PuddleJumper.Elevated.exe`, `sgc-snowflake.exe` (in two folders) and the setup program. With nothing signed, a rule by file hash holds for one version only.
- **Service:** stop and disable `SgcSnowflake`. Stopping is not enough, since anyone signed in can start sharing again. An administrator of the PC can turn it back on. `sc query SgcSnowflake` finds the PCs where sharing is set up, on or stopped.

**To allow it instead,** an allow list also needs `PuddleJumper.Elevated.Helper.exe`, and `PuddleJumper.Setup.exe`, which setup runs from a temporary folder. If it covers libraries, it needs every `.dll` in `current` and WiX's custom-action DLL (signed by FireGiant), or setup fails. AppLocker's default rules do not allow the sharing program's folder in `ProgramData`. None of these rules has been tested.

SmartScreen warns about the download ("Windows protected your PC"). Smart App Control has no exception for one program.

## Licences, hashes and support

- **Licence:** GPL-3.0-or-later, with no warranty: [LICENSE](../LICENSE). An [extra permission](../LICENSE-EXCEPTION.md) allows shipping it with Microsoft's .NET files. Other software is in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md). There is no SBOM file, and no export classification has been made.
- **Hashes:** each release has `SHA256SUMS.txt`, with the setup program and the programs inside it. The sharing program is built twice, and both builds must match `snowflake/SHA256SUMS`. Setup itself has not been shown to be reproducible.
- **Security problems:** in private, as [SECURITY.md](../SECURITY.md) says. The aim is an answer within a week.
- **Support:** public issues, with no promised time and no contract. Until 1.0.0 only the newest release is supported.
- **Accessibility:** automated tests check names, tab order and keys. High contrast and text at 225% were looked at. Versions 0.9.1 and 0.9.2 were tried with NVDA on Windows 11, Narrator only in a few places, and JAWS not at all. There is no VPAT.
