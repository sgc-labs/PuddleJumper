// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Generic;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// "Pause on a metered connection" in Settings (issue #23). Same probe and same way of making the window as the rest of SettingsWindowTests.
public sealed partial class SettingsWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PauseOnAMeteredConnectionShowsWhatIsSavedAndSendsOnlyAChange(bool saved) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { PauseOnMetered = saved });
        Looks.ShowOutOfSight(w);
        Assert.True(w.AMetered.IsVisible);
        Assert.Equal(saved, w.AMetered.IsChecked);
        w.AMetered.IsChecked = !saved;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        KeyValuePair<string, JsonElement> sent = Assert.Single(p.Saved.Single());
        Assert.Equal("pauseOnMetered", sent.Key);
        Assert.Equal(!saved, sent.Value.GetBoolean());
    });

    [Fact]
    public void PauseOnAMeteredConnectionIsThereOnAPcWithNoBattery() => Sta.Run(() =>
    {
        using IDisposable none = BatteryPresence.Force(false);
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        Assert.False(w.APause.IsVisible);
        Assert.True(w.AMetered.IsVisible);
        w.Close();
    });

    [Theory]
    [InlineData(ConnectionCost.NotReported, false)]
    [InlineData(ConnectionCost.Unmetered, false)]
    [InlineData(ConnectionCost.Metered, false)]
    [InlineData(ConnectionCost.Unknown, true)]
    public void ThatWindowsCannotSayIsShownOnlyWhenItCannot(ConnectionCost cost, bool shown) => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), Now with { PauseOnMetered = true });
        w.ShowCost(cost);
        Looks.ShowOutOfSight(w);
        Assert.Equal(shown, w.AMeteredUnknown.IsVisible);
        Assert.Equal(shown ? SettingsWindow.MeteredUnknownText : string.Empty, w.AMeteredUnknown.Text);
        Assert.StartsWith(SettingsWindow.MeteredHelp, HelpOf(w.AMetered), StringComparison.Ordinal);
        Assert.Equal(shown, HelpOf(w.AMetered).Contains(SettingsWindow.MeteredUnknownText, StringComparison.Ordinal));   // and to a reader, on the switch itself
        w.Close();
    });
}
