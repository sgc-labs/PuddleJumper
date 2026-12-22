// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using PuddleJumper.App.Tests.Design;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// About as it opens, every part closed and What's new there, at 100% text: all of it is in view on a 1366x768 laptop screen, with no scroll bar (#308).
/// Opened parts and larger text scroll, which <see cref="WindowAccessTests"/> holds.
/// </summary>
[Collection("TextScale")]   // the text size is process-wide: these draw at 100%, so never beside a test that sets another size
public sealed class AboutDesignedSizeTests(ITestOutputHelper output)
{
    /// <summary>The usable height of a 1366x768 screen at 100%: what the taskbar leaves.</summary>
    private const double LaptopHeight = 720;

    /// <summary>Room kept for Windows' frame, which differs between PCs, as in <see cref="MainWindowDesignedSizeTests"/>: 41.3 and 43 have been met, in high contrast.</summary>
    private const double TallestFrame = 44;

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(Modes))]
    public void ClosedItHasNothingToScroll(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable look = PjLooks.Force(mode);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1920, 4000));   // room for all of it, whatever screen this PC has: what it needs is measured
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        try
        {
            w.ShowChanges(WhatsNewTests.SampleEntry);   // a version that only fixes things has none, and is shorter
            MainWindowDesignedSizeTests.ShowAsDesigned(w, mode);
            Assert.True(w.ANews.IsVisible && w.ASmallPrint.IsVisible && w.AReportAbout.IsVisible, "a part of About is not shown");
            Assert.False(w.ASafe.IsExpanded || w.ANews.IsExpanded || w.ASmallPrint.IsExpanded);
            Assert.True(w.AScroll.ScrollableHeight < 0.01, $"{w.AScroll.ScrollableHeight} out of view on a screen with room for all of it");
            double inside = ((FrameworkElement)w.Content).ActualHeight, room = LaptopHeight - TallestFrame;
            output.WriteLine($"About, {mode}: {w.AScroll.ExtentHeight:0.##} of content, {inside:0.##} with the footer, in a window {w.ActualHeight:0.##} tall; {room - inside:0.##} to spare");
            Assert.True(inside <= room, $"About, {mode}: {inside:0.##} tall inside its frame, {room} at most: on a small laptop it would scroll");
        }
        finally { w.Close(); }
    });
}
