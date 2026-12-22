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
        Assert.Contains("You can install Puddle Jumper again later.", idle.More, StringComparison.Ordinal);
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
            }
        }
        finally { w.Close(); }
    });

    /// <summary>The setup's Remove page, Working page and stopped removals, by what it saw of the sharing service.</summary>
    [Fact]
    public void TheSetupsRemovalSaysOnlyWhatIsTrueOfSharingHere()
    {
        SetupWords running = PjSetup.SetupWording.Words;
        Assert.Same(PjSetup.SetupWording.Facts, PjSetup.SetupWording.FactsFor(PjSetup.SharingOnThisPc.Running));
        Assert.Equal("Sharing it started stops and is removed.", running.Remove.Line);
        Assert.Contains(Moves, Assert.Single(running.Remove.Facts), StringComparison.Ordinal);

        SetupWords stopped = PjSetup.SetupWording.FactsFor(PjSetup.SharingOnThisPc.Stopped).Words;
        Assert.Equal("Sharing it started is removed.", stopped.Remove.Line);
        Assert.Empty(stopped.Remove.Facts);
        Assert.Equal(running.Working, stopped.Working);

        SetupWords none = PjSetup.SetupWording.FactsFor(PjSetup.SharingOnThisPc.None).Words;
        Assert.Equal("Its files are removed from this PC.", none.Remove.Line);
        Assert.Empty(none.Remove.Facts);
        Assert.Equal("Removing Puddle Jumper's files", none.Working[SetupJob.Remove].Line);
        Assert.Equal("", none.Failed[SetupJob.Remove].Line);   // "Sharing may be off" would be about sharing that was never there
        Assert.Equal("", none.RemoveCancelled.Line);
        Assert.Equal("", none.RemoveStoppedWithoutApp);

        SetupWords unknown = PjSetup.SetupWording.FactsFor(PjSetup.SharingOnThisPc.Unknown).Words;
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

    /// <summary>A person's stop is a paused service, so the removal does not say that anyone moves; one still changing may be helping someone.</summary>
    [Theory]
    [InlineData(1, "Stopped")]   // SERVICE_STOPPED
    [InlineData(2, "Running")]   // SERVICE_START_PENDING
    [InlineData(3, "Running")]   // SERVICE_STOP_PENDING
    [InlineData(4, "Running")]   // SERVICE_RUNNING
    [InlineData(5, "Running")]   // SERVICE_CONTINUE_PENDING
    [InlineData(6, "Running")]   // SERVICE_PAUSE_PENDING
    [InlineData(7, "Stopped")]   // SERVICE_PAUSED
    public void TheSetupTakesAPausedServiceForStoppedSharing(int state, string expected) => Assert.Equal(expected, PjSetup.SharingService.Of(state).ToString());

    /// <summary>The setup reads the service the app runs, by the same name.</summary>
    [Fact]
    public void TheSetupReadsTheAppsSharingService()
    {
        Assert.Equal(SnowflakeProxy.ServiceName, PjSetup.SharingService.Name);
        Assert.True(Enum.IsDefined(PjSetup.SharingService.Read()));   // never throws, on any PC
    }
}
