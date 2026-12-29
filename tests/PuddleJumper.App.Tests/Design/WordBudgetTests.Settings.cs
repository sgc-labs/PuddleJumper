// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Shell.Design;
using Sgc.Shell;

namespace PuddleJumper.App.Tests.Design;

public sealed partial class WordBudgetTests
{
    [Fact]
    public void SettingsShowsNoSentenceUntilAnInfoGlyphIsPressed() => Sta.Run(() =>
    {
        (int closed, int behind) = RealSettings(installed: false, Usual, 0);
        Assert.InRange(closed, 40, 76);
        Assert.True(behind >= 80, $"the notes exist, behind their glyphs: {behind} words");
    });

    private static readonly SnowflakeSettings Usual = new(10, 12345, 0, 1, true, true);

    /// <summary>The window's own settings in the busiest way they can be set: a monthly amount, spread over the days.</summary>
    private static readonly SnowflakeSettings Spread = Usual with { CapGB = 50, CapSpread = true };

    private sealed class NeverReplaced : PuddleJumper.App.IProgramReplaced
    {
        public Task<bool> HasBeenReplacedAsync() => Task.FromResult(false);
    }

    /// <summary>
    /// The real Settings window, laid out and counted: the words on show as it opens and the words behind its "i" buttons.
    /// </summary>
    private static (int Shown, int Behind) RealSettings(bool installed, SnowflakeSettings settings, int? speed, bool battery = true, bool standard = false)
    {
        Sta.UseDispatcherContext();
        using IDisposable power = BatteryPresence.Force(battery);   // read as the window is made: "Pause on battery" is there only on a PC that has a battery
        SettingsWindow w = new(settings, speed, signIn: installed ? false : null)
        {
            ProgramCheck = new NeverReplaced(),
        };
        if (installed) { w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); }   // the installed copy's second removal button
        if (standard) { w.ForStandardAccount(); }
        Looks.ShowOutOfSight(w);
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        foreach (ToggleButton glyph in Looks.Walk(w).OfType<InfoGlyphButton>()) { glyph.IsChecked = true; }
        w.UpdateLayout();
        int all = Words(content);
        w.Close();
        return (shown, all - shown);
    }

    // Each state's word budget. The count may be the budget or one under it: a sentence added or cut fails here.
    // Change the number and the design table together.
    public static TheoryData<string, bool, bool, bool, int, bool> SettingsStates => new()
    {
        { "usual", false, false, false, 65, true },
        { "standard account", false, false, false, 77, true },
        { "standard account, installed copy", true, false, false, 91, true },
        { "usual, installed copy", true, false, false, 83, true },
        { "usual, no battery", false, false, false, 62, false },
        { "speed unreadable", false, false, true, 75, true },
        { "spread ticked", false, true, false, 77, true },
        { "speed limit on", false, false, false, 70, true },
        { "everything at once", true, true, false, 100, true },
        { "everything at once, speed unreadable", true, true, true, 105, true },
    };

    [Theory]
    [MemberData(nameof(SettingsStates))]
    public void RealSettingsHoldsBudgetAndHidesExplanations(string state, bool installed, bool spread, bool speedUnknown, int budget, bool battery) => Sta.Run(() =>
    {
        int? speed = speedUnknown ? null : state is "speed limit on" or "everything at once" ? 20 : 0;
        (int shown, int behind) = RealSettings(installed, spread ? Spread : Usual, speed, battery, standard: state.StartsWith("standard account", StringComparison.Ordinal));
        Assert.True(shown <= budget, $"{state}: {shown} words on show in the real Settings window, budget {budget}");
        Assert.True(shown >= budget - 1, $"{state}: {shown} words on show, which is more than one under its budget {budget}: the budget is the true number, so change it on purpose (and the design's table)");
        Assert.True(shown >= 40, $"{state}: {shown} words is too few to be the window");
        Assert.True(behind >= 80, $"{state}: the explanations are not behind the glyphs ({behind} words)");
        Assert.True(behind <= 100, $"{state}: {behind} words behind the glyphs is an essay");
    });

    /// <summary>
    /// A fact line that Settings puts on show while it applies is a short sentence (the design's "about 16 words at most", section 10): the speed could not be read, the speed limit is a guide, and what
    /// spreading the month does at its limit (with and without an amount typed). Counted on the real window's own text, in the worst case of each.
    /// </summary>
    [Fact]
    public void SettingsFactLinesAreAtMostSixteenWords() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = new(Spread, 20) { ProgramCheck = new NeverReplaced() };
        Looks.ShowOutOfSight(w);
        List<(string Name, string Text)> lines =
        [
            ("speed could not be read", SettingsWindow.SpeedUnknownText),
            ("connection cost could not be read", SettingsWindow.MeteredUnknownText),
            ("speed limit is a guide", w.ASpeedGuide.Text),
            ("why Delete logs is greyed out", w.ADeleteLogsNote.Text),
            ("spread, with an amount", w.ASpreadNote.Text),
            ("spread, with no amount yet", SettingsWindow.SpreadWithoutAmount),
        ];
        w.AGB.Text = "999999";   // the longest figure a day's share can be said with
        lines.Add(("spread, the largest amount", w.ASpreadNote.Text));
        foreach ((string name, string text) in lines)
        {
            int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.True(words is >= 1 and <= 16, $"{name}: '{text}' is {words} words");
        }
        w.Close();
    });

    [Fact]
    public void ExtraStatesAddOnlyTheirSentenceToSettings() => Sta.Run(() =>
    {
        (int usual, _) = RealSettings(false, Usual, 0);
        (int unreadable, _) = RealSettings(false, Usual, null);
        (int spread, _) = RealSettings(false, Spread, 0);
        Assert.True(unreadable > usual, "an unreadable speed says so on show");
        Assert.True(spread > usual, "a spread that is ticked says what it does at the limit on show");
        Assert.InRange(unreadable - usual, 1, 16);
        Assert.InRange(spread - usual, 1, 24);
    });
}
