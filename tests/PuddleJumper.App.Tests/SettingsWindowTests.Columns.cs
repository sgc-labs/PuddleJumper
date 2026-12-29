// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests;

public sealed partial class SettingsWindowTests
{
    private static double WordsOf(CheckBox toggle, SettingsWindow w) =>
        InClient(Tree.Descendants<TextBlock>(toggle).Single(), w).Left;

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void EveryNoteStartsWhereItsSwitchsWordsStart(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = SharingRead(Make(new Probe(), Now with { CapGB = 50, CapSpread = true }, speed: 8));
        Looks.ShowOutOfSight(w);
        foreach (ToggleButton glyph in Looks.Walk(w).OfType<InfoGlyphButton>()) { glyph.IsChecked = true; }
        w.UpdateLayout();
        (CheckBox Switch, FrameworkElement[] Under)[] rows =
        [
            (w.ALimitPeople, [w.APeopleNote]),
            (w.ALimitMonth, [w.AMonthNote, w.ADayLabel, w.ASpread]),
            (w.ASpread, [w.ASpreadNote, w.ASpreadInfoNote]),
            (w.ALimitSpeed, [w.ASpeedGuide, w.ASpeedNote]),
            (w.AMetered, [w.AMeteredAbout]),
            (w.AKeepLogs, [w.ALogsNote, w.ADeleteLogs]),
            (w.ACheckReleases, [w.AReleasesNote]),
        ];
        foreach ((CheckBox toggle, FrameworkElement[] under) in rows)
        {
            foreach (FrameworkElement one in under)
            {
                Assert.True(one.IsVisible, one.Name + " is not shown");
                double words = WordsOf(toggle, w), left = InClient(one, w).Left;
                Assert.True(Math.Abs(words - left) < 0.6, $"{one.Name} starts at {left}, its switch's words at {words}");
            }
        }
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void EveryWrongNumberIsSaidUnderItsBoxAndEndsAtItsRightEdge(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = SharingRead(Make(new Probe(), Now with { Capacity = 10, CapGB = 50 }));
        w.ALimitSpeed.IsChecked = true;
        Looks.ShowOutOfSight(w);
        (TextBox Box, FrameworkElement Said, TextBlock Text)[] rows =
        [
            (w.APeople, w.APeopleError, w.APeopleErrorText),
            (w.AGB, w.AGBError, w.AGBErrorText),
            (w.ADay, w.ADayError, w.ADayErrorText),
            (w.ASpeed, w.ASpeedError, w.ASpeedErrorText),
        ];
        foreach ((TextBox box, _, _) in rows) { box.Text = "x"; }
        w.UpdateLayout();
        foreach ((TextBox box, FrameworkElement said, TextBlock text) in rows)
        {
            Rect at = InClient(said, w), over = InClient(box, w);
            Assert.True(Math.Abs(at.Right - over.Right) < 0.6, $"{said.Name} ends at {at.Right}, its box at {over.Right}");
            Assert.True(at.Top >= over.Bottom - 0.5 && at.Top - over.Bottom <= 12,
                $"{said.Name} ({at}) is not right under its box ({over})");
            Assert.True(text.ActualHeight < text.LineHeight * 1.5, $"{said.Name} at {percent}% takes more than a line: '{text.Text}'");
        }
        w.Close();
    });
}
