// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's "Save a support report" button (issue #180): a report of what the helper did, to a file the person chooses, with nothing about their PC in it.</summary>
public sealed class PjAboutSupportReportTests
{
    private const string Log = "run 2026-12-02T10:15Z SnowflakeSetup\nbegin 1/2 CheckPc\nstep 1/2 CheckPc ok 12\nbegin 2/2 StartProxy\nstep 2/2 StartProxy TimedOut 30000\nundo 1/2 CheckPc ok 1\nend PutBack exit=1 30100\n";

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
        // the shared helper runner says "save a support report from About" (Sgc.Core.Tests checks the sentences): it must stay true for this app
        string about = File.ReadAllText(Repo.File("src/PuddleJumper.App/AboutWindow.xaml"));
        Assert.Contains("Content=\"Save a support report\"", about, StringComparison.Ordinal);
    }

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
            Assert.Equal(["Puddle Jumper support report.txt"], offered);
            string text = File.ReadAllText(target);
            Assert.StartsWith("Support report for Puddle Jumper, version ", text, StringComparison.Ordinal);
            Assert.Contains("Entry 1: Setting up the proxy, 2 Dec 2026 10:15 UTC", text, StringComparison.Ordinal);
            Assert.Contains("Step 2 of 2 (Starting the proxy): did not work, it took too long, 30.0 s", text, StringComparison.Ordinal);
            Assert.Contains("Made 3 Dec 2026 08:30 UTC", text, StringComparison.Ordinal);
            Assert.Equal(Visibility.Visible, w.AReportState.Visibility);
            Assert.StartsWith("Saved.", w.AReportState.Text, StringComparison.Ordinal);
            Assert.True(w.AReport.IsEnabled);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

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
            Finish(w.SaveReportAsync());
            Assert.False(asked);
            Assert.Equal("Puddle Jumper has not recorded anything to report yet.", w.AReportState.Text);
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
            Assert.Equal("Logs are turned off in Settings, so Puddle Jumper has recorded nothing to report. Turn them on there if you want a report next time.", w.AReportState.Text);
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
            Assert.Equal("Puddle Jumper has not recorded anything to report yet.", w.AReportState.Text);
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
            Assert.Equal("The report could not be saved there. Try another folder.", w.AReportState.Text);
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
            Assert.Equal("Save a support report", w.AReport.Content);
            string name = AutomationProperties.GetName(w.AReport);
            Assert.StartsWith("Save a support report:", name, StringComparison.Ordinal);
            Assert.Contains("no folders, account or computer names or addresses", name, StringComparison.Ordinal);
            w.AReport.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(Sta.Until(() => File.Exists(target) && w.AReport.IsEnabled));
            Assert.StartsWith("Saved.", w.AReportState.Text, StringComparison.Ordinal);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void TheSentencesSayOnlyWhatTheReportReallyHolds()
    {
        // The report holds when each thing was done (UTC) and the kind of failure, never a name, folder or address: see SupportReportTests in Sgc.Core.Tests (the shared library keeps those).
        Assert.Contains("what was done and when", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);
        Assert.Contains("no folders, account or computer names or addresses", PuddleJumper.App.SupportReportFile.Saved, StringComparison.Ordinal);
        Assert.DoesNotContain("Stargate", PuddleJumper.App.SupportReportFile.Saved + PuddleJumper.App.SupportReportFile.NothingYet + PuddleJumper.App.SupportReportFile.NotSaved, StringComparison.OrdinalIgnoreCase);
    }
}
