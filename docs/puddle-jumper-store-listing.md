# Puddle Jumper: draft listing text

**Draft.** Written 2 Dec 2026 against main at bf491e4. For the project page, and for any package or app listing the owner decides to make (sgc-labs/Chappaai#143). Nothing here has been submitted anywhere. The rules for this file:

- Every sentence is backed by the code or the sources in the table at the end. Where a sentence depends on something the owner decides it is marked in square brackets (the publisher name, the category); decide each one before the text is used.
- No claim is made that depends on a particular store's rules, ratings, review process or search results: none of those were looked at, and they change. Read each store's current rules when (and if) a listing is made.
- The word "Stargate" is never used (`docs\decisions.md` line 6). "Tor" and "Snowflake" are kept out of the app's name and title and no Tor or Snowflake logo is used; "Snowflake" may be said wherever it helps in the description and the tags (sgc-labs/Chappaai#234, `docs\decisions.md`). Never "official".
- Wording (one name for the thing): Puddle Jumper is the thing that shares, so the text says "Helping 3 people", not "the proxy". The word "proxy" is not used in the listing text; the one exception is the tag "Snowflake proxy", a name people may look for (sgc-labs/Chappaai#234 lets the tags say Snowflake). The buttons are named as in the app: Set up, Start sharing, Pause sharing, Continue sharing, Switch sharing on, Remove Puddle Jumper… and Remove sharing but keep the app…
- Not the Microsoft Store: sgc-labs/Chappaai#143 records that a listing there is not planned. GitHub Releases come first; other channels only after the release is signed (sgc-labs/Chappaai#98).

---

## Name

Puddle Jumper

## Publisher / author

SGC Labs contributors `[as in the repository's licence headers; owner to confirm the public publisher name]`

## One line (about 80 characters)

Lend a little of your PC's internet to people whose own is censored.

## Short description (about 250 characters)

A Windows app for Snowflake, the Tor Project's volunteer network. Lets people in countries that censor the internet connect to the Tor network through your PC. One button to set up, a tray icon, one button to remove it. Free software. Not made by the Tor Project.

## Long description

Puddle Jumper lets you help people in countries that censor the internet. They can connect to the Tor network through your PC, for a little while each, then move on. It uses Tor's Snowflake technology, and is not made by the Tor Project. You do not have to run a Tor relay, open ports on your router or keep a browser tab open.

Snowflake is the Tor Project's network of volunteers: each one lends a bit of their own connection, and Tor hands it out to people whose country blocks Tor. Puddle Jumper is a Windows app for being one of those volunteers.

**What you get**

- One button, **Set up**, gets it going. Windows asks for your permission first. While you use it, its window and tray run with your normal rights, and only its helper gets administrator rights, after you say yes.
- A few words, in the window and in the tray, say what Puddle Jumper is doing; where it helps, the window adds a short line on what to do or what happens next, a button when there is one thing to press, and the reason under Learn more.
- **Start sharing**, **Pause sharing**, **Continue sharing** and **Switch sharing on**, in the window and the tray menu.
- It keeps sharing in the background after you close the window, and the tray icon stays.
- Settings for how many people at once (1 to 200), a monthly data limit, a speed limit (not on Windows Home), pausing on a metered connection, and, on a PC that has a battery, pausing while it runs on battery. A button, **Update Snowflake**, shows in Settings and in the main window only when the sharing program needs updating.
- One button, **Remove Puddle Jumper…** in Settings, stops sharing, removes what it set up and then removes the app. **Remove sharing but keep the app…** does the first two only.
- Light and dark themes that follow Windows, high contrast, and Windows' animation settings.

**What it shares, and with whom**

- The people you help can see your PC's network address. The websites they visit cannot: those see the address of a Tor server.
- The Tor Project's servers, and two helper servers (Google's and BlackBerry's), also learn it as part of connecting people.
- What passes through is other people's data, on its way to the Tor Project's server. Check your internet provider's terms, and whose connection it is, before you start.
- Puddle Jumper has no accounts and no analytics. A while after it starts, then about once a day while it runs, it asks GitHub for its list of releases, and tells you when a newer version is out; it never downloads or installs one. A choice in Settings, offered too under Options in the setup window on a first install, turns that off.

**Safety**

Sharing runs as its own Windows service under a low-privilege account. The part of Puddle Jumper that needs administrator rights does five fixed jobs (set up, change settings, remove, add or update the list of countries, and update the sharing program) and nothing else, and puts things back if a job fails. The sharing program is built from the Tor Project's own library, unchanged, and Puddle Jumper installs only the program whose SHA-256 it was built with.

**This version**

A pre-release. It is not code-signed, so Windows may warn you when you run it (choose More info, then Run anyway; if Smart App Control blocks it, it can't be installed while Smart App Control is on). It needs an administrator account to set up. It was tried on Windows 11, 64-bit, and in virtual machines on Windows 10 22H2 and Windows 11 Home. Microsoft ended support for Windows 10 Home and Pro in October 2025, so the .NET that Puddle Jumper is built on doesn't support them.

**Free software**

GNU General Public License, version 3 or later. The source is at https://github.com/sgc-labs/PuddleJumper.

Puddle Jumper is not made, endorsed or supported by the Tor Project. Tor and Snowflake are names the Tor Project uses for its own software.

## Tags / keywords

Snowflake, Snowflake proxy, Tor, censorship, privacy, open source, volunteer, internet freedom, tray, Windows

## Category

Utilities, or Networking, whichever the channel offers `[channel's own list not checked]`

## Icon

`assets\logo-pj\png\icon-256.png` (sizes 16 to 256 are in `assets\logo-pj\png`; see `assets\logo-pj\README.md` for the source). The mark is the app's own, not the Tor Project's.

## Screenshots to take on the real PC (none exist yet)

1. The main window, dark theme, helping people (the headline and the two figures visible).
2. The same, light theme.
3. Settings, with its switches and boxes for people at once, the monthly limit and the speed limit.
4. The tray icon and its menu at 100% and 150% scale.
5. The About window.

Take them from a build, with no personal paths, names or addresses on screen (the address of the PC must not be visible). Do not use mock-ups: a screenshot of anything else would be a claim. Do not show the Windows permission prompt with a real account name.

## Links

- Release notes: `docs\release-notes-puddle-jumper-<VERSION>.md` for the version listed (on the release page).
- Privacy: `PRIVACY.md`.
- Licence: `LICENSE`. Other software: `THIRD-PARTY-NOTICES.md`.

## Channels (sgc-labs/Chappaai#143)

| Channel | State |
|---|---|
| GitHub Releases | First, as a pre-release, once the checklist is done (the repository is public since 5 Dec 2026) |
| winget and any other package index | Only after the release is signed (sgc-labs/Chappaai#98); each has its own rules to read at the time |
| Microsoft Store | Not planned (sgc-labs/Chappaai#143) |

---

## Where each sentence comes from

The long description repeats the release notes, so the sources are in the table at the end of `docs\release-notes-puddle-jumper-0.9.0.md`. The ones specific to this file:

| Fact | Source |
|---|---|
| "Fixed jobs ... add or update the list of countries ... update the sharing program" | `SnowflakeOperations.Allowlist` (setup, remove, settings, geoip, update; `PjQuotedSentencesTests` counts them); the country lists ship in the install (`docs\decisions.md`, sgc-labs/Chappaai#178) and Settings has a button for them (`src\PuddleJumper.App\README.md`, "Countries"). Re-read against the code at release: the earlier draft said this version did not use the job |
| Settings: 1 to 200, monthly limit, speed limit, metered connection, battery; Update Snowflake only when needed | `SnowflakeSettingsForm.cs`; `SettingsWindow.ShowSharingUpdate` |
| Not made by the Tor Project; Tor and Snowflake are their names | `AboutWindow.SnowflakeText` and the `ANotAffiliated` line of `AboutWindow.xaml` (behind Legal, and what is shared); `docs\decisions.md` |
| Tried on Windows 11, 64-bit, and in virtual machines on Windows 10 22H2 and Windows 11 Home; Windows 10 Home and Pro out of Microsoft's support and not supported by .NET | The 0.9.0 release notes' Tested on line and its line on Windows 10 Home and Pro, with their rows in its table (one real PC, Windows 11 Pro; the virtual machines of #16 and #93; Microsoft's lifecycle pages and .NET's lists of supported Windows, read 10 Dec 2026, sgc-labs/sgc-shared#68) |
| What Snowflake is | `docs\proxy-host-facts.md`; https://snowflake.torproject.org (read 4 Dec 2026) |
| Websites see the far end's Tor address, the people helped see this PC's | The program only joins a visitor to the Tor Project's Snowflake server (`docs\proxy-host-facts.md`); Tor itself goes on from there |
| After it starts, then about once a day while it runs, asks GitHub for the list of releases, tells of a newer version, never downloads or installs; a choice in Settings and, on a first install, under Options in the setup window | `ReleaseFeed` (one address, `ReleaseFeed.Address`), `ReleaseWatch`, `ReleaseChoice`, the switch in Settings and `SetupWording.NewVersions` (#111); `PjClaimsTests` keeps the address the only one |
| Free software, GPL-3.0-or-later | `LICENSE`; sgc-labs/Chappaai#96 |
| Repository public since 5 Dec 2026; Microsoft Store not planned; GitHub first | sgc-labs/Chappaai#97, sgc-labs/Chappaai#143 |
| Icon sizes | `assets\logo-pj\png` (icon-16 to icon-256 present) |
| Names Puddle Jumper, MALP and Chappa'ai (sgc-labs/Chappaai#318) stay; no "Stargate" | `docs\decisions.md` line 6 (sgc-labs/Chappaai#176) |
| The sentences about the Tor Project's endorsement are "Not made by the Tor Project" (short description), "is not made by the Tor Project" and "is not made, endorsed or supported by the Tor Project" (long description); nothing says more | No agreement with the Tor Project is recorded anywhere in the repository; `PjQuotedSentencesTests` keeps all three and keeps "official" out |
