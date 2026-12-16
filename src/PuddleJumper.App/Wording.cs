// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// What Puddle Jumper is and what sharing means, said the same way wherever the app says it: <see cref="What"/> opens the account behind the setup notice's "Exactly what is shared" and the
/// README, and About shows <see cref="Both"/> in its small print (About's own line on show is <c>AboutWindow.Sentence</c>). Snowflake may be named wherever it helps a person (issue sgc-labs/Chappaai#234: here, in
/// <see cref="Data"/>, About's small print, the README and the store listing); the windows' own controls keep plain words ("sharing"), and no window says "proxy".
/// Each fact is from the code or the proxy library (the table in <c>docs\release-notes-puddle-jumper-0.9.0.md</c> names the source of each):
/// the people helped see the PC's address (the library's own help for its outbound address); the Tor Project's server that gives out work
/// and checks the network, and its Snowflake server, and two STUN servers (Google's and BlackBerry's) all learn it; and the visitors' data
/// goes through the PC to the Tor Project's Snowflake server only (the proxy host allows no other destination). From there it goes on through Tor, so the sites people visit see the address of
/// a Tor exit relay, not this PC's ("Sites they visit see a Tor address, not yours", #171, #182; the Tor Project's "Types of relays": sites "will see the IP address of the exit relay"). What Tor is follows the
/// Tor Project's own "What is Tor?": a network of relays run by volunteers that keeps the sites people visit from learning where they are.
/// </summary>
internal static class SharingNotice
{
    /// <summary>What Puddle Jumper is for, in the words the About window, the setup notice and the README's first paragraph use.</summary>
    internal const string What = "Puddle Jumper lets you help people in countries that censor the internet. They can connect to the Tor network through your PC. It uses Tor's Snowflake technology, and is not made by the Tor Project. Tor is a network, run by volunteers, that keeps the sites people visit from learning where they are.";

    /// <summary>Who sees the PC's address.</summary>
    internal const string Address = "People you help can see this PC's network address. So can the Tor Project's servers Puddle Jumper talks to, and two servers, one run by Google and one by BlackBerry, that help it find that address.";

    /// <summary>Whose data passes through the PC, and where it goes.</summary>
    internal const string Data = "What the people send passes through this PC, encrypted, and goes only to the Tor Project's server. It is other people's data, and Puddle Jumper cannot read it. Sites they visit do not see your address.";

    /// <summary>What the About window says: both facts.</summary>
    internal const string Both = Address + " " + Data;

    /// <summary>
    /// The answer to "can the people I help reach my files?", as strong as the code and no stronger: the sharing program only passes what they send to the Tor Project's Snowflake server
    /// (it has no way to read this PC's files and nothing in it opens one), so no one who connects is given a way to them through it. Said on Set up and on the installer's first page,
    /// and a test holds the two the same (issue #12).
    /// </summary>
    internal const string NoFiles = "Nobody who connects can reach your files through Puddle Jumper.";
}

/// <summary>
/// A cautious beginner's questions before they share, answered in About behind "Is it safe for me?" (sgc-labs/PuddleJumper#89), and in the README's "Questions before you share", word for word
/// (<c>PjSafetyAnswersTests</c> holds the two the same). About is the one window a person can open both before Set up and at any time after. Each answer is only as strong as its source:
/// <list type="bullet">
/// <item>Not using Tor: the sharing program only passes on what other people send (<c>snowflake\host\host.go</c>); nothing in Puddle Jumper sends this PC's own traffic anywhere.</item>
/// <item>Encrypted: the people helped reach this PC over WebRTC, whose data channels are always encrypted (DTLS), and it is passed on to the Tor Project's server only over TLS
/// (<c>RelayDomainNamePattern</c> and no <c>AllowNonTLSRelay</c> in <c>host.go</c>); inside both is Tor's own encrypted connection, which the sharing program has no key for.</item>
/// <item>Data: no limit until one is set, and the three Settings switches named here (<c>SettingsWindow.xaml</c>); Windows Home applies no speed limit (#93).</item>
/// <item>The address: <see cref="SharingNotice.Address"/>. The internet provider seeing the connections but not their content follows from the encryption above; no Tor Project page says it.</item>
/// <item>Networks: the VPN request is the Tor Project's (its support page on running a Snowflake proxy, as <see cref="PuddleJumper.Core.SnowflakeSummary.VpnMore"/>); the rest is the README's own advice.</item>
/// <item>The law: Puddle Jumper gives no legal advice. <see cref="LegalFaq"/> is "The Legal FAQ for Tor Relay Operators" on the Tor Project's site, which describes "the legal issues surrounding Tor in
/// the United States" and says it "does not constitute legal advice"; no Tor Project page speaks to the law and Snowflake.</item>
/// <item>Travel: the sharing service starts by itself after Windows starts, and a pause ends at a restart (<see cref="SetupNotice.StartsWithWindows"/>), so it says remove, not pause.</item>
/// </list>
/// </summary>
internal static class SafetyAnswers
{
    /// <summary>The name of the closed disclosure in About that holds the answers (the same words are its <c>Header</c> in <c>AboutWindow.xaml</c>, where the names a document may quote are read).</summary>
    internal const string Header = "Is it safe for me?";

