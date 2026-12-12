// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.IO;
using PuddleJumper.App;
using Sgc.Core;
using Sgc.TestSupport;
using PjSetup = setup::PuddleJumper.Setup;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The installed copy removes the 0.8.0 beta's per-user copy at its start (#142): only the installed copy, on a worker thread, never failing, with the
/// shared clean-up and the setup window's id. Every test works in a made-up profile folder of its own under the temp folder, never a real profile.
/// </summary>
public sealed class EarlierBetaLeftoversTests : IDisposable
{
    private readonly string _profile = Path.Combine(Path.GetTempPath(), "pj-beta-leftovers-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    public EarlierBetaLeftoversTests() => Directory.CreateDirectory(_profile);

    public void Dispose() => Directory.Delete(_profile, recursive: true);

    private string BetaFolder => Path.Combine(_profile, EarlierBetaLeftovers.BetaAppId);
    private string BetaLog => Path.Combine(_profile, "velopack", "velopack_" + EarlierBetaLeftovers.BetaAppId + ".log");

    private void MakeBeta()
    {
        Directory.CreateDirectory(BetaFolder);
        File.WriteAllText(Path.Combine(BetaFolder, "Update.exe"), "not Velopack's");   // no Velopack binary here, so this folder must stay
        Directory.CreateDirectory(Path.GetDirectoryName(BetaLog)!);
        File.WriteAllText(BetaLog, "a log");
    }

    private IReadOnlyList<string> RemoveFromMadeUp(string id, Action<string> log) => VelopackLeftovers.RemoveFrom(_profile, id, log);

    private void Add(string line) { lock (_log) { _log.Add(line); } }

    [Fact]
    public async Task TheInstalledCopyRunsTheSharedCleanUpWithTheBetasId()
    {
        MakeBeta();
        Task? run = EarlierBetaLeftovers.Start(installedCopy: true, RemoveFromMadeUp, Add);
        Assert.NotNull(run);
        await run.WaitAsync(TimeSpan.FromSeconds(30));   // a fault would be thrown here, and a hang ends in a TimeoutException
        Assert.False(File.Exists(BetaLog));   // removed by its exact name
        Assert.False(Directory.Exists(Path.GetDirectoryName(BetaLog)));   // and the shared velopack folder, left empty
        Assert.True(File.Exists(Path.Combine(BetaFolder, "Update.exe")));   // an Update.exe that is not Velopack's is never touched
    }

    [Fact]
    public void ABuildOrATestRunDoesNothing()
    {
        MakeBeta();
        bool called = false;
        Task? run = EarlierBetaLeftovers.Start(installedCopy: false, (id, log) => { called = true; return RemoveFromMadeUp(id, log); }, Add);
        Assert.Null(run);
        Assert.False(called);
        Assert.True(File.Exists(BetaLog));
    }

    [Fact]
    public async Task AFailureNeverReachesTheApp()
    {
        Task? run = EarlierBetaLeftovers.Start(installedCopy: true, (_, _) => throw new UnauthorizedAccessException("made up"), Add);
        Assert.NotNull(run);
        await run.WaitAsync(TimeSpan.FromSeconds(30));   // a fault would be thrown here, and a hang ends in a TimeoutException
        Assert.Equal(TaskStatus.RanToCompletion, run.Status);
        Assert.Contains(_log, line => line.Contains("not removed", StringComparison.Ordinal) && line.Contains("made up", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailingLogNeverReachesTheAppEither()
    {
        Task? run = EarlierBetaLeftovers.Start(installedCopy: true, (_, _) => throw new IOException("made up"), _ => throw new InvalidOperationException("no log"));
        Assert.NotNull(run);
        await run.WaitAsync(TimeSpan.FromSeconds(30));   // a fault would be thrown here, and a hang ends in a TimeoutException
        Assert.Equal(TaskStatus.RanToCompletion, run.Status);
    }

    [Fact]
    public void ItLooksForTheSameIdTheSetupWindowDoes() => Assert.Equal(EarlierBetaLeftovers.BetaAppId, PjSetup.SetupWording.Facts.EarlierVelopackAppId);

    [Fact]
    public void TheAppStartsItWithTheInstalledCopyTestAndTheSharedCleanUp()
    {
        string app = File.ReadAllText(Repo.File("src/PuddleJumper.App/App.xaml.cs"));
        Assert.Contains("EarlierBetaLeftovers.Start(ownsSignIn, VelopackLeftovers.RemoveForThisPerson, EarlierBetaLeftovers.TraceLine);", app, StringComparison.Ordinal);
    }
}
