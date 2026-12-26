// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>What the progress window is doing.</summary>
public enum ProgressStage
{
    /// <summary>A step is under way.</summary>
    Working,

    /// <summary>It finished.</summary>
    Done,

    /// <summary>The job did not finish, and what went wrong is something a button can fix or a person can retry.</summary>
    Failed,
}

/// <summary>The progress window as a mock-up (gallery only).</summary>
public partial class ProgressMock : UserControl
{
    /// <summary>Makes the mock-up in one stage.</summary>
    /// <param name="stage">The stage.</param>
    public ProgressMock(ProgressStage stage)
    {
        InitializeComponent();
        AHero.Style = BrandParts.Style("StateLine.Statement");
        Stage = stage;
        switch (stage)
        {
            case ProgressStage.Working:
                ASay.Text = "Setting the speed limit…";
                ABar.Value = 0.5;
                break;
            case ProgressStage.Done:
                AHero.Level = SummaryLevel.Good;
                AHero.Headline = RefusalFixes.Saved.Done;
                AHero.Visibility = Visibility.Visible;
                ASay.Visibility = Visibility.Collapsed;
                ABar.Visibility = Visibility.Collapsed;
                AButtons.Visibility = Visibility.Visible;
                break;
            default:
                AHero.Level = SummaryLevel.Problem;
                AHero.Headline = RefusalFixes.Saved.Failed;
                AHero.Visibility = Visibility.Visible;
                AHero.Line = ElevatedRunner.PutBack;   // the reason is the statement's own line; the sentence is hidden, as on success
                ASay.Text = AHero.Line;
                ASay.Visibility = Visibility.Collapsed;
                ABar.Visibility = Visibility.Collapsed;
                AButtons.Visibility = Visibility.Visible;
                break;
        }
    }

    /// <summary>The stage shown.</summary>
    public ProgressStage Stage { get; }
}

/// <summary>About as a mock-up (gallery only).</summary>
public partial class AboutMock : UserControl
{
    /// <summary>Makes the mock-up; <paramref name="smallPrintOpen"/> opens the legal disclosure.</summary>
    /// <param name="smallPrintOpen">Whether the disclosure is open.</param>
    public AboutMock(bool smallPrintOpen = false)
    {
        InitializeComponent();
        ABanner.Mark = Scenes.Mark(96);
        AVersion.Text = "Version " + AboutWindow.VersionOf(typeof(AboutWindow).Assembly);   // the version this build is, as About shows it
        ASnowflake.Text = AboutWindow.SnowflakeText;   // the real window's words
        // the answers behind "Is it safe for me?", the real window's words and look: each question a heading with its answer under it, the legal FAQ under the answer about the law
        AAnswers.Children.Remove(ALegalFaq);
        foreach (SafetyAnswers.Answer answer in SafetyAnswers.All)
        {
            _ = AAnswers.Children.Add(new TextBlock { Text = answer.Question, Style = (Style)FindResource("Brand.Style.Text.Section"), Margin = new Thickness(0, AAnswers.Children.Count == 0 ? 4 : 12, 0, 0) });
            _ = AAnswers.Children.Add(new TextBlock { Text = answer.Reply, Style = (Style)FindResource("Brand.Style.Text.Secondary"), Margin = new Thickness(0, 4, 0, 0) });
            if (answer == SafetyAnswers.Legal) { _ = AAnswers.Children.Add(ALegalFaq); }
        }
        ASmallPrint.IsExpanded = smallPrintOpen;
    }
}

/// <summary>A confirmation as a mock-up (gallery only).</summary>
public partial class ConfirmMock : UserControl
{
    /// <summary>Makes the removal question, the strongest of them.</summary>
    public ConfirmMock()
    {
        InitializeComponent();
        ConfirmCopy copy = ConfirmWords.RemoveApp();   // the real dialog's words, so the picture can never drift from the app
        AQuestion.Text = copy.Question;
        AText.Text = copy.Line;
        AMoreText.Text = copy.More;
        AYes.Content = copy.Yes;
        ANo.Content = copy.No;
    }
}
