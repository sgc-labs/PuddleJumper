# Changelog

Newest first. Downloads are on the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases).

## [0.9.1] - 2026-12-22

After updating, press **Update Snowflake…** to get the changes to sharing itself.

### Added

- A note when a newer version is out, and a switch to stop checking
- Pausing on a limited-data connection, such as a phone's hotspot (from Windows 10 version 2004)
- Past months: connections and data for the last 24 months
- **Put back Snowflake…**, for when an antivirus has removed it
- The name of the file to allow when an antivirus blocks Snowflake
- **Is it safe for me?** in About, with answers to common questions
- Setup options: check for new versions, open at sign-in, desktop shortcut
- **Start sharing now**, for the first minutes after the PC starts
- **Pause sharing and close Puddle Jumper** in the tray menu
- **Remove what is left…**, for sharing whose program is gone
- A reminder to remove sharing before taking a laptop to work, school or a country that blocks Tor
- What sharing is doing, and whether Windows Firewall is on, in the log file

### Changed

- **Set up**, **Continue sharing** and **Switch sharing on** are now all **Start sharing**
- **Remove sharing but keep the app…** is now **Remove sharing…**
- Windows open where you left them
- Only the account that started sharing can see its status or change its settings; an administrator can still remove it
- Standard accounts are told that an administrator has to start sharing
- A failed install, update or repair offers **Try again**
- Clearer window edges and removal buttons in high contrast
- Plainer wording in the windows, setup and error messages
- Settings no longer shows the list of countries

### Fixed

- Changing the time zone could restart the monthly data limit
- A wrong clock could lose the date your totals started
- Stopping sharing dropped finished connections from the counts
- Sharing did not start if another program used its status page's port
- Undoing an update could end a pause
- The window could say "Not running" when it could not tell
- An interrupted setup or removal could get in the way of the next one
- Removing the app also removes sharing that 0.9.1 could not finish setting up
- The **Remove** buttons could remove sharing that another app started
- Starting sharing the first time turned opening at sign-in back on after you had turned it off in Windows
- The notice on Windows Home mentioned a speed limit it does not have
- The main window's figures wrapped badly at the largest text size
- The sharing program could not save its crash log
- The tray icon stayed after setup closed Puddle Jumper

## [0.9.0] - 2026-12-14

After updating from the beta, press **Update Snowflake** to get the changes to sharing itself.

### Added

- One setup program, with a window that says what Puddle Jumper does before it installs
- Updating from the 0.8.0 beta in place, with sharing and settings kept
- A Windows Firewall rule that keeps the people you help off your home network
- A new logo
- A check for the Windows 10 updates Puddle Jumper needs
- "Starting soon" in the first minutes after the PC starts

### Changed

- **Update sharing** is now **Update Snowflake**
- Raising the limit on people waits until nobody is connected
- The second figure counts from when you set sharing up, if that was partway through the period
- The copy the 0.8.0 beta kept in your own account is removed, if nothing else is in its folder

## [0.8.0 beta] - 2026-12-05

### Added

- Sharing with one button, **Set up**
- Current status in the window and the tray
- Starting and pausing, from the window or the tray
- Connections and data, for today and for the period
- The countries that finished connections came from
- Limits on people at once, monthly data and speed (no speed limit on Windows Home)
- Pausing on battery
- Sharing that starts with Windows
- Removing sharing alone, or the whole app
