# Packaging Puddle Jumper (sgc-labs/sgc-shared#6, sgc-labs/Chappaai#179, #31, sgc-labs/Chappaai#187, sgc-labs/Chappaai#222, sgc-labs/Chappaai#143, sgc-labs/Chappaai#98)

Status: from 0.9.0 the installer is one setup program, built with WiX 7.0.1 around an MSI, with the family's setup window (#109). The publish, the install layout and the setup program are built and tested (`PublishLayoutTests`, `PjPackTests`, `tests\check.ps1 -Publish` and `-Pack`), and a real build is read back and checked file by file without installing it. **The setup program has not been installed anywhere yet**: the virtual machine runs that showed how the earlier Velopack MSI behaved (#31, sgc-labs/Chappaai#222, #25) are history, and the list to run again is under "Still to run in the virtual machines". Nothing is signed.

Written 2 Dec 2026, and rewritten for WiX on 9 Dec 2026 against the .NET 11 SDK and WiX 7.0.1. "Checked" below means I ran it or read it in the code or in the files the build made on this PC; "not checked" says what I could not.

## One command, and the order of a release

```
if (Test-Path dist\PuddleJumper\publish) { Remove-Item -Recurse -Force dist\PuddleJumper\publish }
dotnet publish src\PuddleJumper.App -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$PWD\dist\PuddleJumper\artifacts" -o dist\PuddleJumper\publish
dotnet run -c Release --project tools\PjPack -- pack
```

The first line empties the publish folder, the second publishes the layout below into it, and the third builds the setup program from it and checks the result without installing it (`tools\PjPack`; `--version`, `--publish`, `--out` and `--work` change what it reads and writes; the version is the one in `Directory.Build.props`). The release folder, `dist\PuddleJumper\releases`, then holds one file, **`PuddleJumperSetup-<version>.exe`, the only file of the installer that is published (the version in its name, #87)**.

Give `ArtifactsPath` a full path, as above: a relative one is resolved from each project's own folder, which leaves a `dist` folder with generated `.cs` files inside `src\Sgc.Core`, `src\PuddleJumper.Core` and the others, and the next build then fails on duplicate attributes. (Found when this page's earlier command, which was relative, was run.)

