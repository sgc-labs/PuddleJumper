# Puddle Jumper: the releases from 0.9.0 to 1.0.0

1.0.0 is the first full release: published as a normal release, not a pre-release. Signing does not hold it back: a version is code-signed once SignPath has accepted the project, whichever version that is. Every version before it is a beta, published on GitHub as a pre-release and not signed. This file says what goes in each version and what must be true before it is published. The board's Release field (the SGC Labs roadmap project) holds the same plan issue by issue and is the one to trust where the two differ. How a version is built and published is in `docs\release-puddle-jumper.md`. Planned in #79.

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

- The installer built with WiX instead of Velopack, so no Velopack program ships (#109), and a setup window in the app's look as the one download, carrying the MSI (#52, sgc-labs/sgc-shared#42).
- The new mark everywhere it appears, with the same motion where the old one moved (the About window, the animated lockups) and in the installer's pictures: #53. It also replaces the tray pictures that blur above 150 percent: sgc-labs/sgc-shared#16.
- The helper: a yes to an unchecked Tor never covers a bridge found later (#2); its file rewrites cannot be left half written (#7); it says plainly that Windows' administrator protection is not supported yet (#5; working under it is #90, later). Microsoft Entra ID sign-ins are decided later (sgc-labs/sgc-shared#17).
- The installer: its hooks and its Finish page never start the app as administrator (#57, #73).
- The security checklist answered point by point with proof (#54).
- The sentences the app shows that are not yet true: "Ready to share" when no one can connect (#85), totals that read as people helped right now (#88), an older proxy program called "a newer version" (#97).
- Windows' Text size, high contrast, scaling and the smallest window (#21, #27, #28), and a test that runs the installed app's look and the real tray menu (#19).
- Checked on the release build: the claims audit again (#32), antivirus checks of the setup .exe and every program in it, including what they do when run (#3), a written silent install and removal for IT departments (#9), sharing starting by itself after a restart on a clean Windows 10 and 11 (#16). The first app issues (#34, #35, #36) close with these checks.
- What a person with Smart App Control on sees, found in the virtual machine and said plainly in the notes (#113).
- After it is published: the email to the Tor Project's anti-censorship team (#38). The public offer waits for 0.9.1 and the long soak (#10).

### 0.9.1: the last new features

What was planned as 0.9.2 joined this version on 15 Dec 2026. Nothing new is first seen in 1.0.0: these features get this beta and the next one.

- What people report from 0.9.0, fixed.
- Pause sharing while the PC is on a metered connection, such as a phone hotspot (#23).
- See what was shared over time (#22).
- Windows reopen where they were last left (sgc-labs/sgc-shared#58, #143).
- Tell people when a newer version is out: on by default, notify only, with the choice in setup and in Settings (#111).
- A standard account is told that an administrator has to set up sharing (#201, #206).
- Setup tried with another administrator's password: install, update, repair and removal (#199).
- Refreshing the country lists from a verified Tor Expert Bundle with one command (#29).
- NuGet packages restored from lock files (#116).

### 0.9.2: the release candidate, with the new graphics

One beta between 0.9.1 and 1.0.0. The board keeps its issues under 1.0.0, since 1.0.0 is this build with only its number changed.

- The new graphics and motion on every window and in setup (sgc-labs/Chappaai#268). They take the place of the look once planned as 0.9.3 (#24, #4, sgc-labs/sgc-shared#4).
- A soak run of at least three days on the installed app, watching memory and handles (#10). It can start on 0.9.1.
- More situations in the virtual machine: a sign-in page network, no outgoing UDP, a full disk, sleep on one network and wake on another, and the rest of #11.
- The setup notice and the questions heard with Narrator and NVDA (#15).
- Smart App Control on a real PC: the virtual machine could not show a block (#113).
- The installer test's missing cases: a second person signed in, a standard account, the support log kept through an update (sgc-labs/sgc-shared#78, sgc-labs/sgc-shared#104, sgc-labs/sgc-shared#42).
- The three programs made safe to sign (#13).
- A release build made by GitHub Actions from the repository, with attestations, and signed through SignPath if the project has been accepted by then (steps 12 and 14 of `docs\release-puddle-jumper.md`).
- The release build's installer run again in the virtual machine: install, upgrade from 0.9.1, removal (#31), and the antivirus scans again (#3).
- A usability test with five beginners on this build (sgc-labs/Chappaai#301).
- The claims audit on this build, and every line of the notes marked to check either checked or taken out.

The public offer on the Snowflake issue asking for a Windows proxy (#38) can be made once 0.9.1 is out, the anti-censorship team has answered the email and the long soak (#10) is done. It waits for 0.9.1 so that people who install from it hear about fixes (#111).

If the release candidate needs a change, the change ships as 0.9.3, another release candidate, and so on until one needs none.

### 1.0.0: the full release

The code of the last release candidate, with only the version changed, built the same way (signed only if the release candidate was) and published as a full release. Before it: how security fixes reach people and what happens if the project stops (#114), and Windows on ARM tried or refused plainly (#115). Then, in this order:

- List it on winget, AlternativeTo and the awesome-tor list, and ask for a line on the Snowflake page (#76).
- Make it easy to find in web searches (#78).
- Close the issue that started the app (#37).

## Numbering

- The MSI takes three numbers only and installs only over a lower one, so every published version gets a new number, never a new suffix (see the beta's notes in `docs\release-puddle-jumper.md`).
- A fix that cannot wait for the next planned version is published as the next number, and the planned versions after it move up one. The board's Release field is renamed to match.
- After 1.0.0: 1.0.1, 1.0.2 and so on for fixes only, 1.1.0 for the next features.
- Test builds for the virtual machine have used numbers from 0.9.1 to 0.9.92. A PC that still has one refuses a published version with a lower number, so remove every test build in Settings > Apps before installing a published version.

## Decided

- **Signing: SignPath Foundation** (6 Dec 2026). It is free for open-source projects; Windows shows the publisher as SignPath Foundation. A certificate of our own costs money each year and would not remove Windows' warning for a new download any sooner, since that warning fades with downloads under any certificate. If SignPath does not accept the project, or we change later, a later version can be signed with another certificate: the MSI upgrades by its own product code whoever signed it, and nothing in the code checks for a particular signer. The publisher name people see would change, and Windows' download reputation would start again for the new certificate. SignPath asks for: every release built by GitHub Actions from the repository, each signing approved by a person on the project, two-factor sign-in for everyone on the project, no part that is not open source, and a code signing policy published with the project (written for the release candidate).
- **Signing does not hold back 1.0.0** (8 Dec 2026): 1.0.0 is released when it is ready, signed or not. The first signed version is the first one built after SignPath accepts the project.
- **When to apply to SignPath** (8 Dec 2026): once the Tor Project has replied publicly to the offer on snowflake#40256 (after 0.9.1), with a few weeks of 0.9.x downloads behind it; not waiting for the listings. SignPath's refusals of new projects all cite too little outside notice, and an answer from the Tor Project is the strongest outside notice this project can get. If it says too early, apply again after 1.0.0 and the listings (#110).
- **The installer** (8 Dec 2026): WiX v7 instead of Velopack, with a setup window of its own, both in 0.9.0 (#109, #52).
- **The Tor Project offer** (8 Dec 2026): the email after 0.9.0 is published; the public offer after 0.9.1 and the long soak, unsigned. No case was found of the Tor Project signing another developer's program, so signing from them is not expected. The proxy program is built so anyone can repeat it byte for byte, so they can check that part against its source without a signature; the app, the helper and the setup .exe are not reproducible yet (sgc-labs/Chappaai#300).
- **The installer's Finish page may start the app** (6 Dec 2026, #73): the app is started without administrator rights, through Windows' own shell.
- **The mark** (8 Dec 2026): the one from #53 and #80 is final.
- **Fewer betas** (15 Dec 2026): the features planned for 0.9.2 go into 0.9.1, and the look planned for 0.9.3 gives way to the new graphics. One release candidate follows, then 1.0.0.
