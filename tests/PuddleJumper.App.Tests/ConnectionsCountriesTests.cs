// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using PuddleJumper.Core;
using Sgc.TestSupport;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>The countries line in Puddle Jumper's main window: there only while the proxy counts by country and has something to say.</summary>
public sealed class ConnectionsCountriesTests
{
    private static SnowflakeReading Reading(params CountryCount[] countries) => new()
    {
        State = ProxyState.Running,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        Countries = countries,
    };

    private static readonly CountryCount[] Some = ConnectionsScenes.Countries;

    [Fact]
    public void CountsOffHideTheCountriesLine() => Sta.Run(() =>
    {
        PjConnections w = new();
        _ = ConnectionsScenes.Show(w, Reading(Some), countsOn: false);
        Assert.Equal(Visibility.Collapsed, w.ACountries.Visibility);
        Assert.Equal(string.Empty, w.ACountries.Text);
        w.Close();
    });

    [Fact]
    public void CountsOnShowASentenceMatchingTheCounts() => Sta.Run(() =>
    {
        PjConnections w = new();
        _ = ConnectionsScenes.Show(w, Reading(Some));
        Assert.Equal(Visibility.Visible, w.ACountries.Visibility);
        Assert.Equal("Since sharing last started, connections have come from 3 countries: Iran, Russia and China. Some came from places that are not known.", w.ACountries.Text);
        w.Close();
    });

    [Fact]
    public void NoCountriesOrNoAnswerHidesTheLine() => Sta.Run(() =>
    {
        PjConnections w = new();
        _ = ConnectionsScenes.Show(w, Reading());
        Assert.Equal(Visibility.Collapsed, w.ACountries.Visibility);
        _ = ConnectionsScenes.Show(w, Reading(Some));
        Assert.Equal(Visibility.Visible, w.ACountries.Visibility);
        _ = ConnectionsScenes.Show(w, null);   // the proxy did not answer: nothing stale stays on screen
        Assert.Equal(Visibility.Collapsed, w.ACountries.Visibility);
        Assert.Equal(string.Empty, w.ACountries.Text);
        w.Close();
    });
}