`tests\check.ps1 -Publish` runs the publish into `.publish-check\` and runs what it made; `-Pack` does the same publish and then the pack and the checks into `.pack-check\`, and deletes both.

`ReleasePublish=true` is the one switch. Without it nothing changes: a build, a test run and a debug session are as they were (checked: `WithoutReleasePublishABuildIsAsItWas`). With it:

| Setting | Why | Where |
|---|---|---|
| Self-contained, `win-x64`, one shared copy of .NET (#130) | .NET is in the install folder, loose files beside the two programs, and both use that copy (`SgcSharedRuntimeLayout`). The helper runs as administrator and must not load .NET from anywhere the person's environment names (sgc-labs/Chappaai#179): its runtime settings name the included .NET and no other, and `AdminOnly.CheckInstall` checks every file of the folder before it runs. The app needs no .NET installed first. Until #130 each program was one compressed file with its own copy. | `src\Release.Publish.props` |
| Nothing unpacked at start, no crash-dump program | Every file is in the install folder from the start, so nothing is ever unpacked into a per-user folder. `createdump.exe`, which the runtime starts only when `DOTNET_DbgEnableMiniDump` asks for a crash dump, is left out (`SgcLeaveOutCreateDump`). The helper takes WPF's copies of `WindowsBase.dll` and `System.CodeDom.dll`, the only two files the programs share that differ: `TheTwoFilesTheHelperTakesFromWpfAreSafeForIt`. | same, `src\PuddleJumper.Publish.targets` |
| Not trimmed | WPF cannot be trimmed. The helper could, but its real work (service, registry, folders) runs only with administrator rights, which the build and the routine tests do not have. A trimmed helper that failed on first use would be found by the person, so it stays untrimmed until a tested run on a real PC (`tests\Run-ElevatedTests.ps1`) can prove a trimmed one. Trimming would make the helper smaller (not measured). | same |
| Not ReadyToRun | It needs a compiler package (crossgen2) that is not part of the SDK, so it would be a download. The cost is a slower first start (not measured). | same |
| No symbols, English resources only | Nothing installed names the folder it was built in. | `Directory.Build.props`, same |
| The helper is built with the app and put in the same folder | One publish makes the whole layout. | `src\PuddleJumper.Publish.targets` |

Sizes (measured 9 Dec 2026 on .NET 11, #130): the folder holds 272 files, 266 beside the programs and 6 in `snowflake`, 189 MB in all (188,623,777 bytes), of which the `snowflake` folder (the proxy program and the country lists) is 41 MB. The single-file layout before it was 148 MB on disk, compressed; the shared one is larger installed but much smaller to download, because the MSI compresses one copy of .NET instead of two and the setup window carries none. The setup program is 61.1 MB, its MSI 60.1 MB (154 MB and 96 MB before; "The installer", below).

## The install layout

```
<install folder>\
  PuddleJumper.App.exe             the app; it and the helper share one copy of .NET, the .dll files beside them, each program with its own .deps.json and .runtimeconfig.json
  PuddleJumper.Elevated.exe        the elevated launcher (src\Sgc.Launcher, sgc-labs/Chappaai#183): the app starts it by this name from its own folder
  PuddleJumper.Elevated.Helper.exe   the elevated helper, on the same .NET; the launcher starts it with a clean environment
  snowflake\sgc-snowflake.exe   the one proxy program this version may install
  snowflake\THIRD-PARTY-NOTICES.txt, snowflake\LICENSE-snowflake.txt   the proxy's licences, which must go with it
  snowflake\geoip, snowflake\geoip6   Tor's country lists: they ship (sgc-labs/Chappaai#178), pinned by `assets\geoip\SHA256SUMS` (below)
  LICENSE, THIRD-PARTY-NOTICES.md, THIRD-PARTY-NOTICES-dotnet.txt
```

`THIRD-PARTY-NOTICES-dotnet.txt` is the runtime pack's own notices file, which `THIRD-PARTY-NOTICES.md` promises with each .exe. The GPL and the notices are copied by `PuddleJumper.App.csproj`; the layout test compares them byte for byte with the repository's.

### Where it can be installed, and why

The app builds the helper's path as `AppContext.BaseDirectory\PuddleJumper.Elevated.exe` (`MainWindow`, `SettingsWindow`; the folder of the .exe). Before starting it, `ElevatedLauncher` runs `AdminOnly.CheckInstall` on that path (`CheckChain`, the program and every folder above it, then `CheckTree`, everything in its folder), and the helper runs it on itself (`ElevatedEntry`), and the setup runs it on `snowflake\sgc-snowflake.exe` (`InstalledExeSource`) and on the lists. The rule, from `AdminOnly`:

- the file's owner is Administrators, SYSTEM or TrustedInstaller, and no other account may write to it, append, delete it, change its permissions or take it over;
- every folder above it, up to the drive root, is owned by one of those and lets no one else delete or rename what is inside it, change its permissions or take it over (others may add items: the root of `C:` lets every user add folders);
- no link anywhere on the path, no file with more than one name (hard link), a local drive.

So the install folder must be one only administrators can change. **Program Files is: checked** by running `AdminOnly.CheckChain` on `C:\Program Files\dotnet\dotnet.exe`, `7-Zip\7z.exe` and `Docker\Docker\Docker Desktop.exe` on this PC (all passed) and on a folder in Program Files (passed). `C:\Program Files\Git\cmd\git.exe` and `notepad.exe` were refused because each is a hard link: a layout must hold no file with two names (the publish makes none, and the layout test checks no link; it cannot see hard links, so check that when the installer is tested).

A per-user install (`%LocalAppData%`), an unzipped copy, Downloads, and a build folder are all folders the person can change: the app and the helper both refuse there, and the person is offered the installed copy or the download page (sgc-labs/Chappaai#186, `RefusalFixes`). (checked: `ABuildFolderOrAFolderInAUsersProfileIsNotSomewhereTheHelperWillRun` runs the check on the published folder, which is under the profile, and it is refused). That keeps a dev build and a zip extract from ever running a helper as administrator.

## What stops a publish

Each is a plain message with a code; none is skipped quietly. Every one is tested by running the real publish (`PublishLayoutTests`).

| Code | When |
|---|---|
| PJ0001 | `snowflake\sgc-snowflake.exe` is missing. Build it with `snowflake\build.ps1`. `-p:PjRequireSnowflake=false` publishes without it (PJ0002 says so; that layout must never be released). |
| PJ0003, PJ0004 | `snowflake\SHA256SUMS` does not name the program or its notices. |
| PJ0005 | The program is not the one in `SHA256SUMS` (the hash is in the message). `SnowflakeOperations.PinnedExeSha256` is the same hash; `TheSumsFilePinsTheProgramSetupWillInstall` keeps the two equal. |
| PJ0006, PJ0007, PJ0008 | The proxy's licence files are missing, or its notices are not the approved ones. |
| PJ0009, PJ0010, PJ0011 | Country lists: only one of two; a pair with no entry in `assets\geoip\SHA256SUMS`; a pair that is not the one named. |
| PJ0012 | The app and the helper both ship a file of the same name that differs. |
| PJ0013 | The runtime pack's notices file was not found. |

Nothing is downloaded by the publish. It needs the runtime pack for `win-x64` in the NuGet cache (it restores it like any package; a machine with no network needs it in the NuGet cache, as this PC has it).

## Country lists (sgc-labs/sgc-shared#6)

**They ship** (decided 2 Dec 2026, done in sgc-labs/Chappaai#178; an earlier version of this page said none were shipped, which is no longer true). The pair is in `assets\geoip` (`geoip`, `geoip6`, `SHA256SUMS`, `NOTICE.txt`), taken once from a verified Tor Expert Bundle, and `assets\geoip\SHA256SUMS` is embedded in the shared library and is the pin the code reads (`GeoIpManifest.Bundled`, `SnowflakeOperations.BundledGeoIpPin`). The publish copies the pair into the install as `snowflake\geoip` and `snowflake\geoip6` (and the pair's notice as `snowflake\geoip-NOTICE.txt`) only when its hashes match `SHA256SUMS` (tested with stand-in files), and the CC BY-SA 4.0 entry is in `THIRD-PARTY-NOTICES.md`. `TheCountryListsAreInTheRepositoryExactlyWhenTheCodePinsThem` fails if the pin and the files ever disagree in either direction, so a pair is never shipped unused or pinned and missing. The record of where the pair came from, how it was verified and how it is refreshed is `docs\geoip-lists.md`. The issue comments from the virtual machine run do not say whether the lists were looked for in the installed folder; that is not claimed here.

## The installer (a WiX setup program, per machine; #109)

From 0.9.0 a release is one file, `PuddleJumperSetup-<version>.exe`, built with the WiX Toolset 7.0.1 (`WixToolset.Sdk`, MS-RL; its builder's licence, the OSMF EULA, was accepted by the owner on 9 Dec 2026 and costs nothing below US$10,000 a year of revenue). It replaces the Velopack MSI of the 0.8.0 beta and the test builds, which `docs\decisions.md` explains. Nothing of Velopack is left: no library in the app, no `vpk` tool, no `Update.exe` or launcher in the install.

### What it is made of

| Part | Source | What it is |
|---|---|---|
| The MSI, `PuddleJumper-<version>.msi` | `installer\Package.wxs`, `installer\PuddleJumper.Package.wixproj` | Our published files in `Program Files\PuddleJumper\current`, one Start menu entry, Puddle Jumper's one custom action (the removal of sharing) and WiX's three that close an open copy of the app (#139), run from WiX's DLL in its `Binary` table, which is not installed. No pages of its own. |
| The setup window, `PuddleJumper.Setup.exe` | `src\PuddleJumper.Setup`, on sgc-shared's `Sgc.Setup` (#42) | The family's setup window with Puddle Jumper's name, mark and words (`docs\design\puddle-jumper-design.md`, 11.10). Built for .NET Framework 4.8, which Windows 10 (1903 and later) and Windows 11 have built in, so it carries no .NET (#130, sgc-labs/sgc-shared#60): the window, the two shared libraries and WiX's `WixToolset.BootstrapperApplicationApi.dll` and `mbanative.dll` (`THIRD-PARTY-NOTICES.md`, "WiX Toolset"), 841 KB in all. Its `.config` is the family's (`Sgc.SetupProgram.props`): it names .NET Framework 4 and no version, so where 4.8 is missing the setup's own check decides, not .NET's message (`docs\decisions.md`, 9 Dec 2026; seen on 13 Dec 2026 in a Windows 10 1607 virtual machine with .NET Framework 4.6.2: exit code 1654 and nothing changed, #154). The build and PjPack refuse a `.config` that names a version. |
| The setup program, `PuddleJumperSetup-<version>.exe` | `installer\Bundle.wxs`, `installer\PuddleJumper.Bundle.wixproj` | WiX's engine, Burn, with the setup window and the MSI inside it. The one download. |

The two upgrade codes are new (decided 9 Dec 2026, `docs\decisions.md`): the setup program's `{52886EC8-B836-4757-A111-2FD85949E850}` and the MSI's `{DA699A74-CEF3-4AB4-BF24-C922A3A6926F}`. The beta's Velopack code, `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`, is neither, but the MSI has an Upgrade row for it that matches every version (from 0.0.0, no upper limit), so installing 0.9.0 removes the beta in the same install and keeps sharing and its settings, and the setup window shows the run as an update (decided 10 Dec 2026, #138).

Size, from the pack of 9 Dec 2026 (#130): the MSI 60.1 MB, the setup window 841 KB, the setup program 61.1 MB (the beta's MSI was 104 MB). The first pack of the same day was 154 MB, because the setup window carried its own copy of .NET and the app and the helper one each; #130 took the setup window to .NET Framework 4.8 and gave the app and the helper one shared copy.

### The app at start

`Program.cs` is the project's `StartupObject`, in place of the entry WPF writes from `App.xaml`. Its first statement is `UnelevatedStart.Resolve`: a program started with administrator rights (an installer or a prompt that was run elevated) starts itself again as the person and ends (#73, below); then `new App()`, `InitializeComponent()`, `Run()`, as the generated entry did. The setup window runs as the person (Burn asks for administrator rights for its engine only), so its "Open Puddle Jumper" starts the app as the person. A setup program that was itself started elevated hands that start to Explorer (sgc-shared's `ShellOpen`), so the app still starts as the person; if Explorer does not take it within 10 seconds, nothing is opened, never an elevated start (by the code, tested with fakes; the run in a virtual machine is on #117). The restart below is for a copy started elevated some other way, from an elevated prompt for example.

- **It starts again as the person.** When the process token's elevation type is 2 (a split-token administrator running elevated), the app starts `Environment.ProcessPath` again with the same arguments and one more, `--restarted-unelevated`, and ends. It asks the desktop's own Explorer to start it (`DesktopShellStarter`: the shell's windows give the desktop's view, whose application is the shell's own `Shell.Application`, and its `ShellExecute` is run by Explorer), so the new copy has Explorer's token, the person's, not elevated.
- **When the restart cannot be done** (no Explorer desktop, the call fails or is refused, or no full path to the program) the app carries on and says once, in a notification at its tray icon (`UnelevatedStart.RestartFailedNote`): "Puddle Jumper is running with administrator rights. Close it from the tray menu, then open it from the Start menu."
- **When the restarted copy is still elevated** (it has `--restarted-unelevated`: Explorer itself is elevated) it carries on and says once, with no advice, since the Start menu would give it the same rights (`UnelevatedStart.StillElevatedNote`): "Puddle Jumper is running with administrator rights and could not start again without them."
- **With elevation type 1 and the token elevated** (UAC off, or the built-in Administrator) it carries on and says nothing. All the combinations are in `UnelevatedStartTests`.
- **Start when I sign in.** `startup.Refresh(exe, "PuddleJumper.App.exe")` registers `Environment.ProcessPath`, which in an install is `<install folder>\current\PuddleJumper.App.exe`, the same path in every version.

### Updates: absent, on purpose

The app has no update check and no update source, and makes no network connection to look for one. To update, a person runs the newer setup program: it replaces the older version in one step (below). Reasons: there is no feed to check yet (sgc-labs/Chappaai#143 has not published one), and an update to a per-machine install needs administrator rights, which an app that asks by itself at start would teach people to approve unasked.

### What the MSI does (read from its tables by `PjPack`; nothing here has been run in a VM yet)

`PjPack` reads the setup program back with WiX's own tool (`wix burn extract`), then the MSI's tables through Windows Installer's scripting object, opened read only, and turns each fact below into a check that fails the pack (`ReleaseInspector`, `PjReleaseInspectorTests`).

- **Per machine, in Program Files.** `ALLUSERS=1`; the files go to `[ProgramFiles64Folder]PuddleJumper\current`, which is `C:\Program Files\PuddleJumper\current` on a 64-bit PC, the folder the app, the helper and the sign-in entry already expect. No folder can be chosen. Every file is in `current\`; nothing is in the install folder above it.
- **The folders' permissions are Program Files'.** The MSI has no `LockPermissions` table, so what it creates inherits from `C:\Program Files`: administrators and SYSTEM may change it, others may only read.
- **One Start menu entry**, for everyone, running `current\PuddleJumper.App.exe` directly. No desktop icon, no service, no start-with-Windows entry, no environment change, no file association.
- **Its own entry is hidden from the Apps list** (`ARPSYSTEMCOMPONENT=1`, which Burn sets), so Windows' list shows one entry, the setup program's (Puddle Jumper, by SGC Labs), whose Uninstall runs the setup program Windows keeps for it in `ProgramData\Package Cache`.
- **A newer version replaces an older one** in one step (`MajorUpgrade`, the older product removed after `InstallInitialize`, inside the same transaction, so an update that fails puts the older one back). An older version over a newer one is refused: "A newer version of Puddle Jumper is already installed."
- **What it runs:** the removal of sharing and WiX's closing of an open copy of the app, both below, and nothing else. The setup program keeps no copy of the MSI once it is installed (`Cache="remove"`).

### Closing an open app (#139)

**Decision (#139, 10 Dec 2026, `docs\decisions.md`): every install, update, repair and removal closes `PuddleJumper.App.exe` before files are replaced or removed**, with WiX's `util:CloseApplication` (`WixToolset.Util.wixext` 7.0.1). `installer\Package.wxs` declares it, `PjAppCloseSourceTests` holds the source, and `PjPack` checks the built MSI carries exactly this (`AppClose`, `PjReleaseInspectorTests`):

| Table | Row |
|---|---|
| `Wix4CloseApplication` | one row: target `PuddleJumper.App.exe`, no condition, attributes 40 (`EndSessionMessage` 8 + `TerminateProcess` 32; no `CloseMessage`, `RebootPrompt`, elevated message or `PromptToContinue`), exit code 1, timeout 5000 ms |
| `CustomAction` | `Wix4CloseApplications_X64`, type 1, `Wix4UtilCA_X64`, `WixCloseApplications`; `Wix4CloseApplicationsDeferred_X64`, type 3073 (1 + 1024 deferred + 2048 as the system), `WixCloseApplicationsDeferred`; `Wix4CheckRebootRequired_X64`, type 65 (1 + 64 continue on failure), `WixCheckRebootRequired` |
| `Binary` | `Wix4UtilCA_X64`: WiX's DLL, signed by FireGiant, version 7.0.1, run by Windows Installer from a temporary file and not installed |
| `InstallExecuteSequence` | `Wix4CloseApplications_X64` with no condition, after `RemoveExistingProducts` and before `RemoveFiles` and `InstallFiles` (moved there by the `override` line in `Package.wxs`; WiX's own place, before `InstallFiles`, would come after `RemoveFiles`); `Wix4CloseApplicationsDeferred_X64` is never in it: the first writes it to the script |

- **The ask.** As the person installing, each top-level window of each copy on that person's desktop is sent `WM_QUERYENDSESSION`, then `WM_ENDSESSION`, with `ENDSESSION_CLOSEAPP`, each send allowed up to 5 seconds; then the copies asked are given up to 5 seconds to end. WPF ends the app at that message as at sign-out (`App.SessionEnding` is not cancelled). With no copy open there is no wait. A run as the system reaches no one's desktop, so when a copy is open it waits the full 5 seconds, as any run does for a copy only in another session.
- **The end.** When the install's script runs, the deferred action, as the system, ends any copy still running, in any session and under any account, with exit code 1. `TerminateProcess` does not wait for the copy to be gone.
- **By name.** Any process named `PuddleJumper.App.exe` is closed, wherever it runs from. This replaces, on purpose, the narrower promise of #25 that a removal ends only the installed copy, found by its full path (`docs\decisions.md`, 10 Dec 2026): the helper's `InstalledAppEnder` still runs at a complete removal, after this, and finds nothing left to end.
- **No restart is asked for by this step** (`RebootPrompt="no"`). A helper at work during an update is not closed by it and can still leave files for a restart.
- **A blocked DLL stops setup.** WiX marks both close actions to fail the install if they fail, so where a rule blocks WiX's DLL (AppLocker's DLL rules, App Control for Business), an install, update, repair and removal all fail.
- **Over the 0.8.0 beta**, which has no such step, Windows Installer moves the beta's files that are in use aside when it removes it, and its copy is then ended here; the files moved aside are to be deleted at the end with no restart (to be shown in a virtual machine).
- **After a quiet or passive run** nothing starts the app again; it starts at the next sign-in, or from the Start menu. The setup window's last page offers "Open Puddle Jumper".
- **Shown in virtual machines** (#139, `docs\audit\reports\pj139-vm`): over an older setup build with the app open, on Windows 11 by the setup window and on Windows 10 quietly. The lifecycle records of 11 Dec 2026 (20261211-160709 and 20261211-162227) ran a repair, a removal and an update over the beta with the app open, and a cancelled update: each job with the app open ended with exit code 0 and no restart, though the records fail overall. Not yet run: a second signed-in person's copy open. The test does not open a second signed-in person's copy (the VMs have one test account), only a copy as the system in session 0 (sgc-labs/sgc-shared#71).

### An upgrade and the sharing program (sgc-labs/Chappaai#233)

**Decision (sgc-labs/Chappaai#233, 4 Dec 2026): an upgrade of the app never updates the sharing program already set up. The person does, with one button.** The MSI puts the new `sgc-snowflake.exe` in `current\snowflake\`; the program that is sharing, in `ProgramData\SGC Labs\Snowflake`, stays the one it was, and sharing keeps its process and settings. The new version's Settings then shows **Update Snowflake** when the two differ, asks first, and Windows asks for permission.

Why the installer does not do it, although it already has the rights to:

- **Nobody would have been asked.** Windows' approval of the installer is for installing the app. An update of sharing stops it, so the people being helped at that moment pause until they are moved to another volunteer (#125). A quiet install (`/quiet`, winget, a management tool) asks nobody anything.
- **The system cannot say who it is for.** The operation acts for the account that set sharing up, and refuses any other, the system included.
- **It cannot be undone with the install.** A deferred action has no rollback here. An upgrade that Windows Installer rolls back afterwards would leave the older app beside the newer program.
- **It cannot say what went wrong.** In the middle of an install there is no window to say so in, and it would hold the install up while the service stops, starts and is paused again.

Also decided against: the app starting the update by itself the first time the new version runs. Windows' permission question would appear with nobody having pressed anything, which is the question people should learn to refuse.

**What it costs.** Until the button is pressed the old program keeps sharing, so a fix in it reaches a person only then. A release with such a fix must say so in its notes and name the button (`docs\release-puddle-jumper.md`, step 3, says how to tell).

**The rule it sets for every later release.** Until the button is pressed, the new app drives the old program: it writes the settings file the old program reads and reads the old program's status page. The program refuses a settings file with a key it does not know (`config.go`, "unknown key"). So a release that adds a setting must keep Save working against the previous program, or say in its notes that the button comes first.

**What holds it.** `PjUpgradeSharingTests`: an MSI that starts the helper for an upgrade fails `PjPack`'s inspection ("only PjRemoveSharingOnUninstall may"), whatever its condition, place or type; and nothing names the operation but its own files and the two windows whose buttons ask first.

### Uninstall and the proxy (sgc-labs/Chappaai#222)

**Decision (sgc-labs/Chappaai#222): removing Puddle Jumper removes sharing too**, from Windows' list of apps, from the app's own button and from a quiet removal, and only a proxy whose marker proves Puddle Jumper set it up (sgc-labs/Chappaai#229). An upgrade, a repair and an install leave sharing as it is.

`installer\Package.wxs` declares Puddle Jumper's own custom action, and `PjPack` checks the MSI carries exactly it, with only WiX's three that close an open copy of the app beside it ("Closing an open app", above; `UninstallRemoval`, `PjUninstallRemovalTests`, including `TheWixSourceDeclaresItSo`):

| Table | Row |
|---|---|
| `CustomAction` | `PjRemoveSharingOnUninstall`, type 3154, source the `File` key of `PuddleJumper.Elevated.exe`, target `--remove-for-uninstall` |
| `InstallExecuteSequence` | `PjRemoveSharingOnUninstall`, condition `REMOVE="ALL" AND NOT UPGRADINGPRODUCTCODE`, before `RemoveFiles` |

- **Type 3154 = 18 + 64 + 1024 + 2048.** 18: run an executable that is a file installed with the product (so the path is wherever the installer put the helper, never a path in the table). 64: continue whatever it returns, so it can never fail or roll back the removal. 1024: deferred, in the install script. 2048: no impersonation, so it runs as the Windows Installer service's account (LocalSystem), not as the person. From Microsoft's Custom Action Types documentation; WiX writes it from `Execute="deferred" Impersonate="no" Return="ignore"`.
- **The place.** After `InstallInitialize` and before `RemoveFiles` (and `InstallFiles`), so the helper's file exists when it runs. `PjPack` reads the sequence's own numbers rather than expecting one.
- **The condition.** `REMOVE="ALL"` is a complete removal; `UPGRADINGPRODUCTCODE` is set only while an older product is removed because a newer one replaces it (Microsoft's property documentation). So an upgrade, a repair and a reinstall leave sharing as it is.
- **Fail closed.** `PjPack` fails a release whose MSI lacks the action, has it altered, or has any other action that runs the helper.
- **Order: build, read back, then sign.** A signature covers the file, so it comes last.

**What the helper does** (`ElevatedEntry`, `ElevatedUninstallJob`; the security review is in `docs\elevated-helper.md`, "Removal by the installer"): refuses (exit 2, nothing changed, no log) unless it is the installed copy with administrator rights, as LocalSystem or as a real account on this PC; then ends any open copy of the installed app (`InstalledAppEnder`), runs the real `SnowflakeRemove`, the operation the "Remove sharing but keep the app" button runs, and takes the person's "Start when I sign in" value from every account that is signed in (sgc-labs/Chappaai#310).

**What goes, and what does not.** Removed: the service `SgcSnowflake`, its event log source, the speed limit if one was made, the home network rule (#107), `ProgramData\SGC Labs\Snowflake`, and `ProgramData\SGC Labs` when that is then empty; the helper's `current\support` folder (what was in it when the removal began goes by the MSI's `SupportCleanup`, #100; the lock the removal's own helper makes is deleted by that helper once it has let go, #135, `docs\elevated-helper.md`, "Removal by the installer"); then `current` and `Program Files\PuddleJumper` themselves, each by its own `RemoveFolder` row in `SupportCleanup` and only when it is empty, because the app's files go while `support` is still in `current` and Windows Installer then leaves `current` (seen in the VM's removal log, #135; `PjUninstallRemovalTests` checks that every folder the package names from the install folder down has its row, deepest first; `current` holds one more, `snowflake`, which comes only with the app's own files and goes with its last file, as the same VM removals showed). Not touched: anything that is not this proxy (a marker for another proxy, a folder others can change, a link, a service running another program all make the removal refuse).

**"Remove Puddle Jumper" (sgc-labs/Chappaai#193).** Settings has a second button beside "Remove sharing but keep the app", shown only in the installed copy (`Program Files\PuddleJumper\current`). `src\PuddleJumper.App\AppUninstall.cs`:

1. The window asks first, in its own window, with the buttons "Remove Puddle Jumper" and "Keep it". No means nothing changes.
2. On a yes it runs the same removal through the elevated helper as "Remove sharing but keep the app". If that does not finish, the app is left alone.
3. Then it starts the setup program Windows keeps for the Apps list, with `/uninstall /passive /norestart`, with the person's own rights: the setup window shows its progress with nothing to answer, and WiX's engine asks Windows' permission itself, for its own elevated part only, when the removal begins. It is never started with `runas` (#133): the setup window is a .NET Framework program, and one started as an administrator would take the variables the person's account sets in `HKCU\Environment` (a profiler among them). An administrator who starts the setup with "Run as administrator" themselves still runs its window elevated; that is their own choice. Whether Windows' list of installed apps starts the setup elevated is not yet seen (#117). The setup program is a separate program, so it carries on after Puddle Jumper ends.
4. **The setup program is found by the setup's upgrade code, not by a name.** `SetupRegistrations` reads the uninstall entries in `HKLM` (both views) whose `BundleUpgradeCode` is the setup program's, and takes the `BundleCachePath` of exactly one, which must be a `.exe` directly in its own folder under `ProgramData\Package Cache` and must exist (`AppUninstall.IsCachedSetup`). A test ties the app's copy of the code to `installer\Bundle.wxs`.
5. **The fallback**: none, more than one, a path that is not as above, or an error, and nothing is guessed at. The question then says the list of installed apps opens, the app opens `ms-settings:appsfeatures`, and tells the person to find Puddle Jumper and press Uninstall.
6. If the person says no to Windows' permission question, the setup window stays open on "Puddle Jumper was not removed" and "Sharing may be off. Open Puddle Jumper." (a passive run closes by itself only when it finished or failed; sgc-labs/sgc-shared#66). A stopped or failed removal never says that nothing was changed: sharing is gone by then, and the removal's own sharing step has no rollback. The one exception is a removal Windows refuses the permission outright (error 1260, as on a standard account where this PC refuses every request for an administrator's permission; #151): no package ran, and the app's own removal could not have either, as its helper asks the same permission, so that page says "Nothing on this PC was changed." It is reached from the list of installed apps, never from the app. An install, update or repair refused the same way has its own such page and does not ask for a restart (#155). If the setup cannot be started at all, the app says sharing is gone but Puddle Jumper is not, and offers a button that opens the list of installed apps.

### Still to run in the virtual machines (#109, #117)

Test builds of the setup program have been installed in the virtual machines (#139, and the lifecycle records of 11 Dec 2026, which fail overall), never the one to publish. Before release, in the Windows 11 and Windows 10 VMs, on the exact setup program to publish, recorded as the lifecycle record #117 asks for:

- Install by the window and quietly (`/quiet /norestart`, as the system); the Start menu entry, the Apps entry (name, version, publisher, size) and `icacls` on the install folder and each folder above it.
- An upgrade between two builds of the setup program, with sharing set up and the app open: sharing keeps its process, settings and totals, and the removal action is skipped.
- The open app (#139), each with a verbose MSI log: an update by the window and by `/quiet /norestart`, a repair, and a removal, each with the app open on the desktop of the person installing, and once with a second copy open in another person's session. In each: the old process is gone, the exit code is 0 and not 3010, the log has no files-in-use or scheduled-restart lines, and after an update the new version is the one installed and starts.
- Cancel in the middle of an update with the app open: what the window says, and whether the app can be opened again (sgc-labs/sgc-shared#72).
- An older setup program over a newer one: refused.
- Removal from Settings > Apps, from "Remove Puddle Jumper" in the app, and quietly (`/uninstall /quiet`): nothing of Puddle Jumper's left, sharing and the sign-in value included; `BundleCachePath` is where `AppUninstall` expects it.
- A standard account, and an administrator with UAC: who is asked what.
- Over the 0.8.0 beta, by the window and quietly: the beta is replaced, sharing and its settings stay, Windows' list of apps shows one Puddle Jumper, and a removal afterwards leaves nothing (#138). Shown on Windows 10 22H2 on 10 Dec 2026 with a build of the same sources; to repeat on the setup program to publish, with the beta open: the MSI now closes it (#139), and the run is to show the beta's copy ended with no restart asked. Also with 0.9.0 open (closed first, by the window and as the system with `/quiet`), and a quiet repair with the app open (no restart, exit code 0).
- Windows 10 without its updates: the refusal, and with them: the app starts.
- Windows 10 LTSC 1809 without the .NET Framework 4.8 update (`Release` 461814), the setup's own 4.8 check (`docs/decisions.md`, 9 Dec 2026): by double-click, Windows' own message (No as the default) and its Yes opening Microsoft's 4.8 page; `/quiet /norestart` signed in, and as SYSTEM, no window and an end by itself; each with its exit code (1654 expected), the Burn log line, nothing installed and the time to exit; `/uninstall /quiet` of an installed copy goes on without the window; then the same PC after the 4.8 update installs. Run on 13 Dec 2026 on Windows 10 1607 with .NET Framework 4.6.2 in place of 1809 (#154): Windows' message with No as the default, Yes opening Microsoft's 4.8 page, 1654 with no window from `/quiet` and `/passive`, signed in and as SYSTEM, nothing changed, and, for a copy installed with the check made to pass, removal by `/uninstall` and `/uninstall /quiet /norestart` ending with 0, with no window and nothing left; `docs/for-it-departments.md` says so. The install after the 4.8 update is still to run.
- winget's silent install and removal.

### What the virtual machine run showed (the 0.8.0 beta's Velopack MSI; #31, sgc-labs/Chappaai#222, #25, sgc-labs/Chappaai#227, sgc-labs/Chappaai#228)

History: these runs were of the Velopack MSI before #109, kept because the helper and release pages cite them. For what has been run with the setup program, see "Still to run in the virtual machines", above.


Windows 11 Enterprise evaluation 26H2, offline, unsigned, a checkpoint before each run, the real Windows Installer and the real sharing program. These are the results the issues' comments record:

- **0.9.0, first run (#31).** Worked: silent and by-hand install; 20 files only administrators can change; the Start menu and Apps entries; first run; set up offline in 7 seconds; pause; settings; reports; an upgrade to a test 0.9.1 (silent, and by hand with the app open) with the sharing service keeping its process; a downgrade refused; uninstall and reinstall; a restart (sharing started by itself after about two minutes); a copy in Downloads refused; a standard account refused politely. It found sgc-labs/Chappaai#224, sgc-labs/Chappaai#225, #25, sgc-labs/Chappaai#227 and sgc-labs/Chappaai#228, and that the installer has stock art (#26).
- **After #226's first fixes.** `/passive` is used by the app's own button and shows no third question; no log and no `Update.exe` copy in the account after install, use and removal; no `packages` folder (the notices no longer call the library, above).
- **Installers packed from 1ed9306 and later (sgc-labs/Chappaai#222).**
  - Uninstall from Settings > Apps with the app open: Windows Installer asks "are you sure", then offers to close the app; after OK everything goes, sharing, the event source and the speed limit included (removal success 0).
  - Silent `/x /qn` by the system with the app open: all gone in 4 seconds, exit 0; the open app kept running without its files, which is what the "app left open" step above fixes. That fix was seen on 6 Dec 2026: `msiexec /x {ProductCode} /qn` by the system with the app open, exit 0 in 3.1 s, the app ended and nothing of Puddle Jumper's left (#9).
  - Upgrades 0.9.1 (unpatched) to 0.9.2 and 0.9.2 to 0.9.3, and a repair: sharing kept its process and settings; the removal action was skipped ("condition is false").
  - Cancel after the sharing step, from Settings > Apps: the app stays installed, sharing is gone, and Set up works again. That is what this page already said would happen (a deferred action has no rollback). The app's own "Remove Puddle Jumper" button starts Windows Installer with `/passive`, where Windows Installer hides Cancel, so that route cannot end half done.
  - "Remove Puddle Jumper" in the app: two questions only (the app's own and Windows' permission), nothing left. Since #133 the setup's permission question comes from its engine, not from a `runas` start; to be seen again, with a "no" to it (#117).
- **The approval prompt (sgc-labs/sgc-shared#5).** For an unsigned helper Windows' prompt shows the file name `PuddleJumper.Elevated.exe` and "Publisher: Unknown", not the product description the file's properties carry. A better name comes with signing (sgc-labs/Chappaai#98).
- **Memory (sgc-labs/Chappaai#227).** After the country lists became sorted arrays, the app's idle working set in the VM was 32 MB, against 226 MB before (private memory 64 MB, against 222 MB). These are idle numbers only, not a measure of the app while sharing is serving people and not a promise.

### The pack command

```
dotnet run -c Release --project tools\PjPack -- pack [--version x.y.z] [--publish <folder>] [--out <folder>] [--work <folder>]
```

`PjPack pack` checks the publish folder and the repository's files. The publish folder must be exactly what a release publish makes (`PackPlan.RuntimeLayoutProblems`): both programs' files and .NET's own host and core beside them; runtime settings that name that .NET and none on the PC, no other folder to look for libraries in (`additionalProbingPaths`), with startup hooks off; every file the dependency lists name; nothing else (a file left from an earlier publish is refused, so publish into an emptied folder); and no `createdump.exe`. Then it gives .NET's command line three commands (`PackPlan.Steps`, `PjPackPlanTests` checks each argument), each with `-c Release --nologo --disable-build-servers`:

1. `dotnet build installer\PuddleJumper.Package.wixproj -p:PjVersion=<version> -p:PjPublish=<publish folder>`: the MSI.
2. `dotnet publish src\PuddleJumper.Setup\PuddleJumper.Setup.csproj -f net48 -p:ReleasePublish=true`: the setup window, its .NET Framework 4.8 build (#130).
3. `dotnet build installer\PuddleJumper.Bundle.wixproj -p:PjVersion -p:PjMsi -p:PjSetup`: the setup program around both.

Everything is made in the work folder (`dist\PuddleJumper\pack-work` unless `--work` says otherwise; it is emptied first, so a folder given there must be empty, not there yet, or one `PjPack` made); only the setup program is copied to the release folder, which must be empty to start with. Then `PjPack` reads it back (`wix burn extract`, never installing it) and fails the pack on any of: a file in the release folder other than the setup program; the setup program's registration, upgrade codes, Apps entry or package not as above; the setup window not the one built, or with a symbol file; the MSI not per machine, not installing to Program Files, with a folder whose id is public (all capitals, so `msiexec`'s command line could move it: the removal runs the helper in the install folder as the system, #134), not putting every file in `current\`, missing a layout file, holding a symbol file or anything of Velopack's, with a table it must not have, with a start-with-Windows entry, with any Start menu entry but the one, without its upgrade rows, without the one row that replaces every version of the 0.8.0 beta, carrying the beta's upgrade code as its own, in a setup program that would not count the beta as a product it replaces, or with any custom action but the removal. `PjPack inspect --out <folder>` runs the same checks on a setup program already made.

What the owner sees from a real run is the list of steps, the setup program's SHA-256 and the MSI's, where it installs, and "The release is as the design needs."

Determinism (sgc-labs/Chappaai#146): not checked whether two packs of the same publish give the same bytes. WiX makes a new product code at each build, so the MSI is not expected to be reproducible; the SHA-256 that counts is the one of the setup program built for the release and published.

## Signing (sgc-labs/Chappaai#98)

What must be signed, and what the layout means for it:

- `PuddleJumper.App.exe` and `PuddleJumper.Elevated.exe` (the launcher; its file properties are put in after its hash is checked, so it is signed after the publish) are ours, and with `PuddleJumper.Elevated.Helper.exe` they are **the three files that are not signed until #13 is decided**; #13 blocks sgc-labs/Chappaai#98. The reason is the same for each: a program running as the person can ask Windows to run a signed file of ours as administrator, and Windows' prompt then shows our verified publisher name while that program decides what runs. For the helper: it can start that file itself, with variables that make .NET load a library of its choosing before any code of ours runs. For the launcher: it starts whatever file is named `<name>.Helper.exe` beside itself and checks neither the folder nor the file, so a program of the person's can copy the signed launcher into a folder of its own, put its own program there under the helper's name and ask for the administrator prompt (shown unelevated: the launcher built as `d565b83d` ran `whoami.exe`, renamed as the helper, from a folder of the person's). For the app: the same asks apply to a signed `PuddleJumper.App.exe`, which is a .NET program as the helper is (shown unelevated on the earlier single-file build: `DOTNET_GCPath` and `COREHOST_TRACEFILE` made it write a trace file and stop the runtime before any app code, exit code 0x80008089). Nothing of this was tried elevated. What would close it for the launcher is a later decision (#13): refuse unless its folder and every folder above it can be changed only by administrators, or put the helper's SHA-256 into the launcher at publish and check it on a handle held without write sharing; for the app, accept and document it, or put a native program in front (`docs\elevated-helper.md`, "Gaps that remain"). (Windows' approval prompt, seen in the VM for the unsigned helper before the launcher was added, shows the file name `PuddleJumper.Elevated.exe` and "Publisher: Unknown", not the product description in the file's properties; a signature gives it a publisher name, and a better name comes with signing, sgc-labs/Chappaai#98). Since #130 the app and the helper are each a small .exe with our own code beside them in five .dll files (`PuddleJumper.App.dll`, `PuddleJumper.Core.dll`, `PuddleJumper.Elevated.dll`, `Sgc.Core.dll`, `Sgc.Shell.dll`), which are ours to sign too, after publish; the launcher is a small native program, signed once. Not checked: what Smart App Control does with signed programs beside the unsigned files below (I have no certificate), and what Smart App Control does with a signed launcher in front of an unsigned helper (#13): do this in #98's spike, and run the signed launcher, and the helper alone, once each with a made-up `DOTNET_ROOT` as `check.ps1 -Publish` does. Both must exit 2, which is the helper's own refusal; 3 from the launcher means it did not start the helper, so nothing was checked.
- The other .exe and .dll files beside the programs (the runtime, WPF and the libraries) are not ours to sign, with three exceptions. Checked with `Get-AuthenticodeSignature` on the shared-layout publish of 9 Dec 2026 (#130): of 259 such files, our eight are unsigned, as they must be before signing; 248 are validly signed by Microsoft (.NET, .NET DAC, Microsoft Corporation and the Windows Software Compatibility Publisher); and three are not signed at all: `H.NotifyIcon.dll`, `H.NotifyIcon.Wpf.dll` and `H.GeneratedIcons.System.Drawing.dll`, the tray icon library (MIT, `THIRD-PARTY-NOTICES.md`), which used to be inside the one-file app. The Store's every-PE-file rule (sgc-labs/Chappaai#143) needs every one signed, so those three are signed with ours when signing comes (#13).
- **The setup program, its window and the MSI.** WiX's engine inside the setup program is not signed by the WiX project; it is signed as part of ours, in WiX's documented order: `wix burn detach` takes the engine out, the engine is signed, `wix burn reattach` puts it back, and the whole setup program is signed last (WiX's "Signing bundles"; not yet tried). The setup window (and the family's two libraries beside it, `Sgc.Setup.dll` and `Sgc.Shell.dll`) and the MSI are signed before the setup program is built, since the build copies them in. The setup window carries no file of Microsoft's: it runs on the .NET Framework 4.8 Windows has (#130). WiX's two files beside it are WiX's. Whether SignPath signs a WiX setup program is still to ask (#110).
- **The proxy program.** `SnowflakeOperations.PinnedExeSha256` is the SHA-256 of the unsigned file `snowflake\build.ps1` makes, and setup refuses any other bytes. Signing `sgc-snowflake.exe` changes its bytes (and, being timestamped, differs per signing), so a signed copy cannot meet the pin, and the pin cannot be known before the signature exists. Not signing it is what sgc-labs/Chappaai#98 says ("tor.exe is never signed with this certificate"; the same reasoning), but then Smart App Control, which sgc-labs/Chappaai#98 calls out as blocking unsigned programs it does not know, may stop the Windows service from starting the proxy on PCs where it is on. Not checked: whether it does (it needs a PC with the feature on and a fresh build). This is the owner's decision below.

## What the owner still must do to publish

In order; what only the owner can do is marked. The programmer's part (this page's installer, tests and tool) is done.

1. **Owner, on a real PC or a throwaway VM:** `tests\Run-ElevatedTests.ps1` (the administrator-only tests, including the lifecycle test with a pinned pair). This is part of the release gate sgc-labs/Chappaai#89.
2. (The country-lists pair is decided and shipped, sgc-labs/sgc-shared#6 and sgc-labs/Chappaai#178; nothing to do here beyond the refresh in `docs\geoip-lists.md` when the pair is old.)
3. **Owner:** decide whether `sgc-snowflake.exe` is signed (below). The installer's text already says what removing does, and the VM run found it true.
4. Build the proxy program from the pinned source: `powershell -File snowflake\build.ps1 -Check` (it builds twice and fails unless both match `SHA256SUMS`).
5. Publish and pack (the commands at the top) on GitHub's runner, not on this PC (sgc-labs/Chappaai#98: builds here are never the signed ones). That needs a workflow, which is not written (a release workflow is the owner's to approve: it signs and publishes).
6. Sign (sgc-labs/Chappaai#98), only after #13 is decided: none of the app, the launcher and the helper is signed before that. Then sign what #13 decides, in the order above. Check that the signed launcher and the helper alone each exit 2 under a made-up `DOTNET_ROOT` (3 is the launcher not starting the helper) and that the signed app stays up with `--tray`.
7. **Every release, in the Windows 11 and Windows 10 VMs, on the exact setup program to publish:** the list in "Still to run in the virtual machines", above, recorded as the lifecycle record in `docs\audit\reports\` (#117). Then, once signing exists, the signed build installed as an administrator and as a standard user with an administrator's credentials; a quiet removal with the app open in another session, to see the helper end it (#25); a removal while sharing is really serving people; and the first upgrade from a published release.
8. Check every sentence in the app, the README and the listings against the code (sgc-labs/Chappaai#89, `docs/review-checklist.md`), and the notices against what the build contains (`THIRD-PARTY-NOTICES.md` says what is checked "before each release").
9. `SHA256SUMS.txt` after the last signature, made with `tools\Get-ReleaseSums.ps1` (the setup program, then each of the five programs in it taken out of the setup program itself, step 13 of the release page; it runs Microsoft Defender's check, `tools\Test-Defender.ps1`, on all of them first, and writes nothing if that does not pass, #3); the signed tag with the prefix sgc-labs/Chappaai#80 decides; the attestation; the GitHub Release with the setup program and nothing else of the installer (not the MSI on its own). Assets are never replaced: a fix is a new version (sgc-labs/Chappaai#143).
10. Then winget (`InstallerType: burn`, `Scope: machine`; no "leaves nothing behind"), AlternativeTo and the rest in the order sgc-labs/Chappaai#143 sets, and a Defender full scan of the installed app before winget sees it.

## Decisions for the owner

1. **Uninstall and the proxy** (sgc-labs/Chappaai#187, sgc-labs/Chappaai#222): the MSI removes the proxy at a complete removal and not at an upgrade or a repair (above). Nothing for the owner to decide; to be seen again in the VM with the setup program.
2. **Sign `sgc-snowflake.exe` or not** (above). Recommendation: do not sign it, keep the pin as it is, and test Smart App Control on a real PC before the first release; if the service is blocked, the answer is a different design (the helper checks the signature and the program's unsigned hash, or the proxy is signed and the pin becomes a hash of the signed file made after signing in a later commit), not a weaker check.
3. **Updates.** None in 0.9.0; people run the newer setup program. `PRIVACY.md` says so.

(Decided and done: WiX 7.0.1 and the family's setup window in place of Velopack, 8 Dec 2026; one download, the setup program; new upgrade codes, 9 Dec 2026.)

## Not done

- **The setup program has not been installed yet, and is not signed** (#109, #117, sgc-labs/Chappaai#98). The earlier Velopack MSI was run in a VM and once on this PC (5 Dec 2026: installed, sharing set up and helping people from 15:17, removed from Settings > Apps at 15:50, sharing gone with it and the bridge still running). The runs to make with the setup program are under "Still to run in the virtual machines".
- Nothing is signed (sgc-labs/Chappaai#98).
- The helper's file properties (sgc-labs/sgc-shared#5): `Sgc.Elevated.props` gives every helper `AssemblyTitle` "<product> setup helper", a one-sentence description and the product of the app it belongs to ("Puddle Jumper" for `PuddleJumper.Elevated`, chosen by the project's name); `Directory.Build.props` gives every program Company "SGC Labs" and the one version. Tests: `HelpersFilePropertiesNameTheAppTheyBelongTo` (each helper against its app, nothing built) and `ThePublishedHelperSaysWhoItIsInItsFileProperties` (reads the published helper's version resource). **Seen in the VM (sgc-labs/sgc-shared#5):** for an unsigned helper Windows' approval prompt does not use them: it shows the file name `PuddleJumper.Elevated.exe` and "Publisher: Unknown". A signed helper's prompt was not seen (sgc-labs/Chappaai#98).
- A refusal for a folder the person can change (a copy run from Downloads, a zip or a build folder) says in plain words what is wrong and has a button (sgc-labs/Chappaai#186): "Open the installed copy" when `Program Files\PuddleJumper\current\PuddleJumper.App.exe` is there, passes the same folder check and is not the copy that was refused (this copy closes and that one opens), otherwise "Open the download page" (`RefusalFixes.DownloadPage`, the project's releases page; it is only useful once a release is published, sgc-labs/Chappaai#143). Tests: `RefusalFixesTests`, `ElevatedLauncherTests`. The installed copy path was not run on a real install (the VM run does not say it was tried); the button's hand-over (let go of the one-copy lock, start the other copy, end this one) is tested with a fake shell.
- The install check reads every file in the install folder (up to 20,000 entries and 32 folders deep; more is refused), as the person, each time a button is pressed. On a real install that is 272 files since the app and the helper share one .NET (#130), checked before the administrator prompt and again by the helper; it is to be timed on a real Program Files install in the test virtual machines (#117).
- The environment: at the prompt the app raises, nothing the person's variables say reaches the helper (sgc-labs/Chappaai#183, `docs\elevated-helper.md`, "The launcher", with the measurements). They still reach a helper that another program of the person's starts directly, at a prompt of its own ("Gaps that remain" there). Unsigned, that gives such a program nothing new; signed, it would, so none of the app, the launcher and the helper is signed until #13 is decided (above, "Signing").
- No release workflow on GitHub: this PC's pack is a check, not a release.
- The two release pages (`docs\release-puddle-jumper.md`, `docs\release-notes-puddle-jumper-0.9.0.md`) were rewritten for the setup program on 9 Dec 2026 (#109); the claim "no update check" is still true and is tested. Their `[to check]` markers were resolved on 11 Dec 2026 against the virtual-machine runs (#135, #138, #139) and the code; what is still unseen is stated in the sentences themselves, and the lifecycle record on the published installer (#117) is a release-gate item.
