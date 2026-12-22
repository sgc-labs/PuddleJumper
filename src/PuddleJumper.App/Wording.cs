// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// A beginner's questions before sharing, answered in About under "Is it safe for me?" and word for word in the README
/// (<c>PjSafetyAnswersTests</c> keeps them the same). About can be opened before the first start and at any time after.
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
    internal static Answer Legal { get; } = new("Is it legal where I live?", "Puddle Jumper cannot tell you: laws differ by country. The Tor Project's legal FAQ covers United States law only. It is not legal advice.");

    /// <summary>The answers, top to bottom, as an account that can approve gets them; the README gives the same.</summary>
    internal static IReadOnlyList<Answer> All { get; } =
    [
        new("Do I use Tor myself?", "No. Other people use Tor through this PC. Your own browsing does not go through Tor."),
        new("Can I see what they send?", "No. It is encrypted, and goes only to the Tor Project's server. Puddle Jumper cannot read it."),
        new("How much data does it use?", "As much as the people you help need, unless you set a limit in Settings."),
        new("Who can see my internet address?", "The people you help, the Tor Project's servers, servers run by Google and BlackBerry that help find this address, and GitHub when Puddle Jumper checks for new versions. Sites those people visit cannot. Your internet provider sees these connections, but not what passes through."),
        new("Which networks can I share on?", "Only your own connection, if your internet provider's terms allow it. Not a work, school or public network. Stop sharing while a VPN is connected."),
        Legal,
        new("What if I take this PC to work, school or abroad?", StopBeforeYouGo),
    ];

    /// <summary>What to do before this PC goes to a network sharing is not for: a stop lasts until the person starts it.</summary>
    private const string StopBeforeYouGo = "Press Stop sharing before you go. It stays off, even after a restart.";

    /// <summary>
    /// Answers for a standard account, which cannot change limits, so that answer names an administrator.
    /// </summary>
    internal static IReadOnlyList<Answer> ForStandardAccount { get; } =
    [
        All[0],
        All[1],
        All[2] with { Reply = "As much as the people you help need, unless an administrator sets a limit." },
        All[3],
        All[4],
        All[5],
        All[6],
    ];

    /// <summary>The Tor Project's page the answer about the law points to.</summary>
    internal const string LegalFaq = "https://community.torproject.org/relay/community-resources/eff-tor-legal-faq/";

    /// <summary>The button under that answer (the same words are its <c>Content</c> in <c>AboutWindow.xaml</c>).</summary>
    internal const string LegalFaqButton = "Open the legal FAQ";

    /// <summary>What a screen reader says the button does.</summary>
    internal const string LegalFaqHelp = "Opens in your browser.";
}

/// <summary>What Start sharing and Stop sharing do, in the words the button and the tray give a screen reader (the facts: <c>docs\proxy-host-facts.md</c>).</summary>
internal static class SwitchNotes
{
    /// <summary>What Start does: a new run waits at least 3 minutes after the last one stopped, so it may not start at once.</summary>
    internal const string StartHelp = "It can take a few minutes to start.";

    /// <summary>What Start does where something has to be put right first.</summary>
    internal const string PutRightHelp = "Windows asks for your permission.";

    /// <summary>What Stop does: the run is ended, so anyone connected is dropped. For how long is what the window says once it is stopped: an earlier sharing program forgets a stop at a restart.</summary>
    internal const string StopHelp = "Nobody can connect until it starts again.";
}
