// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// Windows Home keeps a speed limit but never applies it (issue #93): there the switch is off and cannot be used, the window says in words that it is not available on
// Windows Home (not only by greying it out), and Save never asks for a limit. Same probe and same way of making the window as the rest of SettingsWindowTests.
public sealed partial class SettingsWindowTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(8)]   // a limit made before, which Home keeps and does nothing with
    public void OnWindowsHomeTheSpeedLimitIsOffCannotBeUsedAndSaysItIsNotAvailable(int held) => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), null, speed: held, home: true);
        Assert.False(w.ALimitSpeed.IsChecked == true);
        Assert.False(w.ALimitSpeed.IsEnabled);
        Assert.False(w.ASpeed.IsEnabled);
        Assert.Equal(SettingsWindow.SpeedHomeText, w.ASpeedUnknown.Text);
        Assert.Equal(Visibility.Visible, w.ASpeedUnknown.Visibility);   // said on show, not only behind the "i"
        Assert.StartsWith("Not available on Windows Home", SettingsWindow.SpeedHomeText, StringComparison.Ordinal);
        Assert.Contains(SettingsWindow.SpeedHomeText, HelpOf(w.ALimitSpeed), StringComparison.Ordinal);   // and to a screen reader that reaches the switch
        Assert.EndsWith(SettingsWindow.SpeedHomeText, HelpOf(w.ASpeedInfo), StringComparison.Ordinal);   // Tab skips the greyed switch and lands on its "i"
        Assert.Equal(Visibility.Collapsed, w.ASpeedGuide.Visibility);
        Assert.False(w.HasUnsavedChanges);   // the switch shown off is not a change from the limit Home keeps
        w.Close();
    });

    [Fact]
    public void ElsewhereTheSpeedLimitSaysNothingAboutWindowsHome() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), null, speed: 8);
        Assert.True(w.ALimitSpeed.IsChecked == true);
        Assert.True(w.ALimitSpeed.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.ASpeedUnknown.Visibility);
        Assert.DoesNotContain("Windows Home", HelpOf(w.ALimitSpeed), StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void OnWindowsHomeSaveNeverAsksForASpeedLimit() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, null, speed: 8, home: true);
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.False(p.Saved.Single().ContainsKey("rateMbit"));   // neither a new limit nor taking away the one Home keeps
    });
}
