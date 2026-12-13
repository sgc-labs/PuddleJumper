// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.TestSupport;
using PjSettings = PuddleJumper.App.SettingsWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The progress window a run of the helper leaves on screen, saying how it ended, is answered before anything else: the window it was started from stays, its buttons stay
/// off and the keyboard stays out of it until the progress window is closed, and only then does Settings close after a save or the main window give its button back.
/// </summary>
public sealed class ProgressHoldTests
{
    private static readonly ElevatedOutcome Done = new(new ElevatedResult(true, null, Undone: false), Declined: false);
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    private static void PressTitleBarX(Window w) => _ = SendMessage(new WindowInteropHelper(w).Handle, 0x0112, new IntPtr(0xF060), IntPtr.Zero);   // WM_SYSCOMMAND, SC_CLOSE: what the X and Alt+F4 send

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>The run the real app does, through the real progress window, with a helper that finishes at once.</summary>
    private static Task<ElevatedOutcome> RunWithProgress(Window owner, CancellationToken cancel) => ElevatedFlow.RunAsync(owner, (_, _) => Task.FromResult(Done), cancel, "Puddle Jumper");

    private static void OutOfSight(Window w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -30000;
        w.Top = -30000;
        w.ShowActivated = false;
    }

    private static ProgressWindow OpenProgress(Window owner)
    {
        ProgressWindow? open = null;
        Assert.True(Sta.Until(() => (open = owner.OwnedWindows.OfType<ProgressWindow>().LastOrDefault(p => p.IsVisible)) is not null, TimeSpan.FromSeconds(5)));
        return open!;
    }

    [Fact]
    public void SettingsStaysUnderTheProgressWindowAndClosesAfterASaveOnlyOnceItIsClosed() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjSettings w = new(Now, 0) { Confirm = _ => true };
        w.RunSave = _ => RunWithProgress(w, CancellationToken.None);
        OutOfSight(w);
        w.Show();
        try
        {
            w.APeople.Text = "25";
            Click(w.ASave);
            ProgressWindow progress = OpenProgress(w);
            Assert.True(Sta.Until(() => !w.IsBusy, TimeSpan.FromSeconds(5)));   // the run is over; its window still says so
            Assert.True(ModalOwner.IsHeld(w));
            Assert.False(w.ASave.IsEnabled);                                     // nothing can be pressed again under it
            Assert.False(w.ASave.IsKeyboardFocused);
            PressTitleBarX(w);
            Assert.False(Sta.Until(() => !w.IsVisible, TimeSpan.FromMilliseconds(300)));   // the X does not close it mid-answer
            Assert.True(w.IsVisible);                                            // nor did the save's own close
            progress.Close();
            Assert.True(Sta.Until(() => !w.IsVisible, TimeSpan.FromSeconds(5)));   // and now it does, as after any save that went through
        }
        finally
        {
            foreach (Window owned in w.OwnedWindows.Cast<Window>().ToList()) { owned.Close(); }
            if (w.IsVisible) { w.Close(); }
        }
    });

    [Fact]
    public void TheMainWindowStaysAndKeepsItsButtonOffUntilTheProgressWindowIsClosed() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        PjWindow w = new()
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(new SnowflakeReading { State = ProxyState.Off }),
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
        };
        w.RunSwitchOn = c => { runs++; return RunWithProgress(w, c); };
        OutOfSight(w);
        w.Show();
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Off }, DateTimeOffset.Now);
            Click(w.AAction);
            ProgressWindow progress = OpenProgress(w);
            Assert.True(Sta.Until(() => !w.IsActing, TimeSpan.FromSeconds(5)));
            Assert.True(ModalOwner.IsHeld(w));
            Assert.False(w.AAction.IsEnabled);                                   // Enter cannot start a second run (and a second permission question)
            Assert.False(w.AAction.IsKeyboardFocused);
            PressTitleBarX(w);
            Assert.False(Sta.Until(() => !w.IsVisible, TimeSpan.FromMilliseconds(300)));   // the window stays with its progress window
            progress.Close();
            Assert.True(Sta.Until(() => !ModalOwner.IsHeld(w), TimeSpan.FromSeconds(5)));
            Assert.True(w.AAction.IsEnabled || !w.AAction.IsVisible);           // given back
            Assert.Equal(1, runs);
        }
        finally
        {
            foreach (Window owned in w.OwnedWindows.Cast<Window>().ToList()) { owned.Close(); }
            if (w.IsVisible) { w.Close(); }
        }
    });

    [Fact]
    public void TheTraysSwitchOnSettingsAndAboutStartNothingUnderTheProgressWindowAndBringItForward() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0, settings = 0, about = 0;
        PjWindow w = new()
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(new SnowflakeReading { State = ProxyState.Off }),
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            ReadSettings = () => Now,
            ReadSpeedMbit = () => 0,
        };
        w.RunSwitchOn = c => { runs++; return RunWithProgress(w, c); };
        w.ShowSettings = (_, _) => { settings++; return false; };
        w.ShowAbout = () => about++;
        OutOfSight(w);
        w.Show();
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Off }, DateTimeOffset.Now);   // sharing is off, so the tray offers Switch sharing on, and Settings
            Click(w.AAction);
            ProgressWindow progress = OpenProgress(w);
            Assert.True(Sta.Until(() => !w.IsActing, TimeSpan.FromSeconds(5)));   // the run is over; its window still says how it ended
            progress.WindowState = WindowState.Minimized;

            MainWindowHost tray = new(w);   // what the tray's entries reach, through the shell
            tray.SwitchOn();
            tray.OpenSettings();
            tray.ShowAbout();
            Assert.False(Sta.Until(() => runs > 1 || settings > 0 || about > 0, TimeSpan.FromMilliseconds(500)));   // no second run, no Settings or About over it
            Assert.Equal(WindowState.Normal, progress.WindowState);                // brought forward instead
            Assert.True(progress.IsVisible);
            Assert.True(ModalOwner.IsHeld(w));

            progress.Close();
            Assert.True(Sta.Until(() => !ModalOwner.IsHeld(w), TimeSpan.FromSeconds(5)));
            tray.ShowAbout();   // once it is closed, the tray's entries work as before
            tray.OpenSettings();
            Assert.True(Sta.Until(() => about == 1 && settings == 1, TimeSpan.FromSeconds(5)));
            Assert.Equal(1, runs);
        }
        finally
        {
            foreach (Window owned in w.OwnedWindows.Cast<Window>().ToList()) { owned.Close(); }
            if (w.IsVisible) { w.Close(); }
        }
    });
}
