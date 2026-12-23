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
/// The main window at the size it opens at (its designed Width and Height, at 100% text), in every set of colours (sgc-labs/PuddleJumper#279): with the sharing
/// program blocked, the footer keeps its time, Check again and Open Windows Security on one row (at 480 wide the buttons went under the time). A person who made
/// the window smaller, or larger text, still gets the footer wrapped (DESIGN_SYSTEM.md section 5), which <see cref="MainWindowSmallestSizeTests"/> and the
/// 225% tests prove.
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
    public void WithTheProgramBlockedTheFooterKeepsToOneRow(BrandMode mode) => Sta.Run(() =>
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
            Assert.True(w.ACheckAgain.IsVisible && w.AAction.IsVisible, "the blocked footer's two buttons are not both shown");
            Assert.Equal("Open Windows Security", w.AAction.Content);
            FrameworkElement frame = (FrameworkElement)w.Content;
            Rect Box(FrameworkElement e) => e.TransformToAncestor(frame).TransformBounds(new Rect(e.RenderSize));
            Rect time = Box(w.AUpdated), again = Box(w.ACheckAgain), open = Box(w.AAction), footer = Box(w.AFooter);
            output.WriteLine($"blocked, {mode}: window {w.ActualWidth:0} wide, footer {footer.Width:0}; time {time.Width:0} at {time.Top:0}, Check again {again.Width:0} at {again.Top:0}, Open Windows Security {open.Width:0} at {open.Top:0}; {again.Left - time.Right:0} between the time and the buttons");
            Assert.True(Math.Abs(again.Top - open.Top) < 0.5, $"blocked, {mode}: the two buttons are on different rows");
            Assert.True(again.Top < time.Bottom && time.Top < again.Bottom, $"blocked, {mode}: the buttons went under the time ({time} and {again})");
            Assert.True(open.Right <= footer.Right + 0.5 && time.Left >= footer.Left - 0.5, $"blocked, {mode}: the footer row runs out of the footer");
        }
        finally { w.Close(); }
    });

    /// <summary>
    /// How tall what surrounds the main window's content may be (Windows' frame, and in high contrast the 2 wide edge) with the content still whole, sharing, at
    /// the designed size and 100% text, with no scroll bar. Windows draws the frame, and it differs between PCs: in high contrast the two come to 41.3 on a
    /// development PC and 43 on GitHub's build machine (Dec 2026). So the test adds this PC's own to the room it finds: that is the window's layout alone, and
    /// the same on every PC but for rounding. It is 45.3 now.
    /// </summary>
    private const double TallestFrame = 44;

    [Theory]
    [MemberData(nameof(Modes))]
    public void SharingFitsWithRoomToSpare(BrandMode mode) => Sta.Run(() =>
    {
        // high contrast draws a 2 wide edge round the window (DESIGN_SYSTEM.md section 12), which takes 4 off the height: before, it fitted there with nothing to spare (sgc-labs/PuddleJumper#290)
        using IDisposable size = TextScale.Force(100);
        using IDisposable look = PjLooks.Force(mode);
        PjMain w = new();
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, NatType = "unrestricted", BrokerOk = true, BridgeOk = true, Version = "0.9.0", DayConnections = 5, PeriodConnections = 41, DayKB = 350, PeriodKB = 4600 }, Taken);
            ShowAsDesigned(w, mode);
            Assert.Equal(w.Height, w.ActualHeight, 0.5);   // the designed size, not one a screen cut
            Assert.True(w.AFigures.IsVisible && w.AConnections.IsVisible && w.ALearn.IsVisible, "today's figure, Connections and Learn more are not all shown");
            double spare = w.AScroll.ViewportHeight - w.AScroll.ExtentHeight, frame = w.ActualHeight - ((FrameworkElement)w.Content).ActualHeight;
            output.WriteLine($"sharing, {mode}: the content is {w.AScroll.ExtentHeight:0.##} tall in a view {w.AScroll.ViewportHeight:0.##} tall, {spare:0.##} to spare in a frame {frame:0.##} tall");
            Assert.True(spare >= 0, $"sharing, {mode}: the content scrolls on this PC ({spare:0.##})");
            Assert.True(frame + spare >= TallestFrame - 0.01, $"sharing, {mode}: fits in a frame up to {frame + spare:0.##} tall, at least {TallestFrame} wanted (this PC's is {frame:0.##})");
        }
        finally { w.Close(); }
    });

    /// <summary>
    /// The note after an update takes no room from what the window says: in every state, at the designed size, a footer that is there is as tall with it as without
    /// and what scrolls is the same. On one row with the state's button (#266).
    /// </summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheUpdatedNoteAddsNoHeightInAnyState(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable look = PjLooks.Force(mode);
        int noted = 0;
        foreach (MainMockState state in MainMockState.All)
        {
            double[] footers = [0, 0], views = [0, 0], contents = [0, 0];
            for (int with = 0; with < 2; with++)
            {
                Assert.True(ReleaseVersion.TryParse("10.20.30", out ReleaseVersion? wide));   // wider than any version is likely to be
                ReleaseNews news = new(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = with == 1 ? wide : null, Added = WhatsNew.For("## [10.20.30] - 2030-01-01\n### Added\n- A line", wide!) };
                PjMain w = RealMainPicturesTests.Built(state, news);
                try
                {
                    ShowAsDesigned(w, mode);
                    Assert.Equal(w.Height, w.ActualHeight, 0.5);
                    (footers[with], views[with], contents[with]) = (w.AFooter.ActualHeight, w.AScroll.ViewportHeight, w.AScroll.ExtentHeight);
                    if (with == 0) { continue; }
                    Assert.Equal(state.Level != SummaryLevel.Problem, w.AChanged.IsVisible);
                    if (!w.AChanged.IsVisible) { continue; }
                    noted++;
                    Assert.False(w.AUpdated.IsVisible);
                    FrameworkElement frame = (FrameworkElement)w.Content;
                    Rect Box(FrameworkElement e) => e.TransformToAncestor(frame).TransformBounds(new Rect(e.RenderSize));
                    Rect said = Box(w.AChangedText), hide = Box(w.AChangedHide), action = Box(w.AAction);
                    Assert.True(hide.Top < said.Bottom && said.Top < hide.Bottom, $"{state.Name}, {mode}: Hide went under the line");
                    if (w.AAction.IsVisible) { Assert.True(hide.Right + 8 <= action.Left + 0.5 && action.Top < hide.Bottom && hide.Top < action.Bottom, $"{state.Name}, {mode}: the note and the button are not on one row ({hide} and {action})"); }
                }
                finally { w.Close(); }
            }
            if (footers[0] <= 0)
            {
                Assert.True(contents[1] <= views[1] + 0.5, $"{state.Name}, {mode}: scrolls with the note");   // a footer with nothing in it is not drawn; with the note it is, and what the window says still fits
                continue;
            }
            Assert.Equal(footers[0], footers[1], 0.5);
            Assert.Equal(views[0], views[1], 0.5);
            Assert.Equal(contents[0], contents[1], 0.5);
        }
        Assert.True(noted > 5, $"the note was shown in only {noted} states");
    });

    /// <summary>In the smallest window, and at the largest text, the note wraps with the footer's button and nothing of it is cut off.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void TheUpdatedNoteIsWholeInTheSmallestWindow(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        Assert.True(ReleaseVersion.TryParse("10.20.30", out ReleaseVersion? wide));
        ReleaseNews news = new(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = wide, Added = WhatsNew.For("## [10.20.30] - 2030-01-01\n### Added\n- A line", wide!) };
        PjMain w = RealMainPicturesTests.Built(MainMockState.Helping, news);
        try
        {
            (w.Width, w.Height) = (w.MinWidth, w.MinHeight);
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            FrameworkElement frame = (FrameworkElement)w.Content;
            foreach (FrameworkElement part in new FrameworkElement[] { w.AChangedText, w.AChangedOpen, w.AChangedHide, w.AAction })
            {
                Rect box = part.TransformToAncestor(frame).TransformBounds(new Rect(part.RenderSize));
                Assert.True(part.IsVisible && box.Left >= 0 && box.Right <= frame.ActualWidth + 0.5 && box.Bottom <= frame.ActualHeight + 0.5, $"{percent}%: {part.Name} is cut off ({box} in {frame.RenderSize})");
            }
            Assert.True(w.AScroll.ViewportHeight > 60, $"{percent}%: only {w.AScroll.ViewportHeight:0} left for what the window says");
        }
        finally { w.Close(); }
    });
}
