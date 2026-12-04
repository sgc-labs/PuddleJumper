// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Opening a "Learn more" shows what it holds (issue #230, found on the packed 0.9.8 build): the last line of the opened text is wholly in view, or, when the text is taller than
/// the window, its first line is. Tested on real laid-out windows with the keyboard on the header, as it is after a click or a key (the header is the control that was pressed),
/// at 100% and at 225% text, in light and in dark, in every window that has a <c>Brand.Style.Disclosure</c> (the main window, About, a question, the setup notice and, in
/// Sgc.Shell.Tests, the progress window). Settings has none: its notes are the small round "i" beside a setting, which grows the window and has no scroll to follow.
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


    /// <summary>The way a person opens it: the keyboard is on the header (pressed with a key or a click), the window is the active one, and the text is opened by the header's own toggle.</summary>
    private static void Open(Window w, Expander expander, bool keyboardOnHeader)
    {
        if (keyboardOnHeader)
        {
            _ = w.Activate();
            FrameworkElement header = (FrameworkElement)expander.Template.FindName("AHeader", expander);
            Assert.True(header.Focus() && header.IsKeyboardFocused, "the keyboard could not be put on the header: the test would not be about what a person does");
        }
        expander.IsExpanded = true;
        Looks.Settle(w);
    }

    private static void Check(string where, Window w, ScrollViewer scroll, Expander expander, FrameworkElement opened, bool keyboardOnHeader)
    {
        Assert.False(expander.IsExpanded);
        Open(w, expander, keyboardOnHeader);
        Assert.True(scroll.ScrollableHeight > 1, where + ": nothing to scroll, so the test would not be about scrolling (the window is " + Math.Round(w.ActualHeight) + " tall)");
        string? wrong = Looks.OpenedNotInView(scroll, opened);
        Assert.True(wrong is null, where + ": " + wrong);
    }

    private static readonly double[] ScreenHeights = [580.0, 400.0];

    public static TheoryData<int, Looks.Theme, bool> Cases()
    {
        TheoryData<int, Looks.Theme, bool> data = [];
        foreach (int percent in new[] { 100, 225 })
        {
            foreach (Looks.Theme theme in new[] { Looks.Theme.Light, Looks.Theme.Dark })
            {
                foreach (bool keyboard in new[] { true, false }) { data.Add(percent, theme, keyboard); }
            }
        }
        return data;
    }

    /// <summary>A window that sizes itself to what it holds, on a screen only a little taller than it is closed: opening what it holds must scroll.</summary>
    private static void OnASmallScreen(Window w, Looks.Theme theme)
    {
        Looks.UseFluent(w, theme);
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        w.MaxHeight = w.ActualHeight + 30;
        Looks.Settle(w);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void OpeningLearnMoreInTheMainWindowShowsTheEndOfWhatItHolds(int percent, Looks.Theme theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        foreach (double screenHeight in ScreenHeights)
        {
            PjMain w = new();
            // the longest explanation there is
            w.Apply(Running with { ClientsNow = 0, BridgeOk = false, BridgeRetryAt = DateTimeOffset.Now.AddMinutes(20), NatType = "moderate", PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
            Looks.UseFluent(w, theme);
            w.MaxHeight = screenHeight;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Check($"Main, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}, window {w.ActualHeight:0}", w, w.AScroll, w.ALearn, w.ADetails, keyboardOnHeader);
            w.Close();
        }
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void OpeningLegalInAboutShowsTheEndOfWhatItHolds(int percent, Looks.Theme theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        OnASmallScreen(w, theme);
        Check($"About, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.ASmallPrint, (FrameworkElement)w.ASmallPrint.Content, keyboardOnHeader);
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void OpeningLearnMoreInAQuestionShowsTheEndOfWhatItHolds(int percent, Looks.Theme theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        ConfirmCopy longest = ConfirmCopies.All.Where(c => !string.IsNullOrWhiteSpace(c.More)).OrderByDescending(c => c.More.Length).First();
        ConfirmWindow w = new(longest);
        OnASmallScreen(w, theme);
        Check($"Question, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.AMore, w.AMoreText, keyboardOnHeader);
        w.Close();
    });

    [Theory]
    [MemberData(nameof(Cases))]
    public void OpeningExactlyWhatIsSharedInTheSetupNoticeShowsTheEndOfWhatItHolds(int percent, Looks.Theme theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        SetupNoticeWindow w = new();
        OnASmallScreen(w, theme);
        Check($"Setup notice, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.AExact, w.AParagraphs, keyboardOnHeader);
        w.Close();
    });
}
