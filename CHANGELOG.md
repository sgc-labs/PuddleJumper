# Changelog

What changed in each version of Puddle Jumper, newest first. Each line is one change you can see or feel.

A **Highlights** part is only there for the big changes. The app shows the entry for the version you run: in **About**, and from the **What's new** button after an update when the entry has Highlights.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Downloads and release notes are on the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases).

## [0.9.1] - not released yet

### Highlights

- It tells you when a new version is out, and offers the download page. It never downloads or installs anything.
- It can pause while this PC is on a limited-data connection, such as a phone's hotspot.
- Past months in the main window shows the connections and data of up to 24 months that have ended.

### Added

- A **Check for new versions** switch in Settings. A first install has it under **Options**, with **Open Puddle Jumper when I sign in to Windows**, **Add a desktop shortcut** and a link to the privacy policy.
- It says when an antivirus has removed or blocked Snowflake, with a button to put it back or to open Windows Security.
- **Is it safe for me?** in About answers the questions people ask before they share.
- The log file says more: what the sharing program is doing, and whether Windows Firewall is on.
- Its windows open where you left them.
- A standard account is told an administrator has to set up sharing, instead of being offered a button that can't work.
- A short line beside Paused says that a restart of this PC ends the pause.

### Changed

- The data figure is called "data used", and a PC that has helped nobody says 0.
- The connection figures say "this month" for the month so far, and "since" a date only when counting began later.
- Several error and warning lines say what is wrong and what to do, in plainer words.
- The file you save for troubleshooting is called the log file everywhere.
- Settings does not show the list of countries for now.
- After an update, only the Windows account that set up sharing can see how sharing is going. Other accounts are told that someone else set it up.

### Fixed

- The sharing program saves its crash log again.
- Changing your PC's time zone no longer restarts the monthly data limit.
- A wrong clock no longer loses the date your totals started.
- Setting up or removing sharing now handles a speed limit left behind when a removal was cut short.
- **Set up** no longer turns on opening at sign-in when you turned it off in Windows' Startup apps.
- On Windows Home, the notice before setting up no longer speaks of a speed limit. That edition does not have one.
- The **Remove** buttons leave sharing that another app set up as it is.
- At the largest text size, the figures in the main window stay on one line and past months stay readable.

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
