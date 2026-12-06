// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using PuddleJumper.Core;
using Sgc.TestSupport;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>The countries line in Puddle Jumper's main window (issue #30): there only while the proxy counts by country and has something to say.</summary>
public sealed class MainWindowCountriesTests
{
    private static SnowflakeReading Reading(params CountryCount[] countries) => new()
    {
        State = ProxyState.Running,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        Countries = countries,
    };

    private static readonly CountryCount[] Some = [new("IR", 40), new("RU", 25), new("CN", 9), new("??", 2)];

    [Fact]
    public void WhileCountsAreOffNothingAboutCountriesIsShownEvenIfThePageHasThem() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Reading(Some), DateTimeOffset.Now);
        Assert.Equal(Visibility.Collapsed, w.ACountries.Visibility);
        Assert.Equal(string.Empty, w.ACountries.Text);
        w.Close();
    });

    [Fact]
    public void WhileCountsAreOnTheSentenceIsShownAndItMatchesTheCounts() => Sta.Run(() =>
    {
        PjMain w = new() { CountsOn = true };
        w.Apply(Reading(Some), DateTimeOffset.Now);
        Assert.Equal(Visibility.Visible, w.ACountries.Visibility);
        Assert.Equal("Since Puddle Jumper last started up, connections have come from 3 countries: Iran, Russia and China. Some came from places that are not known.", w.ACountries.Text);
        w.Close();
    });

    [Fact]
    public void WhileCountsAreOnWithNothingYetOrNoAnswerTheLineIsGone() => Sta.Run(() =>
    {
        PjMain w = new() { CountsOn = true };
        w.Apply(Reading(), DateTimeOffset.Now);
        Assert.Equal(Visibility.Collapsed, w.ACountries.Visibility);
        w.Apply(Reading(Some), DateTimeOffset.Now);
        Assert.Equal(Visibility.Visible, w.ACountries.Visibility);
        w.Apply(null, DateTimeOffset.Now);   // the proxy did not answer: nothing stale stays on screen
        Assert.Equal(Visibility.Collapsed, w.ACountries.Visibility);
        Assert.Equal(string.Empty, w.ACountries.Text);
        w.Close();
    });
}
