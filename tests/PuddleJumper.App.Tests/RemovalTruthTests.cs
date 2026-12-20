// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using PuddleJumper.Core;
using Sgc.Setup;
using Sgc.Shell;
using Sgc.TestSupport;
using PjSetup = setup::PuddleJumper.Setup;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Issue 277: a removal says sharing stops, or that anyone moves to another volunteer's computer, only where sharing can be helping someone.
/// Once sharing is paused, stopped or already removed there is nobody to move, so the app's questions and the setup's pages say only what is deleted.
/// Where the app or the setup cannot tell, they still say it.
/// </summary>
public sealed class RemovalTruthTests
{
    private const string Moves = "another volunteer";

    private static readonly DateTimeOffset Taken = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static string Said(ConfirmCopy c) => c.Question + " " + c.Line + " " + c.More;

    /// <summary>The app's questions with nobody to move name what is deleted, and keep everything else.</summary>
    [Fact]
    public void TheAppsQuestionsSayAnyoneMovesOnlyWhileSharingHelps()
    {
        List<(ConfirmCopy Helping, ConfirmCopy Idle)> pairs =
        [
            (ConfirmWords.RemoveSharingFor(true), ConfirmWords.RemoveSharingFor(false)),
            (ConfirmWords.RemoveOthersSharingFor(true), ConfirmWords.RemoveOthersSharingFor(false)),
            .. Enum.GetValues<UninstallKind>().Select(kind => (ConfirmWords.RemoveApp(kind), ConfirmWords.RemoveApp(kind, helping: false))),
        ];
        Assert.Equal(ConfirmWords.RemoveSharing, pairs[0].Helping);
        Assert.Equal(ConfirmWords.RemoveOthersSharing, pairs[1].Helping);
        foreach ((ConfirmCopy helping, ConfirmCopy idle) in pairs)
        {
            Assert.Contains(Moves, helping.Line, StringComparison.Ordinal);
            Assert.DoesNotContain(Moves, Said(idle), StringComparison.Ordinal);
            Assert.Contains("logs and totals are deleted.", idle.Line, StringComparison.Ordinal);
            Assert.Equal(helping with { Line = idle.Line }, idle);   // only the line changes
        }
        Assert.Equal("Puddle Jumper stays. The sharing program and its settings, logs and totals are deleted.", pairs[0].Idle.Line);
        Assert.Contains("You can start sharing again later.", pairs[0].Idle.More, StringComparison.Ordinal);
        Assert.Equal("Sharing is removed first, then Puddle Jumper. The sharing program and its settings, logs and totals are deleted.", ConfirmWords.RemoveApp(UninstallKind.Package, helping: false).Line);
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
            w.ApplyView(new ProxyView(null, SnowflakeSummary.SetUpByAnother, ControlAction.RemoveSharing, Taken));   // another account's: this one cannot see it
            Assert.True(w.HelpingNow());
        }
        finally { w.Close(); }
    });

    /// <summary>A service left without its program helps nobody, whatever was read before.</summary>
    [Fact]
    public void SharingLeftBehindHelpsNobody() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ProxyStatus status = new();
        PjWindow w = new(status);
        try
        {
            status.NoteLeftBehind(true);
            w.ApplyView(status.Show(null, Taken));
            Assert.False(w.HelpingNow());
        }
        finally { w.Close(); }
    });

    /// <summary>The setup's Remove page, Working page and stopped removals, by what it saw of the sharing service.</summary>
    [Fact]
    public void TheSetupsRemovalSaysOnlyWhatIsTrueOfSharingHere()
    {
        SetupWords running = PjSetup.SetupWording.Words;
        Assert.Same(PjSetup.SetupWording.Facts, PjSetup.SetupWording.FactsFor(null, sharing: PjSetup.SharingOnThisPc.Running));
        Assert.Equal("Sharing it started stops and is removed.", running.Remove.Line);
        Assert.Contains(Moves, Assert.Single(running.Remove.Facts), StringComparison.Ordinal);

        SetupWords stopped = PjSetup.SetupWording.FactsFor(null, sharing: PjSetup.SharingOnThisPc.Stopped).Words;
        Assert.Equal("Sharing it started is removed.", stopped.Remove.Line);
        Assert.Empty(stopped.Remove.Facts);
        Assert.Equal(running.Working, stopped.Working);

        SetupWords none = PjSetup.SetupWording.FactsFor(null, sharing: PjSetup.SharingOnThisPc.None).Words;
        Assert.Equal("Its files are removed from this PC.", none.Remove.Line);
        Assert.Empty(none.Remove.Facts);
        Assert.Equal("Removing Puddle Jumper's files", none.Working[SetupJob.Remove].Line);
        Assert.Equal("", none.Failed[SetupJob.Remove].Line);   // "Sharing may be off" would be about sharing that was never there
        Assert.Equal("", none.RemoveCancelled.Line);
        Assert.Equal("", none.RemoveStoppedWithoutApp);

        SetupWords unknown = PjSetup.SetupWording.FactsFor(null, sharing: PjSetup.SharingOnThisPc.Unknown).Words;
        Assert.Equal("Any sharing it started stops and is removed.", unknown.Remove.Line);
        Assert.StartsWith("If sharing is on, ", Assert.Single(unknown.Remove.Facts), StringComparison.Ordinal);

        foreach (SetupWords words in new[] { stopped, none, unknown })
        {
            Assert.Equal(running.Remove.Headline, words.Remove.Headline);
            Assert.Equal(running.Remove.Primary, words.Remove.Primary);
            Assert.Equal(running.Remove.LearnMore, words.Remove.LearnMore);
            Assert.Equal(running.Install, words.Install);   // the other jobs' pages are untouched
            Assert.Equal(running.Update, words.Update);
        }
        foreach (string said in new[] { stopped.Remove.Line, none.Remove.Line, none.Working[SetupJob.Remove].Line })
        {
            Assert.DoesNotContain("stops", said, StringComparison.Ordinal);
            Assert.DoesNotContain(Moves, said, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("sharing", none.Working[SetupJob.Remove].Line, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A standard account's install page still says an administrator has to start sharing, whatever the removal's state.</summary>
    [Fact]
    public void TheRemovalStateLeavesTheStandardAccountsWordsAlone()
    {
        SetupFacts standard = PjSetup.SetupWording.FactsFor(new Sgc.Core.ProcessToken(1, false), sharing: PjSetup.SharingOnThisPc.None);
        Assert.Equal("An administrator has to start sharing.", standard.Words.Done[SetupJob.Install].Line);
        Assert.Equal("Its files are removed from this PC.", standard.Words.Remove.Line);
    }

    /// <summary>The setup reads the service the app runs, by the same name.</summary>
    [Fact]
    public void TheSetupReadsTheAppsSharingService()
    {
        Assert.Equal(SnowflakeProxy.ServiceName, PjSetup.SharingService.Name);
        Assert.True(Enum.IsDefined(PjSetup.SharingService.Read()));   // never throws, on any PC
    }
}
