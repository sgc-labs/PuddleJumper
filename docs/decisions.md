# Decisions

Puddle Jumper's own design and architecture decisions, newest first. The family's are in `lib/sgc-shared/docs/decisions.md`. Each says what was decided, by whom, and why. A decision here is changed only by a newer one above it.

## 9 Dec 2026

**The setup program carries no .NET of its own, and the app and the helper share one** (Product Owner: "Yes, both", for #130). The first WiX pack was 154 MB: the setup window, the app and the elevated helper each carried a copy of .NET. Now the setup window is built for .NET Framework 4.8, which Windows 10 (1903 and later) and Windows 11 have built in (sgc-labs/sgc-shared#60), and the app and the helper are published as one self-contained folder with one copy of .NET (`SgcSharedRuntimeLayout`). The setup program is 61.1 MB; installed, the folder is 189 MB instead of 148 MB.

What follows from it:
- The helper, which runs as administrator, loads loose .NET files from the install folder. That folder is one only administrators can change, `AdminOnly.CheckInstall` checks every file in it before the helper runs, and the runtime settings of both programs name the included .NET and no other (`PublishLayoutTests`).
- The helper takes WPF's `WindowsBase.dll` (which nothing it runs refers to) and `System.CodeDom.dll` (the same library, version and .NET release as its own, compiled ahead): `TheTwoFilesTheHelperTakesFromWpfAreSafeForIt`.
- `createdump.exe` is left out, as the one-file programs had none.
- The .NET host reads options of its own (`--depsfile`, `--runtimeconfig` and others) from the front of the helper's command line, and with the runtime as loose files `--depsfile` could make it load `coreclr.dll` from a folder the person can write (found by the review of this change, sgc-labs/sgc-shared#61). The launcher now starts the helper only on a line that begins with `--pipe` or `--remove-for-uninstall`; `TheLauncherStartsNoHelperOnALineThatGivesTheDotNetHostOptions` runs the real launcher with each option.
- The tray icon library's three files (`H.NotifyIcon`) are now loose and unsigned, where they were inside the one-file app: they are signed with ours when signing comes (#13, `docs/packaging-puddle-jumper.md`).
- Windows 10 LTSC 1607 and 1809 can lack .NET Framework 4.8 (Microsoft Learn, ".NET Framework versions and dependencies": built in from 1903). There the setup window cannot start, and .NET's own message asks for 4.8 with a link to Microsoft's download (the `supportedRuntime` element's documented behaviour); nothing is installed. Chosen by the Product Owner over a stock WiX prerequisite window (which §10 forbids) and over refusing every Windows before 1903 (which would turn away LTSC PCs that have 4.8). To be seen in a virtual machine, with what Burn does after the window fails.
- The setup window has no heading levels for Narrator (WPF on 4.8 lacks them), accepted by the Product Owner (`DESIGN_SYSTEM.md` §13).

**The WiX installer gets an upgrade code of its own, not the 0.8.0 beta's** (Product Owner, for #109). The beta's MSI was made by Velopack, with the upgrade code `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`. Keeping that code would let 0.9.0 replace the beta in place. A new code means Windows sees two different programs, so anyone with the beta removes it first and then installs 0.9.0. The beta was a public pre-release, but by GitHub's counts on 9 Dec 2026 its MSI had been downloaded 5 times and its release page seen by 2 people, the Product Owner's and the project's own tests among them, so at most one or two others can have it. A clean start is worth more than an upgrade path for so few, and it spares the new installer every trace of Velopack's.

What follows from it:
- The 0.9.0 release notes tell a beta user to remove the beta first (Settings > Apps, or **Remove Puddle Jumper** in its own Settings, which removes sharing with it), then install 0.9.0 and set it up again.
- The beta's own release page and its installer say "To update, install the next version over this one." Installed over, 0.9.0 would sit beside the beta as a second copy. The published page is the Product Owner's to change.
- `docs/for-it-departments.md` names the new code when the WiX build exists.
