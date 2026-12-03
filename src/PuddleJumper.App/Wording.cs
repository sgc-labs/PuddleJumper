// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// What Puddle Jumper is and what sharing means, said the same way wherever the app says it (the About window, the confirmation before Set up
/// and the README). <see cref="What"/> is the one sentence that names Snowflake; no other window says "proxy".
/// Each fact is from the code or the proxy library (the table in <c>docs\release-notes-puddle-jumper-0.9.0.md</c> names the source of each):
/// the people helped see the PC's address (the library's own help for its outbound address); the Tor Project's server that gives out work
/// and checks the network, and its Snowflake server, and two STUN servers (Google's and BlackBerry's) all learn it; and the visitors' data
/// goes through the PC to the Tor Project's Snowflake server only (the proxy host allows no other destination).
/// </summary>
internal static class SharingNotice
{
    /// <summary>What Puddle Jumper is for, in the words the About window, the setup notice and the README's first paragraph use.</summary>
    internal const string What = "Puddle Jumper lets you help people in countries that block the open internet. While it is running, they can connect to the Tor network through your PC. It uses Tor's Snowflake technology, and is not made by the Tor Project.";

    /// <summary>Who sees the PC's address.</summary>
    internal const string Address = "People you help can see this PC's network address. So can the Tor Project's servers Puddle Jumper talks to, and two servers, one run by Google and one by BlackBerry, that help it find that address.";

    /// <summary>Whose data passes through the PC, and where it goes.</summary>
    internal const string Data = "What the people send passes through this PC to the Tor Project's Snowflake server, and nowhere else. It is other people's data, and Puddle Jumper does not show it to you.";

    /// <summary>What the About window says: both facts.</summary>
    internal const string Both = Address + " " + Data;
}

/// <summary>What pausing and continuing do, in the words the buttons and the tray give a screen reader (the facts: <c>docs\proxy-host-facts.md</c>).</summary>
internal static class PauseNotes
{
    /// <summary>What Pause does: the run is stopped, so anyone connected is dropped; a pause is kept only until Continue or until Windows restarts.</summary>
    internal const string PauseHelp = "Stops sharing, and disconnects anyone Puddle Jumper is helping now, until you press Continue sharing or Windows restarts.";

    /// <summary>What Continue does: a new run waits at least 3 minutes after the last one stopped, so it may not start at once.</summary>
    internal const string ContinueHelp = "Lets Puddle Jumper help people again. It can take a few minutes to start.";
}

/// <summary>
/// The confirmation shown before Puddle Jumper is set up, so nothing is shared before the person has read what it shares, with whom, the
/// choices it starts with, that it starts with Windows and how to stop it. The facts follow <c>docs\release-notes-puddle-jumper-0.9.0.md</c>.
/// </summary>
internal static class SetupNotice
{
    /// <summary>The numbers a new proxy starts with: ten people at once, no monthly limit (so any day starts the month), a speed limit of none, and paused on battery so a laptop is not drained.</summary>
    internal const int People = 10;

    /// <summary>No monthly limit.</summary>
    internal const int MonthlyGB = 0;

    /// <summary>The day the (unused) month starts on.</summary>
    internal const int MonthStartsOnDay = 1;

    /// <summary>Whether it pauses on battery.</summary>
    internal const bool PauseOnBattery = true;

    /// <summary>The window's heading: the question the person answers with Set up or Cancel.</summary>
    internal const string Heading = "Set up Puddle Jumper?";

    /// <summary>The first of the lines always on show: who connects, and through what.</summary>
    internal const string LineWho = "People whose internet is censored will connect through this PC.";

    /// <summary>
    /// The second line: what they can see, who else learns the address (the Tor Project's servers, and the two helper servers run by Google and BlackBerry), and that the person does not
    /// see what passes through (the facts are <see cref="SharingNotice.Address"/> and <see cref="SharingNotice.Data"/>, in full behind <see cref="ExactlyHeader"/>).
    /// </summary>
    internal const string LineSees = "They can see this PC's network address, and so can the Tor Project's servers and servers run by Google and BlackBerry. What they send passes through, and Puddle Jumper does not show it to you.";

    /// <summary>The third line: how many at once (the number the setup sends), that nothing caps data or speed (the choices in <see cref="Defaults"/>), that it starts with Windows, and that it can be paused or removed.</summary>
    internal static string LineLimits => $"Up to {People} at once, with no data or speed limit. It starts with Windows. Pause or remove it any time.";

    /// <summary>The fourth line: what comes next, so that nobody is surprised by Windows' permission prompt (<see cref="Next"/>).</summary>
    internal const string LineNext = Next;

    /// <summary>The lines that are always on show, top to bottom: everything a person might refuse over.</summary>
    internal static IReadOnlyList<string> Lines => [LineWho, LineSees, LineLimits, LineNext];

    /// <summary>What a screen reader says for the window and for the button that has the keyboard: the question and every line that is on show (so the consent is heard before Set up can be pressed).</summary>
    internal static string Spoken => Heading + " " + string.Join(" ", Lines);

    /// <summary>The name of the closed disclosure that holds the whole account, <see cref="Paragraphs"/>.</summary>
    internal const string ExactlyHeader = "Exactly what is shared";

    /// <summary>What it is.</summary>
    internal const string What = SharingNotice.What;

    /// <summary>The choices it starts with (the same numbers <see cref="MainWindow.SetupArguments"/> sends).</summary>
    internal static string Defaults => $"It starts with {People} people at once, no monthly limit, no speed limit, and paused while this PC runs on battery. You can change all four in Settings.";

    /// <summary>That it starts with Windows, and how to stop it.</summary>
    internal const string StartsWithWindows = "Puddle Jumper starts sharing by itself a short while after Windows starts, whether or not its window is open. To stop for now, press Pause sharing; it helps again if Windows restarts. To take it off this PC, open Settings and press Remove Puddle Jumper.";

    /// <summary>What comes next.</summary>
    internal const string Next = "Windows will ask for your permission next.";

    /// <summary>The paragraphs, top to bottom.</summary>
    internal static IReadOnlyList<string> Paragraphs => [What, SharingNotice.Address, SharingNotice.Data, Defaults, StartsWithWindows, Next];
}
