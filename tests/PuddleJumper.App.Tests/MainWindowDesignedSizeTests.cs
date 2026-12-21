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

namespace PuddleJumper.App.Tests;

/// <summary>
/// The main window at the size it opens at (its designed Width and Height, at 100% text), in every set of colours (sgc-labs/PuddleJumper#279): with the sharing
/// program blocked, the footer keeps its time, Check again and Open Windows Security on one row (at 480 wide the buttons went under the time). A person who made
/// the window smaller, or larger text, still gets the footer wrapped (DESIGN_SYSTEM.md section 5), which <see cref="MainWindowSmallestSizeTests"/> and the
/// 225% tests prove.
/// </summary>
[Collection("TextScale")]   // the text size is process-wide: these draw at 100%, so never beside a test that sets another size
public sealed class MainWindowDesignedSizeTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 10, 42, 0, TimeSpan.Zero);

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>Shows the window out of sight at its designed size, in a set of colours.</summary>
    private static void ShowAsDesigned(PjMain w, BrandMode mode)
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
        ProxyStatus status = MainMockState.WithoutProgram(MainMockState.ProgramBlocked.Name)!;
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

    /// <summary>The room the main window keeps under its content, sharing, at its designed size and 100% text: a window frame a few units taller than this PC's still shows it whole, with no scroll bar.</summary>
    private const double Spare = 4;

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
            Assert.True(w.AFigures.IsVisible && w.ALearn.IsVisible, "the two figures and Learn more are not both shown");
            double spare = w.AScroll.ViewportHeight - w.AScroll.ExtentHeight;
            output.WriteLine($"sharing, {mode}: the content is {w.AScroll.ExtentHeight:0.##} tall in a view {w.AScroll.ViewportHeight:0.##} tall, {spare:0.##} to spare");
            Assert.True(spare >= Spare - 0.01, $"sharing, {mode}: only {spare:0.##} to spare under the content, at least {Spare} wanted");
        }
        finally { w.Close(); }
    });
}
