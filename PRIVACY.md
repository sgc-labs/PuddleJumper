# Privacy

What Puddle Jumper shares, keeps and contacts, from version 0.9.4. It is made by SGC Labs, not by the Tor Project. There are no accounts and no analytics.

## Who can see your internet address

While you share:

- The people you help
- The Tor Project's servers: one matches people with volunteers, one checks your network, and the Snowflake server passes people's traffic on
- Two servers that help find your PC's public address, one run by Google and one by BlackBerry

GitHub sees it too, when Puddle Jumper checks for or downloads a new version.

The sites those people visit do not see it.

The network check runs when sharing starts and once a day. It sends your PC's network addresses to the Tor Project's server that matches people with volunteers, including the ones used only inside your home.

## What passes through your PC

Other people's data, encrypted. It goes to the Tor Project's Snowflake server and nowhere else. Puddle Jumper cannot read it and does not save it.

## What is kept on your PC

| What | Where |
|---|---|
| Your settings, and the totals of connections and data, with each month's for the last 24 months and each day's for the last 30 days | `ProgramData\SGC Labs\Snowflake` |
| The connections and data of today and this month, and whether the Tor Project's servers answered when last checked, written once an hour for every account on the PC to read. The last ones written stay until sharing is removed | sharing's own part of the Windows registry |
| When you last stopped sharing, until you start it again | the same folder |
| A log, about 2 MB at most, with addresses removed | the same folder |
| A log of crashes, in two files that are about 1.3 MB at most together. The newest crash can hold internet addresses, yours or other people's, until the sharing program next starts | the same folder |
| A random key for sharing's status page, made new each time the sharing program starts | the same folder |
| A note of each change made with your permission, 32 KB at most, with no names, paths or addresses. Every account on the PC can read it | `Program Files\PuddleJumper\current\support` |
| Whether it opens when you sign in, its theme, whether its windows stay on top, whether it checks for new versions, whether you have started or stopped sharing before, and the last version you opened | your own part of the Windows registry |
| Where you last left its windows, and their size | `AppData\Local\SGC Labs\Puddle Jumper` |
| A new version's setup file, until soon after the update | `AppData\Local\SGC Labs\Puddle Jumper\Updates` |
| A log file, only if you press **Save a log file…** in About | where you choose |
| Setup's own logs, with your Windows account name and this PC's name in them | your Temp folder, in files whose names start with `Puddle_Jumper_` |

Every account can also see whether sharing is on. When it waits because the settings were reset or the data count was lost, they can see which. Only administrators and at most one other Windows account can see the other numbers and the settings.

Days older than 30 days are no longer shown. They are deleted once sharing's Windows service has run for an hour without a break, even if sharing is stopped.

It keeps no list of the people you help. It counts connections by country only while sharing runs, and never writes that count to disk.

**Keep logs** in Settings turns the logs and the note off. Once it is off, **Delete logs…** deletes what was kept. The totals stay. A few errors, such as sharing that can't start, still go to Windows' own event log.

## What removing it leaves behind

**Remove Puddle Jumper…** in Settings, or Windows' list of apps, removes all of this except:

- A log file you saved.
- Setup's own logs in your Temp folder. You can delete them.
- What went to Windows' own event log.
- Another account's choices, and its entry that opens Puddle Jumper at sign-in, if that account is not signed in at the time.
- Where other accounts left the windows. Yours can stay too: when an IT tool or an administrator prompt removes Puddle Jumper without asking anything, when a setup file run as administrator removes it, when the built-in Administrator account removes it, when User Account Control is turned off, or when the removal needs a restart. That is `windows.json`, and a setup file if an update was cut short. You can delete both.

Both also leave sharing that another SGC Labs program set up. **That sharing can keep running.**

If Windows cannot stop or remove Puddle Jumper's own sharing, the removal fails and Puddle Jumper stays: restart Windows, then remove it again. In rare cases the sharing program keeps running although Windows says it stopped. It then ends when Windows restarts, but its folder can stay. The folder can also stay when the sharing program was slow to stop: setup's last page then says where it is. Sharing from 0.9.0 or older that was never updated can stay, and nothing says so.

If something else could not be removed, the removal still finishes, and some of this can stay:

- The folder `C:\ProgramData\SGC Labs\Snowflake`, with settings, totals and logs, or only the files another program held open. Also `Snowflake.kept` beside it, with settings and totals. Setup's last page and its log name what is there.
- The speed limit, the firewall rule and the event log's entry for sharing. Nothing says so.
- What each signed-in person chose, and the entry that opens Puddle Jumper at sign-in. Nothing says so.

To clear it, install Puddle Jumper again, then remove it again. If the folder is still there, an administrator can delete it.

## Checking for new versions

Puddle Jumper asks GitHub for its [list of releases](https://github.com/sgc-labs/PuddleJumper/releases.atom) a while after each start, then about once a day, and when you press **Check for a newer version** in About.

- The request has no account, no cookie and nothing that identifies you or your PC. GitHub sees your internet address, as any website does.
- When one is out, it also reads that release's details. It downloads the new version only when you press **Update**.
- To turn off the automatic check, turn off **Check for new versions** in Settings, or **Let Puddle Jumper check for new versions** under **Options** when you first install.

Any other web page opens only when you press a button or a link for it. **Report a problem** in About opens GitHub's forms, and what you post there is public.

## Not checked

What the Tor Project, Google, BlackBerry or GitHub do with an address once they have it: their own policies cover that. A lawyer has not read this page.

Questions are welcome in [an issue](https://github.com/sgc-labs/PuddleJumper/issues). For anything that should stay private, see [SECURITY.md](SECURITY.md).
