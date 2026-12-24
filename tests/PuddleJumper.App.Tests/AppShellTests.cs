// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using PuddleJumper.App;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// How Puddle Jumper starts and ends, through the family's shell and its own parts (<see cref="PjShell"/>), with no real window, tray or lock: one copy at a time, the window not shown when
/// started at sign-in, closing to the tray (and saying so once), Close in the tray menu, and Windows logging off.
/// </summary>
public sealed class AppShellTests
{
    private sealed class FakeWindow : IMainWindowHost
    {
        public readonly List<string> Calls = [];
        public bool IsVisible { get; private set; }
        public bool IsMinimised { get; set; }

        public event Action<CancelEventArgs>? Closing;

        public void Show() { IsVisible = true; Calls.Add("show"); }

        public void Hide() { IsVisible = false; Calls.Add("hide"); }

        public void Restore() { IsMinimised = false; Calls.Add("restore"); }

        public void Activate() => Calls.Add("activate");

        public void ShowAbout() => Calls.Add("about");

        public void ShowConnections() => Calls.Add("connections");

        public void OpenSettings() => Calls.Add("settings");

        public void PutRight() => Calls.Add("put right");

        public bool Close()
        {
            CancelEventArgs e = new();
            Closing?.Invoke(e);
            return !e.Cancel;
        }

        public int ClosingHandlers => Closing?.GetInvocationList().Length ?? 0;
    }

    private sealed class FakeTray : ITrayHost
    {
        public readonly List<string> Said = [];
        public int Refreshed;
        public bool Disposed;

        public event Action? Missing { add { } remove { } }

        public bool IsThere => true;

        public void Say(string text) => Said.Add(text);

        public void RefreshLook() => Refreshed++;

        public void Dispose() => Disposed = true;
    }

    private sealed class Handle : IDisposable
    {
        public bool Disposed;

        public void Dispose() => Disposed = true;
    }

    private sealed class Rig : IDisposable
    {
        public readonly FakeWindow Window = new();
        public readonly FakeTray Tray = new();
        public readonly Handle Single = new();
        public readonly Handle Watch = new();
        public bool AnotherCopyRuns;
        public Action? ShowRequested;
        public Action? CloseRequested;
        public Action? OnAcquire;
        public Action? Changed;
        public TrayActions? Actions;
        public int ShutdownCalls;
        public int StartupRefreshes;
        public Exception? StartupThrows;
        public int WindowsMade;
        public int TraysMade;
        public AppShell<IMainWindowHost> Shell;

        public void Dispose() => Shell.Dispose();

        public Rig()
        {
            Shell = new AppShell<IMainWindowHost>(PjShell.Parts(
                (show, close) => { ShowRequested = show; CloseRequested = close; OnAcquire?.Invoke(); return AnotherCopyRuns ? null : Single; },
                () => { WindowsMade++; return Window; },
                actions => { TraysMade++; Actions = actions; return Tray; },
                changed => { Changed = changed; return Watch; },
                () => { StartupRefreshes++; if (StartupThrows is not null) { throw StartupThrows; } },
                () => ShutdownCalls++));
        }
    }

