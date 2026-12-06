// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// PuddleJumper#1: no window test reaches the real PC. Every place a window asks the PC something (<see cref="RealPcSeam"/>) has a stand-in that TestInit sets before any test;
/// the real answer is counted when it is reached, and <see cref="RealPcEndOfRun"/>, the last test of the run, fails if a count is above zero. These tests are of that
/// arrangement: a seam without a stand-in, a window whose own answers still reach the PC, a count that does not count, or a report that stays silent.
/// </summary>
public sealed class RealPcSeamTests
{
    private static bool HasStandIn(RealPcSeam seam) => seam switch
    {
        RealPcSeam.ServiceProbe => MainWindow.TestProbe is not null,
        RealPcSeam.ProxyRead => MainWindow.TestRead is not null,
        RealPcSeam.ServiceAction => MainWindow.TestRunAction is not null,
        RealPcSeam.ProgramCheck => ThisProgram.TestCheck is not null,
        RealPcSeam.CountsOn => MainWindow.TestReadCountsOn is not null,
        RealPcSeam.CountryLists => SettingsWindow.TestReadCountries is not null,
        RealPcSeam.Uninstall => SettingsWindow.TestStartUninstall is not null,
        RealPcSeam.SharingProgram => SharingProgramReader.TestReader is not null,
        _ => throw new InvalidOperationException($"{seam} has no stand-in listed here: add it to TestInit and to this test."),
    };

    [Fact]
    public void EveryPlaceAWindowAsksThePcHasAStandInBeforeAnyTestRuns()
    {
        foreach (RealPcSeam seam in Enum.GetValues<RealPcSeam>())
        {
            Assert.True(HasStandIn(seam), $"{seam} has no stand-in set by TestInit, so a window test would ask the real PC");
        }
    }

    [Fact]
    public void AWindowBuiltWithNothingSetAnswersFromTheStandInsAndReachesNoRealReader() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        MainWindow main = new();
        SettingsWindow settings = new(new SnowflakeSettings(7, 1234, 0, 1, false, true), 0);
        try
        {
            Assert.Null(main.Read(CancellationToken.None).GetAwaiter().GetResult());
            // the stand-in for the service's answer is one that has not come yet (a window's first moments on a PC that never set sharing up), until the window gives up waiting
            using CancellationTokenSource gaveUp = new();
            Task<ControlResult> probing = main.Probe(gaveUp.Token);
            Assert.False(probing.IsCompleted);
            gaveUp.Cancel();
            Assert.True(Sta.Until(() => probing.IsCompleted));   // its continuation runs on the window's own thread
            Assert.True(probing.IsCanceled);
            Assert.Equal(ControlResult.Done, main.RunAction(ControlAction.Pause, CancellationToken.None).GetAwaiter().GetResult());
            Assert.False(main.ReadCountsOn());
            Assert.False(main.ProgramCheck.HasBeenReplacedAsync().GetAwaiter().GetResult());
            Assert.False(settings.ProgramCheck.HasBeenReplacedAsync().GetAwaiter().GetResult());
            Assert.Null(settings.ReadCountries(new SnowflakeSettings(7, 1234, 0, 1, false, true), CancellationToken.None).GetAwaiter().GetResult());
            Assert.Equal(UninstallStart.Failed, settings.StartUninstall(null!));
            Assert.Equal(SharingProgramState.UpToDate, main.ReadSharingProgram(CancellationToken.None).GetAwaiter().GetResult());
            Assert.Equal(SharingProgramState.UpToDate, settings.ReadSharingProgram(CancellationToken.None).GetAwaiter().GetResult());
            Assert.Empty(RealPc.Counts.Reaches());   // none was counted: the run's own end asserts the same for every test
        }
        finally
        {
            main.Close();
            settings.Close();
        }
    });

    [Fact]
    public void EachCountCountsItsOwnSeamAndTheReportNamesWhatWasReached()
    {
        RealPcCounts counts = new();
        Assert.Null(RealPcReport.Problem(counts));
        foreach (RealPcSeam seam in Enum.GetValues<RealPcSeam>())
        {
            Assert.Equal(0, counts.Of(seam));
        }
        counts.Reached(RealPcSeam.ProgramCheck);
        counts.Reached(RealPcSeam.ProgramCheck);
        counts.Reached(RealPcSeam.CountryLists);
        Assert.Equal(2, counts.Of(RealPcSeam.ProgramCheck));
        Assert.Equal(1, counts.Of(RealPcSeam.CountryLists));
        Assert.Equal(0, counts.Of(RealPcSeam.ServiceProbe));
        string? problem = RealPcReport.Problem(counts);
        Assert.NotNull(problem);
        Assert.Contains("ProgramCheck x2", problem);
        Assert.Contains("CountryLists x1", problem);
        Assert.DoesNotContain("ServiceProbe", problem);
    }
}
