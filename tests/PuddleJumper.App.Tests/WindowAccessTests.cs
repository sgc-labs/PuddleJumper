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
public sealed class WindowAccessTests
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

    /// <summary>About with a What's new in it, whatever the running version added.</summary>
    private static PjAbout About(Action<ProcessStartInfo>? started = null)
    {
        PjAbout w = new(info => { started?.Invoke(info); return null; }, Path.GetTempPath(), () => true);
        w.ShowChanges(WhatsNewTests.SampleEntry);
        return w;
    }

    private static PjSettings Settings(bool saveDone = true) => new(Now, 0)
    {
        RunSave = _ => Task.FromResult(new ElevatedOutcome(new ElevatedResult(saveDone, saveDone ? null : "no", Undone: !saveDone), Declined: false)),
        Confirm = _ => true,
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
        foreach (Window w in new Window[] { About(), Settings(), main })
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
                    Assert.Contains(shown.TrimEnd('…'), name, StringComparison.OrdinalIgnoreCase);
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
        foreach (Window w in new Window[] { About(), settings, main, new ProgressWindow() })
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
    public void TheTextBoxesInSettingsSayWhatNumberIsWanted() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        foreach (TextBox box in new[] { w.APeople, w.AGB, w.ADay, w.ASpeed })
        {
            Assert.Contains("from 1", AutomationProperties.GetHelpText(box), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(AutomationControlType.Edit, Peer(box).GetAutomationControlType());
        }
        Assert.Contains("200", AutomationProperties.GetHelpText(w.APeople), StringComparison.Ordinal);   // the limits the form enforces
        Assert.Contains("28", AutomationProperties.GetHelpText(w.ADay), StringComparison.Ordinal);
        Assert.Contains(SnowflakeProxy.MaxMbit.ToString(System.Globalization.CultureInfo.CurrentCulture), AutomationProperties.GetHelpText(w.ASpeed), StringComparison.Ordinal);
        w.Close();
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
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(Looks.Walk(settings).OfType<TextBlock>().First(t => t.Text == "Settings")));
        Assert.Equal("Puddle Jumper settings", settings.Title);
        Assert.Equal("Puddle Jumper", new PjMain().Title);
        Assert.Equal("Working", new ProgressWindow().Title);
        about.Close();
        settings.Close();
    });

    [Fact]
    public void TheHeroSaysItsLevelInWordsAndHidesItsPicture() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        Assert.Equal("Helping 3 people. " + SnowflakeSummary.HelpingLine, Peer(w.AHero).GetName());
        Assert.Equal("Working", Peer(w.AHero).GetItemStatus());   // the shape is a picture: the level is said in words
        Assert.Empty(Peer(w.AHero).GetChildren() ?? []);
        w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
        Assert.Equal("Stopped. It stays off until you start it.", Peer(w.AHero).GetName());
        Assert.Equal("Not helping right now", Peer(w.AHero).GetItemStatus());
        w.Close();
    });

    /// <summary>Another account whose sharing is on, with or without servers that did not answer up to an hour ago: neither "not helping right now" nor "working" is known.</summary>
    [Fact]
    public void SharingThatIsOnElsewhereIsNeverCalledNotHelping() => Sta.Run(() =>
    {
        PjMain w = new();
        SharedNumbers numbers = new(DateTimeOffset.UtcNow, 8, 350, new DateOnly(2026, 12, 1), 44, 4600) { ServersAnswered = false };
        ProxyView silent = new(null, SnowflakeSummary.WithNumbers(SnowflakeSummary.SharingWithoutNumbers, numbers), ControlAction.Stop, DateTimeOffset.Now);
        ProxyView old = silent with { Summary = SnowflakeSummary.SharingWithoutNumbers };
        w.ApplyView(silent);
        Assert.Equal("Sharing is on", Peer(w.AHero).GetItemStatus());
        Assert.True(w.HelpingNow());   // a removal still warns
        w.ApplyView(old);
        Assert.Equal("Sharing is on", Peer(w.AHero).GetItemStatus());

        // it may be paused, so it is never shown as having just connected; nor is an account that is let see the numbers of sharing that was on already
        Assert.False(PjMain.JustConnected(old with { Summary = SnowflakeSummary.SwitchedOff }, old.Summary));
        SnowflakeSummary good = new(SummaryLevel.Good, "Sharing", "Waiting for someone to connect.");
        Assert.False(PjMain.JustConnected(old, good));
        Assert.True(PjMain.JustConnected(old with { Summary = SnowflakeSummary.SwitchedOff }, good));
        w.Close();
    });

    [Fact]
    public void TheLogoHasANameAndTilesReadFigureFirst() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        w.Apply(Running with { DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 }, DateTimeOffset.Now);
        MarkView mark = Assert.IsType<MarkView>(w.AHeader.Mark);
        Assert.Equal("Puddle Jumper's logo", Peer(mark).GetName());
        Assert.Equal("8 connections today, 350 KB data used", Peer(w.AToday).GetName());   // 5 ended and the 3 connected now
        Assert.Equal("44 connections this month, 4.6 MB data used", Peer(w.ASince).GetName());
        w.Close();
    });

    [Fact]
    public void TheMainButtonNamesAndExplainsItsAction() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        Assert.Equal("Stop sharing", Peer(w.AAction).GetName());
        Assert.Equal(SwitchNotes.StopHelp, AutomationProperties.GetHelpText(w.AAction));
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Start sharing", Peer(w.AAction).GetName());
        Assert.Equal(SwitchNotes.StartHelp, AutomationProperties.GetHelpText(w.AAction));
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Start sharing", Peer(w.AAction).GetName());
        Assert.Contains("Windows asks for your permission", AutomationProperties.GetHelpText(w.AAction), StringComparison.Ordinal);
        w.Close();
    });

    // ---- tab order ----

    [Fact]
    public void TabVisitsTheAboutWindowTopToBottomAndEndsOnClose() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1920, 4000));   // a screen with room for all of About, whatever screen this PC has
        PjAbout w = AboutOn(4000);
        Assert.Same(w.AClose, Looks.Focused(w));   // it starts on Close: Enter or Esc leaves
        // Tab goes round from Close down the page, and the small print's disclosure comes last, before Close again. All of About is in view, so the scrolling
        // area is not a stop (it is one exactly when there is something to scroll to: OnAScreenTooSmallForAbout... below, and the pixel test after it)
        Assert.False(ScrollAccess.NeedsScrolling(w.AScroll.ScrollableHeight), $"{w.AScroll.ScrollableHeight} out of view on a screen 4000 tall");
        Assert.False(w.AScroll.IsTabStop);
        Assert.False(w.AScroll.Focusable);
        Assert.Equal(["Check for a newer version", "Is it safe for me", "What's new", "Licence", "Source code", "Other software", "Save a log file", "Report a problem", "Legal"], TabOrder(w));
        Assert.Same(w.AClose, Looks.Focused(w));   // and it ends back on Close
        w.Close();
    });

    [Fact]
    public void OnASmallScreenAboutScrollsAndCloseStaysInView() => Sta.Run(() =>
    {
        PjAbout w = About();
        w.MaxHeight = 300;   // the work area of a small screen at high scaling: About is taller than that, so it scrolls
        Looks.ShowOutOfSight(w);
        Assert.True(ScrollAccess.NeedsScrolling(w.AScroll.ScrollableHeight), $"{w.AScroll.ScrollableHeight} out of view: the test is only worth something if About scrolls");
        Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);
        string[] order = TabOrder(w);
        Assert.Equal("About Puddle Jumper, scrolling text", order[0]);
        Assert.Equal("Legal", order[^1]);
        Assert.Equal(10, order.Length);   // and "Is it safe for me", "What's new" and "Report a problem"
        Assert.Same(w.AClose, Looks.Focused(w));
        Assert.True(w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize)).Bottom <= w.RenderSize.Height + 0.5);   // Close is in the window, below the scrolling area
        w.Close();
    });

    /// <summary>About shown on a test screen (<see cref="ScrollAccess.UseWorkArea"/>) of the given height, held to it as the app holds it.</summary>
    private static PjAbout AboutOn(double screenHeight)
    {
        PjAbout w = About();
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        (w.Left, w.Top, w.ShowActivated, w.ShowInTaskbar) = (-10000, -10000, false, false);
        w.Show();
        Looks.Settle(w);
        Assert.True(w.ActualHeight <= screenHeight + 0.5, $"{w.ActualHeight} tall on a screen {screenHeight} tall");
        return w;
    }

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void AboutOnlyScrollsWhenMoreThanAPixelIsHidden(int percent) => Sta.Run(() =>
    {
        // Layout rounds to whole pixels, so About held to a screen just short of it hides a pixel of its foot: not something to scroll to, so Tab
        // must not stop on an area that does not move and no bar is drawn for it. The tab-order test above runs on whatever screen the machine
        // has; this one makes the case happen.
        using IDisposable text = TextScale.Force(percent);
        double height = 4000;
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1920, height));
        PjAbout tall = AboutOn(height);
        double natural = tall.ActualHeight;
        double pixel = 1 / System.Windows.Media.VisualTreeHelper.GetDpi(tall).DpiScaleY;   // one pixel of the screen, in the window's units: layout rounds to these
        Assert.True(tall.AScroll.ScrollableHeight < 0.01, $"{tall.AScroll.ScrollableHeight} out of view on a screen {height} tall");
        tall.Close();

        height = natural - pixel;   // a screen one pixel too short for About
        PjAbout w = AboutOn(height);
        ScrollViewer scroll = w.AScroll;
        double hidden = scroll.ExtentHeight - scroll.ViewportHeight;   // worked out from what is laid out, not from the property the rule reads
        Assert.True(hidden > pixel / 2 && hidden <= ScrollAccess.ScrollTolerance + ScrollAccess.ScrollEpsilon,
            $"{hidden} units out of view: the test is only worth something if a pixel is. Natural height {natural}, a pixel {pixel}, window {w.ActualWidth} by {w.ActualHeight}, "
            + $"viewport {scroll.ViewportWidth} by {scroll.ViewportHeight}, content {scroll.ExtentHeight} tall, scroll bar {scroll.ComputedVerticalScrollBarVisibility}");
        Assert.False(scroll.IsTabStop);
        Assert.False(scroll.Focusable);
        Assert.Equal(Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);
        Assert.Equal("Check for a newer version", TabOrder(w)[0]);   // Tab goes from Close straight to the page, whose first button is under the version
        w.Close();

        height = natural - 6;   // a few units too short: a line's foot is out of view, and the keyboard must reach it
        w = AboutOn(height);
        scroll = w.AScroll;
        hidden = scroll.ExtentHeight - scroll.ViewportHeight;
        Assert.True(hidden > 3, $"{hidden} units out of view");
        Assert.True(scroll.IsTabStop && scroll.Focusable);
        Assert.Equal(Visibility.Visible, scroll.ComputedVerticalScrollBarVisibility);
        Assert.Equal("About Puddle Jumper, scrolling text", TabOrder(w)[0]);
        w.Close();
    });

    [Fact]
    public void TabReachesRemoveAppOnlyIfThere() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        Assert.DoesNotContain("Remove Puddle Jumper", TabOrder(w));   // a copy that is not installed has no app to remove
        w.UninstallPlan = new PuddleJumper.App.AppUninstallPlan(PuddleJumper.App.UninstallKind.InstalledAppsPage, null);
        w.UpdateLayout();
        Assert.Equal(["Remove Puddle Jumper", "Close", "Save"], TabOrder(w).Where(NotTheScrollArea).TakeLast(3));
        w.Close();
    });

    [Fact]
    public void TabFollowsSettingsAndSkipsSwitchedOffBoxes() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        Assert.Same(w.ALimitPeople, Looks.Focused(w));   // the first choice
        Assert.Equal(
            ["Limit people at once, how many", "About limiting people at once", "Limit data each month", "About the monthly limit", "About spreading it across the month", "Limit speed", "About the speed limit",
             "Pause on battery", "Pause on a limited-data connection", "About pausing on a limited-data connection", "Keep logs", "About logs", "Check for new versions", "About checking for new versions", "About country counts", "Check again", "Close", "Save"],
            TabOrder(w).Where(NotTheScrollArea));   // the month, day and speed boxes are off, so Tab goes past them, and so is the button that deletes logs while they are kept
        w.AKeepLogs.IsChecked = false;
        w.ALimitPeople.Focus();
        Assert.Equal(["Keep logs", "About logs", "Delete logs", "Check for new versions"], TabOrder(w).Where(NotTheScrollArea).Skip(10).Take(4));   // off: the button that deletes them comes after the note about them
        w.AKeepLogs.IsChecked = true;
        w.ALimitMonth.IsChecked = true;
        _ = Looks.Focused(w);
        w.ALimitPeople.Focus();
        Assert.Equal(
            ["Limit people at once, how many", "About limiting people at once", "Limit data each month", "Limit data each month, in gigabytes", "About the monthly limit",
             "Count months from day", "Spread it across the month"],
            TabOrder(w).Where(NotTheScrollArea).Take(7));
        w.Close();
    });

    [Fact]
    public void TabFromSettingsGoesAboutLearnMoreThenStopOrStart() => Sta.Run(() =>
    {
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.NotAllowed) };   // shown, it asks Windows about sharing and learns nothing
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        w.ASettings.Focus();
        Assert.Equal(["About", "Learn more", "Stop sharing"], TabOrder(w).Where(NotTheScrollArea).Take(3));   // the band's links, then what is behind Learn more, then the footer's one action
        w.Apply(null, DateTimeOffset.Now);                                             // no reading: still an explanation to open, and the action is Start
        w.ASettings.Focus();
        Assert.Equal(["About", "Learn more", "Start sharing"], TabOrder(w).Where(NotTheScrollArea).Take(3));
        w.Close();
    });

    // ---- where the keyboard starts, Enter and Esc ----

    [Fact]
    public void EnterAndEscBothCloseTheAboutWindow() => Sta.Run(() =>
    {
        PjAbout w = About();
        Assert.True(w.AClose.IsDefault && w.AClose.IsCancel);            // the wiring, whether or not Windows lets a test type
        Looks.ShowOutOfSight(w);
        PresentationSource source = PresentationSource.FromVisual(w)!;
        Assert.True(AccessKeyManager.IsKeyRegistered(source, Looks.Enter.ToString()));
        Assert.True(AccessKeyManager.IsKeyRegistered(source, Looks.Esc.ToString()));
        w.Close();
        Assert.True(Looks.DialogEndedByKey(About(), Looks.Esc));    // typed as the keyboard does: it ends
        Assert.True(Looks.DialogEndedByKey(About(), Looks.Enter));  // Close has the keyboard, so Enter presses it
    });

    [Fact]
    public void AnotherKeyDoesNotCloseAWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();   // the save looks at the running program first, so it finishes on the window's own thread
        Assert.False(Looks.DialogEndedByKey(About(), 'x'));              // the helper says false when the key did nothing: a key test is never vacuous
        PjSettings w = Settings();
        w.RunSave = _ => Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false));   // never the real helper
        w.APeople.Text = "25";
        _ = w.APeople.Focus();
        Looks.ShowOutOfSight(w);
        Looks.Type(w, Looks.Enter);                                       // Enter is control text: the number box leaves it, so it types nothing into the box
        Assert.Equal("25", w.APeople.Text);
        w.Close();
    });

    [Fact]
    public void EscClosesTheSettingsAndEnterSaves() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings cancelled = Settings();
        List<IReadOnlyDictionary<string, JsonElement>> saved = [];
        cancelled.RunSave = c => { saved.Add(c); return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)); };
        cancelled.APeople.Text = "25";
        Assert.True(Looks.DialogEndedByKey(cancelled, Looks.Esc));
        Assert.Empty(saved);                                           // Esc is Close: nothing was sent
        PjSettings w = Settings();
        Assert.True(w.ASave.IsDefault);
        Assert.True(w.AClose.IsCancel);
        Assert.False(w.ARemoveAll.IsDefault || w.ARemoveAll.IsCancel);   // the one that removes things is never what Enter or Esc does
        w.RunSave = c => { saved.Add(c); return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)); };
        w.APeople.Text = "25";
        _ = w.APeople.Focus();                                         // typing in a number box, Enter saves
        Assert.True(Looks.DialogEndedByKey(w, Looks.Enter));
        Assert.Equal(25, Assert.Single(saved)["capacity"].GetInt32());   // Enter pressed Save
    });

    [Fact]
    public void TheProgressWindowClosesOnlyOnceItEnds() => Sta.Run(() =>
    {
        ProgressWindow w = new();
        Looks.ShowOutOfSight(w);
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Assert.False(w.AClose.IsVisible);
        Looks.Type(w, Looks.Esc);                                      // while the helper works there is nothing to close it
        Looks.Type(w, Looks.Enter);
        Assert.False(closed);
        w.End(new ElevatedResult(true, null, Undone: false));
        Assert.Same(w.AClose, Looks.Focused(w));                       // the run ended: the keyboard is on Close
        Looks.Type(w, Looks.Enter);
        Assert.True(closed);
        ProgressWindow again = new();
        Looks.ShowOutOfSight(again);
        again.End(new ElevatedResult(false, "It did not work.", Undone: true));
        bool closedAgain = false;
        again.Closed += (_, _) => closedAgain = true;
        Looks.Type(again, Looks.Esc);
        Assert.True(closedAgain);
    });

    [Fact]
    public void TheMainWindowTakesTheKeyboardOnlyIfFree() => Sta.Run(() =>
    {
        PjMain w = new();
        Looks.ShowOutOfSight(w);
        Assert.Null(Looks.Focused(w));                       // before any answer there is nothing to act on
        w.Apply(Running, DateTimeOffset.Now);
        Assert.Same(w.AAction, Looks.Focused(w));            // the button that acts has it: Space or Enter does it
        w.ASettings.Focus();
        w.Apply(null, DateTimeOffset.Now);
        Assert.Same(w.ASettings, Looks.Focused(w));          // never taken from where the person put it
        w.Close();
    });

    [Fact]
    public void TheKeyboardMovesOnWhenTheButtonItWasOnGoesAway() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        _ = w.AAction.Focus();
        // Start was accepted: "starting up" offers nothing, so the button is hidden
        w.NoteStartAccepted(DateTimeOffset.Now);
        w.Apply(null, DateTimeOffset.Now);
        Assert.False(w.AAction.IsVisible);
        Assert.Same(w.ASettings, Looks.Focused(w));
        w.Close();
    });

    /// <summary>A state with neither a button nor Settings: the keyboard goes to About, not to a Settings that is hidden in the same moment.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheKeyboardGoesToAboutWhenSettingsGoesAwayToo(bool fromTheAction) => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Assert.True((fromTheAction ? w.AAction : w.ASettings).Focus());
        w.ApplyView(new ProxyView(null, SnowflakeSummary.StartingUp with { HasNoSharingHere = true }, ControlAction.None, DateTimeOffset.Now));
        Assert.False(w.AAction.IsVisible);
        Assert.False(w.ASettings.IsVisible);
        Assert.Same(w.AAbout, Looks.Focused(w));
        w.Close();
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

    [Fact]
    public void ASettingsErrorIsSaidAndFocusesTheBadBox() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        w.APeople.Text = "many";
        // the sentence is said under its own box as soon as it is typed, and Save is off until it is mended
        Assert.Equal(Visibility.Visible, w.APeopleError.Visibility);
        Assert.Same(w.APeopleErrorText, Assert.Single(said));
        Assert.False(w.ASave.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        // asking to save says it again, and the keyboard goes to the box
        Click(w.ASave);
        Assert.Equal(2, said.Count);
        Assert.Same(w.APeople, Looks.Focused(w));
        Assert.Equal("many", w.APeople.SelectedText);        // selected, to be typed over
        Assert.Equal(w.APeopleErrorText.Text, Peer(w.APeopleErrorText).GetName());   // what a screen reader reads out is the sentence
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(w.APeopleErrorText));
        // a different box takes the keyboard
        w.APeople.Text = "5";
        Assert.True(w.ASave.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.APeopleError.Visibility);
        w.ALimitMonth.IsChecked = true;
        w.AGB.Text = "0";
        Click(w.ASave);
        Assert.Same(w.AGB, Looks.Focused(w));
        Assert.Contains("from 1 to 999999", w.AGBErrorText.Text, StringComparison.Ordinal);
        w.AGB.Text = "50";
        w.ADay.Text = "40";
        Click(w.ASave);
        Assert.Same(w.ADay, Looks.Focused(w));
        w.Close();
    });

    [Fact]
    public void ASpeedThatIsWrongTakesTheKeyboardToTheSpeedBox() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings w = Settings();
        Looks.ShowOutOfSight(w);
        w.ALimitSpeed.IsChecked = true;
        w.ASpeed.Text = "fast";
        Click(w.ASave);
        Assert.Same(w.ASpeed, Looks.Focused(w));
        w.Close();
    });

    [Fact]
    public void ABadDayBehindAnOffSwitchIsNotAnError() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<IReadOnlyDictionary<string, JsonElement>> saved = [];
        PjSettings w = Settings();
        w.RunSave = c => { saved.Add(c); return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false)); };
        w.ALimitMonth.IsChecked = true;
        w.ADay.Text = "oops";
        w.ALimitMonth.IsChecked = false;   // the month limit was never wanted after all: its boxes are greyed out
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // no sentence about a box that cannot be reached
        Assert.True(Sta.Until(() => saved.Count == 1));
        Assert.Equal(["pauseOnBattery"], saved.Single().Keys);       // and the day was not changed
        w.Close();
    });

    [Fact]
    public void TheKeyboardIsGivenBackAfterASaveThatFailed() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings w = Settings(saveDone: false);
        Looks.ShowOutOfSight(w);
        w.APeople.Text = "25";
        _ = w.ASave.Focus();
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.ASave.IsEnabled));
        Assert.Same(w.ASave, Looks.Focused(w));   // a disabled button loses the keyboard: it was handed back
        w.Close();
    });

    [Fact]
    public void AnErrorInAboutIsAnnouncedAndCanBeSelectedAndCopied() => Sta.Run(() =>
    {
        PjAbout w = new(_ => throw new System.ComponentModel.Win32Exception("no"), Path.GetTempPath(), () => true);
        Looks.ShowOutOfSight(w);
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        w.OnSource(w, new RoutedEventArgs());
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Same(w.AProblem, Assert.Single(said));
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(w.AProblem));
        Assert.Equal(w.AProblem.Text, Peer(w.AProblem).GetName());
        AssertIsALineOfTextNotAField(w.AProblem);
        Assert.True(w.AProblem.IsReadOnly);
        Assert.True(w.AProblem.Focusable && w.AProblem.IsTabStop);   // the keyboard can reach it to select
        w.AProblem.SelectAll();
        Assert.Equal(w.AProblem.Text, w.AProblem.SelectedText);
        Assert.Contains(PjAbout.SourceOnline, w.AProblem.SelectedText, StringComparison.Ordinal);   // the address, to copy
        w.OnSource(w, new RoutedEventArgs());
        Assert.Equal(2, said.Count);                                   // again, if it happens again
        w.Close();
    });

    // ---- live regions in the main and progress windows ----

    [Fact]
    public void TheHeroAnnouncesOnlyRealChangesPolitely() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new();
        Looks.ShowOutOfSight(w);   // a hero that is not on screen says nothing
        Settle();                  // what showing the window itself said is over before the watching starts
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AHero));
        AutomationPeer peer = Peer(w.AHero);   // a screen reader has asked about it
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        w.Apply(Running, DateTimeOffset.Now);
        Assert.True(Sta.Until(() => said.Count == 1), Said(said));   // the level, the line and the headline are set one after the other: one announcement, not three
        Assert.Same(w.AHero, said[0]);
        Assert.False(Sta.Until(() => said.Count > 1, TimeSpan.FromMilliseconds(200)), Said(said));   // and nothing else in the window spoke
        string first = peer.GetName();
        w.Apply(Running, DateTimeOffset.Now.AddSeconds(5));          // the same statement, a new poll: the same words, and nothing said
        Assert.Equal(first, peer.GetName());
        Assert.False(Sta.Until(() => said.Count > 1, TimeSpan.FromMilliseconds(400)), Said(said));
        w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
        Assert.True(Sta.Until(() => said.Count == 2), Said(said));
        Assert.NotEqual(first, peer.GetName());
        Assert.Contains("It stays off until you start it.", peer.GetName(), StringComparison.Ordinal);   // stopped has a line to say
        w.Close();
    });

    private static string Said(List<UIElement> said) => "announced so far: " + (said.Count == 0 ? "nothing" : string.Join(", ", said.Select(e => (e as FrameworkElement)?.Name is { Length: > 0 } n ? n : e.GetType().Name)));

    private static void Settle() => _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(250));   // lets the dispatcher run what was queued at background priority

    [Fact]
    public void AMainWindowStateIsAnnouncedOnceAndARepeatIsNot() => Sta.Run(() =>
    {
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Settle();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            // a new state sets the level, the line and the headline one after the other: one announcement once they are all in, not three
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
            Assert.True(Sta.Until(() => heard.Contains(w.AHero)), "a new state was not announced");
            Settle();
            Assert.Equal(1, heard.Count(e => ReferenceEquals(e, w.AHero)));
            heard.Clear();
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now.AddSeconds(30));   // the next poll says the same
            Settle();
            Assert.DoesNotContain(w.AHero, heard);
            w.Apply(Running, DateTimeOffset.Now);                                                           // and back: told again
            Assert.True(Sta.Until(() => heard.Contains(w.AHero)));
        }
        w.Close();
    });

    [Fact]
    public void AWindowNotOnScreenAnnouncesNothing() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
            Settle();
        }
        Assert.Empty(heard);   // built but not shown (or hidden to the tray): nobody is looking at it
        w.Close();
    });

    [Fact]
    public void WhileCheckingTheHeroIsNamedWithoutADoubledStopAndItsStatusIsCheckingNotAClaimAboutHelping() => Sta.Run(() =>
    {
        PjMain w = new();
        AutomationPeer peer = Peer(w.AHero);
        Assert.Equal("Checking…", peer.GetName());
        Assert.Equal("Checking", peer.GetItemStatus());   // nothing is known yet: not "Not helping right now", which says something about sharing
        Assert.NotEqual(StatusHero.LevelName(SummaryLevel.Paused), peer.GetItemStatus());
        w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
        Assert.Equal("Not helping right now", peer.GetItemStatus());   // a real pause has the words for a pause again
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Not working", peer.GetItemStatus());
        w.Close();
    });

    [Fact]
    public void AnExpiredNoteRevertsQuietlyToTheStateLine() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Settle();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            w.Note(SnowflakeServiceControl.Sentence(ControlResult.Failed));
            Assert.True(Sta.Until(() => heard.Contains(w.AHero)), "what the press came to was not announced");
            Settle();
            heard.Clear();
            Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now.AddSeconds(11));   // the ten seconds are over, the state is the same
            Settle();
            Assert.Equal("It stays off until you start it.", w.AHero.Line);   // the line is the state's again...
            Assert.DoesNotContain(w.AHero, heard);                          // ...and nobody is read the whole statement a second time
            w.Apply(Running, DateTimeOffset.Now.AddSeconds(16));            // a real change is still announced
            Assert.True(Sta.Until(() => heard.Contains(w.AHero)));
        }
        w.Close();
    });

    [Fact]
    public void ARepeatedFailureIsAnnouncedAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Settle();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            ElevatedResult failed = new(false, SnowflakeServiceControl.Sentence(ControlResult.NotAllowed), Undone: true);
            w.Note(PjMain.FailureLine(failed), TimeSpan.FromMinutes(1));
            Assert.True(Sta.Until(() => heard.Count == 1));
            Settle();
            w.Note(PjMain.FailureLine(failed), TimeSpan.FromMinutes(1));   // the second try fails for the same reason: the line is the very same words
            Assert.True(Sta.Until(() => heard.Count == 2), "the same failure the second time was not announced");
            Settle();
            Assert.Equal(2, heard.Count);   // once each, not more
        }
        w.Close();
    });

    [Fact]
    public void AFailureNoteGoesAtOnceWhenTheLevelOrTheButtonChangesNotOnlyAtItsTime() => Sta.Run(() =>
    {
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now);
        w.Note("Use the Windows account that first started sharing.", TimeSpan.FromMinutes(1));
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now.AddSeconds(5));
        Assert.Equal("Use the Windows account that first started sharing.", w.AHero.Line);   // the same state: the reason stays for the minute
        w.Apply(Running, DateTimeOffset.Now.AddSeconds(10));                           // the person fixed it, and sharing is back
        Assert.Equal(SnowflakeSummary.HelpingLine, w.AHero.Line);                      // the reason is not said over "Helping 3 people"
        Assert.DoesNotContain("Use the Windows account", Peer(w.AHero).GetName(), StringComparison.Ordinal);
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now.AddSeconds(15));
        Assert.Equal(SnowflakeSummary.SwitchedOff.Line, w.AHero.Line);                 // and it does not come back with the old state
        w.Close();
    });

    [Fact]
    public void WhatAButtonPressCameToIsAnnouncedAtOnce() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new() { RunAction = (_, _) => Task.FromResult(ControlResult.Failed), Settle = TimeSpan.Zero };
        w.Apply(Running, DateTimeOffset.Now);
        Click(w.AAction);
        Assert.True(Sta.Until(() => w.AHero.Line == SnowflakeServiceControl.Sentence(ControlResult.Failed)));   // in the hero, which is the live region
        Assert.Contains(SnowflakeServiceControl.Sentence(ControlResult.Failed), Peer(w.AHero).GetName(), StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheProgressWindowAnnouncesOnlyNewSentences() => Sta.Run(() =>
    {
        ProgressWindow w = new();
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        w.Step(new ElevatedProgress(1, 4, "Making the proxy's folder"));
        Assert.Empty(said);                                                // not open yet: nobody would hear it
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => said.Count > 0), "what the window opens on was not said");
        Assert.Same(w.ASay, Assert.Single(said));
        w.Step(new ElevatedProgress(1, 4, "Making the proxy's folder"));   // the same again: nothing new to say
        Assert.Single(said);
        w.Step(new ElevatedProgress(2, 4, "Installing the proxy"));
        Assert.Equal(2, said.Count);
        w.End(new ElevatedResult(true, null, Undone: false));
        Assert.Equal(3, said.Count);                                       // the end is told once, by the statement (it is on show, and is what a screen reader finds)
        Assert.Same(w.AHero, said[2]);                                      // the sentence, hidden then, is set without a word, for what reads the window's text
        Assert.Equal("Done.", w.ASay.Text);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.ASay));
        w.Close();
    });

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
