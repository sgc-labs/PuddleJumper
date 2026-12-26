// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A name is a label, not a sentence: a name is the words alone, with no sentence ending (a full stop, a question mark, an exclamation mark) and no ellipsis. What the VM
/// pass of 0.9.8 recorded is that a UI Automation listing of the Settings window (a dump and a tab walk) gave "Remove sharing but keep the app.", "Remove Puddle Jumper." and "Delete logs."
/// with a trailing "."; nothing was heard with a screen reader. The buttons' labels end in "…", so the "." in the listing may well be that character, which was not checked by its
/// code; so this keeps to the safe rule and does not claim how any speech engine says either. This walks every window the app builds, in each state it has, through the automation
/// peers a screen reader is given, and fails for any name that ends in one of them. A pass with Narrator or NVDA is still to be made.
/// </summary>
public sealed partial class AccessibleNamesTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly string[] Endings = [".", "!", "?", "…", "..."];

    private static SnowflakeReading Reading(ProxyState state, string nat = "open", int people = 0, bool brokerOk = true) => new()
    {
        State = state,
        ClientsNow = people,
        NatType = nat,
        BrokerOk = brokerOk,
        BridgeOk = true,
        Version = "0.9.0",
        DayConnections = 5,
        DayKB = 350,
        PeriodConnections = 41,
        PeriodKB = 4600,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
    };

    /// <summary>Every window the app builds, in every state it has: the name of the window with how it was made, and what makes it.</summary>
    private static IEnumerable<(string Name, Func<Window> Make)> Windows() => [.. MainWindows(), .. ConnectionsWindows(), .. SettingsWindows(), .. AboutWindows(), .. DialogWindows()];

    private static void Collect(string window, AutomationPeer? peer, string path, List<string> bad, ref int seen)
    {
        if (peer is null) { return; }
        string name = peer.GetName();
        AutomationControlType type = peer.GetAutomationControlType();
        seen++;
        string here = path + "/" + type + " \"" + name + "\"";
        if (Endings.Any(e => name.TrimEnd().EndsWith(e, StringComparison.Ordinal)) && !IsText(peer)) { bad.Add(window + ": " + here); }
        foreach (AutomationPeer child in peer.GetChildren() ?? []) { Collect(window, child, here, bad, ref seen); }
    }

    /// <summary>The words themselves (a line of text, which keeps its own punctuation: it is read as it is written, not as a label).</summary>
    private static bool IsText(AutomationPeer peer) => peer.GetAutomationControlType() == AutomationControlType.Text;

    [Fact]
    public void NoAccessibleNameEndsLikeASentence() => Sta.Run(() =>
    {
        List<string> bad = [];
        int seen = 0;
        foreach ((string name, Func<Window> make) in Windows())
        {
            Window w = make();
            Looks.ShowOutOfSight(w);
            Collect(name, UIElementAutomationPeer.CreatePeerForElement(w), string.Empty, bad, ref seen);
            w.Close();
        }
        Assert.True(seen > 300, "only " + seen + " elements were walked: the windows were not built");
        Assert.True(bad.Count == 0, "names that end like a sentence:\n" + string.Join("\n", bad));
    });

    [Fact]
    public void NoWindowGivesAScreenReaderCode() => Sta.Run(() =>
    {
        List<string> bad = [];
        foreach ((string name, Func<Window> make) in Windows())
        {
            Window w = make();
            Looks.ShowOutOfSight(w);
            bad.AddRange(Looks.CodeInWords(w).Select(words => name + ": " + words));
            w.Close();
        }
        Assert.True(bad.Count == 0, "code instead of words:\n" + string.Join("\n", bad));
    });
}
