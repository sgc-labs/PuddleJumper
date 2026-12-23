// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureRevealTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void MainWindowLearnMoreShowsItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        foreach (double screenHeight in ScreenHeights)
        {
            PjMain w = new();
            // the longest explanation there is
            w.Apply(Running with { ClientsNow = 0, BridgeOk = false, BridgeRetryAt = DateTimeOffset.Now.AddMinutes(20), NatType = "moderate", PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
            PjLooks.Dress(w, theme);
            w.MaxHeight = screenHeight;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Check($"Main, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}, window {w.ActualHeight:0}", w, w.AScroll, w.ALearn, w.ADetails, keyboardOnHeader);
            w.Close();
        }
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void MainWindowPastMonthsShowsItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        foreach (double screenHeight in ScreenHeights)
        {
            PjMain w = new();
            w.Apply(Running with { PastMonths = [new PastMonth(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 350, 12), new PastMonth(new DateOnly(2026, 10, 15), new DateOnly(2026, 10, 31), 350, 12)] }, DateTimeOffset.Now);
            PjLooks.Dress(w, theme);
            w.MaxHeight = screenHeight;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Check($"Past months, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}, window {w.ActualHeight:0}", w, w.AScroll, w.APast, (FrameworkElement)w.APast.Content, keyboardOnHeader);
            w.Close();
        }
    });
}
