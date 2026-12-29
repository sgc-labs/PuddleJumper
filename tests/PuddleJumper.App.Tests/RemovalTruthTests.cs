// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.IO;
using System.Security.AccessControl;
using PuddleJumper.Core;
using Sgc.Setup;
using Sgc.Shell;
using Sgc.TestSupport;
using PjSetup = setup::PuddleJumper.Setup;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Issue 277: a removal says sharing stops, or that anyone moves to another volunteer's computer, only where sharing can be helping someone.
/// Once sharing is stopped or already removed there is nobody to move, so the app's question and the setup's pages say only what is deleted.
/// Where the app or the setup cannot tell, they still say it.
/// </summary>
public sealed class RemovalTruthTests
{
    private const string Moves = "another volunteer";

    private static readonly DateTimeOffset Taken = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static string Said(ConfirmCopy c) => c.Question + " " + c.Line + " " + c.More;

    /// <summary>The app's question with nobody to move names what is deleted, and keeps everything else.</summary>
    [Fact]
    public void TheAppsQuestionSaysAnyoneMovesOnlyWhileSharingHelps()
    {
        ConfirmCopy helping = ConfirmWords.RemoveApp(), idle = ConfirmWords.RemoveApp(helping: false);
        Assert.Contains(Moves, helping.Line, StringComparison.Ordinal);
        Assert.DoesNotContain(Moves, Said(idle), StringComparison.Ordinal);
        Assert.Equal("Sharing stops for good, and its settings, logs and totals are deleted.", idle.Line);
        Assert.Equal(helping with { Line = idle.Line }, idle);   // only the line changes
    }

