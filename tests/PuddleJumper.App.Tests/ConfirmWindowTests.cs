// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using PuddleJumper.Core;
using Sgc.Shell;
using PjConfirm = Sgc.Shell.ConfirmWindow;

namespace PuddleJumper.App.Tests;

/// <summary>The question Puddle Jumper asks in a window of its own, in place of Windows' message box.</summary>
public sealed class ConfirmWindowTests
{
    // The generic behaviour of the window (buttons, keys, text size, Learn more, announcements) is tested in sgc-shared, with sample words: tests\Sgc.Shell.Tests\ConfirmWindowTests.cs.

    [Fact]
    public void EveryQuestionHasPlainButtonsAndALine()
    {
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            ConfirmCopy copy = q.Copy;
            Assert.NotEqual("Yes", copy.Yes);
            Assert.NotEqual("No", copy.No);
            Assert.NotEqual(copy.Yes, copy.No);
            // the Tor warnings lead with what was found, a statement ("This PC has a Tor bridge"), and their buttons carry the choice (#277); every other heading asks
            if (!q.Name.StartsWith("Tor ", StringComparison.Ordinal)) { Assert.EndsWith("?", copy.Question, StringComparison.Ordinal); }
            Assert.NotEmpty(copy.Line);
        }
    }

    private static string HelpOf(UIElement element) => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(element).GetHelpText();

    [Fact]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out (docs\review-checklist.md)
    public void EveryQuestionIsHeardAsTheWindowOpensAndTheButtonsSayOnlyWhatTheyDoAndTheKeepButtonSaysWhatItDoes() => Sta.Run(() =>
    {
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            PjConfirm w = new(MainWindow.AppName, q.Copy);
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
            Assert.Equal(q.Copy.AsksForPermission ? PjConfirm.AsksForPermissionHelp : PjConfirm.GoesAheadHelp, HelpOf(w.AYes));
            Assert.True(HelpOf(w.ANo).Split(' ').Length <= 12, q.Name + ": " + HelpOf(w.ANo));
            Assert.Same(q.Copy.GoesAheadIsMain ? w.AYes : w.ANo, Looks.Focused(w));   // the keyboard starts on the main button, which is the safe choice either way
            w.Close();
        }
        // "Keep what is there" still saves, and its help says so; the other "keep" saves nothing
        PjConfirm keep = new(MainWindow.AppName, ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere));
        Assert.EndsWith("Your other changes are still saved.", HelpOf(keep.ANo), StringComparison.Ordinal);
        keep.Close();
        PjConfirm keepNothing = new(MainWindow.AppName, ConfirmWords.DeleteLogs("Keep the logs"));
        Assert.EndsWith("Nothing is saved.", HelpOf(keepNothing.ANo), StringComparison.Ordinal);
        keepNothing.Close();
        PjConfirm plain = new(MainWindow.AppName, ConfirmWords.RemoveSharing);
        Assert.EndsWith("Changes nothing.", HelpOf(plain.ANo), StringComparison.Ordinal);
        plain.Close();
        PjConfirm notice = PjConfirm.Notice(MainWindow.AppName, "It could not be opened.");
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
    public void ANoticeIsShownWholeWithCloseOrAFix() => Sta.Run(() =>
    {
        UninstallNotice press = AppUninstall.PressUninstall;
        PjConfirm w = PjConfirm.Notice(MainWindow.AppName, press.Statement, press.Text, press.Fix);
        Assert.Equal(press.Statement, w.AQuestion.Text);
        Assert.Equal(press.Text, w.ALine.Text);   // said whole, nothing behind Learn more
        Assert.Equal(Visibility.Collapsed, w.AMore.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AYes.Visibility);   // no fix: Close alone
        Assert.Equal(PjConfirm.CloseLabel, w.ANo.Content);
        w.Close();

        UninstallNotice fix = AppUninstall.CouldNotStart;
        PjConfirm f = PjConfirm.Notice(MainWindow.AppName, fix.Statement, fix.Text, fix.Fix);
        Assert.Equal(fix.Statement, f.AQuestion.Text);
        Assert.Equal(AppUninstall.OpenInstalledAppsLabel, f.AYes.Content);
        Assert.True(f.AYes.IsDefault);
        Assert.Equal(PjConfirm.CloseLabel, f.ANo.Content);
        f.Close();
    });

    [Fact]
    public void TheTorWarningIsShownWholeUnderWhatWasFound() => Sta.Run(() =>
    {
        string warning = TorOnPc.Warning([new("T", "tor.exe --defaults-torrc x", null)]) ?? throw new InvalidOperationException("no warning");
        PjConfirm w = new(MainWindow.AppName, ConfirmWords.TorOnThisPc(warning));
        Assert.Equal("Tor is set up on this PC", w.AQuestion.Text);
        Assert.Equal(warning, w.ALine.Text);                       // a warning is never shortened or hidden
        Assert.Equal(Visibility.Collapsed, w.AMore.Visibility);
        Assert.Equal("Start sharing anyway", w.AYes.Content);
        Assert.Equal("Do not start sharing", w.ANo.Content);
        w.Close();
        PjConfirm b = new(MainWindow.AppName, ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning));
        Assert.Equal("This PC has a Tor bridge", b.AQuestion.Text);
        Assert.Equal(TorOnPc.BridgeWarning, b.ALine.Text);
        Assert.Equal(Visibility.Visible, b.AMore.Visibility);   // what a bridge is, behind Learn more
        b.Close();
    });

    /// <summary>What the Settings window and the main window hand the dialog: the design's words, buttons included, and no consequence lost.</summary>
    [Fact]
    public void QuestionsKeepTheDesignsWordsAndConsequences()
    {
        ConfirmCopy remove = ConfirmWords.RemoveSharing;
        Assert.Equal("Remove sharing from this PC?", remove.Question);
        Assert.Equal("Remove sharing", remove.Yes);
        Assert.Equal("Keep it", remove.No);
        Assert.Contains("moves to another volunteer's computer", remove.Line, StringComparison.Ordinal);        // who is affected, and what goes, is on show and not behind Learn more
        Assert.Contains("deleted", remove.Line, StringComparison.Ordinal);
        // the line says first that the app stays, and names the sharing program, so it cannot be read as Puddle Jumper itself going
        Assert.StartsWith("Puddle Jumper stays.", remove.Line, StringComparison.Ordinal);
        Assert.Contains("the sharing program and its settings, logs and totals are deleted", remove.Line, StringComparison.Ordinal);
        Assert.DoesNotContain("Chappa'ai", remove.More, StringComparison.Ordinal);
        Assert.Contains("start sharing again later", remove.More, StringComparison.Ordinal);
        Assert.Contains("Windows asks for your permission", remove.More, StringComparison.Ordinal);

        foreach (UninstallKind kind in Enum.GetValues<UninstallKind>())
        {
            ConfirmCopy app = ConfirmWords.RemoveApp(kind);
            Assert.Equal("Remove Puddle Jumper from this PC?", app.Question);
            Assert.Equal(AppUninstall.YesLabel, app.Yes);
            Assert.Equal(AppUninstall.NoLabel, app.No);
            Assert.Contains("Sharing is removed first", app.Line, StringComparison.Ordinal);
            Assert.Contains("moved to another volunteer's computer", app.Line, StringComparison.Ordinal);
            Assert.Contains("deleted", app.Line, StringComparison.Ordinal);   // what is deleted is on show, not behind Learn more
            Assert.DoesNotContain("Chappa'ai", app.More, StringComparison.Ordinal);
            Assert.Contains("Windows asks for your permission for each", app.More, StringComparison.Ordinal);
            Assert.Contains("start sharing again later", app.More, StringComparison.Ordinal);
            string how = kind == UninstallKind.Package ? "Windows removes it" : "Uninstall";   // what happens second differs between the two, and it is said
            Assert.Contains(how, app.Line + " " + app.More, StringComparison.Ordinal);
            Assert.Contains("its program, settings, logs and totals are deleted", app.Line, StringComparison.Ordinal);
        }
        // the line names what is deleted instead of saying "not yours" (the removal deletes the service, its record of what happens, its speed limit
        // and its own folder, SnowflakeRemove, and the app's own install folder: nothing of the person's)

        ConfirmCopy logs = ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere);
        Assert.Equal("Delete the logs?", logs.Question);
        Assert.Equal("Delete logs", logs.Yes);
        Assert.Equal("Keep what is there", logs.No);                // saying no while turning logs off still saves, and the button says so
        Assert.Contains("deleted for good", logs.Line, StringComparison.Ordinal);       // what the question does, on show
        Assert.Contains("The totals are not", logs.Line, StringComparison.Ordinal);
        Assert.DoesNotContain("other changes", logs.Line, StringComparison.Ordinal);       // nothing else is waiting to be saved: nothing to say
        ConfirmCopy logsAndSave = ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, savesOthers: true);
        Assert.Contains("Your other changes in this window are saved with it", logsAndSave.Line, StringComparison.Ordinal);   // Delete logs saves the rest of what was edited: said before agreeing
        Assert.Contains("Windows asks for your permission first", logs.More, StringComparison.Ordinal);
        Assert.DoesNotContain("either way", logs.Line, StringComparison.Ordinal);       // the button does not save when it is answered no: it must not say that logs are turned off either way
        // Save with logs turned off goes on to save whichever button is pressed, and the line says so, on show and not behind Learn more
        ConfirmCopy turnsOff = ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true);
        Assert.Equal("Delete the logs?", turnsOff.Question);
        Assert.Equal(ConfirmWords.KeepWhatIsThere, turnsOff.No);
        Assert.Contains("Turning logs off is saved either way.", turnsOff.Line, StringComparison.Ordinal);
        Assert.DoesNotContain("either way", turnsOff.More, StringComparison.Ordinal);
        Assert.Contains("deleted for good", turnsOff.Line, StringComparison.Ordinal);
        Assert.Contains("The totals are not", turnsOff.Line, StringComparison.Ordinal);

        ConfirmCopy updateSharing = ConfirmWords.UpdateSharing;
        Assert.Equal("Update Snowflake", updateSharing.Yes);
        Assert.Contains("Anyone being helped moves to another volunteer's computer after a short pause", updateSharing.Line, StringComparison.Ordinal);   // the cost is on the line
        Assert.Contains("up to 30 seconds first", updateSharing.Line, StringComparison.Ordinal);
        Assert.Contains("Windows asks for your permission", updateSharing.More, StringComparison.Ordinal);
        Assert.Equal((ConfirmWords.CloseUnsavedYes, ConfirmWords.CloseUnsavedNo), (ConfirmWords.CloseUnsaved.Yes, ConfirmWords.CloseUnsaved.No));
        Assert.Equal((UpdatedWhileOpen.Button, "Not now"), (ConfirmWords.OpenNewVersion.Yes, ConfirmWords.OpenNewVersion.No));

        ConfirmCopy update = ConfirmWords.UpdateCountries("Update the list of countries");
        Assert.Equal("Update the list of countries?", update.Question);
        Assert.Equal("Update", update.Yes);
        Assert.Equal("Not now", update.No);
        Assert.Contains("stops for a moment", update.Line, StringComparison.Ordinal);   // the consequence is on show
        Assert.Contains("moves to another volunteer's computer", update.Line, StringComparison.Ordinal);   // the same restart as Update Snowflake
        Assert.Contains("If sharing was paused, it runs for up to 30 seconds first", update.Line, StringComparison.Ordinal);   // what a paused sharing does, on show with who is moved
        Assert.Contains("Windows asks for your permission", update.More, StringComparison.Ordinal);
        Assert.Equal("Add", ConfirmWords.UpdateCountries("Add the list of countries").Yes);
    }

    /// <summary>The warning for a lowered number of people is the form's own sentence, shown whole as the line.</summary>
    [Fact]
    public void TheCapacityWarningTheFormGivesIsTheLineWhole()
    {
        SnowflakeSettingsForm form = new(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0) { People = 5 };
        string warning = form.Warning ?? throw new InvalidOperationException("no warning for a changed number of people");
        ConfirmCopy copy = ConfirmWords.SaveDisconnects(warning, ConfirmWords.DoNotSave);
        Assert.Equal(warning, copy.Line);                          // the whole warning, on show
        Assert.Equal("Do not save", copy.No);
        Assert.Equal("Save the change", copy.Yes);
        Assert.True(copy.AsksForPermission);                       // the save goes straight to the helper: its yes wears the shield
        Assert.Equal("Windows asks for your permission next.", copy.More);
    }

    /// <summary>Tor asked about before the setup notice leads to the notice, so that yes wears no shield; asked again after the helper found it, the yes goes straight to the helper and wears it.</summary>
    [Fact]
    public void TheTorQuestionWearsTheShieldOnlyWhenItsYesGoesStraightToTheHelper()
    {
        ConfirmCopy first = ConfirmWords.TorOnThisPc(TorOnPc.CouldNotCheckWarning);
        Assert.False(first.AsksForPermission);
        Assert.Equal(string.Empty, first.More);
        ConfirmCopy again = ConfirmWords.TorOnThisPc(TorOnPc.FoundAfterAllWarning, asksForPermission: true);
        Assert.True(again.AsksForPermission);
        Assert.Equal("Windows asks for your permission next.", again.More);
        ConfirmCopy bridge = ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning, asksForPermission: true);
        Assert.Equal(TorOnPc.LearnMore(TorOnPc.BridgeWarning) + " Windows asks for your permission next.", bridge.More);   // what a bridge is, then what comes next
    }

    [Fact]
    public void AQuestionWhoseActionIsTheExpectedChoiceMakesItTheMainButtonAndARemovalNeverIs() => Sta.Run(() =>
    {
        string[] expected =
        [
            "Update Snowflake", "Finish updating Snowflake", "Replace Snowflake", "Put back Snowflake", "Open the new version",
            "Update the list of countries", "Add the list of countries", "Changed number of people",
        ];
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            bool main = Array.IndexOf(expected, q.Name) >= 0;
            Assert.False(q.Copy.Removes && q.Copy.GoesAheadIsMain, q.Name + ": a removal is never the main button");
            Assert.Equal(main, q.Copy.GoesAheadIsMain);   // every other question, the removals and the two that keep the safe way out first, stays safe-first
            PjConfirm w = new(MainWindow.AppName, q.Copy);
            Assert.Same(w.TryFindResource(main ? "Brand.Style.Button.Primary" : q.Copy.Removes ? "Brand.Style.Button.QuietDanger" : "Brand.Style.Button.Secondary"), w.AYes.Style);
            if (main)
            {
                Assert.True(w.AYes.IsDefault && !w.AYes.IsCancel, q.Name);
                Assert.True(w.ANo.IsCancel && !w.ANo.IsDefault, q.Name);
                Assert.Same(w.TryFindResource("Brand.Style.Button.Secondary"), w.ANo.Style);
                Assert.True(((System.Windows.Controls.Panel)w.AYes.Parent).Children.IndexOf(w.AYes) > ((System.Windows.Controls.Panel)w.AYes.Parent).Children.IndexOf(w.ANo), q.Name + ": the main button is rightmost");
            }
            else
            {
                Assert.True(w.ANo.IsDefault && w.ANo.IsCancel, q.Name);
                Assert.False(w.AYes.IsDefault, q.Name);
            }
            w.Close();
        }
    });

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
/// Every confirmation the app can show, built the way the app builds it: the same <see cref="ConfirmCopy"/> the Settings window and the main window hand the dialog (and the warnings their
/// forms and checks really give). The vocabulary and the word-budget tests read them, so they are never held to words that are not what a person is shown.
/// </summary>
internal static class ConfirmCopies
{
    /// <summary>One question as the app asks it.</summary>
    /// <param name="Name">What to call it in a failure message.</param>
    /// <param name="Copy">The words shown for it.</param>
    internal sealed record Real(string Name, ConfirmCopy Copy);

