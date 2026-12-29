// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Every Puddle Jumper window can be used without a mouse or without sight: each control has a name and a help
/// sentence a screen reader says, Tab goes in a sensible order, the keyboard starts where the person would want it, Enter and Esc do
/// what they say, an error is announced and (in settings) takes the keyboard to what needs fixing, and the keyboard is never left
/// on a button that went away.
/// </summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed partial class WindowAccessTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly SnowflakeReading Running = new()
    {
        State = ProxyState.Running,
        ClientsNow = 3,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        Version = "0.9.0",
    };

    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>Everything drawn under an element, templates included (a logical walk stops at a control's template).</summary>
    private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject inner in VisualDescendants(child)) { yield return inner; }
        }
    }

    private static AutomationPeer Peer(UIElement e) => UIElementAutomationPeer.CreatePeerForElement(e) ?? throw new InvalidOperationException(e.GetType().Name + " has no automation peer");

    private static string[] Names(IEnumerable<Control> controls) => [.. controls.Select(c => Peer(c).GetName())];

    private static IEnumerable<Control> Stops(Window w) =>
        Looks.Walk(w).OfType<Control>().Where(c => c.Focusable && c.IsTabStop && (c is ButtonBase or TextBoxBase));

    /// <summary>The controls Tab visits, in order, starting after what has the keyboard now and ending when it comes round to it again.</summary>
    /// <summary>A scrolling area is on the keyboard's way exactly when the window is taller than the screen (by design, so the keyboard can scroll it): whether it is depends on the machine, so the order of the controls is checked without it.</summary>
    private static bool NotTheScrollArea(string name) => !name.Contains(", scrolling", StringComparison.Ordinal);   // "…, scrolling text"

    private static string[] TabOrder(Window w)
    {
        List<string> seen = [];
        IInputElement? start = Looks.Focused(w);
        for (int i = 0; i < 40; i++)
        {
            IInputElement? now = Looks.Tab(w);
            if (now is null || ReferenceEquals(now, start)) { break; }
            seen.Add(Peer((UIElement)now).GetName());
        }
        return [.. seen];
    }

    // ---- names, roles and help text ----

    [Fact]
    public void EveryControlHasANameThatSaysWhatIsOnIt() => Sta.Run(() =>
    {
        PjMain main = new(new ProxyStatus(), PjUpdates.Found());   // with the update's card, whose buttons have words only while it is there
        main.Apply(Running, DateTimeOffset.Now);
        foreach (Window w in new Window[] { About(), Settings(), main, ConnectionsScenes.With(ConnectionsScenes.Full) })
        {
            Control[] controls = [.. Looks.Walk(w).OfType<Control>().Where(c => c is ButtonBase or TextBoxBase && c.Visibility == Visibility.Visible)];
            Assert.NotEmpty(controls);
            foreach (Control c in controls)
            {
                string name = Peer(c).GetName();
                Assert.False(string.IsNullOrWhiteSpace(name), w.GetType().Name + "." + c.Name + " has no name");
                // the name a person hears contains the words they can see on it (a voice-control user says what they read)
                if (c is ContentControl { Content: string shown })
                {
                    Assert.Contains(shown.TrimEnd('…', '?'), name, StringComparison.OrdinalIgnoreCase);
                }
            }
            // two controls never share a name
            Assert.True(controls.Length == controls.Select(c => Peer(c).GetName()).Distinct().Count(),
                $"{w.GetType().Name}: two controls share a name: " + string.Join(", ", controls.Select(c => $"{c.Name}='{Peer(c).GetName()}'")));
            w.Close();
        }
    });

    [Fact]
    public void AButtonThatAsksWindowsSaysSoAndNoTwoButtonsInAWindowHaveOneName() => Sta.Run(() =>
    {
        PjMain main = new();
        main.Apply(Running, DateTimeOffset.Now);
        PjSettings settings = Settings();
        settings.ReadCountries = (_, _) => Task.FromResult<GeoIpReport?>(new(GeoIpState.NotThere, null, true));   // so its button adds the list, which needs permission
        // a label says what its button does; a hint is there only for what the label leaves out, and it is a sentence
        foreach (Window w in new Window[] { About(), settings, main, ConnectionsScenes.With(ConnectionsScenes.Full), new ProgressWindow() })
        {
            Looks.ShowOutOfSight(w);
            List<string> names = [];
            foreach (Button b in Looks.Walk(w).OfType<Button>())
            {
                string help = AutomationProperties.GetHelpText(b);
                Assert.True(help.Length == 0 || help.EndsWith('.'), w.GetType().Name + "." + b.Name + " help: '" + help + "'");
                if (b.IsVisible) { names.Add(Peer(b).GetName()); }
            }
            Assert.All(names, name => Assert.False(string.IsNullOrWhiteSpace(name), w.GetType().Name + ": a button with no name"));
            Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        }
        // the shield is drawn and never spoken, so a button whose press ends in Windows' question says it
        Assert.Contains("Windows asks for your permission.", AutomationProperties.GetHelpText(settings.ADeleteLogs), StringComparison.Ordinal);
        Assert.Contains("Windows asks for your permission.", AutomationProperties.GetHelpText(settings.ACountryButton), StringComparison.Ordinal);
        Assert.Contains("Windows may ask for your permission.", AutomationProperties.GetHelpText(settings.ASave), StringComparison.Ordinal);
        Assert.Contains("Windows asks for your permission.", SwitchNotes.PutRightHelp, StringComparison.Ordinal);
        foreach (Window w in new Window[] { settings, main }) { w.Close(); }
    });

    [Fact]
    public void TheTitlesAreHeadingsAndTheWindowsAreNamed() => Sta.Run(() =>
    {
        PjAbout about = About();
        Looks.ShowOutOfSight(about);   // the banner's name is drawn by its template, which exists once the window is laid out
        TextBlock name = VisualDescendants(about.ABanner).OfType<TextBlock>().Single(t => t.Text == "Puddle Jumper");
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(name));
        Assert.Equal("About Puddle Jumper", about.Title);
        PjSettings settings = Settings();
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(Looks.Walk(settings).OfType<TextBlock>().First(t => t.Text == "Limits")));
        Assert.Equal("Puddle Jumper settings", settings.Title);
        Assert.Equal("Puddle Jumper", new PjMain().Title);
        Assert.Equal("Puddle Jumper connections", new PuddleJumper.App.ConnectionsWindow().Title);
        Assert.Equal("Working", new ProgressWindow().Title);
        about.Close();
        settings.Close();
    });

    // ---- errors ----

    /// <summary>
    /// A message is text to a screen reader, not a field to type in: an Edit is announced as something to type into and is listed among the fields (the VM pass of 0.9.8 found About's
    /// message still was one). The box stays read-only and selectable for the eye and the keyboard, and has neither the value nor the text pattern that make an Edit.
    /// </summary>
    private static void AssertIsALineOfTextNotAField(TextBox box)
    {
        AutomationPeer peer = Peer(box);
        Assert.Equal(AutomationControlType.Text, peer.GetAutomationControlType());
        Assert.Null(peer.GetPattern(PatternInterface.Value));
        Assert.Null(peer.GetPattern(PatternInterface.Text));
        Assert.True(peer.IsContentElement());
    }

    private static string Said(List<UIElement> said) => "announced so far: " + (said.Count == 0 ? "nothing" : string.Join(", ", said.Select(e => (e as FrameworkElement)?.Name is { Length: > 0 } n ? n : e.GetType().Name)));

    private static void Settle() => _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(250));   // lets the dispatcher run what was queued at background priority

    [Fact]
    public void LiveRegionNeedsNoListenerSkipsRepeatsRefusesNull() => Sta.Run(() =>
    {
        TextBlock block = new() { Text = "a" };
        LiveRegion.Announce(block);                 // no screen reader here: nothing to raise, and no harm
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            LiveRegion.Say(block, "a");              // same text: not a change
            Assert.Empty(said);
            LiveRegion.Say(block, "a", always: true);
            LiveRegion.Say(block, "b");
            Assert.Equal(2, said.Count);
            Assert.Equal("b", block.Text);
        }
        LiveRegion.Say(block, "c");                  // watching ended: not recorded
        Assert.Equal(2, said.Count);
        Assert.Throws<ArgumentNullException>(() => LiveRegion.Say((TextBlock)null!, "x"));
        Assert.Throws<ArgumentNullException>(() => LiveRegion.Say(block, null!));
    });

    // ---- the text can be reached with the keyboard when it scrolls ----

    [Fact]
    public void ScrollingTextIsATabStopOnlyWhenItScrolls() => Sta.Run(() =>
    {
        ScrollViewer viewer = new() { Height = 40, Width = 100, Content = new Border { Height = 20 } };
        ScrollAccess.KeyboardReachable(viewer, "Notes");
        viewer.Measure(new Size(100, 40));
        viewer.Arrange(new Rect(0, 0, 100, 40));
        viewer.UpdateLayout();
        Assert.False(viewer.IsTabStop);              // it all fits: Tab goes straight past
        Assert.Equal("Notes", AutomationProperties.GetName(viewer));
        viewer.Content = new Border { Height = 400 };
        viewer.UpdateLayout();
        Assert.True(viewer.IsTabStop && viewer.Focusable);   // it scrolls: Tab stops, and the arrow and Page keys move it
        viewer.Content = new Border { Height = 10 };
        viewer.UpdateLayout();
        Assert.False(viewer.IsTabStop);
    });
}
