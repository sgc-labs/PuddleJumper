// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Opening a "Learn more" shows what it holds (found on the packed 0.9.8 build): the last line of the opened text is wholly in view, or, when the text is taller than
/// the window, its first line is. Tested on real laid-out windows with the keyboard on the header, as it is after a click or a key (the header is the control that was pressed),
/// at 100% and at 225% text, in light and in dark, in every window that has a <c>Brand.Style.Disclosure</c> (the main window, About, a question, the setup notice and, in
/// Sgc.Shell.Tests, the progress window). What is looked at is what the design asks for (<see cref="Looks.OpenedNotInView"/>): the header and text when they fit, else the end of the text
/// with most of the header or the header at the top, else the header at the top with the first line of the text wholly in view. Settings has none: its notes are the small round "i" beside a setting, which grows the window and has no scroll to follow.
/// </summary>
public sealed class DisclosureRevealTests
{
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


    /// <summary>
    /// The way a person opens it: the keyboard is on the header (pressed with a key or a click), and the text is opened by the header's own toggle. The keyboard is put on the header
    /// by the window's own choice of what has it (<see cref="Looks.FocusWithoutActivating"/>), with no request for the foreground, so the test is the same on a desktop in use as on an empty one
    /// and never makes a window nobody can see take someone's keys.
    /// </summary>
    private static void Open(Window w, Expander expander, bool keyboardOnHeader)
    {
        if (keyboardOnHeader)
        {
            FrameworkElement header = (FrameworkElement)expander.Template.FindName("AHeader", expander);
            _ = Looks.FocusWithoutActivating(w, header);
            Assert.Same(header, Looks.Focused(w));
        }
        // The cause of the half-hidden text was a second request, for the focused header, to bring it into view; it undoes the first. Whether the keyboard really is on the header depends on the desktop,
        // so this counts the requests themselves: opening must make none, with or without the keyboard.
        int asked = 0;
        RequestBringIntoViewEventHandler count = (_, _) => asked++;
        expander.AddHandler(FrameworkElement.RequestBringIntoViewEvent, count, handledEventsToo: true);
        expander.IsExpanded = true;
        Looks.Settle(w);
        expander.RemoveHandler(FrameworkElement.RequestBringIntoViewEvent, count);
        Assert.True(asked == 0, $"opening asked {asked} times for something to be brought into view (the reveal scrolls by itself)");
    }

    private static void Check(string where, Window w, ScrollViewer scroll, Expander expander, FrameworkElement opened, bool keyboardOnHeader)
    {
        Assert.False(expander.IsExpanded);
        Open(w, expander, keyboardOnHeader);
        Assert.True(scroll.ScrollableHeight > 1, where + ": nothing to scroll, so the test would not be about scrolling (the window is " + Math.Round(w.ActualHeight) + " tall)");
        string? wrong = Looks.OpenedNotInView(scroll, opened, expander);   // the text, and the header the keyboard is on
        Assert.True(wrong is null, where + ": " + wrong);
    }

    private static readonly double[] ScreenHeights = [580.0, 400.0];

    public static TheoryData<int, BrandMode, bool> Cases()
    {
        TheoryData<int, BrandMode, bool> data = [];
        foreach (int percent in new[] { 100, 225 })
        {
            foreach (BrandMode theme in PjLooks.All)
            {
                foreach (bool keyboard in new[] { true, false }) { data.Add(percent, theme, keyboard); }
            }
        }
        return data;
    }

    /// <summary>A window that sizes itself to what it holds, on a screen only a little taller than it is closed (<paramref name="taller"/> units taller): opening what it holds must scroll.</summary>
    private static void OnASmallScreen(Window w, BrandMode theme, double taller = 30)
    {
        PjLooks.Dress(w, theme);
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        w.MaxHeight = w.ActualHeight + taller;
        Looks.Settle(w);
    }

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
            Check($"Main, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}, window {w.ActualHeight:0}", w, w.AScroll, w.ALearn, w.ADetails, keyboardOnHeader);
            w.Close();
        }
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void MainWindowPastMonthsShowsItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        foreach (double screenHeight in ScreenHeights)
        {
            PjMain w = new();
            w.Apply(Running with { PastMonths = [new PastMonth(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 350, 12), new PastMonth(new DateOnly(2026, 10, 15), new DateOnly(2026, 10, 31), 350, 12)] }, DateTimeOffset.Now);
            PjLooks.Dress(w, theme);
            w.MaxHeight = screenHeight;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Check($"Past months, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}, window {w.ActualHeight:0}", w, w.AScroll, w.APast, (FrameworkElement)w.APast.Content, keyboardOnHeader);
            w.Close();
        }
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void OpeningLegalInAboutShowsTheEndOfWhatItHolds(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        OnASmallScreen(w, theme);
        Check($"About, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.ASmallPrint, (FrameworkElement)w.ASmallPrint.Content, keyboardOnHeader);
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void WhatsNewInAboutShowsWhatItHolds(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        OnASmallScreen(w, theme);
        w.ShowChanges(WhatsNewTests.SampleEntry);
        Check($"About's What's new, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.ANews, w.ANewsLines, keyboardOnHeader);
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void QuestionLearnMoreShowsItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        ConfirmCopy longest = ConfirmCopies.All.Where(c => !string.IsNullOrWhiteSpace(c.More)).OrderByDescending(c => c.More.Length).First();
        ConfirmWindow w = new(PuddleJumper.App.MainWindow.AppName, longest);
        OnASmallScreen(w, theme);
        Check($"Question, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.AMore, w.AMoreText, keyboardOnHeader);
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void SetupNoticeWhatIsSharedShowsItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        SetupNoticeWindow w = new();
        // Its text is taller than what the window can show at either size, so it is the first-line rule that is looked at. The old pair of requests (the expander, then the header) passed
        // it on a screen 30 taller than the window closed and failed it from one as tall as the window, with the keyboard on the header: so the screen here is 60 shorter.
        OnASmallScreen(w, theme, taller: -60);
        Check($"Setup notice, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.AExact, w.AParagraphs, keyboardOnHeader);
        w.Close();
    });
}