    private static string CapacityWarning()
    {
        SnowflakeSettingsForm form = new(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0) { People = 5 };
        return form.Warning ?? throw new InvalidOperationException("no warning for a changed number of people");
    }

    private static string TorWarning(string? text) =>
        TorOnPc.Warning([new("T", "tor.exe -f x", text)]) ?? throw new InvalidOperationException("no Tor warning");

    /// <summary>Each question, as its call site builds it.</summary>
    internal static IReadOnlyList<Real> Questions { get; } =
    [
        new("Remove sharing", ConfirmWords.RemoveSharing),
        new("Remove Puddle Jumper (package)", ConfirmWords.RemoveApp(UninstallKind.Package)),
        new("Remove Puddle Jumper (installed apps)", ConfirmWords.RemoveApp(UninstallKind.InstalledAppsPage)),
        new("Remove sharing (helping nobody)", ConfirmWords.RemoveSharingFor(false)),
        new("Remove Puddle Jumper (package, helping nobody)", ConfirmWords.RemoveApp(UninstallKind.Package, helping: false)),
        new("Remove Puddle Jumper (installed apps, helping nobody)", ConfirmWords.RemoveApp(UninstallKind.InstalledAppsPage, helping: false)),
        new("Remove another account's sharing (helping nobody)", ConfirmWords.RemoveOthersSharingFor(false)),
        new("Delete the logs (button)", ConfirmWords.DeleteLogs(ConfirmWords.KeepThem)),
        new("Delete the logs (turning logs off)", ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true)),
        new("Delete the logs (button, other changes saved with it)", ConfirmWords.DeleteLogs(ConfirmWords.KeepThem, savesOthers: true)),
        new("Update Snowflake", ConfirmWords.UpdateSharing),
        new("Finish updating Snowflake", ConfirmWords.FinishUpdate),
        new("Replace Snowflake", ConfirmWords.ReplaceSharing),
        new("Put back Snowflake", ConfirmWords.PutBackSharing),
        new("Remove what is left", ConfirmWords.RemoveLeftover),
        new("Remove another account's sharing", ConfirmWords.RemoveOthersSharing),
        new("Open the new version", ConfirmWords.OpenNewVersion),
        new("Close Settings without saving", ConfirmWords.CloseUnsaved),
        new("Update the list of countries", ConfirmWords.UpdateCountries("Update the list of countries")),
        new("Add the list of countries", ConfirmWords.UpdateCountries("Add the list of countries")),
        new("Changed number of people", ConfirmWords.SaveDisconnects(CapacityWarning(), ConfirmWords.DoNotSave)),
        new("Tor bridge warning", ConfirmWords.TorOnThisPc(TorWarning("BridgeRelay 1"))),
        new("Tor unreadable warning", ConfirmWords.TorOnThisPc(TorWarning(null))),
        new("Tor could not be checked warning", ConfirmWords.TorOnThisPc(TorOnPc.CouldNotCheckWarning)),
        new("Tor found after all", ConfirmWords.TorOnThisPc(TorOnPc.FoundAfterAllWarning, asksForPermission: true)),
        new("Tor bridge found after all", ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning, asksForPermission: true)),
    ];

    /// <summary>The words of each question.</summary>
    internal static IReadOnlyList<ConfirmCopy> All { get; } = [.. Questions.Select(q => q.Copy)];
}
