# Packaging Puddle Jumper (#177, #179, #143, #98)

Status: the publish and the install layout are built and tested (`PublishLayoutTests`, `tests\check.ps1 -Publish`). The installer is not: Velopack is approved in `docs/decisions.md` but is not in any project yet, and nothing is signed. This page says what the layout is and why, what the installer must do with it, which package versions the owner approves, what signing needs, and the order of a release.

Written 2 Dec 2026 against .NET SDK 10.0.404, runtime pack 10.0.15, Velopack and `vpk` 1.2.161. "Checked" below means I ran it or read it in the code on this PC; "not checked" says what I could not.

## One command

```
dotnet publish src\PuddleJumper.App -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true -p:ArtifactsPath=dist\PuddleJumper\artifacts -o dist\PuddleJumper\publish
```

The two extra properties keep every build file under `dist\` (which git ignores) instead of in the projects' `bin` and `obj` folders, where a self-contained build of the runtime would otherwise sit among the output `BuildOutputTests` reads. `tests\check.ps1 -Publish` runs the same command into `.publish-check\` and removes it.

`ReleasePublish=true` is the one switch. Without it nothing changes: a build, a test run and a debug session are as they were (checked: `WithoutReleasePublishABuildIsAsItWas`). With it:

| Setting | Why | Where |
|---|---|---|
| Self-contained, `win-x64`, one file (compressed) | .NET is inside each program. The helper runs as administrator and must not load .NET from anywhere the person's environment names (#179); the app needs no .NET installed first. | `src\Release.Publish.props` |
| Native files stay beside the program, never unpacked at start | Unpacking would put code in a per-user folder (and `DOTNET_BUNDLE_EXTRACT_BASE_DIR` can move it). The helper has no native files of its own; the app's five are WPF's. | same |
| Not trimmed | WPF cannot be trimmed. The helper could, but its real work (service, registry, folders) runs only with administrator rights, which the build and the routine tests do not have. A trimmed helper that failed on first use would be found by the person, so it stays untrimmed until a tested run on a real PC (`tests\Run-ElevatedTests.ps1`) can prove a trimmed one. Trimming would make the helper smaller (not measured). | same |
| Not ReadyToRun | It needs a compiler package (crossgen2) that is not part of the SDK, so it would be a download. The cost is a slower first start (not measured). | same |
| No symbols, English resources only | Nothing installed names the folder it was built in. | `Directory.Build.props`, same |
| The helper is built with the app and put in the same folder | One publish makes the whole layout. | `src\PuddleJumper.Publish.targets` |

Sizes (measured): the folder is 117 MB on disk (the app 58.5 MB, the helper 38.0 MB, WPF's native files 8.2 MB, the proxy program 17.6 MB, licences). Without compression it is about 225 MB (app 124 MB, helper 74.5 MB). Compression's effect on start-up time was not measured.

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

A per-user install (`%LocalAppData%`, which is Velopack's default), an unzipped Portable.zip, Downloads, and a build folder are all folders the person can change: the app and the helper both refuse there, and the person sees "This copy of the app is not installed in a protected place, so it will not make changes to your PC from here. Install it with its installer, then try again. Nothing was changed." (`ElevatedLauncher.NotProtected`; checked: `ABuildFolderOrAFolderInAUsersProfileIsNotSomewhereTheHelperWillRun` runs the check on the published folder, which is under the profile, and it is refused). That keeps a dev build and a zip extract from ever running a helper as administrator. The check now covers the program, every folder above it and everything inside the helper's own folder (a library or settings file beside the helper that others can change is loaded as administrator too, so one that others can change refuses the whole install). The sentence says what to do but offers no button; see "Not done" below.

Not checked: that a real per-machine install by Velopack passes the chain (no Velopack here, and I cannot write to Program Files from this session). Test it first when the installer exists: install, press Set up. If the sentence above appears, `icacls "<install folder>"` and each folder above it shows who has write access.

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

## Wrapping it in Velopack (not done, #182)

Velopack is approved (`docs/decisions.md`; MIT; listed at 1.2.161 in `THIRD-PARTY-NOTICES.md`). Nothing below is in the code, because adding the package is the owner's to approve.

**Exactly what the owner approves adding**

| Package | Version | Use | Licence | NuGet SHA-512 of the package (from this PC's cache) |
|---|---|---|---|---|
| `Velopack` | 1.2.161 | `PackageReference` in `src\PuddleJumper.App\PuddleJumper.App.csproj` only (startup hook, update check). For `net10.0` it has no dependencies. | MIT | `8NAw46NKBFk1rU8wQK4zL1h6Ii7XO6XYEkWyKO2hmGfBUjQ3nUiLcWVi5/IqMUqAcqwjKo1FJf2SZQ/rlulWVQ==` |
| `vpk` | 1.2.161 | The packaging tool: a .NET tool run on the release machine, never a reference of a project (147 MB). | MIT | `NIw0DVmpj2JhH7CVsqh6IqvD/fL6NoAgiAcAnh+6BdmOmmqsslSvZfU6kN8WhcDl3IOjrLk8kBDFvahZMEPyRg==` |

Both are already in this PC's NuGet cache, so I could read `vpk`'s own help and the library's documentation file without downloading. A newer version than 1.2.161 may exist: I could not look. If the owner picks another, the notices entry, `.github\dependabot.yml` (already groups `Velopack*`) and this page change with it. No other package is needed. The helper (`Midway.Elevated.props`) must not reference Velopack, and `ElevatedHelperProjectsTests` already fails a helper that gains a reference.

**What the programmer then does (in this order)**
1. `Velopack` in `PuddleJumper.App.csproj`, a `Program.cs` with `[STAThread] Main` that calls `VelopackApp.Build().Run()` first (it exists in 1.2.161's documentation file, which says it "runs the Velopack application startup code and triggers any configured hooks"), then starts WPF as now (so `App.xaml`'s generated `Main` is replaced, and `AppShell`'s single-instance and tray tests are re-run). Not checked: how this interacts with `--tray` and the single-instance lock; smoke-run it.
2. The update check: off by default, a switch in Settings, and in the privacy text (#98 requires both). Applying an update needs the same admin-only folder: see the open questions.
3. `startup.Refresh(exe, "PuddleJumper.App.exe")` in `App.xaml.cs` registers the path of the running .exe for "start with Windows". With Velopack that path must be the one the installer keeps stable across updates. Not checked.

**The pack command, as far as `vpk` 1.2.161's own help says (checked by running `vpk pack --help`)**

```
vpk pack --packId PuddleJumper --packVersion <x.y.z> --packDir dist\PuddleJumper\publish --mainExe PuddleJumper.App.exe ^
  --packTitle "Puddle Jumper" --packAuthors "SGC Labs" --runtime win-x64 --icon assets\logo-pj\PuddleJumper.ico ^
  --instLocation PerMachine --shortcuts StartMenuRoot --instLicense LICENSE --outputDir dist\PuddleJumper\releases
