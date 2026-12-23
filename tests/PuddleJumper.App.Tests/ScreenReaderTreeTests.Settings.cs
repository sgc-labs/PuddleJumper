// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class ScreenReaderTreeTests
{
    private static readonly string[] BoxNames = ["Limit people at once, how many", "Limit data each month, in gigabytes", "Limit speed, in megabits a second", "Count months from day"];

    private static PjSettings Settings()
    {
        PjSettings w = new(Now, 0);
        w.Say(SettingsScenes.ProblemSaid, isProblem: true);   // as the window says a save that could not go ahead
        return w;
    }

    [Fact]
    public void SettingsProblemIsAssertiveAndHeadingsMarked() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        List<Node> peers = PeerTree(w);
        Node problem = peers.First(n => n.Name == SettingsScenes.ProblemSaid);
        Assert.Equal("Assertive", problem.Live);
        Assert.Contains(peers, n => n.Name == "Settings" && n.Heading == "Level1");
        Assert.Contains(peers, n => n.Name == "Countries" && n.Heading == "Level2");
        // each box is named by what it is for, not by the words beside it
        foreach (string box in BoxNames)
        {
            Assert.Contains(peers, n => n.Name == box && n.Type == "Edit");
        }
        w.Close();
    });
}
