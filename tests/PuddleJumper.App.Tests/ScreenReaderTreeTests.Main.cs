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
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class ScreenReaderTreeTests
{
    private static PjMain ShownMain()
    {
        PjMain w = new();
        w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, NatType = "unrestricted", BrokerOk = true, BridgeOk = true, Version = "0.9.0", DayConnections = 5, PeriodConnections = 41, DayKB = 350, PeriodKB = 4600 }, DateTimeOffset.Now);
        return w;
    }

    [Fact]
    public void MainWindowIsReadInScreenOrder() => Sta.Run(() =>
    {
        PjMain w = ShownMain();
        List<Node> peers = PeerTree(w);
        // what a reader meets, in order: a button's own words are part of the button, so they are not a second stop
        List<Node> stops = [];
        for (int i = 0; i < peers.Count; i++) { if (peers[i].Type is "Text" or "Button" && !(i > 0 && peers[i - 1].Type == "Button" && peers[i].Depth > peers[i - 1].Depth)) { stops.Add(peers[i]); } }
        string[] texts = [.. stops.Where(n => n.Type != "Button" || n.Box.Height > 0).Select(n => n.Name)];   // a button the state does not offer (Check again) is not drawn, so it is not a stop
        // headline and line (one statement), the two figures, Learn more, when, then what to do; the band's name and links come first
        Assert.Equal(["Settings", "About"], texts.Where(t => t is "Settings" or "About"));
        Assert.Equal("Stop sharing", texts[^1]);
        Assert.StartsWith("Checked ", texts[^2], StringComparison.Ordinal);
        string hero = "Helping 3 people. " + SnowflakeSummary.HelpingLine;   // the hero reads its headline and line as one
        Assert.Contains(hero, texts);
        Assert.Contains("8 connections today, 350 KB data used", texts);
        Assert.Contains(texts, t => t.StartsWith("44 connections this month", StringComparison.Ordinal));
        Assert.True(texts.ToList().IndexOf(hero) < texts.ToList().IndexOf("8 connections today, 350 KB data used"), "the statement comes before the figures");
        // the order is the order on the screen: each is no higher up than the one before, judged by its lower edge (the buttons share a line)
        Node[] shown = [.. stops.Where(n => n.Box.Height > 0)];
        for (int i = 1; i < shown.Length; i++)
        {
            Assert.True(shown[i].Box.Bottom >= shown[i - 1].Box.Bottom - 1, "'" + shown[i].Name + "' is read after '" + shown[i - 1].Name + "' but is above it");
        }
        Node headline = peers.First(n => n.Name == hero);
        Assert.Equal("Polite", headline.Live);   // a change is spoken without moving the keyboard
        Assert.Equal("Working", headline.Status);   // the shape is a picture: the level is said in words
        Assert.Equal(1, texts.Count(t => t.Contains("Helping 3 people", StringComparison.Ordinal)));   // never read twice
        Node logo = Assert.Single(peers, n => n.Type == "Image");   // the app's mark is one named picture; the shapes inside it are not read
        Assert.StartsWith("Puddle Jumper's logo", logo.Name, StringComparison.Ordinal);
        Assert.DoesNotContain(peers, n => n.Type == "Custom");
        w.Close();
    });

    [Fact]
    public void ClientViewHasTitleBarAndWindowName() => Sta.Run(() =>
    {
        PjMain w = ShownMain();
        List<Node> client = ClientTree(w);
        Assert.Equal("Window", client[0].Type);
        Assert.Equal("Puddle Jumper", client[0].Name);
        Assert.Contains(client, n => n.Type == "TitleBar" || n.Name is "Close" or "Minimize");
        w.Close();
    });
}
