// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PuddleJumper.Core;
using Sgc.Shell;
using PjConfirm = PuddleJumper.App.ConfirmWindow;

namespace PuddleJumper.App.Tests;

/// <summary>The question Puddle Jumper asks in a window of its own, in place of Windows' message box (issue sgc-labs/Chappaai#196).</summary>
public sealed class ConfirmWindowTests
{
    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>The text size of the question's title and of the Learn more header (the toggle in the disclosure's template), as drawn.</summary>
    private static (double Title, double Header) TitleAndHeaderSizes()
    {
        PjConfirm w = new(ConfirmCopy.RemoveSharing);
        Looks.ShowOutOfSight(w);
        ToggleButton header = PuddleJumper.App.Tests.Design.DrawnTree.Below(w.AMore).OfType<ToggleButton>().First();
        (double, double) sizes = (w.AQuestion.FontSize, header.FontSize);
        w.Close();
        return sizes;
    }

    [Fact]
    public void ItShowsTheSentenceAndTwoButtonsThatSayWhatTheyDo() => Sta.Run(() =>
    {
        PjConfirm w = new("Remove it?", "Remove sharing", "Keep it");
        Assert.Equal("Remove it?", w.AQuestion.Text);          // a sentence that is only a question is the question
        Assert.Equal(Visibility.Collapsed, w.ALine.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AMore.Visibility);
        Assert.Equal("Remove sharing", w.AYes.Content);
        Assert.Equal("Keep it", w.ANo.Content);
        Assert.Equal("Remove sharing", AutomationProperties.GetName(w.AYes));
        Assert.Equal("Keep it", AutomationProperties.GetName(w.ANo));
        Assert.NotEmpty(AutomationProperties.GetHelpText(w.AYes));
        Assert.NotEmpty(AutomationProperties.GetHelpText(w.ANo));
        Assert.Equal("Puddle Jumper", w.Title);
        Assert.Equal("Puddle Jumper", AutomationProperties.GetName(w));
        w.Close();
        Assert.Throws<ArgumentException>(() => new PjConfirm(" ", "Yes", "No"));
        Assert.Throws<ArgumentException>(() => new PjConfirm("Sure?", "", "No"));
    });

    [Fact]
    public void EnterAndEscAreTheSafeButtonAndGoingAheadNeedsTheOtherOne() => Sta.Run(() =>
    {
        PjConfirm w = new("Remove it?", "Remove sharing", "Keep it");
        Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);          // as the message box was: the default is no
        Assert.False(w.AYes.IsDefault || w.AYes.IsCancel);
        Looks.ShowOutOfSight(w);
        Assert.Same(w.ANo, Looks.Focused(w));                    // the keyboard starts on the safe button
        Assert.False(w.Chosen);
        Click(w.AYes);
        Assert.True(w.Chosen);
        Assert.True(Looks.DialogEndedByKey(new PjConfirm("Remove it?", "Remove sharing", "Keep it"), Looks.Esc));
        PjConfirm entered = new("Remove it?", "Remove sharing", "Keep it");
        Assert.True(Looks.DialogEndedByKey(entered, Looks.Enter));
        Assert.False(entered.Chosen);                            // Enter said no
    });

    [Fact]
    public void ANoticeHasTheOneButton() => Sta.Run(() =>
    {
        PjConfirm w = PjConfirm.Notice("It could not be opened.");
        Assert.True(w.IsNotice);
        Assert.Equal(Visibility.Collapsed, w.AYes.Visibility);
        Assert.Equal("OK", w.ANo.Content);
        Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);
        w.Close();
    });

    [Fact]
    public void TheTextFollowsWindowsTextSizeAndScrollsReachablyWhenTooLong() => Sta.Run(() =>
    {
        double at100 = new PjConfirm("x", "Yes", "No").ALine.FontSize;
        using (TextScale.Force(200))
        {
            PjConfirm big = new("x", "Yes", "No");
            Assert.Equal(at100 * 2, big.ALine.FontSize, 0.01);
            Assert.Equal(at100 * 2, big.AYes.FontSize, 0.01);
            big.Close();
        }
        (double title100, double header100) = TitleAndHeaderSizes();
        using (TextScale.Force(200))
        {
            (double title200, double header200) = TitleAndHeaderSizes();
            Assert.Equal(title100 * 2, title200, 0.01);     // the question's own title scales too
            Assert.Equal(header100 * 2, header200, 0.01);   // and so does the Learn more header
        }
        PjConfirm w = new(string.Join(" ", Enumerable.Repeat("A very long sentence that goes on.", 200)), "Yes", "No");
        w.MaxHeight = 300;
        Looks.ShowOutOfSight(w);
        Assert.True(w.AScroll.ScrollableHeight > 0);
        Assert.True(w.AScroll.IsTabStop);                         // the keyboard can scroll it
        w.Close();
    });

    [Fact]
    public void ItShowsTheQuestionOneLineAndLearnMoreClosedAndEveryWordIsTheCopys() => Sta.Run(() =>
    {
        ConfirmCopy copy = ConfirmCopy.RemoveSharing;
        PjConfirm w = new(copy);
        Assert.Equal(copy.Question, w.AQuestion.Text);
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(w.AQuestion));
        Assert.Equal(copy.Line, w.ALine.Text);
        Assert.Equal(Visibility.Visible, w.AMore.Visibility);
        Assert.False(w.AMore.IsExpanded);                          // closed until the person opens it
        Assert.Equal("Learn more", w.AMore.Header);
        Assert.Equal("Learn more", AutomationProperties.GetName(w.AMore));
        Assert.Equal(copy.More, w.AMoreText.Text);
        Assert.Equal(copy.Yes, w.AYes.Content);
        Assert.Equal(copy.No, w.ANo.Content);
        Assert.Same(w.TryFindResource("Brand.Style.Button.Primary"), w.ANo.Style);     // the safe button is the main one
        Assert.Same(w.TryFindResource("Brand.Style.Button.Secondary"), w.AYes.Style);
        w.Close();
    });

    [Theory]
    [InlineData(System.Windows.Input.Key.Enter)]
    [InlineData(System.Windows.Input.Key.Space)]
    public void EnterAndSpaceOnLearnMoreOpenAndCloseItAndNeverPressTheSafeButtonThatIsTheWindowsDefaultAndCancel(System.Windows.Input.Key key) => Sta.Run(() =>
    {
        PjConfirm w = new(ConfirmCopy.RemoveSharing);
        Looks.ShowOutOfSight(w);
        Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);
        System.Windows.Controls.Primitives.ToggleButton header = (System.Windows.Controls.Primitives.ToggleButton)w.AMore.Template.FindName("AHeader", w.AMore);
        _ = header.Focus();
        Assert.Same(header, Looks.Focused(w));
        Assert.True(Looks.Press(w, key));
        Assert.True(w.AMore.IsExpanded);
        Assert.False(w.Chosen);
        Assert.True(w.IsVisible);                                   // the window is still there: Keep it (default and cancel) was not pressed, so the person can read on
        Assert.True(Looks.Press(w, key));
        Assert.False(w.AMore.IsExpanded);
        Assert.True(w.IsVisible);
        w.Close();
    });
    /// <summary>The consequences that must be on the line, not behind Learn more, when the call site's sentence names them.</summary>
    private static readonly string[] OnTheLine = ["disconnected", "deleted", "for good", "stops for a moment"];

    /// <summary>The facts that may be behind Learn more but must not be lost.</summary>
    private static readonly string[] Kept = ["Chappa'ai", "Windows asks for your permission", "set it up again", "The totals are not", "Then Puddle Jumper closes", "Uninstall"];

    [Fact]
    public void EveryRealQuestionIsRecognisedHasButtonsThatSayWhatTheyDoAndLosesNoConsequenceTheCallSiteNames()
    {
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            ConfirmCopy copy = q.Copy;
            if (!q.Name.StartsWith("Tor", StringComparison.Ordinal)) { Assert.NotNull(ConfirmCopy.Known(q.Sentence, copy.No)); }   // the app's own question is recognised, not shown in the fallback shape
            Assert.NotEqual("Yes", copy.Yes);
            Assert.NotEqual("No", copy.No);
            Assert.NotEqual(copy.Yes, copy.No);
            Assert.EndsWith("?", copy.Question, StringComparison.Ordinal);
            Assert.NotEmpty(copy.Line);
            foreach (string term in OnTheLine.Where(t => q.Sentence.Contains(t, StringComparison.Ordinal)))
            {
                Assert.True(copy.Line.Contains(term, StringComparison.Ordinal), $"{q.Name}: the call site says \"{term}\" and it must be on the line, not behind Learn more");
            }
            foreach (string term in Kept.Where(t => q.Sentence.Contains(t, StringComparison.Ordinal)))
            {
                Assert.True((copy.Line + " " + copy.More).Contains(term, StringComparison.Ordinal), $"{q.Name}: \"{term}\" is in the call site's sentence and was lost");
            }
        }
    }

    private static string HelpOf(UIElement element) => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(element).GetHelpText();

    [Fact]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out (docs\review-checklist.md)
    public void EveryQuestionIsHeardAsTheWindowOpensAndTheButtonsSayOnlyWhatTheyDoAndTheKeepButtonSaysWhatItDoes() => Sta.Run(() =>
    {
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            PjConfirm w = new(q.Copy);
            List<UIElement> said = [];
            using (LiveRegion.Watch(said))
            {
                Looks.ShowOutOfSight(w);
                Assert.True(Sta.Until(() => said.Count >= 1), q.Name + ": the question was not announced as the window opened");
                _ = Sta.Until(() => said.Count > 1, TimeSpan.FromMilliseconds(400));   // and nothing follows it
            }
            string spoken = q.Copy.Question + " " + q.Copy.Line;
            Assert.Equal(spoken, q.Copy.Spoken);
            // what a screen reader gets from the automation tree: the question and its line as the window's description, and ONE live announcement raised as it opens (the question's name holds its line,
            // so two live announcements do not cut each other short; the keyboard's own announcement of the button it starts on is still made, and is not counted here)
            Assert.Equal(spoken, HelpOf(w));
            Assert.Equal([(UIElement)w.AQuestion], said);
            Assert.Equal(spoken, System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AQuestion).GetName());
            Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AQuestion));
            // and each button says only what it does: the Tor warnings are 60 to 80 words, which were read again at every Tab between the two buttons
            Assert.Equal(PjConfirm.GoesAheadHelp, HelpOf(w.AYes));
            Assert.True(HelpOf(w.ANo).Split(' ').Length <= 12, q.Name + ": " + HelpOf(w.ANo));
            Assert.Same(w.ANo, Looks.Focused(w));
            w.Close();
        }
        // "Keep what is there" still saves, and its help says so; the other "keep" saves nothing
        PjConfirm keep = new(ConfirmCopy.DeleteLogs(ConfirmCopy.KeepWhatIsThere));
        Assert.EndsWith("Your other changes are still saved.", HelpOf(keep.ANo), StringComparison.Ordinal);
        keep.Close();
        PjConfirm keepNothing = new(ConfirmCopy.DeleteLogs("Keep them"));
        Assert.EndsWith("Nothing is saved.", HelpOf(keepNothing.ANo), StringComparison.Ordinal);
        keepNothing.Close();
        PjConfirm plain = new(ConfirmCopy.RemoveSharing);
        Assert.EndsWith("Changes nothing.", HelpOf(plain.ANo), StringComparison.Ordinal);
        plain.Close();
        PjConfirm notice = PjConfirm.Notice("It could not be opened.");
        List<UIElement> noticeSaid = [];
        using (LiveRegion.Watch(noticeSaid))
        {
            Looks.ShowOutOfSight(notice);
            Assert.True(Sta.Until(() => noticeSaid.Count >= 1), "the notice was not announced as the window opened");
        }
        Assert.Equal([(UIElement)notice.ALine], noticeSaid);   // a notice is its sentence, said as it opens
        Assert.Equal("Closes this message.", HelpOf(notice.ANo));
        Assert.Equal("It could not be opened.", HelpOf(notice));
        notice.Close();
    });

    [Fact]
    public void ANoticeIsTheSentenceAndOneButtonWithNoQuestion() => Sta.Run(() =>
    {
        PjConfirm w = PjConfirm.Notice(AppUninstall.PressUninstall);
        Assert.Equal(Visibility.Collapsed, w.AQuestion.Visibility);
        Assert.Equal(AppUninstall.PressUninstall, w.ALine.Text);   // said whole, nothing behind Learn more
        Assert.Equal(Visibility.Collapsed, w.AMore.Visibility);
        w.Close();
    });

    [Fact]
    public void ASentenceWithAParagraphShowsTheLastAsTheQuestionAndKeepsTheWarningWhole() => Sta.Run(() =>
    {
        string warning = TorOnPc.Warning([new("T", "tor.exe --defaults-torrc x", null)]) ?? throw new InvalidOperationException("no warning");
        PjConfirm w = new(warning + Environment.NewLine + Environment.NewLine + "Do you want to set it up anyway?", "Set it up anyway", "Do not set it up");
        Assert.Equal("Do you want to set it up anyway?", w.AQuestion.Text);
        Assert.Equal(warning, w.ALine.Text);                       // a warning is never shortened or hidden
        Assert.Equal(Visibility.Collapsed, w.AMore.Visibility);
        w.Close();
    });

    /// <summary>The sentences the Settings window asks today are the ones the design's four dialogs, and the one for a changed limit, replace.</summary>
    [Fact]
    public void EveryQuestionTheAppAsksIsShownInTheDesignsWordsAndLosesNoConsequence()
    {
        ConfirmCopy remove = ConfirmCopy.Known(SettingsWindow.RemoveQuestion, "Keep it") ?? throw new InvalidOperationException();
        Assert.Equal("Remove sharing from this PC?", remove.Question);
        Assert.Equal("Remove sharing", remove.Yes);
        Assert.Equal("Keep it", remove.No);
        Assert.Contains("disconnected", remove.Line, StringComparison.Ordinal);        // who is affected, and what goes, is on show and not behind Learn more
        Assert.Contains("deleted", remove.Line, StringComparison.Ordinal);
        Assert.Contains("removed for Chappa'ai too", remove.More, StringComparison.Ordinal);
        Assert.Contains("set it up again later", remove.More, StringComparison.Ordinal);
        Assert.Contains("Windows asks for your permission", remove.More, StringComparison.Ordinal);
        Assert.Contains("Puddle Jumper stays", remove.More, StringComparison.Ordinal);

        foreach (UninstallKind kind in Enum.GetValues<UninstallKind>())
        {
            ConfirmCopy app = ConfirmCopy.Known(AppUninstall.Question(new AppUninstallPlan(kind, null)), AppUninstall.NoLabel) ?? throw new InvalidOperationException();
            Assert.Equal("Remove Puddle Jumper from this PC?", app.Question);
            Assert.Equal(AppUninstall.YesLabel, app.Yes);
            Assert.Equal(AppUninstall.NoLabel, app.No);
            Assert.Contains("Sharing is removed first", app.Line, StringComparison.Ordinal);
            Assert.Contains("disconnected", app.Line, StringComparison.Ordinal);
            Assert.Contains("deleted", app.Line, StringComparison.Ordinal);   // what is deleted is on show, not behind Learn more
            Assert.Contains("removed for Chappa'ai too", app.More, StringComparison.Ordinal);
            Assert.Contains("Windows asks for your permission for each", app.More, StringComparison.Ordinal);
            Assert.Contains("set it up again later", app.More, StringComparison.Ordinal);
            string how = kind == UninstallKind.Package ? "Windows removes it" : "Uninstall";   // what happens second differs between the two, and it is said
            Assert.Contains(how, app.Line + " " + app.More, StringComparison.Ordinal);
            Assert.Contains("its own files and totals are deleted, not yours", app.Line, StringComparison.Ordinal);
        }
        // #12: "its files" could be read as the person's own files; the line says whose (the removal deletes the service, its record of what happens, its speed limit
        // and its own folder, SnowflakeRemove, and the app's own install folder: nothing of the person's)
        Assert.Contains("its own files and totals are deleted, not yours", remove.Line, StringComparison.Ordinal);

        ConfirmCopy logs = ConfirmCopy.Known(SettingsWindow.DeleteLogsQuestion, "Keep what is there") ?? throw new InvalidOperationException();
        Assert.Equal("Delete the logs?", logs.Question);
        Assert.Equal("Delete logs", logs.Yes);
        Assert.Equal("Keep what is there", logs.No);                // saying no while turning logs off still saves, and the button says so
        Assert.Contains("deleted for good", logs.Line, StringComparison.Ordinal);       // what the question does, on show
        Assert.Contains("The totals are not", logs.Line, StringComparison.Ordinal);
        Assert.DoesNotContain("other changes", logs.Line, StringComparison.Ordinal);       // nothing else is waiting to be saved: nothing to say
        ConfirmCopy logsAndSave = ConfirmCopy.Known(SettingsWindow.DeleteLogsAndSaveQuestion, "Keep what is there") ?? throw new InvalidOperationException();
        Assert.Contains("Your other changes in this window are saved with it", logsAndSave.Line, StringComparison.Ordinal);   // Delete logs saves the rest of what was edited: said before agreeing
        Assert.Contains("Windows asks for your permission with the save", logs.More, StringComparison.Ordinal);
        Assert.DoesNotContain("either way", logs.Line, StringComparison.Ordinal);       // the button does not save when it is answered no: it must not say that logs are turned off either way
        // sgc-labs/Chappaai#286: Save with logs turned off goes on to save whichever button is pressed, and the line says so, on show and not behind Learn more
        ConfirmCopy turnsOff = ConfirmCopy.Known(SettingsWindow.DeleteLogsWhenSavingQuestion, ConfirmCopy.KeepWhatIsThere) ?? throw new InvalidOperationException();
        Assert.Equal("Delete the logs?", turnsOff.Question);
        Assert.Equal(ConfirmCopy.KeepWhatIsThere, turnsOff.No);
        Assert.Contains("Turning logs off is saved either way.", turnsOff.Line, StringComparison.Ordinal);
        Assert.DoesNotContain("either way", turnsOff.More, StringComparison.Ordinal);
        Assert.Contains("deleted for good", turnsOff.Line, StringComparison.Ordinal);
        Assert.Contains("The totals are not", turnsOff.Line, StringComparison.Ordinal);
        Assert.Equal(ConfirmCopy.DeleteLogs(ConfirmCopy.KeepWhatIsThere, turnsOff: true), turnsOff);

        ConfirmCopy update = ConfirmCopy.UpdateCountries("Update the list of countries");
        Assert.Equal("Update the list of countries?", update.Question);
        Assert.Equal("Update", update.Yes);
        Assert.Equal("Not now", update.No);
        Assert.Contains("stops for a moment", update.Line, StringComparison.Ordinal);   // the consequence is on show
        Assert.Contains("disconnected", update.Line, StringComparison.Ordinal);
        Assert.Contains("If sharing is paused, it runs for up to 30 seconds", update.More, StringComparison.Ordinal);   // what a paused sharing does (#62), behind Learn more for the word budget
        Assert.Contains("Windows asks for your permission", update.More, StringComparison.Ordinal);
        Assert.Equal("Add", ConfirmCopy.UpdateCountries("Add the list of countries").Yes);
    }

    /// <summary>What the Settings window asks must be recognised from the words the code gives it, so a change to them that this does not follow fails here.</summary>
    [Fact]
    public void TheCapacityWarningTheFormGivesIsTheOneTheDialogRecognisesAndShowsWhole()
    {
        SnowflakeSettingsForm form = new(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0) { People = 5 };
        string warning = form.Warning ?? throw new InvalidOperationException("no warning for a changed number of people");
        Assert.StartsWith(ConfirmCopy.CapacityWarningStart, warning, StringComparison.Ordinal);
        ConfirmCopy copy = ConfirmCopy.Known(warning, "Do not save") ?? throw new InvalidOperationException("the warning is not recognised");
        Assert.Equal(warning, copy.Line);                          // the whole warning, on show
        Assert.Equal("Do not save", copy.No);
    }

    [Fact]
    public void NoWindowsMessageBoxIsLeftInPuddleJumper()
    {
        string dir = Repo.File("src/PuddleJumper.App");
        foreach (string file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("MessageBox", File.ReadAllText(file), StringComparison.Ordinal);   // Windows' box ignores Text size
        }
    }
}

