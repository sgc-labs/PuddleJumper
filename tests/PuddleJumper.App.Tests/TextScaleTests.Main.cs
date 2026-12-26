// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using Sgc.Shell.Design;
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
            StatusHero statement = (StatusHero)w.AHero.Statement!;
            TextBlock headline = (TextBlock)statement.Template.FindName("AHeadline", statement);   // the statement draws its headline in its own template
            double plain = headline.FontSize;
            Assert.Equal(28, plain);
            TextScale.Reader = () => 150;
            TextScale.Refresh();   // what Windows' message, or its registry key changing, does
            Assert.True(Sta.Until(() => Math.Abs(headline.FontSize - (plain * 1.5)) < 0.01), "the headline did not follow: " + headline.FontSize);
            TextScale.Reader = () => 100;
            TextScale.Refresh();
            Assert.True(Sta.Until(() => Math.Abs(headline.FontSize - plain) < 0.01), "the headline did not come back: " + headline.FontSize);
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
    [InlineData(1024, 600)]    // a small one: it is held to 92% of the usable area, and still comes back to 376
    public void AWindowGrowsWithTheTextButNeverPastTheScreenAndComesBack(double screenWidth, double screenHeight) => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, screenWidth, screenHeight));   // the answer does not depend on the PC the test runs on
        double tall = screenHeight * 0.92;
        PjMain plain = ShownMain();
        Assert.Equal(420, plain.Width, 0.5);   // the designed size
        Assert.Equal(376, plain.Height, 0.5);
        plain.Close();

        using (TextScale.Force(225))
        {
            PjMain big = ShownMain();
            double wide = big.Width;
            Assert.InRange(wide, 420 * 1.45, (screenWidth * 0.92) + 0.5);
            Assert.Equal(Math.Min(376 * 1.625, tall), big.Height, 0.5);
            // and it follows a change while open
            using (TextScale.Force(100))
            {
                Assert.Equal(420, big.Width, 0.5);
                Assert.Equal(376, big.Height, 0.5);
            }
            Assert.Equal(wide, big.Width, 0.5);   // and bigger again
            Assert.Equal(Math.Min(376 * 1.625, tall), big.Height, 0.5);
            big.Close();
        }
    });
}