    /// <summary>The disclosure's name for a screen reader and a voice command: its header without the question mark, as no name in the app ends like a sentence (<c>AccessibleNamesTests</c>).</summary>
    internal const string HeaderName = "Is it safe for me";

    /// <summary>One question, shown in bold, and its answer.</summary>
    /// <param name="Question">What a beginner asks.</param>
    /// <param name="Reply">The answer.</param>
    internal sealed record Answer(string Question, string Reply)
    {
        /// <summary>The whole line, as a screen reader is given it.</summary>
        internal string Text => Question + " " + Reply;
    }

    /// <summary>The question about the law, after which About offers <see cref="LegalFaqButton"/>.</summary>
    internal static Answer Legal { get; } = new("Is it legal where I live?", "Puddle Jumper cannot tell you: laws differ by country. The Tor Project has a legal FAQ about United States law, for people who run parts of Tor. It is not legal advice.");

    /// <summary>The answers, top to bottom, as an account that can approve gets them; the README gives the same.</summary>
    internal static IReadOnlyList<Answer> All { get; } =
    [
        new("Do I use Tor myself?", "No. Other people reach the Tor network through this PC. Your own browsing does not go through Tor."),
        new("Can I see what they send?", "No. It is encrypted, and neither you nor Puddle Jumper can read it."),
        new("How much data does it use?", "As much as the people you help need, unless you set a limit. In Settings you can limit data each month, people at once and, except on Windows Home, speed."),
        new("Who can see my network address?", "The people you help, the Tor Project's servers, servers run by Google and BlackBerry, and GitHub when Puddle Jumper checks for new versions. Your internet provider sees these connections, but not what passes through."),
        new("Which networks can I share on?", "Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Pause sharing while a VPN is connected, as the Tor Project asks."),
        Legal,
        new("What if I take this PC to work, school or abroad?", "Pausing does not last past a restart: sharing starts again wherever this PC is. Before using it on a work or school network, or in a country that blocks Tor, open Settings and press Remove sharing but keep the app."),
    ];

    /// <summary>
    /// The answers for a standard account, which has no button to change a limit or remove sharing (sgc-labs/PuddleJumper#221): those name an administrator. Where
    /// it may not pause either, the networks answer leaves pausing to the account that set up sharing, in the status's words (<see cref="SnowflakeSummary.VpnMore"/>).
    /// </summary>
    /// <param name="mayPause">Whether Windows lets this account start and pause sharing (<see cref="ProxyStatus.MayControl"/>).</param>
    internal static IReadOnlyList<Answer> ForStandardAccount(bool mayPause) =>
    [
        All[0],
        All[1],
        All[2] with { Reply = "As much as the people you help need, unless a limit is set. An administrator can limit data each month, people at once and, except on Windows Home, speed." },
        All[3],
        mayPause ? All[4] : All[4] with { Reply = "Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. The account that set up sharing should pause it while a VPN is connected, as the Tor Project asks." },
        All[5],
        All[6] with { Reply = "Pausing does not last past a restart: sharing starts again wherever this PC is. Before using it on a work or school network, or in a country that blocks Tor, ask an administrator to remove sharing." },
    ];

