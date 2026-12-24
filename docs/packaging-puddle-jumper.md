# Packaging Puddle Jumper

A release is one file: a setup program built with WiX 7.0.1 around an MSI, with the family's setup window. It is not signed.

The setup programs published as 0.9.0 (14 Dec 2026), 0.9.1 (22 Dec 2026) and 0.9.2 (24 Dec 2026) were installed, repaired, upgraded and removed in the Windows 10 22H2 and Windows 11 test machines, and passed. From 0.9.2 the installer also gets sharing ready (#278), and that was tried there with the published setup program too.

## Build it

```
if (Test-Path dist\PuddleJumper\publish) { Remove-Item -Recurse -Force dist\PuddleJumper\publish }
dotnet publish src\PuddleJumper.App -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$PWD\dist\PuddleJumper\artifacts" -o dist\PuddleJumper\publish
dotnet run -c Release --project tools\PjPack -- pack
```

`dist\PuddleJumper\releases` then holds `PuddleJumperSetup-<version>.exe`, the only file of the installer that is published. The version is the one in `Directory.Build.props`.

- Give `ArtifactsPath` a full path. A relative one leaves generated `.cs` files inside `src`, and the next build fails.
- Publish into an emptied folder: `PjPack` refuses a file left from an earlier one.
- The publish needs the `win-x64` runtime pack in the NuGet cache, and otherwise downloads nothing.
- `tests\check.ps1 -Publish` runs the publish and what it made. `-Pack` also packs and checks. Both clean up.

`ReleasePublish=true` is the one switch. Without it a build is as it always was. With it (`src\Release.Publish.props`, `src\PuddleJumper.Publish.targets`):

- **One copy of .NET,** in the install folder, shared by the app and the helper (#130). The helper runs as administrator, so it must not load .NET from anywhere the person's account names. Its settings name the copy beside it and no other.
- **Nothing is unpacked at start,** and `createdump.exe` is left out.
- **Not trimmed.** WPF cannot be. The helper could, but a trimmed one that failed would be found by the person, until a run with administrator rights (`tests\Run-ElevatedTests.ps1`) proves it.
- **Not ReadyToRun.** It needs a compiler that is not in the SDK. The first start is a little slower.

On 9 Dec 2026 the install was 272 files and 189 MB, and the setup program 61.1 MB.

## The install layout

```
Program Files\PuddleJumper\current\
  PuddleJumper.App.exe               the app
  PuddleJumper.Elevated.exe          the elevated launcher, a small native program
  PuddleJumper.Elevated.Helper.exe   the elevated helper: the launcher starts it with a clean environment
  *.dll                              .NET and the libraries, one copy for both
  snowflake\sgc-snowflake.exe        the one sharing program this version may install
  snowflake\geoip, geoip6            Tor's country lists, with their notice
  snowflake\...                      the sharing program's licences
  LICENSE, LICENSE-EXCEPTION.md, THIRD-PARTY-NOTICES.md, THIRD-PARTY-NOTICES-dotnet.txt
```

The country lists are pinned by `assets\geoip\SHA256SUMS`: see [`geoip-lists.md`](geoip-lists.md).

### Where it can be installed

Only in a folder that administrators alone can change. The app checks this before it starts the helper, and the helper checks it again (`AdminOnly.CheckInstall`):

- every file is owned by Administrators, SYSTEM or TrustedInstaller, and nobody else may change it;
- nobody else may delete, rename or take over a folder above it;
- there is no link on the path, no file with a second name, and the drive is local.

Program Files passes. A per-user install, an unzipped copy, Downloads and a build folder do not, so a copy there never runs a helper as administrator. The person is offered the installed copy or the download page (`RefusalFixes`).

## What stops a publish

Each has a plain message, and `PublishLayoutTests` tries each on the real publish.

| Code | When |
|---|---|
| PJ0001 | `sgc-snowflake.exe` is missing. Build it with `snowflake\build.ps1`. `-p:PjRequireSnowflake=false` publishes without it, and PJ0002 says so: never release that |
| PJ0003, PJ0004 | `snowflake\SHA256SUMS` does not name the program or its notices |
| PJ0005 | the program is not the one in `SHA256SUMS`, which is also the one in the code (`PinnedExeSha256`) |
| PJ0006, PJ0007, PJ0008 | its licence files are missing, or its notices are not the approved ones |
| PJ0009, PJ0010, PJ0011 | one country list of two, a pair with no pin, or a pair that is not the pinned one |
| PJ0012 | the app and the helper ship different files with the same name |
| PJ0013 | .NET's own notices file was not found |
| PJ0014 | a country-list folder given by hand holds no lists, or lists have no `NOTICE.txt` beside them |
| PJ0015 | a country-list folder given by hand holds another pair, or another notice, than `assets\geoip` |
| PJ0016 | what the app publishes could not be told from the helper's files |

**Microsoft Defender scans what is packed** (#276). `PjPack` runs the release's own check, `tools\Test-Defender.ps1`, on the publish folder, then on the setup program it built, then on everything taken out of that. Only a clean scan lets the pack go on (`DefenderScan`, `PjPackDefenderTests`).

- A detection stops it, with the threat, the file and the version of Defender's security intelligence.
- So does a scan that could not be made: Defender off, passive or not set as on a home PC, definitions that did not update, or no answer in 15 minutes. A PC without Defender, or without the internet, cannot pack.
- The script holds every file open during the scan, so none can be changed or taken away. A file Defender cannot open, or an empty folder, stops the pack, since Defender would call it clean.
- The SHA-256 of the published files and the setup program is taken before their scans. One that changed by the end stops the pack.
- It adds no exclusion, changes no Defender setting and restores nothing from quarantine. It does update the security intelligence.

A clean scan is Defender's word on that day, on this PC. `tools\Get-ReleaseSums.ps1` scans the finished files again before a release.

**A trial is never a release (#310).** `PjPack trial` builds and inspects as `pack` does and scans nothing. It is for a test on a PC without Microsoft Defender, such as GitHub's Windows machine. It makes `PuddleJumperSetup-<version>-trial.exe` in `dist\PuddleJumper\trial`, whose copyright line, shown in the file's properties, begins "Trial build, not for release". By the name, or by that line in a file that was renamed, `PjPack inspect`, `tools\Get-ReleaseSums.ps1`, the release gate and the installer test of a release refuse it (`PjPackTrialTests`; the last two in sgc-shared).

**The installer is tested on GitHub's Windows machine (#310)** when the installer, the setup window, the elevated helper or the sharing program changes on `main` or in a pull request, and by hand before a release (`.github\workflows\installer.yml`). It installs silently, repairs with the app's program deleted first, removes, installs the last published release, updates it and removes it. After each step `tools\Test-InstallerOnRunner.ps1` takes what is on the PC with the shared library's guest script and judges it by the rules of the installer test of a release. `docs\audit\installer-on-runner.json` says what installing leaves of sharing. Nothing is shared from there: the sharing program is blocked from every address before the first step, and the run stops if that is not confirmed. It does not take the place of the test machines (`docs\installer-lifecycle.md` in the library) and writes no lifecycle record. It cannot show Windows' permission prompt, Windows 10 or 11, the setup window, a standard account or real sharing.

## The parts of the installer

| Part | Source | What it is |
|---|---|---|
| The MSI | `installer\Package.wxs` | the files, one Start menu entry, a desktop shortcut when asked for, and the custom actions below. No pages of its own |
| The setup window | `src\PuddleJumper.Setup`, on sgc-shared's `Sgc.Setup` | built for the .NET Framework 4.8 that Windows has, so it carries no .NET |
| The setup program | `installer\Bundle.wxs` | WiX's engine, Burn, with both inside. The one download |

WiX's licence for builders (the OSMF EULA) was accepted on 9 Dec 2026. It costs nothing below US$10,000 a year of revenue.

**Upgrade codes.** The setup program's is `{52886EC8-B836-4757-A111-2FD85949E850}` and the MSI's is `{DA699A74-CEF3-4AB4-BF24-C922A3A6926F}`. The 0.8.0 beta had its own, `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`. The MSI has a row for it, so installing over the beta replaces it and keeps sharing and its settings.

**.NET Framework.** The window's `.config` names .NET Framework 4 and no version. So where 4.8 is missing, the setup's own check decides and not .NET's message (`docs\decisions.md`, 9 Dec 2026).

### What the MSI does

`PjPack` reads the finished setup program back with WiX's own tool, without installing it, and fails the pack when any of this is not so (`ReleaseInspector`):

- It installs for everyone, in Program Files, and no folder can be chosen or moved from the command line.
- It sets no permissions of its own, so the folder has those of Program Files.
- It makes one Start menu entry. A desktop shortcut comes only when a first install asked for one, stays through updates and goes with the app.
- It makes no service, no start-with-Windows entry, no environment change and no file association. The helper makes the service, and the app makes the sign-in entry in the person's own registry.
- Windows' list of apps shows one entry, the setup program's.
- A newer version replaces an older one in one step, and an update that fails puts the older one back. An older version over a newer one is refused.
- It runs the helper twice at most, as below, and WiX's three actions that close an open app. A third action that runs the helper fails the pack.

The MSI has a new product code at each build, so it is not reproducible. The SHA-256 that counts is that of the setup program that is published.

### Closing an open app

Every install, update, repair and removal closes `PuddleJumper.App.exe` before files change (#139), with WiX's `util:CloseApplication`:

- The app is asked first, as at sign-out, and has 5 seconds. Then any copy still running is ended, in any session and under any account, and setup waits up to 10 seconds for it to be gone (#321).
- It goes by name, so a copy running from another folder is closed too.
- No restart is asked for. A helper at work during an update is not closed, and can still leave files for one.
- Where a rule blocks WiX's DLL (AppLocker's DLL rules, App Control for Business), setup fails. WiX marks both actions so.
- After a quiet run nothing starts the app again until the next sign-in.

### An upgrade and the sharing program

**Installing Puddle Jumper gets sharing ready, and an update replaces the sharing program in the same run** (#278, `docs\decisions.md`, 22 Dec 2026).

| Table | Row |
|---|---|
| `CustomAction` | `PjReadySharing`, type 3666, source the `File` key of `PuddleJumper.Elevated.exe`, target `--ready-for-install [UserSID]` |
| `InstallExecuteSequence` | `PjReadySharing`, condition `NOT Installed`, after `InstallFiles` and before `InstallFinalize` |

- **It is a commit action:** Windows Installer runs it only once everything else has succeeded, so a cancelled or failed install never leaves a service. Where a policy turns rollback off, Windows Installer runs no commit actions. Puddle Jumper is then installed without sharing.
- **`NOT Installed`** is a first install or an update, and not a repair or a removal.
- **`[UserSID]`** is the account running the install, which sees the numbers of sharing this install sets up. Sharing that is already there keeps the account it has. The helper checks it strictly.
- **Its result is ignored.** Where sharing could not be got ready, the **Start sharing** button puts it right behind one permission question.

What the helper then does (`SnowflakeInstall`):

- With no sharing on the PC, it sets it up and leaves it stopped.
- With Puddle Jumper's sharing there, it puts in this version's program when it differs. Sharing that is on stops for a moment, and the people connected move to another volunteer once. Settings and totals are kept. If the new program does not start, the old one is put back.
- Sharing that is not provably Puddle Jumper's is left as it is.

So an update also moves the people being helped in a quiet install that asks nobody. The setup window says so before it starts.

**The rule it sets for every later release.** An update can leave the old sharing program in use. Until a press of **Start sharing** replaces it, the new app writes the old program's settings file and reads its status page, and that program refuses a settings file with a key it does not know. So a release that adds a setting must keep Save working against the previous program.

### Uninstall and the proxy

**Removing Puddle Jumper removes sharing too,** from Windows' list of apps, from the app and quietly.

| Table | Row |
|---|---|
| `CustomAction` | `PjRemoveSharingOnUninstall`, type 3154, source the `File` key of `PuddleJumper.Elevated.exe`, target `--remove-for-uninstall` |
| `InstallExecuteSequence` | `PjRemoveSharingOnUninstall`, condition `REMOVE="ALL" AND NOT UPGRADINGPRODUCTCODE`, before `StopServices` |
| `ServiceControl` | `SgcSnowflake`, event 160 (stop and delete, at an uninstall), wait 1, with `PuddleJumper.App.exe`'s component |
| `InstallExecuteSequence` | `StopServices` and `DeleteServices`, the condition above and that the service is ours (`ServiceRemoval.Condition`) |
| `AppSearch` | `PJSHARINGAPP` and `PJSHARINGPROGRAM`: `SgcApp` and `ImagePath` in the service's own key |

- Both steps run as the system, and only at a complete removal: not at an update, a repair or a reinstall.
- **The helper goes first** and takes everything. The removal carries on whatever it returns. It has no rollback: a removal cancelled after it leaves the app without sharing. The service goes first, and when it cannot, nothing else is touched. After it, one thing that stays keeps nothing else. What each person chose goes last, and stays when the helper could not see the service gone: the app then most likely stays too.
- **Windows Installer then stops and deletes the service** if it is still there, with no file of ours. If it cannot, the removal fails and the app stays.
- When the helper could not run, the sharing folder and the network rules are left behind. Nothing uses them, and the next install takes them over.

**What goes:** the service, its event log source, an earlier version's speed limit in Windows, the home network rule, `ProgramData\SGC Labs\Snowflake`, and `ProgramData\SGC Labs` when it is then empty. Also the sign-in entry and the app's other values, for every account that is signed in, unless the helper could not remove the service. Then `Program Files\PuddleJumper`.

**What stays:** sharing that is not proven to be Puddle Jumper's. The helper goes by the folder's `sgc-setup.txt`, which must say `app=PuddleJumper`. A folder others can change, a link, or a service that runs another program makes it leave all as it is. Windows Installer goes by the service's own key, so it can remove the service where the helper left the folder. [`for-it-departments.md`](for-it-departments.md) says what a quiet removal leaves of a person's own.

**Remove Puddle Jumper…** in Settings is shown only in the installed copy (`AppUninstall.cs`):

1. The app asks its own question.
2. It starts the setup program Windows keeps, with `/uninstall /passive /norestart /startedbyapp` and the person's own rights, and ends. WiX's engine asks Windows' permission for its own part. The setup window is never started as administrator, since it would then take variables that the person's account sets.
3. It finds that program by the upgrade code, in `ProgramData\Package Cache`, and only when there is exactly one. Otherwise it opens Windows' list of apps.
4. After a "no" to Windows, the setup window says that nothing was changed, because nothing ran. Where the removal was stopped later, it says so, and that sharing may be off.

## The app at start

`UnelevatedStart.Resolve` is the first statement of `Program.cs`. The app never needs administrator rights, so a copy that was started with them asks Explorer to start it again without, and ends.

- When that cannot be done it carries on, and says once in a notification that it has administrator rights.
- With User Account Control off there is no other way to run, so it says nothing.
- About's links and Windows' list of apps are opened through Explorer too, so a browser never gets those rights.
- The setup window opens the app the same way.

The app starts an update only when a person presses **Update**. An update needs administrator rights, and an app that asks by itself would teach people to say yes. The setup program is also what the release gate tests.

## Signing

Nothing is signed yet. When it is:

- **The app, the launcher and the helper are not signed until #13 is decided.** A program running as the person can ask Windows to run a signed file of ours as administrator, and the prompt would show our name while that program decides what runs. The app and the helper are .NET programs, which load what the person's variables name before any code of ours runs. The launcher is a native program, and now refuses a folder that others can change (sgc-labs/sgc-shared#141). For the app, the choice is to accept and document it, or to put a native program in front. See "Gaps that remain" in `lib\sgc-shared\docs\elevated-helper.md`.
- **Our own libraries** are signed too: `PuddleJumper.App.dll`, `PuddleJumper.Core.dll`, `PuddleJumper.Elevated.dll`, `Sgc.Core.dll` and `Sgc.Shell.dll`.
- **The tray icon library** is not signed by its makers, so we sign its three files: `H.NotifyIcon.dll`, `H.NotifyIcon.Wpf.dll` and `H.GeneratedIcons.System.Drawing.dll`. Everything else beside the programs is signed by Microsoft (checked on 9 Dec 2026).
- **The setup window** (with `Sgc.Setup.dll` and `Sgc.Shell.dll`) and the MSI are signed before the setup program is built around them.
- **The setup program** is signed last. WiX's engine is taken out (`wix burn detach`), signed and put back (`wix burn reattach`) first. This has not been tried. Whether SignPath signs a WiX setup program is still to ask (#110).
- **`sgc-snowflake.exe` is best left unsigned.** Setup accepts only the bytes that `PinnedExeSha256` names, and a signature changes them.

Not checked: whether Smart App Control stops the unsigned `sgc-snowflake.exe`, or a signed launcher in front of an unsigned helper. If it stops the service, the answer is another design and not a weaker check. Either the helper checks the signature and the unsigned hash, or the pin becomes the hash of the signed file.

Until then, Windows' permission question shows the file name `PuddleJumper.Elevated.exe` and "Publisher: Unknown". It does not use the description in the file's properties.

## Steps to publish

The [release guide](release-puddle-jumper.md) has the whole job. This is the installer's part, in order.

1. Run `tests\Run-ElevatedTests.ps1` in a throwaway virtual machine or on a spare PC.
2. Refresh the country lists when they are old ([`geoip-lists.md`](geoip-lists.md)).
3. Build the sharing program from its pinned source: `powershell -File snowflake\build.ps1 -Check`. It builds twice and fails unless both match `SHA256SUMS`.
4. Check every sentence in the app, the README and the listings against the code, and the notices against what a trial build contains.
5. Once the release audit has passed and the version is changed, publish and pack, on the PC that runs the virtual machines: the file published must be the file tested. A signed release would be built on GitHub instead, by a workflow that is not written.
6. Sign, once #13 is decided, in the order above. Then start the signed launcher, and the helper alone, with a made-up `DOTNET_ROOT`. Both must exit with 2, the helper's own refusal. A 3 means the launcher did not start the helper, so nothing was checked.
7. Run the list below in the test machines, on the exact setup program to publish.
8. Make `SHA256SUMS.txt` with `tools\Get-ReleaseSums.ps1`, after the last signature. It runs Microsoft Defender's check first.
9. Attest, then tag and publish, with the setup program and nothing else of the installer. A file that is out is never replaced: a fix is a new version.
10. Then winget (`InstallerType: burn`, `Scope: machine`), after a full Defender scan of the installed app.

## Still to run in the virtual machines

Before each release, on Windows 10 and Windows 11, recorded as the lifecycle record.

**Install**
- By the window, and with `/quiet /norestart` as the system. Look at the Start menu entry, the entry in Windows' list of apps, and `icacls` on the install folder and each folder above it.
- As an administrator, and as a standard account: who is asked what.
- An older setup program over a newer one: refused.
- Windows 10 without its updates: refused. With them: the app starts.
- Without .NET Framework 4.8: Windows' own message, with No as the default, and Yes opening Microsoft's page. Quietly: exit code 1654 and nothing changed. Seen on Windows 10 1607 on 13 Dec 2026. The install after the 4.8 update is still to run.
- winget's silent install and removal.

**Getting sharing ready (#278)**
- After a first install by the window, and one quietly as the system: the service, its rules, the folder, the home network rule and the event log source are there. Sharing is stopped, and still is after a restart. Nothing connects to the internet before someone presses **Start sharing**.
- Who is named to see the numbers after each, and after a standard account typed an administrator's password.
- When the helper cannot do it, and with rollback turned off by policy: the install succeeds, and the **Start sharing** button puts it right.
- Start and stop from a second account and a standard one, with no permission question.

**Update and repair**
- From 0.9.1, and between two builds, with the app open, once with sharing on and once stopped: the sharing program is the new one, sharing is as it was, settings and totals are kept.
- The same with sharing that another app set up: left as it is.
- Over the 0.8.0 beta, with it open: replaced, sharing kept, one entry in Windows' list, no restart asked.
- A repair, by the window and quietly: sharing is not touched.
- Cancel in the middle: what the window says, and whether the app opens again.
- With a second copy open in another person's session. In every run the old process is gone, the exit code is 0 and not 3010, and the MSI's log has no files-in-use or restart lines.

**Remove**
- From Windows' list of apps, from Settings in the app, and quietly. Nothing of Puddle Jumper's is left but `windows.json` after a quiet removal.
- A "no" to Windows' permission question.
- While sharing is really helping people.

## What the virtual machine run showed

From before the setup program: the 0.8.0 beta's MSI on Windows 11, offline (#31, #25). Installing, making sharing ready, settings and saving a record worked. An upgrade and a repair kept sharing and skipped the removal step. A removal, from Windows' list of apps and quietly as the system, left nothing. A copy in Downloads was refused.

## Not done

- Nothing is signed.
- There is no release workflow on GitHub.
- The button **Open the installed copy**, offered to a copy run from Downloads, was tested with a stand-in and not on a real install.
- The time the folder check takes on a real install has not been measured.
