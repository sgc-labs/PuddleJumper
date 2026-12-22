// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using PuddleJumper.Core;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A beginner's questions before they share: answered in About behind "Is it safe for me?", which a person can open before Set up and at any time after, and in the README's
/// "Questions before you share", word for word, so the two cannot drift apart.
/// </summary>
[Trait("Screen", "Size")]   // it shows the window, so it is also run on the small screen emulated (tests\check.ps1)
public sealed class PjSafetyAnswersTests
{
    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>The README as a person reads it: every run of white space one space, and the bold marks and the ellipsis of a button's name left out, so a sentence is found as the app says it.</summary>
    private static string ReadmeAsRead() =>
        System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Repo.File("README.md")), @"\s+", " ").Replace("**", string.Empty, StringComparison.Ordinal).Replace("…", string.Empty, StringComparison.Ordinal);

    [Fact]
    public void EachOfTheSevenQuestionsHasAShortAnswer()
    {
        Assert.Equal(
            ["Do I use Tor myself?", "Can I see what they send?", "How much data does it use?", "Who can see my internet address?", "Which networks can I share on?", "Is it legal where I live?", "What if I take this PC to work, school or abroad?"],
            SafetyAnswers.All.Select(a => a.Question));
        Assert.All(SafetyAnswers.All, a => Assert.EndsWith("?", a.Question, StringComparison.Ordinal));
        Assert.All(SafetyAnswers.All, a => Assert.InRange(a.Reply.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 10, 40));   // short: no answer is an essay
        Assert.Contains(SafetyAnswers.Legal, SafetyAnswers.All);
    }

    [Fact]
    public void AnswersStickToWhatCodeAndTorBackNoLegalAdvice()
    {
        string all = string.Join(" ", SafetyAnswers.All.Select(a => a.Text));
        Assert.DoesNotContain("Snowflake", all, StringComparison.OrdinalIgnoreCase);   // About names it only in its small print and in What's new (PjVocabularyTests)
        Assert.DoesNotContain("proxy", all, StringComparison.OrdinalIgnoreCase);
        // the law: no answer of our own, and the page it points to described as what it is
        Assert.StartsWith("Puddle Jumper cannot tell you", SafetyAnswers.Legal.Reply, StringComparison.Ordinal);
        Assert.Contains("about United States law, for people who run parts of Tor", SafetyAnswers.Legal.Reply, StringComparison.Ordinal);
        Assert.EndsWith("It is not legal advice.", SafetyAnswers.Legal.Reply, StringComparison.Ordinal);
        Assert.StartsWith("https://community.torproject.org/", SafetyAnswers.LegalFaq, StringComparison.Ordinal);
        // the address: the same three as the small print, and the VPN request as the main window says it
        Assert.Contains("the Tor Project's servers", SharingNotice.Address, StringComparison.Ordinal);
        Assert.Contains("one run by Google and one by BlackBerry", SharingNotice.Address, StringComparison.Ordinal);
        Assert.StartsWith("Stop sharing while a VPN is connected", PuddleJumper.Core.SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.EndsWith("Stop sharing while a VPN is connected, as the Tor Project asks.", SafetyAnswers.All[4].Reply, StringComparison.Ordinal);
        // data: the switches it names are the ones Settings has
        string settings = File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml"));
        foreach (string name in new[] { "Limit data each month", "Limit people at once", "Limit speed" }) { Assert.Contains($"Content=\"{name}\"", settings, StringComparison.Ordinal); }
        // travel: a stop lasts through a restart, so the button in the window and the tray is all it takes
        Assert.Equal("Press " + PuddleJumper.Core.TrayModel.StopSharing + " before you go. It stays off, even after a restart.", SafetyAnswers.All[^1].Reply);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStandardAccountIsSentToNoButtonItDoesNotHave(bool mayStop) => Sta.Run(() =>
    {
        IReadOnlyList<SafetyAnswers.Answer> answers = SafetyAnswers.ForStandardAccount(mayStop);
        Assert.Equal(SafetyAnswers.All.Select(a => a.Question), answers.Select(a => a.Question));
        Assert.All(answers, a => Assert.InRange(a.Reply.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 10, 40));
        string all = string.Join(" ", answers.Select(a => a.Text));
        Assert.DoesNotContain("Settings", all, StringComparison.Ordinal);   // it can change no limit there
        Assert.Contains("An administrator can limit data each month, people at once", answers[2].Reply, StringComparison.Ordinal);
        Assert.Equal(mayStop, answers[^1] == SafetyAnswers.All[^1]);
        Assert.Equal(!mayStop, answers[^1].Reply.StartsWith("Ask an administrator to stop sharing before you go.", StringComparison.Ordinal));
        Assert.Equal(mayStop, answers[4] == SafetyAnswers.All[4]);
        Assert.Equal(!mayStop, answers[4].Reply.Contains("An administrator should stop sharing while a VPN is connected", StringComparison.Ordinal));
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        w.ForStandardAccount(mayStop);
        Assert.Equal(answers.Select(a => a.Text), w.Answers);
        int legal = w.AAnswers.Children.IndexOf(w.ALegalFaq);
        Assert.Equal(SafetyAnswers.Legal.Text, System.Windows.Automation.AutomationProperties.GetName((TextBlock)w.AAnswers.Children[legal - 1]));
        w.Close();
    });

    /// <summary>The main window gives About the account it runs as, asking Windows about Start and Stop only for a standard one.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AboutIsOpenedForTheAccount(bool canApprove, bool mayStop) => Sta.Run(() =>
    {
        int asked = 0;
        PjWindow main = new(new ProxyStatus { AccountCanApprove = canApprove, MayControl = () => { asked++; return mayStop; } });
        IReadOnlyList<string> shown = [];
        main.ShowModal = window => { shown = ((PjAbout)window).Answers; window.Close(); return true; };
        Looks.ShowOutOfSight(main);
        int before = asked;
        Click(main.AAbout);
        Assert.Equal((canApprove ? SafetyAnswers.All : SafetyAnswers.ForStandardAccount(mayStop)).Select(a => a.Text), shown);
        Assert.Equal(canApprove ? 0 : 1, asked - before);
        main.Close();
    });

    [Fact]
    public void ReadmeRepeatsTheAnswersInOrder()
    {
        string readme = ReadmeAsRead();
        int at = readme.IndexOf("## Questions before you share", StringComparison.Ordinal);
        Assert.True(at >= 0, "the README has no section \"Questions before you share\"");
        Assert.Contains("under Is it safe for me?", readme[at..], StringComparison.Ordinal);   // and says where the app has them
        foreach (SafetyAnswers.Answer answer in SafetyAnswers.All)
        {
            int found = readme.IndexOf("- " + answer.Text, at, StringComparison.Ordinal);
            Assert.True(found > at, $"the README does not answer \"{answer.Question}\" as About does: {answer.Text}");
            at = found;
        }
        Assert.Contains("](" + SafetyAnswers.LegalFaq + ")", File.ReadAllText(Repo.File("README.md")), StringComparison.Ordinal);
    }

    [Fact]
    public void AboutShowsAnswersFoldedWithBoldQuestions() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        Assert.Equal(SafetyAnswers.Header, w.ASafe.Header);
        Assert.Equal(SafetyAnswers.HeaderName, System.Windows.Automation.AutomationProperties.GetName(w.ASafe));   // the header without its question mark
        Assert.Equal(SafetyAnswers.Header, SafetyAnswers.HeaderName + "?");
        Assert.False(w.ASafe.IsExpanded);   // closed: About's words on show stay few
        Assert.Equal(SafetyAnswers.All.Select(a => a.Text), w.Answers);
        TextBlock[] lines = [.. w.AAnswers.Children.OfType<TextBlock>()];
        for (int i = 0; i < lines.Length; i++)
        {
            Run[] runs = [.. lines[i].Inlines.OfType<Run>()];
            Assert.Equal(SafetyAnswers.All[i].Question, runs[0].Text);
            Assert.Equal(FontWeights.SemiBold, runs[0].FontWeight);
            Assert.Equal(SafetyAnswers.All[i].Text, string.Concat(runs.Select(r => r.Text)));
        }
        // the legal FAQ's button straight under the answer about the law
        int legal = w.AAnswers.Children.IndexOf(lines[SafetyAnswers.All.ToList().IndexOf(SafetyAnswers.Legal)]);
        Assert.Same(w.ALegalFaq, w.AAnswers.Children[legal + 1]);
        Assert.Equal(SafetyAnswers.LegalFaqButton, w.ALegalFaq.Content);
        Assert.Equal(SafetyAnswers.LegalFaqHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.ALegalFaq));
        // it sits above the small print
        StackPanel body = (StackPanel)w.ASafe.Parent;
        Assert.True(body.Children.IndexOf(w.ASafe) < body.Children.IndexOf(w.ASmallPrint));
        // and above the links to the developers' pages: the question comes before them
        Assert.True(body.Children.IndexOf(w.AWhat) < body.Children.IndexOf(w.ASafe));
        Assert.True(body.Children.IndexOf(w.ASafe) < body.Children.IndexOf((UIElement)w.ALicence.Parent));
        w.Close();
    });

    [Fact]
    public void LegalFaqOpensInBrowserAndShowsAddressIfItCannot() => Sta.Run(() =>
    {
        List<ProcessStartInfo> started = [];
        PjAbout w = new(i => { started.Add(i); return null; }, Path.GetTempPath(), () => true);
        Click(w.ALegalFaq);
        Assert.True(Assert.Single(started).UseShellExecute);
        Assert.Equal(SafetyAnswers.LegalFaq, started[0].FileName);
        w.Close();
        PjAbout failing = new(_ => throw new System.ComponentModel.Win32Exception(1155), Path.GetTempPath(), () => true);
        Click(failing.ALegalFaq);
        Assert.Equal(Visibility.Visible, failing.AProblem.Visibility);
        Assert.EndsWith("\n" + SafetyAnswers.LegalFaq, failing.AProblem.Text, StringComparison.Ordinal);
        failing.Close();
    });
}