    /// <summary>The Tor Project's page the answer about the law points to.</summary>
    internal const string LegalFaq = "https://community.torproject.org/relay/community-resources/eff-tor-legal-faq/";

    /// <summary>The button under that answer (the same words are its <c>Content</c> in <c>AboutWindow.xaml</c>).</summary>
    internal const string LegalFaqButton = "Open the legal FAQ";

    /// <summary>What a screen reader says the button does.</summary>
    internal const string LegalFaqHelp = "Opens the Tor Project's legal FAQ for Tor relay operators in your browser.";
}

/// <summary>What pausing and continuing do, in the words the buttons and the tray give a screen reader (the facts: <c>docs\proxy-host-facts.md</c>).</summary>
internal static class PauseNotes
{
    /// <summary>What Pause does: the run is stopped, so anyone connected is dropped; a pause is kept only until Continue or until Windows restarts.</summary>
    internal const string PauseHelp = "Stops sharing until you continue or restart this PC. Anyone being helped is moved to another volunteer.";

    /// <summary>What Continue does: a new run waits at least 3 minutes after the last one stopped, so it may not start at once.</summary>
    internal const string ContinueHelp = "Starts sharing again. It can take a few minutes to start.";
}

/// <summary>
/// The confirmation shown before Puddle Jumper is set up, so nothing is shared before the person has read what it shares, with whom, the
/// choices it starts with, that it starts with Windows and how to stop it. The facts follow <c>docs\release-notes-puddle-jumper-0.9.0.md</c>.
/// </summary>
internal static class SetupNotice
{
    /// <summary>The numbers a new proxy starts with: ten people at once, no monthly limit (so any day starts the month), a speed limit of none, paused on battery so a laptop is not drained, and paused on a metered connection so a phone's data is not used.</summary>
    internal const int People = 10;

    /// <summary>No monthly limit.</summary>
    internal const int MonthlyGB = 0;

    /// <summary>The day the (unused) month starts on.</summary>
    internal const int MonthStartsOnDay = 1;

    /// <summary>Whether it pauses on battery.</summary>
    internal const bool PauseOnBattery = true;

    /// <summary>Whether it pauses on a connection Windows calls metered (issue #23).</summary>
    internal const bool PauseOnMetered = true;

    /// <summary>
    /// The window's title (issue #15): what the window is, so a screen reader saying the window's name as it opens says that it comes before anything is set up rather than only the app's name.
    /// The band already shows "Puddle Jumper", so the title bar's text is drawn in the bar's own colour, except in high contrast and on a Windows that cannot colour a title bar (before Windows 11),
    /// where Windows draws the title bar and shows this title. The window is not in the taskbar.
    /// </summary>
    internal const string WindowTitle = "Before setting up Puddle Jumper";

    /// <summary>The window's heading: the question the person answers with Set up or Cancel.</summary>
    internal const string Heading = "Set up Puddle Jumper?";

    /// <summary>The first of the lines always on show: who connects, through what, and that they cannot reach your files.</summary>
    internal const string LineWho = "People whose internet is censored will connect through this PC. " + SharingNotice.NoFiles;

    /// <summary>
    /// The second line: what they can see, who else learns the address (the Tor Project's servers, and the two helper servers run by Google and BlackBerry), and that the person does not
    /// see what passes through (the facts are <see cref="SharingNotice.Address"/> and <see cref="SharingNotice.Data"/>, in full behind <see cref="ExactlyHeader"/>).
    /// </summary>
    internal const string LineSees = "They can see this PC's network address, and so can the Tor Project's servers and servers run by Google and BlackBerry. What they send passes through encrypted, and Puddle Jumper cannot read it.";

    /// <summary>
    /// The third line: that nothing caps data or speed until the person sets a limit in Settings (the setup sends no monthly cap and no speed limit, <see cref="MainWindow.SetupArguments"/>; on Windows Home
    /// Settings offers no speed limit, so the line there is <see cref="LineLimitsHome"/>, issue #93), that it starts with Windows (the sharing service starts by itself after Windows starts), and that it can be paused or removed. How many people at once,
    /// a number a line on show read as a maximum the app imposes (#157), is said with the other choices it starts with in <see cref="Defaults"/>, behind "Exactly what is shared".
    /// </summary>
    internal const string LineLimits = "There is no data or speed limit unless you set one in Settings. It starts with Windows. Pause it any time; remove it in Settings.";

