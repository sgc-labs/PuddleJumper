// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's "Save a log file" button: a record of what the helper did, to a file the person chooses, with nothing about their PC in it.</summary>
public sealed class PjAboutSupportReportTests
{
    private const string Log = "run 2026-12-02T10:15Z SnowflakeSetup\nbegin 1/2 CheckPc\nstep 1/2 CheckPc ok 12\nbegin 2/2 StartProxy\nstep 2/2 StartProxy TimedOut 30000\nundo 1/2 CheckPc ok 1\nend PutBack exit=1 30100\n";

    /// <summary>The part about the sharing program the tests give the window in place of this PC's (SharingRecordTests in the Core tests check the real one).</summary>
    private const string Sharing = "\r\nThe sharing program, when this record was made\r\n\r\nWhat Windows says:\r\n  It is running.\r\n";

    private static readonly string[] Leaks = ["alice", "secret", "DESKTOP", "192.168", "8080", "S-1-5"];

    [Fact]
    public void SaveBoxStartsInDocumentsWhenThereIsOne()
    {
        Assert.Equal(@"D:\My documents", SupportReportFile.StartFolder(@"D:\My documents"));
        Assert.Null(SupportReportFile.StartFolder(string.Empty));
        Assert.Null(SupportReportFile.StartFolder("  "));
    }

    private static string NewFolder()
    {
        string dir = Path.Join(Path.GetTempPath(), "pjreport-" + Guid.NewGuid().ToString("N")[..8]);
        _ = Directory.CreateDirectory(dir);
        return dir;
    }

