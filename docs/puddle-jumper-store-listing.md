# Puddle Jumper: draft listing text

**Draft.** Nothing has been submitted anywhere. GitHub Releases come first and other places wait for 1.0.0. The Microsoft Store is not planned.

- Every sentence is true to the code. Check it again before the text is used, and read that place's own rules.
- "Tor" and "Snowflake" stay out of the name, and no logo of theirs is used. Never "official".
- The word "proxy" is not used. The one exception is the tag "Snowflake proxy", which people may look for.

---

## Name

Puddle Jumper

## Publisher / author

SGC Labs contributors `[still to confirm]`

## One line (about 80 characters)

Lend a little of your PC's internet to people whose own is censored.

## Short description (about 250 characters)

A Windows app for Snowflake, the Tor Project's volunteer network. It lets people in countries that censor the internet reach the Tor network through your PC. One button to start and stop sharing. Free software. Not made by the Tor Project.

## Long description

Puddle Jumper lets people in countries that censor the internet connect to the Tor network through your PC. It uses Snowflake, the Tor Project's volunteer network, and is not made by the Tor Project. You do not need to run a Tor relay, open ports on your router or keep a browser tab open.

- One button to start and stop. Nothing is shared until you press **Start sharing**
- **Stop sharing** stays off, even after a restart
- Keeps sharing after you close the window, with an icon by the clock
- Limits for people at once, data each month and speed (no speed limit on Windows Home)
- Can pause on battery or a metered connection
- **Remove Puddle Jumper…** stops sharing and removes the app and the sharing it started
- Light, dark and high contrast
- No accounts and no analytics

**Before you share**

- The people you help can see your PC's internet address. So can the Tor Project's servers, two servers that help find that address (Google's and BlackBerry's), and GitHub when Puddle Jumper checks for new versions. The websites those people visit cannot.
- Use only your own connection, if your internet provider's terms allow it. Not a work, school or public network, and not while a VPN is connected.

**This version**

A pre-release for 64-bit Windows 11, or Windows 10 version 1607 or later, on an Intel or AMD processor. It is not signed yet, so Windows may warn you: choose **More info**, then **Run anyway**. If Smart App Control blocks it, it can't be installed while that is on. Installing it, changing its settings and removing it need an administrator account. Starting and stopping does not. Tested on one Windows 11 PC, and on Windows 10 22H2 and Windows 11 Home in virtual machines.

**Free software**

GNU General Public License, version 3 or later: https://github.com/sgc-labs/PuddleJumper

Puddle Jumper is not made, endorsed or supported by the Tor Project.

## Tags / keywords

Snowflake, Snowflake proxy, Tor, censorship, privacy, open source, volunteer, internet freedom, tray, Windows

## Category

Utilities or Networking

## Icon

`assets\logo-pj\png\icon-256.png`

## Screenshots to take from a real build

1. The main window, dark, helping people, with the headline, its line and the two figures.
2. The same, light.
3. Settings.
4. The tray icon and its menu.
5. About.

No mock-ups, and no names, paths or addresses on show.

---

## Where the facts come from

| Fact | Source |
|---|---|
| Limits and pauses | `SnowflakeSettingsForm.cs` |
| A stop that lasts, and who may start and stop | `docs\proxy-host-facts.md`, `ServiceSddl` |
| Who sees the address, and what is contacted | `PRIVACY.md`, `docs\proxy-host-facts.md` |
| Not signed, and what it was tested on | `README.md` |
| Snowflake, and not made by the Tor Project | https://snowflake.torproject.org, `AboutWindow.SnowflakeText` |
