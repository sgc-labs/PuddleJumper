# Privacy

Puddle Jumper helps people whose own internet is censored. This page says what it shares, what it keeps and what it contacts. Puddle Jumper is made by SGC Labs, not by the Tor Project.

## What it shares

- The people you help can see your PC's network address. That is how this kind of sharing works.
- The Tor Project's servers know it too. The sharing program contacts the Tor Project's server that matches people with volunteers, a server that checks your network, and the Tor Project's Snowflake server, which receives the data you pass on. Two more servers help set up each connection by finding your PC's public address: one run by Google and one by BlackBerry.
- What passes through is other people's data. It goes from them, through your PC, to the Tor Project's Snowflake server, and the sharing program refuses any other destination. Puddle Jumper does not show it to you and does not save it.

## What it keeps on your PC

- Its totals (connection and data counts), in `ProgramData\SGC Labs\Snowflake`.
- A short log in the same folder, about 2 MB at most, in which network addresses are scrubbed.
- A log of crashes in the same folder, about 0.5 MB at most. Its addresses are scrubbed the next time sharing starts, so the newest crash can hold one until then.
- A short note of what was done each time Windows asked for your permission, 32 KB at most, in `Program Files\PuddleJumper\current\support`. It has no names, paths or addresses.
- It counts connections by country, only while sharing runs: the count is not written to disk. It keeps no list of the people it helped.
- While **Start when I sign in** is on, one value in your own Windows sign-in list. The setup window turns it on unless you untick **Open Puddle Jumper when I sign in** under **Options**, and so does setting sharing up unless you turned it off; Settings turns it off.
- Once you have chosen whether it starts when you sign in, in the setup window or in Settings, one value in your own part of the Windows registry that holds the choice.
- While **Check for new versions** is off, one value in your own part of the Windows registry that says so. Turning it on again removes it.
- A file only if you choose to save one with **Save a record for troubleshooting** in About, where you choose.

**Keep logs** in Settings turns the logs and the note off. Once it is off, **Delete logs…** deletes what was kept; the totals stay.

**Remove Puddle Jumper…** in Settings removes all of this, except a file you saved yourself and the values that hold your two choices (checking for new versions, when off, and starting when you sign in), which stay so that the choices hold if Puddle Jumper is installed again. Removing it from Windows' list of apps does the same, except that it leaves sharing the Chappa'ai app set up (with its totals and logs), and sharing that could not be stopped within about a minute. A sign-in value is removed only for accounts signed in at the time.

## What its window and tray contact

The sharing on your own PC, and one address on the internet: Puddle Jumper's list of releases on GitHub, `https://github.com/sgc-labs/PuddleJumper/releases.atom`. It asks for it a while after Puddle Jumper starts, then about once a day while it runs, and when you press **Check for a newer version** in About. The request carries no account, no cookie and nothing that identifies you or your PC; GitHub sees your internet address, as any website does, and GitHub's own privacy statement governs what it does with it. If a newer version is out, Puddle Jumper says so and offers **Open the download page**. It never downloads or installs anything. **Check for new versions** turns those checks off. It is in Settings. The setup window has it too, on a first install only, under **Options**; an update, a repair and a silent install leave your choice as it is. The button in About still asks when you press it.

The window opens a web page only when you press a button for one: Source code in About, Open the legal FAQ in About (the Tor Project's legal FAQ for Tor relay operators), Licence or Other software in About when their files are not beside the program, or Open the download page when a newer version is out or a copy that is not installed is refused. The setup program opens Microsoft's .NET Framework 4.8 page only when that is missing from Windows and you say yes to Windows' message.

There are no accounts and no analytics. Updates are never automatic: to update, install the next release.

## Questions

Ask in an issue at https://github.com/sgc-labs/PuddleJumper/issues. If it must not be public, use the private route in [SECURITY.md](SECURITY.md).

## What was checked, and what was not

Checked against the code: the servers the sharing program contacts (the Tor Project's Snowflake library, version 2.15.4, used unchanged); the files kept, their folders and sizes; the Keep logs and Delete logs switches; that the window and tray contact only the sharing on this PC and the one list of releases, apart from links you press; what that one request carries, and that nothing is downloaded or installed by it. Not checked: what the Tor Project, Google or BlackBerry do with an address once they have it; their own policies govern that. A lawyer has not read this text.
