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
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>The real pieces under <see cref="TrayHost"/> and <see cref="AppShell"/> that can be tried without touching the real tray (issue #35).</summary>
public sealed class TrayShellTests
{
    private static Delegate[] ParameterListeners()
    {
        FieldInfo? f = typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged), BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(f);
        return (f.GetValue(null) as Delegate)?.GetInvocationList() ?? [];
    }

    [Fact]
    public void TheRealMenuHasAnEntryForEachChoiceWithItsTickAndRunsTheCommandOnAClick() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();   // never shown: no icon is put in the real tray
        List<TrayCommand> chosen = [];
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start, startsWithWindows: true).Menu, chosen.Add);
        Assert.NotNull(icon.Menu);
        MenuItem[] items = [.. icon.Menu.Items.OfType<MenuItem>()];
        Assert.Equal(["Open Puddle Jumper", "Start sharing", "Settings", "About Puddle Jumper", "Start when I sign in to Windows", "Close Puddle Jumper"], items.Select(i => (string)i.Header).ToArray());
        Assert.Equal([false, false, false, false, true, false], items.Select(i => i.IsChecked).ToArray());
        // only the one on-or-off choice is a tick box (a screen reader then says "checked" or "not checked"); the rest are plain entries
        Assert.Equal([false, false, false, false, true, false], items.Select(i => i.IsCheckable).ToArray());
        foreach (MenuItem item in items) { item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }
        Assert.Equal([TrayCommand.Open, TrayCommand.Start, TrayCommand.Settings, TrayCommand.About, TrayCommand.StartWithWindows, TrayCommand.Exit], chosen);
    });

    [Fact]
    public void TheTooltipIsHeldUntilTheIconIsInTheTrayNotGivenToItWhenItIsAdded() => Sta.Run(() =>
    {
        // Windows says a tray button as the tooltip it was ADDED with plus the current one ("Puddle Jumper - Checking. Puddle Jumper - Sharing, with a warning"). So the
        // icon is added with none, and gets its words straight after: the name is then the current tooltip alone. (Seen in Windows' accessibility tree with a bare icon:
        // added with "first" and changed to "second" it was named "first second"; added with none and given "second" it was named " second".)
        using ShellTrayIcon icon = new();   // never shown: no icon is put in the real tray
        icon.SetToolTip("Puddle Jumper - Checking…");
        icon.SetToolTip("Puddle Jumper - Sharing, with a warning");
        Assert.Equal(string.Empty, icon.AppliedToolTip);   // not yet: the icon has not been added, so there is nothing for Windows to remember as the first
    });

    [Fact]
    public void ShowAddsTheIconWithNoTooltipThenGivesItTheLatestHeldWordsAndLaterOnesAtOnce() => Sta.Run(() =>
    {
        // Without this, an icon added and never given its words would have no tooltip, so no name for a screen reader, with every other test still passing.
        using ShellTrayIcon icon = new();
        List<string> atTheAdd = [];
        icon.AddToTray = _ => atTheAdd.Add(icon.AppliedToolTip);   // the add itself is not done: no icon goes into the real tray
        icon.SetToolTip("Puddle Jumper - Checking…");
        icon.SetToolTip("Puddle Jumper - Sharing, with a warning");
        icon.Show();
        Assert.Equal([string.Empty], atTheAdd);                                                   // nothing was held in the icon when it was added
        Assert.Equal("Puddle Jumper - Sharing, with a warning", icon.AppliedToolTip);              // and straight after it has the latest words, not the first
        icon.SetToolTip("Puddle Jumper - Helping 3 people");
        Assert.Equal("Puddle Jumper - Helping 3 people", icon.AppliedToolTip);                     // once added, a change goes straight in
    });

    [Fact]
    public void TheRealMenuWearsTheFamilysLookWithALineBeforeTheChoiceAboutWindows() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start, startsWithWindows: true).Menu, _ => { });
        ContextMenu menu = icon.Menu!;
        // the choices about Puddle Jumper, a line, the one about Windows, then Close
        Assert.Equal(["MenuItem", "MenuItem", "MenuItem", "MenuItem", "Separator", "MenuItem", "MenuItem"], menu.Items.Cast<object>().Select(i => i.GetType().Name));
        Assert.Same(menu.FindResource("Brand.Style.ContextMenu"), menu.Style);
        foreach (MenuItem item in menu.Items.OfType<MenuItem>()) { Assert.Same(menu.FindResource("Brand.Style.MenuItem"), item.Style); }
        Assert.Same(menu.FindResource("Brand.Style.MenuSeparator"), menu.Items.OfType<Separator>().Single().Style);
        // the line is not an entry: it is never focused or read as a choice, and the entries keep their order for the keyboard
        Assert.False(menu.Items.OfType<Separator>().Single().Focusable);
        // a tick changed leaves the menu where it is, with its line
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start, startsWithWindows: false).Menu, _ => { });
        Assert.Same(menu, icon.Menu);
        Assert.False(Entry(icon, TrayCommand.StartWithWindows).IsChecked);
    });

    private static MenuItem Entry(ShellTrayIcon icon, TrayCommand command) =>
        icon.Menu!.Items.OfType<MenuItem>().Single(i => i.Tag is TrayCommand c && c == command);

    [Fact]
    public void TheSignInEntryIsATickBoxAScreenReaderHearsWithItsState() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start, startsWithWindows: false).Menu, _ => { });
        AutomationPeer? peer = UIElementAutomationPeer.CreatePeerForElement(Entry(icon, TrayCommand.StartWithWindows));
        Assert.NotNull(peer);
        IToggleProvider toggle = Assert.IsAssignableFrom<IToggleProvider>(peer.GetPattern(PatternInterface.Toggle));   // not an Invoke-only entry
        Assert.Equal(ToggleState.Off, toggle.ToggleState);
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start, startsWithWindows: true).Menu, _ => { });
        Assert.Equal(ToggleState.On, toggle.ToggleState);   // the same entry, its tick updated in place
        foreach (TrayCommand plain in new[] { TrayCommand.Open, TrayCommand.Start, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit })
        {
            Assert.Null(UIElementAutomationPeer.CreatePeerForElement(Entry(icon, plain))!.GetPattern(PatternInterface.Toggle));
        }
    });

    [Fact]
    public void ATickIsUpdatedWhereItStandsSoAnOpenMenuIsNeverSwappedButAChangedMenuIsReplaced() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        List<TrayCommand> chosen = [];
        TrayMenuItem[] plain = [new("Open Puddle Jumper", TrayCommand.Open), new("Start when I sign in to Windows", TrayCommand.StartWithWindows, false)];
        icon.SetMenu(plain, c => chosen.Add(c));
        ContextMenu first = icon.Menu!;
        Entry(icon, TrayCommand.StartWithWindows).IsChecked = true;   // what the click itself does to a tick box
        icon.SetMenu(plain, c => chosen.Add(c));
        Assert.Same(first, icon.Menu);                                // same menu object, not swapped
        Assert.False(Entry(icon, TrayCommand.StartWithWindows).IsChecked);   // and the tick put back to what the host says is true
        icon.SetMenu([plain[0], plain[1] with { Checked = true }], c => chosen.Add(c));
        Assert.Same(first, icon.Menu);
        Assert.True(Entry(icon, TrayCommand.StartWithWindows).IsChecked);
        List<TrayCommand> later = [];
        icon.SetMenu([plain[0], plain[1] with { Checked = true }], c => later.Add(c));   // a new callback is the one a click reaches
        Entry(icon, TrayCommand.Open).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Empty(chosen);
        Assert.Equal([TrayCommand.Open], later);
        icon.SetMenu([plain[0]], _ => { });                           // different entries: a new menu
        Assert.NotSame(first, icon.Menu);
    });

    [Fact]
    public void EachEntryTellsAScreenReaderWhatItDoesAndTheMenuHasAName() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        TrayCommand[] all = [TrayCommand.Open, TrayCommand.Start, TrayCommand.Pause, TrayCommand.Continue, TrayCommand.Settings, TrayCommand.About, TrayCommand.StartWithWindows, TrayCommand.Exit];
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
    public void TheMenuAboutToOpenIsTold() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new();
        int opening = 0;
        icon.MenuOpening += () => opening++;
        icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.PreviewTrayContextMenuOpenEvent));
        Assert.Equal(1, opening);
    });

    [Fact]
    public void AMenuThatIsOpenIsNotSwappedWhenTheEntriesChangeAndTheNewestEntriesAreInWhenItCloses() => Sta.Run(() =>
    {
        // The first reading comes a moment after the app starts and changes "checking"'s entries to the state's: a swap while the person has the menu open took it from under them (sgc-labs/Chappaai#312).
        using ShellTrayIcon icon = new();
        List<TrayCommand> chosen = [];
        icon.SetMenu([new TrayMenuItem("One", TrayCommand.Open)], _ => { });
        ContextMenu first = icon.Menu!;
        first.IsOpen = true;
        try
        {
            Assert.True(first.IsOpen, "the menu did not open: this test cannot tell a swap from a menu that was never open");
            icon.SetMenu([new TrayMenuItem("Two", TrayCommand.Exit), new TrayMenuItem("Three", TrayCommand.About)], _ => { });
            icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Pause", TrayCommand.Pause), new TrayMenuItem("Close", TrayCommand.Exit)], chosen.Add);   // the newest wins
            Assert.Same(first, icon.Menu);   // the open menu is the one in the tray still
            Assert.True(first.IsOpen);
            Assert.Equal(["One"], first.Items.OfType<MenuItem>().Select(i => (string)i.Header).ToArray());
        }
        finally { first.IsOpen = false; }
        Assert.True(Sta.Until(() => !ReferenceEquals(first, icon.Menu)), "the menu closed and the entries that came meanwhile were not put in");
        Assert.Equal(["Open", "Pause", "Close"], icon.Menu!.Items.OfType<MenuItem>().Select(i => (string)i.Header).ToArray());
        Entry(icon, TrayCommand.Pause).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal([TrayCommand.Pause], chosen);   // with the callback that came with them
        ContextMenu second = icon.Menu!;
        second.IsOpen = true;
        try
        {
            icon.SetMenu([new TrayMenuItem("Two", TrayCommand.Exit)], _ => { });   // changed while open ...
            icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Pause", TrayCommand.Pause, true), new TrayMenuItem("Close", TrayCommand.Exit)], _ => { });   // ... and back to what is shown
        }
        finally { second.IsOpen = false; }
        Assert.False(Sta.Until(() => !ReferenceEquals(second, icon.Menu), TimeSpan.FromMilliseconds(300)));
        Assert.Same(second, icon.Menu);   // nothing left waiting: it is not swapped for what it already is
    });

    [Fact]
    public void IfAnOpenMenusClosingWasNeverToldTheNextRightClickPutsTheNewestEntriesInBeforeItOpens() => Sta.Run(() =>
    {
        // the wait for "closed" must not be the only way out: a menu whose IsOpen stays true (or whose Closed is never raised) would keep the "checking" entries for good (sgc-labs/Chappaai#312)
        using ShellTrayIcon icon = new();
        List<TrayCommand> chosen = [];
        icon.SetMenu([new TrayMenuItem("One", TrayCommand.Open)], _ => { });
        ContextMenu first = icon.Menu!;
        first.IsOpen = true;
        try
        {
            Assert.True(first.IsOpen, "the menu did not open: this test cannot tell a swap from a menu that was never open");
            icon.SetMenu([new TrayMenuItem("Open", TrayCommand.Open), new TrayMenuItem("Pause", TrayCommand.Pause)], chosen.Add);
            Assert.Same(first, icon.Menu);   // kept while it says it is open
            icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.PreviewTrayContextMenuOpenEvent));   // the person right-clicks again, with IsOpen still true
            Assert.NotSame(first, icon.Menu);
            Assert.Equal(["Open", "Pause"], icon.Menu!.Items.OfType<MenuItem>().Select(i => (string)i.Header).ToArray());
            Entry(icon, TrayCommand.Pause).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal([TrayCommand.Pause], chosen);
        }
        finally { first.IsOpen = false; }
        ContextMenu second = icon.Menu!;
        Assert.False(Sta.Until(() => !ReferenceEquals(second, icon.Menu), TimeSpan.FromMilliseconds(300)));   // the old menu closing later does not swap the new one again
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
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out (docs\review-checklist.md)
    public void TheLookWatcherCallsBackAtOnceAndOnceMoreAfterTheColoursSettle() => Sta.Run(() =>
    {
        int calls = 0;
        using LookWatcher watcher = new(System.Windows.Threading.Dispatcher.CurrentDispatcher, () => calls++);
        Delegate[] mine = [.. ParameterListeners().Where(d => ReferenceEquals(d.Target, watcher))];
        Assert.Single(mine);
        _ = mine[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation)));   // not one it follows
        Assert.False(Sta.Until(() => calls > 0, TimeSpan.FromSeconds(2)));
        _ = mine[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        Assert.True(Sta.Until(() => calls == 1));
        Assert.True(Sta.Until(() => calls == 2));   // a second later: the system's colours settle after the message
        Assert.False(Sta.Until(() => calls > 2, TimeSpan.FromSeconds(2)));
    });

    [Fact]
    public void TheLookWatcherStopsListeningAndNeverCallsBackAfterDispose() => Sta.Run(() =>
    {
        int calls = 0;
        LookWatcher watcher = new(System.Windows.Threading.Dispatcher.CurrentDispatcher, () => calls++);
        Delegate[] before = [.. ParameterListeners().Where(d => ReferenceEquals(d.Target, watcher))];
        Assert.Single(before);
        _ = before[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        watcher.Dispose();                           // with its call-backs still waiting
        Assert.DoesNotContain(ParameterListeners(), d => ReferenceEquals(d.Target, watcher));
        Assert.False(Sta.Until(() => calls > 0, TimeSpan.FromSeconds(2)));
        watcher.Dispose();                           // twice is harmless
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
    public void MotionPreferenceAnswersAndNamesTheSettingsItFollows() => Sta.Run(() =>
    {
        _ = MotionPreference.PrefersStill();
        Assert.True(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation))));
        Assert.True(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(nameof(SystemParameters.IsRemoteSession))));
        Assert.False(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast))));
        Assert.False(MotionPreference.IsMotionSetting(new PropertyChangedEventArgs(null)));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRealPartsAreBuiltFromTheRealThings(bool ownsSignIn) => Sta.Run(() =>
    {
        // not started: the tray icon is never shown here
        TrayParts parts = TrayParts.Real(new StartWithWindows("PuddleJumperTest" + Guid.NewGuid().ToString("N")), @"C:\x\PuddleJumper.exe", ownsSignIn);
        try
        {
            Assert.Equal(ownsSignIn, parts.CanStartWithWindows?.Invoke());   // only the installed copy offers the sign-in choice (#68)
            Assert.IsType<ShellTrayIcon>(parts.Icon);
            Assert.IsType<DispatcherTrayTimer>(parts.Timer);
            Assert.False(parts.Timer.IsEnabled);
            Assert.Equal(TimeSpan.FromMilliseconds(1500), parts.Settle);
            Assert.False(parts.StartsWithWindows());   // off until the person ticks it
            Assert.Equal(parts.Look().Size, TrayIconSize.Current());
        }
        finally
        {
            parts.Icon.Dispose();
            parts.Timer.Dispose();
        }
    });
}
