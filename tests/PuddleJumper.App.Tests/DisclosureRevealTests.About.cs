// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureRevealTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void OpeningLegalInAboutShowsTheEndOfWhatItHolds(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        OnASmallScreen(w, theme);
        Check($"About, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.ASmallPrint, (FrameworkElement)w.ASmallPrint.Content, keyboardOnHeader);
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void WhatsNewInAboutShowsWhatItHolds(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        OnASmallScreen(w, theme);
        w.ShowChanges(WhatsNewTests.SampleEntry);
        Check($"About's What's new, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.ANews, w.ANewsLines, keyboardOnHeader);
        w.Close();
    });
}
