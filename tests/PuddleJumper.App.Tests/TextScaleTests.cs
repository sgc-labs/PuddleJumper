// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Windows' Settings &gt; Accessibility &gt; Text size (issue #27), in Puddle Jumper's windows: every window's text, boxes and mark follow the setting, at
/// once, while the app runs. The setting itself (what is read, how it is held, the watcher) is the library's, tested in Sgc.Shell.Tests.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class TextScaleTests
{
    private static readonly PuddleJumper.Core.SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static PjMain ShownMain()
    {
        PjMain w = new();
        w.Apply(new PuddleJumper.Core.SnowflakeReading { State = PuddleJumper.Core.ProxyState.Running, ClientsNow = 3, NatType = "unrestricted", BrokerOk = true, BridgeOk = true, Version = "0.9.0" }, DateTimeOffset.Now);
        return w;
    }

    [Fact]
    public void WhenWindowsChangesTheSettingAWindowThatIsOpenFollowsWithoutBeingTouched() => Sta.Run(() =>
    {
        try
        {
            PjMain w = ShownMain();
            Looks.ShowOutOfSight(w);
            TextBlock headline = (TextBlock)w.AHero.Template.FindName("AHeadline", w.AHero);   // the hero draws its headline in its own template
            Assert.Equal(28, headline.FontSize);
            TextScale.Reader = () => 150;
            TextScale.Refresh();   // what Windows' message, or its registry key changing, does
            Assert.True(Sta.Until(() => Math.Abs(headline.FontSize - 42) < 0.01), "the headline did not follow: " + headline.FontSize);
            TextScale.Reader = () => 100;
            TextScale.Refresh();
            Assert.True(Sta.Until(() => Math.Abs(headline.FontSize - 28) < 0.01), "the headline did not come back: " + headline.FontSize);
            w.Close();
        }
        finally
        {
            TextScale.Reader = () => 100;
            TextScale.Refresh();
        }
    });

    [Fact]
    public void EveryTextOnEveryWindowIsTheSettingTimesItsDesignedSize() => Sta.Run(() =>
    {
        foreach ((string name, Func<Window> make) in AllWindows())
        {
            Window plain = make();
            List<double> designed = [.. Looks.Walk(plain).OfType<FrameworkElement>().Select(e => TextElementSize(e))];
            plain.Close();
            using (TextScale.Force(225))
            {
                Window big = make();
                List<double> now = [.. Looks.Walk(big).OfType<FrameworkElement>().Select(e => TextElementSize(e))];
                Assert.Equal(designed.Count, now.Count);
                for (int i = 0; i < now.Count; i++)
                {
                    Assert.True(Math.Abs(now[i] - (designed[i] * 2.25)) < 0.02, name + ": element " + i + " has text " + now[i] + " but " + (designed[i] * 2.25) + " was expected");
                }
                big.Close();
            }
        }
    });

    private static double TextElementSize(FrameworkElement e) => (double)e.GetValue(System.Windows.Documents.TextElement.FontSizeProperty);

    internal static IEnumerable<(string Name, Func<Window> Make)> AllWindows()
    {
        yield return ("Main", () => ShownMain());
        yield return ("Settings", () => new PjSettings(Now, 0));
        yield return ("About", () => new PjAbout(_ => null, System.IO.Path.GetTempPath(), () => true));
        yield return ("Progress", () => new ProgressWindow());
        yield return ("Question", () => new Sgc.Shell.ConfirmWindow(PuddleJumper.App.MainWindow.AppName, PuddleJumper.App.ConfirmWords.RemoveSharing));
        yield return ("Setup notice", () => new PuddleJumper.App.SetupNoticeWindow());
    }

    [Fact]
    public void TheTrayMenuFollowsTheSettingToo() => Sta.Run(() =>
    {
        using PuddleJumper.App.ShellTrayIcon tray = new();
        tray.SetMenu([new PuddleJumper.Core.TrayMenuItem("Open Puddle Jumper", PuddleJumper.Core.TrayCommand.Open), new PuddleJumper.Core.TrayMenuItem("Close Puddle Jumper", PuddleJumper.Core.TrayCommand.Exit)], _ => { });
        ContextMenu menu = tray.Menu!;
        Assert.Equal(PuddleJumper.App.ShellTrayIcon.MenuTextSize, menu.FontSize);   // 12 at 100%: what WPF gives a menu, so nothing changes for most people
        using (TextScale.Force(150)) { Assert.Equal(PuddleJumper.App.ShellTrayIcon.MenuTextSize * 1.5, menu.FontSize); }
        using (TextScale.Force(225)) { Assert.Equal(PuddleJumper.App.ShellTrayIcon.MenuTextSize * 2.25, menu.FontSize); }
    });

    // ---- windows grow ----

    [Theory]
    [InlineData(1920, 1032)]   // a big screen: the window grows as asked
    [InlineData(1024, 728)]    // a small one: it is held to 92% of the usable area, and still comes back to 580 (sgc-labs/Chappaai#257)
    public void AWindowGrowsWithTheTextButNeverPastTheScreenAndComesBack(double screenWidth, double screenHeight) => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, screenWidth, screenHeight));   // the answer does not depend on the PC the test runs on
        double most = screenWidth * 0.92;
        double tall = screenHeight * 0.92;
        PjMain plain = ShownMain();
        Assert.Equal(480, plain.Width);
        Assert.Equal(580, plain.Height);
        Assert.Equal(400, plain.MinHeight);
        plain.Close();

        using (TextScale.Force(225))
        {
            PjMain big = ShownMain();
            Assert.Equal(Math.Min(480 * 1.625, most), big.Width, 0.5);
            Assert.Equal(Math.Min(580 * 1.625, tall), big.Height, 0.5);
            Assert.Equal(Math.Min(400 * 1.625, most), big.MinWidth, 0.5);   // the narrowest it can be made grows with the text too, never past the screen
            Assert.True(big.MinHeight > 400);
            // and it follows a change while open
            using (TextScale.Force(100))
            {
                Assert.Equal(480, big.Width, 0.5);
                Assert.Equal(580, big.Height, 0.5);
                Assert.Equal(400, big.MinWidth, 0.5);
                Assert.Equal(400, big.MinHeight, 0.5);
            }
            Assert.Equal(Math.Min(580 * 1.625, tall), big.Height, 0.5);   // and bigger again
            big.Close();
        }
    });

    [Fact]
    public void ASettingsWindowIsWiderAtBiggerTextSoItsNumberBoxesFit() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            PjSettings w = new(Now, 0);
            Looks.ShowOutOfSight(w);
            Assert.True(w.Width > 460);
            Assert.Equal(171, w.APeople.Width);   // 76 wide at 100% (#124: wide enough for 999999 GB)
            w.Close();
        }
    });
}