    /// <summary><see cref="LineLimits"/> on Windows Home, which cannot apply a speed limit, so none is spoken of (issue #93).</summary>
    internal const string LineLimitsHome = "There is no data limit unless you set one in Settings. It starts with Windows. Pause it any time; remove it in Settings.";

    /// <summary>The last line: what comes next, so that nobody is surprised by Windows' permission prompt (<see cref="Next"/>).</summary>
    internal const string LineNext = Next;

    /// <summary>
    /// Said on a PC with a battery, before <see cref="LineNext"/> (sgc-labs/PuddleJumper#89): sharing starts by itself after every restart, wherever the PC is by then, and a pause ends at a restart, so
    /// it says remove, not pause. About's "Is it safe for me?" and the README keep the fuller advice (<see cref="SafetyAnswers"/>: the button in Settings, and the README the second one too).
    /// </summary>
    internal const string LineTravels = "Going to work, school or abroad? Remove sharing first.";

    /// <summary>The lines that are always on show, top to bottom: everything a person might refuse over.</summary>
    internal static IReadOnlyList<string> Lines => LinesFor(BatteryPresence.Reported(), RealPc.HomeEdition());

    /// <summary>The lines on show for a PC with or without a battery: only one with a battery is likely to be carried somewhere else.</summary>
    /// <param name="battery">True when this PC has a battery (or Windows could not say).</param>
    /// <param name="home">True on Windows Home.</param>
    internal static IReadOnlyList<string> LinesFor(bool battery, bool home = false)
    {
        string limits = home ? LineLimitsHome : LineLimits;
        return battery ? [LineWho, LineSees, limits, LineTravels, LineNext] : [LineWho, LineSees, limits, LineNext];
    }

    /// <summary>
    /// The consent as a screen reader is given it: the question and every line that is on show, as the name of the heading, where the keyboard starts. It is in the tree once (issue #15): the window has no
    /// description repeating it and the lines on show are left out of the tree, since their words are this name (pointing at them finds the heading); so it is said as the keyboard lands (not on a button, and with no other announcement to
    /// compete), before anything can be agreed to. The buttons carry only <see cref="SetUpHelp"/> and <see cref="CancelHelp"/>.
    /// </summary>
    internal static string Spoken => Heading + " " + string.Join(" ", Lines);

    /// <summary>What a screen reader says the Set up button does: short, since the consent is the heading's name, not the button's.</summary>
    internal const string SetUpHelp = "Sets up Puddle Jumper. Windows asks for your permission next.";

    /// <summary>
    /// Said under the heading after the first Enter pressed while the keyboard is still on the question (sgc-labs/Chappaai#286): neither button is the default, so that Enter agrees to nothing, and a person
    /// who sees nothing happen is told why and where Set up is. It is not part of <see cref="Spoken"/> (the consent is said once, as the keyboard lands) and it is announced once, when it appears.
    /// </summary>
    internal const string EnterHint = "Nothing was set up. Press Tab to reach Set up.";

    /// <summary>What a screen reader says the Cancel button does.</summary>
    internal const string CancelHelp = "Does not set up Puddle Jumper. Nothing is changed.";

    /// <summary>The name of the closed disclosure that holds the whole account, <see cref="Paragraphs"/>.</summary>
    internal const string ExactlyHeader = "Exactly what is shared";

    /// <summary>What it is.</summary>
    internal const string What = SharingNotice.What;

    /// <summary>
    /// The choices it starts with (the same numbers <see cref="MainWindow.SetupArguments"/> sends), said for this PC: pausing on battery is left out of the account on a PC that has no battery (issue sgc-labs/Chappaai#253),
    /// since it does nothing there and Settings does not show it. The setup still sends it, so the setting is the same on every PC. The speed limit is left out on Windows Home, which cannot apply one (issue #93).
    /// </summary>
    internal static string Defaults => DefaultsFor(BatteryPresence.Reported(), RealPc.HomeEdition(), WindowsTellsMetered);

