# Puddle Jumper privacy: draft for the owner (not the policy)

**Draft, not published.** Release step 11 (`docs\release-puddle-jumper.md`) wants `PRIVACY.md` at the repository root. This file is only the proposed text. Nothing here is in force until the owner decides the choice below and the text is moved to `PRIVACY.md`. Every sentence is taken from `docs\release-notes-puddle-jumper-0.9.0.md` ("What it shares", "What is kept", "What its window and tray contact"), which is checked against the code.

## The choice the owner must make

Decision 2 in `docs\release-puddle-jumper.md`: does 0.9.0 check for updates?

- **A. No update check (as built, and recommended).** The privacy text stays as drafted below. A person updates by running the next setup program. The app makes no connection of its own.
- **B. An update check, with a switch.** Not built. The text would add one section: what the check contacts, what it sends, how often, and where the switch is. It would also add a second server the app itself contacts, so "the app contacts nothing" stops being true.

A smaller second call: the contact for a privacy question. The draft says GitHub issues, and private reporting for anything that must not be public. Say if it should be something else.

## Proposed text (for choice A)

# Privacy

Puddle Jumper helps people whose own internet is censored. This page says what it shares, what it keeps, and what it contacts. Puddle Jumper is made by SGC Labs, not by the Tor Project.

## What it shares

- The people you help can see your PC's network address. That is how this kind of sharing works.
- The Tor Project's servers know it too. The sharing program contacts the Tor Project's server that matches people with volunteers, a server that checks your network, and the Tor Project's Snowflake server, which receives the data you pass on. Two more servers help set up each connection by finding your PC's public address: one run by Google and one by BlackBerry.
- What passes through is other people's data. It goes from them, through your PC, to the Tor Project's Snowflake server. Puddle Jumper does not show it to you and does not save it.

## What it keeps on your PC

- Its totals (connection and data counts), and a short log of about 2 MB at most, in which network addresses are scrubbed.
- A log of crashes, and a short note of what was done each time Windows asked for your permission.
- It counts connections by country, only while sharing runs: the count is not written to disk. It keeps no list of the people it helped.
- **Keep logs** in Settings turns the logs and the note off. **Delete logs** deletes what is kept; the totals stay.
- If you switch on Start when I sign in, one value in your own Windows sign-in list.

All of it is in its own folder on your PC. **Remove Puddle Jumper** in Settings, or removing it from Windows' list of apps, removes it.

## What its window and tray contact

Only the sharing on your own PC. The window opens a web page only when you press a button for one (Source code, Licence, Other software, or the download page). There are no accounts and no analytics. This version has no update check: to update, install the next release.

## Questions

Ask in an issue at https://github.com/sgc-labs/PuddleJumper/issues. If it must not be public, use the private route in `SECURITY.md`.

## What was checked, and what was not

Checked against the code: the list of servers the sharing program contacts (the Tor Project's library, version 2.15.4, used unchanged), the folders and files kept, the Keep logs and Delete logs switches, the absence of any network call from the window and tray other than links a person presses. Not checked: what the Tor Project, Google or BlackBerry do with an address once they have it; their own policies govern that. A lawyer has not read this text.
