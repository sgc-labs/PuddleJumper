# Puddle Jumper 0.8.0 beta (pre-release): release notes

Published 5 Dec 2026, shortened the next day. The text between the two rules is the release page. The longer first text, with the source of each sentence, is in [an earlier version of this file](https://github.com/sgc-labs/PuddleJumper/blob/312bc914651fcc8df6e083af8d008ac62aa8c494/docs/release-notes-puddle-jumper-0.8.0-beta.md).

---

**Out of date. Use [Puddle Jumper 0.9.0](https://github.com/sgc-labs/PuddleJumper/releases/tag/puddle-jumper-v0.9.0) instead.** Only the newest release is supported.

## Puddle Jumper 0.8.0 beta

**An early test version.** Please try it and tell us what goes wrong on the [issues page](https://github.com/sgc-labs/PuddleJumper/issues). Report security problems privately, as `SECURITY.md` says. Version 0.9.0 will follow.

Puddle Jumper lets people in countries that block the internet reach the Tor network through your PC. You press **Set up** once and it runs in the background. You don't need a server, router settings or an open browser tab.

### Install

1. Download `PuddleJumper-win.msi` below and run it.
2. This beta is not signed, so Windows will warn you. Choose **More info**, then **Run anyway**.
3. Open Puddle Jumper from the Start menu and press **Set up**. You need an administrator account.

It can't be installed if Smart App Control is switched on. To remove it, use Settings > Apps, or **Remove Puddle Jumper** in its own Settings. Sharing is removed with it.

### Before you set it up

- The people you help, and the Tor Project's servers, can see your PC's internet address. Google's and BlackBerry's servers also help set up each connection.
- It uses your internet data. Check your provider's terms, and ask first if the connection belongs to work, school or someone else.
- It doesn't make your own browsing private.
- If you run a Tor bridge on this PC, don't use Puddle Jumper there.

### Known problems

- It has the old logo. A new one comes in 0.9.0.
- It doesn't update itself. To update, install the next version over this one.
- It has only been tested on Windows 11, on one PC and in a virtual machine.
- Antivirus programs may wrongly flag it (#3).
- If you raise **Limit people at once** in Settings while people are connected, sharing restarts and drops them. 0.9.0 waits until nobody is connected (#75).
- More problems are on the [issues page](https://github.com/sgc-labs/PuddleJumper/issues).

### Check the download (optional)

In PowerShell, run `Get-FileHash "$HOME\Downloads\PuddleJumper-win.msi"`. The result must match `SHA256SUMS.txt` below.

Free software (GPL-3.0-or-later). Not made or endorsed by the Tor Project.

---