    private static void PlaceLog(string programDir, string text)
    {
        _ = Directory.CreateDirectory(Path.Join(programDir, "support"));
        File.WriteAllBytes(Path.Join(programDir, "support", "support.log"), Encoding.Latin1.GetBytes(text));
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
    public void HelperSentencesNameTheAboutButton()
    {
        // the shared helper runner says "save a log file from About" (Sgc.Core.Tests checks the sentences): it must stay true for this app
        string about = File.ReadAllText(Repo.File("src/PuddleJumper.App/AboutWindow.xaml"));
        Assert.Contains("Content=\"Save a log file…\"", about, StringComparison.Ordinal);
        // and the sentences name the button by the name the app gives it (SupportReportFile.ButtonLabel), the failed run's and the run that threw included
        foreach (string sentence in new[] { Sgc.Core.ElevatedRunner.NotAllPutBack, Sgc.Core.ElevatedRunner.StoppedNotAllPutBack, Sgc.Core.ElevatedRunner.CouldNotGoAhead, Sgc.Shell.ElevatedFlow.DidNotFinish })
        {
            Assert.Contains(PuddleJumper.App.SupportReportFile.ButtonLabel + " from About", sentence, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ARecordIsSavedWhereChosenAndSaidSo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Join(dir, "mine.txt");
            List<string> offered = [];
            PjAbout w = Window(dir, name => { offered.Add(name); return target; });
            Finish(w.SaveReportAsync());
            Assert.Equal(["Puddle Jumper log file.txt"], offered);
            string text = File.ReadAllText(target);
            Assert.StartsWith("Log file from Puddle Jumper, version ", text, StringComparison.Ordinal);
            Assert.Contains("Entry 1: Starting sharing for the first time, 2 Dec 2026 10:15 UTC", text, StringComparison.Ordinal);
            Assert.Contains("Step 2 of 2 (Starting sharing): did not work, it took too long, 30.0 s", text, StringComparison.Ordinal);
            Assert.Contains("Made 3 Dec 2026 08:30 UTC", text, StringComparison.Ordinal);
            Assert.Equal((Visibility.Visible, Visibility.Collapsed), (w.AReportState.Visibility, w.AReportAbout.Visibility));   // in the place of the line under the buttons
            Assert.StartsWith("Saved.", w.AReportState.Text, StringComparison.Ordinal);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    /// <summary>The window can be closed while the log is read: nothing is asked, said or given the keyboard then, whether the reading works out or not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosedWhileTheLogIsReadItAsksAndSaysNothing(bool fails) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        using ManualResetEventSlim reading = new(), closed = new();
        try
        {
            PlaceLog(dir, Log);
            bool asked = false;
            PjAbout w = Window(dir, _ => { asked = true; return Path.Join(dir, "mine.txt"); });
            w.SharingPart = () =>
            {
                reading.Set();
                Assert.True(closed.Wait(TimeSpan.FromSeconds(30)));
                return fails ? throw new InvalidOperationException("not to be read") : Sharing;
            };
            w.Show();
            Task saving = w.SaveReportSafelyAsync();
            Assert.True(Sta.Until(() => reading.IsSet));
            w.Close();
            closed.Set();
            Finish(saving);
            Assert.False(asked);
            LeftAlone(w);
        }
        finally
        {
            closed.Set();
            Directory.Delete(dir, recursive: true);
        }
    });

    /// <summary>Closed while the file is written: the file the person chose is there, and nothing is said into the closed window.</summary>
    [Fact]
    public void ClosedWhileTheFileIsWrittenItSaysNothingAndTheFileIsWhole() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Join(dir, "mine.txt");
            PjAbout? w = null;
            w = Window(dir, suggested =>
            {
                _ = w!.Dispatcher.BeginInvoke(w.Close);   // the window's thread comes to it before it hears that the file is written
                return target;
            });
            w.Show();
            Finish(w.SaveReportSafelyAsync());
            Assert.EndsWith(Sharing, File.ReadAllText(target), StringComparison.Ordinal);
            LeftAlone(w);
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    private static void LeftAlone(PjAbout w)
    {
        Assert.Null(PresentationSource.FromVisual(w));   // it is closed
        Assert.Equal((string.Empty, Visibility.Collapsed), (w.AReportState.Text, w.AReportState.Visibility));
        Assert.False(w.AReport.IsEnabled);               // as the press left it: neither switched on nor given the keyboard
    }

    [Fact]
    public void TheRecordEndsWithTheSharingProgram() => Sta.Run(() =>
    {
        // a sharing program that stopped or crashed is in the record too, after what the helper did
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Join(dir, "mine.txt");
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
    public void WithLogsOffAndNoHelperLogNoRecordIsMadeAndNothingIsAsked()
    {
        string dir = NewFolder();
        try
        {
            bool asked = false;
            Assert.Null(SupportReportFile.Make(dir, "0.9.1", DateTime.UtcNow, () => true, _ => null, () => { asked = true; return Sharing; }));
            Assert.False(asked);
            PlaceLog(dir, Log);
            Assert.EndsWith(Sharing, SupportReportFile.Make(dir, "0.9.1", DateTime.UtcNow, () => true, _ => null, () => Sharing), StringComparison.Ordinal);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void TheSavedFileIsPlainAscii() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Join(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target);
            Finish(w.SaveReportAsync());
            byte[] bytes = File.ReadAllBytes(target);
            Assert.All(bytes, b => Assert.True(b < 0x80));   // ASCII only
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void ANewInstallWithNoHelperRunSavesTheSharingRecord() => Sta.Run(() =>
    {
        // the window sends people to this button when sharing fails, and a new install's helper has recorded nothing by then
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            string target = Path.Join(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target);
            Finish(w.SaveReportAsync());
            string version = PjAbout.VersionOf(typeof(PjAbout).Assembly);
            Assert.Equal($"Log file from Puddle Jumper, version {version}\r\nMade 3 Dec 2026 08:30 UTC\r\n\r\nThere is no log to read of what the helper that makes changes on this PC did.\r\n" + Sharing, File.ReadAllText(target));
            Assert.StartsWith("Saved.", w.AReportState.Text, StringComparison.Ordinal);
            string first = File.ReadAllText(target);
            PlaceLog(dir, Log);
            Finish(w.SaveReportAsync());
            Assert.Equal(first.Split("\r\n")[..3], File.ReadAllText(target).Split("\r\n")[..3]);   // the same first lines as a file with the helper's part
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void LogsOffAndNoLogSaysSoEachTime() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            bool asked = false;
            PjAbout w = Window(dir, _ => { asked = true; return null; }, logsOff: true);
            List<UIElement> said = [];
            using (LiveRegion.Watch(said))
            {
                Finish(w.SaveReportAsync());
                Finish(w.SaveReportAsync());   // the same answer twice: a screen reader is told both times
            }
            Assert.False(asked);
            Assert.Equal("Nothing to save. Logs are turned off in Settings.", w.AReportState.Text);
            Assert.Equal([w.AReportState, w.AReportState], said);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void AnOldLogIsSavedEvenWithLogsOff() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Join(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target, logsOff: true);
            Finish(w.SaveReportAsync());
            Assert.True(File.Exists(target));
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void AnUntrustedLogCountsAsNoLog() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();   // the person's own temp folder: anyone running as them could have written to it
        try
        {
            PlaceLog(dir, Log);
            string target = Path.Join(dir, "mine.txt");
            PjAbout w = Window(dir, _ => target);
            w.LogCheck = null;   // the real one
            Finish(w.SaveReportAsync());
            string text = File.ReadAllText(target);
            Assert.Contains(SupportReportFile.NoHelperLog, text, StringComparison.Ordinal);
            Assert.DoesNotContain("Entry 1", text, StringComparison.Ordinal);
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
            Assert.Equal(Visibility.Visible, w.AReportAbout.Visibility);
            Assert.Empty(Directory.GetFiles(dir, "*.txt"));
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    /// <summary>A screen reader says the button as the keyboard comes back to it, and would cut short a sentence that came before.</summary>
    [Theory]
    [InlineData("saved", "Saved.")]
    [InlineData("not saved", "The log file could not be saved there.")]
    [InlineData("nothing to save", "Nothing to save.")]
    public void TheResultIsSaidOnceTheKeyboardIsBackOnTheButton(string result, string begins) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            if (result != "nothing to save") { PlaceLog(dir, Log); }
            PjAbout w = Window(dir, _ => result == "saved" ? Path.Join(dir, "mine.txt") : Path.Join(dir, "no-such-folder", "mine.txt"), logsOff: result == "nothing to save");
            Looks.ShowOutOfSight(w);
            List<string> order = [];
            w.AReport.IsEnabledChanged += (_, _) => { if (w.AReport.IsEnabled) { order.Add("the button is back"); } };
            using (LiveRegion.Watch(told => { if (told == w.AReportState) { order.Add(w.AReportState.Text); } })) { Finish(w.SaveReportAsync()); }
            Assert.Equal(2, order.Count);
            Assert.Equal("the button is back", order[0]);
            Assert.StartsWith(begins, order[1], StringComparison.Ordinal);
            Assert.Same(w.AReport, Looks.Focused(w));
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void AFailedWriteIsToldAsASentence() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string dir = NewFolder();
        try
        {
            PlaceLog(dir, Log);
            PjAbout w = Window(dir, _ => Path.Join(dir, "no-such-folder", "mine.txt"));
            Finish(w.SaveReportAsync());
            Assert.Equal("The log file could not be saved there. Try another folder.", w.AReportState.Text);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void TheReportButtonIsOffDuringTheSaveBoxAndOnAfter() => Sta.Run(() =>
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

    // Windows disables About under its save box, but a screen reader's Invoke still reached About's buttons (Close, Licence...) under it.
    [Fact]
    public void AboutIsOffForScreenReadersWhileSaving() => Sta.Run(() =>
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
            string target = Path.Join(dir, "mine.txt");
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
            string target = Path.Join(dir, "pressed.txt");
            PjAbout w = Window(dir, _ => target);
            // the name is the label that is on the button (a voice command says what it sees), the help text says what it does and that nothing is sent
            Assert.Equal(SupportReportFile.ButtonLabel + "…", w.AReport.Content);   // it asks where to save it
            Assert.Equal("Save a log file", AutomationProperties.GetName(w.AReport));
            string help = AutomationProperties.GetHelpText(w.AReport);
            Assert.Contains("Nothing is sent.", help, StringComparison.Ordinal);   // what the file holds is said when it is saved (SupportReportFile.Saved)
            Assert.Contains("Nothing is sent", help, StringComparison.Ordinal);
            Assert.Equal("A text file for someone helping you. Nothing is sent.", help);
            Assert.Equal(PjAbout.ReportLine, w.AReportAbout.Text);
            Assert.DoesNotContain("support report", w.AReport.Content + help + w.AReportAbout.Text, StringComparison.OrdinalIgnoreCase);
            w.AReport.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(Sta.Until(() => File.Exists(target) && w.AReport.IsEnabled));
            Assert.StartsWith("Saved.", w.AReportState.Text, StringComparison.Ordinal);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void ReportAProblemSaysReportsArePublicAndOnlyOpensTheFormsOnGitHub() => Sta.Run(() =>
    {
        List<System.Diagnostics.ProcessStartInfo> opened = [];
        bool fails = false;
        PjAbout w = new(i => { opened.Add(i); return fails ? throw new System.ComponentModel.Win32Exception(1155) : null; }, Path.GetTempPath());
        try
        {
            Assert.Equal("Report a problem", w.AReportProblem.Content);
            Assert.Same(w.FindResource("Brand.Style.Button.Link"), w.AReportProblem.Style);   // it opens the browser
            Assert.Equal(Sgc.Shell.Design.LinkSignKind.OpensOutside, Sgc.Shell.Design.LinkSign.GetKind(w.AReportProblem));
            Assert.Same(w.AReport.Parent, w.AReportProblem.Parent);
            // said on the window before the press, and to a screen reader on the link itself
            Assert.Contains("Reports are public.", w.AReportAbout.Text, StringComparison.Ordinal);
            Assert.Contains("Reports are public.", AutomationProperties.GetHelpText(w.AReportProblem), StringComparison.Ordinal);

            w.AReportProblem.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            // the address and nothing else: nothing about this PC goes with it
            Assert.Equal("https://github.com/sgc-labs/PuddleJumper/issues/new/choose", Assert.Single(opened).FileName);
            Assert.Empty(opened[0].Arguments);
            Assert.Empty(opened[0].ArgumentList);
            Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);

            fails = true;   // no browser: the address is shown, to copy
            w.AReportProblem.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
            Assert.EndsWith(opened[0].FileName, w.AProblem.Text, StringComparison.Ordinal);
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void EveryLinkInLicenceAndLegalSaysThatItOpensSomething() => Sta.Run(() =>
    {
        PjAbout w = Window(Path.GetTempPath(), _ => null);
        foreach (System.Windows.Controls.Button b in new[] { w.ALicence, w.ASource, w.ANotices })
        {
            Assert.StartsWith("Opens ", AutomationProperties.GetHelpText(b), StringComparison.Ordinal);
        }
        w.Close();
    });

    [Fact]
    public void AboutButtonsAreNamedByLabelWithHelpText() => Sta.Run(() =>
    {
        // a short name that is the label on the button: a voice command says what it sees, and a reader does not read the detail twice
        PjAbout w = Window(Path.GetTempPath(), _ => null);
        foreach (System.Windows.Controls.Button b in new[] { w.ALicence, w.ASource, w.ANotices, w.AReport, w.AReportProblem })
        {
            string name = AutomationProperties.GetName(b);
            Assert.True(name.Length == 0 || name == ((string)b.Content).TrimEnd('…'), $"{b.Name} is named '{name}', not by its label '{b.Content}'");
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(b)), $"{b.Name} has no help text");
        }
        w.Close();
    });

    [Fact]
    public void TheSentencesSayOnlyWhatTheReportReallyHolds()
    {
        // The report holds when each thing was done (UTC) and the kind of failure, never a name, folder or address: see SupportReportTests in Sgc.Core.Tests (the shared library keeps those).
        Assert.Contains("what was done and when", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);
        Assert.Contains("how sharing has run", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);   // SharingRecordTests in the Core tests
        Assert.StartsWith("Nothing is sent by itself.", PjAbout.ReportLine, StringComparison.Ordinal);   // on show under the button, before and after
        Assert.Contains("no folders, account or computer names, or addresses", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);
        Assert.DoesNotContain("Stargate", PuddleJumper.App.SupportReportFile.Saved + PuddleJumper.App.SupportReportFile.NoHelperLog + PuddleJumper.App.SupportReportFile.NotSaved, StringComparison.OrdinalIgnoreCase);
    }

    // ---- one name for the record everywhere a person meets it

    [Fact]
    public void TheSaveBoxIsTitledLikeTheButtonAndOffersATxtInDocuments() => Sta.Run(() =>
    {
        Microsoft.Win32.SaveFileDialog box = PjAbout.SaveBox(SupportReportFile.SuggestedName, @"D:\My documents");
        Assert.Equal("Save a log file", box.Title);   // the words on the button that opened it, not the old "support report"
        Assert.Equal("Puddle Jumper log file.txt", box.FileName);
        Assert.Equal("txt", box.DefaultExt);   // the box keeps it without its dot
        Assert.Equal("Text file (*.txt)|*.txt", box.Filter);
        Assert.True(box.AddExtension && box.OverwritePrompt);   // asks before it replaces a file
        Assert.Equal(@"D:\My documents", box.InitialDirectory);
        Assert.DoesNotContain("support report", box.Title + box.FileName, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void LineUnderButtonMatchesTheDesign() => Sta.Run(() =>
    {
        // the exact words, so the design document and the window cannot drift apart (8 words, in About's budget)
        const string Line = "Nothing is sent by itself. Reports are public.";
        Assert.Equal(Line, PjAbout.ReportLine);
        Assert.Equal(8, Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
    });

    [Fact]
    public void LearnMoreNamesTheButtonByLabelAndWhereItIs()
    {
        // "Did not stay on", "Not running" and "Something went wrong" each say, behind Learn more, which button to press; it must be the one About has
        string press = "s" + SupportReportFile.ButtonLabel[1..] + " from About";
        foreach (PuddleJumper.Core.SnowflakeSummary summary in new[]
        {
            PuddleJumper.Core.SnowflakeSummary.NotStaying,
            PuddleJumper.Core.SnowflakeSummary.Of(null),
            PuddleJumper.Core.SnowflakeSummary.Of(new PuddleJumper.Core.SnowflakeReading { State = PuddleJumper.Core.ProxyState.Error }),
        })
        {
            Assert.Contains(press, summary.More, StringComparison.Ordinal);
            Assert.DoesNotContain("support report", summary.More, StringComparison.OrdinalIgnoreCase);
        }
    }
}
