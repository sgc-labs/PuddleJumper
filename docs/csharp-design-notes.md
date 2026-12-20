# C# design notes

Longer reasons that the code comments point to by section name.

## Uninstalling through the setup

The setup bundle (installer\Bundle.wxs) installs the app, and the bundle's entry is the one in Windows' list of installed apps. WiX's Burn keeps a copy of the setup in ProgramData's Package Cache and names it in the entry's BundleCachePath. Running Windows Installer on the MSI inside would leave the setup's entry behind. The app finds the entry by BundleUpgradeCode, which is the same in every version. It uses only an answer of exactly one program in the Package Cache, which only administrators can change. Otherwise, and for any copy that is not the installed one, it opens the Installed apps page and tells the person what to press.

## Setup notice keyboard and reader

The keyboard starts on the heading and neither button is the default, so Enter agrees to nothing, even when it is still held down from the button that opened the window. Enter on Set up works once Tab reaches it. A screen reader hears the consent once: the heading is named with the question and every line, the window has no description repeating it, and the visible lines are left out of the automation tree. Pointing at the lines finds the heading. What a screen reader actually says has not been tested.

## Sources of the safety answers

The sharing program only passes on other people's traffic (snowflake\host\host.go), so the user does not use Tor. Helpers reach the PC over WebRTC, whose data channels are always encrypted with DTLS. Data goes on to the Tor Project's server only over TLS (RelayDomainNamePattern and no AllowNonTLSRelay in host.go). Tor's own encryption sits inside both. That the internet provider sees connections but not content follows from this encryption. No Tor Project page says it. The VPN request comes from the Tor Project's support page on running a Snowflake proxy, and Windows Home applies no speed limit. The legal answer points to the Tor Project's "Legal FAQ for Tor Relay Operators". That FAQ covers United States law and is not legal advice. The travel answer says remove, not pause, because sharing starts after Windows starts and a pause ends at a restart.

## Sources of sharing facts

The people helped see the PC's address, as the proxy library's help for its outbound address says. The Tor Project's server that gives out work, its Snowflake server, and two STUN servers (Google's and BlackBerry's) also learn it. Visitors' data goes through the PC only to the Tor Project's Snowflake server, because the proxy host allows no other destination. Sites they visit see a Tor exit relay's address, as the Tor Project's "Types of relays" page says. The description of Tor follows the Tor Project's "What is Tor?".

## Setup window wording

The setup window follows sections 10 and 11 of DESIGN_SYSTEM.md and the Setup window section of docs/design/puddle-jumper-design.md. Each page makes one statement, with a short line that aims for eight words. Facts a person must see before installing are shown. The rest sits behind Learn more. Words shared with the app are tested against the app's own.
