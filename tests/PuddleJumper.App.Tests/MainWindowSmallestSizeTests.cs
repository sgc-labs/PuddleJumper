// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// PuddleJumper#21: the main window as small as a person can make it (its MinWidth and MinHeight, which is where a real PC showed the icons and most of the information cut off)
/// keeps its band with both buttons, the update card and the footer's button whole, in the busiest state there is; the part that scrolls (the headline, the tiles, the countries line) is
/// at least one headline line tall, and every part is whole once scrolled to. If the minimum were lowered, or the content grown, past what fits, this fails
/// and says what is cut. The update card is in the part that scrolls, under the headline (it was outside it, above the footer, and left the part that scrolls a sliver: 42 px at 100% text,
/// 16 at 150%, 40 at 225%), so it takes no room from the headline and the tiles and is scrolled to with them. Pictures of the window at its smallest, at 225% text in the dark set and in the
/// high contrast set, and in the light and dark sets at 100%, are written to the test output
/// (<c>pictures</c> beside the test program), never to the repository.
/// </summary>
[Collection("TextScale")]   // the text size is process-wide: never beside a test that draws a window at 100%
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class MainWindowSmallestSizeTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 10, 42, 0, TimeSpan.Zero);

    private static readonly SnowflakeReading Running = new()
    {
        State = ProxyState.Running,
        ClientsNow = 3,
        NatType = "unrestricted",
        BrokerOk = true,
        BridgeOk = true,
        Version = "0.9.0",
        DayConnections = 5,
        PeriodConnections = 41,
        DayKB = 350,
        PeriodKB = 4600,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
    };

    /// <summary>The busiest the part of the window that must be whole gets: figures, the countries line, the update card with its button, and the footer's button; the longest headline is a warning's.</summary>
    private static PjMain Busiest(bool warning, SharingProgramState card = SharingProgramState.UpdateReady, ReleaseNews? news = null)
    {
        PjMain w = new(new ProxyStatus(), news ?? new ReleaseNews()) { CountsOn = true, ReadSharingProgram = _ => Task.FromResult(card) };
        w.Apply(warning ? Running with { ClientsNow = 0, BrokerOk = false } : Running, Taken);
        w.ACountries.Text = "Most connections came from Germany, the United States and Brazil.";
        w.ACountries.Visibility = Visibility.Visible;
        return w;
    }

    private static ReleaseVersion V(string text) => ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    private static FrameworkElement Frame(Window w) => (FrameworkElement)w.Content;

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor(Frame(w)).TransformBounds(new Rect(e.RenderSize));

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (DependencyObject inner in Visuals(VisualTreeHelper.GetChild(root, i))) { yield return inner; }
        }
    }

    /// <summary>Puts the window at exactly its minimum size, on a screen far bigger than it, and in a set of colours.</summary>
    private static void ShowAtItsSmallest(PjMain w, Looks.Theme theme, bool updateCard = true)
    {
        Looks.UseFluent(w, theme);
        w.MaxHeight = double.PositiveInfinity;
        Looks.ShowOutOfSight(w);
        if (updateCard)
        {
            Assert.True(Sta.Until(() => w.AUpdate.IsVisible), "the update card was not shown");   // the look at the sharing program that every window makes as it opens finds an update ready
        }
        w.Width = w.MinWidth;
        w.Height = w.MinHeight;
        w.UpdateLayout();
    }

    private void CheckWhole(PjMain w, string where, bool updateCard)
    {
        FrameworkElement frame = Frame(w);
        Size client = frame.RenderSize;
        Rect view = Box(w.AScroll, w);
        output.WriteLine($"{where}: window {w.ActualWidth:0}x{w.ActualHeight:0} (minimum {w.MinWidth:0}x{w.MinHeight:0}), client {client.Width:0}x{client.Height:0}, scrolling part {view.Height:0} tall holds {w.AScroll.ExtentHeight:0}");
        Assert.True(w.ActualWidth <= w.MinWidth + 0.5 && w.ActualHeight <= w.MinHeight + 0.5, $"{where}: the window is not at its minimum ({w.ActualWidth}x{w.ActualHeight})");

        // nothing runs off the side, and nothing outside the scrolling part is cut off below
        foreach (FrameworkElement e in Visuals(w).OfType<FrameworkElement>().Where(e => e.IsVisible && e is TextBlock or ButtonBase))
        {
            Rect box = Box(e, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5, $"{where}: {e.GetType().Name} {e.Name} runs off the side ({box} in {client})");
            if (!InsideScroller(e))
            {
                Assert.True(box.Top >= -0.5 && box.Bottom <= client.Height + 0.5, $"{where}: {e.GetType().Name} {e.Name} is cut off at the bottom ({box} in {client})");
            }
        }

        // the band: both buttons and the name, side by side or wrapped, all in it and none on another
        Rect band = Box(w.AHeader, w);
        Rect settings = Box(w.ASettings, w);
        Rect about = Box(w.AAbout, w);
        Assert.True(w.ASettings.IsVisible && w.AAbout.IsVisible, $"{where}: the band's buttons are not both shown");
        foreach (Rect b in new[] { settings, about })
        {
            Assert.True(b.Left >= band.Left - 0.5 && b.Right <= band.Right + 0.5 && b.Top >= band.Top - 0.5 && b.Bottom <= band.Bottom + 0.5, $"{where}: a band button ({b}) is not inside the band ({band})");
        }
        Assert.False(settings.IntersectsWith(Inflate(about, -1)), $"{where}: Settings and About overlap");
        if (settings.Top < about.Bottom && about.Top < settings.Bottom)   // side by side: the gap keeps their high contrast boxes apart (sgc-labs/sgc-shared#178, DESIGN_SYSTEM.md)
        {
            Assert.True(about.Left - settings.Right >= 7.5, $"{where}: Settings and About are {about.Left - settings.Right} apart; links side by side on the band sit 8 apart");
        }
        foreach (TextBlock name in Visuals(w.AHeader).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0 && !InsideButton(t)))
        {
            Rect n = Box(name, w);
            Assert.True(n.Left >= band.Left - 0.5 && n.Right <= band.Right + 0.5 && n.Top >= band.Top - 0.5 && n.Bottom <= band.Bottom + 0.5, $"{where}: '{name.Text}' ({n}) is cut off by the band ({band})");
            Assert.False(n.IntersectsWith(Inflate(settings, -1)) || n.IntersectsWith(Inflate(about, -1)), $"{where}: the name '{name.Text}' is under a band button");
        }
        foreach (Image icon in Visuals(w.AHeader).OfType<Image>().Where(i => i.IsVisible))
        {
            Rect i = Box(icon, w);
            Assert.True(i.Left >= band.Left - 0.5 && i.Right <= band.Right + 0.5 && i.Top >= band.Top - 0.5 && i.Bottom <= band.Bottom + 0.5, $"{where}: the mark ({i}) is cut off by the band ({band})");
        }

        output.WriteLine($"  band {Show(w.AHeader, w)}, hero {Show(w.AHero, w)}, today {Show(w.AToday, w)}, countries {Show(w.ACountries, w)}, update {Show(w.AUpdate, w)}, footer {Show(w.AUpdated, w)}");

        // The minimum is as small as it is so that the window fits the shortest screens, so the figures scroll at it (the scrolling part holds the hero, the tiles and the countries and is a tab stop while it
        // scrolls). In every state the part that scrolls shows at least one line of the headline (a sliver of a few pixels shows nothing), the hero starts in view, and every part that is no taller
        // than it is whole once scrolled to.
        double line = HeadlineLine(w);
        Assert.True(view.Height >= line, $"{where}: the part that scrolls is {view.Height:0} tall, less than one line of the headline ({line:0}): the headline and the tiles are not shown");
        Rect hero = Box(w.AHero, w);
        Assert.True(hero.Top + line <= view.Bottom + 0.5, $"{where}: the hero ({hero}) does not start in view of the part that scrolls ({view})");
        foreach (FrameworkElement part in updateCard ? new FrameworkElement[] { w.AHero, w.AUpdate, w.AToday, w.ASince, w.ACountries } : [w.AHero, w.AToday, w.ASince, w.ACountries])
        {
            Assert.True(part.IsVisible, $"{where}: {part.Name} is not shown");
            part.BringIntoView();
            w.UpdateLayout();
            Rect box = Box(part, w);
            if (box.Height <= view.Height + 0.5)
            {
                Assert.True(box.Top >= view.Top - 0.5 && box.Bottom <= view.Bottom + 0.5, $"{where}: {part.Name} ({box}) cannot be scrolled whole into view ({view}; it holds {w.AScroll.ExtentHeight})");
            }
            else
            {
                // taller than the part that scrolls (a wrapped warning headline at a big text size): it cannot be whole at once, but a headline line of it is in view wherever it is scrolled to
                Assert.True(box.Top <= view.Bottom - line && box.Bottom >= view.Top + line, $"{where}: {part.Name} ({box}) is taller than the part that scrolls ({view}) and not in view");
            }
        }
        if (w.AScroll.ScrollableHeight > 0)
        {
            // what is out of sight is shown by the bar, with its track under the thumb (PuddleJumper#243), so a person can see there is more and how much
            ScrollBar bar = Assert.IsType<ScrollBar>(w.AScroll.Template.FindName("PART_VerticalScrollBar", w.AScroll));
            Assert.True(bar.IsVisible, $"{where}: the content scrolls but the bar is not shown");
            Border track = Assert.IsType<Border>(bar.Template.FindName("ATrack", bar));
            Assert.True(track.ActualHeight > 40, $"{where}: the bar's track is {track.ActualHeight:0.#} long");
            Assert.Equal(0, Math.Max(0, bar.Track.Thumb.ActualHeight - track.ActualHeight), 0.5);   // the thumb is inside the track
        }
        w.AScroll.ScrollToTop();
        w.UpdateLayout();
        foreach (TextBlock t in Visuals(w.AHero).Concat(Visuals(w.AToday)).Concat(Visuals(w.ASince)).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
        {
            Rect box = Box(t, w);
            Assert.True(box.Left >= view.Left - 0.5 && box.Right <= view.Right + 0.5, $"{where}: '{t.Text}' ({box}) runs off the side of the part that scrolls ({view})");
            Assert.True(t.ActualHeight >= t.FontSize, $"{where}: '{t.Text}' has no room");
        }
        Rect today = Box(w.AToday, w);
        Rect since = Box(w.ASince, w);
        Assert.False(today.IntersectsWith(Inflate(since, -1)), $"{where}: the two tiles overlap");

        // the update card (while there is one) is in the part that scrolls, takes no room from it, and its line and button are whole once it is scrolled to (PuddleJumper#21)
        if (updateCard)
        {
            Assert.True(InsideScroller(w.AUpdate) && InsideScroller(w.AUpdateNow), $"{where}: the update card is not in the part that scrolls, so it takes room from the headline");
            w.AUpdate.BringIntoView();
            w.UpdateLayout();
            Rect card = Box(w.AUpdate, w);
            Assert.True(card.Height <= view.Height + 0.5 && card.Top >= view.Top - 0.5 && card.Bottom <= view.Bottom + 0.5, $"{where}: the update card ({card}) cannot be scrolled whole into view ({view})");
            Assert.True(Box(w.AUpdateNow, w).Right <= card.Right + 0.5 && Box(w.AUpdateText, w).Right <= card.Right + 0.5 && Box(w.AUpdateText, w).Bottom <= card.Bottom + 0.5, $"{where}: the card's line or button is cut off by the card ({card})");
            Assert.True(w.AUpdateText.ActualHeight >= w.AUpdateText.FontSize, $"{where}: the update line has no room");
            Assert.Contains(w.AUpdateNow, Looks.TabStops(w).OfType<Button>());   // the keyboard reaches it
            w.AScroll.ScrollToTop();
            w.UpdateLayout();
        }

        // the footer, with its button, is whole and below the part that scrolls
        foreach (FrameworkElement part in new FrameworkElement[] { w.AUpdated, w.AAction })
        {
            Assert.True(part.IsVisible, $"{where}: {part.Name} is not shown");
            Rect box = Box(part, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5 && box.Top >= view.Bottom - 0.5 && box.Bottom <= client.Height + 0.5, $"{where}: {part.Name} ({box}) is not whole below the scrolling part ({view}) in {client}");
        }
        foreach (ButtonBase b in Visuals(w).OfType<ButtonBase>().Where(b => b.IsVisible))
        {
            Rect outer = Box(b, w);
            foreach (TextBlock t in Visuals(b).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
            {
                Rect inner = Box(t, w);
                Assert.True(inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Top >= outer.Top - 0.5 && inner.Bottom <= outer.Bottom + 0.5, $"{where}: '{t.Text}' is cut off by its button ({inner} in {outer})");
            }
        }
    }

    /// <summary>How tall one line of the hero's headline is at the text size in force.</summary>
    private static double HeadlineLine(PjMain w)
    {
        TextBlock headline = Visuals(w.AHero).OfType<TextBlock>().First(t => t.Text == w.AHero.Headline);
        return headline.FontFamily.LineSpacing * headline.FontSize;
    }

    private static string Show(FrameworkElement e, Window w) => e.IsVisible ? $"{Box(e, w).Top:0}..{Box(e, w).Bottom:0}" : "-";

    private static Rect Inflate(Rect r, double by) { r.Inflate(by, by); return r; }

    private static bool InsideButton(DependencyObject e)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is ButtonBase) { return true; }
        }
        return false;
    }

    private static bool InsideScroller(DependencyObject e)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is ScrollViewer) { return true; }
        }
        return false;
    }

    public static TheoryData<int, bool> Sizes()
    {
        TheoryData<int, bool> data = [];
        foreach (int percent in new[] { 100, 150, 225 })
        {
            data.Add(percent, false);
            data.Add(percent, true);
        }
        return data;
    }

    private void AtItsSmallest(int percent, bool warning, bool updateCard)
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        // a screen far bigger than the window, so the minimum is the window's own and not the screen's
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 3840, 2160));
        // every card the window can show: its three lines and two labels differ in length
        SharingProgramState[] cards = updateCard ? [SharingProgramState.UpdateReady, SharingProgramState.NeedsRepair, SharingProgramState.Different] : [SharingProgramState.UpToDate];
        foreach (SharingProgramState card in cards)
        {
            foreach (Looks.Theme theme in new[] { Looks.Theme.Light, Looks.Theme.Dark })
            {
                PjMain w = Busiest(warning, card);
                ShowAtItsSmallest(w, theme, updateCard);
                CheckWhole(w, $"{percent}% text, {theme}, {(warning ? "warning" : "running")}, {(updateCard ? "update card " + card : "no update card")}", updateCard);
                w.Close();
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void SmallestWindowWithoutUpdateCardStaysWhole(int percent, bool warning) => Sta.Run(() => AtItsSmallest(percent, warning, updateCard: false));

    /// <summary>With the update card (PuddleJumper#21): the card is in the part that scrolls, under the headline, so it takes no room from it and is scrolled to with the rest.</summary>
    [Theory]
    [MemberData(nameof(Sizes))]
    public void SmallestWindowWithUpdateCardStaysWhole(int percent, bool warning) => Sta.Run(() => AtItsSmallest(percent, warning, updateCard: true));

    /// <summary>With the note that a newer version is out as well: its two buttons stay side by side and inside the window at every text size.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void SmallestWindowWithNewVersionNoteStaysWhole(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 3840, 2160));
        foreach (Looks.Theme theme in new[] { Looks.Theme.Light, Looks.Theme.Dark })
        {
            ReleaseNews news = new(V("0.9.0"));
            Assert.True(news.Offer(V("0.9.1")));
            PjMain w = Busiest(warning: true, news: news);
            ShowAtItsSmallest(w, theme);
            Assert.True(w.ARelease.IsVisible, "the note was not shown");
            CheckWhole(w, $"{percent}% text, {theme}, new version note", updateCard: true);
            Rect later = Box(w.AReleaseLater, w), get = Box(w.AReleaseGet, w);
            Assert.True(Math.Abs(later.Top - get.Top) < 0.5 && later.Right <= get.Left, $"{percent}%: Later ({later}) is not just before the download button ({get})");
            w.Close();
        }
    });

    /// <summary>At ordinary text the band is one row even at the window's smallest width: the name, then the two links beside it. At bigger text it may wrap (above).</summary>
    [Theory]
    [InlineData(Looks.Theme.Light)]
    [InlineData(Looks.Theme.Dark)]
    public void AtItsSmallestAtOrdinaryTextTheBandIsOneRow(Looks.Theme theme) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(100);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 3840, 2160));
        PjMain w = Busiest(warning: false);
        ShowAtItsSmallest(w, theme);
        TextBlock name = Visuals(w.AHeader).OfType<TextBlock>().Single(t => t.IsVisible && t.Text == PjMain.AppName);
        Rect n = Box(name, w);
        Rect settings = Box(w.ASettings, w);
        Rect about = Box(w.AAbout, w);
        double middle = n.Top + (n.Height / 2);
        Assert.True(middle > settings.Top && middle < settings.Bottom && middle > about.Top && middle < about.Bottom, $"the band wraps at {w.ActualWidth:0} wide: the name {n}, Settings {settings}, About {about}");
        Assert.True(n.Right <= settings.Left + 0.5, $"the name ({n}) is not to the left of the links ({settings})");
        w.Close();
    });

    [Fact]
    public void SmallestWindowDrawnAt225And100InThreeThemes() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string folder = Design.Scenes.OutFolder ?? Path.Combine(AppContext.BaseDirectory, "pictures");   // with the audit's pictures when they are asked for
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 3840, 2160));
        (string Name, int Percent, BrandMode Mode)[] scenes =
        [
            ("225-light", 225, BrandMode.Light),
            ("225-dark", 225, BrandMode.Dark),
            ("225-high-contrast", 225, BrandMode.HighContrast),
            ("100-light", 100, BrandMode.Light),
            ("100-dark", 100, BrandMode.Dark),
            ("100-high-contrast", 100, BrandMode.HighContrast),
        ];
        foreach ((string name, int percent, BrandMode mode) in scenes)
        {
            using IDisposable size = TextScale.Force(percent);
            using IDisposable theme = BrandTheme.Force(mode);
            using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
            PjMain w = Busiest(warning: true);
            if (mode == BrandMode.HighContrast)
            {
                foreach ((object key, Color colour) in Design.Scenes.HighContrastBlack) { w.Resources[key] = colour; }
            }
            ShowAtItsSmallest(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
            if (mode == BrandMode.HighContrast) { w.UpdateLayout(); }
            BitmapSource picture = Looks.Picture(w, 1, Design.Scenes.Backdrop(mode));
            Design.PictureChecks.AssertDrawnAndLegible(w, picture, $"smallest-{name}");
            Design.Scenes.SaveWindow(w, picture, Path.Combine(folder, $"main-smallest-{name}.png"), Design.Scenes.Backdrop(mode));
            w.AUpdate.BringIntoView();   // and scrolled down to the update card, which is in the part that scrolls
            w.UpdateLayout();
            BitmapSource scrolled = Looks.Picture(w, 1, Design.Scenes.Backdrop(mode));
            Design.PictureChecks.AssertDrawnAndLegible(w, scrolled, $"smallest-{name}-card");
            Design.Scenes.SaveWindow(w, scrolled, Path.Combine(folder, $"main-smallest-{name}-card.png"), Design.Scenes.Backdrop(mode));
            output.WriteLine($"{name}: {w.ActualWidth:0}x{w.ActualHeight:0}, written to {folder}");
            w.Close();
        }
    });
}