    /// <summary>Whether this Windows has the call the sharing program asks about a metered connection (GetNetworkConnectivityHint, from Windows 10 version 2004, build 19041).</summary>
    internal static bool WindowsTellsMetered => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);

    /// <summary>The choices it starts with, with or without the one that needs a battery, the one Windows Home cannot apply and the one an old Windows cannot tell.</summary>
    /// <param name="battery">True when this PC has a battery (or Windows could not say).</param>
    /// <param name="home">True on Windows Home.</param>
    /// <param name="metered">True where Windows can say a connection is metered (<see cref="WindowsTellsMetered"/>). Before that the sharing program never pauses for it, so it is not said.</param>
    internal static string DefaultsFor(bool battery, bool home = false, bool metered = true)
    {
        string? pause = (battery, metered) switch
        {
            (true, true) => "on battery or a metered connection",
            (true, false) => "on battery",
            (false, true) => "on a metered connection",
            _ => null,
        };
        string limits = home ? "no monthly limit" : "no monthly limit, no speed limit";
        string all = ((home ? 2 : 3) + (battery ? 1 : 0) + (metered ? 1 : 0)) switch { 2 => "both", 3 => "all three", 4 => "all four", _ => "all five" };
        string start = pause is null
            ? $"It starts with {People} people at once{(home ? " and no monthly limit" : ", no monthly limit and no speed limit")}."
            : $"It starts with {People} people at once, {limits}, and paused while this PC is {pause}.";
        return $"{start} You can change {all} in Settings.";
    }

    /// <summary>That it starts with Windows, and how to stop it.</summary>
    internal const string StartsWithWindows = "Puddle Jumper starts sharing by itself a short while after Windows starts, whether or not its window is open. To stop for a while, press Pause sharing; it shares again when you press Continue sharing or this PC restarts. To take it off this PC, open Settings and press Remove Puddle Jumper.";

    /// <summary>What comes next.</summary>
    internal const string Next = "Windows will ask for your permission next.";

    /// <summary>One line of the answer to "Exactly what is shared": what is shared, shown in bold, then who it is shared with.</summary>
    /// <param name="Lead">What is shared.</param>
    /// <param name="Rest">Who gets it, and what that means.</param>
    internal sealed record SharedItem(string Lead, string Rest)
    {
        /// <summary>The whole line, as a screen reader is given it.</summary>
        internal string Text => Lead + " " + Rest;
    }

    /// <summary>
    /// The answer to "Exactly what is shared", first under it (issue #45): what is shared, in three short lines, before what Puddle Jumper is. The facts are
    /// <see cref="SharingNotice.Data"/> and <see cref="SharingNotice.Address"/>, said from the side of what is shared; the last line is only as strong as the code: the proxy
    /// passes the people's data on to the Tor Project's Snowflake server alone (<c>RelayDomainNamePattern</c> in <c>snowflake\host\host.go</c>), it reads no file of the person's,
    /// and what it tells the Tor Project's server that gives out work is about the proxy (its version, its kind of network, how many it is helping), not about the person.
    /// </summary>
    internal static IReadOnlyList<SharedItem> Shared { get; } =
    [
        new("Some of your internet connection.", "What the people you help send passes through this PC, encrypted, and goes only to the Tor Project's server. It is their data, and Puddle Jumper cannot read it. Sites they visit do not see your address."),
        new("This PC's network address.", "The people you help can see it. So can the Tor Project's servers Puddle Jumper talks to, and two servers, one run by Google and one by BlackBerry, that help it find the address."),
        new("Nothing else.", "None of your files, and nothing about you or what you do on this PC."),
    ];

    /// <summary>The paragraphs, top to bottom.</summary>
    internal static IReadOnlyList<string> Paragraphs => ParagraphsFor(BatteryPresence.Reported(), RealPc.HomeEdition());

    /// <summary>The paragraphs for a PC with or without a battery: the three lines of what is shared, then what Puddle Jumper is, the choices it starts with and that it starts with Windows. What comes next is the notice's own last line (<see cref="LineNext"/>), on show above, so it is not said twice (#119).</summary>
    /// <param name="battery">True when this PC has a battery (or Windows could not say).</param>
    /// <param name="home">True on Windows Home.</param>
    internal static IReadOnlyList<string> ParagraphsFor(bool battery, bool home = false) => [.. Shared.Select(item => item.Text), What, DefaultsFor(battery, home), StartsWithWindows];
}
