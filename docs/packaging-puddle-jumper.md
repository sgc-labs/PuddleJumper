# Packaging Puddle Jumper (#177, #179, #182, #187, #222, #143, #98)

Status: the publish, the install layout and the installer are built and tested (`PublishLayoutTests`, `PjInstallerTests`, `tests\check.ps1 -Publish` and `-Pack`). The installer is a per-machine MSI made by Velopack's `vpk`; it was packed and its contents read on this PC, and **it has not been run** (not on this PC, not in a sandbox or VM): every statement about what it does once installed comes from reading its tables and the code, and says so. Nothing is signed.

Written 2 Dec 2026 against .NET SDK 10.0.404, runtime pack 10.0.15, Velopack and `vpk` 1.2.161 (the owner approved exactly that version, MIT). "Checked" below means I ran it or read it in the code or in the files vpk made on this PC; "not checked" says what I could not.

## One command, and the order of a release

```
dotnet tool restore
dotnet publish src\PuddleJumper.App -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$PWD\dist\PuddleJumper\artifacts" -o dist\PuddleJumper\publish
dotnet run -c Release --project tools\PjPack -- pack
```

The first line restores `vpk` 1.2.161 from `.config\dotnet-tools.json` (nuget.org, or this PC's NuGet cache). The second publishes the layout below. The third packs it and checks the result without installing it (`tools\PjPack`; `--version`, `--publish` and `--out` change what it reads and writes; the version is the one in `Directory.Build.props`). The release files are then in `dist\PuddleJumper\releases`; **only `PuddleJumper-win.msi` is published** (`PjPack` deletes Setup.exe and never makes Portable.zip; why is below).

Give `ArtifactsPath` a full path, as above: a relative one is resolved from each project's own folder, which leaves a `dist` folder with generated `.cs` files inside `src\Sgc.Core`, `src\PuddleJumper.Core` and the others, and the next build then fails on duplicate attributes. (Found when this page's earlier command, which was relative, was run.)

`tests\check.ps1 -Publish` runs the publish into `.publish-check\` and runs what it made; `-Pack` does the same publish and then the pack and the checks into `.pack-check\`, and deletes both.

`ReleasePublish=true` is the one switch. Without it nothing changes: a build, a test run and a debug session are as they were (checked: `WithoutReleasePublishABuildIsAsItWas`). With it:

| Setting | Why | Where |
|---|---|---|
| Self-contained, `win-x64`, one file (compressed) | .NET is inside each program. The helper runs as administrator and must not load .NET from anywhere the person's environment names (#179); the app needs no .NET installed first. | `src\Release.Publish.props` |
| Native files stay beside the program, never unpacked at start | Unpacking would put code in a per-user folder (and `DOTNET_BUNDLE_EXTRACT_BASE_DIR` can move it). The helper has no native files of its own; the app's five are WPF's. | same |
| Not trimmed | WPF cannot be trimmed. The helper could, but its real work (service, registry, folders) runs only with administrator rights, which the build and the routine tests do not have. A trimmed helper that failed on first use would be found by the person, so it stays untrimmed until a tested run on a real PC (`tests\Run-ElevatedTests.ps1`) can prove a trimmed one. Trimming would make the helper smaller (not measured). | same |
| Not ReadyToRun | It needs a compiler package (crossgen2) that is not part of the SDK, so it would be a download. The cost is a slower first start (not measured). | same |
| No symbols, English resources only | Nothing installed names the folder it was built in. | `Directory.Build.props`, same |
| The helper is built with the app and put in the same folder | One publish makes the whole layout. | `src\PuddleJumper.Publish.targets` |

Sizes (measured): the folder is 117 MB on disk (the app 58.5 MB, the helper 38.0 MB, WPF's native files 8.2 MB, the proxy program 17.6 MB, licences). Without compression it is about 225 MB (app 124 MB, helper 74.5 MB). Compression's effect on start-up time was not measured. The packed release (measured, 0.9.0): `PuddleJumper-win.msi` 99,889,152 bytes, the package `PuddleJumper-0.9.0-full.nupkg` 99,590,970 bytes; Setup.exe (deleted) was 107 MB. vpk took about 20 seconds.

## The install layout

```
<install folder>\
  PuddleJumper.App.exe             the app (with .NET inside); five WPF native .dll files beside it
  PuddleJumper.Elevated.exe        the elevated helper (with .NET inside); the app starts it by this name from its own folder
  snowflake\midway-snowflake.exe   the one proxy program this version may install
  snowflake\THIRD-PARTY-NOTICES.txt, snowflake\LICENSE-snowflake.txt   the proxy's licences, which must go with it
  snowflake\geoip, snowflake\geoip6   Tor's country lists: only once a pair is approved (below); none today
  LICENSE, THIRD-PARTY-NOTICES.md, THIRD-PARTY-NOTICES-dotnet.txt
