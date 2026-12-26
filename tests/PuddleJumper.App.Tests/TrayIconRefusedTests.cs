// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using H.NotifyIcon;
using PuddleJumper.Core;
using Sgc.Shell;
using Xunit;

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

    private static AppShell<IMainWindowHost> ShellWith(FakeWindow window, ShellTrayIcon icon) => new(PjShell.Parts(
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
        using ShellTrayIcon icon = new() { AddToTray = _ => throw new InvalidOperationException("TryCreate failed."), InTray = _ => false, Log = log.Add };
        (icon.Keeper.Clock, icon.Keeper.Taskbar, icon.Keeper.Answers) = (clock, () => 7, _ => true);
        FakeWindow main = new();
        using AppShell<IMainWindowHost> shell = ShellWith(main, icon);
        Assert.True(shell.Start(args));
        Assert.Equal(window, main.IsVisible);
        Assert.False(icon.IsThere);
        Assert.Equal(["no tray icon yet: TryCreate failed."], log);
        shell.Say("Nothing can show this.");   // and nothing breaks
        clock.Now += TimeSpan.FromMinutes(1);
        icon.Show();
        Assert.True(main.IsVisible);            // after a minute without an icon, also when started at sign-in
    });

    /// <summary>Tests run on a desktop with no taskbar. In view there is the person's own, and no icon is put in that.</summary>
    private sealed class NoTaskbarFactAttribute : FactAttribute
    {
        public NoTaskbarFactAttribute() => Skip = WhyNot();
    }

    private sealed class NoTaskbarTheoryAttribute : TheoryAttribute
    {
        public NoTaskbarTheoryAttribute() => Skip = WhyNot();
    }

    private static string? WhyNot()
    {
        nint taskbar = 0;
        Sta.Run(() => taskbar = Native.FindWindowW(Taskbar.Name, null));   // on the desktop the tests run on
        return taskbar == 0 ? null : "this desktop has a taskbar";
    }

    [NoTaskbarFact]
    public void TheIconComesWithItsTooltipWhenWindowsMakesTheTaskbar() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { TipIsTheNameAlone = false, Log = _ => { } };
        icon.SetToolTip("Puddle Jumper - Checking…");
        icon.Show();
        Assert.False(icon.IsThere);
        Assert.Equal(string.Empty, icon.AppliedToolTip);
        using Taskbar bar = new();
        _ = Native.SendMessageW(icon.Taskbar.TrayIcon.MessageWindow.Handle, Native.RegisterWindowMessageW("TaskbarCreated"), 0, 0);
        Assert.True(icon.IsThere);
        Assert.Equal("Puddle Jumper - Checking…", icon.AppliedToolTip);
        Assert.True(bar.Asked > 0);
        bar.Dispose();                           // Explorer has gone, and says nothing
        Assert.False(icon.IsThere);
        icon.SetToolTip("Puddle Jumper - Sharing");
        icon.Notify(string.Empty, "Nobody sees this.");
        using Taskbar next = new();
        icon.Show();
        Assert.True(icon.IsThere);
        Assert.True(next.Asked > 0);
        Assert.Equal("Puddle Jumper - Sharing", icon.Taskbar.TrayIcon.ToolTip);
    });

    [NoTaskbarFact]
    public void ARefusedTooltipOrPictureIsSentAgain() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { TipIsTheNameAlone = false, Log = _ => { } };
        using Taskbar bar = new();
        icon.Show();
        Assert.True(icon.IsThere);
        foreach (Action change in new Action[] { () => icon.SetToolTip("Puddle Jumper - Sharing"), () => icon.SetIcon(System.Drawing.SystemIcons.Information) })
        {
            bar.Refuses = true;
            change();
            Assert.False(icon.IsThere);          // so it is tried again
            bar.Refuses = false;
            icon.Show();
            Assert.True(icon.IsThere);
            Assert.NotNull(icon.Taskbar.TrayToolTip);   // and pointing at it shows the card
        }
        Assert.Equal("Puddle Jumper - Sharing", icon.Taskbar.TrayIcon.ToolTip);
    });

    [NoTaskbarFact]
    public void TheIconIsAddedAsPuddleJumperAlsoWhenTheSameTaskbarAsksForIt() => Sta.Run(() =>
    {
        List<string> atTheAdd = [];
        using ShellTrayIcon icon = new() { TipIsTheNameAlone = false, Log = _ => { } };
        icon.AddToTray = i => { atTheAdd.Add(i.TrayIcon.ToolTip); i.ForceCreate(enablesEfficiencyMode: false); };
        icon.SetToolTip("Puddle Jumper - Sharing");
        using Taskbar bar = new();
        icon.Show();
        _ = Native.SendMessageW(icon.Taskbar.TrayIcon.MessageWindow.Handle, Native.RegisterWindowMessageW("TaskbarCreated"), 0, 0);
        Assert.Equal(["Puddle Jumper", "Puddle Jumper"], atTheAdd);   // Windows 10 asks when the scaling changes
        Assert.True(icon.IsThere);
        Assert.Equal("Puddle Jumper - Sharing", icon.Taskbar.TrayIcon.ToolTip);
    });

    [NoTaskbarFact]
    public void TheCardGoesWithATaskbarThatIsMadeAgain() => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { Log = _ => { } };
        using Taskbar bar = new();
        icon.Show();
        ToolTip card = Assert.IsType<ToolTip>(icon.Taskbar.TrayToolTip);
        card.IsOpen = true;
        _ = Native.SendMessageW(icon.Taskbar.TrayIcon.MessageWindow.Handle, Native.RegisterWindowMessageW("TaskbarCreated"), 0, 0);
        Assert.True(icon.IsThere);
        Assert.False(card.IsOpen);
    });

    private static void OpenMenu(ShellTrayIcon icon, bool byKey)
    {
        if (byKey) { icon.Taskbar.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayKeyboardContextMenuEvent)); }
        else { icon.Taskbar.ShowContextMenu(default); }
    }

    /// <summary>The menu's state at each add of the icon.</summary>
    private static List<bool> MenuIsUpAtEachAdd(ShellTrayIcon icon)
    {
        List<bool> menuIsUp = [];
        Action<TaskbarIcon> add = icon.AddToTray;
        icon.AddToTray = taskbar =>
        {
            menuIsUp.Add(taskbar.ContextMenu is { IsOpen: true });
            add(taskbar);
        };
        return menuIsUp;
    }

    /// <summary>It lies over the menu's last entries. On Windows 10 it goes with the icon, which is put back.</summary>
    [NoTaskbarTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void OurNoticeGoesWhenTheMenuOpens(bool byKey, bool windows11) => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { TipIsTheNameAlone = false, EmptyTakesNoticesOff = windows11, Log = _ => { } };
        List<bool> menuIsUp = MenuIsUpAtEachAdd(icon);
        using Taskbar bar = new();
        int clicks = 0;
        icon.Clicked += () => clicks++;
        icon.SetMenu([new TrayMenuItem("Open Puddle Jumper", TrayCommand.Open)], _ => { });
        icon.SetToolTip("Puddle Jumper - Sharing");
        icon.Show();
        icon.Notify(string.Empty, "Still here.");
        Assert.Equal(["Still here."], bar.Notices);
        try
        {
            OpenMenu(icon, byKey);
            OpenMenu(icon, byKey: true);   // the same press again, or the end of the right click
            Assert.True(icon.Menu!.IsOpen);
            Assert.Equal(windows11 ? ["Still here.", string.Empty] : ["Still here."], bar.Notices);
            Assert.Equal(windows11 ? [false] : [false, true], menuIsUp);
            Assert.Equal(menuIsUp.Count, bar.Adds);
            Assert.True(icon.IsThere);
            Assert.Equal("Puddle Jumper - Sharing", icon.Taskbar.TrayIcon.ToolTip);
            Assert.Equal(0, clicks);
        }
        finally { icon.Menu!.IsOpen = false; }
    });

    [NoTaskbarTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AMenuWithNoNoticeLeavesTheIconAlone(bool byKey, bool windows11) => Sta.Run(() =>
    {
        using ShellTrayIcon icon = new() { EmptyTakesNoticesOff = windows11, Log = _ => { } };
        using Taskbar bar = new();
        icon.SetMenu([new TrayMenuItem("Open Puddle Jumper", TrayCommand.Open)], _ => { });
        icon.Show();
        try
        {
            OpenMenu(icon, byKey);
            Assert.True(icon.Menu!.IsOpen);
            Assert.Equal(1, bar.Adds);
        }
        finally { icon.Menu!.IsOpen = false; }
    });

    [NoTaskbarTheory]
    [InlineData(false, false, "no tray icon yet: TryCreate failed.")]
    [InlineData(true, false, "no tray icon yet: TryCreate failed.")]
    [InlineData(false, true, "no notification: Show notification failed.", "no tray icon yet: TryCreate failed.")]
    [InlineData(true, true, "no notification: Show notification failed.", "no tray icon yet: TryCreate failed.")]
    public void TheMenuOpensAlsoWhenWindowsRefuses(bool byKey, bool windows11, params string[] said) => Sta.Run(() =>
    {
        List<string> log = [];
        using ShellTrayIcon icon = new() { EmptyTakesNoticesOff = windows11, Log = log.Add };
        using Taskbar bar = new();
        icon.SetMenu([new TrayMenuItem("Open Puddle Jumper", TrayCommand.Open)], _ => { });
        icon.Show();
        icon.Notify(string.Empty, "Still here.");
        bar.Refuses = true;
        try
        {
            OpenMenu(icon, byKey);
            Assert.True(icon.Menu!.IsOpen);
            Assert.Equal(said, log);
            bar.Refuses = false;
            icon.Show();
            Assert.True(icon.IsThere);
        }
        finally { icon.Menu!.IsOpen = false; }
    });

    /// <summary>A window that answers Shell_NotifyIcon as Windows' taskbar does.</summary>
    private sealed class Taskbar : IDisposable
    {
        internal const string Name = "Shell_TrayWnd";
        private const uint CopyData = 0x4A;
        private const int InfoFlag = 0x10;       // NIF_INFO
        private const int Add = 0;               // NIM_ADD
        private const int MessageAt = 4;         // where shell32 puts the message, uFlags and szInfo; no document says so
        private const int FlagsAt = 20;
        private const int InfoAt = 296;
        private readonly Native.WndProc _proc;
        private readonly nint _window;
        private bool _gone;

        internal Taskbar()
        {
            _proc = (window, message, w, l) =>
            {
                if (message != CopyData) { return Native.DefWindowProcW(window, message, w, l); }
                Asked++;
                nint sent = Marshal.ReadIntPtr(l, 2 * nint.Size);
                if (Marshal.ReadInt32(sent, MessageAt) == Add) { Adds++; }
                if ((Marshal.ReadInt32(sent, FlagsAt) & InfoFlag) != 0) { Notices.Add(Marshal.PtrToStringUni(sent + InfoAt) ?? string.Empty); }
                return Refuses ? 0 : 1;
            };
            Native.WndClass type = new() { Proc = Marshal.GetFunctionPointerForDelegate(_proc), Name = Name };
            Assert.NotEqual(0, Native.RegisterClassW(ref type));
            _window = Native.CreateWindowExW(0, Name, null, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            Assert.NotEqual(0, _window);
        }

        internal int Asked { get; private set; }

        /// <summary>The text of each notification asked for; an empty one takes the last away.</summary>
        internal List<string> Notices { get; } = [];

        internal int Adds { get; private set; }

        internal bool Refuses { get; set; }

        public void Dispose()
        {
            if (_gone) { return; }
            _gone = true;
            _ = Native.DestroyWindow(_window);
            _ = Native.UnregisterClassW(Name, 0);
        }
    }

    private static class Native
    {
        internal delegate nint WndProc(nint window, uint message, nint w, nint l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct WndClass
        {
            internal uint Style;
            internal nint Proc;
            internal int ClassExtra, WindowExtra;
            internal nint Instance, Icon, Cursor, Background;
            internal string? Menu;
            internal string Name;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern ushort RegisterClassW(ref WndClass type);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern bool UnregisterClassW(string name, nint instance);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern nint CreateWindowExW(uint more, string type, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);

        [DllImport("user32.dll")]
        internal static extern bool DestroyWindow(nint window);

        [DllImport("user32.dll")]
        internal static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern nint FindWindowW(string type, string? title);

        [DllImport("user32.dll")]
        internal static extern nint SendMessageW(nint window, uint message, nint w, nint l);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint RegisterWindowMessageW(string name);
    }
}
