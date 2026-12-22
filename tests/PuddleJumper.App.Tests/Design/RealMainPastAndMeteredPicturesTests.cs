// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// Three states of the real main window that the mock-up has no picture of: Past months open with months in it, paused because the connection is
/// metered, and Settings with the shield. With <c>PJ_DESIGN_OUT</c> set they are written as <c>real-main-past-months-*.png</c>, <c>real-main-paused-metered-*.png</c>
/// and <c>real-main-settings-ask-*.png</c>.
/// </summary>
public sealed class RealMainPastAndMeteredPicturesTests
{
    private static DateTimeOffset Taken => new(new DateTime(2026, 12, 2, 10, 42, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2, 10, 42, 0)));

    /// <summary>Two whole months and a first month that started part way through, newest first, as the proxy gives them.</summary>
    private static readonly PastMonth[] Months =
    [
        new(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 3_486_000, 52),
        new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 12_900_000, 1_284),
        new(new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 30), 940_000, 218),
    ];

    /// <summary>Learn more closed, then open.</summary>
    private static readonly bool[] ClosedThenOpen = [false, true];

    private static SnowflakeReading Reading(ProxyState state, IReadOnlyList<PastMonth>? months = null) => new()
    {
        State = state,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        DayConnections = 5,
        DayKB = 350,
        PeriodConnections = 41,
        PeriodKB = 4600,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
        PastMonths = months ?? [],
    };

    public static TheoryData<BrandMode, int> Sets => new()
    {
        { BrandMode.Light, 100 },
        { BrandMode.Dark, 100 },
        { BrandMode.HighContrast, 100 },
        { BrandMode.Light, 225 },
        { BrandMode.Dark, 225 },
        { BrandMode.HighContrast, 225 },
    };

    /// <summary>
    /// The real window given a reading, in a colour set, shown out of sight. At 100% text it is as tall as its content, so the open section is in the
    /// picture; at a bigger text size it is held to a small screen's height and scrolled to the end, where the open section is.
    /// </summary>
    private static MainWindow Shown(SnowflakeReading? reading, BrandMode mode, int text, Action<MainWindow> before, ProxyStatus? status = null)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        MainWindow w = new(status ?? new ProxyStatus());
        if (text > 100) { w.MaxHeight = 720; }
        else
        {
            w.MaxHeight = double.PositiveInfinity;
            w.SizeToContent = SizeToContent.Height;
        }
        w.Apply(reading, Taken);
        before(w);
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        else
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
        }
        Looks.ShowOutOfSight(w);
        if (text > 100)
        {
            w.AScroll.ScrollToEnd();
            w.UpdateLayout();
            Assert.Equal(w.AScroll.ScrollableHeight, w.AScroll.VerticalOffset, 1);
        }
        else { Assert.True(w.AScroll.ScrollableHeight < 1, $"the window still scrolls by {w.AScroll.ScrollableHeight}"); }
        return w;
    }

    private static void Draw(MainWindow w, string name, BrandMode mode, int text)
    {
        string file = $"{name}{(text > 100 ? $"-{text}" : string.Empty)}-{Scenes.Slug(mode)}";
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        PictureChecks.AssertDrawnAndLegible(w, picture, file);
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"real-main-{file}.png"), Scenes.Backdrop(mode)); }
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public void PastMonthsOpenDrawsInEverySet(BrandMode mode, int text) => Sta.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            using IDisposable size = TextScale.Force(text);
            MainWindow w = Shown(Reading(ProxyState.Running, Months), mode, text, w => w.APast.IsExpanded = true);
            Assert.Equal(Visibility.Visible, w.APast.Visibility);
            Assert.True(w.APast.IsExpanded);
            Assert.False(w.ALearn.IsExpanded);
            Assert.Equal(Months.Length, w.APastRows.Children.Count);
            Assert.True(w.APastCopy.IsVisible);
            Draw(w, "past-months", mode, text);
            w.Close();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    });

    [Theory]
    [MemberData(nameof(Sets))]
    public void PausedOnAMeteredConnectionDrawsInEverySet(BrandMode mode, int text) => Sta.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            using IDisposable size = TextScale.Force(text);
            foreach (bool open in ClosedThenOpen)
            {
                MainWindow w = Shown(Reading(ProxyState.PausedOnMetered), mode, text, w => w.ALearn.IsExpanded = open);
                Assert.Equal(SummaryLevel.Paused, w.AHero.Level);
                Assert.Equal("Paused", w.AHero.Headline);
                Assert.Equal("This is a limited-data connection.", w.AHero.Line);
                Assert.Contains("switch off Pause on a limited-data connection in Settings", w.ADetails.Text, StringComparison.Ordinal);
                Assert.Equal(open, w.ALearn.IsExpanded);
                Draw(w, open ? "paused-metered-open" : "paused-metered", mode, text);
                w.Close();
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    });

    [Theory]
    [MemberData(nameof(Sets))]
    public void SettingsThatAskWindowsFirstDrawInEverySet(BrandMode mode, int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        ProxyStatus status = new() { AccountCanBeNamed = true };
        status.NoteDetails(new ServiceDetails(Closed: true, NobodyNamed: true));
        status.NoteStopped(false);
        MainWindow w = Shown(null, mode, text, _ => { }, status);
        Assert.Equal("Sharing is on", w.AHero.Headline);
        Assert.Equal(SummaryLevel.Paused, w.AHero.Level);
        Assert.Equal("It may be paused. Settings shows the numbers.", w.AHero.Line);
        Assert.True(w.ASettings.IsVisible);
        Assert.NotNull(w.ASettings.ContentTemplate);
        Draw(w, "settings-ask", mode, text);
        w.Close();
    });
}
