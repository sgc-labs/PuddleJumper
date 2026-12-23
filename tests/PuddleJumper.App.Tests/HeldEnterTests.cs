// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.TestSupport;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Enter held down presses one button once, in every window of the app: the repeats of the key are passed over (<c>BrandWindow.Prepare</c>).</summary>
public sealed class HeldEnterTests
{
    /// <summary>Sends one key-down as the keyboard does: the tunnelling half, then the bubbling half if nothing took it. True when it was taken.</summary>
    private static bool Down(UIElement on, Key key, bool repeat)
    {
        KeyEventArgs Args(RoutedEvent half)
        {
            KeyEventArgs e = new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on)!, Environment.TickCount, key) { RoutedEvent = half };
            MethodInfo? setRepeat = typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic);   // no public setter: set the way the keyboard device sets it
            Assert.NotNull(setRepeat);
            _ = setRepeat.Invoke(e, [repeat]);
            Assert.Equal(repeat, e.IsRepeat);
            return e;
        }
        KeyEventArgs preview = Args(Keyboard.PreviewKeyDownEvent);
        on.RaiseEvent(preview);
        if (preview.Handled) { return true; }
        KeyEventArgs down = Args(Keyboard.KeyDownEvent);
        on.RaiseEvent(down);
        return down.Handled;
    }

    [Fact]
    public void HeldOnAboutItOpensAboutOnce() => Sta.Run(() =>
    {
        PjWindow w = new(new ProxyStatus());
        int opened = 0;
        w.ShowAbout = () => opened++;
        Looks.ShowOutOfSight(w);
        Assert.True(w.AAbout.Focus());
        Assert.True(Down(w.AAbout, Key.Enter, repeat: false));
        Assert.Equal(1, opened);
        for (int i = 0; i < 3; i++) { Assert.True(Down(w.AAbout, Key.Enter, repeat: true)); }
        Assert.Equal(1, opened);
        Assert.True(Down(w.AAbout, Key.Enter, repeat: false));   // let go and pressed again
        Assert.Equal(2, opened);
        w.Close();
    });

    [Theory]
    [InlineData("main")]
    [InlineData("about")]
    [InlineData("settings")]
    public void EveryWindowPassesOverTheRepeatsOfEnterAndNotOfAKeyThatPressesNothing(string name) => Sta.Run(() =>
    {
        Window w = name switch
        {
            "main" => new PjWindow(new ProxyStatus()),
            "about" => new PjAbout(_ => null, Path.GetTempPath()),
            _ => new SettingsWindow(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0),
        };
        Looks.ShowOutOfSight(w);
        Assert.True(Down(w, Key.Enter, repeat: true));   // also one that was pressed in the window before this one
        Assert.False(Down(w, Key.F7, repeat: true));
        Assert.False(Down(w, Key.Enter, repeat: false));
        w.Close();
    });
}
