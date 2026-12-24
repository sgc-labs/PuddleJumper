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
    /// <summary>A real confirmation counted as it opens: the question, one line and the buttons, with Learn more closed.</summary>
    private static (int Shown, int Behind) RealConfirm(Sgc.Shell.ConfirmCopy copy)
    {
        Sgc.Shell.ConfirmWindow w = new(PuddleJumper.App.MainWindow.AppName, copy);
        Looks.ShowOutOfSight(w);
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        w.AMore.IsExpanded = true;
        w.UpdateLayout();
        int all = Words(content);
        w.Close();
        return (shown, all - shown);
    }

    /// <summary>
    /// The words on show in each real question, as the real window is counted (the question, its line, "Learn more" and two buttons), and the words behind its Learn more, which are
    /// the budget the design document's section 10 states for it. A question that must say a consequence on its line (who is moved to another volunteer's computer, what is deleted, what else is saved, a
    /// Tor warning shown whole) is longer than eight words, and the number here is the true one: no question meets its budget by leaving a consequence out.
    /// </summary>
    private static readonly Dictionary<string, (int Shown, int Behind)> QuestionBudgets = new()
    {
        ["Remove Puddle Jumper"] = (34, 10),
        ["Remove Puddle Jumper (helping nobody)"] = (25, 10),   // stopped or not started: nobody moves, so the line says only what is deleted
        ["Delete the logs (button)"] = (17, 0),
        ["Delete the logs (turning logs off)"] = (25, 0),
        ["Delete the logs (button, other changes saved with it)"] = (23, 0),
        ["Open the new version"] = (22, 0),
        ["Close Settings without saving"] = (13, 0),
        ["Update the list of countries"] = (25, 0),
        ["Add the list of countries"] = (25, 0),
        ["Changed number of people"] = (28, 0),
        ["Tor bridge warning"] = (36, 14),
        ["Tor unreadable warning"] = (52, 14),
        ["Tor could not be checked warning"] = (45, 14),
        ["Tor could not be checked warning, before Windows asks"] = (45, 14),
        ["Tor bridge warning, before Windows asks"] = (36, 14),
    };

    [Fact]
    public void EachQuestionKeepsItsShownAndBehindWordBudgets() => Sta.Run(() =>
    {
        List<string> measured = [];
        List<string> wrong = [];
        foreach (PuddleJumper.App.Tests.ConfirmCopies.Real q in PuddleJumper.App.Tests.ConfirmCopies.Questions)
        {
            (int shown, int behind) = RealConfirm(q.Copy);
            measured.Add($"{q.Name}: {shown} on show, {behind} behind");
            (int budgetShown, int budgetBehind) = QuestionBudgets[q.Name];
            if (shown > budgetShown || shown < budgetShown - 1) { wrong.Add($"{q.Name} shows {shown} words, budget {budgetShown}"); }   // the budget is the true number, held exactly (at most one under): a question that grows or shrinks says so here and in the design
            if (behind > budgetBehind || behind < budgetBehind - 1) { wrong.Add($"{q.Name} has {behind} words behind Learn more, budget {budgetBehind}"); }
        }
        Assert.Equal(PuddleJumper.App.Tests.ConfirmCopies.Questions.Count, QuestionBudgets.Count);
        Assert.True(wrong.Count == 0, string.Join("; ", wrong) + " | " + string.Join("; ", measured));
    });

    [Fact]
    public void TheRemovalQuestionIsOneSentence() => Sta.Run(() => Assert.InRange(Shown(BrandMode.Light, new ConfirmMock()), 12, 34));   // who is moved to another volunteer's computer is on the line

    [Theory]
    [InlineData(ProgressStage.Working, 4)]
    [InlineData(ProgressStage.Done, 4)]
    [InlineData(ProgressStage.Failed, 16)]
    public void TheProgressWindowSaysLittle(ProgressStage stage, int budget) => Sta.Run(() =>
    {
        int words = Shown(BrandMode.Light, new ProgressMock(stage));
        Assert.True(words <= budget, $"{stage}: {words} words, budget {budget}");
        Assert.True(words >= 1);
    });
}
