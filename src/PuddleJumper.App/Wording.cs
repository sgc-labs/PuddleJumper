// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// What sharing means, said the same way wherever the app says it (the About window, the confirmation before Set up and the README).
/// Each fact is from the code or the proxy library (the table in <c>docs\release-notes-puddle-jumper-0.9.0.md</c> names the source of each):
/// the people helped see the PC's address (the library's own help for its outbound address); the Tor Project's server that gives out work
/// and checks the network, and its Snowflake server, and two STUN servers (Google's and BlackBerry's) all learn it; and the visitors' data
/// goes through the PC to the Tor Project's Snowflake server only (the proxy host allows no other destination).
/// </summary>
internal static class SharingNotice
{
    /// <summary>Who sees the PC's address.</summary>
    internal const string Address = "People you help can see this PC's network address, as with any Snowflake proxy. So can the Tor Project's servers the proxy talks to, and two servers, one run by Google and one by BlackBerry, that help it find that address.";

    /// <summary>Whose data passes through the PC, and where it goes.</summary>
    internal const string Data = "What the people send passes through this PC to the Tor Project's Snowflake server, and nowhere else. It is other people's data, and Puddle Jumper does not show it to you.";

    /// <summary>What the About window says: both facts.</summary>
    internal const string Both = Address + " " + Data;
}

/// <summary>What pausing and continuing do, in the words the buttons and the tray give a screen reader (the facts: <c>docs\proxy-host-facts.md</c>).</summary>
internal static class PauseNotes
{
    /// <summary>What Pause does: the run is stopped, so anyone connected is dropped; a pause is kept only until Continue or until Windows restarts.</summary>
    internal const string PauseHelp = "Stops the proxy helping people, and disconnects anyone using it now, until you continue it or Windows restarts.";

    /// <summary>What Continue does: a new run waits at least 3 minutes after the last one stopped, so it may not start at once.</summary>
    internal const string ContinueHelp = "Lets the proxy help people again. It can take a few minutes to start.";
}

/// <summary>
/// The confirmation shown before the proxy is set up, so nothing is shared before the person has read what it shares, with whom, the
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

    /// <summary>The window's heading.</summary>
    internal const string Heading = "Set up the proxy on this PC?";

    /// <summary>What it is.</summary>
    internal const string What = "Puddle Jumper will set up a Snowflake proxy. It is a small program from the Tor Project that lets someone whose internet is censored connect through your internet connection for a little while, then move on.";

    /// <summary>The choices it starts with (the same numbers <see cref="MainWindow.SetupArguments"/> sends).</summary>
    internal static string Defaults => $"It starts with {People} people at once, no monthly limit, no speed limit, and paused while this PC runs on battery. You can change all four in Settings.";

    /// <summary>That it starts with Windows, and how to stop it.</summary>
    internal const string StartsWithWindows = "The proxy starts by itself a short while after Windows starts, whether or not Puddle Jumper is open. To stop it for now, press Pause; it helps again if Windows restarts. To take it off this PC, open Settings and choose Remove the proxy.";

    /// <summary>What comes next.</summary>
    internal const string Next = "Windows will ask for your permission next.";

    /// <summary>The paragraphs, top to bottom.</summary>
    internal static IReadOnlyList<string> Paragraphs => [What, SharingNotice.Address, SharingNotice.Data, Defaults, StartsWithWindows, Next];
}
