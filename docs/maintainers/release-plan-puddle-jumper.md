# Puddle Jumper: the releases from 0.9.0 to 1.0.0

1.0.0 is the first full release. It is published as a normal release, not a pre-release. Signing does not hold it back. A version is code-signed once SignPath has accepted the project, whichever version that is. Every version before 1.0.0 is a beta, published on GitHub as a pre-release and not signed. This file says what goes in each version and what must be true before it is published. The board's Release field in the SGC Labs roadmap project holds the same plan issue by issue. Where the two differ, trust the board. How a version is built and published is in `docs\release-puddle-jumper.md`.

## The versions

| Version | Kind | What it is for |
|---|---|---|
| 0.8.0 beta | Pre-release, unsigned | Published on 5 Dec 2026, the first version people could try |
| 0.9.0 | Pre-release, unsigned | Safe and correct, with the new mark and a setup window of its own |
| 0.9.1 | Pre-release, unsigned | The last new features before 1.0.0, and what 0.9.0 showed needed fixing |
| 0.9.2 | Pre-release, release candidate | The new graphics, tested for longer and by beginners |
| **1.0.0** | **Full release** | The last release candidate with only its number changed |

### 0.9.0: safe and correct, with the new mark and a setup window of its own

Every known fault in what the helper or the installer does as administrator is fixed, the claims are true, and the app wears its new mark.

- The installer is built with WiX instead of Velopack, so no Velopack program ships. A setup window in the app's look is the one download, and it carries the MSI.
- The new mark everywhere it appears, with the same motion where the old one moved. That covers the About window, the animated lockups and the installer's pictures. It also replaces the tray pictures that blur above 150 percent.
- The helper: a yes to an unchecked Tor never covers a bridge found later. Its file rewrites cannot be left half written. It says plainly that Windows' administrator protection is not supported yet. Working under it comes later. Microsoft Entra ID sign-ins are decided later.
- The installer: its hooks and its Finish page never start the app as administrator.
- The security checklist answered point by point with proof.
- The sentences the app shows that are not yet true: "Ready to share" when no one can connect, totals that read as people helped right now, and an older proxy program called "a newer version".
- Windows' Text size, high contrast, scaling and the smallest window. Also a test that runs the installed app's look and the real tray menu.
- Checked on the release build: the claims check, run again. Antivirus checks of the setup .exe and every program in it, including what they do when run. A written silent install and removal for IT departments. Sharing that starts by itself after a restart on a clean Windows 10 and 11. The first app issues close with these checks.
- What a person with Smart App Control on sees, found in the virtual machine and said plainly in the notes.

### 0.9.1: the last new features

What was planned as 0.9.2 joined this version on 15 Dec 2026. Nothing new is first seen in 1.0.0: these features get this beta and the next one.

- What people report from 0.9.0, fixed.
- Pause sharing while the PC is on a metered connection, such as a phone hotspot.
- See what was shared over time.
- Windows reopen where they were last left.
- Tell people when a newer version is out. It is on by default and only notifies. The choice is in setup and in Settings.
- A standard account is told that an administrator has to set up sharing.
- Setup tried with another administrator's password: install, update, repair and removal.
- Refreshing the country lists from a verified Tor Expert Bundle with one command.
- NuGet packages restored from lock files.

### 0.9.2: the release candidate, with the new graphics

One beta between 0.9.1 and 1.0.0. The board keeps its issues under 1.0.0, since 1.0.0 is this build with only its number changed.

- The new graphics and motion on every window and in setup. They take the place of the look once planned as 0.9.3.
- A soak run of at least three days on the installed app, watching memory and handles. It can start on 0.9.1.
- More situations in the virtual machine: a sign-in page network, no outgoing UDP, a full disk, sleep on one network and wake on another, and the rest of that list.
- The setup notice and the questions heard with Narrator and NVDA.
- Smart App Control on a real PC, because the virtual machine could not show a block.
- The installer test's missing cases: a second person signed in, a standard account, and the support log kept through an update.
- The three programs made safe to sign.
- A release build made by GitHub Actions from the repository, with attestations. It is signed through SignPath if the project has been accepted by then (steps 12 and 14 of `docs\release-puddle-jumper.md`).
- The release build's installer run again in the virtual machine: install, upgrade from 0.9.1 and removal. The antivirus scans run again too.
- A usability test with five beginners on this build.
- The claims check on this build. Every line of the notes marked to check is either checked or taken out.

If the release candidate needs a change, the change ships as 0.9.3, another release candidate, and so on until one needs none.

### 1.0.0: the full release

The code of the last release candidate, with only the version changed. It is built the same way and published as a full release. It is signed only if the release candidate was. Before it: how security fixes reach people and what happens if the project stops, and Windows on ARM tried or refused plainly. Then, in this order:

- List it on winget, AlternativeTo and the awesome-tor list.
- Make it easy to find in web searches.
- Close the issue that started the app.

## Numbering

- The MSI takes three numbers only and installs only over a lower one. So every published version gets a new number, never a new suffix (see the beta's notes in `docs\release-puddle-jumper.md`).
- A fix that cannot wait for the next planned version is published as the next number. The planned versions after it move up one. The board's Release field is renamed to match.
- After 1.0.0: 1.0.1, 1.0.2 and so on for fixes only, 1.1.0 for the next features.
- Test builds for the virtual machine have used numbers from 0.9.1 to 0.9.92. A PC that still has one refuses a published version with a lower number. So remove every test build in Settings > Apps before installing a published version.

## Decided

- **Signing: SignPath Foundation** (6 Dec 2026). It is free for open-source projects. Windows shows the publisher as SignPath Foundation. A certificate of our own costs money each year. It would not remove Windows' warning for a new download any sooner. That warning fades with downloads under any certificate. If SignPath does not accept the project, or we change later, a later version can be signed with another certificate. The MSI upgrades by its own product code, whoever signed it. Nothing in the code checks for a particular signer. The publisher name people see would change. Windows' download reputation would start again for the new certificate. SignPath asks for five things. Every release is built by GitHub Actions from the repository. A person on the project approves each signing. Everyone on the project uses two-factor sign-in. There is no part that is not open source. A code signing policy is published with the project (written for the release candidate).
- **Signing does not hold back 1.0.0** (8 Dec 2026): 1.0.0 is released when it is ready, signed or not. The first signed version is the first one built after SignPath accepts the project.
- **The installer** (8 Dec 2026): WiX v7 instead of Velopack, with a setup window of its own, both in 0.9.0.
- **The installer's Finish page may start the app** (6 Dec 2026): the app is started without administrator rights, through Windows' own shell.
- **The mark** (8 Dec 2026): the new mark is final.
- **Fewer betas** (15 Dec 2026): the features planned for 0.9.2 go into 0.9.1. The look planned for 0.9.3 gives way to the new graphics. One release candidate follows, then 1.0.0.
