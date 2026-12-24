# Releasing Puddle Jumper

The whole job, in order, from `main` to a published release and what follows it. The installer's own facts are in [the packaging page](packaging-puddle-jumper.md); where the two differ, trust that one. This page calls `sgc-snowflake.exe`, the program that does the sharing, the proxy program.

- Every version before 1.0.0 is a pre-release. Releases are not signed until the SignPath Foundation accepts the project, and none waits for it (`docs\decisions.md`).
- The one download is `PuddleJumperSetup-<version>.exe`. The MSI alone is never published: it would install without the setup window, its checks and its words.
- Every published version gets a new number, never only a new suffix: an MSI's version is three numbers, and it installs only over a lower one.
- **Releases are immutable.** Once published, a release's files cannot be added to or replaced, and its tag cannot be moved or deleted. A fix is a new version.

## 1. Build the proxy program and check its pin

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1 -Check
```

This fetches the pinned Go and modules (go.dev, proxy.golang.org and sum.golang.org only), builds twice, and fails unless both builds, the notices and the licence match `snowflake\SHA256SUMS`. `SnowflakeOperations.PinnedExeSha256` must equal that file's first line. If the hash differs, find out why; never change the pin to make it pass.

If `SnowflakeOperations.PinnedExeSha256` is not the previous release's, the release notes must say what changed in the proxy program, and that sharing which is on stops for a moment during the update.

Whether or not it changed, check "The rule it sets for every later release" in the packaging page. An update that could not replace the program leaves the old one in use, so the settings file, the status page and `data\state.json` must still work with:

- the pin of every earlier release (`git log -p -- src/PuddleJumper.Core/SnowflakeOperations.cs`);
- the one Chappa'ai installs.

## 2. Run the checks

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1 -Ps -Publish
```

It must print only PASS.

Then the tests that need an administrator, in a throwaway virtual machine or on a spare PC, with one Windows permission prompt:

```powershell
sc.exe query SgcSnowflake
powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-ElevatedTests.ps1
```

- The first command must say the service does not exist (error 1060). With sharing on that PC, or without the proxy program from step 1, the lifecycle test is skipped, and a run that says "Skipped" for it has not covered it.
- The lifecycle test makes a throwaway service with the real proxy program for a minute or two, which contacts the Tor Project's servers. It never touches Tor or real sharing, and puts everything back.
- Results are in `tests\elevated-results.txt` (not committed). Any failure stops the release and goes in an issue.

## 3. Freeze the words

- **The notes** (`docs\release-notes-puddle-jumper-<version>.md`) and the listing (`docs\puddle-jumper-store-listing.md`): read every line again against the commit to be tagged. Take a `[to check]` mark out only when its check was done. A second reader checks each claim.
- **`CHANGELOG.md`**: one line of about twelve words for each change a person can see, with no second sentence and no reason why, under **Added**, **Changed** and **Fixed**, newest version first. **Highlights** only for a big change. The entry goes in before the audit, and the date once it is published (`ChangelogTests`). The app shows a version's **Added** lines in About, and offers them after an update.
- **`PRIVACY.md`** must name everything the app and the proxy program contact. The app itself asks only GitHub: for its list of releases, for a newer release's hashes, and for its own update when someone presses Update; `AppDownloadsOnlyItsOwnUpdateAndOnlyAfterAClick` fails if another is added.
- **The country lists**: `geoip-freshness.yml` checks their age every month. `docs\geoip-lists.md` says how to take a newer pair.

Only the version lines may change after the release audit. Anything else a page needs goes in before it.

## 4. The release audit, then the version

The audit, as `lib\sgc-shared\AGENTS.md`, section 7, says. No version change or final build before it passes.

Then change the version in `Directory.Build.props`, and nothing else. Run the checks of step 2 again on that commit, and push it.

## 5. Build the setup program

Before:

