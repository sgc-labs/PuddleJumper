// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;
using PuddleJumper.App.Tests.Design;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;
using PjMain = PuddleJumper.App.MainWindow;
using ReleaseVersion = Sgc.Core.ReleaseVersion;
using SummaryLevel = Sgc.Core.SummaryLevel;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The main window at the size it opens at (420 by 376, at 100% text), in every set of colours: in every state, with a notice and without, nothing scrolls, the picture is there,
/// two buttons stand on one row, and the button and the bar are where they always are. At larger text the window grows with it, and <see cref="MainWindowTextSizeTests"/> holds that.
/// </summary>
[Trait("Screen", "Size")]   // run again with the small screen of GitHub's machine emulated (tests/check.ps1), where they must still get the size they ask for
[Collection("TextScale")]   // the text size is process-wide: these draw at 100%, so never beside a test that sets another size
public sealed class MainWindowDesignedSizeTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 10, 42, 0, TimeSpan.Zero);

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>Shows the window out of sight at its designed size, in a set of colours.</summary>
    internal static void ShowAsDesigned(Window w, BrandMode mode)
    {
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        else
        {
            Looks.UseFluent(w, mode == BrandMode.Light ? Looks.Theme.Light : Looks.Theme.Dark);
        }
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void WithTheProgramBlockedItsTwoButtonsStandOnOneRow(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable theme = BrandTheme.Force(mode);
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        ProxyStatus status = MainMockState.WithoutReading(MainMockState.ProgramBlocked.Name)!;
        PjMain w = new(status);
        try
        {
            w.ApplyView(status.Show(null, Taken));
            ShowAsDesigned(w, mode);
            Assert.Equal(w.Width, w.ActualWidth, 0.5);   // the designed size, not one a screen cut
            Assert.True(w.ASecond.IsVisible && w.AAction.IsVisible, "the blocked window's two buttons are not both shown");
            Assert.Equal(("Check again", "Open Windows Security"), (w.ASecond.Content, w.AAction.Content));
            FrameworkElement frame = (FrameworkElement)w.Content;
            Rect Box(FrameworkElement e) => e.TransformToAncestor(frame).TransformBounds(new Rect(e.RenderSize));
            Rect again = Box(w.ASecond), open = Box(w.AAction);
            output.WriteLine($"blocked, {mode}: window {w.ActualWidth:0} wide; Check again {again}, Open Windows Security {open}");
            Assert.True(Math.Abs(again.Top - open.Top) < 0.5, $"blocked, {mode}: the two buttons are on different rows");
            Assert.Equal(8, open.Left - again.Right, 0.5);
            Assert.True(again.Left >= 27.5 && open.Right <= frame.ActualWidth - 27.5, $"blocked, {mode}: the buttons run out of the window's margins");
        }
        finally { w.Close(); }
    });

    /// <summary>
    /// In every state, with the widest notice there can be and without one: nothing scrolls, the picture is at least as high as its least, and the statement, the button and the
    /// bar end where they end without the notice (PuddleJumper#266).
    /// </summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void EveryStateFitsWithTheUpdatedNoteAndWithout(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable look = PjLooks.Force(mode);
        int noted = 0;
        foreach (MainMockState state in MainMockState.All)
        {
            double[] words = [0, 0], buttons = [0, 0], bars = [0, 0];
            for (int with = 0; with < 2; with++)
            {
                Assert.True(ReleaseVersion.TryParse("10.20.30", out ReleaseVersion? wide));   // wider than any version is likely to be
                ReleaseNews news = new(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = with == 1 ? wide : null, Added = WhatsNew.For("## [10.20.30] - 2030-01-01\n### Added\n- A line", wide!) };
                PjMain w = RealMainPicturesTests.Built(state, news);
                try
                {
                    ShowAsDesigned(w, mode);
                    Assert.Equal((w.Width, w.Height), (Math.Round(w.ActualWidth), Math.Round(w.ActualHeight)));   // the designed size, not one a screen cut
                    FrameworkElement frame = (FrameworkElement)w.Content;
                    Rect Box(FrameworkElement e) => e.TransformToAncestor(frame).TransformBounds(new Rect(e.RenderSize));
                    string where = $"{state.Name}, {mode}, {(with == 1 ? "with" : "without")} the note";
                    output.WriteLine($"{where}: the picture is {w.APicture.ActualHeight:0.#} high");
                    Assert.True(w.AScroll.ScrollableHeight < 0.5, $"{where}: scrolls by {w.AScroll.ScrollableHeight:0.##}");
                    Assert.True(w.APicture.ActualHeight >= 46, $"{where}: {w.APicture.ActualHeight:0.#} left for the picture");
                    (words[with], buttons[with], bars[with]) = (Box(w.AHero).Bottom, Box(w.AButtons).Bottom, Box(w.ABar).Top);
                    if (with == 0) { continue; }
                    Assert.Equal(state.Level != SummaryLevel.Problem, w.ShowsUpdated());
                    if (!w.ShowsUpdated()) { continue; }
                    noted++;
                    Rect said = Box(w.AStrip.Line.Text), hide = Box(w.AStrip.Line.Second);
                    Assert.True(hide.Top < said.Bottom && said.Top < hide.Bottom, $"{where}: Hide went under the words");
                }
                finally { w.Close(); }
            }
            Assert.Equal(words[0], words[1], 0.5);
            Assert.Equal(buttons[0], buttons[1], 0.5);
            Assert.Equal(bars[0], bars[1], 0.5);
        }
        Assert.True(noted > 5, $"the note was shown in only {noted} states");
    });
}
