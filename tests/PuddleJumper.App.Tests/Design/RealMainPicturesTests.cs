// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The real main window the way a person gets it, and its record in the tests (the mock-up): in
/// every state the real window says what the mock-up says, so the record is true (the first review of the redesign found "Updated 10:42" in them where the real
/// window said something else). With <c>PJ_DESIGN_OUT</c> set the real window's own pictures are written as <c>real-main-*.png</c>.
/// </summary>
public sealed class RealMainPicturesTests
{
    /// <summary>10:42 on the day the pictures are of, in this PC's own time zone (the window shows the time of a reading in local time).</summary>
    private static DateTimeOffset Taken => new(new DateTime(2026, 12, 2, 10, 42, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2, 10, 42, 0)));

    private static SnowflakeReading Reading(ProxyState state, string nat = "open", int people = 0, bool brokerOk = true, bool empty = false) => new()
    {
        State = state,
        ClientsNow = people,
        NatType = nat,
        BrokerOk = brokerOk,
        BridgeOk = true,
        DayConnections = empty ? 0 : 5,
        DayKB = empty ? 0 : 350,
        PeriodConnections = empty ? 0 : 41,
        PeriodKB = empty ? 0 : 4600,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
    };

    /// <summary>The reading each state of the mock-up is a picture of (none: it is known without one).</summary>
    private static SnowflakeReading? ReadingOf(MainMockState state) => state.Name switch
    {
        "ready" => Reading(ProxyState.Running, empty: true),
        "limited" => Reading(ProxyState.Running, nat: "moderate"),
        "helping" => Reading(ProxyState.Running, people: 3),
        "stopped" => Reading(ProxyState.PausedByUser, empty: true) with { Stop = new StopFound(true, Taken.AddDays(-2)) },
        "warning" => Reading(ProxyState.Running, brokerOk: false),
        "count not saved" => Reading(ProxyState.PausedUntilSaved),
        "problem" => Reading(ProxyState.Error),
        "update" => Reading(ProxyState.Unknown),
        "data limit reached" => Reading(ProxyState.PausedByCap),
        "paused on battery" => Reading(ProxyState.PausedOnBattery),
        "connections failing" => Reading(ProxyState.Running) with { UnopenedInARow = 6 },
        "no new connections" => Reading(ProxyState.Running, people: 3, brokerOk: false),
        "stopped until a restart" => Reading(ProxyState.PausedByUser, empty: true) with { Stop = new StopFound(false) },
        _ => null,
    };

    /// <summary>The real window told what it is told in a state: what Windows says, Windows saying sharing is stopped and starts by itself shortly, or a reading.</summary>
    /// <param name="news">What the window has news of; nothing unless given.</param>
    /// <param name="state">The state it shows.</param>
    internal static MainWindow Built(MainMockState state, ReleaseNews? news = null)
    {
        news ??= new ReleaseNews();
        if (state == MainMockState.StartingSoon)
        {
            ProxyStatus status = new();
            status.NoteStopped(true, startsSoon: true);
            MainWindow soon = new(status, news);
            soon.ApplyView(status.Observe(null, Taken, forWindow: true)!);
            return soon;
        }
        if (state == MainMockState.NotReadyYet)
        {
            ProxyStatus status = new();
            _ = status.Observe(null, Taken, forWindow: true);
            MainWindow silent = new(status, news);
            silent.ApplyView(status.Observe(null, Taken + ProxyStatus.WindowPatience, forWindow: true)!);
            return silent;
        }
        if (MainMockState.WithoutReading(state.Name) is { } known)
        {
            MainWindow told = new(known, news);
            told.ApplyView(known.Show(null, Taken));
            return told;
        }
        ProxyStatus read = new();
        _ = read.NoteProgram(SharingProgramState.UpToDate);
        MainWindow w = new(read, news);
        w.Apply(ReadingOf(state), Taken);
        return w;
    }

    public static TheoryData<string> States()
    {
        TheoryData<string> data = [];
        foreach (MainMockState state in MainMockState.All) { data.Add(state.Name); }
        return data;
    }

    private static readonly MainMockState[] Biggest =
        [MainMockState.ReadyToStart, MainMockState.Warning, MainMockState.Stopped, MainMockState.SharingHourly, MainMockState.LimitReached];

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(States))]
    public void TheWindowSaysTheAgreedWords(string name) => Sta.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");   // the pictures are of a 12-hour clock
        try
        {
            MainMockState state = MainMockState.All.Single(s => s.Name == name);
            MainWindow w = Built(state);
            Looks.ShowOutOfSight(w);
            Assert.Equal(state.Level, w.AHero.Level);
            Assert.Equal(state.Headline, w.AHero.Headline);
            Assert.Equal(state.Line, w.AHero.Line);
            Assert.Equal(state.Learn, w.AHero.Details);
            Assert.False(w.AHero.IsOpen);
            Assert.Equal(state.Picture, w.APicture.State);
            Assert.Equal(!state.NoSettings, w.ASettings.IsVisible);
            Assert.True(w.AAbout.IsVisible);
            Assert.Equal(state.Action, w.AAction.IsVisible ? w.AAction.Content : null);
            Assert.Equal(state.Second, w.ASecond.IsVisible ? w.ASecond.Content : null);
            Assert.Equal(state.Today, w.AFigure.IsVisible ? w.ABar.Figure : null);
            Button more = Assert.IsAssignableFrom<Button>(w.AHero.Template.FindName("AMore", w.AHero));
            Assert.Equal(state.Learn.Length > 0, more.IsVisible);
            if (more.IsVisible)
            {
                // the chevron of what unfolds words, down and then up
                Assert.Equal((LinkSignKind.Unfolds, false), (LinkSign.GetKind(more), LinkSign.GetOpen(more)));
                Assert.True(Assert.IsAssignableFrom<UIElement>(more.Template.FindName("ASignRoom", more)).IsVisible);
                w.AHero.IsOpen = true;
                Assert.True(LinkSign.GetOpen(more));
            }
            w.Close();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    });

    /// <summary>The real window in a state and a colour set, shown out of sight and as tall as it wants to be.</summary>
    internal static MainWindow Shown(MainMockState state, BrandMode mode)
    {
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        MainWindow w = Built(state);
        w.MaxHeight = double.PositiveInfinity;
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

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealMainWindowDrawsInEveryStateInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        foreach (MainMockState state in MainMockState.All)
        {
            MainWindow w = Shown(state, mode);
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            PictureChecks.AssertDrawnAndLegible(w, picture, $"{state.Name}-{Scenes.Slug(mode)}");   // a blank, black or unstyled drawing fails, not only a small one
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-main-{state.Name.Replace(' ', '-')}-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
            w.Close();
        }
    });

    /// <summary>The window as it opens, before the first answer: the shape-less ring and "Checking…" (DESIGN_SYSTEM section 12), in every set.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealMainWindowDrawsWhileItChecksInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        MainWindow w;
        using (BrandTheme.Force(mode))
        using (Contrast.Force(mode == BrandMode.HighContrast))
        {
            w = new MainWindow { MaxHeight = double.PositiveInfinity };   // nothing applied: it is still looking
            if (mode == BrandMode.HighContrast)
            {
                foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
            }
            else
            {
                Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
            }
            Looks.ShowOutOfSight(w);
        }
        Assert.True(w.AHero.Checking);
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        PictureChecks.AssertDrawnAndLegible(w, picture, $"checking-{Scenes.Slug(mode)}");
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-main-checking-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    });

    /// <summary>The window while the status page does not answer and Windows says sharing is running (nobody can tell whether it shares) or stopped by a person, in every set and at the biggest text.</summary>
    [Theory]
    [InlineData(BrandMode.Light, 100)]
    [InlineData(BrandMode.Dark, 100)]
    [InlineData(BrandMode.HighContrast, 100)]
    [InlineData(BrandMode.Light, 225)]
    [InlineData(BrandMode.Dark, 225)]
    [InlineData(BrandMode.HighContrast, 225)]
    public void TheRealMainWindowDrawsWhatWindowsSaysWhenItsPageDoesNotAnswer(BrandMode mode, int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach ((string name, bool stopped) in new[] { ("status-unreadable", false), ("stopped-without-its-page", true) })
        {
            ProxyStatus status = new();
            if (stopped) { status.NotePaused(); } else { status.NoteStopped(false); }
            MainWindow w;
            using (BrandTheme.Force(mode))
            using (Contrast.Force(mode == BrandMode.HighContrast))
            {
                w = new MainWindow(status) { MaxHeight = text > 100 ? 720 : double.PositiveInfinity };
                w.ApplyView(status.Show(null, Taken));
                if (mode == BrandMode.HighContrast)
                {
                    foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
                }
                else
                {
                    Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
                }
                Looks.ShowOutOfSight(w);
            }
            Assert.Equal(stopped ? "Stopped" : "Cannot check sharing", w.AHero.Headline);
            string file = $"{name}{(text > 100 ? $"-{text}" : string.Empty)}-{Scenes.Slug(mode)}";
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            PictureChecks.AssertDrawnAndLegible(w, picture, file);
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-main-{file}.png"), Scenes.Backdrop(mode)); }
            w.Close();
        }
    });

    [Fact]
    public void BiggestTextOnASmallScreenIsLegible() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })   // large text is where cut text and weak edges show first: in every set (#263)
        {
            foreach (MainMockState state in Biggest)
            {
                MainWindow w = Shown(state, mode);
                w.MaxHeight = 720;
                w.UpdateLayout();
                BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
                PictureChecks.AssertDrawnAndLegible(w, picture, $"{state.Name}-225-{Scenes.Slug(mode)}");   // what it draws is checked, not only that it draws
                if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Join(folder, $"real-main-{state.Name.Replace(' ', '-')}-225-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
                w.Close();
            }
        }
    });
}
