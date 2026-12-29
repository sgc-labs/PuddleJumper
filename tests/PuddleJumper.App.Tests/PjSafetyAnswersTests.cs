// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using PuddleJumper.Core;
using Sgc.Shell;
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
        Assert.All(SafetyAnswers.All, a => Assert.InRange(a.Reply.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 10, 44));   // short: no answer is an essay
        Assert.Contains(SafetyAnswers.Legal, SafetyAnswers.All);
    }

    [Fact]
    public void AnswersStickToWhatCodeAndTorBackNoLegalAdvice()
    {
        string all = string.Join(" ", SafetyAnswers.All.Select(a => a.Text));
        Assert.DoesNotContain("Snowflake", all, StringComparison.OrdinalIgnoreCase);   // About names it only in its legal lines and in What's new (PjVocabularyTests)
        Assert.DoesNotContain("proxy", all, StringComparison.OrdinalIgnoreCase);
        // the law: no answer of our own, and the page it points to described as what it is
        Assert.StartsWith("Puddle Jumper cannot tell you", SafetyAnswers.Legal.Reply, StringComparison.Ordinal);
        Assert.Contains("covers United States law only", SafetyAnswers.Legal.Reply, StringComparison.Ordinal);
        Assert.EndsWith("It is not legal advice.", SafetyAnswers.Legal.Reply, StringComparison.Ordinal);
        Assert.StartsWith("https://community.torproject.org/", SafetyAnswers.LegalFaq, StringComparison.Ordinal);
        // the VPN request as the main window says it
        Assert.StartsWith("Stop sharing while a VPN is connected", PuddleJumper.Core.SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.EndsWith("Stop sharing while a VPN is connected.", SafetyAnswers.All[4].Reply, StringComparison.Ordinal);
        // data: Settings has the limits it sends a person to
        string settings = File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml"));
        foreach (string name in new[] { "Limit data each month", "Limit people at once", "Limit speed" }) { Assert.Contains($"Text=\"{name}\"", settings, StringComparison.Ordinal); }
        // travel: a stop lasts through a restart, so the button in the window and the tray is all it takes
        Assert.Equal("Press " + PuddleJumper.Core.TrayModel.StopSharing + " before you go. It stays off, even after a restart.", SafetyAnswers.All[^1].Reply);
    }

    [Fact]
    public void AStandardAccountIsSentToNoButtonItDoesNotHave() => Sta.Run(() =>
    {
        IReadOnlyList<SafetyAnswers.Answer> answers = SafetyAnswers.ForStandardAccount;
        Assert.Equal(SafetyAnswers.All.Select(a => a.Question), answers.Select(a => a.Question));
        Assert.All(answers, a => Assert.InRange(a.Reply.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 10, 44));
        string all = string.Join(" ", answers.Select(a => a.Text));
        Assert.DoesNotContain("Settings", all, StringComparison.Ordinal);   // it can change no limit there
        Assert.Contains("unless an administrator sets a limit", answers[2].Reply, StringComparison.Ordinal);
        Assert.Equal([2], Enumerable.Range(0, answers.Count).Where(i => answers[i] != SafetyAnswers.All[i]));   // only the limits are an administrator's
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        w.AddAnswers(answers);
        Assert.Equal(answers.Select(a => a.Text), w.Answers);
        int legal = w.AAnswers.Children.IndexOf(w.ALegalFaq);
        Assert.Equal(SafetyAnswers.Legal.Reply, ((TextBlock)w.AAnswers.Children[legal - 1]).Text);
        w.Close();
    });

    /// <summary>The main window gives About the account it runs as.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AboutIsOpenedForTheAccount(bool canApprove) => Sta.Run(() =>
    {
        ProxyStatus status = new() { AccountCanApprove = canApprove };
        _ = status.NoteProgram(SharingProgramState.UpToDate);
        PjWindow main = new(status);
        IReadOnlyList<string> shown = [];
        using IDisposable shows = SecondWindow.UseShow(window => { shown = ((PjAbout)window).Answers; window.Close(); return true; });
        Looks.ShowOutOfSight(main);
        Click(main.AAbout);
        Assert.Equal((canApprove ? SafetyAnswers.All : SafetyAnswers.ForStandardAccount).Select(a => a.Text), shown);
        main.Close();
    });

    private static readonly bool[] BothKindsOfAccount = [true, false];

    /// <summary>About and the main window promise that a stop lasts only where the sharing program in use is known to keep it.</summary>
    [Theory]
    [InlineData(SharingProgramState.UpToDate, false, "It stays off, even after a restart.")]
    [InlineData(SharingProgramState.UpdateReadyKeepsStop, false, "It stays off, even after a restart.")]
    [InlineData(SharingProgramState.UpdateReady, false, SafetyAnswers.StopBeforeYouGoAndAgain)]
    [InlineData(SharingProgramState.Different, false, SafetyAnswers.StopBeforeYouGoAndAgain)]
    [InlineData(SharingProgramState.Unknown, false, SafetyAnswers.StopFirst)]                    // it could not be looked at
    [InlineData(SharingProgramState.Unknown, true, "It stays off, even after a restart.")]       // another account's, whose service's rules say it
    public void BothWindowsSayWhetherAStopLastsWithTheProgramInUse(SharingProgramState program, bool rulesSayIt, string ends) => Sta.Run(() =>
    {
        foreach (bool canApprove in BothKindsOfAccount)
        {
            ProxyStatus status = new() { AccountCanApprove = canApprove };
            PjWindow main = new(status) { ReadSharingProgram = _ => Task.FromResult(program) };
            _ = status.NoteProgram(program);
            ServiceDetails details = new(Closed: rulesSayIt, KeepsStops: rulesSayIt);
            main.Details = (_, _) => Task.FromResult(details);
            status.NoteDetails(details);
            IReadOnlyList<string> shown = [];
            using IDisposable shows = SecondWindow.UseShow(window => { shown = ((PjAbout)window).Answers; window.Close(); return true; });
            Looks.ShowOutOfSight(main);
            Click(main.AAbout);
            Assert.EndsWith(ends, shown[^1], StringComparison.Ordinal);
            // an account that goes by the rules cannot read the folder, so it never has a reading
            if (rulesSayIt) { status.NotePaused(); }
            StopFound stop = new(true, TimeNotKnown: true);
            main.Apply(rulesSayIt ? null : new SnowflakeReading { State = ProxyState.PausedByUser, Stop = stop }, DateTimeOffset.Now);
            string line = main.AHero.Line;   // the main window never says another thing than About
            Assert.Equal((ends.Contains("stays off", StringComparison.Ordinal), ends == SafetyAnswers.StopBeforeYouGoAndAgain, ends == SafetyAnswers.StopFirst),
                (line == SnowflakeSummary.StaysOff, line == SnowflakeSummary.StoppedUntilARestart.Line, line.Length == 0));
            Assert.Equal((canApprove ? SafetyAnswers.All : SafetyAnswers.ForStandardAccount).SkipLast(1).Select(a => a.Text), shown.SkipLast(1));
            main.Close();
        }
        Assert.Equal(18, SafetyAnswers.StopBeforeYouGoAndAgain.Split(' ').Length);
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
    public void AboutShowsAnswersFoldedUnderTheirQuestions() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        Assert.Equal("Is it safe for me?", w.ASafe.Content);
        Assert.Equal("Is it safe for me", System.Windows.Automation.AutomationProperties.GetName(w.ASafe));   // the header without its question mark
        Assert.False(w.ASafe.IsChecked);   // closed: About's words on show stay few
        Assert.Equal(SafetyAnswers.All.Select(a => a.Text), w.Answers);
        TextBlock[] lines = [.. w.AAnswers.Children.OfType<TextBlock>()];
        Assert.Equal(SafetyAnswers.All.Count * 2, lines.Length);
        for (int i = 0; i < SafetyAnswers.All.Count; i++)
        {
            (TextBlock question, TextBlock answer) = (lines[i * 2], lines[(i * 2) + 1]);
            Assert.Equal((SafetyAnswers.All[i].Question, SafetyAnswers.All[i].Reply), (question.Text, answer.Text));
            Assert.Same(w.FindResource("Brand.Style.Text.Section"), question.Style);
            Assert.Same(w.FindResource("Brand.Style.Text.Secondary"), answer.Style);
            Assert.Equal(2, Sgc.Shell.Design.Heading.GetLevel(question));   // a screen reader goes from question to question
        }
        // the legal FAQ's button straight under the answer about the law
        int legal = w.AAnswers.Children.IndexOf(lines[(SafetyAnswers.All.ToList().IndexOf(SafetyAnswers.Legal) * 2) + 1]);
        Assert.Same(w.ALegalFaq, w.AAnswers.Children[legal + 1]);
        Assert.Equal("Open the legal FAQ", w.ALegalFaq.Content);
        Assert.Equal("Opens in your browser.", System.Windows.Automation.AutomationProperties.GetHelpText(w.ALegalFaq));
        // under its heading, above the legal lines
        StackPanel body = (StackPanel)w.AAnswers.Parent;
        Assert.Equal(body.Children.IndexOf((UIElement)w.ASafe.Parent) + 1, body.Children.IndexOf(w.AAnswers));
        Assert.True(body.Children.IndexOf(w.AAnswers) < body.Children.IndexOf(w.ALegal));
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
