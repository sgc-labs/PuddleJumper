# Puddle Jumper: draft listing text

**Draft.** Written 2 Dec 2026 against main at bf491e4; its lines on who sees your address updated 19 Dec 2026, and its plainer wording 20 Dec 2026. It is for the project page, and for any package or app listing made later. Nothing here has been submitted anywhere. The rules for this file:

- Every sentence is backed by the code or by the sources in the table at the end. Some sentences depend on a decision still open, such as the publisher name or the category. Those are marked in square brackets. Decide each one before the text is used.
- No claim depends on a particular store's rules, ratings, review process or search results. None of those were looked at, and they change. Read each store's current rules when (and if) a listing is made.
- The names and marks are the project's own; no other product's name or imagery is used. "Tor" and "Snowflake" stay out of the app's name and title. No Tor or Snowflake logo is used. "Snowflake" may be used wherever it helps in the description and the tags (`docs\decisions.md`). Never "official".
- Wording (one name for the thing): Puddle Jumper is the thing that shares. So the text says "Helping 3 people", not "the proxy". The word "proxy" is not used in the listing text; the one exception is the tag "Snowflake proxy", a name people may look for. The buttons are named as in the app: Start sharing, Pause sharing, Remove Puddle Jumper… and Remove sharing…
- Not the Microsoft Store: a listing there is not planned. GitHub Releases come first. Other channels come only after the release is signed.

---

## Name

Puddle Jumper

## Publisher / author

SGC Labs contributors `[as in the repository's licence headers; the public publisher name is still to confirm]`

## One line (about 80 characters)

Lend a little of your PC's internet to people whose own is censored.

## Short description (about 250 characters)

A Windows app for Snowflake, the Tor Project's volunteer network. Lets people in countries that censor the internet connect to the Tor network through your PC. One button to start sharing, an icon by the clock, one button to remove it. Free software. Not made by the Tor Project.

## Long description

Puddle Jumper lets you help people in countries that censor the internet. They can connect to the Tor network through your PC, for a little while each, then move on. It uses Snowflake, the program from Tor that does the sharing, and is not made by the Tor Project. You do not have to run a Tor relay, open ports on your router or keep a browser tab open.

Snowflake is the Tor Project's network of volunteers: each one lends a bit of their own connection, and Tor hands it out to people whose country blocks Tor. Puddle Jumper is a Windows app for being one of those volunteers.

**What you get**

- One button, **Start sharing**, gets it going. Windows asks for your permission first. While you use it, its window and tray menu run with your normal rights. Only the small part that makes changes gets administrator rights, and only after you say yes.
- A few words in the window and on the icon by the clock say what Puddle Jumper is doing. Where it helps, the window adds a short line on what to do or what happens next. It also adds a button when there is one thing to press, and the reason under Learn more.
- **Start sharing** and **Pause sharing**, in the window and the tray menu.
- It keeps sharing in the background after you close the window, and the icon by the clock stays.
- Settings for how many people at once (1 to 200), a monthly data limit and a speed limit. The speed limit is not on Windows Home. One setting, **Pause on a limited-data connection**, pauses sharing on a connection such as a phone's hotspot (on Windows 11, and on Windows 10 from version 2004). On a PC that has a battery, another setting pauses sharing while it runs on battery. A button, **Update Snowflake…**, shows in Settings and in the main window only when the sharing program needs updating.
- One button, **Remove Puddle Jumper…** in Settings, stops sharing, removes what it set up and then removes the app. **Remove sharing…** does the first two only.
- Light and dark themes that follow Windows, high contrast, and Windows' animation settings.

**What it shares, and with whom**

- The people you help can see your PC's internet address. The websites they visit cannot: those see the address of a Tor server.
- The Tor Project's servers, and two helper servers (Google's and BlackBerry's), also learn it as part of connecting people. So does GitHub when Puddle Jumper checks for new versions.
- What passes through is other people's data, on its way to the Tor Project's server. Before you start, check your internet provider's terms, and whose connection it is.
- Puddle Jumper has no accounts and no analytics. A while after it starts, and then about once a day while it runs, it asks GitHub for its list of releases. It tells you when a newer version is out, but it never downloads or installs one. A choice in Settings turns that off. On a first install, the setup window also offers it under **Options**.

**Safety**

Sharing runs as its own Windows service under a low-privilege account. The part of Puddle Jumper that needs administrator rights does five fixed jobs and nothing else. They are: start sharing the first time, change settings, remove, add or update the list of countries, and update the sharing program. If a job fails, it puts things back. The sharing program is built from the Tor Project's own library, unchanged. Puddle Jumper installs only the program whose SHA-256 it was built with.

**This version**

A pre-release. It is not signed yet, so Windows can't tell who made it and may warn you when you run it. If it does, choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while Smart App Control is on. Starting sharing the first time, changing it or removing it needs an administrator account. It was tried on one PC running Windows 11, 64-bit, and in virtual machines (test copies of Windows) on Windows 10 22H2 and Windows 11 Home. Microsoft ended support for Windows 10 Home and Pro in October 2025, and .NET, the Microsoft software Puddle Jumper is built with, doesn't support them either.

