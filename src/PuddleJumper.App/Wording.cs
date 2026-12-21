// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// What Puddle Jumper is and what sharing means, worded the same everywhere the app says it.
/// Window controls say "sharing", never "proxy". <c>docs\release-notes-puddle-jumper-0.9.0.md</c> lists the source of each fact.
/// More: docs/csharp-design-notes.md, "Sources of sharing facts".
/// </summary>
internal static class SharingNotice
{
    /// <summary>What Puddle Jumper is for, in the words the About window, the setup notice and the README's first paragraph use.</summary>
    internal const string What = "Puddle Jumper lets you help people in countries that censor the internet. They can connect to the Tor network through your PC. It uses Snowflake, the program from Tor that does the sharing, and is not made by the Tor Project. Tor is a network, run by volunteers, that keeps the sites people visit from learning where they are.";

    internal const string Address = "People you help can see this PC's internet address. So can the Tor Project's servers Puddle Jumper talks to, and two servers, one run by Google and one by BlackBerry, that help it find that address. GitHub sees it when Puddle Jumper checks for new versions.";

    /// <summary>Whose data passes through the PC, and where it goes.</summary>
    internal const string Data = "What the people send passes through this PC, encrypted, and goes only to the Tor Project's server. It is other people's data, and Puddle Jumper cannot read it. Sites they visit do not see your address.";

    /// <summary>What the About window says: both facts.</summary>
    internal const string Both = Address + " " + Data;

    /// <summary>
    /// Only as strong as the code: the sharing program just passes data to the Tor Project's Snowflake server and opens no files.
    /// Shown on Set up and on the installer's first page; a test keeps the two the same.
    /// </summary>
    internal const string NoFiles = "Nobody who connects can reach your files through Puddle\u00A0Jumper.";
}

/// <summary>
/// A beginner's questions before sharing, answered in About under "Is it safe for me?" and word for word in the README
/// (<c>PjSafetyAnswersTests</c> keeps them the same). About can be opened before Set up and at any time after.
/// More: docs/csharp-design-notes.md, "Sources of the safety answers".
/// </summary>
internal static class SafetyAnswers
{
    /// <summary>Header of the About disclosure that holds the answers; the same words as its <c>Header</c> in <c>AboutWindow.xaml</c>.</summary>
    internal const string Header = "Is it safe for me?";

    /// <summary>Accessible name for the disclosure: the header without the question mark, since no name in the app ends like a sentence (<c>AccessibleNamesTests</c>).</summary>
    internal const string HeaderName = "Is it safe for me";

    /// <summary>One question, shown in bold, and its answer.</summary>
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
        new("Who can see my internet address?", "The people you help, the Tor Project's servers, servers run by Google and BlackBerry that help find this address, and GitHub when Puddle Jumper checks for new versions. Your internet provider sees these connections, but not what passes through."),
        new("Which networks can I share on?", "Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Pause sharing while a VPN is connected, as the Tor Project asks."),
        Legal,
        new("What if I take this PC to work, school or abroad?", "Pausing does not last past a restart: sharing starts again wherever this PC is. Before using it on a work or school network, or in a country that blocks Tor, open Settings and press Remove sharing."),
    ];

    /// <summary>
    /// Answers for a standard account, which cannot change limits or remove sharing, so those answers name an administrator.
    /// If it cannot pause either, the networks answer leaves pausing to the account that set up sharing.
    /// </summary>
    /// <param name="mayPause">Whether Windows lets this account start and pause sharing (<see cref="ProxyStatus.MayControl"/>).</param>
    internal static IReadOnlyList<Answer> ForStandardAccount(bool mayPause) =>
    [
        All[0],
        All[1],
        All[2] with { Reply = "As much as the people you help need, unless a limit is set. An administrator can limit data each month, people at once and, except on Windows Home, speed." },
        All[3],
        mayPause ? All[4] : All[4] with { Reply = "Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. The account that first started sharing should pause it while a VPN is connected, as the Tor Project asks." },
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
    internal const string PauseHelp = "Stops sharing until you start sharing again or restart this PC. Anyone being helped is moved to another volunteer's computer.";

    /// <summary>What Continue does: a new run waits at least 3 minutes after the last one stopped, so it may not start at once.</summary>
    internal const string ContinueHelp = "Starts sharing again. It can take a few minutes to start.";
}

/// <summary>
/// The confirmation before setup, so nothing is shared until the person has read what is shared, with whom,
/// the starting choices, that it starts with Windows, and how to stop it.
/// </summary>
internal static class SetupNotice
{
    /// <summary>
    /// Starting values for a new proxy: ten people at once, no monthly limit (so any day starts the month), no speed limit.
    /// It pauses on battery so a laptop is not drained, and on a metered connection so a phone's data is not used.
    /// </summary>
    internal const int People = 10;

    /// <summary>No monthly limit.</summary>
    internal const int MonthlyGB = 0;

