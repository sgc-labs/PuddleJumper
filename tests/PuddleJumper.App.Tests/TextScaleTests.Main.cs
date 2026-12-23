// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class TextScaleTests
{
    private static PjMain ShownMain()
    {
        PjMain w = new();
        w.Apply(new PuddleJumper.Core.SnowflakeReading { State = PuddleJumper.Core.ProxyState.Running, ClientsNow = 3, NatType = "unrestricted", BrokerOk = true, BridgeOk = true, Version = "0.9.0" }, DateTimeOffset.Now);
        return w;
    }

    [Fact]
    public void AnUntouchedOpenWindowFollowsTheSettingAndBack() => Sta.Run(() =>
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

    // ---- windows grow ----

    [Theory]
    [InlineData(1920, 1032)]   // a big screen: the window grows as asked
    [InlineData(1024, 728)]    // a small one: it is held to 92% of the usable area, and still comes back to 580
    public void AWindowGrowsWithTheTextButNeverPastTheScreenAndComesBack(double screenWidth, double screenHeight) => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, screenWidth, screenHeight));   // the answer does not depend on the PC the test runs on
        double most = screenWidth * 0.92;
        double tall = screenHeight * 0.92;
        PjMain plain = ShownMain();
        Assert.Equal(512, plain.Width, 0.5);   // the designed size (PuddleJumper#279), held to the screen
        Assert.Equal(580, plain.Height, 0.5);
        Assert.Equal(400, plain.MinHeight);
        plain.Close();

        using (TextScale.Force(225))
        {
            PjMain big = ShownMain();
            Assert.Equal(Math.Min(512 * 1.625, most), big.Width, 0.5);
            Assert.Equal(Math.Min(580 * 1.625, tall), big.Height, 0.5);
            Assert.Equal(Math.Min(400 * 1.625, most), big.MinWidth, 0.5);   // the narrowest it can be made grows with the text too, never past the screen
            Assert.True(big.MinHeight > 400);
            // and it follows a change while open
            using (TextScale.Force(100))
            {
                Assert.Equal(512, big.Width, 0.5);
                Assert.Equal(580, big.Height, 0.5);
                Assert.Equal(400, big.MinWidth, 0.5);
                Assert.Equal(400, big.MinHeight, 0.5);
            }
            Assert.Equal(Math.Min(580 * 1.625, tall), big.Height, 0.5);   // and bigger again
            big.Close();
        }
    });
}
