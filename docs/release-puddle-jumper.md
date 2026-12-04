# Releasing Puddle Jumper 0.9.0

The whole job, in order, from where main is now (4 Dec 2026: the app, the helper, the install layout and the per-machine installer are built; nothing is signed or published; the installer was run in a virtual machine, not yet on a signed build or a real PC) to a published GitHub release and what follows it. The installer's own facts are in `docs\packaging-puddle-jumper.md`, which is the page to trust where the two differ. In this file, "the proxy program" means the program `midway-snowflake.exe` that does the sharing; it is a name for the owner and the programmer only. Everything the app says to a person uses one name, Puddle Jumper, and the words Start sharing, Pause sharing, Continue sharing, Switch sharing on, Remove Puddle Jumper... and Remove sharing but keep the app... (`docs\decisions.md`, 4 Dec 2026). Written for the person who approves each step. A step marked **Owner** needs that person: an approval, a decision, a download, a Windows permission prompt or a real PC. A step marked **Programmer** is code or text the project does itself; it is listed so nothing is forgotten.

Nothing in this file was run by its author: no download and no administrator step. The installer it describes was packed and read here and run in a Windows 11 evaluation virtual machine (offline, unsigned; the results are in `docs\packaging-puddle-jumper.md`, "What the virtual machine run showed"); what that run did not cover is listed there and below. Commands are exact where the repository already has the thing they call; where a version or a name is still to be chosen it is written `<LIKE THIS>`. Every state below was read from the repository or from the issue named beside it, and `gh issue view <number>` shows the issue.

## 1. Where it stands