    [Fact]
    public void NoArgumentsShowsTheWindowAndTrayIcon()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        Assert.Equal(["show"], rig.Window.Calls);
        Assert.Equal((1, 1), (rig.WindowsMade, rig.TraysMade));
        Assert.Equal(1, rig.StartupRefreshes);   // the sign-in choice, if on, is pointed at this program
    }

    [Theory]
    [InlineData("--tray")]
    [InlineData("--TRAY")]
    public void TheTrayArgumentStartsWithOnlyTheIcon(string argument)
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([argument]));
        Assert.Empty(rig.Window.Calls);   // no window
        Assert.False(rig.Window.IsVisible);
        Assert.Equal(1, rig.TraysMade);   // but the icon is there
    }

    [Fact]
    public void OtherArgumentsDoNotHideTheWindow()
    {
        Assert.False(AppShell.StartsInTray(["--other", "tray", "-tray"]));
        Assert.True(AppShell.StartsInTray(["--other", "--tray"]));
        Assert.False(AppShell.StartsInTray([]));
        Assert.Equal("--tray", Sgc.Core.StartWithWindows.TrayArgument);   // the argument the sign-in command carries
        Assert.EndsWith(" --tray", Sgc.Core.StartWithWindows.CommandFor(@"C:\x\PuddleJumper.exe"), StringComparison.Ordinal);
    }

    [Fact]
    public void HandOverFreesTheLockFirstThenEndsThisCopy()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        bool lockHeldWhenOtherStarted = true;
        Assert.True(rig.Shell.HandOver(() => { lockHeldWhenOtherStarted = !rig.Single.Disposed; return true; }));
        Assert.False(lockHeldWhenOtherStarted);   // the other copy would otherwise find the lock held, ask this one to show itself and end
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.True(rig.Shell.IsExiting);
    }

    [Fact]
    public void FailedHandOverRetakesTheLockAndCarriesOn()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        int acquires = 0;
        rig.OnAcquire = () => acquires++;
        Assert.False(rig.Shell.HandOver(() => false));
        Assert.Equal(1, acquires);
        Assert.Equal(0, rig.ShutdownCalls);
        Assert.False(rig.Shell.IsExiting);
    }

    [Fact]
    public void FailedHandOverEndsIfAThirdCopyHasTheLock()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        rig.OnAcquire = () => rig.AnotherCopyRuns = true;   // a third copy took the lock while this one had let go of it
        Assert.True(rig.Shell.HandOver(() => false));
        Assert.Equal(1, rig.ShutdownCalls);   // the third copy was asked to show itself; this one never runs without the lock
        Assert.True(rig.Shell.IsExiting);
    }

    [Fact]
    public void ASecondCopyMakesNothingAndTheAppEnds()
    {
        using Rig rig = new() { AnotherCopyRuns = true };
        Assert.False(rig.Shell.Start([]));
        Assert.Equal((0, 0), (rig.WindowsMade, rig.TraysMade));   // its tray icon is the one
        Assert.Equal(0, rig.StartupRefreshes);
        Assert.Null(rig.Actions);
        rig.Shell.Dispose();   // nothing to let go of
    }

    [Fact]
    public void ShowRequestShowsWindowInFrontRestoringIfMinimised()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start(["--tray"]));
        rig.Window.IsMinimised = true;
        rig.ShowRequested!();
        Assert.Equal(["show", "restore", "activate"], rig.Window.Calls);
        rig.Window.Calls.Clear();
        rig.ShowRequested!();   // not minimised: shown and in front, no restore
        Assert.Equal(["show", "activate"], rig.Window.Calls);
    }

    [Fact]
    public void ARequestBeforeTheWindowExistsDoesNothing()
    {
        using Rig rig = new() { AnotherCopyRuns = true };
        _ = rig.Shell.Start([]);
        rig.ShowRequested!();   // a copy that never got the lock: no window to show
        Assert.Empty(rig.Window.Calls);
    }

    [Fact]
    public void ClosingHidesToTheTrayWithANoteShownOnce()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.False(rig.Window.Close());            // not closed: cancelled
        Assert.False(rig.Window.IsVisible);          // hidden
        Assert.Equal([PjShell.ClosedToTrayNote], rig.Tray.Said);
        Assert.Equal("Still here, by the clock or under its arrow: right-click it or press Shift+F10 to close.", PjShell.ClosedToTrayNote);   // as the design gives it (11.7), and it says how to close
        Assert.Contains("right-click it or press Shift+F10 to close", PjShell.ClosedToTrayNote, StringComparison.Ordinal);   // a beginner is told once how to quit, and never again
        Assert.Contains("by the clock or under its arrow", PjShell.ClosedToTrayNote, StringComparison.Ordinal);   // and where the icon is: Windows 11 starts a new one hidden under the arrow
        Assert.DoesNotContain("haring", PjShell.ClosedToTrayNote, StringComparison.Ordinal);   // sharing may be stopped: the note says nothing of it
        Assert.Single(PjShell.ClosedToTrayNote.Split(". "));   // one sentence (DESIGN_SYSTEM section 8), with no symbol for a word and no contraction
        Assert.DoesNotContain("^", PjShell.ClosedToTrayNote, StringComparison.Ordinal);
        Assert.DoesNotContain("'", PjShell.ClosedToTrayNote, StringComparison.Ordinal);
        Assert.DoesNotContain("tray", PjShell.ClosedToTrayNote, StringComparison.OrdinalIgnoreCase);   // a word a beginner may not know
        Assert.DoesNotContain("proxy", PjShell.ClosedToTrayNote, StringComparison.OrdinalIgnoreCase);
        rig.ShowRequested!();
        Assert.False(rig.Window.Close());
        Assert.Single(rig.Tray.Said);                // said once
        Assert.Equal(0, rig.ShutdownCalls);          // the app still runs
    }

    [Fact]
    public void TrayCloseEndsTheAppAndTheWindowReallyCloses()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.False(rig.Shell.IsExiting);
        rig.Actions!.Exit();
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.True(rig.Shell.IsExiting);
        Assert.True(rig.Window.Close());             // WPF closing the window as the app ends: not held back
        Assert.Empty(rig.Tray.Said);
        Assert.DoesNotContain("hide", rig.Window.Calls);
    }

    /// <summary>The setup asks the copy that holds the lock to close before it replaces or removes the program: it ends as Close in the tray menu does.</summary>
    [Fact]
    public void TheSetupAskingItToCloseEndsTheAppAsTrayCloseDoes()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        rig.CloseRequested!();
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.True(rig.Shell.IsExiting);
        Assert.True(rig.Window.Close());             // not held back or hidden to the tray
        Assert.DoesNotContain("hide", rig.Window.Calls);
        Assert.Empty(rig.Tray.Said);
        Assert.Equal("SGCLabs.PuddleJumper", PjShell.OneCopyName);   // the lock's name since 0.8.0: an earlier copy still finds it
    }

    [Fact]
    public void WindowsLoggingOffNeverHasItsWayHeldUp()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        rig.Shell.OnSessionEnding();
        Assert.True(rig.Shell.IsExiting);
        Assert.True(rig.Window.Close());             // not cancelled, not hidden: the session ends
        Assert.Empty(rig.Tray.Said);
        Assert.Equal(0, rig.ShutdownCalls);          // Windows ends the app itself
    }

    [Fact]
    public void TheTrayMenuReachesTheWindow()
    {
        using Rig rig = new();
        _ = rig.Shell.Start(["--tray"]);   // hidden to begin with
        rig.Actions!.Open();
        Assert.Equal(["show", "activate"], rig.Window.Calls);
        rig.Window.Calls.Clear();
        rig.Actions.About();
        Assert.Equal(["show", "activate", "about"], rig.Window.Calls);   // the window first, then the About window over it
        rig.Window.Calls.Clear();
        rig.Actions.Settings();
        Assert.Equal(["show", "activate", "settings"], rig.Window.Calls);
        rig.Window.Calls.Clear();
        rig.Actions.Connections!();
        Assert.Equal(["show", "activate", "connections"], rig.Window.Calls);
        rig.Window.Calls.Clear();
        rig.Actions.PutRight!();
        Assert.Equal(["show", "activate", "put right"], rig.Window.Calls);   // the window first: Windows' question and the progress window belong over it
        Assert.True(rig.Actions.WindowOpen());
        rig.Window.Hide();
        Assert.False(rig.Actions.WindowOpen());   // closed to the tray: the tray asks the proxy
    }

    [Fact]
    public void TrayAsksWhenWindowIsHiddenOrMinimisedNotWhenShown()
    {
        // #32, item 9: a minimised window is still "visible" to WPF, stops its own timer, and used to stop the tray asking too: the
        // dot and tooltip went stale for as long as it was minimised.
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.True(rig.Actions!.WindowOpen());          // on screen: the window asks, the tray need not
        rig.Window.IsMinimised = true;
        Assert.True(rig.Window.IsVisible);               // WPF still calls it visible
        Assert.False(rig.Actions.WindowOpen());          // so the tray asks
        rig.Window.IsMinimised = false;
        Assert.True(rig.Actions.WindowOpen());           // restored: the window asks again
        rig.Window.Hide();
        Assert.False(rig.Actions.WindowOpen());          // hidden to the tray: the tray asks
        rig.Window.IsMinimised = true;
        Assert.False(rig.Actions.WindowOpen());
    }

    [Fact]
    public void AFailedSignInRefreshDoesNotStopTheApp()
    {
        foreach (Exception e in new Exception[] { new UnauthorizedAccessException(), new System.Security.SecurityException(), new IOException() })
        {
            using Rig rig = new() { StartupThrows = e };
            Assert.True(rig.Shell.Start([]));
            Assert.Equal(["show"], rig.Window.Calls);
            Assert.Equal(1, rig.TraysMade);
        }
    }

    [Fact]
    public void ChangesToTheThemeOrContrastReachTheTray()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.Equal(0, rig.Tray.Refreshed);
        rig.Changed!();
        rig.Changed!();
        Assert.Equal(2, rig.Tray.Refreshed);
    }

    [Fact]
    public void DisposeReleasesEverythingAndIgnoresLateCalls()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.Equal(1, rig.Window.ClosingHandlers);
        rig.Shell.Dispose();
        Assert.True(rig.Tray.Disposed);
        Assert.True(rig.Watch.Disposed);
        Assert.True(rig.Single.Disposed);
        Assert.Equal(0, rig.Window.ClosingHandlers);   // the window no longer calls the shell
        rig.Shell.Dispose();                           // twice is harmless
        rig.Changed!();                                // a late change after the end reaches nothing
        Assert.Equal(0, rig.Tray.Refreshed);
        rig.ShowRequested!();                          // nor does a late request from a second copy
        Assert.DoesNotContain("activate", rig.Window.Calls);
    }
}
