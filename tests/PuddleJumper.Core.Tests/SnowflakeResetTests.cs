// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// After a settings reset sharing waits until the settings are saved: who may save, what counts as a save, what ends the wait and what never does.
/// The sharing program's own half, that no Continue and no restart ends it, is tested beside it (snowflake\host\resethold_test.go).
/// </summary>
public sealed class SnowflakeResetTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private const string OtherAdministrator = "S-1-5-21-1000000000-2000000000-3000000000-1002";
    private static readonly byte[] MonthSoFar = Encoding.ASCII.GetBytes("{\"month\":41}");

    private static Task Now(TimeSpan time, CancellationToken cancel) => Task.CompletedTask;

    private static SnowflakeSettingsChange Change(FakePc pc) => new(pc, pc, pc, pc, pc, Root, pc, pc, Service, Now, logs: pc, program: pc, pinnedSha256: FakePc.ExeSha);

    private static Dictionary<string, JsonElement> Args(string account, params (string Key, object Value)[] values) =>
        values.Prepend(("userSid", account)).ToDictionary(v => v.Item1, v => JsonSerializer.SerializeToElement(v.Item2));

    private static (string, object) AfterReset => (SnowflakeSettingsChange.AfterResetArgument, true);

    private static Task<ElevatedResult> SaveAsync(FakePc pc, string account, params (string Key, object Value)[] values) => RunAsync(Change(pc), Args(account, values));

    private static Task<ElevatedResult> RunAsync(IElevatedOperation op, Dictionary<string, JsonElement> args) =>
        ElevatedRunner.RunAsync(op, new ElevatedRequest(op.Name, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static Task<ElevatedResult> PutRightAsync(FakePc pc, bool byTheInstaller)
    {
        return RunAsync(PutsRight(pc, byTheInstaller), Args(FakePc.UserSid));
    }

    /// <summary>Sharing with a 50 GB limit, its program up to date, one account named (<see cref="FakePc.UserSid"/>), and this stop.</summary>
    private static async Task<FakePc> WaitingAsync(string state = "PAUSED", byte[]? stop = null)
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: Now, random: _ => 1, limits: pc, records: pc);
        Assert.True((await RunAsync(setup, Args(FakePc.UserSid, ("capacity", 25), ("capGB", 50), ("capDay", 7), ("pauseOnBattery", false), ("pauseOnMetered", false)))).Done);
        (pc.ServiceState, pc.StopContent) = (state, stop ?? ProxyStop.SettingsReset);
        pc.Totals = new() { ["state.json"] = MonthSoFar };
        pc.Log.Clear();
        return pc;
    }

    private static void StillWaits(FakePc pc)
    {
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
        Assert.NotEqual("RUNNING", pc.ServiceState);
    }

    // ---- what ends the wait

    [Theory]
    [InlineData(FakePc.UserSid, "PAUSED")]
    [InlineData(FakePc.UserSid, "STOPPED")]        // the PC, or only the program, not up since
    [InlineData(OtherAdministrator, "PAUSED")]
    [InlineData(OtherAdministrator, "STOPPED")]
    public async Task ASaveByTheAccountOrByAnyAdministratorEndsTheWaitAndStartsNothing(string account, string state)
    {
        FakePc pc = await WaitingAsync(state);
        string rules = pc.Sddl;
        Assert.True((await SaveAsync(pc, account, AfterReset, ("capGB", 20))).Done);
        Assert.True(pc.StopContent is []);                       // an ordinary stop, there at every moment
        Assert.Equal(20, pc.Settings().CapGB);
        Assert.Equal(state, pc.ServiceState);
        Assert.Equal((rules, FakePc.UserSid), (pc.Sddl, pc.FolderReaderSid));   // saving makes nobody the one who sees the numbers
        Assert.DoesNotContain("sc start", pc.Log);
        Assert.DoesNotContain("stop delete", pc.Log);
        Assert.DoesNotContain("stop make", pc.Log);
        Assert.Equal("stop end", pc.Log[^1]);
        if (state == "PAUSED") { Assert.Equal(SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]), pc.TookSha); }
    }

    [Theory]
    [InlineData("PAUSED", true)]
    [InlineData("STOPPED", true)]
    [InlineData("PAUSED", false)]
    public async Task ASaveThatChangesNothingCounts(string state, bool allSent)
    {
        FakePc pc = await WaitingAsync(state);
        byte[] before = pc.Folder![SnowflakeLayout.ConfName];
        Assert.True((await (allSent ? SaveAsync(pc, OtherAdministrator, AfterReset, ("capacity", 25), ("capGB", 50), ("capDay", 7)) : SaveAsync(pc, OtherAdministrator, AfterReset, ("capGB", 50)))).Done);
        Assert.True(pc.StopContent is []);
        Assert.Equal(before, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(state, pc.ServiceState);
        Assert.Equal(state == "PAUSED", pc.Log.Contains("sc control"));   // a program that is up shows that it has these settings
    }

    [Fact]
    public async Task WithItsLogsDeletedTooTheWaitEndsLast()
    {
        FakePc pc = await WaitingAsync();
        Assert.True((await SaveAsync(pc, FakePc.UserSid, AfterReset, ("capGB", 50), ("keepLogs", false), ("deleteLogs", true))).Done);
        Assert.True(pc.StopContent is []);
        Assert.Equal("stop end", pc.Log[^1]);
        Assert.Equal(1, pc.Log.Count(l => l == "stop end"));
    }

    [Fact]
    public async Task SwitchingSharingOffIsASaveToo()
    {
        FakePc pc = await WaitingAsync();
        Assert.True((await SaveAsync(pc, FakePc.UserSid, AfterReset, ("capGB", 50), ("enabled", false))).Done);
        Assert.Equal(("STOPPED", false), (pc.ServiceState, pc.Settings().Enabled));
        Assert.True(pc.StopContent is []);
    }

    // ---- what does not

    /// <summary>A window opened before the reset shows the settings from then, and sends only what was changed in it.</summary>
    [Fact]
    public async Task ASaveFromAWindowThatDidNotShowTheResetSavesAndGoesOnWaiting()
    {
        FakePc pc = await WaitingAsync();
        Assert.True((await SaveAsync(pc, FakePc.UserSid, ("capacity", 30))).Done);
        Assert.Equal(30, pc.Settings().Capacity);
        StillWaits(pc);
    }

    [Theory]
    [InlineData("program")]
    [InlineData("file")]
    [InlineData("file, after")]
    [InlineData("last")]
    public async Task ASaveThatFailsLeavesTheWaitAndTheSettings(string fails)
    {
        FakePc pc = await WaitingAsync();
        (pc.IgnoreReload, pc.ConfWriteFails, pc.ConfWriteFailsAfter, pc.FailEndReset) = (fails == "program", fails == "file", fails == "file, after", fails == "last");
        Assert.False((await SaveAsync(pc, OtherAdministrator, AfterReset, ("capGB", 20))).Done);
        pc.ConfWriteFails = false;
        Assert.Equal(50, pc.Settings().CapGB);
        StillWaits(pc);
    }

    [Fact]
    public async Task AProgramThatDoesNotShowTheSettingsLeavesTheWaitWhenNothingChanged()
    {
        FakePc pc = await WaitingAsync();
        pc.IgnoreReload = true;
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { CapGB = 10 }));   // written since the program read it
        Assert.False((await SaveAsync(pc, FakePc.UserSid, AfterReset, ("capGB", 10))).Done);
        StillWaits(pc);
    }

    [Fact]
    public async Task SettingsThatWereResetAgainMeanwhileGoOnWaiting()
    {
        FakePc pc = await WaitingAsync("STOPPED");
        IReadOnlyList<ElevatedStep> steps = Change(pc).Plan(Args(FakePc.UserSid, AfterReset, ("capGB", 20)));
        foreach (ElevatedStep step in steps.SkipLast(1)) { await step.Do(CancellationToken.None); }
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(SnowflakeSetup.StartingSettings));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => steps[^1].Do(CancellationToken.None));
        StillWaits(pc);
    }

    /// <summary>Anybody signed in may start the service, and one started before the save has read the settings from before it.</summary>
    [Theory]
    [InlineData("PAUSED")]
    [InlineData("START_PENDING")]
    public async Task AProgramStartedDuringTheSaveLeavesTheWait(string state)
    {
        FakePc pc = await WaitingAsync("STOPPED");
        IReadOnlyList<ElevatedStep> steps = Change(pc).Plan(Args(FakePc.UserSid, AfterReset, ("capGB", 20)));
        foreach (ElevatedStep step in steps.SkipLast(1)) { await step.Do(CancellationToken.None); }
        pc.ServiceState = state;
        Assert.Equal(ElevatedWhy.ProxyBusy, (await Assert.ThrowsAsync<ElevatedRefusal>(() => steps[^1].Do(CancellationToken.None))).Why);
        StillWaits(pc);
    }

    /// <summary>A whole form says that sharing is on. The pinned program comes up waiting; any other may not heed the stop.</summary>
    [Theory]
    [InlineData(true, "PAUSED")]
    [InlineData(false, "STOPPED")]
    public async Task ASaveThatSaysSharingIsOnNeverMakesItShare(bool pinned, string after)
    {
        FakePc pc = await WaitingAsync("STOPPED");
        if (!pinned) { pc.Folder![SnowflakeLayout.ExeName] = Encoding.ASCII.GetBytes("the program before the upgrade"); }
        Assert.True((await SaveAsync(pc, FakePc.UserSid, AfterReset, ("capGB", 20), ("enabled", true))).Done);
        Assert.Equal((after, 20), (pc.ServiceState, pc.Settings().CapGB));
        Assert.True(pc.StopContent is []);
    }

    // ---- who may save

    public static TheoryData<string?> NoReset => [null, "", "1766223000\n", "stopped\n", "totals-lost\n", "settings-reset", "settings-reset\n\n"];

    [Theory]
    [MemberData(nameof(NoReset))]
    public async Task WithNoResetAnotherAdministratorMayNotSave(string? says)
    {
        FakePc pc = await WaitingAsync();
        byte[]? there = pc.StopContent = says is null ? null : Encoding.ASCII.GetBytes(says);
        ElevatedResult r = await SaveAsync(pc, OtherAdministrator, AfterReset, ("capGB", 20));
        Assert.Equal((false, ElevatedWhy.NotThisProxy), (r.Done, r.Why));
        Assert.Equal((50, there), (pc.Settings().CapGB, pc.StopContent));
        Assert.True((await SaveAsync(pc, FakePc.UserSid, AfterReset, ("capGB", 50))).Done);   // for the account itself it is a save like any other
        Assert.Equal(there, pc.StopContent);
    }

    [Fact]
    public async Task AnotherAdministratorMaySaveOnlyAfterSeeingTheReset()
    {
        FakePc pc = await WaitingAsync();
        ElevatedResult r = await SaveAsync(pc, OtherAdministrator, ("capGB", 20));
        Assert.Equal((false, ElevatedWhy.NotThisProxy), (r.Done, r.Why));
        Assert.Equal(50, pc.Settings().CapGB);
        StillWaits(pc);
    }

    [Theory]
    [InlineData(FakePc.UserSid)]
    [InlineData(OtherAdministrator)]
    public async Task AStopThatIsHeldIsTriedAgainLater(string account)
    {
        FakePc pc = await WaitingAsync();
        pc.HeldFile = "stop";
        Assert.Equal(ElevatedWhy.FileInUse, (await SaveAsync(pc, account, AfterReset, ("capGB", 20))).Why);
        pc.HeldFile = null;
        Assert.Equal(50, pc.Settings().CapGB);
        StillWaits(pc);
    }

    [Fact]
    public async Task TheRequestSaysAfterResetOrNothing()
    {
        FakePc pc = await WaitingAsync();
        Assert.Equal(ElevatedRunner.NotUnderstood, (await SaveAsync(pc, FakePc.UserSid, (SnowflakeSettingsChange.AfterResetArgument, false), ("capGB", 20))).Reason);
        Assert.Equal(ElevatedRunner.NotUnderstood, (await SaveAsync(pc, FakePc.UserSid)).Reason);
        Assert.Equal(ElevatedRunner.NotUnderstood, (await SaveAsync(pc, FakePc.UserSid, AfterReset)).Reason);                       // with the limit the window showed
        Assert.Equal(ElevatedRunner.NotUnderstood, (await SaveAsync(pc, FakePc.UserSid, AfterReset, ("capacity", 30))).Reason);
        StillWaits(pc);
    }

    // ---- from the reset to sharing

    private static Task<ControlResult> PressStartAsync(FakePc pc) => SnowflakeServiceControl.SwitchSharingAsync(on: true, pc, pc.Send, Service, Now, CancellationToken.None);

    /// <summary>
    /// The whole way, against a program that refuses a Continue while the stop says that the settings were reset: no Start works before the save, and the first one after it does,
    /// with the limit that was saved.
    /// </summary>
    [Theory]
    [InlineData("settings damaged", "RUNNING", false, FakePc.UserSid)]
    [InlineData("settings damaged", "STOPPED", false, FakePc.UserSid)]
    [InlineData("settings damaged", "PAUSED", false, OtherAdministrator)]
    [InlineData("folder gone", "STOPPED", true, FakePc.UserSid)]
    public async Task AfterAResetStartWorksOnceTheSettingsAreSaved(string how, string state, bool byTheInstaller, string account)
    {
        FakePc pc = await WaitingAsync(state);
        pc.StopContent = null;
        if (how == "folder gone") { (pc.FolderRoot, pc.Folder) = (null, null); }
        else { pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("not settings"); }
        Assert.True((await PutRightAsync(pc, byTheInstaller)).Done);
        StillWaits(pc);

        Assert.Equal(ControlResult.DidNotStart, await PressStartAsync(pc));
        StillWaits(pc);
        pc.PowerBack();   // a restart of the PC changes nothing
        Assert.Equal(ControlResult.DidNotStart, await PressStartAsync(pc));
        StillWaits(pc);

        Assert.True((await SaveAsync(pc, account, AfterReset, ("capGB", 20))).Done);
        Assert.NotEqual("RUNNING", pc.ServiceState);   // saving shares nothing
        Assert.Equal(ControlResult.Done, await PressStartAsync(pc));
        Assert.Equal(("RUNNING", 20), (pc.ServiceState, pc.Settings().CapGB));
        Assert.Null(pc.StopContent);
        Assert.Equal(SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]), pc.TookSha);
    }

    // ---- no repair, update or remake ends it

    [Theory]
    [InlineData("PAUSED", true, true)]
    [InlineData("PAUSED", true, false)]
    [InlineData("STOPPED", true, true)]
    [InlineData("STOPPED", false, false)]
    [InlineData("RUNNING", true, true)]
    [InlineData("RUNNING", true, false)]
    public async Task AnUpdateOrARepairDuringTheWaitLeavesIt(string state, bool oldProgram, bool byTheInstaller)
    {
        FakePc pc = await WaitingAsync(state);
        if (oldProgram) { pc.Folder![SnowflakeLayout.ExeName] = Encoding.ASCII.GetBytes("the program before the upgrade"); }
        Assert.True((await PutRightAsync(pc, byTheInstaller)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(50, pc.Settings().CapGB);
        StillWaits(pc);
    }

    [Fact]
    public async Task SettingsRepairedDuringTheWaitLeaveItThoughTheirLimitIsKnown()
    {
        FakePc pc = await WaitingAsync("STOPPED");
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]).Replace("Capacity=25", "Capacity=2\u00015", StringComparison.Ordinal));
        Assert.True((await PutRightAsync(pc, byTheInstaller: false)).Done);
        Assert.Equal(50, pc.Settings().CapGB);
        StillWaits(pc);
    }

    [Theory]
    [InlineData("cut short", true)]
    [InlineData("cut short", false)]
    [InlineData("service gone", true)]
    [InlineData("service gone", false)]
    public async Task SharingMadeAgainDuringTheWaitGoesOnWaitingWithItsSettings(string how, bool byTheInstaller)
    {
        FakePc pc = await WaitingAsync("STOPPED");
        if (how == "cut short") { pc.Unfinished = true; }
        else { (pc.ServiceState, pc.ServiceRecord, pc.Sddl) = (null, null, FakePc.Original); }
        Assert.True((await PutRightAsync(pc, byTheInstaller)).Done);
        Assert.Contains("folder create", pc.Log);
        Assert.Equal((50, "PAUSED"), (pc.Settings().CapGB, pc.ServiceState));
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        StillWaits(pc);
    }

    // ---- the power goes before any one thing a run does

    private static readonly byte[] EarlierProgram = Encoding.ASCII.GetBytes("an earlier program, which shares whatever the stop says");

    private static SnowflakeInstall PutsRight(FakePc pc, bool byTheInstaller = false)
    {
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: Now, random: _ => 1, inventory: pc, limits: pc, records: pc, home: () => false);
        SnowflakeUpdate update = new(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, Now, stop: pc, limits: pc, home: () => false);
        return new SnowflakeInstall(setup, update, pc, pc, pc, pc, pc, pc, Root, Service, pc, Now, () => false, byTheInstaller, pc, pc, home: () => false);
    }

    /// <summary>Does the run's steps until the power goes: no undo. Then the PC starts again. True when the power held to the end.</summary>
    private static async Task<bool> UntilThePowerGoesAsync(FakePc pc, IElevatedOperation op, Dictionary<string, JsonElement> args, int after)
    {
        pc.Log.PowerGoesAfter = after;
        try
        {
            foreach (ElevatedStep step in op.Plan(args)) { await step.Do(CancellationToken.None); }
        }
        catch (PowerCut) { }
        bool held = !pc.Log.PowerWent;
        pc.PowerBack();
        return held;
    }

    /// <summary>A limit was lost, or a wait was on. Wherever the run is cut, the PC starts again with nothing shared, and the next run ends with sharing waiting.</summary>
    [Theory]
    [InlineData("settings damaged", "STOPPED", true)]
    [InlineData("settings damaged", "RUNNING", true)]
    [InlineData("settings damaged", "STOPPED", false)]
    [InlineData("settings damaged", "RUNNING", false)]
    [InlineData("folder gone", "STOPPED", false)]
    [InlineData("waiting, service gone", "STOPPED", false)]
    [InlineData("waiting, cut short before", "STOPPED", false)]
    [InlineData("waiting", "STOPPED", true)]
    public async Task WhereverARunIsCutNothingIsSharedWithoutTheLimit(string how, string state, bool earlierProgram)
    {
        int cuts = 0, unproven = 0;
        for (bool held = false; !held; cuts++)
        {
            FakePc pc = await WaitingAsync(state, how.StartsWith("waiting", StringComparison.Ordinal) ? ProxyStop.SettingsReset : null);
            if (!how.StartsWith("waiting", StringComparison.Ordinal)) { pc.StopContent = null; }
            if (earlierProgram) { pc.Folder![SnowflakeLayout.ExeName] = EarlierProgram; }
            switch (how)
            {
                case "settings damaged": pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("not settings"); break;
                case "folder gone": (pc.FolderRoot, pc.Folder) = (null, null); break;
                case "waiting, service gone": (pc.ServiceState, pc.ServiceRecord, pc.Sddl) = (null, null, FakePc.Original); break;
                case "waiting, cut short before": pc.Unfinished = true; break;
                default: break;
            }
            pc.Log.Clear();
            held = await UntilThePowerGoesAsync(pc, PutsRight(pc), Args(FakePc.UserSid), cuts);
            string at = $"cut after {cuts}: {string.Join(", ", pc.Log.TakeLast(4))}";
            // an earlier program beside a wait and sound settings is what no released version leaves: until it is replaced, it shares
            if (how != "waiting") { Assert.True(pc.ServiceState != "RUNNING", at); }
            if (pc.ServiceState is not null && pc.ServiceRecord is null)
            {
                // Between two calls to Windows the new service has no record that it is Puddle Jumper's. A service without one is never touched, so sharing is refused.
                Assert.Equal("sc create", pc.Log[^1]);
                Assert.Equal(ElevatedWhy.NotThisProxy, (await PutRightAsync(pc, byTheInstaller: false)).Why);
                unproven++;
                continue;
            }
            Assert.True((await PutRightAsync(pc, byTheInstaller: false)).Done, at);
            Assert.True(ProxyStop.IsSettingsReset(pc.StopContent), at);
            Assert.True(pc.ServiceState != "RUNNING", at);
            Assert.True(pc.Settings().CapGB == (how.StartsWith("waiting", StringComparison.Ordinal) ? 50 : 0), at);
            Assert.Null(pc.SavedBeside);
        }
        Assert.True(cuts > 10, $"only {cuts} cuts");
        Assert.InRange(unproven, 0, 1);
    }

    [Theory]
    [InlineData("PAUSED")]
    [InlineData("STOPPED")]
    public async Task WhereverASaveIsCutTheWaitEndsOnlyWithTheNewSettings(string state)
    {
        int cuts = 0, waited = 0;
        for (bool held = false; !held; cuts++)
        {
            FakePc pc = await WaitingAsync(state);
            held = await UntilThePowerGoesAsync(pc, Change(pc), Args(OtherAdministrator, AfterReset, ("capGB", 30)), cuts);
            string at = $"cut after {cuts}: {string.Join(", ", pc.Log.TakeLast(4))}";
            Assert.True(pc.ServiceState != "RUNNING", at);
            if (ProxyStop.IsSettingsReset(pc.StopContent)) { waited++; }
            else
            {
                Assert.True(pc.StopContent is []);
                Assert.True(pc.Settings().CapGB == 30, at);
            }
        }
        Assert.InRange(waited, 3, cuts - 1);   // both ends of the save were seen
    }

    // ---- a record of what was kept that cannot be read

    [Theory]
    [InlineData("", true)]                      // there, and not to be read or trusted
    [InlineData("{\"Settings\":", true)]
    [InlineData("null", true)]
    [InlineData("{}", true)]
    [InlineData("[1]", true)]
    [InlineData("", false)]
    [InlineData("null", false)]
    public async Task WhatWasKeptAndCannotBeReadCountsAsAReset(string kept, bool serviceThere)
    {
        FakePc pc = await WaitingAsync("STOPPED", ProxyStop.NoTime);
        pc.SavedBeside = Encoding.ASCII.GetBytes(kept);
        if (!serviceThere) { (pc.ServiceState, pc.ServiceRecord, pc.Sddl) = (null, null, FakePc.Original); }
        Assert.True((await PutRightAsync(pc, byTheInstaller: true)).Done);
        Assert.Equal(50, pc.Settings().CapGB);                  // what the folder still had is not lost with it
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        Assert.Null(pc.SavedBeside);                            // said once, not at every run
        StillWaits(pc);
        Assert.True((await SaveAsync(pc, FakePc.UserSid, AfterReset, ("capGB", 50))).Done);
        Assert.True((await PutRightAsync(pc, byTheInstaller: true)).Done);
        Assert.True(pc.StopContent is []);
    }

    [Fact]
    public async Task WithNothingElseLeftWhatCannotBeReadCountsAsAReset()
    {
        FakePc pc = new() { SavedBeside = [] };
        Assert.True((await PutRightAsync(pc, byTheInstaller: true)).Done);
        Assert.Equal(SnowflakeSetup.StartingSettings.CapGB, pc.Settings().CapGB);
        StillWaits(pc);
    }

    // ---- the real file

    [Theory]
    [InlineData("")]
    [InlineData("1766223000\n")]
    [InlineData("settings-reset\n")]
    [InlineData("a file longer than any this program or the sharing program writes")]
    public void TheWordIsWrittenOverWhatIsThereAndCutInItsPlace(string there)
    {
        using TestFolder temp = new();
        string file = temp.Combine(ProxyStop.FileName);
        using SafeNode data = SafeFs.OpenRoot(temp.Path, directory: true);
        Assert.False(ProxyStopFile.HeldInPlace(data));          // none there: the caller makes it
        ProxyStopFile.CutInPlace(data);                         // and nothing to cut
        Assert.False(File.Exists(file));
        File.WriteAllText(file, there);
        using SafeNode first = SafeFs.OpenChild(data, ProxyStop.FileName, directory: false);
        Assert.True(ProxyStopFile.HeldInPlace(data));
        Assert.Equal(ProxyStop.SettingsReset, File.ReadAllBytes(file));
        ProxyStopFile.CutInPlace(data);
        Assert.Empty(File.ReadAllBytes(file));
        using (SafeNode last = SafeFs.OpenChild(data, ProxyStop.FileName, directory: false)) { Assert.Equal(first.FileId, last.FileId); }   // the same file all along
        Assert.Single(Directory.GetFileSystemEntries(temp.Path));
    }

    [Theory]
    [InlineData("1766223000\n")]
    [InlineData("totals-lost\n")]
    [InlineData("settings-reset")]
    [InlineData("settings-reset\nand more")]
    public void AStopThatSaysAnythingElseIsNotCut(string there)
    {
        using TestFolder temp = new();
        File.WriteAllText(temp.Combine(ProxyStop.FileName), there);
        using SafeNode data = SafeFs.OpenRoot(temp.Path, directory: true);
        ProxyStopFile.CutInPlace(data);
        Assert.Equal(there, File.ReadAllText(temp.Combine(ProxyStop.FileName)));
    }

    /// <summary>The service can write its data folder, so the name may be a second name of another file: that one is never written.</summary>
    [Fact]
    public void ANameThatIsAnotherFilesTooIsNeverWrittenThrough()
    {
        using TestFolder temp = new();
        string other = temp.Combine("other");
        File.WriteAllBytes(other, ProxyStop.SettingsReset);
        Host.MakeHardLink(temp.Combine(ProxyStop.FileName), other);
        using SafeNode data = SafeFs.OpenRoot(temp.Path, directory: true);
        _ = Assert.Throws<UnsafePathException>(() => ProxyStopFile.CutInPlace(data));
        Assert.Equal(ProxyStop.SettingsReset, File.ReadAllBytes(other));
        File.WriteAllText(other, "theirs");
        Assert.False(ProxyStopFile.HeldInPlace(data));          // the name goes, and the caller makes a file of its own there
        Assert.Equal("theirs", File.ReadAllText(other));
        Assert.False(File.Exists(temp.Combine(ProxyStop.FileName)));
    }

    [Fact]
    public void AFolderInItsPlaceDoesNotStopTheWord()
    {
        using TestFolder temp = new();
        _ = temp.MakeDirectory(ProxyStop.FileName);
        using SafeNode data = SafeFs.OpenRoot(temp.Path, directory: true);
        Assert.False(ProxyStopFile.HeldInPlace(data));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public void ALinkToAFolderInItsPlaceGoesAndTheFolderStays()
    {
        using TestFolder temp = new();
        using TestFolder other = new();
        File.WriteAllText(other.Combine("kept.txt"), "kept");
        Host.MakeJunction(temp.Combine(ProxyStop.FileName), other.Path);
        using SafeNode data = SafeFs.OpenRoot(temp.Path, directory: true);
        Assert.False(ProxyStopFile.HeldInPlace(data));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
        Assert.Equal("kept", File.ReadAllText(other.Combine("kept.txt")));
    }

    [Fact]
    public void AFolderWithSomethingInItInItsPlaceFailsTheRunAndIsNotTakenForTheWord()
    {
        using TestFolder temp = new();
        File.WriteAllText(Path.Combine(temp.MakeDirectory(ProxyStop.FileName), "x"), "x");
        using SafeNode data = SafeFs.OpenRoot(temp.Path, directory: true);
        Assert.ThrowsAny<IOException>(() => ProxyStopFile.HeldInPlace(data));
    }

    /// <summary>What Windows refuses to open is another program's doing, not a damaged file.</summary>
    [Fact]
    public void ARefusalToOpenWhatWasKeptCountsAsHeld()
    {
        Assert.True(KeptSharing.IsDenied(new IOException("no", new System.ComponentModel.Win32Exception(5))));
        Assert.True(KeptSharing.IsDenied(new UnauthorizedAccessException()));
        Assert.False(KeptSharing.IsDenied(new IOException("no", new System.ComponentModel.Win32Exception(1392))));   // a damaged one
        Assert.False(KeptSharing.IsDenied(new UnsafePathException("a link")));
        Assert.True(KeptSharing.IsHeld(KeptSharing.AsHeld(new UnauthorizedAccessException())));
    }
}