```

`THIRD-PARTY-NOTICES-dotnet.txt` is the runtime pack's own notices file, which `THIRD-PARTY-NOTICES.md` promises with each .exe. The GPL and the notices are copied by `PuddleJumper.App.csproj`; the layout test compares them byte for byte with the repository's.

### Where it can be installed, and why

The app builds the helper's path as `AppContext.BaseDirectory\PuddleJumper.Elevated.exe` (`MainWindow`, `SettingsWindow`; for a single-file program that is the folder of the .exe). Before starting it, `ElevatedLauncher` runs `AdminOnly.CheckChain` on that path, and the helper runs it on itself (`ElevatedEntry`), and the setup runs it on `snowflake\midway-snowflake.exe` (`InstalledExeSource`) and on the lists. The rule, from `AdminOnly`:

- the file's owner is Administrators, SYSTEM or TrustedInstaller, and no other account may write to it, append, delete it, change its permissions or take it over;
- every folder above it, up to the drive root, is owned by one of those and lets no one else delete or rename what is inside it, change its permissions or take it over (others may add items: the root of `C:` lets every user add folders);
- no link anywhere on the path, no file with more than one name (hard link), a local drive.

So the install folder must be one only administrators can change. **Program Files is: checked** by running `AdminOnly.CheckChain` on `C:\Program Files\dotnet\dotnet.exe`, `7-Zip\7z.exe` and `Docker\Docker\Docker Desktop.exe` on this PC (all passed) and on a folder in Program Files (passed). `C:\Program Files\Git\cmd\git.exe` and `notepad.exe` were refused because each is a hard link: a layout must hold no file with two names (the publish makes none, and the layout test checks no link; it cannot see hard links, so check that when the installer is tested).

A per-user install (`%LocalAppData%`, which is where Velopack's own Setup.exe installs), an unzipped Portable.zip, Downloads, and a build folder are all folders the person can change: the app and the helper both refuse there, and the person sees "The helper is not in a protected folder, so it was not started." (checked: `ABuildFolderOrAFolderInAUsersProfileIsNotSomewhereTheHelperWillRun` runs the check on the published folder, which is under the profile, and it is refused). That keeps a dev build and a zip extract from ever running a helper as administrator. The sentence is not written for beginners and offers no button; see "Not done" below.

## What stops a publish

Each is a plain message with a code; none is skipped quietly. Every one is tested by running the real publish (`PublishLayoutTests`).

| Code | When |
|---|---|
| PJ0001 | `snowflake\midway-snowflake.exe` is missing. Build it with `snowflake\build.ps1`. `-p:PjRequireSnowflake=false` publishes without it (PJ0002 says so; that layout must never be released). |
| PJ0003, PJ0004 | `snowflake\SHA256SUMS` does not name the program or its notices. |
| PJ0005 | The program is not the one in `SHA256SUMS` (the hash is in the message). `SnowflakeOperations.PinnedExeSha256` is the same hash; `TheSumsFilePinsTheProgramSetupWillInstall` keeps the two equal. |
| PJ0006, PJ0007, PJ0008 | The proxy's licence files are missing, or its notices are not the approved ones. |
| PJ0009, PJ0010, PJ0011 | Country lists: only one of two; a pair with no entry in `assets\geoip\SHA256SUMS`; a pair that is not the one named. |
| PJ0012 | The app and the helper both ship a file of the same name that differs. |
| PJ0013 | The runtime pack's notices file was not found. |

Nothing is downloaded by the publish. It needs the runtime pack for `win-x64` in the NuGet cache (it restores it like any package; a machine with no network needs it in the NuGet cache, as this PC has it).

## Country lists (#177)

None are shipped: the pin in code is null (`SnowflakeOperations.BundledGeoIpPin`), and the repository has no `assets\geoip`. When the owner approves a pair (the decision on #177: taken once from the verified Tor Expert Bundle), one commit does all of this: puts `geoip` and `geoip6` and `SHA256SUMS` in `assets\geoip\`, **adds `!/assets/geoip/` and `/assets/geoip/**` exceptions to `.gitignore`** (it ignores everything not listed, so the pair would silently not be committed), sets `BundledGeoIpPin`, and adds the CC BY-SA 4.0 entry to `THIRD-PARTY-NOTICES.md` (text in `docs/elevated-helper.md`, "Country lists"). The publish then ships the pair into `snowflake\` only when its hashes match `SHA256SUMS` (tested with stand-in files). `TheCountryListsAreInTheRepositoryExactlyWhenTheCodePinsThem` fails if the pin and the files ever disagree in either direction, so a pair is never shipped unused or pinned and missing. That SHA256SUMS is meant to be an embedded resource the pin reads (#177's decision); until then the pin is a constant that must be changed with it.

## The installer (Velopack, per machine; #182)

### What was added, and what was not

| Added | Where | What it does |
|---|---|---|
| `Velopack` 1.2.161 (MIT), `PackageReference` | `src\PuddleJumper.App\PuddleJumper.App.csproj` only | The startup code only: `Program.Main` calls `InstallHooks.Run`, which is `VelopackApp.Build().SetAutoApplyOnStartup(false).SetArgs(args).Run()`, before anything else. |
| `vpk` 1.2.161 (MIT), a local dotnet tool | `.config\dotnet-tools.json` (`rollForward: false`) | Packs the publish folder. Never a project reference, never shipped. `dotnet tool restore` fetches it. |
| `tools\PjPack` | a C# console project in `Midway.sln` | Checks the publish folder, runs `vpk pack` with the one set of options, deletes Setup.exe, then reads what came out (below). Downloads nothing, installs nothing. |

Nothing else was added or downloaded. Both versions are pinned equal in two places the tests compare (`PjInstallerFactsTests`: the csproj, the tool manifest, `PackFacts.VpkVersion` and the notices); Dependabot groups `Velopack*` and `vpk` so they move together. The helper (`Midway.Elevated.props`) and every other project reference nothing of Velopack (`ElevatedHelperProjectsTests` and `NothingButPuddleJumpersAppReferencesVelopack`, which reads each built assembly's references).

### The app at start

`Program.cs` is the project's `StartupObject`, in place of the entry WPF writes from `App.xaml`. Its first statement is `InstallHooks.Run(args)` (test: `MainRunsTheInstallersStartupCodeBeforeAnythingElse...`); then `new App()`, `InitializeComponent()`, `Run()`, as the generated entry did, so `OnStartup`, the one-copy lock (`SingleInstance`), `--tray` and the tray icon are as they were.

- **Hooks.** When Velopack's installer starts the program to say something happened (`--veloapp-install`, `--veloapp-updated`, `--veloapp-obsolete`, `--veloapp-uninstall`, each with a version), `Run()` ends the program before any window, tray icon, lock or helper exists. Checked by running the built program with each: it exits 0 within about a tenth of a second, writes nothing and makes no window (test `WhenTheInstallerStartsTheAppToSaySomethingHappenedItEndsAtOnce...`, which runs the real build). In a build that is not installed, Velopack finds no installation and changes nothing. `--veloapp-firstrun` and `--veloapp-restarted` are not hooks that end the program: the app starts as usual, and `AppShell` ignores any argument but `--tray`.
- **No callback is registered for any hook**, so an install, an update or an uninstall runs none of the app's code. The test reads the built app's metadata and requires that the only members of the Velopack library it names are `Build`, `SetAutoApplyOnStartup`, `SetArgs` and `Run`: a callback, an update manager or an update source added later fails it.
- **The elevated helper is not started by a Velopack hook.** vpk's MSI starts only the main program (below, "What the MSI does"), and the app starts nothing in a hook. The helper is a separate program that the app's own Set up, Settings and Remove buttons start, and, since #222, the one custom action `PjPack` adds to the MSI starts it once at a complete removal (below).
- **Start with Windows.** `startup.Refresh(exe, "PuddleJumper.App.exe")` registers `Environment.ProcessPath`, which in an install is `<install folder>\current\PuddleJumper.App.exe`. The MSI always puts the program in `current\` (its Directory table), so the path is the same after the MSI of a newer version replaces this one. Not checked on an installed copy.
- **Not checked:** that `Velopack`'s own startup code writes nothing a person can change into the install folder or anywhere else when it runs in an installed copy as a standard user (it has a log file and falls back to `%LocalAppData%` when the root is not writable, from the strings in its programs). The helper's chain check is on its own folder and does not look at those.

### Updates: absent, on purpose

The app has no update check, no `UpdateManager` and no update source (test `NoUpdateCheckIsInTheAppSoTheNoUpdateCheckClaimStaysTrue` fails if any is named), and `SetAutoApplyOnStartup(false)` stops the library applying a package it finds at start (its default is to apply one). So the app makes no network connection through Velopack, at start or any other time. Reasons: there is no feed to check yet (#143 has not published one); an update to a per-machine install must be applied with administrator rights (Velopack's `Update.exe` asks for them and shows its own prompt, from its strings; not run), and that path was not tested; and a connection at start without the person's choice is what the privacy text (#98) rules out. How a person updates until then: install the newer MSI over the older one. Its tables carry an Upgrade entry for the same upgrade code (the older version is removed first) and a launch condition that refuses to go back to an older version (checked in the MSI; not run). To add an update check later: an `UpdateManager` behind a Settings switch that is off, the privacy text, a published feed, and a test of a per-machine update in a VM, in that order.

### What the MSI does (read from its tables, not run)

`PjPack inspect` reads the MSI's tables through Windows Installer's own scripting object, opened read only (nothing is installed or extracted), and turns each fact the design relies on into a check that fails the pack. The 0.9.0 MSI made here says:

- **Per machine, in Program Files.** `ALLUSERS=1`; with no folder chosen it installs to `[ProgramFiles64Folder][ApplicationFolderName]` with `ApplicationFolderName=PuddleJumper`, which is `C:\Program Files\PuddleJumper` on a 64-bit PC. The install windows have no folder chooser (the Welcome step sets the folder; the template has an override `VELOPACK_INSTALLDIR` for administrators on the command line only). A person who installs elsewhere by that route gets an app whose helper refuses (the sentence in "Not done"). One Start menu entry, no desktop icon.
- **The layout inside it:** `Update.exe` and `Puddle Jumper.exe` (Velopack's launcher; the Start menu entry runs it) in the install folder, and every published file in `current\`, including `current\PuddleJumper.App.exe`, `current\PuddleJumper.Elevated.exe` and `current\snowflake\midway-snowflake.exe` (so the helper and the proxy program are where the app and the setup look for them). The app's own folder is therefore `C:\Program Files\PuddleJumper\current`.
- **The folders' permissions are Program Files'.** The MSI has no `LockPermissions` table, so what it creates inherits from `C:\Program Files`, which is administrators and SYSTEM only (checked above for other Program Files folders). Not checked: `AdminOnly.CheckChain` on an installed `PuddleJumper.Elevated.exe`, and that the Windows Installer service leaves no file with a second name (a hard link). **That is the first test in a VM:** install as an administrator and as a standard user with an administrator's credentials, press Set up, and `icacls` the install folder and each folder above it.
- **What else it changes:** a Start menu shortcut, one record in Apps and features (`HKLM\...\Uninstall\MSI:PuddleJumper`, removed by `msiexec /x`), a few `HKLM\Software\SGC Labs\...` marker values. It makes no service, no start-with-Windows entry, no environment change, no file association.
- **What it runs.** Two custom actions vpk makes run the main program, `[INSTALLFOLDER]"PuddleJumper.App.exe" <version>`, at install and at removal: Velopack's hooks above. They run none of the app's code. **One more custom action is added by `PjPack` after vpk (#222, next section): it runs the helper, once, at a complete removal only.** Nothing else runs the helper at install or removal.
- **Upgrading runs the old version's removal hook.** The hook's condition is `REMOVE="ALL"` and the MSI removes the older product first (`RemoveExistingProducts`), so an upgrade runs the older program's `--veloapp-uninstall`. That is why vpk's own hook cannot be the one that removes sharing: it cannot tell an upgrade from a removal. The added action has the condition vpk's hook lacks (next section).
- **vpk's hook runs as the person who started the uninstall**, not as the Windows Installer service (it is not marked "no impersonation"), so it has administrator rights only if that person's process was elevated. Not run; from the custom action's type code. The added action is marked to run as the Windows Installer service's account, which is why it can do the removal.

### Uninstall and the proxy (#187, replaced by #222)

**Decision (#222): removing Puddle Jumper from Windows' list of apps removes sharing too.** #187 had decided the opposite ("leave the proxy, say so at install") because vpk's MSI could not tell an uninstall from an upgrade. That is superseded: `PjPack` adds one custom action to the MSI after vpk has made it, and the installed helper removes the proxy when, and only when, Windows removes the product completely. The installer's own text (`tools\PjPack\InstallerReadme.txt`) says so, and a test fails if it says otherwise; the release stays gated on the VM tests below passing.

**Why the common route was broken.** Apps and features runs the same removal as `msiexec /x`. The proxy is a Windows service and a folder in `ProgramData` that the MSI never installed, so a standard MSI removal has no record of it and leaves it running. The only thing vpk's MSI runs at removal is Velopack's hook, which cannot be the fix (the reasons are the #187 findings, still true): its condition is `REMOVE="ALL"`, which is also true when the older version is removed during an upgrade, so every upgrade would delete a working proxy and its settings; it runs as the person, so it may have no administrator rights; and Velopack gives a fast callback 30 seconds, while stopping the service can take longer. vpk's template has no place to add a condition to its hook.

**What `PjPack` adds** (`tools\PjPack\UninstallRemoval.cs`, run by `PjPack pack` after vpk and by `PjPack patch`; the MSI's own tables, edited through Windows Installer's scripting object on a copy and moved over the original only after the copy reads back correctly):

| Table | Row |
|---|---|
| `CustomAction` | `PjRemoveSharingOnUninstall`, type 3154, source the `File` key of `PuddleJumper.Elevated.exe`, target `--remove-for-uninstall` |
| `InstallExecuteSequence` | `PjRemoveSharingOnUninstall`, condition `REMOVE="ALL" AND NOT UPGRADINGPRODUCTCODE`, sequence 3450 |

- **Type 3154 = 18 + 64 + 1024 + 2048.** 18: run an executable that is a file installed with the product (so the path is whatever the installer put the helper at, never a path in the table). 64: continue whatever it returns, so it can never fail or roll back the removal. 1024: deferred, runs in the install script. 2048: no impersonation, so it runs as the Windows Installer service's account (LocalSystem), not as the person. Constants are from Microsoft's Custom Action Types documentation and the container run below.
- **Sequence 3450** is after `InstallInitialize` (1500) and before `RemoveFiles` (3500) in vpk's template, so the helper's file exists when it runs; vpk's own hook data and hook are at 3498 and 3499, after it. `Apply` reads the template's own numbers and refuses (changes nothing, fails the pack) if the room is not there, so a vpk release with a different template stops the pack instead of putting the action in the wrong place.
- **The condition.** `REMOVE="ALL"` is a complete removal: Apps and features and a command-line uninstall set it, a repair and an install do not. `UPGRADINGPRODUCTCODE` is set by `RemoveExistingProducts` only while it removes this product because a newer one replaces it (Microsoft's property documentation, and seen in the container logs: the action is skipped in an upgrade). So an upgrade, a repair and a reinstall leave sharing as it is.
- **Deterministic and idempotent.** The same MSI patched twice is the same as patched once (the second run finds the exact rows and changes nothing; tests `AddingItAgainChangesNothingAndCommitsNothing`, `AFileThatAlreadyHasTheActionIsNotTouched`). A table with the action under another type, source, target, condition or sequence, a taken sequence number, no helper file or two of them is refused, not overwritten.
- **Fail closed.** `PjPack inspect` (and so every pack) fails if the MSI lacks the action or has it altered, and if any other action runs the helper (`ReleaseInspector`, tests in `PjUninstallRemovalTests`, one per fact). The inspector's report says "Removing Puddle Jumper from Windows' list of apps also removes sharing" with the facts it found.
- **Order: pack, patch, inspect, then sign.** An MSI signature covers the file, so editing it afterwards invalidates the signature; `PjPack pack` prints "Sign the MSI after this, never before." and the release steps below put signing after the pack. vpk offers no way to add an action of one's own to its MSI, so the tool edits the tables itself; it was made against vpk 1.2.161's template, and the placement checks above are what stop a pack against a template that changed.

**What the helper does** (`ElevatedEntry`, `ElevatedUninstallJob`; the security review is in `docs\elevated-helper.md`, "Removal by the installer"): refuses (exit 2, nothing changed, no log) unless it is the installed copy (its own program and every file and folder beside it checked as for any run) with administrator rights, as LocalSystem or as a real account on this PC; then runs the real `SnowflakeRemove`, the operation the "Remove sharing but keep the app" button runs, with the real Windows seams, bounded (its waits add up to at most 35 seconds, the whole run is ended at 50), and always exits 0. With no proxy set up it finds nothing and exits 0.

**What goes, and what does not.** Removed, as the button does: the service `MidwaySnowflake`, its event log source, the speed limit if Midway made one, `ProgramData\Midway\Snowflake`, and `ProgramData\Midway` when that is then empty. Not touched: anything that is not this proxy (a marker for another proxy, a folder others can change, a link, a service running another program all make the removal refuse, as the button does). The helper's support log is inside the install folder, which Velopack's removal step deletes. **Residual risk, stated plainly:** a proxy set up by Midway (the PowerShell app) under the same service name is removed by this too, as Puddle Jumper's own button would remove it, because both apps use that service name.

**Silent and unattended removal.** A removal with no window (`/qn`, winget, an administrator's script) now removes sharing, which is the point of the change. #143's "leaves nothing behind" claim stays unmade until the VM tests below have passed.

**Evidence: what ran, and where.** A Windows container (Hyper-V isolation, Windows Server Core ltsc2022; not this PC) with a real vpk 1.2.161 pack of two versions, both patched by `PjPack`, and a stand-in Windows service named `MidwaySnowflake` (a small .NET program built for the test, running as a service) set up by the real `SnowflakeSetup` code with the real seams (the real Go program cannot run as a service in a container). Each ran with `msiexec` and a verbose log:

1. Install the patched MSI, set up, `msiexec /x /qn`: the service (running), `ProgramData\Midway\Snowflake`, `ProgramData\Midway`, the event source and `Program Files\PuddleJumper` were all gone afterwards.
2. Upgrade new to newer: the service and folder stayed, and the log shows the action skipped with `UPGRADINGPRODUCTCODE` set.
3. Upgrade from an unpatched older MSI to the patched newer one: they stayed; then removing the newer one removed them.
4. Repair (`/fa`) and `REINSTALL=ALL`: they stayed.
5. Removal with no proxy set up: clean, exit 0.
6. The helper started by hand: with an extra argument, in pipe mode with no app listening, and a copy in a folder users can change: each exited 2 and changed nothing.

The action took about 1.5 seconds with the stand-in. The patch itself ran on a copy of the real 0.9.0 MSI in `dist` (`PjUninstallRemovalTests`, which never writes to the original) through the real Windows Installer scripting object, and tests with a fake `IMsiEditor` cover the rest.

**Not verified. Every item here must be run in a clean VM before release.**

- A real uninstall from Apps and features (the container ran `msiexec /x`, which is what Apps and features runs; the screen was not driven), and winget's silent uninstall.
- Upgrades from a real 0.9.0 to a newer one, with the proxy set up and serving, and the first upgrade after this change (the older unpatched MSI's removal runs, the container run 3 above is the nearest).
- A repair from Apps and features (the container ran `/fa`).
- A standard user who gives an administrator's credentials to the installer's prompt: Windows Installer's service runs the action as LocalSystem either way; not seen on a real PC.
- Uninstall while Puddle Jumper is open and while it is in the tray (the app's files are in use; Windows Installer may offer to close it or ask for a restart; not seen).
- Uninstall while the proxy is serving real people (the real Go program's stop time is not known: the helper gives it at most 35 seconds, then ends and the removal goes on, leaving a stopped or half-removed proxy that the app's button removes after a reinstall; this path is tested with a fake clock and a never-finishing fake operation, not with a real slow service).
- The helper really started by Windows Installer as LocalSystem on a real Program Files install: `AdminOnly.CheckInstall` on the real folder's permissions, the speed limit removal (Windows' management interface) as LocalSystem, the event source removal. In the container the installer service ran the action as LocalSystem and it worked (run 1 above); the elevated-administrator branch (a person running the helper by hand) did not run there, because the container's administrator is a virtual account (`S-1-5-93-...`) that `IsRealUser` refuses.
- The standard-user refusal at process level (a standard account could not start a process in the container; the gate is tested with fakes).
- Smart App Control and Defender on the patched, signed MSI; and that signing the patched MSI still installs.
- Pressing Cancel on Windows Installer's progress window after the helper has finished, or a later step failing: the installer rolls the removal back and Puddle Jumper stays installed, but sharing is already removed (a deferred action has no rollback, and this removal cannot be undone). Not seen; to be run in the VM and decided.
- The "Remove Puddle Jumper" button (#193) on a real install, now that the MSI also removes the proxy: the button removes the proxy first, then starts the same removal, which finds nothing to remove and exits 0 (the no-proxy run above); the button itself was not run.

**What the installer text says:** "To remove Puddle Jumper, use Windows' list of apps, or open Puddle Jumper, press Settings, then press Remove Puddle Jumper. Either way, sharing stops and the settings Puddle Jumper made are removed." If the VM tests show otherwise, the text and its test change before release.

**"Remove Puddle Jumper" (#193).** Settings has a second button beside "Remove sharing but keep the app", shown only in the installed copy (`Program Files\PuddleJumper\current`; an unzipped download or a build folder has no app to uninstall, so no button). It stays, and works as before. `src\PuddleJumper.App\AppUninstall.cs`:

1. The window asks first, in its own window, with the buttons "Remove both" and "Keep both", saying what goes (the same sentence as for the proxy alone, plus that Puddle Jumper closes and Windows removes it) and that Windows asks permission for each step. No means nothing changes.
2. On a yes it runs the same removal through the elevated helper as "Remove sharing but keep the app". If that does not finish, the app is left alone.
3. Then it starts Windows Installer: `msiexec.exe /x <product code>` by its full path under the Windows folder, started with Windows' own permission question (`runas`, so the app itself is never run as an administrator), with no quiet switch, so Windows' installer window shows. `msiexec` is a separate program, so it carries on after Puddle Jumper ends, and Puddle Jumper ends at once so that Windows does not find its files in use. The one-copy lock is let go first.
4. **The product code is not read from a registry key by name** (the MSI's Apps and features record is the key `MSI:PuddleJumper`, which is not the code). It is asked of Windows Installer by the package's **upgrade code** (`MsiEnumRelatedProductsW`, `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`, read from the 0.9.0 MSI; `PjPack inspect` fails a pack whose MSI carries another, and a test ties the app's copy to the tool's). Only an answer of exactly one well-formed code is used.
5. **The fallback**: if Windows gives none, more than one, a malformed code or an error, nothing is guessed at. The question then says the list of installed apps opens, the app opens `ms-settings:appsfeatures`, and tells the person to find Puddle Jumper and press Uninstall (the three dots first on Windows 11). The app stays open in this case so the words are not lost.
6. If the person says no to Windows' permission question for the removal, or it cannot be started, they are told the proxy is gone but Puddle Jumper is not, and how to remove it from the list of installed apps.

**Not checked:** that the upgrade code is the same in every version vpk makes (it looks like a name-based GUID of the package id, so it should be; checked against the one 0.9.0 MSI only); that `MsiEnumRelatedProductsW` finds the installed package on a real install; that `msiexec /x` started this way asks for permission, uninstalls, and runs the uninstall hook without a problem while the app has just ended; and the words on a real Windows 10 and 11. All are in step 7 of "What the owner still must do to publish" below. Tests use fakes for the lookup, the process start and the windows; none starts a real installer.

### Setup.exe and Portable.zip are never published

vpk always makes Setup.exe along with the MSI (`--msi` and `--noInst` together make neither; `--noPortable` and `--noInst` together are refused). **Setup.exe has no per-machine mode:** `--instLocation` is read only by the MSI's template, and the package manifest inside Setup.exe has no field for it (checked: the manifest is `id, title, authors, version, channel, mainExe, os, rid, shortcutLocations, shortcutAumid, machineArchitecture`, and the program's own list of manifest fields it reads has no install location either). So it installs per user, where the helper refuses to run, and the app would install fine and then fail the first time the person pressed Set up. `PjPack` deletes it after packing, the pack's inspection fails if one is left, and `--noPortable` skips Portable.zip, which unzipped anywhere a person can write cannot set up a proxy either (this answers #143's Scoop question: no Scoop manifest from this release). The package `PuddleJumper-0.9.0-full.nupkg` and the `RELEASES` and `releases.win.json` files are the update feed Velopack's own updater would read; with no update check they are not needed and are not uploaded.

### The pack command

`PjPack` gives vpk exactly this (one argument each, so a path with a space cannot split; `PjPackPlanTests` checks every option):

```
vpk pack --packId PuddleJumper --packVersion <x.y.z> --packDir <publish folder> --mainExe PuddleJumper.App.exe
  --packTitle "Puddle Jumper" --packAuthors "SGC Labs" --runtime win-x64 --icon assets\logo-pj\PuddleJumper.ico
  --instLocation PerMachine --shortcuts StartMenuRoot --msi --noPortable
  --instLicense <LICENSE copied as LICENSE.txt> --instReadme <tools\PjPack\InstallerReadme.txt> --outputDir <new folder>
```

Checked by running `vpk pack --help` and by packing: `--instLicense` refuses a file with no extension ("must be .txt, .md, or .rtf"; the repository's `LICENSE` has none, so `PjPack` copies it byte for byte to `LICENSE.txt` first); there is no `--signDisableDeep` in 1.2.161 (#98's text names it): the options are `--signTemplate`, `--signParams`, `--signExclude <regex>` and `--azureTrustedSignFile`, and `PjPack` passes none, so the release is unsigned. The version is three plain numbers (an MSI allows 255, 255 and 65535 at most); a release is packed into a new folder, because vpk adds to what is in the output folder (older releases become delta packages).

After vpk finishes, `PjPack` adds the one custom action that removes sharing at a complete removal (above, "Uninstall and the proxy", #222): `PjPack pack` does it itself, and `PjPack patch [--out <release folder>]` does it to the MSI already made there (idempotent: an MSI that has it is not touched). The inspection that follows fails the pack when the action is missing or not exactly as described. Sign after this, never before.

Before packing, `PjPack` refuses a publish folder that lacks any of the eight files the layout needs, holds a symbol file, a script, `Update.exe`, or a link, or whose app was built as another version. After packing it reads the package and the MSI and fails on any of: Setup.exe or a Portable.zip left; the package missing a layout file or `Update.exe`, holding a symbol file, or naming another id, version, main program or runtime; the MSI not per machine, not installing to Program Files, not putting the app, helper, proxy program and licences in `current\`, running anything but the main program in its hooks, having a service, permissions, environment or start-with-Windows entry, or a file outside `current\` that is not Velopack's own. Each is a test with a fake MSI altered one fact at a time (`PjReleaseInspectorTests`); the real reader is run by `check.ps1 -Pack` and by hand (below). The MSI reader itself (the Windows Installer scripting object) has no unit test: it is exercised only by a real pack.

What the owner sees from a real run, with the checks passing, is the list of files, the MSI's SHA-256 (what #143's `SHA256SUMS.txt` and winget's manifest need), where it installs, and the sentence about upgrades.

Determinism (#146): not checked whether two packs of the same publish give the same MSI bytes. vpk makes a new product code at each pack (not read, expected from the template's `Id="*"`), so the MSI is probably not reproducible; the owner's SHA-256 is of the one built on GitHub's runner and published.

## Signing (#98)

What must be signed, and what the layout means for it:

- `PuddleJumper.App.exe` and `PuddleJumper.Elevated.exe` are ours: sign both (Windows' approval prompt names the program and its publisher, and shows an unknown publisher for an unsigned one: Windows' behaviour, not seen here). Both are single files with the runtime inside, so each is signed once, after publish. Not checked: that Authenticode signing a single-file bundle leaves it starting (I have no certificate): do this in #98's spike, and run the signed helper once with a made-up `DOTNET_ROOT` as `check.ps1 -Publish` does (it must exit 2).
- The five WPF native files are Microsoft's and are not ours to sign. Checked with `Get-AuthenticodeSignature`: all five are validly signed (by Microsoft Windows, .NET and the Windows Hardware Compatibility Publisher), which the Store's every-PE-file rule (#143) needs. The two .exe files are unsigned, as they must be before signing.
- **The MSI and the installer's own programs.** Packing without signing options said it would not sign 10 files in the application (our two programs, the proxy program, Velopack's `Update.exe` and launcher stub, and the five WPF natives) and 2 in the setup package (Setup.exe and the MSI). With signing options vpk signs all of them, so #98's spike has to pass `--signExclude` for the proxy program (below) and for Microsoft's five natives (re-signing would replace Microsoft's signature with ours), and decide whether the Velopack programs are signed with ours (a stub that launches the app is part of what the person runs). Windows' approval prompt for the MSI shows the MSI's own signer, so the MSI must be signed after packing (`PjPack pack` patches the MSI after vpk has made it, so a signature added by vpk would no longer match; do not pass signing options to vpk for the MSI).
- **The proxy program.** `SnowflakeOperations.PinnedExeSha256` is the SHA-256 of the unsigned file `snowflake\build.ps1` makes, and setup refuses any other bytes. Signing `midway-snowflake.exe` changes its bytes (and, being timestamped, differs per signing), so a signed copy cannot meet the pin, and the pin cannot be known before the signature exists. Not signing it is what #98 says ("tor.exe is never signed with this certificate"; the same reasoning), but then Smart App Control, which #98 calls out as blocking unsigned programs it does not know, may stop the Windows service from starting the proxy on PCs where it is on. Not checked: whether it does (it needs a PC with the feature on and a fresh build). This is the owner's decision below.

## What the owner still must do to publish

In order; what only the owner can do is marked. The programmer's part (this page's installer, tests and tool) is done.

1. **Owner, on a real PC or a throwaway VM:** `tests\Run-ElevatedTests.ps1` (the administrator-only tests, including the lifecycle test with a pinned pair). This is part of the release gate #89.
2. **Owner:** approve the country-lists pair, or say ship without (#177). If approved, one commit as above.
3. **Owner:** decide whether `midway-snowflake.exe` is signed (below), and whether the installer text is changed to the sentence in "Uninstall and the proxy" once the removal has been tested.
4. Build the proxy program from the pinned source: `powershell -File snowflake\build.ps1 -Check` (it builds twice and fails unless both match `SHA256SUMS`).
5. Publish and pack (the commands at the top) on GitHub's runner, not on this PC (#98: builds here are never the signed ones). That needs a workflow, which is not written (a release workflow is the owner's to approve: it signs and publishes).
6. Sign (#98): the two programs, then the MSI, with `--signExclude` as above. Check the signed helper exits 2 under a made-up `DOTNET_ROOT` and the signed app stays up with `--tray`.
7. **In a clean Windows Sandbox or VM** (this is the first time the installer runs): install the MSI as an administrator and again as a standard user with an administrator's credentials; `icacls` the install folder and every folder above it, and run `AdminOnly.CheckChain` over `PuddleJumper.Elevated.exe` (pressing Set up does this); start the app from the Start menu (the stub), with `--tray`, and a second copy; press Set up, change a setting, press "Remove sharing but keep the app"; set up again and **install a newer MSI over it** (the proxy must still be running and the app must still work: this tests the upgrade running the old removal hook, which must do nothing); press "Remove Puddle Jumper" (sharing goes, permission is asked, Windows Installer removes the app, and the Start menu entry and `Program Files\PuddleJumper` are gone; also run it once with the lookup unable to answer, as far as that can be made to happen, to see the Installed apps page and its words), uninstall from Apps and features, and again with `msiexec /x <product code> /qn` as winget does, and check sharing, its service and `ProgramData\Midway` are gone and the app's folder is gone (#222; the list of what to test is under "Not verified" in "Uninstall and the proxy": also cancel the uninstall at its progress window, uninstall while the app is open and while the proxy is serving, a repair, and a standard user giving an administrator's credentials). Look at the install pages once: the readme page must show.
8. Check every sentence in the app, the README and the listings against the code (#89, `docs/review-checklist.md`), and the notices against what the build contains (`THIRD-PARTY-NOTICES.md` says what is checked "before each release"; the Rust crates inside Velopack's programs are listed there since #199, and `PjVelopackNoticesTests` checks the list against the `vpk` package's own programs).
9. `SHA256SUMS.txt` over `PuddleJumper-win.msi` after the last signature; the signed tag with the prefix #80 decides; the attestation; the GitHub Release with the MSI and nothing else of the installer (not Setup.exe, not Portable.zip, not the package or feed). Assets are never replaced: a fix is a new version (#143).
10. Then winget (`InstallerType: wix` for an MSI, `Scope: machine`; no "leaves nothing behind"), AlternativeTo and the rest in the order #143 sets, and a Defender full scan of the installed app before winget sees it.

## Decisions for the owner

1. **Uninstall and the proxy** (#187, #222): the MSI removes the proxy at a complete removal and not at an upgrade or a repair (above). Nothing for the owner to decide except the installer text, once the VM tests have passed.
2. **Sign `midway-snowflake.exe` or not** (above). Recommendation: do not sign it, keep the pin as it is, and test Smart App Control on a real PC before the first release; if the service is blocked, the answer is a different design (the helper checks the signature and the program's unsigned hash, or the proxy is signed and the pin becomes a hash of the signed file made after signing in a later commit), not a weaker check.
3. **Updates.** None in 0.9.0; people install the newer MSI. Whether a later release gets an update check is the owner's, with the privacy text.

(Decided and done: Velopack and `vpk` at 1.2.161; Portable.zip is not published; Setup.exe is not published.)

## Not done

- **The installer has never been run on a real PC or in a VM** (#182, #98, #187, #222). The patched MSI was installed, upgraded, repaired and removed in a Windows container with a stand-in service (above), which is not the same as a VM with the real proxy. Everything above about an installed copy (the folder's permissions, the hooks' tokens, the readme page, the upgrade, the uninstall) is from the MSI's tables and the code, and is the list to test (step 7 above).
- Nothing is signed (#98).
- The helper's file properties (#188): `Midway.Elevated.props` gives every helper `AssemblyTitle` "<product> setup helper" (what Windows' approval prompt and Task Manager show as the program's name), a one-sentence description and the product of the app it belongs to ("Puddle Jumper" for `PuddleJumper.Elevated`, chosen by the project's name); `Directory.Build.props` gives every program Company "SGC Labs" and the one version. Tests: `HelpersFilePropertiesNameTheAppTheyBelongTo` (each helper against its app, nothing built) and `ThePublishedHelperSaysWhoItIsInItsFileProperties` (reads the published helper's version resource). **Not seen:** what Windows' approval prompt shows with these properties on a real PC (the program's name there comes from them; a signed program also shows its signer, #98). That screenshot is the rest of #188.
- A refusal for a folder the person can change (a copy run from Downloads, a zip or a build folder) says in plain words what is wrong and has a button (#186): "Open the installed copy" when `Program FilesPuddleJumperPuddle Jumper.exe` is there, passes the same folder check and is not the copy that was refused (this copy closes and that one opens), otherwise "Open the download page" (`RefusalFixes.DownloadPage`, the project's releases page; it is only useful once a release is published, #143). Tests: `RefusalFixesTests`, `ElevatedLauncherTests`. The installed copy path was not run on a real install (the installer has not been run); the button's hand-over (let go of the one-copy lock, start the other copy, end this one) is tested with a fake shell.
- The install check reads every file in the install folder (up to 20,000 entries and 32 folders deep; more is refused), as the person, each time a button is pressed. On a real install that is a few dozen files; it was not timed on a real Program Files install.
- The environment: the helper no longer reads `DOTNET_ROOT`, the PATH's .NET or startup hooks. The runtime also reads `CORECLR_ENABLE_PROFILING`, `CORECLR_PROFILER`, `CORECLR_PROFILER_PATH` (a profiler is a library it loads at start) and other `DOTNET_`/`COMPlus_` settings from the environment the helper is started in. Known .NET behaviour, not tested here, and not closed (#183).
- The Rust crates' notices inside Velopack's programs are in `THIRD-PARTY-NOTICES.md` (#199), made from Velopack's `Cargo.lock` and the programs' own source paths, without running Velopack's build: 183 crates, 72 of them found in the programs' files, the rest included because the build lists them. A release under another Velopack version needs the list made again.
- No release workflow on GitHub: this PC's pack is a check, not a release.
- The two release pages (`docs\release-puddle-jumper.md`, `docs\release-notes-puddle-jumper-0.9.0.md`) were brought up to date with the installer on 3 Dec 2026 (#192); the claim "no update check" is still true and is tested. Their remaining `[to check]` markers wait on the installer being run.
