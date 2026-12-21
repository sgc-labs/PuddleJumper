// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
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
        RealPcSeam.ServiceProbe => MainWindow.TestProbe is not null && MainWindow.TestStartsSoon is not null,
        RealPcSeam.ProxyRead => MainWindow.TestRead is not null,
        RealPcSeam.ServiceAction => MainWindow.TestRunAction is not null,
        RealPcSeam.ProgramCheck => ThisProgram.TestCheck is not null,
        RealPcSeam.CountsOn => MainWindow.TestReadCountsOn is not null,
        RealPcSeam.CountryLists => SettingsWindow.TestReadCountries is not null,
        RealPcSeam.Uninstall => SettingsWindow.TestStartUninstall is not null,
        RealPcSeam.SharingProgram => SharingProgramReader.TestReader is not null,
        RealPcSeam.ElevatedHelper => RefusalFixes.TestRun is not null,
        RealPcSeam.UserAccount => RealPc.TestUserSid is not null,
        RealPcSeam.OpenInstalledCopy => UpdatedWhileOpen.TestOpenNew is not null,
        RealPcSeam.SettingsFile => MainWindow.TestReadSettings is not null,
        RealPcSeam.SpeedLimit => MainWindow.TestReadSpeedMbit is not null,
        RealPcSeam.TorServices => MainWindow.TestCheckTor is not null,
        RealPcSeam.WindowsEdition => RealPc.TestHomeEdition is not null,
        RealPcSeam.SignInStart => SignInStart.TestRead is not null && SignInStart.TestWrite is not null,
        RealPcSeam.DownloadPage => MainWindow.TestOpenDownloadPage is not null,
        RealPcSeam.WindowsSecurity => MainWindow.TestOpenWindowsSecurity is not null,
        RealPcSeam.ReleaseFeed => ReleaseCheck.TestNewest is not null,
        RealPcSeam.ReleaseChoice => ReleaseChoice.TestRead is not null && ReleaseChoice.TestWrite is not null,
        RealPcSeam.VersionSeen => VersionSeen.TestRead is not null && VersionSeen.TestWrite is not null && VersionSeen.TestPlacesKept is not null,
        RealPcSeam.Clipboard => MainWindow.TestCopyToClipboard is not null,
        _ => throw new InvalidOperationException($"{seam} has no stand-in listed here: add it to TestInit and to this test."),
    };

    /// <summary>How many times any real place was reached so far, by any test; a test compares it before and after what it did itself.</summary>
    private static int Reached() => RealPc.Counts.Reaches().Sum(r => r.Count);

    [Fact]
    public void EverySeamHasAStandIn()
    {
        foreach (RealPcSeam seam in Enum.GetValues<RealPcSeam>())
        {
            Assert.True(HasStandIn(seam), $"{seam} has no stand-in set by TestInit, so a window test would ask the real PC");
        }
    }

    [Fact]
    public void UnsetWindowsAnswerFromStandInsNotRealReaders() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int before = Reached();
        MainWindow main = new();
        SettingsWindow settings = new(new SnowflakeSettings(7, 1234, 0, 1, false, true), 0);
        AboutWindow about = new(_ => null, System.IO.Path.GetTempPath());
        try
        {
            // the check for a newer version: the list of releases is never asked for, and the person's choice is neither read nor written
            Assert.Null(about.CheckReleases(CancellationToken.None).GetAwaiter().GetResult());
            Assert.True(ReleaseChoice.Read());
            settings.WriteReleaseChoice(false);
            about.OpenDownloadPage();
            Assert.Null(main.Read(CancellationToken.None).GetAwaiter().GetResult());
            // the stand-in for the service's answer is one that has not come yet (a window's first moments on a PC that never set sharing up), until the window gives up waiting
            using CancellationTokenSource gaveUp = new();
            Task<ControlResult> probing = main.Probe(gaveUp.Token);
            Assert.False(probing.IsCompleted);
            gaveUp.Cancel();
            Assert.True(Sta.Until(() => probing.IsCompleted));   // its continuation runs on the window's own thread
            Assert.True(probing.IsCanceled);
            Assert.False(main.StartsSoon(CancellationToken.None).GetAwaiter().GetResult());
            Assert.Equal(ControlResult.Done, main.RunAction(ControlAction.Pause, CancellationToken.None).GetAwaiter().GetResult());
            Assert.False(main.ReadCountsOn());
            Assert.False(main.ProgramCheck.HasBeenReplacedAsync().GetAwaiter().GetResult());
            Assert.False(settings.ProgramCheck.HasBeenReplacedAsync().GetAwaiter().GetResult());
            Assert.Null(settings.ReadCountries(new SnowflakeSettings(7, 1234, 0, 1, false, true), CancellationToken.None).GetAwaiter().GetResult());
            Assert.Equal(UninstallStart.Failed, settings.StartUninstall(null!));
            Assert.Equal(SharingProgramState.UpToDate, main.ReadSharingProgram(CancellationToken.None).GetAwaiter().GetResult());
            Assert.Equal(SharingProgramState.UpToDate, settings.ReadSharingProgram(CancellationToken.None).GetAwaiter().GetResult());
            // every default that would start the elevated helper, read this PC's files, registry or Windows' management interface, ask who is signed in, start the installed copy or put up a window
            // answers from its stand-in: Windows' permission question is never asked, and nothing is shown or read
            ElevatedOutcome said = main.RunSetUp(CancellationToken.None).GetAwaiter().GetResult();
            Assert.True(said.Declined);
            Assert.True(main.RunSwitchOn(CancellationToken.None).GetAwaiter().GetResult().Declined);
            Assert.True(main.RunUpdate(CancellationToken.None).GetAwaiter().GetResult().Declined);
            Assert.Null(main.ReadSettings());
            Assert.Equal(0, main.ReadSpeedMbit());
            Assert.Null(main.CheckTor());
            main.OpenNewVersion();
            main.OpenDownloadPage();
            _ = main.OpenWindowsSecurity();
            _ = main.CopyToClipboard("x");
            settings.OpenNewVersion();
            Dictionary<string, JsonElement> none = [];
            Assert.True(settings.RunSave(none).GetAwaiter().GetResult().Declined);
            Assert.True(settings.RunRemove().GetAwaiter().GetResult().Declined);
            Assert.True(settings.RunCountries().GetAwaiter().GetResult().Declined);
            Assert.True(settings.RunHelper("operation", none).GetAwaiter().GetResult().Declined);
            Assert.Equal(RealPc.TestUserSid!(), settings.UserSid());
            Assert.Equal(before, Reached());   // none was counted by this test (the run's own end asserts that none was, in any test)
        }
        finally
        {
            main.Close();
            settings.Close();
            about.Close();
        }
    });

    [Fact]
    public void CountsPerSeamAndReportNamesReachedOnes()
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