```

- `--instLocation` takes `Either` (the default), `PerUser` or `PerMachine`. **It must be `PerMachine`**: `Either` lets the person pick a per-user install, where the helper refuses to run, and the app would install fine and then fail the first time the person pressed Set up. `--msi` makes a machine-wide bootstrap MSI (#143 wants that for winget `Scope: machine` and Chocolatey).
- `vpk` leaves `.pdb` out by default. There is no `--signDisableDeep` in 1.2.161 (#98's text names it): the options are `--signTemplate`, `--signParams`, `--signExclude <regex>` and `--azureTrustedSignFile`.
- `--noPortable` skips Portable.zip. A Portable.zip extracted anywhere a person can write cannot set up a proxy (the helper refuses, above), so it is only useful to people who look, and it is what #143's Scoop plan wants: decide before it is published.
- `--instLicense` takes RTF or Markdown; `LICENSE` is plain text. Not checked whether it is accepted.

**Not checked, and the first things to test in Windows Sandbox or a VM, as an administrator and as a standard user with an administrator's credentials**
1. Where a per-machine install goes (the strings in Setup show an "Install for all users" choice; I did not find the path) and that its folder and every folder above it pass the chain (above).
2. That an update to a per-machine install is applied with approval and leaves the new folder admin-only. If it were applied without elevation, the update would fail rather than leave a user-writable copy (the helper would refuse it), but that is a guess.
3. That the proxy's Windows service survives an update (it runs from `ProgramData\Midway\Snowflake`, a copy the helper made at setup: `SnowflakeProxy.RootPath`), and that an update changing `midway-snowflake.exe` is carried to that copy (nothing does it yet: the helper installs the pinned program only at setup; a newer proxy needs a settings or update operation, not written).
4. Uninstall: see the owner's decision below.

## Signing (#98)

What must be signed, and what the layout means for it:

- `PuddleJumper.App.exe` and `PuddleJumper.Elevated.exe` are ours: sign both (Windows' approval prompt names the program and its publisher, and shows an unknown publisher for an unsigned one: Windows' behaviour, not seen here). Both are single files with the runtime inside, so each is signed once, after publish. Not checked: that Authenticode signing a single-file bundle leaves it starting (I have no certificate): do this in #98's spike, and run the signed helper once with a made-up `DOTNET_ROOT` as `check.ps1 -Publish` does (it must exit 2).
- The five WPF native files are Microsoft's and are not ours to sign. Checked with `Get-AuthenticodeSignature`: all five are validly signed (by Microsoft Windows, .NET and the Windows Hardware Compatibility Publisher), which the Store's every-PE-file rule (#143) needs. The two .exe files are unsigned, as they must be before signing.
- `Update.exe`, the Setup stub and Setup.exe are Velopack's; `vpk` signs them while packing when it is given a signing command. #98's spike (sign the app's .exe files in one SignPath request, pack, sign Setup.exe in a second, check the feed's hashes) is still the plan, with `--signExclude` in place of the option that does not exist.
- **The proxy program.** `SnowflakeOperations.PinnedExeSha256` is the SHA-256 of the unsigned file `snowflake\build.ps1` makes, and setup refuses any other bytes. Signing `midway-snowflake.exe` changes its bytes (and, being timestamped, differs per signing), so a signed copy cannot meet the pin, and the pin cannot be known before the signature exists. Not signing it is what #98 says ("tor.exe is never signed with this certificate"; the same reasoning), but then Smart App Control, which #98 calls out as blocking unsigned programs it does not know, may stop the Windows service from starting the proxy on PCs where it is on. Not checked: whether it does (it needs a PC with the feature on and a fresh build). This is the owner's decision below.

## Release checklist (in order; what only the owner can do is marked)

1. **Owner:** approve Velopack and `vpk` 1.2.161, or name another version (above).
2. **Owner:** approve the country-lists pair, or say ship without (#177). If approved, one commit as above.
3. **Owner:** decide what uninstall does to the proxy service, and whether `midway-snowflake.exe` is signed (below).
4. Programmer: the Velopack changes above, with tests; `tests\check.ps1 -Publish` passes.
5. Build the proxy program from the pinned source: `powershell -File snowflake\build.ps1 -Check` (it builds twice and fails unless both match `SHA256SUMS`).
6. **Owner, on a real PC:** `tests\Run-ElevatedTests.ps1` (the administrator-only tests, including the lifecycle test with a pinned pair). This is part of the release gate #89.
7. Publish and pack (the commands above) on GitHub's runner, not on this PC (#98: builds here are never the signed ones).
8. Sign: #98's two requests. Check the signed helper exits 2 under a made-up `DOTNET_ROOT` and the signed app stays up with `--tray`.
9. In a clean Windows Sandbox or VM, install as a standard user (approval prompt), start the app, set up a proxy, change a setting, remove it, then update to the next version and uninstall. Check `icacls` on the install folder and every parent.
10. Check every sentence in the app, the README and the listings against the code (#89, `docs/review-checklist.md`), and the notices against what the build contains (`THIRD-PARTY-NOTICES.md` says what is checked "before each release").
11. `SHA256SUMS.txt` over every released file after the last signature; the signed tag with the prefix #80 decides; the attestation; the GitHub Release. Assets are never replaced: a fix is a new version (#143).
12. Then winget, AlternativeTo and the rest in the order #143 sets, and a Defender full scan of the installed app before winget sees it.

## Decisions for the owner

1. Velopack and `vpk` version (above).
2. **Uninstall and the proxy service.** (#187) The proxy is a Windows service running a copy in `ProgramData\Midway\Snowflake`; uninstalling the app does not remove it. Velopack's "before uninstall" hook is a fast callback: if it has not finished in 30 seconds the process is ended (its documentation, checked). That is no place for a window or for waiting on Windows' approval prompt, which the helper's normal route needs. Options: (a) uninstall leaves the proxy running, and the person is told so on the uninstaller's last page (`--instConclusion`) and can remove it by reinstalling and using Settings; (b) if a per-machine uninstall runs with administrator rights already (not checked), the hook runs the removal in-process with no prompt (a new code path through the same `SnowflakeRemove`, tested like the others); (c) the app refuses to be uninstalled while a proxy is set up (not possible with a standard installer). I lean to (b) with (a)'s sentence as the fallback if (b) cannot be had; it is more code than the layout.
3. **Sign `midway-snowflake.exe` or not** (above). Recommendation: do not sign it, keep the pin as it is, and test Smart App Control on a real PC before the first release; if the service is blocked, the answer is a different design (the helper checks the signature and the program's unsigned hash, or the proxy is signed and the pin becomes a hash of the signed file made after signing in a later commit), not a weaker check.
4. Whether Portable.zip is published (above).

## Not done

- No Velopack, no installer, no signing; nothing here was run against a real installed copy or in a sandbox (#182, #98).
- The product name in `PuddleJumper.Elevated.exe`'s file properties and the approval prompt is the assembly name, not "Puddle Jumper", because the shared helper props set no title and a helper's project may set nothing of its own (`ElevatedHelperProjectsTests`). A shared `AssemblyTitle` for helpers would fix it (#188).
- The sentence for a refused folder (above) is now plain and says what to do, but it offers no button (#186). A beginner who runs a copy from Downloads has nothing to press: the installer is the fix, and it is not built yet.
- The install check reads every file in the install folder (up to 20,000 entries and 32 folders deep; more is refused), as the person, each time a button is pressed. On a real install that is a few dozen files; it was not timed on a real Program Files install.
- The environment: the helper no longer reads `DOTNET_ROOT`, the PATH's .NET or startup hooks. The runtime also reads `CORECLR_ENABLE_PROFILING`, `CORECLR_PROFILER`, `CORECLR_PROFILER_PATH` (a profiler is a library it loads at start) and other `DOTNET_`/`COMPlus_` settings from the environment the helper is started in. Known .NET behaviour, not tested here, and not closed (#183).
