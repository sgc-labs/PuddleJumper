// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's "Save a record for troubleshooting" button (issues sgc-labs/Chappaai#180, sgc-labs/Chappaai#252): a record of what the helper did, to a file the person chooses, with nothing about their PC in it.</summary>
public sealed class PjAboutSupportReportTests
{
    private const string Log = "run 2026-12-02T10:15Z SnowflakeSetup\nbegin 1/2 CheckPc\nstep 1/2 CheckPc ok 12\nbegin 2/2 StartProxy\nstep 2/2 StartProxy TimedOut 30000\nundo 1/2 CheckPc ok 1\nend PutBack exit=1 30100\n";

    /// <summary>The part about the sharing program the tests give the window in place of this PC's (SharingRecordTests in the Core tests check the real one).</summary>
    private const string Sharing = "\r\nThe sharing program, when this record was made\r\n\r\nWhat Windows says:\r\n  It is running.\r\n";

    private static readonly string[] Leaks = ["alice", "secret", "DESKTOP", "192.168", "8080", "S-1-5"];

    [Fact]
    public void TheSaveBoxOpensInDocumentsAndLeavesItToWindowsWhenThereIsNone()
    {
        Assert.Equal(@"D:\My documents", SupportReportFile.StartFolder(@"D:\My documents"));
        Assert.Null(SupportReportFile.StartFolder(string.Empty));
        Assert.Null(SupportReportFile.StartFolder("  "));
    }

