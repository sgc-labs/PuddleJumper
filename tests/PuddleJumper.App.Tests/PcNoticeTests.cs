// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using PuddleJumper.App.Tests.Design;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests;

/// <summary>The notices about this PC in the main window: in the footer, in the time's place, with one link at most, and taking no room from what the window says.</summary>
[Collection("TextScale")]   // the text size is process-wide: these set it
public sealed class PcNoticeTests
{
    private static DateTimeOffset Taken => new(new DateTime(2026, 12, 2, 10, 42, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2, 10, 42, 0)));

    private static readonly SnowflakeReading Helping = new()
    {
        State = ProxyState.Running, ClientsNow = 3, NatType = "open", BrokerOk = true, BridgeOk = true,
        DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600, PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
    };

    private static readonly SnowflakeReading NoServer = Helping with { ClientsNow = 0, BrokerOk = false }, NoneReachUs = Helping with { ClientsNow = 0, UnopenedInARow = 8 };

    private static readonly PcState Off = new() { Firewall = FirewallOff.Off }, Another = new() { Firewall = FirewallOff.AnotherIsOn }, Offline = new() { Offline = true }, Blocked = new() { Blocked = new("A rule", "A rule") };

    /// <summary>A window on a PC in this state, as it shows the reading once it has looked at the PC.</summary>
    private static MainWindow On(PcState pc, SnowflakeReading reading, bool admin = true, ReleaseNews? news = null)
    {
        PcWatch watch = new(_ => pc);
        _ = watch.Look(true, Taken);
        watch.Looking!.Wait();
        MainWindow w = new(new ProxyStatus { Pc = watch, AccountCanApprove = admin }, news ?? new ReleaseNews()) { Clock = () => Taken };
        w.Apply(reading, Taken);
        return w;
    }

    private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void AFirewallThatIsOffIsSaidInTheTimesPlaceWithOneLink() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<UIElement> said = [];
        using IDisposable listening = LiveRegion.Watch(said);
        MainWindow w = On(Off, Helping);
        List<NoticeAction> opened = [];
        w.OpenPcSettings = opened.Add;
        try
        {
            Assert.Equal(("Helping 3 people", "Sharing is working."), (w.AHero.Headline, w.AHero.Line));
            Assert.DoesNotContain(w.APcText, said);   // not on screen yet
            Looks.ShowOutOfSight(w);
            Assert.True(w.APc.IsVisible && w.APcText.IsVisible && w.APcOpen.IsVisible);
            Assert.False(w.AUpdated.IsVisible || w.AChanged.IsVisible);
            Assert.Equal(("Windows Firewall is off.", "Open firewall settings"), (w.APcText.Text, w.APcOpen.Content));
            Assert.Equal("Stop sharing", w.AAction.Content);
            Assert.StartsWith(PcNotices.FirewallOffMore, w.ADetails.Text, StringComparison.Ordinal);
            Assert.True(Sta.Until(() => said.Contains(w.APcText)), "the notice was not said to a screen reader");
            w.Apply(Helping, Taken.AddSeconds(5));
            w.Hide();
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Assert.Single(said, e => ReferenceEquals(e, w.APcText));   // once
            Click(w.APcOpen);
            Assert.Equal([NoticeAction.FirewallSettings], opened);
        }
        finally { w.Close(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThereIsNoLinkWhereThereIsNothingToTurnOn(bool another) => Sta.Run(() =>
    {
        MainWindow w = On(another ? Another : Off, Helping, admin: another);   // another maker's firewall in charge, or an account that cannot change it
        try
        {
            Looks.ShowOutOfSight(w);
            Assert.True(w.APcText.IsVisible);
            Assert.False(w.APcOpen.IsVisible);
            Assert.Equal("Windows Firewall is off.", w.APcText.Text);
            Assert.StartsWith(another ? PcNotices.AnotherFirewallMore : PcNotices.FirewallOffMore, w.ADetails.Text, StringComparison.Ordinal);
        }
        finally { w.Close(); }
    });

    [Fact]
    public void OfflineAndBlockedAreTheHeadlineWithTheLinkAlone() => Sta.Run(() =>
    {
        foreach ((PcState pc, SnowflakeReading r, string headline, string link, NoticeAction opens) in new[]
        {
            (Offline, NoServer, "This PC is offline", "Open network settings", NoticeAction.NetworkSettings),
            (Blocked, NoServer, "Blocked by Windows Firewall", "Open firewall settings", NoticeAction.FirewallRules),
            (Blocked, NoneReachUs, "Blocked by Windows Firewall", "Open firewall settings", NoticeAction.FirewallRules),
        })
        {
            MainWindow w = On(pc, r);
            List<NoticeAction> opened = [];
            w.OpenPcSettings = opened.Add;
            try
            {
                Looks.ShowOutOfSight(w);
                Assert.Equal(headline, w.AHero.Headline);
                Assert.False(w.APcText.IsVisible || w.AUpdated.IsVisible);
                Assert.Equal(link, w.APcOpen.Content);
                Assert.Equal(pc != Offline, w.ALearn.IsVisible);
                Assert.Equal(pc == Offline ? string.Empty : NoticeRules.RulesHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.APcOpen));   // never "turn it on": it is on
                Click(w.APcOpen);
                Assert.Equal([opens], opened);
            }
            finally { w.Close(); }
        }
    });

    /// <summary>Once it is no longer true the time is back, and the keyboard goes from the link to About, never to Start or Stop.</summary>
    [Fact]
    public void ItGoesWhenItIsNoLongerTrue() => Sta.Run(() =>
    {
        PcState pc = Off;
        PcWatch watch = new(_ => pc);
        _ = watch.Look(false, Taken);
        watch.Looking!.Wait();
        DateTimeOffset now = Taken;
        MainWindow w = new(new ProxyStatus { Pc = watch }, new ReleaseNews()) { Clock = () => now, OpenPcSettings = _ => { } };
        w.Apply(Helping, now);
        try
        {
            Looks.ShowOutOfSight(w);
            Assert.True(w.APcOpen.Focus());
            pc = PcState.None;
            Click(w.APcOpen);
            w.Apply(Helping, now = now.AddSeconds(5));   // looked at again soon after the link was pressed, not half a minute later
            watch.Looking!.Wait();
            w.Apply(Helping, now = now.AddSeconds(5));
            Assert.False(w.APc.IsVisible);
            Assert.True(w.AUpdated.IsVisible);
            Assert.Same(w.AAbout, Looks.Focused(w));
            Assert.DoesNotContain("firewall", w.ADetails.Text.Replace("Your firewall may show", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
        }
        finally { w.Close(); }
    });

    /// <summary>The note after an update waits while there is a notice, and comes when that is gone.</summary>
    [Fact]
    public void TheUpdatedNoteWaits() => Sta.Run(() =>
    {
        Assert.True(ReleaseVersion.TryParse("0.9.3", out ReleaseVersion? v));
        ReleaseNews news = new(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = v, Added = WhatsNew.For("## [0.9.3] - 2030-01-01\n### Added\n- A line", v!) };
        MainWindow w = On(Off, Helping, news: news);
        try
        {
            Looks.ShowOutOfSight(w);
            Assert.True(w.APc.IsVisible);
            Assert.False(w.AChanged.IsVisible);
            w.Apply(Helping with { State = ProxyState.PausedByUser }, Taken);
            Assert.False(w.APc.IsVisible);
            Assert.True(w.AChanged.IsVisible);
        }
        finally { w.Close(); }
    });

    /// <summary>A notice with nothing to press may be true for good, so the note after an update comes first, and the notice when that is put away.</summary>
    [Fact]
    public void ANoticeWithNoLinkWaitsForTheUpdatedNote() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Assert.True(ReleaseVersion.TryParse("0.9.3", out ReleaseVersion? v));
        MainWindow w = On(Another, Helping, news: new(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = v, Added = WhatsNew.For("## [0.9.3] - 2030-01-01\n### Added\n- A line", v!) });
        try
        {
            Looks.ShowOutOfSight(w);
            Assert.True(w.AChanged.IsVisible);
            Assert.False(w.APc.IsVisible || w.AUpdated.IsVisible);
            Click(w.AChangedHide);
            Assert.False(w.AChanged.IsVisible || w.AUpdated.IsVisible);
            Assert.True(w.APc.IsVisible && w.AFooter.IsVisible);
        }
        finally { w.Close(); }
    });

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>At the designed size the footer is as tall with a notice as without, on one row with the button, and nothing scrolls that did not.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void ANoticeAddsNoHeight(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable look = PjLooks.Force(mode);
        foreach ((PcState pc, SnowflakeReading r) in new[] { (Off, Helping), (Another, Helping), (Off, NoServer), (Offline, NoServer), (Blocked, NoneReachUs) })
        {
            double[] footers = [0, 0], views = [0, 0], contents = [0, 0];
            for (int with = 0; with < 2; with++)
            {
                MainWindow w = On(with == 1 ? pc : PcState.None, r);
                try
                {
                    MainWindowDesignedSizeTests.ShowAsDesigned(w, mode);
                    (footers[with], views[with], contents[with]) = (w.AFooter.ActualHeight, w.AScroll.ViewportHeight, w.AScroll.ExtentHeight);
                    if (with == 0) { continue; }
                    FrameworkElement frame = (FrameworkElement)w.Content;
                    Rect Box(FrameworkElement e) => e.TransformToAncestor(frame).TransformBounds(new Rect(e.RenderSize));
                    FrameworkElement last = w.APcOpen.IsVisible ? w.APcOpen : w.APcText;
                    Rect notice = Box(last), action = Box(w.AAction);
                    Assert.True(notice.Right + 8 <= action.Left + 0.5 && action.Top < notice.Bottom && notice.Top < action.Bottom, $"{w.AHero.Headline}, {mode}: not on one row ({notice} and {action})");
                }
                finally { w.Close(); }
            }
            Assert.Equal(footers[0], footers[1], 0.5);
            Assert.Equal(views[0], views[1], 0.5);
            Assert.True(contents[1] <= Math.Max(contents[0], views[1]) + 0.5, $"{r.BrokerOk}, {mode}: the window scrolls with the notice ({contents[1]} in {views[1]})");
        }
    });

    /// <summary>In the smallest window, and at the largest text, all of it is there.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void ANoticeIsWholeInTheSmallestWindow(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        MainWindow w = On(Off, Helping);
        try
        {
            (w.Width, w.Height) = (w.MinWidth, w.MinHeight);
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            FrameworkElement frame = (FrameworkElement)w.Content;
            foreach (FrameworkElement part in new FrameworkElement[] { w.APcText, w.APcOpen, w.AAction })
            {
                Rect box = part.TransformToAncestor(frame).TransformBounds(new Rect(part.RenderSize));
                Assert.True(part.IsVisible && box.Left >= 0 && box.Right <= frame.ActualWidth + 0.5 && box.Bottom <= frame.ActualHeight + 0.5, $"{percent}%: {part.Name} is cut off ({box} in {frame.RenderSize})");
            }
            Assert.True(w.AScroll.ViewportHeight > 60, $"{percent}%: only {w.AScroll.ViewportHeight:0} left for what the window says");
        }
        finally { w.Close(); }
    });
}
