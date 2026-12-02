// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Windows;
using Midway.Core;
using PuddleJumper.App;

namespace Midway.App.Tests;

/// <summary>Puddle Jumper's settings window (issue #171): plain choices, only what changed is sent, a warning where people would be dropped, and removing the proxy.</summary>
public sealed class SettingsWindowTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static ElevatedOutcome Outcome(bool done) => new(new ElevatedResult(done, done ? null : "no", Undone: !done), Declined: false);

    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private sealed class Probe
    {
        public List<IReadOnlyDictionary<string, JsonElement>> Saved { get; } = [];

        public int Removed { get; set; }

        public List<string> Asked { get; } = [];

        public bool Yes { get; set; } = true;

        public bool Closed { get; set; }

        public bool SaveDone { get; set; } = true;
    }

    private static SettingsWindow Make(Probe p, SnowflakeSettings? settings = null)
    {
        SettingsWindow w = new(settings ?? Now)
        {
            RunSave = c => { p.Saved.Add(c); return Task.FromResult(Outcome(p.SaveDone)); },
            RunRemove = () => { p.Removed++; return Task.FromResult(Outcome(true)); },
            Confirm = (sentence, _) => { p.Asked.Add(sentence); return p.Yes; },
        };
        w.Closed += (_, _) => p.Closed = true;
        return w;
    }

    [Fact]
    public void ItShowsTheSettingsInUseAndTheNumberBoxesFollowTheirSwitches() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal((true, "10", false, "1", true), (w.ALimitPeople.IsChecked, w.APeople.Text, w.ALimitMonth.IsChecked, w.ADay.Text, w.APause.IsChecked));
        Assert.True(w.APeople.IsEnabled);
        Assert.False(w.AGB.IsEnabled);
        w.ALimitMonth.IsChecked = true;
        Click(w.ALimitMonth);
        Assert.True(w.AGB.IsEnabled);
        w.Close();
    });

    [Fact]
    public void SavingWithNothingChangedJustClosesAndAsksForNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Saved);
    });

    [Fact]
    public void SavingSendsOnlyWhatChangedAndClosesWhenItWorked() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(["pauseOnBattery"], p.Saved.Single().Keys);
        Assert.Empty(p.Asked);   // no warning for a change that drops nobody
    });

    [Fact]
    public void ChangingHowManyPeopleWarnsFirstAndANoSavesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        w.APeople.Text = "25";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Contains("disconnects anyone using it now", p.Asked[0], StringComparison.Ordinal);
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void AnEditedSpeedIsSavedWithoutAWarning() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.ALimitSpeed.IsChecked = true;
        w.ASpeed.Text = "6";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(6, p.Saved.Single()["rateMbit"].GetInt32());
        Assert.Empty(p.Asked);
    });

    [Fact]
    public void ChangingHowManyPeopleAfterAYesIsSaved() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.APeople.Text = "25";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(25, p.Saved.Single()["capacity"].GetInt32());
    });

    [Theory]
    [InlineData("0")]
    [InlineData("201")]
    [InlineData("many")]
    [InlineData("")]
    [InlineData("-3")]
    public void APeopleNumberThatIsNotOneIsSaidAndNothingIsSaved(string text) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.APeople.Text = text;
        Click(w.ASave);
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Contains("1 and 200", w.AProblem.Text, StringComparison.Ordinal);
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void ANumberBehindASwitchThatIsOffIsNotAProblem() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { Capacity = 0 });
        w.APeople.Text = "nonsense";
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(["pauseOnBattery"], p.Saved.Single().Keys);
    });

    [Fact]
    public void ASaveThatFailedLeavesTheWindowOpenAndTheButtonsBack() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false };
        SettingsWindow w = Make(p);
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Saved.Count == 1 && w.ASave.IsEnabled));
        Assert.False(p.Closed);
        Assert.True(w.ARemove.IsEnabled);
        w.Close();
    });

    [Fact]
    public void RemovingAsksFirstAndANoRemovesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal(0, p.Removed);
        Assert.False(w.Removed);
        w.Close();
    });

    [Fact]
    public void RemovingAfterAYesRemovesAndSaysSoAndCloses() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(1, p.Removed);
        Assert.True(w.Removed);
    });
}