    private static string NewFolder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pjreport-" + Guid.NewGuid().ToString("N")[..8]);
        _ = Directory.CreateDirectory(dir);
        return dir;
    }

    private static void PlaceLog(string programDir, string text)
    {
        _ = Directory.CreateDirectory(Path.Combine(programDir, "support"));
        File.WriteAllBytes(Path.Combine(programDir, "support", "support.log"), Encoding.Latin1.GetBytes(text));
    }

    private static PjAbout Window(string programDir, Func<string, string?>? choose, bool logsOff = false)
    {
        PjAbout w = new(_ => null, programDir, () => true)
        {
            ChooseFile = choose,
            LogCheck = _ => null,   // the folder is a scratch one: the real check (admin-only all the way up) is tested where it can pass
            LogsAreOff = () => logsOff,   // never the real proxy's settings file on this PC
            SharingPart = () => Sharing,   // nor the real sharing program
            UtcNow = () => new DateTime(2026, 12, 3, 8, 30, 0, DateTimeKind.Utc),
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        return w;
    }

    private static void Finish(Task t)
    {
        Assert.True(Sta.Until(() => t.IsCompleted));
        t.GetAwaiter().GetResult();
    }

    [Fact]
    public void TheSupportReportTheHelpersSentencesPointToIsAButtonInAbout()
    {
        // the shared helper runner says "save a record for troubleshooting from About" (Sgc.Core.Tests checks the sentences): it must stay true for this app
        string about = File.ReadAllText(Repo.File("src/PuddleJumper.App/AboutWindow.xaml"));
        Assert.Contains("Content=\"Save a record for troubleshooting\"", about, StringComparison.Ordinal);
        // and the sentences name the button by the name the app gives it (SupportReportFile.ButtonLabel), the failed run's and the run that threw included
        foreach (string sentence in new[] { Sgc.Core.ElevatedRunner.NotAllPutBack, Sgc.Core.ElevatedRunner.StoppedNotAllPutBack, Sgc.Core.ElevatedRunner.CouldNotGoAhead, Sgc.Shell.ElevatedFlow.DidNotFinish })
        {
            Assert.Contains(PuddleJumper.App.SupportReportFile.ButtonLabel + " from About", sentence, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void OpenedForTheProblemsButtonAboutSavesTheRecordOnceItShows() => Sta.Run(() =>
    {
        // #119: the main window's button for an error opens About with the save started, so the person is offered where to save it at once
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            List<string> offered = [];
            PjAbout w = new(_ => null, dir, () => true)
            {
                SavesReportWhenShown = true,
                ChooseFile = name => { offered.Add(name); return null; },   // they cancel: nothing written, nothing said
                LogCheck = _ => null,
                LogsAreOff = () => false,
                SharingPart = () => Sharing,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000,
                Top = -20000,
                ShowActivated = false,
                ShowInTaskbar = false,
            };
            w.Show();
            Assert.True(Sta.Until(() => offered.Count == 1 && w.AReport.IsEnabled));
            Assert.Equal(["Puddle Jumper record for troubleshooting.txt"], offered);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void WithALogTheReportIsSavedWhereThePersonChoosesAndTheyAreToldSo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Combine(dir, "mine.txt");
            List<string> offered = [];
            PjAbout w = Window(dir, name => { offered.Add(name); return target; });
            Finish(w.SaveReportAsync());
            Assert.Equal(["Puddle Jumper record for troubleshooting.txt"], offered);
            string text = File.ReadAllText(target);
            Assert.StartsWith("Record for troubleshooting from Puddle Jumper, version ", text, StringComparison.Ordinal);
            Assert.Contains("Entry 1: Setting up sharing, 2 Dec 2026 10:15 UTC", text, StringComparison.Ordinal);
            Assert.Contains("Step 2 of 2 (Starting sharing): did not work, it took too long, 30.0 s", text, StringComparison.Ordinal);
            Assert.Contains("Made 3 Dec 2026 08:30 UTC", text, StringComparison.Ordinal);
            Assert.Equal(Visibility.Visible, w.AReportState.Visibility);
            Assert.StartsWith("Saved.", w.AReportState.Text, StringComparison.Ordinal);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void TheSavedRecordEndsWithWhatTheSharingProgramSaysAfterTheHelpersEntries() => Sta.Run(() =>
    {
        // issue #105: a sharing program that stopped or crashed is in the record too, after what the helper did
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Combine(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target);
            Finish(w.SaveReportAsync());
            string text = File.ReadAllText(target);
            Assert.EndsWith(Sharing, text, StringComparison.Ordinal);
            Assert.True(text.IndexOf("Entry 1:", StringComparison.Ordinal) < text.IndexOf("The sharing program, when this record was made", StringComparison.Ordinal));
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void WithNothingFromTheHelperNoRecordIsMadeAndTheSharingProgramIsNotAsked()
    {
        // the record is made only when the helper has something to say: with logs off and nothing kept, About still says so and saves nothing (issue sgc-labs/Chappaai#202)
        string dir = NewFolder();
        try
        {
            bool asked = false;
            Assert.Null(SupportReportFile.Make(dir, "0.9.1", DateTime.UtcNow, _ => null, () => { asked = true; return Sharing; }));
            Assert.False(asked);
            PlaceLog(dir, Log);
            Assert.EndsWith(Sharing, SupportReportFile.Make(dir, "0.9.1", DateTime.UtcNow, _ => null, () => Sharing), StringComparison.Ordinal);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void TheFileIsPlainTextWithNoByteOrderMarkThatEveryEditorOpens() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Combine(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target);
            Finish(w.SaveReportAsync());
            byte[] bytes = File.ReadAllBytes(target);
            Assert.All(bytes, b => Assert.True(b < 0x80));   // ASCII only
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void WithNoLogNothingIsAskedOfThePersonAndTheyAreToldThereIsNothingYet() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            bool asked = false;
            PjAbout w = Window(dir, _ => { asked = true; return null; });
            List<UIElement> said = [];
            using (LiveRegion.Watch(said))
            {
                Finish(w.SaveReportAsync());
                Finish(w.SaveReportAsync());   // the same answer twice: a screen reader is told both times (issue #63)
            }
            Assert.False(asked);
            Assert.Equal("Puddle Jumper has not recorded anything yet.", w.AReportState.Text);
            Assert.Equal([w.AReportState, w.AReportState], said);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void WithLogsTurnedOffAndNoLogThePersonIsToldWhyAndWhereToChangeIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            bool asked = false;
            PjAbout w = Window(dir, _ => { asked = true; return null; }, logsOff: true);
            Finish(w.SaveReportAsync());
            Assert.False(asked);
            Assert.Equal("Logs are turned off in Settings, so Puddle Jumper has recorded nothing. Turn them on there to have a record next time.", w.AReportState.Text);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void AnOldLogIsStillReportedWithLogsOffBecauseItWasKeptBeforeAndNothingDeletedIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Combine(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target, logsOff: true);
            Finish(w.SaveReportAsync());
            Assert.True(File.Exists(target));
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void ALogThatTheRealFolderCheckDoesNotTrustIsTreatedAsNoLog() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();   // the person's own temp folder: anyone running as them could have written to it
        try
        {
            PlaceLog(dir, Log);
            bool asked = false;
            PjAbout w = Window(dir, _ => { asked = true; return null; });
            w.LogCheck = null;   // the real one
            Finish(w.SaveReportAsync());
            Assert.False(asked);
            Assert.Equal("Puddle Jumper has not recorded anything yet.", w.AReportState.Text);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void CancellingTheSaveBoxSavesNothingAndSaysNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            PjAbout w = Window(dir, _ => null);
            w.AReportState.Text = "from an earlier press";
            w.AReportState.Visibility = Visibility.Visible;
            Finish(w.SaveReportAsync());
            Assert.Equal(Visibility.Collapsed, w.AReportState.Visibility);   // the earlier answer is not left standing beside this one
            Assert.Empty(Directory.GetFiles(dir, "*.txt"));
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void AFileThatCannotBeWrittenIsToldAsASentenceNotAnError() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            PjAbout w = Window(dir, _ => Path.Combine(dir, "no-such-folder", "mine.txt"));
            Finish(w.SaveReportAsync());
            Assert.Equal("The record could not be saved there. Try another folder.", w.AReportState.Text);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void TheButtonCannotBePressedAgainWhileTheSaveBoxIsUpAndComesBackAfter() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            bool enabledWhileAsking = true;
            PjAbout? w = null;
            w = Window(dir, _ => { enabledWhileAsking = w!.AReport.IsEnabled; return null; });
            Finish(w.SaveReportAsync());
            Assert.False(enabledWhileAsking);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    // Issue sgc-labs/Chappaai#325: Windows disables About under its save box, but a screen reader's Invoke still reached About's buttons (Close, Licence...) under it.
    [Fact]
    public void AboutIsSwitchedOffForAScreenReaderTooWhileTheSaveBoxIsUpAndGivenBackAfterHoweverItEnds() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            PjAbout w = Window(dir, null);
            List<string> seen = [];
            bool throwing = false;
            w.ShowSaveBox = box =>
            {
                seen.Add($"Close for a screen reader {new System.Windows.Automation.Peers.ButtonAutomationPeer(w.AClose).IsEnabled()}, held {ModalOwner.IsHeld(w)}");
                try { ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(w.AClose).GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)!).Invoke(); seen.Add("Close was pressed"); }
                catch (ElementNotEnabledException) { seen.Add("Close cannot be pressed"); }
                if (throwing) { throw new InvalidOperationException("the save box failed"); }
                return false;
            };
            Finish(w.SaveReportAsync());
            Assert.Equal(["Close for a screen reader False, held True", "Close cannot be pressed"], seen);
            Assert.False(ModalOwner.IsHeld(w));
            Assert.True(w.AClose.IsEnabled && w.ALicence.IsEnabled && w.AReport.IsEnabled);   // back as it was
            // and when the box itself fails, nothing is left switched off
            throwing = true;
            Task failing = w.SaveReportAsync();
            Assert.True(Sta.Until(() => failing.IsCompleted));
            Assert.True(failing.IsFaulted);
            Assert.False(ModalOwner.IsHeld(w));
            Assert.True(w.AReport.IsEnabled);
            Assert.True(w.AClose.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void ALogSomeoneAddedTextToGivesAReportWithNoneOfIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log + @"C:\Users\<you>\Documents\secret.txt on DESKTOP-ALICE at 192.168.1.5:8080 S-1-5-21-111-222-333-1001" + "\n");
            string target = Path.Combine(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target);
            Finish(w.SaveReportAsync());
            string text = File.ReadAllText(target);
            foreach (string leaked in Leaks) { Assert.DoesNotContain(leaked, text, StringComparison.OrdinalIgnoreCase); }
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void PressingTheButtonDoesTheSameAsTheMethodAndTheButtonSaysWhatItIsFor() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Combine(dir, "pressed.txt");
            PjAbout w = Window(dir, _ => target);
            // the name is the label that is on the button (a voice command says what it sees), the help text says what it does and that nothing is sent (issue sgc-labs/Chappaai#252)
            Assert.Equal("Save a record for troubleshooting", w.AReport.Content);
            Assert.Equal("Save a record for troubleshooting", AutomationProperties.GetName(w.AReport));
            string help = AutomationProperties.GetHelpText(w.AReport);
            Assert.Contains("Nothing is sent.", help, StringComparison.Ordinal);   // what the file holds is said when it is saved (SupportReportFile.Saved)
            Assert.Contains("Nothing is sent", help, StringComparison.Ordinal);
            Assert.Equal(SupportReportFile.WhatItIs, w.AReportAbout.Text);
            Assert.DoesNotContain("support report", w.AReport.Content + help + w.AReportAbout.Text, StringComparison.OrdinalIgnoreCase);
            w.AReport.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(Sta.Until(() => File.Exists(target) && w.AReport.IsEnabled));
            Assert.StartsWith("Saved.", w.AReportState.Text, StringComparison.Ordinal);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void EveryButtonInAboutIsNamedByItsLabelAndTheDetailIsInItsHelpText() => Sta.Run(() =>
    {
        // a short name that is the label on the button: a voice command says what it sees, and a reader does not read the detail twice (second review of the About window)
        PjAbout w = Window(Path.GetTempPath(), _ => null);
        foreach (System.Windows.Controls.Button b in new[] { w.ALicence, w.ASource, w.ANotices, w.AReport, w.AClose })
        {
            string name = AutomationProperties.GetName(b);
            Assert.True(name.Length == 0 || name == (string)b.Content, $"{b.Name} is named '{name}', not by its label '{b.Content}'");
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(b)), $"{b.Name} has no help text");
        }
        w.Close();
    });

    [Fact]
    public void TheSentencesSayOnlyWhatTheReportReallyHolds()
    {
        // The report holds when each thing was done (UTC) and the kind of failure, never a name, folder or address: see SupportReportTests in Sgc.Core.Tests (the shared library keeps those).
        Assert.Contains("what was done and when", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);
        Assert.Contains("how sharing has run", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);   // issue #105: SharingRecordTests in the Core tests
        Assert.Contains("Nothing was sent", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);
        Assert.Contains("no folders, account or computer names or addresses", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);
        Assert.DoesNotContain("Stargate", PuddleJumper.App.SupportReportFile.Saved + PuddleJumper.App.SupportReportFile.NothingYet + PuddleJumper.App.SupportReportFile.NotSaved, StringComparison.OrdinalIgnoreCase);
    }

    // ---- issue sgc-labs/Chappaai#252: one name for the record everywhere a person meets it

    [Fact]
    public void TheSaveBoxIsTitledWithTheButtonsWordsAndOffersTheRecordAsATextFileInDocuments() => Sta.Run(() =>
    {
        Microsoft.Win32.SaveFileDialog box = PjAbout.SaveBox(SupportReportFile.SuggestedName, @"D:\My documents");
        Assert.Equal("Save a record for troubleshooting", box.Title);   // the words on the button that opened it, not the old "support report"
        Assert.Equal("Puddle Jumper record for troubleshooting.txt", box.FileName);
        Assert.Equal("txt", box.DefaultExt);   // the box keeps it without its dot
        Assert.Equal("Text file (*.txt)|*.txt", box.Filter);
        Assert.True(box.AddExtension && box.OverwritePrompt);   // asks before it replaces a file
        Assert.Equal(@"D:\My documents", box.InitialDirectory);
        Assert.DoesNotContain("support report", box.Title + box.FileName, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void TheLineUnderTheButtonIsTheDesignsWordsAndTheMockUpsToo() => Sta.Run(() =>
    {
        // the exact words, so the design document, the mock-up and the window cannot drift apart (23 words: rule 1 of the design's section 10 counts them in About's budget of 54)
        const string Line = "A text file of what Puddle Jumper changed and how sharing has run on this PC, for someone helping you. Nothing is sent.";
        Assert.Equal(Line, SupportReportFile.WhatItIs);
        Assert.Equal(23, Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(Line, new Design.AboutMock().AReportAbout.Text);
    });

    [Fact]
    public void WhereTheMainWindowSendsAPersonForTheRecordItNamesTheButtonThatAboutHas()
    {
        // "Did not stay on" and "Not running" each say, behind Learn more, which button to press; it must be the one About has
        string press = "open About and press " + SupportReportFile.ButtonLabel;
        foreach (PuddleJumper.Core.SnowflakeSummary summary in new[]
        {
            PuddleJumper.Core.SnowflakeSummary.NotStaying,
            PuddleJumper.Core.SnowflakeSummary.Of(null),
        })
        {
            Assert.Contains(press, summary.More, StringComparison.Ordinal);
            Assert.DoesNotContain("support report", summary.More, StringComparison.OrdinalIgnoreCase);
        }
        // "Something went wrong" has the button in its own footer (#119), so it sends the person to that one, by the same name
        string error = PuddleJumper.Core.SnowflakeSummary.Of(new PuddleJumper.Core.SnowflakeReading { State = PuddleJumper.Core.ProxyState.Error }).More;
        Assert.Contains("press " + SupportReportFile.ButtonLabel, error, StringComparison.Ordinal);
        Assert.DoesNotContain("open About", error, StringComparison.Ordinal);
    }
}
