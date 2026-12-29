// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureRevealTests
{
    public static TheoryData<int, BrandMode, bool> AboutsParts()
    {
        TheoryData<int, BrandMode, bool> data = [];
        foreach (int percent in new[] { 100, 225 })
        {
            foreach (BrandMode theme in PjLooks.All)
            {
                foreach (bool news in new[] { true, false }) { data.Add(percent, theme, news); }
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(AboutsParts))]
    public void WhatOpensInAboutIsInViewWithItsHeading(int percent, BrandMode theme, bool news) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        w.ShowChanges(WhatsNewTests.SampleEntry);
        PjLooks.Dress(w, theme);
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        w.MaxHeight = Math.Min(w.ActualHeight, 420);
        Looks.Settle(w);
        (DisclosureHeader heading, FrameworkElement part) = news ? (w.ANews, w.ANewsPart) : (w.ASafe, w.AAnswers);
        _ = Looks.FocusWithoutActivating(w, heading);
        heading.IsChecked = true;
        Looks.Settle(w);
        Assert.True(w.AScroll.ScrollableHeight > 1, "nothing to scroll, so this proves nothing");
        Rect view = Looks.Viewport(w.AScroll), head = Looks.Placed(heading, w.AScroll), opened = Looks.Placed(part, w.AScroll);
        string where = $"{percent}%, {theme}: the heading {head}, the text {opened}, in view {view}";
        Assert.True(head.Top >= view.Top - 0.5 && head.Bottom <= view.Bottom + 0.5, where);
        Assert.True(opened.Top >= head.Bottom - 0.5 && opened.Top + 24 <= view.Bottom + 0.5, where);
        w.Close();
    });
}
