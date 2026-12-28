// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The main window at every text size a person can set, on the smallest screen the family checks windows on (1366 by 768, 720 of it for windows): its size is its own, so nobody can
/// make it smaller. In the busiest states nothing is cut off, no words run off the side, the state's buttons are in view without scrolling, and what does scroll (the statement, at the
/// largest text) is whole once scrolled to, with the bar in view. The picture gives way before a word does. PuddleJumper#21 is where a real PC showed parts cut off.
/// Pictures are written to the test output (<c>pictures</c> beside the test program), or with the audit's when those are asked for, never to the repository.
/// </summary>
[Collection("TextScale")]   // the text size is process-wide: never beside a test that draws a window at 100%
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class MainWindowTextSizeTests(ITestOutputHelper output)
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

    /// <summary>A state with the longest headline or the most to say, with a new version's strip or without.</summary>
    private static PjMain Busiest(bool warning, bool newVersion = true)
    {
        ReleaseNews news = newVersion ? PjUpdates.Found() : PjUpdates.None();
        PjMain w = new(new ProxyStatus(), news);
        w.Apply(warning ? Running with { ClientsNow = 0, BrokerOk = false } : Running, Taken);
        return w;
    }

    private static FrameworkElement Frame(Window w) => (FrameworkElement)VisualTreeHelper.GetChild(w, 0);   // the title bar stands beside the content

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor(Frame(w)).TransformBounds(new Rect(e.RenderSize));

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (DependencyObject inner in Visuals(VisualTreeHelper.GetChild(root, i))) { yield return inner; }
        }
    }

    private static readonly Rect SmallScreen = new(-30001, -30001, 1366, 720);

    /// <summary>Shows the window as it opens on that screen, in a set of colours.</summary>
    private static void ShowOnASmallScreen(PjMain w, BrandMode theme)
    {
        PjLooks.Dress(w, theme);
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
    }

    private void CheckWhole(PjMain w, string where, bool newVersion)
    {
        FrameworkElement frame = Frame(w);
        Size client = frame.RenderSize;
        Rect view = Box(w.AScroll, w);
        output.WriteLine($"{where}: window {w.ActualWidth:0}x{w.ActualHeight:0} client {client.Width:0}x{client.Height:0}, scrolling part {view.Height:0} tall holds {w.AScroll.ExtentHeight:0}");
        Assert.True(w.ActualHeight <= (SmallScreen.Height * 0.92) + 0.5 && w.ActualWidth <= SmallScreen.Width, $"{where}: the window is {w.ActualWidth}x{w.ActualHeight} on a screen {SmallScreen.Width}x{SmallScreen.Height}");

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

        output.WriteLine($"  strip {Show(w.AStrip, w)}, picture {w.APicture.ActualHeight:0.#}, statement {Show(w.AHero, w)}, buttons {Show(w.AButtons, w)}, bar {Show(w.ABar, w)}");

        // the bar: the figure, Settings and About, all in it and none on another
        Rect bar = Box(w.ABar, w);
        Rect[] links = [Box(w.AFigure, w), Box(w.ASettings, w), Box(w.AAbout, w)];
        Assert.True(w.AFigure.IsVisible && w.ASettings.IsVisible && w.AAbout.IsVisible, $"{where}: the bar's links are not all shown");
        for (int i = 0; i < links.Length; i++)
        {
            Assert.True(bar.Contains(Inflate(links[i], -0.5)), $"{where}: a link ({links[i]}) is not inside the bar ({bar})");
            for (int j = 0; j < i; j++) { Assert.False(links[i].IntersectsWith(Inflate(links[j], -1)), $"{where}: two links of the bar overlap ({links[j]}, {links[i]})"); }
        }
        if (links[1].Top < links[2].Bottom && links[2].Top < links[1].Bottom)   // side by side: the gap keeps their high contrast boxes apart (sgc-labs/sgc-shared#178, DESIGN_SYSTEM.md)
        {
            Assert.True(links[2].Left - links[1].Right >= 15.5, $"{where}: Settings and About are {links[2].Left - links[1].Right} apart; the words of two links sit 16 apart");
        }

        // The part that scrolls holds the statement. In every state it shows the headline from its start, and the statement is whole once scrolled to.
        double line = HeadlineLine(w);
        Assert.True(view.Height >= line, $"{where}: the part that scrolls is {view.Height:0} tall, less than one line of the headline ({line:0}): the headline and the tile are not shown");
        Rect hero = Box(w.AHero, w);
        Assert.True(hero.Top + line <= view.Bottom + 0.5, $"{where}: the hero ({hero}) does not start in view of the part that scrolls ({view})");
        foreach (FrameworkElement part in new FrameworkElement[] { w.AHero })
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
            ScrollBar scrolls = Assert.IsType<ScrollBar>(w.AScroll.Template.FindName("PART_VerticalScrollBar", w.AScroll));
            Assert.True(scrolls.IsVisible, $"{where}: the content scrolls but the bar is not shown");
            Border track = Assert.IsType<Border>(scrolls.Template.FindName("ATrack", scrolls));
            Assert.True(track.ActualHeight > 40, $"{where}: the bar's track is {track.ActualHeight:0.#} long");
            Assert.Equal(0, Math.Max(0, scrolls.Track.Thumb.ActualHeight - track.ActualHeight), 0.5);   // the thumb is inside the track
            Rect held = Looks.Placed(w.AHero, w.AScroll);
            Assert.Equal(held.Left, w.AScroll.ActualWidth - held.Right, 0.5);   // the bar lies in the margin, so the words stay in the middle
        }
        w.AScroll.ScrollToTop();
        w.UpdateLayout();
        foreach (TextBlock t in Visuals(w.AHero).OfType<TextBlock>().Where(t => t.IsVisible && t.AllText().Length > 0))
        {
            Rect box = Box(t, w);
            Assert.True(box.Left >= view.Left - 0.5 && box.Right <= view.Right + 0.5, $"{where}: '{t.AllText()}' ({box}) runs off the side of the part that scrolls ({view})");
            Assert.True(t.ActualHeight >= t.FontSize, $"{where}: '{t.AllText()}' has no room");
        }

        // the new version's strip (while there is one) is whole, over the part that scrolls, and the keyboard reaches its links (PuddleJumper#21)
        Assert.Equal(newVersion, w.ShowsVersion());
        if (newVersion)
        {
            Rect strip = Box(w.AStrip, w);
            Assert.True(strip.Bottom <= view.Top + 0.5, $"{where}: the strip ({strip}) is not over the part that scrolls ({view})");
            foreach (FrameworkElement part in new FrameworkElement[] { w.AStrip.Line.Text, w.AStrip.Line.First, w.AStrip.Line.Second }) { Assert.True(strip.Contains(Inflate(Box(part, w), -0.5)), $"{where}: {part.Name} ({Box(part, w)}) is not inside the strip ({strip})"); }
            Assert.Contains(w.AStrip.Line.First, Looks.TabStops(w).OfType<Button>());
        }

        // the button and the bar are whole and below the part that scrolls
        foreach (FrameworkElement part in new FrameworkElement[] { w.AAction, w.ABar })
        {
            Assert.True(part.IsVisible, $"{where}: {part.Name} is not shown");
            Rect box = Box(part, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5 && box.Top >= view.Bottom - 0.5 && box.Bottom <= client.Height + 0.5, $"{where}: {part.Name} ({box}) is not whole below the scrolling part ({view}) in {client}");
        }
        foreach (ButtonBase b in Visuals(w).OfType<ButtonBase>().Where(b => b.IsVisible))
        {
            Rect outer = Box(b, w);
            foreach (TextBlock t in Visuals(b).OfType<TextBlock>().Where(t => t.IsVisible && t.AllText().Length > 0))
            {
                Rect inner = Box(t, w);
                Assert.True(inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Top >= outer.Top - 0.5 && inner.Bottom <= outer.Bottom + 0.5, $"{where}: '{t.AllText()}' is cut off by its button ({inner} in {outer})");
            }
        }
    }

    /// <summary>How tall one line of the hero's headline is at the text size in force.</summary>
    private static double HeadlineLine(PjMain w)
    {
        TextBlock headline = Visuals(w.AHero).OfType<TextBlock>().First(t => t.Name == "AHeadline");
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

    private void OnTheSmallScreen(int percent, bool warning, bool newVersion)
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => SmallScreen);
        foreach (BrandMode theme in PjLooks.All)
        {
            using IDisposable look = PjLooks.Force(theme);
            PjMain w = Busiest(warning, newVersion);
            ShowOnASmallScreen(w, theme);
            CheckWhole(w, $"{percent}% text, {theme}, {(warning ? "warning" : "running")}, {(newVersion ? "new version's line" : "no new version")}", newVersion);
            if (newVersion)
            {
                Rect later = Box(w.AStrip.Line.Second, w), get = Box(w.AStrip.Line.First, w);
                Assert.True(Math.Abs(later.Top - get.Top) < 0.5 && get.Right <= later.Left, $"{percent}%: Later ({later}) is not just after Update ({get})");
            }
            w.Close();
        }
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryTextSizeIsWholeWithoutANotice(int percent, bool warning) => Sta.Run(() => OnTheSmallScreen(percent, warning, newVersion: false));

    /// <summary>In every state there is, at the largest text on the small screen, the state's buttons and the bar are whole and in view with nothing scrolled, and so is the headline.</summary>
    [Fact]
    public void EveryStatesButtonsAreInViewAtTheLargestText() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(225);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => SmallScreen);
        List<string> wrong = [];
        foreach (Design.MainMockState state in Design.MainMockState.All)
        {
            PjMain w = Design.RealMainPicturesTests.Built(state);
            ShowOnASmallScreen(w, BrandMode.Light);
            Rect frame = new(Frame(w).RenderSize), view = Box(w.AScroll, w);
            foreach (FrameworkElement part in new FrameworkElement[] { w.AAction, w.ASecond, w.ABar }.Where(p => p.IsVisible))
            {
                Rect box = Box(part, w);
                if (!frame.Contains(Inflate(box, -0.5)) || box.Top < view.Bottom - 0.5) { wrong.Add($"{state.Name}: {part.Name} at {box} in {frame}"); }
            }
            if (Box(w.AHero, w).Top + HeadlineLine(w) > view.Bottom + 0.5) { wrong.Add($"{state.Name}: the headline is out of view ({view})"); }
            w.Close();
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    });

    /// <summary>
    /// Learn more, opened in every state on the small screen: it starts at the top, a text that is longer than its room ends 16 above the first button, and the keyboard alone reaches its
    /// end and Show less again.
    /// </summary>
    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void LearnMoreStartsAtTheTopAndEndsClearOfTheButtonsAndTheKeyboardReachesAllOfIt(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => SmallScreen);
        int longer = 0;
        foreach (Design.MainMockState state in Design.MainMockState.All)
        {
            PjMain w = Design.RealMainPicturesTests.Built(state);
            ShowOnASmallScreen(w, BrandMode.Light);
            if (w.AHero.Details.Length == 0)
            {
                w.Close();
                continue;
            }
            w.AHero.IsOpen = true;
            Looks.Settle(w);
            Assert.Equal(0, w.AScroll.VerticalOffset);
            bool scrolls = ScrollAccess.NeedsScrolling(w.AScroll.ScrollableHeight);
            Assert.Equal(scrolls, ScrollAccess.GetFootShown(w.AScroll));
            if (scrolls)
            {
                longer++;
                double end = Box(w.AScroll, w).Top + w.AScroll.ViewportHeight;
                double button = new[] { w.AAction, w.ASecond }.Where(b => b.IsVisible).Select(b => Box(b, w).Top).DefaultIfEmpty(Box(w.ABar, w).Top).Min();
                Assert.True(button - end >= 15.5, $"{state.Name}: the text ends {button - end:0.#} above the button");
                Assert.True(ScrollAccess.GetMoreBelow(w.AScroll));

                LearnMoreLink less = Visuals(w.AHero).OfType<LearnMoreLink>().Single();
                UIElement[] stops = [.. Looks.TabStops(w).OfType<UIElement>()];
                Assert.Contains(w.AScroll, stops);
                Assert.Contains(less, stops);
                for (int i = 0; i < 40 && ScrollAccess.GetMoreBelow(w.AScroll); i++)
                {
                    PressPageDown(w.AScroll);
                    w.UpdateLayout();
                }
                Assert.False(ScrollAccess.GetMoreBelow(w.AScroll), $"{state.Name}: Page Down does not reach the end");
                Assert.True(Box(w.AHero, w).Bottom <= Box(w.AScroll, w).Top + w.AScroll.ViewportHeight + 1.5, $"{state.Name}: the last line is cut off");
                less.BringIntoView();   // as WPF does for what gets the keyboard
                w.UpdateLayout();
                Rect link = Box(less, w), view = Box(w.AScroll, w);
                Assert.True(link.Top >= view.Top - 0.5 && link.Bottom <= view.Bottom + 0.5, $"{state.Name}: Show less ({link}) stays out of view ({view})");
            }
            w.Close();
        }
        output.WriteLine($"{percent}%: {longer} states scroll");
        Assert.True(percent < 225 || longer > 0, "nothing scrolls, so this proves nothing");
    });

    private static void PressPageDown(UIElement target)
    {
        PresentationSource source = PresentationSource.FromVisual(target)!;
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.PageDown) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    /// <summary>With a new version's strip (PuddleJumper#21), which takes its room from the picture.</summary>
    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryTextSizeIsWholeWithANewVersion(int percent, bool warning) => Sta.Run(() => OnTheSmallScreen(percent, warning, newVersion: true));

    [Fact]
    public void TheWindowDrawnAt225And100InThreeThemes() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string folder = Design.Scenes.OutFolder ?? Path.Join(AppContext.BaseDirectory, "pictures");   // with the audit's pictures when they are asked for
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => SmallScreen);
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
            PjMain w = Busiest(warning: false);
            ShowOnASmallScreen(w, mode);   // in high contrast, the high contrast colours
            if (mode == BrandMode.HighContrast) { w.UpdateLayout(); }
            BitmapSource picture = Looks.Picture(w, 1, Design.Scenes.Backdrop(mode));
            Design.PictureChecks.AssertDrawnAndLegible(w, picture, $"text-{name}");
            Design.Scenes.SaveWindow(w, picture, Path.Join(folder, $"main-text-{name}.png"), Design.Scenes.Backdrop(mode));
            output.WriteLine($"{name}: {w.ActualWidth:0}x{w.ActualHeight:0}, written to {folder}");
            w.Close();
        }
    });
}
