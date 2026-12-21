# Privacy

Puddle Jumper helps people whose own internet is censored. This page says what it shares, what it keeps and what it contacts. Puddle Jumper is made by SGC Labs, not by the Tor Project.

This page describes Puddle Jumper from version 0.9.1. Version 0.9.0 does not check for new versions: apart from pages you open yourself, its window and tray contact only the sharing on your own PC.

## What it shares

- The people you help can see your PC's internet address. That is how this kind of sharing works.
- The Tor Project's servers know it too. The sharing program contacts the Tor Project's server that matches people with volunteers. It also contacts a server that checks your network, and the Tor Project's Snowflake server. The Snowflake server receives the data you pass on. Two more servers help set up each connection by finding your PC's public address. One is run by Google and one by BlackBerry.
- The network check runs when sharing starts and once a day. It sends your PC's network addresses to the Tor Project's server that matches people with volunteers, the private ones included.
- What passes through is other people's data. It goes from them, through your PC, to the Tor Project's Snowflake server. The sharing program refuses any other destination. The data is encrypted. Puddle Jumper cannot read it and does not save it.

## What it keeps on your PC

- Its totals (connection and data counts), in `ProgramData\SGC Labs\Snowflake`. When a month ends, it keeps that month's totals too, for the last 24 months.
- A short log in the same folder, about 2 MB at most, with addresses removed.
- A random key for the sharing program's status page, in the same folder, made new each time sharing starts. It holds nothing about you.
- A log of crashes in the same folder, in two files that are about 1.3 MB at most together. Its addresses are removed the next time sharing starts. Until then, the newest crash in it can hold one internet address.
- A short note of what was done each time Windows asked for your permission. It is 32 KB at most and is kept in `Program Files\PuddleJumper\current\support`. It has no names, paths or addresses.
- It counts connections by country, but only while sharing runs. The count is not written to disk. It keeps no list of the people it helped.
- The lists it uses to tell countries apart come with it and are read only on this PC. They hold nothing about you or the people it helps.
- While **Open Puddle Jumper when I sign in to Windows** is on, one value in your own Windows sign-in list. The setup window turns it on unless you untick it under **Options**. Setting sharing up also turns it on, unless you turned it off. Settings turns it off.
- One value in your own part of the Windows registry (where Windows and apps keep settings) that holds your choice of whether it starts when you sign in. It is kept once that choice has been set in the setup window, in Settings or by setting sharing up. Version 0.9.0 did not keep it.
- While **Check for new versions** is off, one value in your own part of the Windows registry that says so. Turning it on again removes it.
- Where you last left its windows on your screen, and their size if you changed it. This is kept in `SGC Labs\Puddle Jumper` in your own `AppData\Local` folder. Each account on this PC has its own.
- A file, only if you choose to save one with **Save a log file** in About. It goes where you choose.

**Keep logs** in Settings turns the logs and the note off. Once it is off, **Delete logs…** deletes what was kept; the totals, past months included, stay.

To remove it:

- **Remove Puddle Jumper…** in Settings removes all of this, except what the lines below keep.
- Removing it from Windows' list of apps does the same, with two more exceptions. Sharing that another SGC Labs program set up stays, with its totals and logs. So does sharing that could not be stopped within about a minute. To remove that, install Puddle Jumper again, press **Remove sharing…** in Settings, then remove the app.
- A file you saved yourself stays.
- The sign-in value and the two choices are removed only for accounts signed in at the time.
- Where you left the windows is removed only for the account that removes Puddle Jumper, and only when that account removes it in the usual way, from Settings or from Windows' list of apps. It stays when the removal runs with full administrator rights: by an IT tool, from the built-in Administrator account, or on a PC with User Account Control turned off. Every other account keeps its own. It is one small file, `windows.json` in the folder named above, that holds only where the windows were. You can delete it.

## What its window and tray contact

The sharing on your own PC, and one thing on the internet: Puddle Jumper's list of releases on GitHub, to see whether a newer version is out.

- It asks a while after Puddle Jumper starts, then about once a day while it runs, and when you press **Check for a newer version** in About.
- The request has no account and nothing that identifies you or your PC. GitHub sees your internet address, as any website does. GitHub's own privacy statement says what it does with it.
- If a newer version is out, Puddle Jumper says so and offers **Open the download page**. It never downloads or installs anything.
- **Check for new versions**, in Settings, turns the automatic checks off. On a first install the setup window has it too, under **Options**. An update, a repair or an install without windows leaves your choice as it is. The button in About still asks when you press it.

A web page opens only when you press a button or a link for it:

- **Source code** in About, and **Open the legal FAQ** there (on the Tor Project's website, about United States law).
- **Licence** or **Other software** in About, if their files are missing from your PC.
- **Open the download page**, when a newer version is out, or when the fix for a problem is to get Puddle Jumper again.
- **Privacy policy**, under **Options** in the setup window.
- A page on Microsoft's website, if something the setup program needs from Windows is missing and you answer Yes when it asks.

There are no accounts and no analytics. Updates are never automatic: to update, install the next release.

## Questions

Ask in an issue at https://github.com/sgc-labs/PuddleJumper/issues. If it must not be public, use the private route in [SECURITY.md](SECURITY.md).

## What was checked, and what was not

Checked against the code: the servers the sharing program contacts. It uses the Tor Project's Snowflake library, version 2.15.4, unchanged. Also checked: the files kept, their folders and sizes, and the **Keep logs** switch and the **Delete logs…** button. Also checked: apart from links you press, the window and tray contact only the sharing on this PC and the one list of releases. Also checked: what that one request carries, and that it downloads or installs nothing. Not checked: what the Tor Project, Google or BlackBerry do with an address once they have it. Their own policies govern that. A lawyer has not read this text.

## Technical details

- The list of releases is at `https://github.com/sgc-labs/PuddleJumper/releases.atom`. The request sends no cookie.
- **Licence** and **Other software** open the files installed with the program; the web page opens only when they are not there.
- The setup program needs .NET Framework 4.8, and the Microsoft page is the one for it.
