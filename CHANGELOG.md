# Changelog

What changed in each version of Puddle Jumper, newest first. Each line is one change you can see or feel.

A **Highlights** part is only there for the big changes: something a person would notice or must do.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Downloads and release notes are on the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases).

## [0.9.1] - not released yet

### Highlights

- It tells you when a new version is out, and offers the download page. It never downloads or installs anything.
- It can pause while this PC is on a limited-data connection, such as a phone's hotspot. A new setup starts with this on. After an update, press **Update Snowflake…** first, then switch it on in Settings.
- Past months in the main window shows the connections and data of up to 24 months that have ended.

### Added

- A **Check for new versions** switch in Settings. A first install has it under **Options**, with **Open Puddle Jumper when I sign in to Windows**, **Add a desktop shortcut** and a link to the privacy policy.
- It says when an antivirus has removed or blocked Snowflake. If one removed it, Puddle Jumper offers **Put back Snowflake…**. If one blocked it, Puddle Jumper names the file to allow and offers **Open Windows Security** and **Check again**.
- **Is it safe for me?** in About answers the questions people ask before they share.
- The log file says more: what the sharing program is doing, and whether Windows Firewall is on.
- Its windows open where you left them.
- A standard account is told an administrator has to start sharing, instead of being offered a button that can't work.
- Under Paused, and in the tray, a line says that a restart of this PC ends the pause.
- While sharing is on, the tray has two ways to close: **Close Puddle Jumper (sharing stays on)** and **Pause sharing and close Puddle Jumper**. The second pauses sharing until you press **Start sharing** or the PC restarts.
- In the minutes after the PC starts, before Windows starts sharing by itself, **Start sharing now** starts it at once.
- On a PC with a battery, the notice before you start sharing says to remove sharing before going to work, school or a country that blocks Tor.
- When sharing's program is gone but Windows still has it, the window says "Sharing is still in Windows" and offers **Remove what is left…**, then **Start sharing**.
- The new-version note can be put away with **Later**.
- Buttons that always ask Windows for permission show the Windows shield. So do the yes buttons of questions that go straight to it, and those questions say "Windows asks for your permission next."
- An administrator in another Windows account can press **Remove sharing…** to take sharing off this PC for every account, then start sharing again.

### Changed

- **Set up** is now **Start sharing**. The first time, it asks before it starts.
- Its questions before a removal say anyone using sharing moves to another volunteer's computer only while sharing is on.
- The warning about Tor on this PC says first what it found, such as "This PC has a Tor bridge".
- The data figure is called "data used", and a PC that has helped nobody says 0.
- The connection figures say "this month" for the month so far, and "since" a date only when counting began later.
- Several error and warning lines say what is wrong and what to do, in plainer words.
- The file you save for troubleshooting is called the log file everywhere.
- Settings does not show the list of countries for now.
- After an update, only the Windows account that first started sharing can see how sharing is going. Other accounts are told that sharing belongs to another account.
- **Continue sharing** and **Switch sharing on** are now **Start sharing**, in the window and the tray.
- The button in Settings that removes sharing but keeps the app is now called **Remove sharing…**, the same name everywhere.
- When a change is done, its window says what happened, such as "Sharing has started" or "Sharing did not start".
- While a Snowflake update is ready, **Update Snowflake…** is the main button.
- The setup window's pages say more plainly what happened and what to do. A failed install, update or repair offers to try again. When Puddle Jumper does not open at the end, it says to open it from the Start menu.
- Questions that move the people you help say they move to another volunteer's computer.
- Buttons, links, scroll bars and large text look and work the same as in the other SGC Labs apps. In high contrast, windows have an edge, and removal buttons have a second line inside their edge.

### Fixed

- The sharing program saves its crash log again.
- Changing your PC's time zone no longer restarts the monthly data limit.
- A wrong clock no longer loses the date your totals started.
- Starting sharing the first time, or removing it, now handles a speed limit left behind when a removal was cut short.
- Starting sharing the first time no longer turns on opening at sign-in when you turned it off in Windows' Startup apps.
- On Windows Home, the notice before you start sharing no longer speaks of a speed limit. That edition does not have one.
- The **Remove** buttons do not touch sharing that another app started.
- Changing settings and removing sharing from Settings now work only on sharing that the same Windows account set up, as updating Snowflake already did. An administrator in another account can still remove sharing for every account from the main window, which says so first.
- At the largest text size, the figures in the main window stay on one line and past months stay readable.
- Stopping sharing no longer drops connections that had ended from today's and this month's counts.
- Sharing starts even when another program uses the port of its status page.
- When the window cannot read how sharing is going, it no longer says sharing is on, and it still offers **Pause sharing**.
- If an update is undone while sharing is paused, sharing stays paused.
- If the first start is cut short, Windows does not start sharing by itself until its files are in place.
- The first start clears a leftover folder of its own, and replaces an empty one that another account made. If any other folder is in the way, it names the folder and says what to do.
- Removing Puddle Jumper from Windows' list of apps also removes a sharing service left by a setup that was cut short.
- The setup program asks a running Puddle Jumper to close, and ends it only if it is still open after a short wait, so its icon no longer stays by the clock.

## [0.9.0] - 2026-12-14

### Highlights

- One setup program, `PuddleJumperSetup-0.9.0.exe`. Its window says what Puddle Jumper does before it installs anything.
- It replaces the 0.8.0 beta in place. Sharing and your settings are kept.
- A new picture: a small spaceship that has just come out of a ring. It is in the window, in the tray and as the program's icon.

### Added

- On Windows 10 without the latest Windows updates, the installer says so and stops, instead of installing something that would close at once.
- In the first minutes after the PC starts, the window says "Starting soon" and still offers **Start sharing**.
- **Learn more** says that Resource Monitor and your firewall's log may show addresses you do not recognise.

### Changed

- The button that updates the sharing program is called **Update Snowflake**.
- The second figure counts from the start of the period, or from when sharing was set up if that was later.
- The next time you open Puddle Jumper after the update, it removes the small copy the 0.8.0 beta kept in your own account.

## [0.8.0 beta] - 2026-12-05

### Added

- One button, **Set up**, to start sharing. Windows asks for your permission first.
- The window and the tray say in a few words what Puddle Jumper is doing, such as "Ready to share" or "Helping 3 people".
- **Start sharing**, **Pause sharing**, **Continue sharing** and **Switch sharing on**, in the window and in the tray menu.
- Two figures: how many connections there have been, and how much data has passed through. Both are for today and since the period began.
- Once connections have finished, the countries they came from.
- Settings: how many people at once, a monthly data limit and a speed limit (not on Windows Home). On a PC with a battery, it can pause while the PC runs on battery.
- Sharing starts with Windows. Puddle Jumper itself starts when you sign in if you tick "Start when I sign in to Windows" in the tray menu.
- **Remove Puddle Jumper…** and **Remove sharing but keep the app…** in Settings.
