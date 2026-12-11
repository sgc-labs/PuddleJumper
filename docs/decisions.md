# Decisions

Puddle Jumper's own design and architecture decisions, newest first. The family's are in `lib/sgc-shared/docs/decisions.md`. Each says what was decided, by whom, and why. A decision here is changed only by a newer one above it.

## 12 Dec 2026

**Puddle Jumper takes the shared audit check, and the release starts it before the tag** (developer, for #149; the design and its proof are in `lib/sgc-shared/docs/decisions.md`, 12 Dec 2026, sgc-labs/sgc-shared#79). `.github/workflows/audit.yml` and `tests/Test-AuditAttestation.ps1` are kept in step with the library by `tools/Sync-Shared.ps1`; the scripts are used from `lib/sgc-shared/tools`. Step 13 of `docs/release-puddle-jumper.md` runs `Start-ReleaseAttestation.ps1` before `git tag`: it runs the whole local gate and only then starts the workflow, whose one job is named `audit`. No ruleset is turned on by this change. The tag ruleset (`refs/tags/puddle-jumper-v*`, the check pinned to GitHub Actions) is added later, after the first run has been read on a real commit, and is the Product Owner's to approve.

## 10 Dec 2026

**Windows 10 22H2 stays, and the pages say plainly that Microsoft and .NET no longer support Windows 10 Home and Pro** (Product Owner, 10 Dec 2026, confirming the 7 Dec decision to keep Windows 10; sgc-labs/sgc-shared#68). .NET 10's and .NET 11's lists of supported Windows name for Windows 10 only 21H2 Enterprise and IoT, 1809 Enterprise and 1607 Enterprise (dotnet/core `release-notes/10.0/` and `11.0/supported-os.md`, read 10 Dec 2026), because Windows 10 22H2 left Microsoft's support on 14 Oct 2025; the move to .NET 11 changed nothing for Windows 10. Puddle Jumper was installed, set up and restarted on Windows 10 22H2 in a virtual machine (#16). The fix is wording only: the 0.9.0 release notes, the listing text and the IT page say it was tested on Windows 10 22H2 in a virtual machine, and that Microsoft ended support for Windows 10 Home and Pro in October 2025, so the .NET it is built on does not support them. They never say Windows 10 is supported. No check is added to the setup: it would turn away PCs that run it, and no tested failure asks for one.

**The MSI closes an open copy of the app before its files are replaced or removed, with WiX's `util:CloseApplication`** (developer, for #139; approved by the Product Owner on 10 Dec 2026, below). In the VM run for #138, an open copy of the beta was not closed and kept running, though the setup window says "Puddle Jumper closes while it updates". There were two causes:
- Burn passed on Windows Installer's old files-in-use message, and the family's setup window answers it with OK, so nothing was closed.
- The app's window hides to the tray, so nothing a person sees asks for it.

What was chosen (`installer/Package.wxs`, `WixToolset.Util.wixext` 7.0.1, the same WiX release and licence as the rest):
- **What it does.** One `CloseApplication` row for `PuddleJumper.App.exe` with `EndSessionMessage`, `TerminateProcess`, a 5 second `Timeout` and no `RebootPrompt`.
- **The ask.** Its immediate action sends `WM_QUERYENDSESSION` with `ENDSESSION_CLOSEAPP`, then `WM_ENDSESSION`, to each copy's top-level windows on the installing person's desktop, each send allowed up to 5 seconds, then gives the asked copies up to 5 seconds to end. A hung copy can hold it longer; with no copy open there is no wait; a run as the system reaches no desktop, so with a copy open it waits the full 5 seconds. The app's existing sign-out handling then ends it (WPF raises `SessionEnding`).
- **The end.** Its deferred action, run as the system, ends any copy still running, in any session, with exit code 1.
- **Every time.** It runs on every install, update, repair and removal.
- **Sharing.** Sharing is its own process and is not touched.
- **By name, on purpose.** It closes any `PuddleJumper.App.exe`, in any folder, session and account, whatever a helper is doing. This replaces, on purpose, the promise made for #25 that a removal ends only the installed copy, found by its full path, and leaves a copy in another folder alone: that helper's ender stays, and now runs after this one.
- **Its DLL.** WiX's DLL (signed by FireGiant, 7.0.1) is loaded by Windows Installer from a temporary file, and both close actions fail the run if they fail, so where a DLL rule blocks it, an install, update, repair and removal fail (said on the IT page).

Checked against WiX's source at v7.0.1 (`src/ext/Util/ca/CloseApps.cpp`, `UtilExtension_Platform.wxi`) and Microsoft Learn: ICE63, `RemoveExistingProducts`, and the custom action types.

**Where it runs.** The immediate action is placed after `RemoveExistingProducts` and before `RemoveFiles` and `InstallFiles`:
- ICE63 forbids anything that writes to the install's script between `InstallInitialize` and `RemoveExistingProducts`, and this action writes its deferred end there.
- An older 0.9.x version's own removal, run at `RemoveExistingProducts`, runs the same close first.
- The 0.8.0 beta has no such step. Windows Installer moves its files that are in use aside, and its copy is then ended here.

`tools/PjPack` holds the built MSI to all of this (`AppClose`), and fails the pack on any difference.

Rejected:
- **Placing it before `InstallInitialize`, with messages only.** It does not end a copy in another session or a quiet run as the system, which was the case seen.
- **Moving `RemoveExistingProducts` after `InstallExecute`.** The beta's components have other ids at the same paths, so its removal would delete the new files.
- **Suppressing ICE63.** The end would still come after the old removal, and Microsoft documents that the upgrade fails.
- **Having the setup window answer Windows Installer's files-in-use question.** An answer in a window cannot end a copy in another session, nor any copy in a quiet run or a run as the system, and only the old message arrived. The shared window's comment that Restart Manager closes the app, and what it should answer to each message, are sgc-labs/sgc-shared#70. Chappa'ai's and MALP's MSIs are to take the same `CloseApplication` step for their own programs.
- **Widening the app's own ender, which matches by path.** The beta's file had been moved.

**Not yet proven:** the VM runs in `docs/packaging-puddle-jumper.md` (#117, #138). #139 stays open until they pass.

**Still open:** after an update or repair is cancelled or fails, the window's last page says nothing was changed, though the app was closed (sgc-labs/sgc-shared#72, a design call for the shared window).

**Approved by the Product Owner on 10 Dec 2026** ("Go with your recommendation on all", on condition that a model above Sonnet reviewed each point; reviewed by Claude Opus 5.5 against the code, WiX's source and schema at v7.0.1 and Microsoft Learn). Each point and why:
- **Closing by program name, in any session, after up to 5 seconds, replacing #25's by-path promise.** WiX's `CloseApplication` takes a file name only (its schema: "This should only be the file name"), and its `ProcFindAllIdsFromExeName` matches every process of that name in every session. A path match could not reach the beta's copy, whose file had been moved. Ending a copy of that name elsewhere, or another account's, loses at most unsaved Settings changes, as signing out would; the app keeps no other data of its own, and sharing is a separate process. Nobody gains rights by it: a person can only give that name to programs of their own. WiX looks a process up and then opens it by number, so in theory a number reused in between ends another process; that gap is microseconds, no one can aim it, and it is in every MSI that uses this step. Every page says plainly that any copy of that name is ended.
- **WiX's util extension, `WixToolset.Util.wixext` 7.0.1.** Part of the WiX release already used, under the same MS-RL licence (in `THIRD-PARTY-NOTICES.md`) and the same Open Source Maintenance Fee EULA as `WixToolset.Sdk` 7.0.1 (the two `OSMFEULA.txt` files are identical). Its DLL is run by Windows Installer and not installed or linked into the app.
- **The beta's open copy is ended without a question.** It is sent the same end-of-session messages as any copy (the beta also lets `SessionEnding` close it); one still running is ended. The person has chosen Update, whose page says the app closes.
- **A quiet or passive run ends the app.** Windows Installer itself does the same in a silent run ("Silent UI level installations always shut down applications and services", Microsoft Learn, "Using Windows Installer with Restart Manager"); the alternative is a restart or a failed deployment, and the IT page says it.

**0.9.0 replaces the 0.8.0 beta in place, and sharing and its settings stay** (Product Owner, 10 Dec 2026, for #138: "Yes" to 0.9.0 installing over the public beta). It replaces the 9 Dec entry below that had a beta user remove the beta first. The two new upgrade codes stay. The MSI (`installer/Package.wxs`) gains an Upgrade row for the beta's code, `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`, that matches every version of it (from 0.0.0, with no upper limit), so Windows Installer removes the beta inside the same install, at the point the MSI already removes its own earlier versions (`RemoveExistingProducts` after `InstallInitialize`). WiX's engine reports the beta as a product the MSI replaces, and the family's setup window counts that as an earlier version (`SetupFlow.ReplacesEarlier` in sgc-shared), so its window shows the update page, not a refusal. Shown in a virtual machine on Windows 10 22H2, 10 Dec 2026, with a setup program built from the same sources (numbered 0.8.0, as main is not yet 0.9.0), by the window and by `/quiet` as the system account: the beta was replaced, sharing kept its process, its settings and its pause, the sign-in value and the Start menu entry stayed, Windows' list of apps showed one Puddle Jumper, and a removal afterwards left nothing. A copy of the beta that is open during the update is not closed and keeps running until it is closed or the person signs out (#139).

What follows from it:
- The beta's removal action does not run when another product removes it (its condition skips it while `UPGRADINGPRODUCTCODE` is set), so sharing, its program, settings, logs and totals stay. Their files have the same format in the beta and in 0.9.0.
- Windows' list of apps shows one Puddle Jumper afterwards: the beta's own uninstall removes its entry and its files.
- The beta's release page, "To update, install the next version over this one.", is now true and stays as published; the edit to it approved on 9 Dec 2026 is dropped.
- PjPack refuses an MSI without exactly that row, and a setup program that would not count the beta as a product it replaces (`ReleaseInspector`).
- The setup window's page asking for the beta to be removed first is gone from Puddle Jumper; the family keeps it for an app that names an earlier install its MSI does not replace.

The Product Owner's other answers of 10 Dec 2026, each "Yes", to the questions the developer put on 9 Dec 2026, follow.

**The setup program's own .NET Framework 4.8 check is confirmed** (Product Owner: "Yes"). It replaces the point about ".NET's own message" in the 9 Dec entries below. Where 4.8 is missing, an install, update or repair changes nothing and ends with 1654; a run with the full window asks once, in Windows' own message with No as the default, whether to open Microsoft's 4.8 page; a quiet or passive run shows nothing; a removal goes on without the window. The family's record, with its sources, is in `lib/sgc-shared/docs/decisions.md`. It stays unproven until it is run on the Windows 10 LTSC 1809 test machine, on the exact setup .exe (#117), and no page says what such a PC sees before then.

**A third fix-and-audit cycle on #130 is allowed** (Product Owner: "Yes"). The rule allows two cycles per milestone; a third is run on the Product Owner's word, and whatever is still open after it goes to the Product Owner with a clear breakdown.

**The removal's stopped page reads "Puddle Jumper was not removed. Sharing may be off. Open it to check."** (Product Owner: "Yes"). Sharing is already gone by the time a removal can be stopped, so the page never says that nothing was changed. The words are the ones in `SetupWording.cs`.

**Puddle Jumper 0.9.0 is to install over the public 0.8.0 beta, as an upgrade** (Product Owner: "Yes"). This answer replaces the 9 Dec entry's choice that a beta user removes the beta first ("The WiX installer gets an upgrade code of its own"). It is built (#138): the first entry of this date says how, and what the virtual machine run showed.

## 9 Dec 2026

**Where .NET Framework 4.8 is missing, the setup program checks for it itself, so a quiet run need not wait** (developer's call, on the audit finding of #130; for the Product Owner to confirm, as it replaces the point about ".NET's own message" in the entry below; the family's record, with its sources, is the newest 9 Dec entry of `lib/sgc-shared/docs/decisions.md`). With the 4.8 version named in the setup program's configuration, .NET Framework shows its own message on a PC without 4.8, which cannot be switched off and waits for an answer; Burn waits on the setup program without a time limit, so a quiet run (`/quiet`, as winget and IT tools use) would be held open with nobody to answer. Now `PuddleJumper.Setup` imports the family's `Sgc.SetupProgram.props`: its configuration names .NET Framework 4 and no version, and the build fails on one that names a version. PjPack refuses a setup window whose configuration names one (`ReleaseInspector.InspectWindowRuntime`), and `PjSetupNet48Tests` checks the project and the built file.
- What the code does where 4.8 is missing (the family's `FrameworkCheck`, before the window is begun): an install, update or repair changes nothing and ends with 1654; a run with the window asks, in Windows' own message with No as the default, "Puddle Jumper's setup needs .NET Framework 4.8" and "Nothing was changed. Open Microsoft's page?" (only the setup window needs 4.8; the app carries its own .NET), and Yes opens Microsoft's 4.8 page; a quiet or passive run shows nothing; a removal goes on without the window.
- Still to do: none of this has been run on a PC without 4.8. It is to be shown on the Windows 10 LTSC 1809 test machine, on the exact setup .exe, by the window, quietly and quietly as SYSTEM (#117), before any page says what such a PC sees.

**The setup program carries no .NET of its own, and the app and the helper share one** (Product Owner: "Yes, both", for #130). The first WiX pack was 154 MB: the setup window, the app and the elevated helper each carried a copy of .NET. Now the setup window is built for .NET Framework 4.8, which Windows 10 (1903 and later) and Windows 11 have built in (sgc-labs/sgc-shared#60), and the app and the helper are published as one self-contained folder with one copy of .NET (`SgcSharedRuntimeLayout`). The setup program is 61.1 MB; installed, the folder is 189 MB instead of 148 MB.

What follows from it:
- The helper, which runs as administrator, loads loose .NET files from the install folder. That folder is one only administrators can change, `AdminOnly.CheckInstall` checks every file in it before the helper runs, and the runtime settings of both programs name the included .NET and no other (`PublishLayoutTests`).
- The helper takes WPF's `WindowsBase.dll` (which nothing it runs refers to) and `System.CodeDom.dll` (the same library, version and .NET release as its own, compiled ahead): `TheTwoFilesTheHelperTakesFromWpfAreSafeForIt`.
- `createdump.exe` is left out, as the one-file programs had none.
- The .NET host reads options of its own (`--depsfile`, `--runtimeconfig` and others) from the front of the helper's command line, and with the runtime as loose files `--depsfile` could make it load `coreclr.dll` from a folder the person can write (found by the review of this change, sgc-labs/sgc-shared#61). The launcher now starts the helper only on a line that begins with `--pipe` or `--remove-for-uninstall`; `TheLauncherStartsNoHelperOnALineThatGivesTheDotNetHostOptions` runs the real launcher with each option.
- The tray icon library's three files (`H.NotifyIcon`) are now loose and unsigned, where they were inside the one-file app: they are signed with ours when signing comes (#13, `docs/packaging-puddle-jumper.md`).
- Windows 10 LTSC 1607 and 1809 can lack .NET Framework 4.8 (Microsoft Learn, ".NET Framework versions and dependencies": built in from 1903). There the setup window cannot start, and .NET's own message asks for 4.8 with a link to Microsoft's download (the `supportedRuntime` element's documented behaviour); nothing is installed. Chosen by the Product Owner over a stock WiX prerequisite window (which §10 forbids) and over refusing every Windows before 1903 (which would turn away LTSC PCs that have 4.8). To be seen in a virtual machine, with what Burn does after the window fails. Replaced by the entry above: the configuration no longer names 4.8, and the setup program checks for it itself.
- The setup window has no heading levels for Narrator (WPF on 4.8 lacks them), accepted by the Product Owner (`DESIGN_SYSTEM.md` §13).

**The WiX installer gets an upgrade code of its own, not the 0.8.0 beta's** (Product Owner, for #109). The beta's MSI was made by Velopack, with the upgrade code `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`. Keeping that code would let 0.9.0 replace the beta in place. A new code means Windows sees two different programs, so anyone with the beta removes it first and then installs 0.9.0. The beta was a public pre-release, but by GitHub's counts on 9 Dec 2026 its MSI had been downloaded 5 times and its release page seen by 2 people, the Product Owner's and the project's own tests among them, so at most one or two others can have it. A clean start is worth more than an upgrade path for so few, and it spares the new installer every trace of Velopack's. Replaced by the 10 Dec 2026 entry above: 0.9.0 replaces the beta in place.

What follows from it:
- The 0.9.0 release notes tell a beta user to remove the beta first (Settings > Apps, or **Remove Puddle Jumper** in its own Settings, which removes sharing with it), then install 0.9.0 and set it up again.
- The beta's own release page and its installer say "To update, install the next version over this one." Installed over, 0.9.0 would sit beside the beta as a second copy. The published page is the Product Owner's to change.
- `docs/for-it-departments.md` names the new code when the WiX build exists.
