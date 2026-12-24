// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using PuddleJumper.Core;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests.Design;

/// <summary>The Connections window's words.</summary>
public sealed partial class WordBudgetTests
{
    /// <summary>Every word in the window, scrolled out of sight or not: the days and the past months are on it whole.</summary>
    [Theory]
    [InlineData("figures", 45)]
    [InlineData("figures, past months", 70)]
    [InlineData("everything", 88)]
    [InlineData("nothing", 11)]
    public void RealConnectionsFitsBudgetInEveryCulture(string state, int budget) => Sta.Run(() =>
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            foreach (string culture in Cultures)
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
                SnowflakeReading full = ConnectionsScenes.Full;
                PjConnections w = ConnectionsScenes.With(state switch
                {
                    "figures" => full with { PastMonths = [], Countries = [] },
                    "figures, past months" => full with { Countries = [] },
                    "everything" => full,
                    _ => null,
                });
                try
                {
                    Looks.ShowOutOfSight(w);
                    int shown = Words((FrameworkElement)w.Content);
                    Assert.True(shown <= budget, $"{state} ({culture}): {shown} words on show, budget {budget}");
                    Assert.True(shown >= 4, $"{state} ({culture}): {shown} words is too few to be the window");
                }
                finally { w.Close(); }
            }
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    });
}
