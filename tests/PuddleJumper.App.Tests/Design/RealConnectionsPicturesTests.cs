// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The real Connections window: the figures alone, the first and the third day, everything it can hold, and nothing to show.
/// With <c>PJ_DESIGN_OUT</c> set they are written as <c>real-connections-*.png</c>.
/// </summary>
public sealed class RealConnectionsPicturesTests
{
    /// <summary>Two whole months and a first month that started part way through, newest first, as the proxy gives them.</summary>
    private static readonly PastMonth[] Months =
    [
        ConnectionsScenes.November,
        new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 12_900_000, 1_284),
        new(new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 30), 940_000, 218),
    ];

    public static TheoryData<BrandMode, int> Sets => new()
    {
        { BrandMode.Light, 100 },
        { BrandMode.Dark, 100 },
        { BrandMode.HighContrast, 100 },
        { BrandMode.Light, 150 },
        { BrandMode.Dark, 150 },
        { BrandMode.HighContrast, 150 },
        { BrandMode.Light, 225 },
        { BrandMode.Dark, 225 },
        { BrandMode.HighContrast, 225 },
    };

    /// <summary>The window with a reading, in a colour set, no taller than a 1366x768 screen lets it be.</summary>
    private static ConnectionsWindow Shown(SnowflakeReading? reading, BrandMode mode)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        ConnectionsWindow w = ConnectionsScenes.With(reading);
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        else
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
        }
        Looks.ShowOutOfSight(w);
        return w;
    }

    private static void Draw(ConnectionsWindow w, string name, BrandMode mode, int text)
    {
        string file = $"{name}{(text > 100 ? $"-{text}" : string.Empty)}-{Scenes.Slug(mode)}";
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        PictureChecks.AssertDrawnAndLegible(w, picture, file);
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-connections-{file}.png"), Scenes.Backdrop(mode)); }
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public void ConnectionsDrawsInEverySet(BrandMode mode, int text) => Sta.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            using IDisposable size = TextScale.Force(text);
            SnowflakeReading full = ConnectionsScenes.Full with { PastMonths = Months };
            SnowflakeReading first = full with
            {
                TotalsSince = ConnectionsScenes.Taken,
                ClientsNow = 0,
                DayConnections = 0,
                DayKB = 0,
                PeriodConnections = 0,
                PeriodKB = 0,
                PastMonths = [],
                Countries = [],
                PastDays = [],
            };
            PastDay[] two = ConnectionsScenes.Days(2);
            SnowflakeReading third = full with
            {
                TotalsSince = ConnectionsScenes.Taken.AddDays(-2),
                PeriodConnections = full.DayConnections + two.Sum(day => day.Connections),
                PeriodKB = full.DayKB + two.Sum(day => day.KB),
                PastMonths = [],
                Countries = [],
                PastDays = two,
            };
            foreach ((string name, SnowflakeReading? reading) in new (string, SnowflakeReading?)[]
            {
                ("first-day", first),
                ("third-day", third),
                ("everything", full),
                ("nothing", null),
            })
            {
                ConnectionsWindow w = Shown(reading, mode);
                if (name == "everything")
                {
                    Assert.Equal(Months.Length, w.APastRows.Children.Count);
                    Assert.True(w.APastCopy.IsVisible);
                }
                Draw(w, name, mode, text);
                if (w.AScroll.ScrollableHeight >= 1)
                {
                    w.AScroll.ScrollToEnd();
                    w.UpdateLayout();
                    BitmapSource bottom = Looks.Picture(w, 1, Scenes.Backdrop(mode));
                    PictureChecks.AssertDrawnAndLegible(w, bottom, $"{name}-bottom-{Scenes.Slug(mode)}-{text}");
                }
                w.Close();
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    });
}
