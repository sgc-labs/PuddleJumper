// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Controls;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// Every number box in Settings shows the longest value it accepts whole (#124): the monthly data box drew its default of 100 as "10". Measured in the real
/// window, in light, dark and high contrast, at 100% to 225% text: the text box's own scroller has room for the whole figure and is not scrolled. The longest
/// values are the ones <c>SnowflakeSettingsForm.Problem</c> accepts: 200 people, 999999 GB, day 28, 10000 megabits a second.
/// </summary>
public sealed class NumberBoxFitTests
{
    public static TheoryData<BrandMode, int> Cases()
    {
        TheoryData<BrandMode, int> cases = [];
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })
        {
            foreach (int percent in new[] { 100, 125, 150, 175, 200, 225 }) { cases.Add(mode, percent); }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryNumberBoxShowsTheLongestValueItAcceptsWhole(BrandMode mode, int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = RealSettingsPicturesTests.Shown(mode, notesOpen: false, problem: false);
        try
        {
            w.ALimitPeople.IsChecked = true;
            w.ALimitMonth.IsChecked = true;
            w.ALimitSpeed.IsChecked = true;
            (TextBox Box, string Longest)[] boxes = [(w.APeople, "200"), (w.AGB, "999999"), (w.ADay, "28"), (w.ASpeed, "10000")];
            foreach ((TextBox box, string longest) in boxes) { box.Text = longest; }
            w.UpdateLayout();
            List<string> cut = [];
            foreach ((TextBox box, string longest) in boxes)
            {
                ScrollViewer host = (ScrollViewer)box.Template.FindName("PART_ContentHost", box);
                if (host.ExtentWidth > host.ViewportWidth + 0.5 || host.HorizontalOffset > 0)
                {
                    cut.Add($"{box.Name} '{longest}' needs {host.ExtentWidth:0.#} px, has {host.ViewportWidth:0.#} px (box {box.ActualWidth:0.#})");
                }
            }
            Assert.True(cut.Count == 0, string.Join("; ", cut));
        }
        finally
        {
            w.Close();
        }
    });
}