/// <summary>
/// Every confirmation the app can show, built the way the app builds it: from the sentences and button labels its call sites pass (<c>SettingsWindow</c> and <c>MainWindow</c>, and
/// the warnings their forms and checks really give), through <see cref="ConfirmCopy.For"/>. The vocabulary and the word-budget tests read them, so they are never held to words
/// that are not what a person is shown.
/// </summary>
internal static class ConfirmCopies
{
    /// <summary>One question as the app asks it: what the call site passes, and what a person is shown.</summary>
    /// <param name="Name">What to call it in a failure message.</param>
    /// <param name="Sentence">The sentence the call site passes.</param>
    /// <param name="Copy">The words shown for it.</param>
    internal sealed record Real(string Name, string Sentence, ConfirmCopy Copy);

    private static Real Ask(string name, string sentence, string yes, string no) => new(name, sentence, ConfirmCopy.For(sentence, yes, no));

    private static string CapacityWarning()
    {
        SnowflakeSettingsForm form = new(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0) { People = 5 };
        return form.Warning ?? throw new InvalidOperationException("no warning for a changed number of people");
    }

    private static string TorWarning(string? text) =>
        TorOnPc.Warning([new("T", "tor.exe -f x", text)]) ?? throw new InvalidOperationException("no Tor warning");