    /// <summary>The main window's answer, by what it last read: only running sharing, or sharing it cannot see, can be helping anyone.</summary>
    [Fact]
    public void TheMainWindowCountsOnlyRunningOrUnseenSharingAsHelping() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow w = new();
        try
        {
            Assert.True(w.HelpingNow());   // nothing read yet
            foreach (ProxyState state in Enum.GetValues<ProxyState>())
            {
                w.Apply(new SnowflakeReading { State = state, ClientsNow = 0, NatType = "open", BrokerOk = true, BridgeOk = true }, Taken);
                Assert.Equal(state == ProxyState.Running, w.HelpingNow());
            }
            w.ApplyView(new ProxyView(null, SnowflakeSummary.Of(null), ControlAction.Start, Taken));   // no status page: Windows says it is not running
            Assert.False(w.HelpingNow());
            w.ApplyView(new ProxyView(null, SnowflakeSummary.NotStaying, ControlAction.Start, Taken));
            Assert.False(w.HelpingNow());
            w.ApplyView(new ProxyView(null, SnowflakeSummary.OnButSilent, ControlAction.None, Taken));   // it may still be on
            Assert.True(w.HelpingNow());
            w.ApplyView(new ProxyView(null, SnowflakeSummary.SharingWithoutNumbers, ControlAction.Stop, Taken));   // on, with the numbers closed to this account
            Assert.True(w.HelpingNow());
            foreach (SnowflakeSummary off in new[] { SnowflakeSummary.ReadyToStart, SnowflakeSummary.Stopped(new StopFound(true, Taken)), SnowflakeSummary.SwitchedOff })
            {
                w.ApplyView(new ProxyView(null, off, ControlAction.Start, Taken));   // stopped by a person or not started yet: no status page says so, and nobody is there to move
                Assert.False(w.HelpingNow());
                w.ApplyView(new ProxyView(null, off, ControlAction.None, Taken));   // the same on an account Windows gives no right to start it
                Assert.False(w.HelpingNow());
            }
            w.ApplyView(new ProxyView(null, SnowflakeSummary.StartingUp, ControlAction.None, Taken));
            Assert.False(w.HelpingNow());
            w.ApplyView(new ProxyView(null, SnowflakeSummary.SettingsWereReset, ControlAction.OpenSettings, Taken));   // it waits for the settings
            Assert.False(w.HelpingNow());
            foreach (ControlAction offered in new[] { ControlAction.None, ControlAction.Start })
            {
                w.ApplyView(new ProxyView(null, SnowflakeSummary.NotAnsweringYet, offered, Taken));   // it has not answered: it may be sharing
                Assert.True(w.HelpingNow());
            }
            w.ApplyView(new ProxyView(null, SnowflakeSummary.Looking, ControlAction.None, Taken));
            Assert.True(w.HelpingNow());
        }
        finally { w.Close(); }
    });

    private const string Goes = "Settings, logs and totals are deleted.", GoesOfIt = "Settings, logs and totals of that sharing are deleted.";

    /// <summary>What is deleted for good is said wherever the removal is asked for, in the same words: by the app and by the setup.</summary>
    [Fact]
    public void TheAppAndTheSetupBothSayWhatIsDeleted()
    {
        Assert.All([true, false], helping => Assert.Contains(Goes, ConfirmWords.RemoveApp(helping).Line, StringComparison.OrdinalIgnoreCase));
        foreach (PjSetup.SharingOnThisPc sharing in Enum.GetValues<PjSetup.SharingOnThisPc>())
        {
            SetupPage page = PjSetup.SetupWording.WordsFor(sharing, sharing).Remove;
            // with no sharing on the PC there is nothing of it to delete
            bool there = sharing is PjSetup.SharingOnThisPc.Running or PjSetup.SharingOnThisPc.Stopped or PjSetup.SharingOnThisPc.DidNotClose;
            Assert.Equal(there, page.Facts.Contains(Goes));
            Assert.Equal(sharing is PjSetup.SharingOnThisPc.Unknown or PjSetup.SharingOnThisPc.NotKnownOurs, page.Facts.Contains(GoesOfIt));   // sharing that may be another app's keeps its own
        }
    }

    /// <summary>"Starting up" stays for minutes where the service is up and its page is silent: it may be sharing by then.</summary>
    [Fact]
    public void AStartThatWindowsSaysIsUpMayBeHelping() => Sta.Run(() =>
    {
        ProxyStatus status = new();
        PjWindow w = new(status);
        try
        {
            w.ApplyView(new ProxyView(null, SnowflakeSummary.StartingUp, ControlAction.None, Taken));
            Assert.False(w.HelpingNow());
            status.NoteStopped(false);
            Assert.True(w.HelpingNow());
        }
        finally { w.Close(); }
    });

    /// <summary>The setup's Remove page, Working page and stopped removals, by what it saw of the sharing service.</summary>
    [Fact]
    public void TheSetupsRemovalSaysOnlyWhatIsTrueOfSharingHere()
    {
        SetupWords running = PjSetup.SetupWording.Words;
        Assert.Equal(running.Remove, PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.Running, PjSetup.SharingOnThisPc.Running).Remove);
        Assert.Equal("Sharing stops for good.", running.Remove.Line);
        Assert.Equal(2, running.Remove.Facts.Count);
        Assert.Contains(Moves, running.Remove.Facts[1], StringComparison.Ordinal);

        SetupWords stopped = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.Stopped, PjSetup.SharingOnThisPc.Stopped);
        Assert.Equal("Sharing Puddle Jumper started is removed.", stopped.Remove.Line);
        Assert.Equal([Goes], stopped.Remove.Facts);
        Assert.Equal(running.Working, stopped.Working);

        SetupWords none = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.None, PjSetup.SharingOnThisPc.None);
        Assert.Equal("Puddle Jumper's files are removed from this PC.", none.Remove.Line);
        Assert.Empty(none.Remove.Facts);
        Assert.Equal("Removing Puddle Jumper's files", none.Working[SetupJob.Remove].Line);
        Assert.Equal(running.Failed, none.Failed);   // the app can have put sharing in after the setup looked, so a removal that did not finish still says it may be on
        Assert.Equal(running.RemoveCancelled, none.RemoveCancelled);
        Assert.Equal(running.RemoveStoppedWithoutApp, none.RemoveStoppedWithoutApp);

        SetupWords unknown = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.Unknown, PjSetup.SharingOnThisPc.Unknown);
        Assert.Equal("Sharing Puddle Jumper started stops for good.", unknown.Remove.Line);
        Assert.Equal(2, unknown.Remove.Facts.Count);
        Assert.Equal(GoesOfIt, unknown.Remove.Facts[0]);
        Assert.StartsWith("If sharing is on, ", unknown.Remove.Facts[1], StringComparison.Ordinal);

        SetupWords notKnown = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.NotKnownOurs, PjSetup.SharingOnThisPc.NotKnownOurs);
        Assert.Equal("Sharing Puddle Jumper started stops for good.", notKnown.Remove.Line);
        Assert.Equal([GoesOfIt], notKnown.Remove.Facts);   // another app's sharing stays with its settings, and nobody moves

        // no service, but its files: they go too when they are ours, which the setup cannot see
        SetupWords files = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.None, PjSetup.SharingOnThisPc.None, [PjSetup.SharingLeftovers.Folder]);
        Assert.Equal("Sharing Puddle Jumper started is removed.", files.Remove.Line);
        Assert.Equal([GoesOfIt], files.Remove.Facts);
        Assert.Equal(none.Working[SetupJob.Remove], files.Working[SetupJob.Remove]);

        foreach (SetupWords words in new[] { stopped, none, unknown, notKnown, files })
        {
            Assert.Equal(running.Remove.Headline, words.Remove.Headline);
            Assert.Equal(running.Remove.Primary, words.Remove.Primary);
            Assert.Equal(running.Remove.LearnMore, words.Remove.LearnMore);
            Assert.Equal(running.Update, words.Update);   // the other jobs' pages before the job are untouched
            Assert.Equal(running.Repair, words.Repair);
        }
        foreach (string said in new[] { stopped.Remove.Line, files.Remove.Line, none.Remove.Line, none.Working[SetupJob.Remove].Line })
        {
            Assert.DoesNotContain("stops", said, StringComparison.Ordinal);
            Assert.DoesNotContain(Moves, said, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("sharing", none.Working[SetupJob.Remove].Line, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A person's stop is a paused service, so the removal does not say that anyone moves; one still changing may be helping someone.</summary>
    [Theory]
    [InlineData(1, "Stopped")]   // SERVICE_STOPPED
    [InlineData(2, "Running")]   // SERVICE_START_PENDING
    [InlineData(3, "Running")]   // SERVICE_STOP_PENDING
    [InlineData(4, "Running")]   // SERVICE_RUNNING
    [InlineData(5, "Running")]   // SERVICE_CONTINUE_PENDING
    [InlineData(6, "Running")]   // SERVICE_PAUSE_PENDING
    [InlineData(7, "Stopped")]   // SERVICE_PAUSED
    public void TheSetupTakesAPausedServiceForStoppedSharing(int state, string expected) => 
        Assert.Equal((expected, "NotKnownOurs"), (PjSetup.SharingService.Of(state, ours: true).ToString(), PjSetup.SharingService.Of(state, ours: false).ToString()));

    /// <summary>A removal switches sharing off before it stops it, so one that runs on although switched off did not close.</summary>
    [Theory]
    [InlineData(1, "Stopped")]
    [InlineData(3, "DidNotClose")]
    [InlineData(4, "DidNotClose")]
    [InlineData(7, "Stopped")]
    public void TheSetupSeesSharingThatDidNotClose(int state, string expected)
    {
        Assert.Equal(expected, PjSetup.SharingService.Of(state, ours: true, switchedOff: true).ToString());
        Assert.Equal("NotKnownOurs", PjSetup.SharingService.Of(state, ours: false, switchedOff: true).ToString());
    }

    /// <summary>Only the failed removal's page changes: it asks for a restart, as a shutdown can keep the program.</summary>
    [Fact]
    public void ARemovalWhoseSharingDidNotCloseAsksForARestart()
    {
        const string restart = "Sharing did not close. Choose Restart in Windows, then remove Puddle Jumper again.";
        SetupWords running = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.Running, PjSetup.SharingOnThisPc.Running);
        SetupWords open = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.Running, PjSetup.SharingOnThisPc.DidNotClose);
        SetupPage before = running.Failed[SetupJob.Remove], after = open.Failed[SetupJob.Remove];
        Assert.Equal([.. before.Facts.SkipLast(1), restart], after.Facts);
        Assert.Equal(before with { Facts = after.Facts }, after);
        foreach (SetupJob job in running.Failed.Keys.Where(job => job != SetupJob.Remove))
        {
            Assert.Equal(running.Failed[job], open.Failed[job]);
        }
        Assert.Equal(running.Remove, open.Remove);
        // the next setup finds it as it was left
        Assert.Equal(
            PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.Running, PjSetup.SharingOnThisPc.Stopped).Done[SetupJob.Update].Line,
            PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.DidNotClose, PjSetup.SharingOnThisPc.Stopped).Done[SetupJob.Update].Line);
    }

    /// <summary>The setup reads the service the app runs, by the same name.</summary>
    [Fact]
    public void TheSetupReadsTheAppsSharingService()
    {
        Assert.Equal(SnowflakeProxy.ServiceName, PjSetup.SharingService.Name);
        Assert.Equal((RegistryServiceRecords.RecordName, RegistryServiceRecords.RecordValue), (PjSetup.SharingService.RecordName, PjSetup.SharingService.RecordValue));
        Assert.True(Enum.IsDefined(PjSetup.SharingService.Read()));   // never throws, on any PC
    }

    /// <summary>
    /// The setup looks for the folder and the file the app's own code uses. Both are found where the folder above is closed to this account, as it is on a PC with sharing,
    /// and nothing is found where they are not.
    /// </summary>
    [Fact]
    public void TheSetupSeesWhatIsLeftOfSharingWhereItMayNotLook()
    {
        Assert.Equal(SnowflakeProxy.RootPath, PjSetup.SharingLeftovers.Folder);
        Assert.Equal(ProxyKeptFile.Suffix, PjSetup.SharingLeftovers.KeptSuffix);
        string above = Path.Join(Path.GetTempPath(), "PuddleJumperTests-" + Guid.NewGuid().ToString("N")), folder = Path.Join(above, "Snowflake"), kept = folder + ".kept";
        _ = Directory.CreateDirectory(folder);
        File.WriteAllText(kept, "x");
        try
        {
            Assert.Equal([folder, kept], PjSetup.SharingLeftovers.Read(folder));
            Close(new DirectoryInfo(folder));
            Close(new FileInfo(kept));
            Close(new DirectoryInfo(above));
            Assert.False(Directory.Exists(folder));   // the look a program would try first, which says it is gone
            Assert.Equal([folder, kept], PjSetup.SharingLeftovers.Read(folder));
            Assert.Empty(PjSetup.SharingLeftovers.Read(Path.Join(above, "Other")));
            Assert.Empty(PjSetup.SharingLeftovers.Read(Path.Join(above, "Gone", "Snowflake")));
        }
        finally
        {
            foreach (string path in new[] { above, folder, kept }) { Open(path); }
            Directory.Delete(above, recursive: true);
        }

        const string onlyTheSystem = "D:P(A;OICI;FA;;;SY)", onlyTheSystemFile = "D:P(A;;FA;;;SY)";

        static void Close(FileSystemInfo item)
        {
            if (item is DirectoryInfo d)
            {
                DirectorySecurity closed = new();
                closed.SetSecurityDescriptorSddlForm(onlyTheSystem, AccessControlSections.Access);
                d.SetAccessControl(closed);
                return;
            }
            FileSecurity file = new();
            file.SetSecurityDescriptorSddlForm(onlyTheSystemFile, AccessControlSections.Access);
            ((FileInfo)item).SetAccessControl(file);
        }

        // the owner may always change the permissions back
        static void Open(string path)
        {
            if (path.EndsWith(".kept", StringComparison.Ordinal))
            {
                FileSecurity file = new();
                file.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
                new FileInfo(path).SetAccessControl(file);
                return;
            }
            DirectorySecurity open = new();
            open.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
            new DirectoryInfo(path).SetAccessControl(open);
        }
    }

    /// <summary>Only the record Puddle Jumper writes on its service says the sharing is its own.</summary>
    [Fact]
    public void TheSetupTakesSharingForOursOnlyByItsRecord()
    {
        string path = @"Software\PuddleJumperTests-" + Guid.NewGuid().ToString("N");
        using Microsoft.Win32.RegistryKey hive = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path);
        try
        {
            Assert.False(PjSetup.SharingService.RecordOf(hive));
            using Microsoft.Win32.RegistryKey service = hive.CreateSubKey(@"SYSTEM\CurrentControlSet\Services\SgcSnowflake");
            Assert.False(PjSetup.SharingService.RecordOf(hive));
            foreach ((object value, bool ours) in new (object, bool)[] { ("Chappaai", false), (1, false), ("PuddleJumper", true) })
            {
                service.SetValue("SgcApp", value);
                Assert.Equal(ours, PjSetup.SharingService.RecordOf(hive));
                service.DeleteValue("SgcApp");
            }
            Assert.False(PjSetup.SharingService.IsSwitchedOff(hive));
            foreach ((object value, bool off) in new (object, bool)[] { (2, false), (3, false), (4, true), ("4", false) })
            {
                service.SetValue("Start", value);
                Assert.Equal(off, PjSetup.SharingService.IsSwitchedOff(hive));
                service.DeleteValue("Start");
            }
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path); }
    }
}
