// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Controls.Primitives;
using PuddleJumper.Core;
using Sgc.Core;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puts Settings into a state through its own methods, as the app does, so a test or a picture never shows what the window cannot: a number's problem under its box (typed),
/// a message in the strip only through <c>Say</c>, the update's strip only from the sharing check, and the notice that this copy was replaced only from the program check,
/// which takes the update's strip away.
/// </summary>
internal static class SettingsScenes
{
    /// <summary>A program check with the answer a test gives it, which it can change (an update installed while the window is open).</summary>
    internal sealed class ProgramIs(bool replaced) : IProgramReplaced
    {
        internal bool Replaced { get; set; } = replaced;

        public Task<bool> HasBeenReplacedAsync() => Task.FromResult(Replaced);
    }

    /// <summary>
    /// Answers the window's own checks (which also run as it opens) with these, so what shows is decided by the window, not by the test and not by this PC; then runs them.
    /// Each answer is ready, so each is shown before this returns.
    /// </summary>
    /// <returns>The program check, whose answer the test can change.</returns>
    internal static ProgramIs Answer(PjSettings w, SharingProgramState sharing, bool replaced = false)
    {
        ProgramIs program = new(replaced);
        w.ReadSharingProgram = _ => Task.FromResult(sharing);
        w.ProgramCheck = program;
        Task looked = Task.WhenAll(w.CheckSharingAsync(), w.CheckProgramAsync());
        Assert.True(looked.IsCompleted, "a check of the window did not finish at once");
        return program;
    }

    /// <summary>Both busiest states (<see cref="Busiest"/>): sharing to update, and this copy replaced while the window was open.</summary>
    internal static readonly bool[] EitherWay = [false, true];

    /// <summary>What the strip really says, as a problem, when a save could not go ahead (<c>SettingsWindow</c> says the helper's failure line): the longest of its problems.</summary>
    internal static string ProblemSaid => ElevatedProgressModel.FailureLine(new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true));

    /// <summary>
    /// The busiest Settings really gets: every limit on with its note, a number typed that cannot be used (said under its box, Save off), a save that could not go ahead
    /// (said in the strip), sharing to update, both removals, every "i" open. With <paramref name="replaced"/>, an update was installed while it was open: the notice and its button lead,
    /// everything that changes something is greyed out, and the update's strip and the earlier message are gone, as the window does it.
    /// </summary>
    internal static PjSettings Busiest(SnowflakeSettings now, bool replaced)
    {
        PjSettings w = new(now with { CapGB = 50, CapSpread = true }, 20);
        w.ALimitPeople.IsChecked = true;
        w.ALimitSpeed.IsChecked = true;
        w.APeople.Text = "500";   // above the most there can be: the window says so under the box
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // the installed copy has both removals
        w.Say(ProblemSaid, isProblem: true);
        _ = Answer(w, SharingProgramState.UpdateReady, replaced);
        foreach (ToggleButton glyph in new[] { w.APeopleInfo, w.AMonthInfo, w.ASpreadInfo, w.ASpeedInfo, w.AMeteredInfo, w.ALogsInfo }) { glyph.IsChecked = true; }
        return w;
    }
}
