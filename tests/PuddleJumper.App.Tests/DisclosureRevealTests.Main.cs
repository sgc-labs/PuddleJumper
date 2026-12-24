// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureRevealTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void MainWindowLearnMoreShowsItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        foreach (double screenHeight in ScreenHeights)
        {
            PjMain w = new();
            // the longest explanation there is
            w.Apply(Running with { ClientsNow = 0, BridgeOk = false, BridgeRetryAt = DateTimeOffset.Now.AddMinutes(20), NatType = "moderate", PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
            PjLooks.Dress(w, theme);
            w.MaxHeight = screenHeight;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            // the text opens in the picture's room; what does not fit there is reached by scrolling, and the link that closes it stays in view
            string where = $"Main, {percent}% text, {theme}, keyboard on the link {keyboardOnHeader}, window {w.ActualHeight:0}";
            System.Windows.Controls.Button more = (System.Windows.Controls.Button)w.AHero.Template.FindName("AMore", w.AHero);
            FrameworkElement text = (FrameworkElement)w.AHero.Template.FindName("ADetails", w.AHero);
            if (keyboardOnHeader) { Assert.True(more.Focus()); }
            more.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Looks.Settle(w);
            Assert.True(text.IsVisible && w.AHero.IsOpen, where + ": it did not open");
            Assert.Equal(0, w.APicture.ActualHeight);
            Rect view = Looks.Viewport(w.AScroll), link = Looks.Placed(more, w.AScroll), words = Looks.Placed(text, w.AScroll);
            Assert.True(link.Top >= view.Top - 0.5 && link.Bottom <= view.Bottom + 0.5, $"{where}: the link that closes it is out of view ({link} in {view})");
            Assert.True(words.Top + 20 <= view.Bottom, $"{where}: nothing of the text is in view ({words} in {view})");
            w.AScroll.ScrollToEnd();
            Looks.Settle(w);
            Assert.True(Looks.Placed(text, w.AScroll).Bottom <= Looks.Viewport(w.AScroll).Bottom + 0.5, where + ": its end cannot be reached");
            w.Close();
        }
    });
}
