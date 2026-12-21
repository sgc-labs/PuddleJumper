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
/// The real main window the way a person gets it, and its record in the tests (the mock-up; <c>docs\design\main-states-*.png</c> is drawn from this real window since #121): in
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

    /// <summary>The reading each state of the mock-up is a picture of (none: nothing is set up).</summary>
    private static SnowflakeReading? ReadingOf(MainMockState state) => state.Name switch
    {
        "ready" => Reading(ProxyState.Running, empty: true),
        "limited" => Reading(ProxyState.Running, nat: "moderate"),
        "helping" => Reading(ProxyState.Running, people: 3),
        "paused" => Reading(ProxyState.PausedByUser),
        "warning" => Reading(ProxyState.Running, brokerOk: false),
        "problem" => Reading(ProxyState.Error),
        "update" => Reading(ProxyState.Unknown),
        _ => null,
    };

    /// <summary>The real window told what it is told in a state: nothing set up, Windows saying sharing is stopped and starts by itself shortly, or a reading.</summary>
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
        if (MainMockState.WithoutProgram(state.Name) is { } without)
        {
            MainWindow stuck = new(without, news);
            stuck.ApplyView(without.Show(null, Taken));
            return stuck;
        }
        if (state == MainMockState.SetUpByAnother || state == MainMockState.SetUpByAnotherStandard)
        {
            ProxyStatus elsewhere = new() { AccountCanApprove = state == MainMockState.SetUpByAnother };
            elsewhere.NoteSetUpByAnother();
            MainWindow other = new(elsewhere, news);
            other.Apply(null, Taken);
            return other;
        }
        MainWindow w = new(new ProxyStatus { AccountCanApprove = state != MainMockState.NeedsAdministrator }, news);
        if (state.IsNotSetUp) { w.NoteNotInstalled(); }
        w.Apply(ReadingOf(state), Taken);
        return w;
    }

    public static TheoryData<string> States()
    {
        TheoryData<string> data = [];
        foreach (MainMockState state in MainMockState.All) { data.Add(state.Name); }
        return data;
    }

    private static readonly MainMockState[] Biggest = [MainMockState.Warning, MainMockState.Paused];

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(States))]
    public void RealWindowSaysWhatTheMockUpSays(string name) => Sta.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");   // the pictures are of a 12-hour clock
        try
        {
            MainMockState state = MainMockState.All.Single(s => s.Name == name);
            MainMock mock = new(state);
            MainWindow w = Built(state);
            Looks.ShowOutOfSight(w);
            Assert.Equal(state.Level, w.AHero.Level);
            Assert.Equal(state.Headline, w.AHero.Headline);
            Assert.Equal(state.Line, w.AHero.Line);
            Assert.Equal(state.Learn, w.ADetails.Text);
            Assert.False(w.ALearn.IsExpanded);
            Assert.Equal(mock.ASettings.Visibility, w.ASettings.Visibility);
            Assert.Equal(mock.AFigures.Visibility, w.AFigures.Visibility);
            Assert.Equal(mock.AAction.Visibility, w.AAction.Visibility);
            if (state.Action is not null) { Assert.Equal(mock.AAction.Content, w.AAction.Content); }
            Assert.Equal(mock.AUpdated.Text, w.AUpdated.Text);
            if (state.Figures)
            {
                foreach ((StatTile real, StatTile drawn) in new[] { (w.AToday, mock.AToday), (w.ASince, mock.ASince) })
                {
                    Assert.Equal(drawn.Header, real.Header);
                    Assert.Equal(drawn.Content, real.Content);
                    Assert.Equal(drawn.Detail, real.Detail);
                }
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
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"real-main-{state.Name.Replace(' ', '-')}-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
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
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"real-main-checking-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
        w.Close();
    });

    /// <summary>The window while the status page does not answer and Windows says sharing is running (nobody can tell whether it shares) or paused, in every set and at the biggest text.</summary>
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
        foreach ((string name, bool paused) in new[] { ("status-unreadable", false), ("paused-without-its-page", true) })
        {
            ProxyStatus status = new();
            if (paused) { status.NotePaused(); } else { status.NoteStopped(false); }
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
            Assert.Equal(paused ? "Paused" : "Cannot check sharing", w.AHero.Headline);
            string file = $"{name}{(text > 100 ? $"-{text}" : string.Empty)}-{Scenes.Slug(mode)}";
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            PictureChecks.AssertDrawnAndLegible(w, picture, file);
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"real-main-{file}.png"), Scenes.Backdrop(mode)); }
            w.Close();
        }
    });

    /// <summary>
    /// The window while a newer sharing program waits: the card's Update button is the filled main one and Pause gives way (sgc-labs/PuddleJumper#255), in every set
    /// and at the biggest text, each held to a laptop screen and drawn again scrolled to its end.
    /// </summary>
    [Theory]
    [InlineData(BrandMode.Light, 100)]
    [InlineData(BrandMode.Dark, 100)]
    [InlineData(BrandMode.HighContrast, 100)]
    [InlineData(BrandMode.Light, 225)]
    [InlineData(BrandMode.Dark, 225)]
    [InlineData(BrandMode.HighContrast, 225)]
    public void TheRealMainWindowDrawsWhileASharingUpdateWaits(BrandMode mode, int text) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(text);
        MainWindow w;
        using (BrandTheme.Force(mode))
        using (Contrast.Force(mode == BrandMode.HighContrast))
        {
            w = new MainWindow(new ProxyStatus { AccountCanApprove = true })
            {
                MaxHeight = text > 100 ? 720 : double.PositiveInfinity,
                Probe = _ => Task.FromResult(ControlResult.Done),
                Settle = TimeSpan.Zero,
                Read = _ => Task.FromResult(ReadingOf(MainMockState.All.Single(s => s.Name == "helping"))),
                ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpdateReady),
            };
            w.Apply(ReadingOf(MainMockState.All.Single(s => s.Name == "helping")), Taken);
            Task look = w.CheckSharingAsync();
            Assert.True(Sta.Until(() => look.IsCompleted));
            look.GetAwaiter().GetResult();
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
        Assert.True(w.UpdateLeads);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AUpdateNow.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.AAction.Style);
        string file = $"update-waiting{(text > 100 ? $"-{text}" : string.Empty)}-{Scenes.Slug(mode)}";
        BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
        PictureChecks.AssertDrawnAndLegible(w, picture, file);
        if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"real-main-{file}.png"), Scenes.Backdrop(mode)); }
        w.Close();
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
                if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, System.IO.Path.Combine(folder, $"real-main-{state.Name}-225-{Scenes.Slug(mode)}.png"), Scenes.Backdrop(mode)); }
                w.Close();
            }
        }
    });
}
