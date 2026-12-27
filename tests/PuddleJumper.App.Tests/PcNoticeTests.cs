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

    /// <summary>What is wrong with the PC stands before a download page that did not open; Learn more then names the version, not the press.</summary>
    [Fact]
    public void AFailedDownloadPageStandsBehindAFirewallThatIsOff() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.PageOnly);
        using ReleaseNews news = new(update.Update);
        PcState pc = new();
        PcWatch watch = new(_ => pc);
        MainWindow w = new(new ProxyStatus { Pc = watch }, news) { Clock = () => Taken, OpenDownloadPage = () => throw new InvalidOperationException("no browser") };
        void See(PcState now, int minutes, SnowflakeReading? reading = null)
        {
            pc = now;
            _ = watch.Look(true, Taken.AddMinutes(minutes));
            watch.Looking?.Wait();
            w.Apply(reading ?? Helping, Taken.AddMinutes(minutes));
        }
        void Press(Button link)
        {
            PjUpdates.Settle();
            Click(link);
        }
        try
        {
            See(new(), 0);
            Press(w.AStrip.Line.First);
            Assert.Equal("The download page did not open.", w.Notice());
            See(Off, 1);
            Assert.Equal("Windows Firewall is off.", w.Notice());
            Assert.EndsWith("Version 0.9.1 is out. " + MainWindow.FromAbout, w.AHero.Details, StringComparison.Ordinal);
            See(Blocked, 2, NoneReachUs);
            Assert.Equal(string.Empty, w.Notice());
            Assert.EndsWith("Version 0.9.1 is out. " + MainWindow.FromAbout, w.AHero.Details, StringComparison.Ordinal);
            See(new(), 3);
            Assert.Equal("The download page did not open.", w.Notice());
            Press(w.AStrip.Line.First);
            Assert.Equal("The download page did not open.", w.Notice());
            Press(w.AStrip.Line.Second);
            Assert.Equal(string.Empty, w.Notice());
        }
        finally { w.Close(); }
    });

    [Fact]
    public void AFirewallThatIsOffIsSaidInTheStripWithOneLink() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<UIElement> said = [];
        using IDisposable listening = LiveRegion.Watch(said);
        MainWindow w = On(Off, Helping);
        List<NoticeAction> opened = [];
        w.OpenPcSettings = page => { opened.Add(page); return Task.FromResult(true); };
        try
        {
            Assert.Equal(("Helping 3 people now", "Sharing is working."), (w.AHero.Headline, w.AHero.Line));
            Assert.DoesNotContain(w.AStrip.Line.Text, said);   // not on screen yet
            Looks.ShowOutOfSight(w);
            Assert.True(w.AStrip.Line.Text.IsVisible && w.AStrip.Line.First.IsVisible);
            Assert.False(w.AStrip.Line.Second.IsVisible);   // no way to put it away: it goes when the firewall is on
            Assert.Equal(("Windows Firewall is off.", "Open firewall settings"), (w.Notice(), w.AStrip.Line.First.Content));
            Assert.Equal("Open firewall settings", System.Windows.Automation.AutomationProperties.GetName(w.AStrip.Line.First));
            Assert.Equal("Stop sharing", w.AAction.Content);
            Assert.StartsWith(PcNotices.FirewallOffMore, w.AHero.Details, StringComparison.Ordinal);
            Assert.True(Sta.Until(() => said.Contains(w.AStrip.Line.Text)), "the notice was not said to a screen reader");
            w.Apply(Helping, Taken.AddSeconds(5));
            w.Hide();
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Assert.Single(said, e => ReferenceEquals(e, w.AStrip.Line.Text));   // once
            Click(w.AStrip.Line.First);
            Assert.Equal([NoticeAction.FirewallSettings], opened);
        }
        finally { w.Close(); }
    });

    /// <summary>From the strip and from the main button, and each time it happens.</summary>
    [Theory]
    [InlineData("off", MainWindow.FirewallSettingsNotOpened)]
    [InlineData("blocked", MainWindow.FirewallSettingsNotOpened)]
    [InlineData("offline", MainWindow.WindowsSettingsNotOpened)]
    public void APageOfWindowsThatDoesNotOpenIsSaidEachTime(string state, string note) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        MainWindow w = state == "off" ? On(Off, Helping) : On(state == "blocked" ? Blocked : Offline, NoServer);
        Button link = state == "off" ? w.AStrip.Line.First : w.AAction;
        w.OpenPcSettings = _ => Task.FromResult(false);
        try
        {
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            List<UIElement> said = [];
            using IDisposable listening = LiveRegion.Watch(said);
            for (int tries = 1; tries <= 2; tries++)
            {
                Click(link);
                Assert.True(Sta.Until(() => said.Count(e => ReferenceEquals(e, w.AHero.Statement)) == tries), $"try {tries} was not said");
                Assert.Equal(note, w.AHero.Line);
            }
        }
        finally { w.Close(); }
    });

    /// <summary>Windows can take seconds: a second press opens nothing more, and the answer belongs to what was pressed.</summary>
    [Theory]
    [InlineData("same", true)]
    [InlineData("another state", false)]
    [InlineData("closed", false)]
    public void ALateAnswerIsSaidOnlyWhereItWasAsked(string then, bool said) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        MainWindow w = On(Offline, NoServer);
        TaskCompletionSource<bool> answer = new();
        int asked = 0;
        w.OpenPcSettings = _ => { asked++; return answer.Task; };
        try
        {
            Looks.ShowOutOfSight(w);
            Click(w.AAction);
            Click(w.AAction);
            Assert.Equal(1, asked);
            if (then == "closed") { w.Close(); }
            else if (then != "same") { w.Apply(Helping, Taken.AddMinutes(1)); }
            answer.SetResult(false);
            bool Said() => w.AHero.Line == MainWindow.WindowsSettingsNotOpened;
            _ = Sta.Until(Said, TimeSpan.FromMilliseconds(250));
            Assert.Equal(said, Said());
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
            Assert.True(w.AStrip.Line.Text.IsVisible);
            Assert.False(w.AStrip.Line.First.IsVisible);
            Assert.Equal("Windows Firewall is off.", w.Notice());
            Assert.StartsWith(another ? PcNotices.AnotherFirewallMore : PcNotices.FirewallOffMore, w.AHero.Details, StringComparison.Ordinal);
        }
        finally { w.Close(); }
    });

    [Fact]
    public void OfflineAndBlockedAreTheHeadlineAndTheirButtonLeads() => Sta.Run(() =>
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
            w.OpenPcSettings = page => { opened.Add(page); return Task.FromResult(true); };
            try
            {
                Looks.ShowOutOfSight(w);
                Assert.Equal(headline, w.AHero.Headline);
                Assert.Empty(w.Notice());
                Assert.Equal((link, "Stop sharing"), (w.AAction.Content, w.ASecond.Content));   // Stop sharing stays, before it
                Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AAction.Style);
                Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.ASecond.Style);
                Assert.Equal(RingState.Off, w.APicture.State);   // nobody comes through
                Assert.Equal(pc != Offline, (w.AHero.About.Length > 0));
                Assert.Equal(pc == Offline ? "Opens Windows Settings." : NoticeRules.RulesHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));   // never "turn it on": it is on
                Click(w.AAction);
                Assert.Equal([opens], opened);
                ControlAction? asked = null;
                w.RunAction = (action, _) => { asked = action; return Task.FromResult(ControlResult.Done); };
                Click(w.ASecond);
                Assert.Equal(ControlAction.Stop, asked);
            }
            finally { w.Close(); }
        }
    });

    /// <summary>Once it is no longer true it goes, and the keyboard goes from its link to the button. A key still held down does not press that (HeldEnterTests).</summary>
    [Fact]
    public void ItGoesWhenItIsNoLongerTrue() => Sta.Run(() =>
    {
        PcState pc = Off;
        PcWatch watch = new(_ => pc);
        _ = watch.Look(false, Taken);
        watch.Looking!.Wait();
        DateTimeOffset now = Taken;
        MainWindow w = new(new ProxyStatus { Pc = watch }, new ReleaseNews()) { Clock = () => now, OpenPcSettings = _ => Task.FromResult(true) };
        w.Apply(Helping, now);
        try
        {
            Looks.ShowOutOfSight(w);
            Assert.True(w.AStrip.Line.First.Focus());
            pc = PcState.None;
            Click(w.AStrip.Line.First);
            w.Apply(Helping, now = now.AddSeconds(5));   // looked at again soon after the link was pressed, not half a minute later
            watch.Looking!.Wait();
            w.Apply(Helping, now = now.AddSeconds(5));
            Assert.Empty(w.Notice());
            Assert.Same(w.AAction, Looks.Focused(w));
            Assert.DoesNotContain("firewall", w.AHero.Details.Replace("Your firewall may show", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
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
            Assert.True(w.ShowsFirewall());
            w.Apply(Helping with { State = ProxyState.PausedByUser }, Taken);
            Assert.True(w.ShowsUpdated());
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
            Assert.True(w.ShowsUpdated());
            Click(w.AStrip.Line.Second);
            Assert.True(w.ShowsFirewall());
        }
        finally { w.Close(); }
    });

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>A notice takes its room from the picture: the statement, the button and the bar stand where they stood, and nothing scrolls.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void ANoticeMovesNothingButThePicture(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable look = PjLooks.Force(mode);
        foreach ((PcState pc, SnowflakeReading r) in new[] { (Off, Helping), (Another, Helping), (Off, NoServer), (Offline, NoServer), (Blocked, NoneReachUs) })
        {
            Rect[] actions = new Rect[2], heroes = new Rect[2], bars = new Rect[2];
            for (int with = 0; with < 2; with++)
            {
                MainWindow w = On(with == 1 ? pc : PcState.None, r);
                try
                {
                    MainWindowDesignedSizeTests.ShowAsDesigned(w, mode);
                    FrameworkElement frame = (FrameworkElement)w.Content;
                    Rect Box(FrameworkElement e) => e.TransformToAncestor(frame).TransformBounds(new Rect(e.RenderSize));
                    (actions[with], heroes[with], bars[with]) = (Box(w.AAction), Box(w.AHero), Box(w.ABar));
                    Assert.True(w.AScroll.ScrollableHeight < 1, $"{w.AHero.Headline}, {mode}: the window scrolls by {w.AScroll.ScrollableHeight:0.0}");
                    Assert.True(w.APicture.ActualHeight >= 46, $"{w.AHero.Headline}, {mode}: {w.APicture.ActualHeight:0} left for the picture");
                }
                finally { w.Close(); }
            }
            Assert.Equal(actions[0].Bottom, actions[1].Bottom, 0.5);
            Assert.Equal(heroes[0].Bottom, heroes[1].Bottom, 0.5);
            Assert.Equal(bars[0], bars[1]);
        }
    });

    /// <summary>At the largest text too all of it is there.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void ANoticeIsWholeAtEveryTextSize(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        MainWindow w = On(Off, Helping);
        try
        {
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            FrameworkElement frame = (FrameworkElement)w.Content;
            foreach (FrameworkElement part in new FrameworkElement[] { w.AStrip.Line.Text, w.AStrip.Line.First, w.AAction })
            {
                Rect box = part.TransformToAncestor(frame).TransformBounds(new Rect(part.RenderSize));
                Assert.True(part.IsVisible && box.Left >= 0 && box.Right <= frame.ActualWidth + 0.5 && box.Bottom <= frame.ActualHeight + 0.5, $"{percent}%: {part.Name} is cut off ({box} in {frame.RenderSize})");
            }
            Assert.True(w.AScroll.ViewportHeight > 60, $"{percent}%: only {w.AScroll.ViewportHeight:0} left for what the window says");
        }
        finally { w.Close(); }
    });
}