    /// <summary>Each question, with the sentence and labels its call site really passes.</summary>
    internal static IReadOnlyList<Real> Questions { get; } =
    [
        Ask("Remove sharing", SettingsWindow.RemoveQuestion, "Remove sharing", "Keep it"),
        Ask("Remove Puddle Jumper (package)", AppUninstall.Question(new AppUninstallPlan(UninstallKind.Package, null)), AppUninstall.YesLabel, AppUninstall.NoLabel),
        Ask("Remove Puddle Jumper (installed apps)", AppUninstall.Question(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null)), AppUninstall.YesLabel, AppUninstall.NoLabel),
        Ask("Delete the logs (button)", SettingsWindow.DeleteLogsQuestion, "Delete them", "Keep them"),
        Ask("Delete the logs (turning logs off)", SettingsWindow.DeleteLogsWhenSavingQuestion, "Delete them", ConfirmCopy.KeepWhatIsThere),
        Ask("Delete the logs (button, other changes saved with it)", SettingsWindow.DeleteLogsAndSaveQuestion, "Delete them", "Keep them"),
        Ask("Update sharing", SettingsWindow.UpdateSharingQuestion, "Update sharing", "Not now"),
        Ask("Open the new version", UpdatedWhileOpen.Sentence, UpdatedWhileOpen.Button, "Not now"),
        Ask("Close Settings without saving", SettingsWindow.CloseUnsavedQuestion, SettingsWindow.CloseUnsavedYes, SettingsWindow.CloseUnsavedNo),
        Ask("Update the list of countries", SettingsWindow.CountriesQuestion("Update the list of countries"), "Continue", "Not now"),
        Ask("Add the list of countries", SettingsWindow.CountriesQuestion("Add the list of countries"), "Continue", "Not now"),
        Ask("Changed number of people", CapacityWarning(), "Save the change", "Do not save"),
        Ask("Tor bridge warning", MainWindow.TorQuestion(TorWarning("BridgeRelay 1")), MainWindow.TorYes, MainWindow.TorNo),
        Ask("Tor unreadable warning", MainWindow.TorQuestion(TorWarning(null)), MainWindow.TorYes, MainWindow.TorNo),
        Ask("Tor could not be checked warning", MainWindow.TorQuestion(TorOnPc.CouldNotCheckWarning), MainWindow.TorYes, MainWindow.TorNo),
    ];

    /// <summary>The words of each question.</summary>
    internal static IReadOnlyList<ConfirmCopy> All { get; } = [.. Questions.Select(q => q.Copy)];
}