| Part | State | Where |
|---|---|---|
| The app: main window, tray with health dot, settings, About with its mark in motion, start with Windows, one copy at a time | Built, tested, merged. Not checked on a real tray at 125/150/200 percent, with high contrast, or from a real sign-in start | #169, #170, #171, #172 (all open for those checks) |
| The proxy program (`snowflake\host`, Go, the Tor Project's proxy library v2.15.4 unchanged) | Built reproducibly; its SHA-256 is pinned in `snowflake\SHA256SUMS` and in `SnowflakeOperations.PinnedExeSha256` (the same value in both). CI rebuilds it twice and compares (`.github\workflows\snowflake.yml`). The exe itself is not tracked: `snowflake\build.ps1` makes it | #125 |
| The elevated helper (`PuddleJumper.Elevated`): one shared `Main`, five operations (set up, change settings, remove, country lists, update the sharing program), checks on who is at the other end, undo of a failed step | Built and tested without administrator rights, with fakes, pipes and Windows containers. The tests that need administrator rights passed on the development PC on 2 Dec 2026 and are run again on the release build (step 6). The environment the helper inherits is #183, which needs a decision | #165, `docs\elevated-helper.md` |
| The helper and the proxy program placed beside the app in a folder only administrators can change | **Built.** `dotnet publish -p:ReleasePublish=true` makes the layout (`PublishLayoutTests` runs it), and the per-machine MSI puts it in `C:\Program Files\PuddleJumper\current`, which the helper's folder check accepts (read from the MSI's tables; in the virtual machine the 20 installed files could be changed by administrators only and Set up worked from the installed copy; not checked on a real PC). A copy that is not installed that way (Downloads, a zip, a build folder) still stops Set up, Settings and Remove at "This copy of the app is running from a folder that is not safe for making changes to your PC", with a button for the installed copy or the download page (#186) | #177, #179, #182 |
| Installer and uninstaller | **Built, and run in a virtual machine (unsigned, offline).** `tools\PjPack` packs Velopack's `vpk` 1.2.161 output into `PuddleJumper-win.msi` (per machine, Start menu entry, no Setup.exe, no Portable.zip) and reads the MSI's tables without installing it; `tests\check.ps1 -Pack` runs it. Uninstalling from Windows removes sharing too, by a custom action `PjPack` adds to the MSI that runs the installed helper at a complete removal and not at an upgrade or repair (#222; seen in the virtual machine from Settings > Apps, with the app open, and as a quiet `/x /qn` removal: all gone, and an upgrade or repair keeps sharing), and the installer's readme page says what Puddle Jumper is and says so; a quiet removal also ends an app left open, and only that app (#226; written and tested with fakes, not yet seen in the VM). The installed app's Settings has "Remove Puddle Jumper...", which stops sharing, removes its files and then starts Windows Installer for the app, or opens the list of installed apps when it cannot find its package for certain (#193; seen in the VM: two questions only, nothing left). "Remove sharing but keep the app..." is the other button. Not signed. Still to be seen: winget's uninstall, a standard account giving an administrator's credentials, a removal while sharing serves people, signing and Smart App Control (the list is "Still not verified" in `docs\packaging-puddle-jumper.md`, "Uninstall and the proxy") | #182, #187, #98, #143 |
| Updates | None in the app. The app project references Velopack only for its install and uninstall hooks; there is no update check, update manager or update source (a test fails if one is named). Decision 2 in section 2 stays "none in 0.9.0" | #98, #143 |
| Code signing | Not done. The first release is unsigned | #98 |
| Repository | Private (`gh repo view` says PRIVATE). Public needs #97 steps 9 and 10 | #97 |
| Licence, notices, name, logo | GPL-3.0-or-later (`LICENSE`); notices for what ships (checked again against the release build, step 9); name decided; logo set in `assets\logo-pj` | #96, #176, #173 |
| Claims check (the #89 gate, for this app) | Run once, 29 findings: the fixes are on main. Finding 26 (the names Windows shows for the proxy) waits for a decision. Run again on the release build (step 9) | #181 |
| Country lists (Tor's GeoIP files) | **Shipped.** A pair from a verified Tor Expert Bundle is in `assets\geoip`, pinned in its `SHA256SUMS`; the app says where connections came from when the proxy counts them (`docs\geoip-lists.md`). The files inside the built MSI have not been looked at | #178, #184 |
| Masked log of what the helper did | Built: the support log, with no folders, account names, computer names or addresses in it, and a switch that keeps no logs | #180, #202 |

## 2. Decisions to make first

These change the later steps, so take them before the packaging work starts.

1. **Where the app, the helper and the proxy program live.** The app refuses to start the helper unless the helper's folder and every folder above it can be changed only by administrators and contain no link (`AdminOnly.CheckChain`, `ElevatedLauncher.cs`). Velopack's usual install is per user, into the person's own profile, which the person can change, so that check would always fail. Two ways out (**decided and built: A**, #182):
   - **A. A per-machine install into Program Files** (Velopack documents `--msi --instLocation PerMachine`, quoted in #143). One administrator approval at install. Recommended: it needs no new elevated code, and the helper's check passes as built.
   - **B. A per-user install plus a first-run step that copies the helper and the proxy program into an administrator-only folder** through one more elevated operation. More code in the one process that runs as administrator; not recommended for a first release.
2. **Updates in 0.9.0.** Recommended, and what is built: none. The person downloads the next release and installs it over this one (the MSI removes the older version first and refuses to go back to an older one; read from its tables, and seen in the virtual machine between test builds, not from a published release). That keeps the privacy statement short (the app then talks to nothing but this PC; see `docs\release-notes-puddle-jumper-0.9.0.md`) and needs no switch in Settings (#98 asks for one the moment an update check exists). Decide yes or no; the notes and the listing say whichever is chosen.
3. **Country lists in 0.9.0.** **Decided and built** (2 Dec 2026, `docs\decisions.md`): they ship inside the install, unchanged, under CC BY-SA 4.0.
4. **Where the live proxy run happens** (step 8). The development PC runs a Tor bridge, and every visitor sees the address a proxy runs from. The same choice was made for Midway's live test in #125 (accepted on that PC, briefly). Say yes to that again, or name another PC.
5. **Windows still names the proxy "Midway"** (service `MidwaySnowflake`, "Midway Snowflake proxy", a folder `ProgramData\Midway\Snowflake`, and Midway as the program's company and product in its file properties). Finding 26 of #181. Either rename to something neutral now (and keep reading the old names so an installed proxy is still found) or leave it and let the release notes say so; they do.
6. **A first-run text** before the first Set up (finding 13 of #181). **Decided and built:** Set up first says what is shared and with whom, the starting numbers and that it starts with Windows, and Cancel changes nothing.

## 3. The order

### Step 1. Fix the claims audit (#181) and the two code faults it found. Programmer.
The fixes are on main, findings 1, 9, 12, 19 and 20 among them (the comments on #181 have a line for each). Left: finding 26, which waits for a decision. Done when #181 is closed with a line per finding saying fixed, or answered and why.

### Step 2. Packaging. Done by the programmer (#182); the installer was run once in a virtual machine.
The owner approved Velopack and `vpk`, both at 1.2.161 (MIT; notices in `THIRD-PARTY-NOTICES.md`, including the Rust crates inside Velopack's programs, #199). The app project references `Velopack` for its startup hooks only; `vpk` is a local tool pinned in `.config\dotnet-tools.json`. The app and the helper are published self-contained into one folder with the proxy program and the licences. From the repository root:

```powershell
dotnet tool restore
dotnet publish src\PuddleJumper.App -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$PWD\dist\PuddleJumper\artifacts" -o dist\PuddleJumper\publish
dotnet run -c Release --project tools\PjPack -- pack
```

(On this PC `dotnet` is the user-level SDK, `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe`.) The release file is `dist\PuddleJumper\releases\PuddleJumper-win.msi`. Both programs carry Company "SGC Labs", Product "Puddle Jumper" and the version in `Directory.Build.props` (#188). Windows' approval prompt for the unsigned helper shows its file name, `PuddleJumper.Elevated.exe`, and "Publisher: Unknown" (seen in the virtual machine); a better name comes with signing (#98). What `PjPack` checks, what the MSI does, why there is no Setup.exe or Portable.zip, and the options it gives `vpk` are in `docs\packaging-puddle-jumper.md`.

Still to do from this step, by the owner: put the signed release build on a clean Windows Sandbox or VM and run what the first run did not cover (step 7 in `docs\packaging-puddle-jumper.md` is the list). Signing is step 14 and #98.

### Step 3. Build the proxy program and check the pin. Programmer, or Owner on a PC with Go's download allowed.
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1 -Check
```
This downloads Go 1.27.4 from go.dev if it is not already in `.build\snowflake\dl`, fetches the pinned modules (go.dev, proxy.golang.org and sum.golang.org only), builds twice and fails unless both builds, the notices file and the library's licence match `snowflake\SHA256SUMS` and `snowflake\LICENSE-snowflake.txt`. Then confirm `SnowflakeOperations.PinnedExeSha256` equals the first line of `snowflake\SHA256SUMS`. Include `snowflake\THIRD-PARTY-NOTICES.txt` beside the program in the install (the notices file says the proxy's notices ship there).

From the second release on: an upgrade never changes the proxy program already sharing on a PC (#233, `docs\packaging-puddle-jumper.md`, "An upgrade and the sharing program"). If `SnowflakeOperations.PinnedExeSha256` is not the previous release's (`git show puddle-jumper-v<PREVIOUS>:src/PuddleJumper.Core/SnowflakeOperations.cs`), the release notes must say what changed in the proxy program, that the change applies only after **Update sharing** in Settings is pressed, and what does not work until then. Whether or not the pin changed, check "The rule it sets for every later release" in that section: the settings file this release writes and the status page it reads must still work with every program that may still be in use: the pin of every earlier release (`git log -p -- src/PuddleJumper.Core/SnowflakeOperations.cs`, the `PinnedExeSha256` lines) and the one Midway installs (`$script:SnowflakeSha256` in `tools\MidwaySnowflake.ps1`), or Settings must refuse such a change while an update waits. 0.9.0 is the first release, so for it there is nothing to compare.

### Step 4. The routine check. Programmer.
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1
```
Builds with warnings as errors, runs every test, starts the real app, checks it stays up for 6 seconds and that a second copy exits by itself. Must print only PASS.

### Step 5. The country lists. Done (#178).
The pair is in `assets\geoip` and pinned; `docs\geoip-lists.md` says where it came from, how it was verified and how to refresh it, and `geoip-freshness.yml` checks its age every month. Before the release, look inside the built MSI: both files are there and their SHA-256 values are the pinned ones.

### Step 6. The administrator-only tests. Owner (one Windows permission prompt).
```powershell
sc.exe query MidwaySnowflake
powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-ElevatedTests.ps1
```
Do the first command first: it must say the service does not exist (error 1060). If a proxy service is on the PC, or the run is in a container, the lifecycle test is skipped and the results say "Skipped" with the reason (finding 11 of #181, fixed): a run with that line has not covered the lifecycle. The program must be built first (step 3): `SnowflakeLifecycleWindowsTests` looks for `snowflake\midway-snowflake.exe` and, without it, is skipped with that reason.

What the run does to the PC: scratch folders under the profile and under ProgramData, a randomly named event log source, and, in the lifecycle test, a throwaway service called `MidwayTest<random>` with the real proxy program, for a minute or two, which contacts the Tor Project's servers while it runs; it never touches tor or a real proxy and puts everything back. The results are in `tests\elevated-results.txt` (not committed). Needed: every line Passed, and the lifecycle test's setup, settings change, country-list update and removal all done. Failures go to #165 and #178 with the output.

The Windows-container route, which needs no administrator step and was used for the registry, folder and management-interface code, is `pwsh tests\Run-InContainer.ps1 -Filter <NAME>`; it cannot run the lifecycle test (the program does not start as a service in a container, cause not confirmed).

### Step 7. Real-PC checks of the app. Owner, with the MSI from step 2 installed.
Each is a "Not verified" line from the issues. Tick each only after looking at it.
- **Tray at 125, 150 and 200 percent** (and 100): the icon is sharp at each, on a dark and a light taskbar, for each health shape: circle (working), ring (paused), triangle (warning), diamond (a problem). Settings, System, Display, Scale. #170.
- **High contrast switched while running**: the tray icon changes to its one-colour version without restarting; then each window (main, settings, about, progress, "Set up Puddle Jumper?", and the question window with any of its questions, such as "Save the change?" or a removal's) read in high contrast, which has not been looked at (#169, #172). Left Alt, left Shift and Print Screen turn it on and off.
- **A real sign-in start**: tick "Start when I sign in to Windows" in the tray menu, sign out and in, and see only the tray icon, no window. Then untick it and sign out and in again: nothing starts. Also switch it off in Windows' Startup apps and see that the menu shows it off. #170.
- **Screen reader**: the tray menu item for starting with Windows should be heard as on or off (finding 28 of #181), and the main window's headline and line are heard when they change.
- **The About window's cost**: `tools\AboutCpu` measures Midway's About window only (it uses Midway.App). A Puddle Jumper version is a Programmer task; the goal is the same cost as Midway's (#172, #136).
- **A standard Windows account**: Set up from an administrator account (Windows asks only for a yes) should work. From a standard account the app says so before Windows asks anything: "This Windows account is not an administrator, so it cannot approve this. Sign in to an administrator account and try again. Nothing was changed." (`ElevatedLauncher.NeedsAdministrator`, from `WindowsElevation.CanApproveItself`; `docs\elevated-helper.md`, section Starting it; finding 19 of #181). The virtual machine run saw a standard account refused politely (`docs\packaging-puddle-jumper.md`); a standard account that gives an administrator's password to the installer was not tried. Record what the person sees and decide whether the release notes line is enough.

### Step 8. The live proxy run. Owner, on the PC chosen in decision 4.
From the installed copy, press Set up: first the question about Tor if Tor is set up on this PC and is a bridge or cannot be read, then the window "Set up Puddle Jumper?", where Set up is pressed again, then Windows' permission prompt, with the progress window behind it. Then, in this order, writing down what is seen (the words are the main window's, `SnowflakeSummary`):
1. "Starting up" turns to "Ready to share" (up to a few minutes: Puddle Jumper tests its network first) and, after some time, "Helping N people" ("Helping 1 person" for one). #125's live test had 6 sessions in 8 minutes.
2. The network type (finding 1 of #181): under Learn more, "Ready to share" and "Helping N people" say what the proxy found. Before the first answer, and after a test that failed, it says "Puddle Jumper does not know yet what your network allows." Once the test has answered it must say "Your network does not limit who can connect." or, for a stricter router, show the line "Your network limits who you can help." with "This is normal, not a fault." under Learn more. Write down which, and whether it stays at not knowing.
3. Pause sharing: visitors are dropped and the window says "Paused"; Continue sharing: "Starting up", then helping again after the 3 minute wait the host keeps between runs (`docs\proxy-host-facts.md`).
4. Settings: change people at once (the question "Save the change?" says anyone using it is disconnected; saved; proxy back in a few minutes), the monthly limit and its day, pausing on battery (shown only on a PC that has a battery), and a speed limit. For the speed limit, watch the proxy program's network use in Task Manager while a visitor is connected: **whether Windows' policy holds its UDP traffic has never been measured** (#125) and the settings text must not promise it until it has been.
5. Close the window to the tray; sharing carries on; the tray tooltip follows it; minimise the window instead and see that the tray still follows it (finding 9).
6. Restart Windows with the proxy paused: it runs again afterwards (`host.go` keeps a pause in memory only; finding 17).
7. Remove sharing but keep the app...: afterwards `sc.exe query MidwaySnowflake` says 1060; the folder `ProgramData\Midway\Snowflake` is gone, and the folder `ProgramData\Midway` too if nothing else is in it; `Get-NetQosPolicy -Name Midway-MidwaySnowflake` finds nothing; and tor's own service is as it was (never restart a real bridge for this check).
8. Set up again, then Remove Puddle Jumper...: sharing goes as in 7, Windows asks permission, and the app, its Start menu entry and `Program Files\PuddleJumper` are gone (the list in `docs\packaging-puddle-jumper.md`, "What the owner still must do to publish", step 7). Never run this on the development PC: it is for the VM.

### Step 9. Re-run the claims check on the release build, then freeze the words. Programmer, reviewed by a second reader.
`docs\release-notes-puddle-jumper-0.9.0.md` and `docs\puddle-jumper-store-listing.md` are drafts: each sentence has its source in the table at the end of each file. Re-read every line against the tagged commit, change what the steps above changed, delete any `[to check]` marker only when its check was done, and add the real SHA-256 values. The README (`src\PuddleJumper.App\README.md`) says "Early development. Not released.": change it in the release commit. #89 was the gate for Midway's own release; its comment shows the method (readers per area, each finding then challenged by a second reader). Close the gate for this app on #181 with the same kind of note.

### Step 10. Going public. Owner. #97 steps 9 and 10.
1. Re-run `tools\Test-PersonalData.ps1` over every commit and every issue and pull request text (#97 step 8 did this on 1 Dec 2026; there are newer commits and issues).
2. Make the repository public: GitHub, Settings, General, Danger Zone, Change visibility; or `gh repo edit sgc-labs/Midway --visibility public --accept-visibility-change-consequences`. This cannot be taken back in the sense that matters: every file and commit is then public for good.
3. Straight after, a ruleset on `main` that blocks force pushes and deletion and requires signed commits (rulesets are free on public repositories). #97 step 10 has the reasons for not requiring pull requests or checks yet.
4. Switch on private vulnerability reporting (`SECURITY.md` sends reports there), then in `docs\for-it-departments.md` take out the sentence that says private reporting and the public issues are not open yet, and the words "Nothing has been released" once the release is out.

### Step 11. The privacy policy. Programmer writes, Owner approves. #98.
`PRIVACY.md` at the repository root (a stable address, #143). The draft in `probes\privacy` (local, ignored) is about Midway; Puddle Jumper needs its own section from `docs\release-notes-puddle-jumper-0.9.0.md`, "What it shares": the Tor Project's broker, network check and Snowflake server, and the Google and BlackBerry STUN servers, all contacted by the proxy program; nothing contacted by the app itself except links the person clicks. If decision 2 is "updates", add the update check and its switch.

### Step 12. The CI release build. Programmer. #98.
`.github\workflows` has `build.yml` and `snowflake.yml`; there is no release workflow. SignPath needs the release to be built by GitHub Actions from the repository and submitted for signing; the first release (this one) ships unsigned, which is also SignPath's own condition ("already released in the form to be signed", #98). Build this release on GitHub's runners all the same so it matches what will be signed, and attach artifact attestations (public repositories only).

### Step 13. Tag and publish. Owner approves; Programmer prepares.
Tags are prefixed per app (#143, #80); `puddle-jumper-v0.9.0` is proposed, say if not. The tag is signed (#60, #97).
```powershell
git tag -s puddle-jumper-v0.9.0 -m "Puddle Jumper 0.9.0"
git push origin puddle-jumper-v0.9.0
gh release create puddle-jumper-v0.9.0 --prerelease --title "Puddle Jumper 0.9.0" --notes-file docs\release-notes-puddle-jumper-0.9.0.md dist\PuddleJumper\releases\PuddleJumper-win.msi SHA256SUMS.txt LICENSE THIRD-PARTY-NOTICES.md
```
The MSI is the only installer file published: not Setup.exe (it installs per user, where the helper refuses to run), not Portable.zip, not the package or feed files. `SHA256SUMS.txt` is made after the last file is final: `Get-FileHash -Algorithm SHA256 <each file>`, one line each, and the values are pasted into the notes. Assets are never replaced once published; a fix is a new version (#143). The notes must say the release is not signed and what Windows will show (SmartScreen's "Windows protected your PC", More info, Run anyway; Smart App Control blocks unsigned programs and offers no exception: #98); test that with a downloaded copy first, so Windows' mark of the web is on it (#60).

### Step 14. After the release. Owner.
1. **Signing** (#98): apply at signpath.org/apply once a release exists in the form to be signed and the repository is public with two-factor on for everyone (it is on). Windows will then show the publisher as SignPath Foundation. The MSI is signed after packing (or by `vpk`), with `--signExclude` for the proxy program and Microsoft's five native files; the spike on Velopack's own programs (#98) decides whether `Update.exe` and the launcher are signed too (`docs\packaging-puddle-jumper.md`, "Signing").
2. **Where it is listed** (#143): GitHub Releases only until a release is signed. After the first signed release: winget, AlternativeTo, the awesome-tor list ("Pluggable transports"), and an offer to the Tor Project on snowflake#40256 once all three apps are finished, published and signed (the decision in #125). Not the Microsoft Store for this app (it runs a Windows service; #143). Each listing says the app is not made or endorsed by the Tor Project. `docs\puddle-jumper-store-listing.md` is the text.
3. **Next version**: the checklist in `.github\RELEASE_CHECKLIST.md` is Midway's; this file is its counterpart for this app and is kept up to date by whoever ships.

## 4. If something fails
- **The administrator tests fail**: do not release. Open or comment on #165 with the failing lines; none of them touches the real bridge.
- **The pinned program's hash differs**: the build is not the pinned one. Do not change the pin to make it pass; find out why (Go version, module versions, line endings, a changed `snowflake\host` file), as `snowflake\build.ps1` says.
- **Set up stops with "This copy of the app is running from a folder that is not safe for making changes to your PC"**: the copy is not installed into an administrator-only folder (decision 1: the MSI installs into Program Files; a copy run from Downloads, a zip or a build folder is refused). It is not a bug in the helper.
- **A person is left with Puddle Jumper half set up**: press Remove sharing but keep the app... (or Remove Puddle Jumper...) again. It checks each part and finishes what is left (`docs\elevated-helper.md`, irreversible steps). If removing cannot run, the parts are the service `MidwaySnowflake`, its event log source, the policy `Midway-MidwaySnowflake`, and the folder `ProgramData\Midway\Snowflake`.
