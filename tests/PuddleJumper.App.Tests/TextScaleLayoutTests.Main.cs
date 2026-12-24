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
        Assert.Contains("It tries again at about", w.AHero.Details, StringComparison.Ordinal);   // the busiest one is the one laid out, not a shorter one
        w.Note(SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Start));   // the longest of the notes
        w.AHero.IsOpen = true;
        return w;
    }

    [Fact]
    public void AtTheBiggestTextOnASmallScreenThePictureGivesWayBeforeTheWords() => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(225);
        PjMain w = new();
        w.Apply(Running with { ClientsNow = 0, BrokerOk = false, PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
        PjLooks.Dress(w, mode);
        w.MaxHeight = 720;   // a 1366x768 screen's work area
        Looks.ShowOutOfSight(w);
        double hidden = w.AScroll.ScrollableHeight;
        Assert.True(hidden < 0.5 || w.APicture.ActualHeight <= 46.5, $"{hidden:0} of the words are out of view beside a picture {w.APicture.ActualHeight:0} high");
        TextBlock headline = Visuals(w.AHero).OfType<TextBlock>().First(t => t.Name == "AHeadline");
        Assert.True(Box(headline, w).Bottom <= Box(w.AScroll, w).Bottom + 0.5, "the headline is not in view");
        w.Close();
    }));

    // ---- the buttons and the bar ----

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void LongLabelsWrapAndNothingOverlaps(int percent) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjMain w = ShownMain();
        PjLooks.Dress(w, mode);
        string label = LongLabel + " and then some more words after that";   // more than one line at either text size
        w.AAction.Content = label;
        Looks.ShowOutOfSight(w);
        Rect action = Box(w.AAction, w);
        Rect[] all = [action, Box(w.AFigure, w), Box(w.ASettings, w), Box(w.AAbout, w)];
        Rect frame = new(Frame(w).RenderSize);
        for (int i = 0; i < all.Length; i++)
        {
            Assert.True(all[i].Left >= -0.5 && all[i].Right <= frame.Right + 0.5 && all[i].Bottom <= frame.Bottom + 0.5, $"button {i} runs off the window ({all[i]} in {frame})");
            for (int j = 0; j < i; j++) { Assert.False(all[i].IntersectsWith(all[j]), $"buttons {j} and {i} overlap: {all[j]}, {all[i]}"); }
        }
        TextBlock text = Visuals(w.AAction).OfType<TextBlock>().Single();
        Assert.True(text.ActualHeight > text.FontSize * 1.8, "the button did not wrap (" + text.ActualHeight + " tall)");   // all the words are there: it is as tall as its lines
        Rect inner = Box(text, w);
        Assert.True(inner.Right <= action.Right + 0.5 && inner.Bottom <= action.Bottom + 0.5, "the button's words are cut off");
        w.Close();
    }));

    [Fact]
    public void WithRoomTheBarIsOneRowUnderAButtonAsWideAsTheWindow() => Sta.Run(() => PjLooks.Each(mode =>
    {
        PjMain w = ShownMain();
        PjLooks.Dress(w, mode);
        Looks.ShowOutOfSight(w);
        Rect action = Box(w.AAction, w), figure = Box(w.AFigure, w), settings = Box(w.ASettings, w), about = Box(w.AAbout, w);
        double middle = settings.Top + (settings.Height / 2);
        Assert.True(figure.Right < settings.Left && settings.Right < about.Left, $"the bar is not in its order: {figure}, {settings}, {about}");
        Assert.True(middle > figure.Top && middle < figure.Bottom && middle > about.Top && middle < about.Bottom, $"the bar is not one row: {figure}, {settings}, {about}");
        Assert.True(action.Bottom < figure.Top, "the button is not over the bar");
        Assert.Equal(Frame(w).ActualWidth - w.BorderThickness.Right - 28, action.Right, 0.5);   // the window's margin, inside the edge that high contrast draws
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
