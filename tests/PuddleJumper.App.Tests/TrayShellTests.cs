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
using Sgc.Tray;

namespace PuddleJumper.App.Tests;

/// <summary>The real pieces under <see cref="TrayHost"/> and <see cref="PjShell"/> that can be tried without touching the real tray.</summary>
public sealed class TrayShellTests
{
    private static ShellTrayIcon Shared(List<string>? log = null) => new(MainWindow.AppName, (what, _) => log?.Add(what));

    private static void Raise(ShellTrayIcon icon, RoutedEvent what) => icon.Taskbar.RaiseEvent(new RoutedEventArgs(what));

    [Fact]
    public void MenuListsEachChoiceInOrderAndRunsItOnAClick() => Sta.Run(() =>
    {
        using PjTrayIcon icon = new(Shared());   // never shown: no icon is put in the real tray
        List<TrayCommand> before = [], chosen = [];
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Menu, before.Add);
        ContextMenu menu = icon.MenuNow();
        icon.SetMenu([], chosen.Add);   // the newest is the one a click reaches
        MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];
        Assert.Equal(["Open Puddle Jumper", "Start sharing", "Settings", "About Puddle Jumper", "Close Puddle Jumper"], items.Select(AutomationProperties.GetName));
        Assert.Equal(["_Open Puddle Jumper", "_Start sharing", "S_ettings", "_About Puddle Jumper", "_Close Puddle Jumper"], items.Select(i => ((AccessText)i.Header).Text));   // each letter once
        Assert.All(items, i => Assert.False(i.IsCheckable));   // plain entries: the sign-in choice is in Settings
        foreach (MenuItem item in items) { item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }
        Assert.Equal([TrayCommand.Open, TrayCommand.Start, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], chosen);
        Assert.Empty(before);
    });

    [Fact]
    public void TheMenuWearsTheFamilysLookWithALineBeforeClose() => Sta.Run(() =>
    {
        using PjTrayIcon icon = new(Shared());
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Menu, _ => { });
        ContextMenu menu = icon.MenuNow();
        Assert.Equal(["MenuItem", "MenuItem", "MenuItem", "MenuItem", "Separator", "MenuItem"], menu.Items.Cast<object>().Select(i => i.GetType().Name));
        Assert.Same(menu.FindResource("Brand.Style.ContextMenu"), menu.Style);
        foreach (MenuItem item in menu.Items.OfType<MenuItem>()) { Assert.Same(menu.FindResource("Brand.Style.MenuItem"), item.Style); }
        Assert.Same(menu.FindResource("Brand.Style.MenuSeparator"), menu.Items.OfType<Separator>().Single().Style);
        // the line is not an entry: it is never focused or read as a choice, and the entries keep their order for the keyboard
        Assert.False(menu.Items.OfType<Separator>().Single().Focusable);
        // Close alone has no line above it
        icon.SetMenu([new TrayMenuItem("Close Puddle Jumper", TrayCommand.Exit)], _ => { });
        Assert.Empty(icon.MenuNow().Items.OfType<Separator>());
    });

    private static MenuItem Entry(ContextMenu menu, TrayCommand command) =>
        menu.Items.OfType<MenuItem>().Single(i => i.Tag is TrayCommand c && c == command);

    [Fact]
    public void EveryEntryAndTheMenuHaveScreenReaderText() => Sta.Run(() =>
    {
        using PjTrayIcon icon = new(Shared());
        TrayCommand[] all = Enum.GetValues<TrayCommand>();
        icon.SetMenu([.. all.Select(c => new TrayMenuItem(c.ToString(), c))], _ => { });
        ContextMenu menu = icon.MenuNow();
        Assert.Equal("Puddle Jumper", AutomationProperties.GetName(menu));
        foreach (TrayCommand c in all)
        {
            string help = AutomationProperties.GetHelpText(Entry(menu, c));
            Assert.EndsWith(".", help, StringComparison.Ordinal);
            Assert.True(help.Length > 12, c.ToString());
        }
        Assert.Equal(all.Length, all.Select(PjTrayIcon.HelpFor).Distinct().Count());   // none is a copy of another
    });

    /// <summary>The first reading comes a moment after the start: a swap then would take the menu from under the person.</summary>
    [Fact]
    public void AnOpenMenuStaysAndTheNextOneHasTheNewestEntries() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ShellTrayIcon shared = Shared();
        using PjTrayIcon icon = new(shared);
        icon.SetMenu([new TrayMenuItem("One", TrayCommand.Open)], _ => { });
        shared.Taskbar.ShowContextMenu(default);
        ContextMenu first = shared.Taskbar.ContextMenu;
        Assert.True(first.IsOpen, "the menu did not open: this test cannot tell a swap from a menu that was never open");
        icon.SetMenu([new TrayMenuItem("Two", TrayCommand.Exit)], _ => { });
        icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Stop", TrayCommand.Stop)], _ => { });
        Assert.Same(first, shared.Taskbar.ContextMenu);
        Assert.True(first.IsOpen);
        Assert.Equal(["One"], Names(first));
        first.IsOpen = false;
        shared.Taskbar.ShowContextMenu(default);
        Assert.Equal(["Open", "Stop"], Names(shared.Taskbar.ContextMenu));
        shared.Taskbar.ContextMenu.IsOpen = false;
    });

    private static IEnumerable<string> Names(ContextMenu? menu) => menu!.Items.OfType<MenuItem>().Select(AutomationProperties.GetName);

    /// <summary>The package raises these events inside Windows' call, where nothing else catches an error.</summary>
    [Fact]
    public void ACardOrMenuThatCannotBeMadeDoesNotEndTheApp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> log = [];
        using ShellTrayIcon shared = Shared(log);
        using PjTrayIcon icon = new(shared);
        icon.SetState("Sharing", SummaryLevel.Good, [null!]);   // no number can be read from it
        RoutedEventArgs card = new(TaskbarIcon.PreviewTrayToolTipOpenEvent);
        shared.Taskbar.RaiseEvent(card);
        Assert.True(card.Handled);   // no card, rather than an old one
        Assert.Equal(["making the card"], log);

        log.Clear();
        icon.SetMenu([new TrayMenuItem("Close", TrayCommand.Exit)], _ => { });
        shared.Taskbar.ShowContextMenu(default);
        ContextMenu first = shared.Taskbar.ContextMenu;
        first.IsOpen = false;
        icon.SetMenu([null!], _ => { });
        shared.Taskbar.ShowContextMenu(default);
        Assert.Equal(["making the menu"], log);
        Assert.Same(first, shared.Taskbar.ContextMenu);
        Assert.True(first.IsOpen);   // it can still close the app
        icon.SetState("Stopped", SummaryLevel.Paused, null);
        Assert.Equal("Stopped", Assert.IsType<TrayState>(first.Items[0]).Words);
        first.IsOpen = false;
    });

    /// <summary>Every menu a state can bring: each letter once, and each on a letter of its entry's words.</summary>
    [Fact]
    public void NoTwoEntriesOfAMenuShareALetter()
    {
        foreach (ControlAction action in Enum.GetValues<ControlAction>())
        {
            foreach (bool on in new[] { true, false })
            {
                string[] marked = [.. TrayModel.Of(SnowflakeSummary.Of(null), action, on, counted: true).Menu.Select(PjTrayIcon.Lettered)];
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
        using PjTrayIcon icon = new(Shared());
        TrayMenuItem[] items = [new("Open Puddle Jumper", TrayCommand.Open), new("Start sharing", TrayCommand.PutRight), new("Close Puddle Jumper", TrayCommand.Exit)];
        icon.SetState("Checking", null, null);
        icon.SetMenu(items, _ => { });
        ContextMenu menu = icon.MenuNow();
        TrayState row = Assert.IsType<TrayState>(menu.Items[0]);
        Assert.Equal(["TrayState", "Separator", "MenuItem", "MenuItem", "Separator", "MenuItem"], menu.Items.Cast<object>().Select(i => i.GetType().Name));
        Assert.Equal(("Checking", true), (row.Words, row.Checking));
        icon.SetState("Helping 3 people now", SummaryLevel.Good, [new("Connections", "8")]);
        Assert.Equal(("Helping 3 people now", false, SummaryLevel.Good), (row.Words, row.Checking, row.Level));
        MenuItem open = Entry(menu, TrayCommand.Open), asks = Entry(menu, TrayCommand.PutRight);
        Assert.Equal((FontWeights.SemiBold, FontWeights.Normal), (open.FontWeight, asks.FontWeight));
        Assert.Single(((StackPanel)asks.Header).Children.OfType<UacShieldMark>());   // Windows asks: the shield says so, as on the window's button
        TrayCard card = icon.CardNow();
        Assert.Equal("Puddle Jumper, Helping 3 people now. Today: Connections 8", AutomationProperties.GetName(card));
        icon.SetState("Switched on", SummaryLevel.Paused, [new("Connections", "8")], "Today, up to 14:00");
        Assert.Equal("Puddle Jumper, Switched on. Today, up to 14:00: Connections 8", AutomationProperties.GetName(icon.CardNow()));
        icon.SetState("Stopped", SummaryLevel.Paused, null);
        Assert.Null(icon.CardNow().Figures);
        icon.SetState("Server not answering", SummaryLevel.Warning, null, reason: "New people cannot connect just now.");
        Assert.Equal("Puddle Jumper, Server not answering. New people cannot connect just now", AutomationProperties.GetName(icon.CardNow()));
    });

    /// <summary>The card comes where Windows' own note was, made as it opens, and follows the state while it shows.</summary>
    [Fact]
    public void TheCardTakesThePlaceOfWindowsNote() => Sta.Run(() =>
    {
        using ShellTrayIcon shared = Shared();
        using PjTrayIcon icon = new(shared);
        Assert.False(shared.Taskbar.TrayIcon.UseStandardTooltip);
        icon.SetState("Stopped", SummaryLevel.Paused, null);
        ToolTip holder = Assert.IsType<ToolTip>(shared.Taskbar.TrayToolTip);
        Raise(shared, TaskbarIcon.PreviewTrayToolTipOpenEvent);
        Assert.Equal("Stopped", Assert.IsType<TrayCard>(holder.Content).State);
        holder.IsOpen = true;
        icon.SetState("Sharing", SummaryLevel.Good, null);
        Assert.Equal("Sharing", ((TrayCard)holder.Content).State);
    });

    [Fact]
    public void AClickTakesTheCardAwayAndAnErrorInItIsLogged() => Sta.Run(() =>
    {
        List<string> log = [];
        using ShellTrayIcon shared = Shared(log);
        using PjTrayIcon icon = new(shared);
        ToolTip card = Assert.IsType<ToolTip>(shared.Taskbar.TrayToolTip);
        icon.Clicked += () => throw new InvalidOperationException("no window");
        card.IsOpen = true;
        Raise(shared, TaskbarIcon.TrayLeftMouseUpEvent);
        Assert.False(card.IsOpen);
        Assert.Equal(["a click on the icon"], log);
    });

    /// <summary>The package shows no card while a menu says that it is open.</summary>
    [Fact]
    public void AMenuThatIsGoneDoesNotHoldTheCardBack() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ShellTrayIcon shared = Shared();
        using PjTrayIcon icon = new(shared);
        icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open)], _ => { });
        shared.Taskbar.ShowContextMenu(default);
        ContextMenu gone = shared.Taskbar.ContextMenu;
        Raise(shared, TaskbarIcon.TrayMouseMoveEvent);
        Assert.Same(gone, shared.Taskbar.ContextMenu);   // still on show
        ((HwndSource)PresentationSource.FromVisual(gone)!).Dispose();
        Assert.True(gone.IsOpen);
        Raise(shared, TaskbarIcon.TrayMouseMoveEvent);
        Assert.NotSame(gone, shared.Taskbar.ContextMenu);
        shared.Taskbar.ShowContextMenu(default);
        Assert.Equal(["Open"], Names(shared.Taskbar.ContextMenu));
        shared.Taskbar.ContextMenu.IsOpen = false;
    });

    /// <summary>Otherwise the arrow keys do nothing after it.</summary>
    [NoTaskbarFact]
    public void EscGivesTheKeyboardBackToTheIcons() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using FakeTaskbar bar = new();
        using ShellTrayIcon shared = Shared();
        using PjTrayIcon icon = new(shared);
        icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open)], _ => { });
        icon.Show();
        shared.Taskbar.ShowContextMenu(default);
        ContextMenu menu = shared.Taskbar.ContextMenu;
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

    [Fact]
    public void ClickingTheIconOrItsNotificationRaisesClicked() => Sta.Run(() =>
    {
        using ShellTrayIcon shared = Shared();
        using PjTrayIcon icon = new(shared);
        int clicks = 0;
        void Count() => clicks++;
        icon.Clicked += Count;
        Raise(shared, TaskbarIcon.TrayLeftMouseUpEvent);
        Assert.Equal(1, clicks);
        Raise(shared, TaskbarIcon.TrayBalloonTipClickedEvent);
        Assert.Equal(2, clicks);
        icon.Clicked -= Count;
        Raise(shared, TaskbarIcon.TrayBalloonTipClickedEvent);
        Assert.Equal(2, clicks);
    });

    [NoTaskbarFact]
    public void ANotificationHasItsTitleAndItsWords() => Sta.Run(() =>
    {
        using FakeTaskbar bar = new();
        using PjTrayIcon icon = new(Shared());
        icon.Show();
        icon.Notify("Puddle Jumper", "Still here.");
        Assert.Equal(("Puddle Jumper", "Still here."), (Assert.Single(bar.Titles), Assert.Single(bar.Notices)));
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
            Assert.IsType<PjTrayIcon>(parts.Icon);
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