**Free software**

GNU General Public License, version 3 or later. The source is at https://github.com/sgc-labs/PuddleJumper.

Puddle Jumper is not made, endorsed or supported by the Tor Project. Tor and Snowflake are names the Tor Project uses for its own software.

## Tags / keywords

Snowflake, Snowflake proxy, Tor, censorship, privacy, open source, volunteer, internet freedom, tray, Windows

## Category

Utilities, or Networking, whichever the channel offers `[channel's own list not checked]`

## Icon

`assets\logo-pj\png\icon-256.png`. Sizes 16 to 256 are in `assets\logo-pj\png`. See `assets\logo-pj\README.md` for the source. The mark is the app's own, not the Tor Project's.

## Screenshots to take on the real PC (none exist yet)

1. The main window, dark theme, helping people (the headline, its line and the two figures visible).
2. The same, light theme.
3. Settings, with its switches and boxes for people at once, the monthly limit and the speed limit.
4. The tray icon and its menu at 100% and 150% scale.
5. The About window.

Take them from a build, with no personal paths, names or addresses on screen (the address of the PC must not be visible). Do not use mock-ups: a screenshot of anything else would be a claim. Do not show the Windows permission prompt with a real account name.

## Links

- Release notes: `docs\release-notes-puddle-jumper-<VERSION>.md` for the version listed (on the release page).
- Privacy: `PRIVACY.md`.
- Licence: `LICENSE`. Other software: `THIRD-PARTY-NOTICES.md`.

## Channels

| Channel | State |
|---|---|
| GitHub Releases | First. 0.9.0 and 0.9.1 are published there as pre-releases; each later release goes there once its checklist is done (the repository is public since 5 Dec 2026) |
| winget and any other package index | Only after the release is signed; each has its own rules to read at the time |
| Microsoft Store | Not planned |

---

## Where each sentence comes from

The long description repeats the release notes, so the sources are in the table at the end of `docs\release-notes-puddle-jumper-0.9.0.md`. The ones specific to this file:

| Fact | Source |
|---|---|
| "Fixed jobs ... add or update the list of countries ... update the sharing program" | `SnowflakeOperations.Allowlist` (setup, remove, settings, geoip, update; `PjQuotedSentencesTests` counts them); the country lists ship in the install (`docs\decisions.md`) and Settings has a button for them (`src\PuddleJumper.App\README.md`, "Countries"). Re-read against the code at release: the earlier draft said this version did not use the job |
| Settings: 1 to 200, monthly limit, speed limit, metered connection, battery; Update Snowflake only when needed | `SnowflakeSettingsForm.cs`; `SettingsWindow.ShowSharingUpdate` |
| Not made by the Tor Project; Tor and Snowflake are their names | `AboutWindow.SnowflakeText` and the `ANotAffiliated` line of `AboutWindow.xaml` (behind Legal, and what is shared); `docs\decisions.md` |
| Tried on Windows 11, 64-bit, and in virtual machines on Windows 10 22H2 and Windows 11 Home; Windows 10 Home and Pro out of Microsoft's support and not supported by .NET | The 0.9.0 release notes' Tested on line and its line on Windows 10 Home and Pro, with their rows in its table (one real PC, Windows 11 Pro; the virtual machines of #16 and #93; Microsoft's lifecycle pages and .NET's lists of supported Windows, read 10 Dec 2026, sgc-labs/sgc-shared#68) |
| What Snowflake is | `docs\proxy-host-facts.md`; https://snowflake.torproject.org (read 4 Dec 2026) |
| Websites see the far end's Tor address, the people helped see this PC's | The program only joins a visitor to the Tor Project's Snowflake server (`docs\proxy-host-facts.md`); Tor itself goes on from there |
| After it starts, then about once a day while it runs, asks GitHub for the list of releases, tells of a newer version, never downloads or installs; a choice in Settings and, on a first install, under Options in the setup window | `ReleaseFeed` (one address, `ReleaseFeed.Address`), `ReleaseWatch`, `ReleaseChoice`, the switch in Settings and `SetupWording.NewVersions` (#111); `PjClaimsTests` keeps the address the only one |
| Free software, GPL-3.0-or-later | `LICENSE` |
| Repository public since 5 Dec 2026; Microsoft Store not planned; GitHub first | The repository's page on GitHub; the Channels table above |
| Icon sizes | `assets\logo-pj\png` (icon-16 to icon-256 present) |
| Names Puddle Jumper, MALP and Chappa'ai stay; no other product's name or imagery | `lib\sgc-shared\DESIGN_SYSTEM.md`, the Names rule |
| The sentences about the Tor Project's endorsement are "Not made by the Tor Project" (short description), "is not made by the Tor Project" and "is not made, endorsed or supported by the Tor Project" (long description); nothing says more | No agreement with the Tor Project is recorded anywhere in the repository; `PjQuotedSentencesTests` keeps all three and keeps "official" out |
