// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using H.NotifyIcon;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>The real pieces under <see cref="TrayHost"/> and <see cref="PjShell"/> that can be tried without touching the real tray.</summary>
public sealed class TrayShellTests
{
    [Fact]
    public void MenuListsEachChoiceInOrderAndRunsItOnAClick() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();   // never shown: no icon is put in the real tray
        List<TrayCommand> chosen = [];
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Menu, chosen.Add);
        Assert.NotNull(icon.Menu);
        MenuItem[] items = [.. icon.Menu.Items.OfType<MenuItem>()];
        Assert.Equal(["Open Puddle Jumper", "Start sharing", "Settings", "About Puddle Jumper", "Close Puddle Jumper"], items.Select(AutomationProperties.GetName));
        Assert.Equal(["_Open Puddle Jumper", "_Start sharing", "S_ettings", "_About Puddle Jumper", "_Close Puddle Jumper"], items.Select(i => ((AccessText)i.Header).Text));   // each letter once
        Assert.All(items, i => Assert.False(i.IsCheckable));   // plain entries: the sign-in choice is in Settings
        foreach (MenuItem item in items) { item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }
        Assert.Equal([TrayCommand.Open, TrayCommand.Start, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], chosen);
    });

    [Fact]
    public void ReplacedIconsStayUsableAndCanBeSetAgain() => Sta.Run(() =>
    {
        // The tray library disposes the icon it held when given another, and the tray keeps one icon per state and sets them again: handed its own, a state shown
        // before came back as a disposed icon, the set failed, and the icon and the menu stayed as they were.
        using ShellTrayIcon icon = new();   // never shown: no icon is put in the real tray
        using System.Drawing.Icon good = (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        using System.Drawing.Icon paused = (System.Drawing.Icon)System.Drawing.SystemIcons.Information.Clone();
        icon.SetIcon(good);
        icon.SetIcon(paused);
        icon.SetIcon(good);
        Assert.NotEqual(IntPtr.Zero, good.Handle);     // Handle throws once an icon is disposed
        Assert.NotEqual(IntPtr.Zero, paused.Handle);
        Assert.NotSame(good, icon.Taskbar.Icon);       // the library holds a copy of its own
    });

    [Fact]
    public void TheTooltipWaitsUntilTheIconIsAdded() => Sta.Run(() =>
    {
        // Windows 11 keeps the words of the add in the icon's name, so no state may be among them.
        using ShellTrayIcon icon = new();   // never shown: no icon is put in the real tray
        icon.SetToolTip("Puddle Jumper - Checking…");
        icon.SetToolTip("Puddle Jumper - Sharing, with a warning");
        Assert.Equal(string.Empty, icon.AppliedToolTip);   // not yet: the icon has not been added, so there is nothing for Windows to remember as the first
    });

    [Fact]
    public void ShowAddsTheIconThenGivesItTheLatestTooltip() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { TipIsTheNameAlone = false };
        List<string> atTheAdd = [];
        (icon.Keeper.Taskbar, icon.Keeper.Answers, icon.InTray) = (() => 7, _ => true, _ => true);
        icon.AddToTray = _ => atTheAdd.Add(icon.Taskbar.TrayIcon.ToolTip);   // the add itself is not done: no icon goes into the real tray
        icon.SetToolTip("Puddle Jumper - Checking…");
        icon.SetToolTip("Puddle Jumper - Sharing, with a warning");
        icon.Show();
        Assert.Equal(["Puddle Jumper"], atTheAdd);                                                // the name Windows 11 keeps
        Assert.Equal("Puddle Jumper - Sharing, with a warning", icon.AppliedToolTip);              // and straight after it has the latest words, not the first
        icon.SetToolTip("Puddle Jumper - Helping 3 people");
        Assert.Equal("Puddle Jumper - Helping 3 people", icon.AppliedToolTip);                     // once added, a change goes straight in
    });

    [Fact]
    public void TheRealMenuWearsTheFamilysLookWithALineBeforeClose() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Menu, _ => { });
        ContextMenu menu = icon.Menu!;
        // the choices about Puddle Jumper, a line, then Close
        Assert.Equal(["MenuItem", "MenuItem", "MenuItem", "MenuItem", "Separator", "MenuItem"], menu.Items.Cast<object>().Select(i => i.GetType().Name));
        Assert.Same(menu.FindResource("Brand.Style.ContextMenu"), menu.Style);
        foreach (MenuItem item in menu.Items.OfType<MenuItem>()) { Assert.Same(menu.FindResource("Brand.Style.MenuItem"), item.Style); }
        Assert.Same(menu.FindResource("Brand.Style.MenuSeparator"), menu.Items.OfType<Separator>().Single().Style);
        // the line is not an entry: it is never focused or read as a choice, and the entries keep their order for the keyboard
        Assert.False(menu.Items.OfType<Separator>().Single().Focusable);
        // the same entries again leave the menu where it is, with its line
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Menu, _ => { });
        Assert.Same(menu, icon.Menu);
        // Close alone has no line above it
        icon.SetMenu([new TrayMenuItem("Close Puddle Jumper", TrayCommand.Exit)], _ => { });
        Assert.Empty(icon.Menu!.Items.OfType<Separator>());
    });

    private static MenuItem Entry(ShellTrayIcon icon, TrayCommand command) =>
        icon.Menu!.Items.OfType<MenuItem>().Single(i => i.Tag is TrayCommand c && c == command);

    [Fact]
    public void SameEntriesKeepTheMenuButNewOnesReplaceIt() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        List<TrayCommand> chosen = [];
        TrayMenuItem[] plain = [new("Open Puddle Jumper", TrayCommand.Open), new("About Puddle Jumper", TrayCommand.About)];
        icon.SetMenu(plain, c => chosen.Add(c));
        ContextMenu first = icon.Menu!;
        icon.SetMenu(plain, c => chosen.Add(c));
        Assert.Same(first, icon.Menu);                                // same menu object, not swapped
        List<TrayCommand> later = [];
        icon.SetMenu(plain, c => later.Add(c));   // a new callback is the one a click reaches
        Entry(icon, TrayCommand.Open).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Empty(chosen);
        Assert.Equal([TrayCommand.Open], later);
        icon.SetMenu([plain[0]], _ => { });                           // different entries: a new menu
        Assert.NotSame(first, icon.Menu);
    });

    [Fact]
    public void EveryEntryAndTheMenuHaveScreenReaderText() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        TrayCommand[] all = Enum.GetValues<TrayCommand>();
        icon.SetMenu([.. all.Select(c => new TrayMenuItem(c.ToString(), c))], _ => { });
        Assert.Equal("Puddle Jumper", AutomationProperties.GetName(icon.Menu!));
        foreach (TrayCommand c in all)
        {
            string help = AutomationProperties.GetHelpText(Entry(icon, c));
            Assert.EndsWith(".", help, StringComparison.Ordinal);
            Assert.True(help.Length > 12, c.ToString());
        }
        Assert.Equal(all.Length, all.Select(ShellTrayIcon.HelpFor).Distinct().Count());   // none is a copy of another
    });

    [Fact]
    public void AnOpenMenuGetsTheNewEntriesWhenItCloses() => Sta.Run(() =>
    {
        // The first reading comes a moment after the app starts and changes "checking"'s entries to the state's: a swap while the person has the menu open took it from under them.
        using ShellTrayIcon icon = new();
        List<TrayCommand> chosen = [];
        icon.SetMenu([new TrayMenuItem("One", TrayCommand.Open)], _ => { });
        ContextMenu first = icon.Menu!;
        first.IsOpen = true;
        try
        {
            Assert.True(first.IsOpen, "the menu did not open: this test cannot tell a swap from a menu that was never open");
            icon.SetMenu([new TrayMenuItem("Two", TrayCommand.Exit), new TrayMenuItem("Three", TrayCommand.About)], _ => { });
            icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Stop", TrayCommand.Stop), new TrayMenuItem("Close", TrayCommand.Exit)], chosen.Add);   // the newest wins
            Assert.Same(first, icon.Menu);   // the open menu is the one in the tray still
            Assert.True(first.IsOpen);
            Assert.Equal(["One"], first.Items.OfType<MenuItem>().Select(AutomationProperties.GetName));
        }
        finally { first.IsOpen = false; }
        Assert.True(Sta.Until(() => !ReferenceEquals(first, icon.Menu)), "the menu closed and the entries that came meanwhile were not put in");
        Assert.Equal(["Open", "Stop", "Close"], icon.Menu!.Items.OfType<MenuItem>().Select(AutomationProperties.GetName));
        Entry(icon, TrayCommand.Stop).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal([TrayCommand.Stop], chosen);   // with the callback that came with them
        ContextMenu second = icon.Menu!;
        second.IsOpen = true;
        try
        {
            icon.SetMenu([new TrayMenuItem("Two", TrayCommand.Exit)], _ => { });   // changed while open ...
            icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Stop", TrayCommand.Stop), new TrayMenuItem("Close", TrayCommand.Exit)], _ => { });   // ... and back to what is shown
        }
        finally { second.IsOpen = false; }
        Assert.False(Sta.Until(() => !ReferenceEquals(second, icon.Menu), TimeSpan.FromMilliseconds(300)));
        Assert.Same(second, icon.Menu);   // nothing left waiting: it is not swapped for what it already is
    });

    [Fact]
    public void ARightClickRefreshesAStuckOpenMenu() => Sta.Run(() =>
    {
        // the wait for "closed" must not be the only way out: a menu whose IsOpen stays true (or whose Closed is never raised) would keep the "checking" entries for good
        using ShellTrayIcon icon = new();
        List<TrayCommand> chosen = [];
        icon.SetMenu([new TrayMenuItem("One", TrayCommand.Open)], _ => { });
        ContextMenu first = icon.Menu!;
        first.IsOpen = true;
        try
        {
            Assert.True(first.IsOpen, "the menu did not open: this test cannot tell a swap from a menu that was never open");
            icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Stop", TrayCommand.Stop)], chosen.Add);
            Assert.Same(first, icon.Menu);   // kept while it says it is open
            icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.PreviewTrayContextMenuOpenEvent));   // the person right-clicks again, with IsOpen still true
            Assert.NotSame(first, icon.Menu);
            Assert.Equal(["Open", "Stop"], icon.Menu!.Items.OfType<MenuItem>().Select(AutomationProperties.GetName));
            Entry(icon, TrayCommand.Stop).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal([TrayCommand.Stop], chosen);
        }
        finally { first.IsOpen = false; }
        ContextMenu second = icon.Menu!;
        Assert.False(Sta.Until(() => !ReferenceEquals(second, icon.Menu), TimeSpan.FromMilliseconds(300)));   // the old menu closing later does not swap the new one again
    });

    /// <summary>The package raises these events inside Windows' call, where nothing else catches an error.</summary>
    [Fact]
    public void ACardOrMenuThatCannotBeMadeDoesNotEndTheApp() => Sta.Run(() =>
    {
        List<string> log = [];
        using ShellTrayIcon icon = new() { Log = log.Add };
        icon.SetState("Sharing", SummaryLevel.Good, [null!]);   // no number can be read from it
        RoutedEventArgs card = new(TaskbarIcon.PreviewTrayToolTipOpenEvent);
        icon.Taskbar.RaiseEvent(card);
        Assert.True(card.Handled);   // no card, rather than an old one
        Assert.StartsWith("the tray could not make the card: ", Assert.Single(log), StringComparison.Ordinal);
        icon.SetState("Sharing", SummaryLevel.Good, null);
        card = new(TaskbarIcon.PreviewTrayToolTipOpenEvent);
        icon.Taskbar.RaiseEvent(card);
        Assert.False(card.Handled);

        log.Clear();
        icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Close", TrayCommand.Exit)], _ => { });
        ContextMenu first = icon.Menu!;
        first.IsOpen = true;
        try
        {
            Assert.True(first.IsOpen, "the menu did not open: nothing would wait");
            TrayMenuItem?[] waiting = [null];
            icon.SetMenu(waiting!, _ => { });
            RoutedEventArgs menu = new(TaskbarIcon.PreviewTrayContextMenuOpenEvent);
            icon.Taskbar.RaiseEvent(menu);
            Assert.False(menu.Handled);
            Assert.Same(first, icon.Menu);   // the last one opens: it can still close the app
            Assert.StartsWith("the tray could not make the menu: ", Assert.Single(log), StringComparison.Ordinal);
            waiting[0] = new TrayMenuItem("Stop", TrayCommand.Stop);
            icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.PreviewTrayContextMenuOpenEvent));
            Assert.Equal(["Stop"], icon.Menu!.Items.OfType<MenuItem>().Select(AutomationProperties.GetName));   // tried again
        }
        finally { first.IsOpen = false; }
    });

    /// <summary>Every menu a state can bring: each letter once, and each on a letter of its entry's words.</summary>
    [Fact]
    public void NoTwoEntriesOfAMenuShareALetter()
    {
        foreach (ControlAction action in Enum.GetValues<ControlAction>())
        {
            foreach (bool on in new[] { true, false })
            {
                string[] marked = [.. TrayModel.Of(SnowflakeSummary.Of(null), action, on, counted: true).Menu.Select(ShellTrayIcon.Lettered)];
                char[] letters = [.. marked.Select(t => char.ToUpperInvariant(t[t.IndexOf('_') + 1]))];
                Assert.All(marked, t => Assert.Equal(1, t.Count(c => c == '_')));
                Assert.Equal(letters.Length, letters.Distinct().Count());
            }
        }
    }

    /// <summary>The first line is the state, which changes where it stands, in an open menu too. A menu with no state yet has no such line.</summary>
    [Fact]
    public void TheMenuBeginsWithTheStateAndKeepsItCurrent() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        TrayMenuItem[] items = [new("Open Puddle Jumper", TrayCommand.Open), new("Start sharing", TrayCommand.PutRight), new("Close Puddle Jumper", TrayCommand.Exit)];
        icon.SetState("Checking", null, null);
        icon.SetMenu(items, _ => { });
        ContextMenu menu = icon.Menu!;
        TrayState row = Assert.IsType<TrayState>(menu.Items[0]);
        Assert.Equal(["TrayState", "Separator", "MenuItem", "MenuItem", "Separator", "MenuItem"], menu.Items.Cast<object>().Select(i => i.GetType().Name));
        Assert.Equal(("Checking", true), (row.Words, row.Checking));
        icon.SetState("Helping 3 people now", SummaryLevel.Good, [new("Connections", "8")]);
        icon.SetMenu(items, _ => { });
        Assert.Same(menu, icon.Menu);
        Assert.Equal(("Helping 3 people now", false, SummaryLevel.Good), (row.Words, row.Checking, row.Level));
        MenuItem open = Entry(icon, TrayCommand.Open), asks = Entry(icon, TrayCommand.PutRight);
        Assert.Equal((FontWeights.SemiBold, FontWeights.Normal), (open.FontWeight, asks.FontWeight));
        Assert.Single(((StackPanel)asks.Header).Children.OfType<UacShieldMark>());   // Windows asks: the shield says so, as on the window's button
        TrayCard card = icon.CardNow();
        Assert.Equal("Puddle Jumper, Helping 3 people now. Today: Connections 8", AutomationProperties.GetName(card));
        icon.SetState("Switched on", SummaryLevel.Paused, [new("Connections", "8")], "Today, up to 14:00");
        Assert.Equal("Puddle Jumper, Switched on. Today, up to 14:00: Connections 8", AutomationProperties.GetName(icon.CardNow()));
        icon.SetState("Stopped", SummaryLevel.Paused, null);
        Assert.Null(icon.CardNow().Figures);
    });

    [Fact]
    public void OnWindows11TheTipNeverHasAState() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { TipIsTheNameAlone = true };
        (icon.Keeper.Taskbar, icon.Keeper.Answers, icon.InTray) = (() => 7, _ => true, _ => true);
        icon.AddToTray = _ => { };
        icon.SetToolTip("Puddle Jumper - Stopped");
        icon.Show();
        Assert.Equal("Puddle Jumper", icon.AppliedToolTip);
        icon.SetToolTip("Puddle Jumper - Sharing");
        Assert.Equal("Puddle Jumper", icon.AppliedToolTip);
    });

    /// <summary>The card comes where Windows' own note was, made as it opens, and goes when the menu comes. Windows' name for the icon stays its words.</summary>
    [Fact]
    public void TheCardTakesThePlaceOfWindowsNote() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { TipIsTheNameAlone = false };
        nint bar = 7;
        List<bool> windowsTip = [];
        (icon.Keeper.Taskbar, icon.Keeper.Answers, icon.InTray) = (() => bar, _ => true, _ => true);
        icon.AddToTray = _ => windowsTip.Add(icon.Taskbar.TrayIcon.UseStandardTooltip);
        icon.SetToolTip("Puddle Jumper - Stopped");
        icon.SetState("Stopped", SummaryLevel.Paused, null);
        icon.Show();
        Assert.False(icon.Taskbar.TrayIcon.UseStandardTooltip);
        Assert.Equal("Puddle Jumper - Stopped", icon.AppliedToolTip);
        ToolTip holder = Assert.IsType<ToolTip>(icon.Taskbar.TrayToolTip);
        holder.Placement = PlacementMode.Custom;
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.PreviewTrayToolTipOpenEvent));
        Assert.Equal("Stopped", Assert.IsType<TrayCard>(holder.Content).State);
        Assert.Equal(PlacementMode.Mouse, holder.Placement);   // its place is looked up each time; Windows does not know this icon
        holder.IsOpen = true;
        icon.SetState("Sharing", SummaryLevel.Good, null);
        Assert.Equal("Sharing", ((TrayCard)holder.Content).State);   // it follows while it shows
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.PreviewTrayContextMenuOpenEvent));
        Assert.False(holder.IsOpen);
        bar = 8;
        icon.Show();   // again, in a new taskbar
        Assert.Equal([false, false], windowsTip);
        Assert.True(icon.IsThere);
        Assert.Same(holder, icon.Taskbar.TrayToolTip);
    });

    [Fact]
    public void AClickTakesTheCardAwayAndAnErrorInItIsLogged() => Sta.Run(() =>
    {
        List<string> log = [];
        using ShellTrayIcon icon = new() { Log = log.Add };
        (icon.Keeper.Taskbar, icon.Keeper.Answers, icon.InTray, icon.AddToTray) = (() => 7, _ => true, _ => true, _ => { });
        icon.Show();
        ToolTip card = Assert.IsType<ToolTip>(icon.Taskbar.TrayToolTip);
        icon.Clicked += () => throw new InvalidOperationException("no window");
        card.IsOpen = true;
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayLeftMouseUpEvent));
        Assert.False(card.IsOpen);
        Assert.Equal(["the tray could not make a click on the icon: no window"], log);
    });

    /// <summary>The package shows no card while a menu says that it is open.</summary>
    [Fact]
    public void AMenuThatIsGoneDoesNotHoldTheCardBack() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open)], _ => { });
        ContextMenu gone = icon.Menu!;
        gone.IsOpen = true;
        Assert.True(Sta.Until(() => PresentationSource.FromVisual(gone) is not null));
        Moves();
        Assert.Same(gone, icon.Menu);   // still on show
        ((HwndSource)PresentationSource.FromVisual(gone)!).Dispose();
        Assert.True(gone.IsOpen);
        Moves();
        Assert.False(icon.Menu!.IsOpen);
        Assert.Equal(["Open"], icon.Menu.Items.OfType<MenuItem>().Select(AutomationProperties.GetName));

        void Moves() => icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayMouseMoveEvent));
    });

    /// <summary>Otherwise the arrow keys do nothing after it.</summary>
    [NoTaskbarFact]
    public void EscGivesTheKeyboardBackToTheIcons() => Sta.Run(() =>
    {
        using FakeTaskbar bar = new();
        using ShellTrayIcon icon = new();
        icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open)], _ => { });
        icon.Show();
        ContextMenu menu = icon.Menu!;
        menu.IsOpen = true;
        Assert.True(Sta.Until(() => PresentationSource.FromVisual(menu) is not null));
        Press(Key.Down);
        Press(Key.Escape);
        menu.IsOpen = false;
        Assert.True(Sta.Until(() => bar.KeyboardBacks > 0));
        Assert.Equal(1, bar.KeyboardBacks);

        void Press(Key key) => menu.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu)!, 0, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
    });

    /// <summary>Windows 10 tells of Enter and Space with a message of its own, Enter twice; Windows 11 with the mouse's.</summary>
    [Fact]
    public void AKeyOnTheIconDoesWhatAClickDoesOnce() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        int clicks = 0;
        icon.Clicked += () => clicks++;
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayKeyboardKeySelectEvent));
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayKeyboardKeySelectEvent));
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayLeftMouseUpEvent));
        Assert.Equal(1, clicks);
    });

    [Fact]
    public void ShiftF10OnTheIconOpensTheMenuOnce() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        icon.SetMenu([new TrayMenuItem("Open Puddle Jumper", TrayCommand.Open)], _ => { });
        int opened = 0;
        icon.Menu!.Opened += (_, _) => opened++;
        try
        {
            icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayKeyboardContextMenuEvent));
            Assert.True(Sta.Until(() => icon.Menu!.IsOpen));
            icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayKeyboardContextMenuEvent));
            Assert.Equal(1, opened);
        }
        finally { icon.Menu!.IsOpen = false; }
    });

    [Fact]
    public void ClickingTheIconOrItsNotificationRaisesClicked() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        int clicks = 0;
        icon.Clicked += () => clicks++;
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayLeftMouseUpEvent));
        Assert.Equal(1, clicks);
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayBalloonTipClickedEvent));
        Assert.Equal(2, clicks);
    });

    [Fact]
    public void ANewMenuReplacesTheOldOne() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        icon.SetMenu([new TrayMenuItem("One", TrayCommand.Open)], _ => { });
        ContextMenu first = icon.Menu!;
        icon.SetMenu([new TrayMenuItem("Two", TrayCommand.Exit), new TrayMenuItem("Three", TrayCommand.About)], _ => { });
        Assert.NotSame(first, icon.Menu);
        Assert.Equal(2, icon.Menu!.Items.Count);
    });

    [Fact]
    public void TheDispatcherTimerStartsStopsAndTicks() => Sta.Run(() =>
    {
        using DispatcherTrayTimer timer = new(TimeSpan.FromMilliseconds(20));
        int ticks = 0;
        timer.Tick += () => ticks++;
        Assert.False(timer.IsEnabled);
        timer.Start();
        Assert.True(timer.IsEnabled);
        Assert.True(Sta.Until(() => ticks > 0));
        timer.Stop();
        Assert.False(timer.IsEnabled);
        int after = ticks;
        Assert.False(Sta.Until(() => ticks > after + 1, TimeSpan.FromSeconds(2)));   // stopped: no more
    });

    [Fact]
    public void TheMarkViewIsNamedAsAnImageForScreenReaders() => Sta.Run(() =>
    {
        MarkView view = new();
        System.Windows.Automation.AutomationProperties.SetName(view, "A logo");
        System.Windows.Automation.Peers.AutomationPeer? peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(view);
        Assert.NotNull(peer);
        Assert.Equal(System.Windows.Automation.Peers.AutomationControlType.Image, peer.GetAutomationControlType());
        Assert.Equal("A logo", peer.GetName());
        Assert.Equal("MarkView", peer.GetClassName());
        Assert.True(peer.IsControlElement());
        Assert.True(peer.IsContentElement());
        Assert.Null(peer.GetChildren());
    });

    [Fact]
    public void MotionPreferenceKnowsWhichSettingsAreMotion() => Sta.Run(() =>
    {
        _ = MotionPreference.PrefersStill();
        Assert.True(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation))));
        Assert.True(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(nameof(SystemParameters.IsRemoteSession))));
        Assert.False(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast))));
        Assert.False(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(null)));
    });

    [Fact]
    public void TheRealPartsAreBuiltFromTheRealThings() => Sta.Run(() =>
    {
        // not started: the tray icon is never shown here
        TrayParts parts = TrayParts.Real();
        try
        {
            Assert.IsType<ShellTrayIcon>(parts.Icon);
            Assert.IsType<DispatcherTrayTimer>(parts.Timer);
            Assert.False(parts.Timer.IsEnabled);
            Assert.Equal(TimeSpan.FromMilliseconds(1500), parts.Settle);
            Assert.Equal(parts.Look().Size, TrayIconSize.Current());
        }
        finally
        {
            parts.Icon.Dispose();
            parts.Timer.Dispose();
        }
    });
}
