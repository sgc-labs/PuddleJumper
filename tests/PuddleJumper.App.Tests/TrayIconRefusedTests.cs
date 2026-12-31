// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Tray;

namespace PuddleJumper.App.Tests;

/// <summary>The app's start while Windows does not take the tray icon, with the real tray library.</summary>
public sealed class TrayIconRefusedTests
{
    private sealed class FakeWindow : IMainWindowHost
    {
        public event Action<CancelEventArgs>? Closing { add { } remove { } }
        public bool IsVisible { get; private set; }
        public bool IsMinimised => false;
        public void Show() => IsVisible = true;
        public void Hide() => IsVisible = false;
        public void Restore() { }
        public void Activate() { }
        public void ShowAbout() { }
        public void OpenSettings() { }
        public void PutRight() { }
        public void ShowConnections() { }
    }

    private sealed class Clock : TimeProvider
    {
        internal TimeSpan Now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.Ticks;
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose() { }
    }

    private static AppShell<IMainWindowHost> ShellWith(FakeWindow window, PjTrayIcon icon) => new(PjShell.Parts(
        (_, _) => new Nothing(), () => window,
        actions =>
        {
            TrayParts real = TrayParts.Real();
            real.Icon.Dispose();
            return new TrayHost(new ProxyStatus(), real with { Icon = icon, Read = _ => Task.FromResult<SnowflakeReading?>(null), Probe = null }, actions);
        },
        _ => new Nothing(), () => { }, () => { }));

    [Theory]
    [InlineData(true)]
    [InlineData(false, "--tray")]
    public void ARefusedIconStopsNeitherTheWindowNorTheStart(bool window, params string[] args) => Sta.Run(() =>
    {
        List<string> log = [];
        Clock clock = new();
        ShellTrayIcon shared = new(MainWindow.AppName, (what, _) => log.Add(what)) { AddToTray = _ => throw new InvalidOperationException("TryCreate failed.") };
        (shared.Keeper.Clock, shared.Keeper.Taskbar, shared.Keeper.Answers) = (clock, () => 7, _ => true);
        using PjTrayIcon icon = new(shared);
        FakeWindow main = new();
        using AppShell<IMainWindowHost> shell = ShellWith(main, icon);
        Assert.True(shell.Start(args));
        Assert.Equal(window, main.IsVisible);
        Assert.False(icon.IsThere);
        Assert.Equal(["adding the icon by the clock"], log);
        shell.Say("Nothing can show this.");   // and nothing breaks
        clock.Now += TimeSpan.FromMinutes(1);
        icon.Show();
        Assert.True(main.IsVisible);            // after a minute without an icon, also when started at sign-in
    });
}
