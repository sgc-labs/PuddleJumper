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
    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void EveryNoteStartsWhereItsRowsWordsStart(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = SharingRead(Make(new Probe(), Now with { CapGB = 50, CapSpread = true }, speed: 8));
        Looks.ShowOutOfSight(w);
        foreach (ToggleButton glyph in Looks.Walk(w).OfType<InfoGlyphButton>()) { glyph.IsChecked = true; }
        w.UpdateLayout();
        (TextBlock Words, FrameworkElement[] Under)[] rows =
        [
            (w.APeopleWords, [w.APeopleNote, w.AMonthWords, w.ASpeedWords, w.AMeteredWords, w.ALogsWords, w.AReleasesWords]),
            (w.AMonthWords, [w.AMonthNote]),
            (w.ADayLabel, [w.ASpreadWords, w.ASpreadNote, w.ASpreadInfoNote]),
            (w.ASpeedWords, [w.ASpeedGuide, w.ASpeedNote]),
            (w.AMeteredWords, [w.AMeteredAbout]),
            (w.ALogsWords, [w.ALogsNote, w.ADeleteLogsWords, w.ADeleteLogsNote]),
            (w.AReleasesWords, [w.AReleasesNote]),
        ];
        foreach ((TextBlock words, FrameworkElement[] under) in rows)
        {
            foreach (FrameworkElement one in under)
            {
                Assert.True(one.IsVisible, one.Name + " is not shown");
                double at = InClient(words, w).Left, left = InClient(one, w).Left;
                Assert.True(Math.Abs(at - left) < 0.6, $"{one.Name} starts at {left}, '{words.Text}' at {at}");
            }
        }
        Assert.Equal(16, InClient(w.ADayLabel, w).Left - InClient(w.AMonthWords, w).Left, 0.6);   // what belongs to a switch stands further in
        foreach ((TextBlock words, FrameworkElement glyph) in new (TextBlock, FrameworkElement)[]
        {
            (w.APeopleWords, w.APeopleInfo), (w.AMonthWords, w.AMonthInfo), (w.ASpreadWords, w.ASpreadInfo), (w.ASpeedWords, w.ASpeedInfo),
            (w.AMeteredWords, w.AMeteredInfo), (w.ALogsWords, w.ALogsInfo), (w.AReleasesWords, w.AReleasesInfo),
        })
        {
            Assert.True(Math.Abs(InClient(words, w).Right - InClient(glyph, w).Left) < 0.6, $"{glyph.Name} does not stand right after its words");
        }
        double right = InClient(w.ALimitPeople, w).Right;
        Assert.All(new FrameworkElement[] { w.ALimitMonth, w.ASpread, w.ALimitSpeed, w.AMetered, w.AOnTop, w.AKeepLogs, w.ADeleteLogs, w.ACheckReleases },
            e => Assert.True(Math.Abs(right - InClient(e, w).Right) < 0.6, $"{e.Name} ends at {InClient(e, w).Right}, the first switch at {right}"));
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void EveryWrongNumberIsSaidUnderItsRowWhereItsWordsStart(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = SharingRead(Make(new Probe(), Now with { Capacity = 10, CapGB = 50 }));
        w.ALimitSpeed.IsChecked = true;
        Looks.ShowOutOfSight(w);
        (TextBox Box, TextBlock Words, FrameworkElement Said, TextBlock Text)[] rows =
        [
            (w.APeople, w.APeopleWords, w.APeopleError, w.APeopleErrorText),
            (w.AGB, w.AMonthWords, w.AGBError, w.AGBErrorText),
            (w.ADay, w.ADayLabel, w.ADayError, w.ADayErrorText),
            (w.ASpeed, w.ASpeedWords, w.ASpeedError, w.ASpeedErrorText),
        ];
        foreach ((TextBox box, _, _, _) in rows) { box.Text = "x"; }
        w.UpdateLayout();
        foreach ((TextBox box, TextBlock words, FrameworkElement said, TextBlock text) in rows)
        {
            Rect at = InClient(said, w), over = InClient(box, w);
            Assert.True(Math.Abs(at.Left - InClient(words, w).Left) < 0.6, $"{said.Name} starts at {at.Left}, its words at {InClient(words, w).Left}");
            Assert.True(at.Top >= over.Bottom - 0.5 && at.Top - over.Bottom <= 12,
                $"{said.Name} ({at}) is not right under its box ({over})");
            Assert.True(text.ActualHeight < text.LineHeight * 1.5, $"{said.Name} at {percent}% takes more than a line: '{text.Text}'");
        }
        w.Close();
    });
}
