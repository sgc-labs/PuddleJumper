# Changelog

Newest first. Downloads are on the [Releases page](https://github.com/sgc-labs/PuddleJumper/releases).

## [0.9.4] - not released yet

### Added

- A faint light where the edges will meet, when you drag a window near another or the screen's edge

### Changed

- The switches in Settings are at the end of their rows
- Settings, About and the numbers for today are buttons on the main window
- Settings, About and Connections open in the middle of the window you opened them from, not where you left them
- About opens without scrolling, and shows the licence and warranty at once
- Settings no longer has a card about countries. The lists come with each version
- The ring fills while sharing starts, and while setup installs, updates or repairs
- Setup says that an update or a removal can take a few minutes
- The craft's trail fades when it stops
- Windows line up from a little further away
- Setup's first page is shorter. Its Options say who checks for new versions, and when
- The message about a Tor bridge says not to share on the same internet connection
- Point at the icon by the clock during a warning, and its card says more about it

### Fixed

- A sharing program that did not stop could hold up **Update sharing** or a removal. Now it is ended, or you are asked to restart Windows
- One way for another account on the PC to hold up a change
- A change could start while another program held one of Puddle Jumper's files, and stop halfway
- **Start sharing** could go ahead when other accounts could change sharing's folder
- A repair could leave sharing switched on in Windows after someone had switched it off
- What was shared just before a repair could be missing from the month's data
- A few people could be missing from the count when sharing stopped
- Connections could name countries as the biggest that had half of the connections or fewer, and the United Kingdom twice
- About said that Stop sharing lasts through a restart, also with an older sharing program that forgets it
- In setup, a double click could press a button on the next page
- With a slow double click set in Windows, **Update** could be cancelled at once
- With a full disk, an update could say only that it did not start
- A removal could leave an empty folder
- When the download page did not open, its address could not be copied from the message
- The tray icon was coarse on screens at 200%
- The title bar kept the picture's colour when a message or the page itself was under it
- An error in the tray icon's menu could close Puddle Jumper
- The tray icon's card could stay open after a click, or not come again after its menu had closed
- **Esc** in the tray icon's menu did not give the keyboard back to the icons

## [0.9.3] - 2026-12-29

### Added

- **Update**, which downloads a new version and starts its setup
- Connections in a window of its own, with the last 30 days as bars
- A title bar button that sends the window to a corner or the middle
- Windows that line up with each other, and with the edge of the screen, when you drop them near
- A theme in Settings: light, dark or the same as Windows
- **Keep on top of other windows** in Settings
- The numbers for today and this month, for every account on the PC while sharing is on
- Today's connections and data, when you point at the tray icon
- A speed limit on Windows Home
- A message when this PC is offline
- A message when Windows Firewall is off, or blocks sharing
- A message when the Tor Project's server is blocked for this PC
- A message when sharing is not up to date, with a button to update it
- A note in About when your version was withdrawn
- A line at the end of a removal when files of sharing are left

### Changed

- A smaller main window: how sharing is, and one button
- A picture that shows when somebody is connected
- **Learn more** opens its text in the window itself
- The tray menu shows the state and opens Connections
- A light title bar in light mode
- A new setup window, drawn like the app's other windows
- The speed limit holds what is received too, not only what is sent
- With a data limit set, sharing waits for you when the data count was lost
- After settings had to be reset, sharing waits until you save them
- The Tor Project's Snowflake library is 2.15.5

### Fixed

- No window opened when Windows had no taskbar yet
- Sharing could stay idle for hours after the internet came back
- Sharing could hang while it checked the network
- A damaged totals file could let a month go over its data limit
- With a data limit, totals could stay unsaved with no message
- A clock that was ahead could hold the data limit for months
- A damaged settings file could lose the speed limit with no message
- A stop pressed just as sharing ended by itself could be lost
- One thing a removal could not take could leave the rest behind too
- A held Enter key could press more than one button
- The window could stop answering for some seconds while Windows opened a page
- A press on the main window's button could be lost while Settings opened
- The tray menu did not answer the keyboard after a right click
- The tray menu could close by itself the first time it was opened
- Enter, Space and Shift+F10 did nothing on the tray icon in Windows 10
- A right click on the tray icon could open the window, not the menu, in Windows 10
- A Puddle Jumper notification could cover the tray menu
- "Updated to" could show after the same version was installed again
- About could open higher than where it was left

## [0.9.2] - 2026-12-24

### Added

- Sharing that is ready as soon as Puddle Jumper is installed, and off until you press **Start sharing**
- **Stop sharing**, which keeps it off, even after a restart
- Starting and stopping for every account on the PC, with no administrator needed
- **Stop sharing** while it is paused by itself, and when something went wrong
- Since when sharing has been stopped
- Who will connect and what they can see, in the window before you first share
- **What's new**, in About and after an update
- **Report a problem** in About, which opens the forms on GitHub
- A message when damaged settings had to be reset

### Changed

- **Pause sharing** and **Remove sharing…** give way to **Stop sharing**
- Installing a new version updates sharing too, so **Update Snowflake…** is gone
- **Start sharing** puts back missing parts, in place of **Put back Snowflake…** and **Remove what is left…**
- Removing Puddle Jumper asks for Windows' permission once, not twice
- The tray menu has one way to close, which says when sharing stays on
- Advice for work, school or abroad: press **Stop sharing** before you go
- Fewer words in every window
- The setup program says what is deleted when you remove Puddle Jumper
- Accounts that see no numbers are told that sharing may be paused
- An update sets up sharing that was removed, and leaves it stopped

### Fixed

- Setting up or updating sharing could look for a file where another account chose
- The warning about a Tor bridge could be missing on some PCs
- **Cancel** pressed late in an update could remove Puddle Jumper with its settings
- An open window could miss that sharing's files were gone
- A start or a change that failed could leave sharing in the wrong state
- The window could say sharing continues at midnight when it waits for next month
- Settings could say that logs were turned off when nothing was saved
- A failed repair could say everything was put back when it was not
- A removal that failed or was stopped did not say that settings and totals may be deleted
- Small faults in saving choices and in noticing an update
- The main window had no room to spare in high contrast
- The tray menu could say sharing stays on after it had paused
- The highlighted line in the tray menu was hard to see

### Security

- Another account on the PC could choose where Puddle Jumper looks for a file with administrator rights ([GHSA-698x-rp5h-xprm](https://github.com/sgc-labs/PuddleJumper/security/advisories/GHSA-698x-rp5h-xprm))

## [0.9.1] - 2026-12-22

After updating, press **Update Snowflake…** to get the changes to sharing itself.

### Added

- A note when a newer version is out, and a switch to stop checking
- Pausing on a metered connection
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

### Security

- Setting up sharing, when cut short, could let another account choose the program Windows runs for it ([GHSA-xmxr-c569-qj6v](https://github.com/sgc-labs/PuddleJumper/security/advisories/GHSA-xmxr-c569-qj6v))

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