1. `git status --porcelain --ignore-submodules=none` prints nothing, `git rev-parse HEAD` is the commit to be released, and `git submodule status` shows no `+` or `-`.
2. Open a new PowerShell window for the build. It has no variable whose name starts with `Pj`, `NuGet`, `Restore` or `MSBuild`, and no `GITHUB_ACTIONS`: `Get-ChildItem env:Pj*, env:NuGet*, env:Restore*, env:MSBuild*, env:GITHUB_ACTIONS -ErrorAction SilentlyContinue` prints nothing.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File lib\sgc-shared\src\Sgc.Launcher\build.ps1 -Check
if (Test-Path dist\PuddleJumper\publish) { Remove-Item -Recurse -Force dist\PuddleJumper\publish }
if (Test-Path dist\PuddleJumper\artifacts) { Remove-Item -Recurse -Force dist\PuddleJumper\artifacts }
dotnet publish src\PuddleJumper.App -c Release -p:ReleasePublish=true -p:RestoreLockedMode=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$PWD\dist\PuddleJumper\artifacts" -o dist\PuddleJumper\publish
dotnet run -c Release --project tools\PjPack -- pack
```

The first line builds the elevated launcher twice with the pinned Go, and the publish refuses any other. The two folders must start empty. `PjPack` builds the MSI and the setup program, reads both back and refuses anything that is not as the packaging page says. The result is `dist\PuddleJumper\releases\PuddleJumperSetup-<version>.exe`.

After: do step 1 of this list again. Write down the commit and the setup program's SHA-256, and give the installer test that commit (`-Commit`).

The setup program has not been shown to be reproducible. So the file that is tested is the file that is published: build it once.

## 6. Test the installer

**On GitHub's machine first** (#310). Run the Installer workflow by hand on the commit to be released. It takes minutes, and shows a silent install, repair, update or removal that is broken.

The installer test in the virtual machines, on that exact file: install, repair, upgrade and removal (`lib\sgc-shared\docs\installer-lifecycle.md`). It writes the record the release gate asks for. What it does not cover is in the packaging page.

## 7. Look at the app on a real PC

With that setup program installed. `docs\dev\manual-checks.md` has the full list; these are the ones a release waits for.

- **Tray at 100, 125, 150 and 200 percent**: the icon is sharp on a dark and a light taskbar, in each health shape: circle, ring, triangle, diamond.
- **High contrast switched while running**: the tray icon changes to its one-colour version without a restart. Read each window in it too: main, Settings, About, progress, and the question window with any of its questions, such as "Lower how many people at once?".
- **A real sign-in start**: after the first Start sharing, "Open Puddle Jumper when I sign in to Windows" is on in Settings. Sign out and in: only the tray icon shows. Turn it off, and nothing starts.
- **Screen reader**: the main window's headline and line are heard when they change, and that switch is heard as on or off.
- **A standard Windows account**: Start sharing and Stop sharing work, and Windows asks nothing. Where part of sharing is missing, there is no button, and the window says "An administrator of this PC has to start it."

## 8. Share for real

From the installed copy. The words are the main window's (`SnowflakeSummary`).

1. Press Start sharing. If this PC has a Tor bridge, or Tor that cannot be read, the question about Tor comes first. "Starting up" turns to "Sharing" within a few minutes, and to "Helping N people now" when someone connects.
2. On a stricter router both show "Your network limits who you can help.", with "Most home routers do this. You can still help some people, and nothing needs changing." under Learn more. An open network, and one not tested yet, show no such line. In every case the sentence about a VPN follows under Learn more. Read it at a larger text size too.
3. Stop sharing: the window says "Stopped". Start sharing: it helps again after the 3 minutes the host keeps between runs.
4. In Settings, lower people at once: a question comes first. Raise it while someone is connected: no question, and they stay connected. Then try the monthly limit, pausing on battery, and a speed limit. The sharing program holds the speed limit itself, and many very small messages can go past it, so no page may promise an exact speed. On a PC updated with a limit set, `Get-NetQosPolicy -Name SgcLabs-SgcSnowflake` finds nothing afterwards, and Settings still shows the limit (on Windows Home: no limit).
5. Close the window. Sharing carries on, and the tray icon follows it.
6. Restart Windows with sharing stopped. It is still stopped.
7. In a virtual machine only: remove Puddle Jumper. `sc.exe query SgcSnowflake` says 1060, `ProgramData\SGC Labs\Snowflake` is gone, `Get-NetQosPolicy -Name SgcLabs-SgcSnowflake` finds nothing, and the app, its Start menu entry and `Program Files\PuddleJumper` are gone.

Never restart a real Tor bridge or relay for these checks.

## 9. The release gate

`lib\sgc-shared\tools\Test-ReleaseGate.ps1` asks for both: the release audit, and the installer test's record for this very setup program. No tag or release before it passes.

## 10. The checksums and Defender

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -Command "& .\tools\Get-ReleaseSums.ps1 -Setup dist\PuddleJumper\releases\PuddleJumperSetup-0.9.3.exe -Also LICENSE,THIRD-PARTY-NOTICES.md -Out dist\PuddleJumper\SHA256SUMS.txt"
```