    /// <summary>Unused while there is no monthly limit, so any day would do.</summary>
    internal const int MonthStartsOnDay = 1;

    /// <summary>Whether it pauses on battery.</summary>
    internal const bool PauseOnBattery = true;

    /// <summary>Pause on a connection Windows calls metered, so a phone's data is not used.</summary>
    internal const bool PauseOnMetered = true;

    /// <summary>
    /// The window's name, which a screen reader says as the window opens. It says the window comes before setup, not only the app's name.
    /// The band already shows "Puddle Jumper", so the title bar text is drawn in the bar's own colour.
    /// In high contrast, and before Windows 11 (which cannot colour a title bar), Windows draws the title bar and shows this title.
    /// The window is not in the taskbar.
    /// </summary>
    internal const string WindowTitle = "Before you start sharing in Puddle Jumper";

    /// <summary>The window's heading: the question the person answers with Set up or Cancel.</summary>
    internal const string Heading = "Start sharing?";

    /// <summary>The first of the lines always on show: who connects, through what, and that they cannot reach your files.</summary>
    internal const string LineWho = "People whose internet is censored will connect through this PC. " + SharingNotice.NoFiles;

    /// <summary>Second line: who sees the address, and that nobody here reads the data. The full facts are under <see cref="ExactlyHeader"/>.</summary>
    internal const string LineSees = "They can see this PC's internet address, and so can the Tor Project's servers and servers run by Google and BlackBerry that help find this address. What they send passes through encrypted, and Puddle Jumper cannot read it.";

    /// <summary>
    /// Third line: no data or speed limit until the person sets one in Settings (setup sends none, <see cref="MainWindow.SetupArguments"/>).
    /// Settings on Windows Home offers no speed limit, so there the line is <see cref="LineLimitsHome"/>.
    /// It also says the proxy starts with Windows (the sharing service starts by itself) and can be paused or removed.
    /// The people-at-once number is in <see cref="Defaults"/>, under "Exactly what is shared", because shown here it read as a cap the app imposes.
    /// </summary>
    internal const string LineLimits = "There is no data or speed limit unless you set one in Settings. It starts with Windows. Pause it any time; a restart ends the pause. Remove it in\u00A0Settings.";

    /// <summary><see cref="LineLimits"/> for Windows Home, which cannot apply a speed limit.</summary>
    internal const string LineLimitsHome = "There is no data limit unless you set one in Settings. It starts with Windows. Pause it any time; a restart ends the pause. Remove it in\u00A0Settings.";

    /// <summary>
    /// Shown on a PC with a battery. Sharing starts again after every restart, wherever the PC is, and a pause ends at a restart, so it says remove, not pause.
    /// <see cref="SafetyAnswers"/> holds the fuller advice.
    /// </summary>
    internal const string LineTravels = "Going to work, school or a country that blocks Tor? Remove sharing in Settings first.";

    /// <summary>
    /// The lines that are always on show above "Exactly what is shared", top to bottom: everything a person might refuse over.
    /// <see cref="Next"/> is not one of them: it stands last, under the account and just above the buttons, so it is what is read before pressing one.
    /// </summary>
    internal static IReadOnlyList<string> Lines => LinesFor(BatteryPresence.Reported(), RealPc.HomeEdition());

    /// <summary>Adds <see cref="LineTravels"/> only with a battery, since only such a PC is likely to be carried elsewhere.</summary>
    /// <param name="battery">True when this PC has a battery, or Windows could not say.</param>
    internal static IReadOnlyList<string> LinesFor(bool battery, bool home = false)
    {
        string limits = home ? LineLimitsHome : LineLimits;
        return battery ? [LineWho, LineSees, limits, LineTravels] : [LineWho, LineSees, limits];
    }

    /// <summary>
    /// The consent for a screen reader, as the name of the heading where the keyboard starts, so it is heard before anything can be agreed to.
    /// It is in the tree once: the visible lines are left out of the tree and the window has no description repeating it.
    /// The buttons carry only <see cref="SetUpHelp"/> and <see cref="CancelHelp"/>.
    /// </summary>
    internal static string Spoken => (Heading + " " + string.Join(" ", Lines) + " " + Next).Replace('\u00A0', ' ');   // the no-break spaces only place line breaks

    /// <summary>What a screen reader says the Set up button does: short, since the consent is the heading's name, not the button's.</summary>
    internal const string SetUpHelp = "Starts sharing. Windows asks for your permission next.";

    /// <summary>
    /// Shown under the heading after the first Enter on the question. Neither button is the default, so Enter agrees to nothing; this says why and where Set up is.
    /// Announced once when it appears, and not part of <see cref="Spoken"/>.
    /// </summary>
    internal const string EnterHint = "Nothing was started. Press Tab to reach Start sharing.";

    /// <summary>What a screen reader says the Cancel button does.</summary>
    internal const string CancelHelp = "Does not start sharing. Nothing is changed.";

