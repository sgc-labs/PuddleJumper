// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureRevealTests
{
    /// <summary>Both hold the window with its months closed and are too short for it with them open, at 100% text too.</summary>
    private static readonly double[] ShortScreens = [430.0, 400.0];

    [Theory]
    [MemberData(nameof(Cases))]
    public void ConnectionsPastMonthsShowItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        foreach (double screenHeight in ShortScreens)
        {
            PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
            PjLooks.Dress(w, theme);
            w.MaxHeight = screenHeight;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Check($"Past months, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}, window {w.ActualHeight:0}", w, w.AScroll, w.APast, (FrameworkElement)w.APast.Content, keyboardOnHeader);
            w.Close();
        }
    });
}
