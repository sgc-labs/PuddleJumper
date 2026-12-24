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
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Bigger text (150 and 225 percent), on screens at 100, 150 and 200 percent scaling: no window clips anything, whatever the
/// combination; the main window's footer wraps at its narrowest with labels far longer than ours; and the program says it is per-monitor DPI aware (one shared manifest).
/// </summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed partial class TextScaleLayoutTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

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
    };

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (DependencyObject inner in Visuals(VisualTreeHelper.GetChild(root, i))) { yield return inner; }
        }
    }

    /// <summary>All the window draws, the family's title bar with it: that one stands beside the content, not in it.</summary>
    private static FrameworkElement Frame(Window w) => (FrameworkElement)VisualTreeHelper.GetChild(w, 0);

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor(Frame(w)).TransformBounds(new Rect(e.RenderSize));

    private static bool InsideScroller(DependencyObject e)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is ScrollViewer) { return true; }
        }
        return false;
    }

    /// <summary>Shows the window on a screen of that size and scale, and checks nothing is clipped, drawn off the window or left out.</summary>
    private static void CheckNothingClipped(Window w, string where, double scale, BrandMode theme, double workWidth, double workHeight)
    {
        PjLooks.Dress(w, theme);
        // the screen is made up (a work area that holds the place the window is shown at), and the window is held to it by the rule that holds it in the app; a MaxHeight set here to the screen's
        // height would be the same number as the real screen's on a runner whose usable height is 720, and the rule would then take it for its own and raise it
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, workWidth, workHeight));
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);   // after it is shown: before, only the window itself took the scale
        Size client = Frame(w).RenderSize;
        Assert.True(w.ActualHeight <= workHeight + 0.5, where + ": the window is " + w.ActualHeight + " tall on a screen " + workHeight + " tall");
        Assert.True(w.ActualWidth <= workWidth + 0.5, where + ": the window is " + w.ActualWidth + " wide on a screen " + workWidth + " wide");

        foreach (FrameworkElement e in Visuals(w).OfType<FrameworkElement>().Where(e => e.IsVisible && e is TextBlock or ButtonBase or TextBox))
        {
            Rect box = Box(e, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5, where + ": " + e.GetType().Name + " " + e.Name + " runs off the side (" + box + " in " + client + ")");
            if (!InsideScroller(e))
            {
                Assert.True(box.Top >= -0.5 && box.Bottom <= client.Height + 0.5, where + ": " + e.GetType().Name + " " + e.Name + " is cut off at the bottom (" + box + " in " + client + ")");
            }
        }

        // the words inside a button are inside the button
        foreach (ButtonBase b in Visuals(w).OfType<ButtonBase>().Where(b => b.IsVisible))
        {
            Rect outer = Box(b, w);
            foreach (TextBlock t in Visuals(b).OfType<TextBlock>().Where(t => t.IsVisible && t.AllText().Length > 0))
            {
                Rect inner = Box(t, w);
                Assert.True(inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Top >= outer.Top - 0.5 && inner.Bottom <= outer.Bottom + 0.5,
                    where + ": '" + t.Text + "' is cut off by its button (" + inner + " in " + outer + ")");
            }
        }

        // a sentence that wraps has all its lines, and a scrolling area is on the keyboard's way exactly when it scrolls
        foreach (TextBlock t in Visuals(w).OfType<TextBlock>().Where(t => t.IsVisible && t.TextWrapping == TextWrapping.Wrap && t.AllText().Length > 0))
        {
            Assert.True(t.ActualHeight >= t.FontSize, where + ": '" + t.Text + "' has no room");
        }
        foreach (ScrollViewer s in Visuals(w).OfType<ScrollViewer>().Where(s => s.Name == "AScroll"))
        {
            // the window's own rule: an overhang of a unit or less is not scrolling (ScrollAccess)
            Assert.True(ScrollAccess.NeedsScrolling(s.ScrollableHeight) == s.IsTabStop,
                where + ": " + s.Name + " has ScrollableHeight " + s.ScrollableHeight + " and IsTabStop " + s.IsTabStop + ", against ScrollAccess.NeedsScrolling");
        }

        // and it is really drawn: not a blank window
        Looks.Pixels px = new(Looks.Picture(w, scale, Design.Scenes.Backdrop(theme)));
        Assert.True(px.NotBackground(Design.Scenes.Backdrop(theme), 0, 0, px.Width, px.Height) > 200, where + ": nothing is drawn");
    }

    /// <summary>The work areas of three real screens: 1366x768 at 100%, 1920x1080 at 150%, 2560x1440 at 200% (the taskbar taken off).</summary>
    public static TheoryData<int, double, double, double> Combinations()
    {
        TheoryData<int, double, double, double> data = new();
        foreach (int percent in new[] { 100, 150, 225 })
        {
            data.Add(percent, 1.0, 1366, 720);
            data.Add(percent, 1.5, 1920 / 1.5, 1032 / 1.5);
            data.Add(percent, 2.0, 2560 / 2.0, 1392 / 2.0);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out (lib\sgc-shared\docs\review-checklist.md)
    public void NoWindowClipsAnythingAtThatTextSizeOnThatScreen(int percent, double scale, double workWidth, double workHeight) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        foreach (BrandMode theme in PjLooks.All)
        {
            using IDisposable look = PjLooks.Force(theme);
            string where = percent + "% text at " + (int)(scale * 100) + "% scaling, " + theme + ": ";
            CheckMain(where, scale, theme, workWidth, workHeight);
            CheckConnections(where, scale, theme, workWidth, workHeight);
            CheckSettings(where, scale, theme, workWidth, workHeight);
            CheckAbout(where, scale, theme, workWidth, workHeight);
            CheckDialogs(where, scale, theme, workWidth, workHeight);
        }
    });

    // ---- high contrast: what a real switch showed ----

    [Fact]
    public void HighContrastPausedRingIsSolidTextColour() => Sta.Run(() =>
    {
        // A real switch to Windows' high contrast (RealDesktopTests, 2 December 2026) showed the ring, one line 1.15 pixels wide, as dim
        // grey at 16 and 20 pixels. Now it is wide enough for whole pixels of the text colour.
        Color text = Colors.White, window = Color.FromRgb(0x20, 0x20, 0x20);
        foreach (int size in SmallSizes)
        {
            BitmapSource icon = PuddleJumper.App.TrayIconImage.Render(SummaryLevel.Paused, new TrayLook(false, true, text, window, size));
            byte[] bytes = new byte[size * size * 4];
            icon.CopyPixels(bytes, size * 4, 0);
            int solid = 0;
            for (int i = 0; i < bytes.Length; i += 4)
            {
                if (bytes[i + 3] == 255 && bytes[i + 2] == text.R && bytes[i + 1] == text.G && bytes[i] == text.B) { solid++; }
            }
            // the mark of the program is solid text colour too, so count only the badge's own corner
            int badge = 0;
            for (int y = size / 2; y < size; y++)
            {
                for (int x = size / 2; x < size; x++)
                {
                    int i = ((y * size) + x) * 4;
                    if (bytes[i + 3] == 255 && bytes[i + 2] == text.R && bytes[i + 1] == text.G && bytes[i] == text.B) { badge++; }
                }
            }
            Assert.True(badge >= 8, size + " px: only " + badge + " pixels of the ring are the text colour in full (" + solid + " in the whole icon)");
        }
    });

    // ---- per-monitor DPI ----

    [Fact]
    public void ProgramDeclaresPerMonitorDpiV2() => ProgramManifest.AssertDeclaresPerMonitorDpiAwarenessVersionTwo("PuddleJumper.App");

    [Fact]
    public void TheProgramStillRunsAsTheUserWhoStartsIt() => ProgramManifest.AssertRunsAsTheUserWhoStartsIt("PuddleJumper.App");

    [Fact]
    public void TheProgramUsesTheSharedManifestFile() => ProgramManifest.AssertUsesTheSharedManifestFile("PuddleJumper.App");

    // the setup window ships its .NET Framework 4.8 build, where Windows tells the program its version only when its manifest names Windows 10:
    // without it, BrandTitleBar would see Windows 8 and leave the title bar light. One unconditional manifest, the shared one, for both builds
    [Fact]
    public void TheSetupWindowUsesTheSharedManifestFile() => ProgramManifest.AssertUsesTheSharedManifestFile("PuddleJumper.Setup");
}
