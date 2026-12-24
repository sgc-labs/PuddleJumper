# C# design notes

Longer reasons that the code comments point to by section name.

## Uninstalling through the setup

The setup bundle (installer\Bundle.wxs) installs the app, and the bundle's entry is the one in Windows' list of installed apps. WiX's Burn keeps a copy of the setup in ProgramData's Package Cache and names it in the entry's BundleCachePath. Running Windows Installer on the MSI inside would leave the setup's entry behind. The app finds the entry by BundleUpgradeCode, which is the same in every version. It uses only an answer of exactly one program in the Package Cache, which only administrators can change. Otherwise, and for any copy that is not the installed one, it opens the Installed apps page and tells the person what to press.


## Sources of the safety answers

The sharing program only passes on other people's traffic (snowflake\host\host.go), so the user does not use Tor. Helpers reach the PC over WebRTC, whose data channels are always encrypted with DTLS. Data goes on to the Tor Project's server only over TLS (RelayDomainNamePattern and no AllowNonTLSRelay in host.go). Tor's own encryption sits inside both. That the internet provider sees connections but not content follows from this encryption. No Tor Project page says it. The VPN request comes from the Tor Project's support page on running a Snowflake proxy. The legal answer points to the Tor Project's "Legal FAQ for Tor Relay Operators". That FAQ covers United States law and is not legal advice. The travel answer says Stop sharing, because a stop is kept in a file and stays through a restart (`docs\proxy-host-facts.md`).

## Sources of sharing facts

The people helped see the PC's address, as the proxy library's help for its outbound address says. The Tor Project's server that gives out work, its Snowflake server, and two STUN servers (Google's and BlackBerry's) also learn it. Visitors' data goes through the PC only to the Tor Project's Snowflake server, because the proxy host allows no other destination. Sites they visit see a Tor exit relay's address, as the Tor Project's "Types of relays" page says. The description of Tor follows the Tor Project's "What is Tor?".

## Setup window wording

The setup window follows sections 10 and 11 of DESIGN_SYSTEM.md and the Setup window section of docs/design/puddle-jumper-design.md. Each page makes one statement, with a short line that aims for eight words. Facts a person must see before installing are shown. The rest sits behind Learn more. Words shared with the app are tested against the app's own.

The last page of a removal names the files of sharing that are still there. Setup looks for them itself, because Windows Installer ignores what the app's helper says. Their folder is closed to ordinary accounts, so setup can see that a name is there and not whose it is. It says an administrator can delete them only where the sharing was Puddle Jumper's as setup started.