The script takes each file out of the setup program itself, without installing it, so the list is of what the setup program puts on a PC:

- the setup program;
- the five programs in it: `PuddleJumper.App.exe`, `PuddleJumper.Elevated.exe`, `PuddleJumper.Elevated.Helper.exe`, `sgc-snowflake.exe` and `PuddleJumper.Setup.exe`;
- our .dll files beside the app and the helper: `PuddleJumper.App.dll`, `PuddleJumper.Core.dll`, `PuddleJumper.Elevated.dll`, `Sgc.Core.dll` and `Sgc.Shell.dll`;
- the two beside the setup window: `setup-window/Sgc.Setup.dll` and `setup-window/Sgc.Shell.dll` (the .NET Framework 4.8 build, not the app's);
- the licence and the notices.

The tray icon library's three .dll files are not ours and are not listed.

**Microsoft Defender checks everything first** (`tools\Test-Defender.ps1`). The script refuses unless Defender is the PC's antivirus and set as on a home PC, updates it, then runs `MpCmdRun -Scan -ScanType 3 -File <path> -DisableRemediation` on the setup program and all that came out of it. A detection, or a check that could not be made, writes no list and stops the release. The record is `PuddleJumperSetup-<version>-defender.txt` in the releases folder; it is kept, not published. A detection goes in #3.

The setup program's value goes into the copy of the text that is published (step 11), never into the notes: they may not change after the audit.

## 11. Tag and publish

**Before the tag:** every file is made, Defender has checked the setup program and all that came out of it (step 10), the gate has passed (step 9), and the page's text is ready (below).

**Between the tag and the publish:** only what needs the files GitHub gives back. They are compared with `SHA256SUMS.txt`, and step 12 is done with them.

From the moment the tag is pushed, GitHub's feed lists it, and every copy since 0.9.1 can say that version is out. Nobody can move or delete the tag. So go from the tag to the published release in one sitting; if that fails, the way out is the next version.

First cut the page's text out of the notes. Only the lines between the two rules are published:

```powershell
$lines = Get-Content -Encoding UTF8 docs\release-notes-puddle-jumper-0.9.3.md
$rules = @(0..($lines.Count - 1) | Where-Object { $lines[$_] -eq '---' })
[System.IO.File]::WriteAllLines((Join-Path $PWD 'dist\PuddleJumper\release-text-0.9.3.md'), $lines[($rules[0] + 1)..($rules[1] - 1)])
```

Open that file, put the setup program's SHA-256 in its place, and check it. It says the release is not signed and what Windows will show: "Windows protected your PC", then More info and Run anyway. Smart App Control blocks unsigned programs and offers no exception.

Then, on the pushed `main` commit:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File lib\sgc-shared\tools\Start-ReleaseAttestation.ps1 -Repo . -Installer dist\PuddleJumper\releases\PuddleJumperSetup-0.9.3.exe
git tag -s puddle-jumper-v0.9.3 -m "Puddle Jumper 0.9.3"
git push origin puddle-jumper-v0.9.3
gh release create puddle-jumper-v0.9.3 --draft --prerelease --title "Puddle Jumper 0.9.3" --notes-file dist\PuddleJumper\release-text-0.9.3.md dist\PuddleJumper\releases\PuddleJumperSetup-0.9.3.exe dist\PuddleJumper\SHA256SUMS.txt LICENSE THIRD-PARTY-NOTICES.md
gh release download puddle-jumper-v0.9.3 --dir dist\PuddleJumper\draft-check
gh release edit puddle-jumper-v0.9.3 --draft=false
gh release verify puddle-jumper-v0.9.3
gh release verify-asset puddle-jumper-v0.9.3 dist\PuddleJumper\draft-check\PuddleJumperSetup-0.9.3.exe
```

- The first line runs the whole local gate, then starts the `audit` check on GitHub that the tag rule asks for. Never start that workflow by hand: such a run is not accepted.
- Stop after the download: compare every file with `SHA256SUMS.txt`, and do step 12. Then publish.
- The app updates itself only from a release that has `SHA256SUMS.txt`, with the setup program in it by name.
- The last two lines check the published release, and that a downloaded file is the one in it.

## 12. Check the draft's files

With the draft's downloaded files, the first two in the Windows 11 virtual machine:

1. `powershell -NoProfile -ExecutionPolicy Bypass -Command "& .\tools\Test-Defender.ps1 -Path <folder> -Out <record>"`.
2. Install, share, change a setting and remove, with real-time protection on and Windows' mark of the web on the file.
3. On the PC that has `VT_API_KEY`, never in the virtual machine: `powershell -NoProfile -ExecutionPolicy Bypass -Command "& .\tools\Invoke-VirusTotal.ps1 -Path <the setup program, its programs and our .dll files> -Version <version> -Comment -Rescan -Out vt.md"`. Only release files go there: VirusTotal shares every upload with the security companies.

The table goes in #3. For each company that flags a file, a false-positive report with the release link is drafted the same day, and so is Microsoft's file submission as a software developer. Nothing is sent without the Product Owner's yes. Detections go by file hash, so every release needs this again.

## 13. After the release

**Every public page, in the same piece of work.** A public page describes what is on the Releases page, not unreleased work. Read each again: `README.md` (version, file name, the Windows it works on, how to update), `src\PuddleJumper.App\README.md`, `SECURITY.md`, `CONTRIBUTING.md`, `THIRD-PARTY-NOTICES.md`, `docs\for-it-departments.md`, the shared library's `README.md` and notices, and the organisation's profile page. The 0.8.0 beta's page stays as published: its line "To update, install the next version over this one." is still true.

**Signing**, once SignPath accepts the project. It needs a build made by GitHub Actions, so the release workflow and its attestations come with it.
- The order is WiX's: the setup window and the MSI are signed before the setup program is built. Then its engine is taken out (`wix burn detach`), signed and put back (`wix burn reattach`), and the whole setup program is signed last. Whether SignPath signs a WiX setup program is to ask with the application (#110).
- With the programs go our own `PuddleJumper.App.dll`, `PuddleJumper.Core.dll`, `PuddleJumper.Elevated.dll`, `Sgc.Core.dll`, `Sgc.Shell.dll` and the setup window's `Sgc.Setup.dll`, and the tray icon library's `H.NotifyIcon.dll`, `H.NotifyIcon.Wpf.dll` and `H.GeneratedIcons.System.Drawing.dll`. Microsoft's files are signed already.
- The app, the launcher and the helper are not signed until #13 is decided (`lib\sgc-shared\docs\elevated-helper.md`, "Gaps that remain").

**Where it is listed.** GitHub Releases only until 1.0.0. Then winget, AlternativeTo and the awesome-tor list, each saying the app is not made or endorsed by the Tor Project. Not the Microsoft Store: the app runs a Windows service. The text is `docs\puddle-jumper-store-listing.md`. Before the winget request, in the Windows 11 virtual machine, `winget install --manifest <folder>` and `winget uninstall --id SGCLabs.PuddleJumper --silent` must both exit 0 and leave nothing (#9).

## If something fails

- **"This copy of the app is running from a folder that is not safe for making changes to your PC"**: the copy was not installed by the setup program (Downloads, a zip, a build folder). It is not a fault in the helper.
- **Sharing is half set up**: an administrator's Start sharing puts right what is missing, or a removal finishes what is left. If neither can run, the parts are the service `SgcSnowflake`, its event log source, the policy `SgcLabs-SgcSnowflake` and the folder `ProgramData\SGC Labs\Snowflake`.

## If a release is bad

1. **Say so on its release page the same day**, above everything else: what goes wrong, and the steps below. Put `(withdrawn)` in its title: the app from 0.9.3 on then stops offering it, and a copy that has it says so in About. A published release's title and notes can still be changed; its files cannot. A security fault goes in a private advisory first, and the page says only what to do.
2. **Publish the fix as a new version.** It installs over the bad one and keeps the settings.
3. **Point the public pages that name the bad version at the one to use** until then.

What a person does to go back, for the release page:

> 1. Open Windows Settings, then Apps, then Installed apps (Windows 10: Apps & features), and uninstall Puddle Jumper.
> 2. Download the version before from its release page, and install it.
> 3. Press Start sharing.
>
> Your settings and numbers are not kept.

- The bad version has to be uninstalled first: setup never installs an older version over a newer one.
- Tested in the Windows 10 and Windows 11 test machines, from a build of 0.9.2 back to the published 0.9.1, with limits set, once while sharing and once stopped: the removal left nothing behind, and 0.9.1 then shared, with its own standard limits.
- The older version goes on saying that the bad one is out, until the fix is.

**Taking a release down is the Product Owner's decision.** GitHub lets a published release be deleted, but its version number can then never be used again, and it stays on every PC that has it.
