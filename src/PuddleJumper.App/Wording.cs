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
        new("Which networks can I share on?", "Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Stop sharing while a VPN is connected, as the Tor Project asks."),
        Legal,
        new("What if I take this PC to work, school or abroad?", StopBeforeYouGo),
    ];

    /// <summary>What to do before this PC goes to a network sharing is not for: a stop lasts until the person starts it.</summary>
    private const string StopBeforeYouGo = "Press Stop sharing before you go. It stays off, even after a restart.";

    /// <summary>
    /// Answers for a standard account, which cannot change limits, so that answer names an administrator.
    /// If it cannot stop sharing either, the answers about networks leave that to an administrator too.
    /// </summary>
    /// <param name="mayStop">Whether Windows lets this account start and stop sharing (<see cref="ProxyStatus.MayControl"/>).</param>
    internal static IReadOnlyList<Answer> ForStandardAccount(bool mayStop) =>
    [
        All[0],
        All[1],
        All[2] with { Reply = "As much as the people you help need, unless a limit is set. An administrator can limit data each month, people at once and, except on Windows Home, speed." },
        All[3],
        mayStop ? All[4] : All[4] with { Reply = "Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. An administrator should stop sharing while a VPN is connected, as the Tor Project asks." },
        All[5],
        mayStop ? All[6] : All[6] with { Reply = "Ask an administrator to stop sharing before you go. It stays off, even after a restart." },
    ];

    /// <summary>The Tor Project's page the answer about the law points to.</summary>
    internal const string LegalFaq = "https://community.torproject.org/relay/community-resources/eff-tor-legal-faq/";

    /// <summary>The button under that answer (the same words are its <c>Content</c> in <c>AboutWindow.xaml</c>).</summary>
    internal const string LegalFaqButton = "Open the legal FAQ";

    /// <summary>What a screen reader says the button does.</summary>
    internal const string LegalFaqHelp = "Opens the Tor Project's legal FAQ for Tor relay operators in your browser.";
}

/// <summary>What Start sharing and Stop sharing do, in the words the button and the tray give a screen reader (the facts: <c>docs\proxy-host-facts.md</c>).</summary>
internal static class SwitchNotes
{
    /// <summary>What Start does: a new run waits at least 3 minutes after the last one stopped, so it may not start at once.</summary>
    internal const string StartHelp = "Starts sharing. It can take a few minutes to start.";

    /// <summary>What Start does where something has to be put right first.</summary>
    internal const string PutRightHelp = "Starts sharing. Windows asks for your permission first.";

    /// <summary>What Stop does: the run is ended, so anyone connected is dropped, and the stop is kept through a restart.</summary>
    internal const string StopHelp = "Stops sharing, and it stays off until you start it. Anyone being helped is moved to another volunteer's computer.";
}