    /// <summary>The name of the closed disclosure that holds the whole account, <see cref="Paragraphs"/>.</summary>
    internal const string ExactlyHeader = "Exactly what is shared";

    /// <summary>What it is.</summary>
    internal const string What = SharingNotice.What;

    /// <summary>
    /// The starting choices (as <see cref="MainWindow.SetupArguments"/> sends them), described for this PC.
    /// Pausing on battery is left out without a battery, where it does nothing and Settings hides it; setup still sends it.
    /// The speed limit is left out on Windows Home, which cannot apply one.
    /// </summary>
    internal static string Defaults => DefaultsFor(BatteryPresence.Reported(), RealPc.HomeEdition(), WindowsTellsMetered);

    /// <summary>True from Windows 10 version 2004 (build 19041), which has GetNetworkConnectivityHint, the call the sharing program uses to tell a metered connection.</summary>
    internal static bool WindowsTellsMetered => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);

    /// <summary>The starting choices, leaving out any this PC cannot use.</summary>
    /// <param name="battery">True when this PC has a battery, or Windows could not say.</param>
    /// <param name="metered">True where Windows can say a connection is metered (<see cref="WindowsTellsMetered"/>); otherwise the sharing program never pauses for it.</param>
    internal static string DefaultsFor(bool battery, bool home = false, bool metered = true)
    {
        string? pause = (battery, metered) switch
        {
            (true, true) => "on battery or a limited-data connection",
            (true, false) => "on battery",
            (false, true) => "on a limited-data connection",
            _ => null,
        };
        string limits = home ? "no monthly limit" : "no monthly limit, no speed limit";
        string all = ((home ? 2 : 3) + (battery ? 1 : 0) + (metered ? 1 : 0)) switch { 2 => "both", 3 => "all three", 4 => "all four", _ => "all five" };
        string start = pause is null
            ? $"It starts with {People} people at once{(home ? " and no monthly limit" : ", no monthly limit and no speed limit")}."
            : $"It starts with {People} people at once, {limits}, and paused while this PC is {pause}.";
        return $"{start} You can change {all} in Settings.";
    }

    internal const string StartsWithWindows = "Puddle Jumper starts sharing by itself a short while after Windows starts, whether or not its window is open. To stop for a while, press Pause sharing; it shares again when you press Start sharing or this PC restarts. To stop for good, open Settings and press Remove sharing, or Remove Puddle Jumper to take the app off this PC as well.";

    /// <summary>What comes next, so that nobody is surprised by Windows' permission prompt: the notice's last line, above the buttons.</summary>
    internal const string Next = "Windows will ask for your permission next.";

    /// <summary>One line under "Exactly what is shared": what is shared, in bold, then who gets it.</summary>
    internal sealed record SharedItem(string Lead, string Rest)
    {
        /// <summary>The whole line, as a screen reader is given it.</summary>
        internal string Text => Lead + " " + Rest;
    }

    /// <summary>
    /// First under "Exactly what is shared": three short lines, told from the side of what is shared.
    /// "Nothing else" is as strong as the code: the proxy sends data only to the Tor Project's Snowflake server (<c>RelayDomainNamePattern</c> in <c>snowflake\host\host.go</c>),
    /// reads no files, and tells the server that gives out work only about itself (version, network kind, how many it helps). The app's own check for new versions
    /// asks GitHub (<c>ReleaseCheck</c>, on unless turned off), so the address line names GitHub too.
    /// </summary>
    internal static IReadOnlyList<SharedItem> Shared { get; } =
    [
        new("Some of your internet connection.", "What the people you help send passes through this PC, encrypted, and goes only to the Tor Project's server. It is their data, and Puddle Jumper cannot read it. Sites they visit do not see your address."),
        new("This PC's internet address.", "The people you help can see it. So can the Tor Project's servers Puddle Jumper talks to, and two servers, one run by Google and one by BlackBerry, that help it find the address. GitHub sees it when Puddle Jumper checks for new versions."),
        new("Nothing else.", "None of your files, and nothing about you or what you do on this PC."),
    ];

    /// <summary>The paragraphs, top to bottom.</summary>
    internal static IReadOnlyList<string> Paragraphs => ParagraphsFor(BatteryPresence.Reported(), RealPc.HomeEdition(), WindowsTellsMetered);

    /// <summary>What is shared, what Puddle Jumper is, the starting choices and that it starts with Windows. <see cref="Next"/> is on show under the account, so it is not repeated in it.</summary>
    /// <param name="battery">True when this PC has a battery, or Windows could not say.</param>
    /// <param name="home">True on Windows Home, which cannot apply a speed limit.</param>
    /// <param name="metered">True where Windows can say a connection is metered (<see cref="WindowsTellsMetered"/>).</param>
    internal static IReadOnlyList<string> ParagraphsFor(bool battery, bool home = false, bool metered = true) =>
        [.. Shared.Select(item => item.Text), What, DefaultsFor(battery, home, metered), StartsWithWindows];
}
