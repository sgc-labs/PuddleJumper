// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class TextScaleLayoutTests
{
    private const string LongLabel = "A label much longer than ours";

    private static PjMain ShownMain()
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        return w;
    }

    /// <summary>The busiest the main window gets: a warning with the retry time and a stricter network, a note from a button press in the place of the line, and Learn more open.</summary>
    private static PjMain ShownBusiestMain()
    {
        PjMain w = new();
        // the bridge (not the broker) not answering, with the time it tries again: that is the longest explanation there is (70 words, the retry time among them)
        w.Apply(Running with { ClientsNow = 0, BridgeOk = false, BridgeRetryAt = DateTimeOffset.Now.AddMinutes(20), NatType = "moderate", PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
        Assert.Contains("It tries again at about", w.ADetails.Text, StringComparison.Ordinal);   // the busiest one is the one laid out, not a shorter one
        w.Note(SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Start));   // the longest of the notes
        w.ALearn.IsExpanded = true;
        return w;
    }

    [Fact]
    public void FiguresStartInViewAtBiggestTextOnSmallScreen() => Sta.Run(() => PjLooks.Each(mode =>
    {
        // the emblem grows with the text, but not past one and a half times (it filled the window at 225% and pushed the figures out of sight)
        using IDisposable size = TextScale.Force(225);
        PjMain w = new();
        w.Apply(Running with { ClientsNow = 0, BrokerOk = false, PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
        PjLooks.Dress(w, mode);
        w.MaxHeight = 720;   // a 1366x768 screen's work area
        Looks.ShowOutOfSight(w);
        FrameworkElement emblem = (FrameworkElement)w.AHero.Template.FindName("AEmblem", w.AHero);
        Rect shown = emblem.TransformToAncestor(Frame(w)).TransformBounds(new Rect(emblem.RenderSize));
        Assert.True(shown.Height <= 104 * 1.5 + 0.5, "the emblem is " + shown.Height + " tall");
        ScrollViewer scroll = w.AScroll;
        double top = Box(w.AToday, w).Top - Box(scroll, w).Top;
        Assert.True(top < scroll.ViewportHeight - 100, "the figures start at " + top + " in a viewport " + scroll.ViewportHeight + " tall: at least 100 of them must show without scrolling");
        w.Close();
    }));

    // ---- the footer ----

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void FooterWrapsLongLabelsAtNarrowestWidth(int percent) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjMain w = ShownMain();
        PjLooks.Dress(w, mode);
        w.Width = w.MinWidth;   // the narrowest a person can make it (it grows with the text)
        string label = LongLabel + " and then some more words after that";   // more than one line at either text size, the narrowest width growing with the text
        w.AAction.Content = label;
        w.ASettings.Content = label;
        w.AAbout.Content = label;
        Looks.ShowOutOfSight(w);
        Assert.Equal(w.MinWidth, w.ActualWidth, 0.5);

        Rect action = Box(w.AAction, w), settings = Box(w.ASettings, w), about = Box(w.AAbout, w);
        double right = Frame(w).ActualWidth;
        foreach ((string name, Rect box) in new[] { ("action", action), ("settings", settings), ("about", about) })
        {
            Assert.True(box.Right <= right + 0.5, name + " runs off the window (" + box + ", edge " + right + ")");
            Assert.True(box.Bottom <= Frame(w).ActualHeight + 0.5, name + " is cut off at the bottom (" + box + ")");
        }
        Assert.False(action.IntersectsWith(settings) || action.IntersectsWith(about) || settings.IntersectsWith(about), "the buttons overlap: action " + action + ", settings " + settings + ", about " + about);
        // all the words are there: each button is as tall as its wrapped lines
        foreach (Button b in new[] { w.AAction, w.ASettings, w.AAbout })
        {
            TextBlock text = Visuals(b).OfType<TextBlock>().Single();
            Assert.True(text.ActualHeight > text.FontSize * 1.8, "'" + b.Name + "' did not wrap (" + text.ActualHeight + " tall)");
            Rect inner = Box(text, w), outer = Box(b, w);
            Assert.True(inner.Right <= outer.Right + 0.5 && inner.Bottom <= outer.Bottom + 0.5, b.Name + "'s words are cut off");
        }
        // the band's links are below its name, not beside it, and the footer's button is below the time, not beside it
        Rect title = Box(Visuals(w.AHeader).OfType<TextBlock>().First(t => t.Text == "Puddle Jumper"), w);
        Assert.True(settings.Top >= title.Bottom - 0.5 && about.Top >= title.Bottom - 0.5, "the band's links did not go below its name (" + title + ")");
        Assert.True(action.Top >= Box(w.AUpdated, w).Bottom - 0.5, "the button did not go below the time");
        w.Close();
    }));

    [Fact]
    public void WithRoomFooterAndHeaderLinksSitFlushOnOneLine() => Sta.Run(() => PjLooks.Each(mode =>
    {
        PjMain w = ShownMain();
        PjLooks.Dress(w, mode);
        Looks.ShowOutOfSight(w);   // 480 wide: room for all of it
        Rect action = Box(w.AAction, w), settings = Box(w.ASettings, w), about = Box(w.AAbout, w), updated = Box(w.AUpdated, w);
        // the footer: the time at the start, the button flush with the end of what the bar holds, on one line
        Border footer = Visuals(w).OfType<Border>().First(b => b.Child is EdgeRow);
        Rect bar = Box(footer, w);
        Assert.Equal(bar.Right - footer.Padding.Right, action.Right, 0.5);
        Assert.True(updated.Right < action.Left);
        Assert.True(Math.Abs((action.Top + action.Bottom - updated.Top - updated.Bottom) / 2) < action.Height, "the time and the button are not on one line");
        // the band: its links at the end, on the line of the name
        Rect title = Box(Visuals(w.AHeader).OfType<TextBlock>().First(t => t.Text == "Puddle Jumper"), w);
        Assert.Equal(settings.Bottom, about.Bottom, 0.5);
        Assert.True(settings.Right < about.Left);
        Assert.True(title.Right < settings.Left);
        Assert.Equal(Box(w.AHeader, w).Right - 16, about.Right, 1.0);   // the band keeps 16 at its end
        w.Close();
    }));

    private static void CheckMain(string where, double scale, BrandMode theme, double workWidth, double workHeight)
    {
        PjMain main = ShownMain();
        CheckNothingClipped(main, where + "Main", scale, theme, workWidth, workHeight);
        main.Close();

        PjMain busiest = ShownBusiestMain();
        CheckNothingClipped(busiest, where + "Main, a warning with everything open", scale, theme, workWidth, workHeight);
        busiest.Close();
    }
}
