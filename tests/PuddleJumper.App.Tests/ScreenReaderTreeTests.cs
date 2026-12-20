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
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;
using Peer = System.Windows.Automation.Peers.AutomationPeer;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What a screen reader is given: each window's UI Automation tree, read the two ways it can be, from the program's own side
/// (the automation peers, which carry live regions and heading levels) and from a client's side, as Narrator, NVDA or JAWS ask Windows for
/// it, on another thread while the window runs. Each must make sense: every control has a name, the order is the order on the screen,
/// the headline and the problem box are live regions, and nothing is read twice. Narrator itself is not started by any test. Set
/// <c>PJ_UIA_DUMP_DIR</c> to a folder to write the trees there as text.
/// </summary>
public sealed class ScreenReaderTreeTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly string[] BoxNames = ["Limit people at once, how many", "Limit data each month, in gigabytes, sent and received together", "Limit speed, in megabits a second", "Count months from day"];

    private sealed record Node(int Depth, string Type, string Name, string Help, string Live, string Status, string Heading, bool Focusable, bool Control, Rect Box)
    {
        public override string ToString() =>
            new string(' ', Depth * 2) + Type + " \"" + Name + "\""
            + (Help.Length > 0 ? "  help: " + Help : string.Empty)
            + (Live.Length > 0 ? "  live: " + Live : string.Empty)
            + (Status.Length > 0 ? "  status: " + Status : string.Empty)
            + (Heading.Length > 0 ? "  heading: " + Heading : string.Empty)
            + (Focusable ? "  [focusable]" : string.Empty)
            + (Control ? string.Empty : "  [not in the control view]");
    }

    private static PjMain ShownMain()
    {
        PjMain w = new();
        w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, NatType = "unrestricted", BrokerOk = true, BridgeOk = true, Version = "0.9.0", DayConnections = 5, PeriodConnections = 41, DayKB = 350, PeriodKB = 4600 }, DateTimeOffset.Now);
        return w;
    }

    private static PjSettings Settings()
    {
        PjSettings w = new(Now, 0);
        w.AProblem.Visibility = Visibility.Visible;
        w.AProblem.Text = "Type a number from 1 to 200, or turn the limit off.";
        return w;
    }

    private static IEnumerable<(string Name, Func<Window> Make)> Windows()
    {
        yield return ("Main", ShownMain);
        yield return ("Settings", Settings);
        yield return ("About", () => new PjAbout(_ => null, Path.GetTempPath(), () => true));
        yield return ("Progress", () =>
        {
            ProgressWindow w = new();
            w.End(new ElevatedResult(false, "It could not finish, so nothing was changed.", Undone: true));
            return w;
        });
    }

    // ---- the program's side: the peers ----

    private static void Collect(Peer peer, int depth, List<Node> into)
    {
        if (peer is null) { return; }
        string heading = peer.GetHeadingLevel() == AutomationHeadingLevel.None ? string.Empty : peer.GetHeadingLevel().ToString();
        string live = peer.GetLiveSetting() == AutomationLiveSetting.Off ? string.Empty : peer.GetLiveSetting().ToString();
        into.Add(new Node(depth, peer.GetAutomationControlType().ToString(), peer.GetName(), peer.GetHelpText(), live, peer.GetItemStatus(), heading,
            peer.IsKeyboardFocusable(), peer.IsControlElement(), peer.GetBoundingRectangle()));
        foreach (Peer child in peer.GetChildren() ?? []) { Collect(child, depth + 1, into); }
    }

    private static List<Node> PeerTree(Window w)
    {
        Looks.ShowOutOfSight(w);
        List<Node> nodes = [];
        Collect(UIElementAutomationPeer.CreatePeerForElement(w), 0, nodes);
        return nodes;
    }

    // ---- a client's side: what Windows hands a screen reader ----

    /// <summary>The client's tree once it holds every one of <paramref name="names"/>, or the last one read after 10 seconds. Windows builds the
    /// tree a client sees while a new window settles, so a read straight after showing it can miss a control a screen reader asking a moment
    /// later gets; it happened on GitHub's runner (PuddleJumper#41). A control that never shows up still fails the test that asks for it.</summary>
    private static List<Node> ClientTreeHolding(Window w, string[] names)
    {
        List<Node> client = ClientTree(w);
        for (Stopwatch waited = Stopwatch.StartNew(); names.Any(n => !client.Any(c => c.Name == n)) && waited.Elapsed < TimeSpan.FromSeconds(10);)
        {
            DispatcherFrame frame = new();
            DispatcherTimer pause = new(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (s, _) => { ((DispatcherTimer)s!).Stop(); frame.Continue = false; }, w.Dispatcher);
            Dispatcher.PushFrame(frame);
            client = ClientTree(w);
        }
        return client;
    }

    private static List<Node> ClientTree(Window w)
    {
        Looks.ShowOutOfSight(w);
        nint handle = new WindowInteropHelper(w).Handle;
        List<Node> nodes = [];
        // a client asks from its own thread while the window's thread runs (asking from the window's own thread would wait for itself)
        Task read = Task.Run(() =>
        {
            AutomationElement root = AutomationElement.FromHandle(handle);
            Walk(root, 0);
        });
        DispatcherFrame frame = new();
        _ = read.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        DispatcherTimer limit = new(TimeSpan.FromSeconds(20), DispatcherPriority.Normal, (_, _) => frame.Continue = false, w.Dispatcher);
        Dispatcher.PushFrame(frame);
        limit.Stop();
        Assert.True(read.IsCompleted, "the client's read did not finish");
        read.GetAwaiter().GetResult();
        return nodes;

        void Walk(AutomationElement e, int depth)
        {
            AutomationElement.AutomationElementInformation i = e.Current;
            nodes.Add(new Node(depth, i.ControlType.ProgrammaticName.Replace("ControlType.", string.Empty, StringComparison.Ordinal), i.Name, i.HelpText, string.Empty, i.ItemStatus, string.Empty,
                i.IsKeyboardFocusable, i.IsControlElement, i.BoundingRectangle));
            for (AutomationElement? c = TreeWalker.ControlViewWalker.GetFirstChild(e); c is not null; c = TreeWalker.ControlViewWalker.GetNextSibling(c)) { Walk(c, depth + 1); }
        }
    }

    private static void Dump(string window, string kind, List<Node> nodes)
    {
        string? dir = Environment.GetEnvironmentVariable("PJ_UIA_DUMP_DIR");
        if (string.IsNullOrEmpty(dir)) { return; }
        _ = Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, window + "-" + kind + ".txt"), string.Join(Environment.NewLine, nodes.Select(n => n.ToString())) + Environment.NewLine, Encoding.UTF8);
    }

    // ---- what each must hold ----

    [Fact]
    public void FocusableControlsAreNamedOnBothSides() => Sta.Run(() =>
    {
        foreach ((string name, Func<Window> make) in Windows())
        {
            Window w = make();
            List<Node> peers = PeerTree(w);
            string[] named = [.. peers.Where(n => n.Focusable && n.Name.Length > 0).Select(n => n.Name)];
            List<Node> client = ClientTreeHolding(w, named);
            Dump(name, "peers", peers);
            Dump(name, "client", client);
            Assert.All(peers.Where(n => n.Focusable), n => Assert.True(n.Name.Trim().Length > 0, name + " (program side): " + n.Type + " has no name"));
            Assert.All(client.Where(n => n.Focusable), n => Assert.True(n.Name.Trim().Length > 0, name + " (client side): " + n.Type + " has no name"));
            // the same controls, by name, are there from both sides (the client's also has Windows' own title bar and buttons)
            string[] fromProgram = [.. peers.Where(n => n.Focusable).Select(n => n.Name)];
            string[] fromClient = [.. client.Where(n => n.Focusable && n.Type is "Button" or "CheckBox" or "Edit" or "Document" or "ScrollBar").Select(n => n.Name)];
            foreach (string wanted in fromProgram.Where(p => p.Length > 0)) { Assert.Contains(wanted, client.Select(n => n.Name)); }
            Assert.NotEmpty(fromClient);
            w.Close();
        }
    });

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
        Assert.Equal("Pause sharing", texts[^1]);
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
    public void SettingsProblemIsAssertiveAndHeadingsMarked() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        List<Node> peers = PeerTree(w);
        Node problem = peers.First(n => n.Name.StartsWith("Type a number from 1 to 200", StringComparison.Ordinal));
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
