// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Midway.Core;
using Midway.Shell;
using PuddleJumper.App;

namespace Midway.App.Tests;

/// <summary>The real pieces under <see cref="TrayHost"/> and <see cref="AppShell"/> that can be tried without touching the real tray (issue #170).</summary>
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
        MenuItem[] items = [.. icon.Menu.Items.Cast<MenuItem>()];
        Assert.Equal(["Open Puddle Jumper", "Start the proxy", "Settings", "About Puddle Jumper", "Start when I sign in to Windows", "Close Puddle Jumper"], items.Select(i => (string)i.Header).ToArray());
        Assert.Equal([false, false, false, false, true, false], items.Select(i => i.IsChecked).ToArray());
        Assert.All(items, i => Assert.False(i.IsCheckable));   // the host redraws the tick, the click is not a toggle
        foreach (MenuItem item in items) { item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }
        Assert.Equal([TrayCommand.Open, TrayCommand.Start, TrayCommand.Settings, TrayCommand.About, TrayCommand.StartWithWindows, TrayCommand.Exit], chosen);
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
        Assert.False(Sta.Until(() => ticks > after + 1));   // stopped: no more
    });

    [Fact]
    public void TheLookWatcherCallsBackAtOnceAndOnceMoreAfterTheColoursSettle() => Sta.Run(() =>
    {
        int calls = 0;
        using LookWatcher watcher = new(System.Windows.Threading.Dispatcher.CurrentDispatcher, () => calls++);
        Delegate[] mine = [.. ParameterListeners().Where(d => ReferenceEquals(d.Target, watcher))];
        Assert.Single(mine);
        _ = mine[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation)));   // not one it follows
        Assert.False(Sta.Until(() => calls > 0));
        _ = mine[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        Assert.True(Sta.Until(() => calls == 1));
        Assert.True(Sta.Until(() => calls == 2));   // a second later: the system's colours settle after the message
        Assert.False(Sta.Until(() => calls > 2));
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
        Assert.False(Sta.Until(() => calls > 0));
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

    [Fact]
    public void TheRealPartsAreBuiltFromTheRealThings() => Sta.Run(() =>
    {
        // not started: the tray icon is never shown here
        TrayParts parts = TrayParts.Real(new StartWithWindows("PuddleJumperTest" + Guid.NewGuid().ToString("N")), @"C:\x\PuddleJumper.exe");
        try
        {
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
