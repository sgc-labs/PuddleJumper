// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The speed limit through set-up, settings, update and removal. The sharing program holds its limit itself; one an earlier version made in Windows is moved over
/// in a run already approved, goes only once the program reports the number, and is always put back when a later step fails.
/// </summary>
public sealed class SnowflakeSpeedLimitTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private const string Name = "SgcLabs-SgcSnowflake";
    private static readonly string Exe = Path.Join(Root, SnowflakeLayout.ExeName);
    private static readonly SpeedLimit Another = new(@"C:\Other\x.exe", 1);
    private static readonly byte[] OldProgram = Encoding.ASCII.GetBytes("the program before the upgrade");

    private static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    private static Task<ElevatedResult> RunAsync(IElevatedOperation op, params (string Key, object Value)[] values) =>
        ElevatedRunner.RunAsync(op, new ElevatedRequest(op.Name, Args(values), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static SnowflakeSetup Setup(FakePc pc, bool home = false) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc, limits: pc, home: () => home);

    private static Task<ElevatedResult> SetUpAsync(FakePc pc, int? rate, bool home = false) =>
        RunAsync(Setup(pc, home), [("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false), .. rate is { } r ? new[] { ("rateMbit", (object)r) } : []]);

    private static SnowflakeSettingsChange Change(FakePc pc, bool home = false) =>
        new(pc, pc, pc, pc, pc, Root, pc, pc, Service, (_, _) => Task.CompletedTask, pc, program: pc, pinnedSha256: FakePc.ExeSha, home: () => home);

    private static Task<ElevatedResult> SaveAsync(FakePc pc, int? rate, bool home = false, params (string Key, object Value)[] more) =>
        RunAsync(Change(pc, home), [("userSid", FakePc.UserSid), .. rate is { } r ? new[] { ("rateMbit", (object)r) } : [], .. more]);

    private static Task<ElevatedResult> UpdateAsync(FakePc pc, bool home = false) =>
        RunAsync(new SnowflakeUpdate(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, limits: pc, home: () => home), ("userSid", FakePc.UserSid));

    private static SnowflakeRemove Remove(FakePc pc) => new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc);

    private static async Task<FakePc> WithProxyAsync(int? rate)
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc, rate)).Done);
        pc.Log.Clear();
        return pc;
    }

    /// <summary>Sharing as an earlier version left it: the limit is in Windows and not in the settings.</summary>
    private static async Task<FakePc> WithOldLimitAsync(int mbit = 5, bool oldProgram = false)
    {
        FakePc pc = await WithProxyAsync(null);
        pc.Limits[Name] = Ours(mbit);
        if (oldProgram) { pc.Folder![SnowflakeLayout.ExeName] = OldProgram; }
        return pc;
    }

    private static SpeedLimit Ours(int mbit) => new(Exe, mbit * 1_000_000L);

    // ---- the limit in force, as Settings shows it

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(8, 0, 8)]
    [InlineData(0, 5, 5)]
    [InlineData(8, 5, 5)]   // both apply until an approved run moves the old one over, so the lower is what holds
    [InlineData(3, 5, 3)]
    public void TheSpeedInForceIsTheLowerOfTheTwo(int program, int old, int inForce) => Assert.Equal(inForce, SnowflakeProxy.SpeedInForce(program, old));

    [Fact]
    public void TheOldLimitCountsOnlyWhenItIsOursAndNotOnWindowsHome()
    {
        string name = SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName), exe = System.IO.Path.Join(SnowflakeProxy.RootPath, SnowflakeLayout.ExeName);
        FakePc pc = new();
        Assert.Equal(0, SnowflakeProxy.OldSpeedMbit(pc, home: false));
        pc.Limits[name] = new SpeedLimit(exe, 4_500_000);
        Assert.Equal(5, SnowflakeProxy.OldSpeedMbit(pc, home: false));   // rounded up, as it is moved over
        Assert.Equal(0, SnowflakeProxy.OldSpeedMbit(pc, home: true));
        pc.Limits[name] = new SpeedLimit(@"C:\Other\sgc-snowflake.exe", 4_500_000);
        Assert.Equal(0, SnowflakeProxy.OldSpeedMbit(pc, home: false));
        pc.FindLimitFault = new UnauthorizedAccessException();
        Assert.Throws<UnauthorizedAccessException>(() => SnowflakeProxy.OldSpeedMbit(pc, home: false));   // not "no limit"
        Assert.Equal(0, SnowflakeProxy.OldSpeedMbit(pc, home: true));   // Home never applies one, so Windows is not asked
    }

    // ---- set-up

    [Theory]
    [InlineData(5)]
    [InlineData(0)]
    [InlineData(null)]
    public async Task ASetupWritesTheSpeedInTheSettingsAndMakesNoLimitInWindows(int? rate)
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc, rate)).Done);
        Assert.Equal(rate ?? 0, pc.Settings().RateMbit);
        Assert.Equal(rate > 0, pc.Log.Contains("rate asked"));
        Assert.Empty(pc.Limits);
        Assert.DoesNotContain("limit-create", pc.Log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASetupWhoseSpeedIsNotTakenFails(bool home)
    {
        FakePc pc = new() { SaysNoRate = true };
        if (home) { pc.Limits[Name] = Ours(5); }   // one that Windows Home never applied holds nothing back
        ElevatedResult r = await SetUpAsync(pc, 5, home);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Null(pc.ServiceState);
        Assert.Equal(home ? 1 : 0, pc.Limits.Count);
    }

    [Fact]
    public async Task AFailedSetupLeavesTheLimitAsItWas()
    {
        FakePc pc = new() { FailCommand = "sdset" };
        pc.Limits[Name] = Ours(3);
        ElevatedResult r = await SetUpAsync(pc, 5);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(Ours(3), pc.Limits[Name]);
        Assert.Null(pc.ServiceState);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(0)]
    public async Task ASetupLeavesAnotherProgramsLimitAlone(int rate)
    {
        FakePc pc = new();
        pc.Limits[Name] = Another;
        Assert.True((await SetUpAsync(pc, rate)).Done);
        Assert.Equal(rate, pc.Settings().RateMbit);
        Assert.Equal(Another, pc.Limits[Name]);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("limit-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASetupTakesItsOwnLeftoverLimitAwayOnceTheProgramHoldsTheSpeed()
    {
        FakePc pc = new();
        pc.Limits[Name] = new SpeedLimit(Exe.ToUpperInvariant(), 1);   // matched without regard to case, as Windows does
        Assert.True((await SetUpAsync(pc, 7)).Done);
        Assert.Equal(7, pc.Settings().RateMbit);
        Assert.Empty(pc.Limits);
        Assert.True(pc.Log.IndexOf("rate asked") < pc.Log.IndexOf("limit-remove"));
    }

    [Fact]
    public async Task ASetupKeepsItsOwnLeftoverLimitWhileTheProgramDoesNotReportTheSpeed()
    {
        FakePc pc = new() { SaysNoRate = true };
        pc.Limits[Name] = Ours(5);
        Assert.True((await SetUpAsync(pc, 5)).Done);
        Assert.Equal(5, pc.Settings().RateMbit);
        Assert.Equal(Ours(5), pc.Limits[Name]);
    }

    [Theory]
    [InlineData(20, false)]   // the one in Windows is higher than what was asked for
    [InlineData(5, true)]     // Windows does not say whether there is one
    public async Task ASetupFailsWhereNothingIsKnownToHoldTheSpeed(int left, bool silent)
    {
        FakePc pc = new() { SaysNoRate = true, FindLimitFault = silent ? new UnauthorizedAccessException() : null };
        pc.Limits[Name] = Ours(left);
        Assert.False((await SetUpAsync(pc, 5)).Done);
        Assert.Null(pc.ServiceState);
        Assert.Equal(Ours(left), pc.Limits[Name]);
    }

    [Fact]
    public async Task NoSpeedRemovesOnlyItsOwnLeftoverLimit()
    {
        FakePc pc = new();
        pc.Limits[Name] = new SpeedLimit(Exe, 1);
        Assert.True((await SetUpAsync(pc, 0)).Done);
        Assert.Empty(pc.Limits);
        FakePc silent = new() { FindLimitFault = new UnauthorizedAccessException() };
        Assert.True((await SetUpAsync(silent, 0)).Done);   // no limit was asked for, so this is no reason to stop
    }

    [Fact]
    public async Task ASetupWithoutASpeedFailsIfTheOldLimitStays()
    {
        // it would hold the new proxy to the old rate while the settings say "no limit"
        FakePc pc = new() { FailRemoveLimit = true, RemoveLimitFault = new UnauthorizedAccessException() };
        pc.Limits[Name] = new SpeedLimit(Exe, 1);
        ElevatedResult r = await SetUpAsync(pc, 0);
        Assert.False(r.Done);
        Assert.Null(pc.ServiceState);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10001)]
    public async Task ASpeedOutOfRangeIsNotUnderstood(int rate)
    {
        FakePc pc = new();
        Assert.False((await SetUpAsync(pc, rate)).Done);
        Assert.Null(pc.ServiceState);
    }

    // ---- Save in Settings

    [Fact]
    public async Task TheSettingsMakeChangeAndRemoveTheSpeed()
    {
        FakePc pc = await WithProxyAsync(null);
        foreach (int mbit in (int[])[8, 3, 0, 0])
        {
            Assert.True((await SaveAsync(pc, mbit)).Done);
            Assert.Equal((mbit, mbit), (pc.Settings().RateMbit, pc.TookRateMbit));
        }
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("limit-", StringComparison.Ordinal));
        Assert.DoesNotContain("RateMbit", Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("RUNNING")]
    [InlineData("PAUSED")]
    public async Task ASaveMovesTheOldLimitIntoTheSettings(string state)
    {
        FakePc pc = await WithOldLimitAsync(5);
        pc.ServiceState = state;
        Assert.True((await SaveAsync(pc, null, more: ("pauseOnBattery", true))).Done);
        Assert.Equal((5, 5), (pc.Settings().RateMbit, pc.TookRateMbit));
        Assert.Empty(pc.Limits);
        Assert.True(pc.Log.IndexOf("rate asked") < pc.Log.IndexOf("limit-remove"));
        Assert.Equal(state, pc.ServiceState);
    }

    [Theory]
    [InlineData(8, 5, 5)]
    [InlineData(3, 5, 3)]
    public async Task WhereBothHoldTheLowerIsKept(int inSettings, int inWindows, int kept)
    {
        FakePc pc = await WithProxyAsync(inSettings);
        pc.Limits[Name] = Ours(inWindows);
        Assert.True((await SaveAsync(pc, null, more: ("pauseOnBattery", true))).Done);
        Assert.Equal(kept, pc.Settings().RateMbit);
        Assert.Empty(pc.Limits);
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(2, true)]
    [InlineData(0, true)]
    [InlineData(9, false)]
    [InlineData(2, false)]
    [InlineData(0, false)]
    public async Task ANewNumberWinsOverTheOldLimitInTheSameRun(int mbit, bool running)
    {
        FakePc pc = await WithOldLimitAsync(5);
        if (!running) { pc.ServiceState = "STOPPED"; }
        Assert.True((await SaveAsync(pc, mbit)).Done);
        Assert.Equal(mbit, pc.Settings().RateMbit);
        if (running || mbit == 0) { Assert.Empty(pc.Limits); }
        else { Assert.Equal(Ours(mbit), pc.Limits[Name]); }   // nothing runs that could report it, so both hold the new number
    }

    [Fact]
    public async Task ANewNumberWinsWhereTheProgramNeverReportsIt()
    {
        FakePc pc = await WithOldLimitAsync(5);
        pc.SaysNoRate = true;
        Assert.True((await SaveAsync(pc, 9)).Done);
        Assert.Equal(9, pc.Settings().RateMbit);
        Assert.Equal(Ours(9), pc.Limits[Name]);
        pc.SaysNoRate = false;
        Assert.True((await SaveAsync(pc, 9)).Done);   // the next run finishes it, with nothing changed
        Assert.Empty(pc.Limits);
    }

    [Theory]
    [InlineData(0, 5, true)]
    [InlineData(5, 0, true)]
    [InlineData(0, 5, false)]
    public async Task ASpeedThatIsNotTakenFailsAndTheOldSettingsAreBack(int before, int after, bool never)
    {
        FakePc pc = await WithProxyAsync(before);
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        if (never) { pc.SaysNoRate = true; } else { pc.RateShowsAfter = TimeSpan.FromMinutes(2); }
        ElevatedResult r = await SaveAsync(pc, after);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(before, pc.TookRateMbit);
        Assert.Empty(pc.Limits);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(0)]
    [InlineData(null)]
    public async Task AFailedSettingsChangePutsTheLimitBack(int? rate)
    {
        FakePc pc = await WithOldLimitAsync(5);
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        pc.IgnoreReload = true;   // the proxy never shows it took the new file, so the change fails after the limit was set
        ElevatedResult r = await SaveAsync(pc, rate, more: ("capacity", 25));
        Assert.False(r.Done);
        Assert.Equal(Ours(5), pc.Limits[Name]);
        Assert.Equal(conf, pc.Folder[SnowflakeLayout.ConfName]);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(0)]
    [InlineData(null)]
    public async Task AnUndoDoesNotMakeAgainALimitThatWasNeverTakenAway(int? rate)
    {
        FakePc pc = await WithOldLimitAsync(5);
        pc.FailRemoveLimit = true;   // taking it away fails, so it is still there as it was
        ElevatedResult r = await SaveAsync(pc, rate, more: ("pauseOnBattery", true));
        Assert.False(r.Done);
        Assert.True(r.Undone);   // nothing was lost, so nothing is reported as lost
        Assert.Equal(Ours(5), pc.Limits[Name]);
        Assert.Equal(0, pc.Settings().RateMbit);
        Assert.DoesNotContain("limit-create", pc.Log);
    }

    [Fact]
    public async Task SharingThatWasOffIsOffAgainEvenWhenItsLimitCannotBeMadeAgain()
    {
        FakePc pc = await WithOldLimitAsync(5);
        pc.ServiceState = "STOPPED";
        pc.LimitIsLost = true;
        ElevatedResult r = await SaveAsync(pc, null, more: ("enabled", true));
        Assert.False(r.Done);
        Assert.False(r.Undone);   // the limit is gone, and that is told
        Assert.Contains("limit-create", pc.Log);
        Assert.Equal("STOPPED", pc.ServiceState);
    }

    [Fact]
    public async Task ALimitForAnotherProgramIsNeverChanged()
    {
        FakePc pc = await WithProxyAsync(null);
        pc.Limits[Name] = Another;
        foreach (int? mbit in (int?[])[4, 0, null])
        {
            Assert.True((await SaveAsync(pc, mbit, more: ("pauseOnBattery", mbit is null))).Done);
            Assert.Equal(mbit ?? 0, pc.Settings().RateMbit);
        }
        Assert.Equal(Another, pc.Limits[Name]);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("limit-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnreadableLimitStopsANewNumberAndNothingElse()
    {
        FakePc pc = await WithOldLimitAsync(5);
        pc.FindLimitFault = new UnauthorizedAccessException();
        Assert.False((await SaveAsync(pc, 9)).Done);   // it could be the lower, so the new number might not hold
        Assert.Equal(0, pc.Settings().RateMbit);
        Assert.True((await SaveAsync(pc, null, more: ("pauseOnBattery", true))).Done);
        Assert.True(pc.Settings().PauseOnBattery);
        Assert.Equal(0, pc.Settings().RateMbit);
        Assert.Equal(Ours(5), pc.Limits[Name]);
    }

    [Fact]
    public async Task TheSpeedHasAStepOnlyWhereAnOldLimitMayBe()
    {
        const string step = "Setting how fast it can send";
        FakePc pc = await WithProxyAsync(null);
        string[] Say() => [.. Change(pc).Plan(Args(("userSid", FakePc.UserSid), ("rateMbit", 9))).Select(s => s.Say)];
        Assert.DoesNotContain(step, Say());
        pc.Limits[Name] = Another;
        Assert.DoesNotContain(step, Say());
        pc.Limits[Name] = Ours(5);
        Assert.Contains(step, Say());
        pc.FindLimitFault = new UnauthorizedAccessException();
        Assert.Contains(step, Say());
    }

    /// <summary>Windows cannot say while the steps are listed and can once they run.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public async Task AnOldLimitFoundLateIsStillTakenAway(int mbit)
    {
        FakePc pc = await WithOldLimitAsync(5);
        pc.FindLimitFault = new UnauthorizedAccessException();
        ElevatedRequest request = new(SnowflakeSettingsChange.OperationName, Args(("userSid", FakePc.UserSid), ("rateMbit", mbit)), Guid.NewGuid().ToString("D"));
        ElevatedResult r = await ElevatedRunner.RunAsync(Change(pc), request, _ =>
        {
            pc.FindLimitFault = null;
            return Task.CompletedTask;
        }, CancellationToken.None);
        Assert.True(r.Done);
        Assert.Equal(mbit, pc.Settings().RateMbit);
        Assert.Empty(pc.Limits);
    }

    [Fact]
    public async Task AnEarlierProgramNeverGetsTheLine()
    {
        FakePc pc = await WithOldLimitAsync(5, oldProgram: true);
        ElevatedResult r = await SaveAsync(pc, 9);
        Assert.Equal((false, ElevatedWhy.NotThisProxy), (r.Done, r.Why));
        Assert.True((await SaveAsync(pc, null, more: ("pauseOnBattery", true))).Done);
        Assert.Equal(0, pc.Settings().RateMbit);
        Assert.Equal(Ours(5), pc.Limits[Name]);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("limit-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OnWindowsHomeTheOldLimitCountsForNothingAndGoes()
    {
        FakePc pc = await WithOldLimitAsync(5);
        Assert.True((await SaveAsync(pc, null, home: true, more: ("pauseOnBattery", true))).Done);
        Assert.Equal(0, pc.Settings().RateMbit);
        Assert.Empty(pc.Limits);
        FakePc set = await WithOldLimitAsync(5);
        Assert.True((await SaveAsync(set, 9, home: true)).Done);
        Assert.Equal(9, set.Settings().RateMbit);
        Assert.Empty(set.Limits);
    }

    // ---- an update

    [Theory]
    [InlineData("RUNNING", true)]
    [InlineData("PAUSED", true)]
    [InlineData("RUNNING", false)]
    [InlineData("PAUSED", false)]
    public async Task AnUpdateMovesTheOldLimitOnceTheNewProgramIsInUse(string state, bool oldProgram)
    {
        FakePc pc = await WithOldLimitAsync(5, oldProgram);
        pc.ServiceState = state;
        Assert.True((await UpdateAsync(pc)).Done);
        Assert.Equal((5, 5), (pc.Settings().RateMbit, pc.TookRateMbit));
        Assert.Empty(pc.Limits);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(state, pc.ServiceState);
        Assert.True(pc.Log.IndexOf("conf write") < pc.Log.IndexOf("rate asked"));
        Assert.True(pc.Log.IndexOf("rate asked") < pc.Log.IndexOf("limit-remove"));
        if (oldProgram) { Assert.True(pc.Log.IndexOf("sc start") < pc.Log.IndexOf("conf write")); }
        pc.Log.Clear();
        Assert.True((await UpdateAsync(pc)).Done);   // a second time there is nothing left to do
        Assert.DoesNotContain(pc.Log, l => l is "conf write" or "rate asked" || l.StartsWith("limit-", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("never")]
    [InlineData("slow")]
    [InlineData("stopped")]
    public async Task AnUpdateThatCannotSeeTheNumberHeldKeepsBoth(string how)
    {
        FakePc pc = await WithOldLimitAsync(5, oldProgram: true);
        pc.SaysNoRate = how == "never";
        if (how == "slow") { pc.RateShowsAfter = TimeSpan.FromMinutes(2); }
        if (how == "stopped") { pc.ServiceState = "STOPPED"; }
        Assert.True((await UpdateAsync(pc)).Done);
        Assert.Equal(5, pc.Settings().RateMbit);
        Assert.Equal(Ours(5), pc.Limits[Name]);
        (pc.SaysNoRate, pc.RateShowsAfter, pc.ServiceState) = (false, TimeSpan.FromSeconds(10), "RUNNING");
        Assert.True((await UpdateAsync(pc)).Done);   // the next approved run tries again
        Assert.Equal(5, pc.Settings().RateMbit);
        Assert.Equal(how == "stopped" ? 1 : 0, pc.Limits.Count);   // "RUNNING" by hand never read the file, so nothing reports the number
    }

    [Fact]
    public async Task AnUndoneUpdateGivesTheOldProgramItsOldSettingsBack()
    {
        FakePc pc = await WithOldLimitAsync(5, oldProgram: true);
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        pc.FailRemoveLimit = true;
        ElevatedResult r = await UpdateAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("RUNNING", pc.ServiceState);   // the earlier program refuses settings with the line, and would not be running
        Assert.Equal(Ours(5), pc.Limits[Name]);
        Assert.True(pc.Log.LastIndexOf("conf write") < pc.Log.LastIndexOf("sc start"));
    }

    [Fact]
    public async Task AnUpdateLeavesALimitItMayNotTouch()
    {
        FakePc pc = await WithProxyAsync(null);
        pc.Folder![SnowflakeLayout.ExeName] = OldProgram;
        pc.Limits[Name] = Another;
        Assert.True((await UpdateAsync(pc)).Done);
        Assert.Equal(Another, pc.Limits[Name]);

        FakePc silent = await WithOldLimitAsync(5, oldProgram: true);
        silent.FindLimitFault = new System.Management.ManagementException();
        Assert.True((await UpdateAsync(silent)).Done);   // Windows does not say, so nothing is moved
        Assert.Equal(Ours(5), silent.Limits[Name]);
        Assert.Equal((0, 0), (pc.Settings().RateMbit, silent.Settings().RateMbit));
        Assert.DoesNotContain(pc.Log.Concat(silent.Log), l => l is "conf write" || l.StartsWith("limit-", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("RUNNING")]
    [InlineData("STOPPED")]
    public async Task OnWindowsHomeAnUpdateStartsWithNoLimit(string state)
    {
        FakePc pc = await WithOldLimitAsync(5, oldProgram: true);
        pc.ServiceState = state;
        Assert.True((await UpdateAsync(pc, home: true)).Done);
        Assert.Equal(0, pc.Settings().RateMbit);
        Assert.Empty(pc.Limits);
        Assert.Equal(state, pc.ServiceState);
    }

    // ---- removal

    [Fact]
    public async Task RemovingTheProxyTakesAwayItsLimitToo()
    {
        FakePc pc = await WithOldLimitAsync(5);
        Assert.True((await RunAsync(Remove(pc))).Done);
        Assert.Empty(pc.Limits);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task RemovingGoesThroughWhenWindowsDoesNotAnswerAboutSpeedLimits()
    {
        FakePc pc = await WithOldLimitAsync(5);
        pc.FindLimitFault = new System.Management.ManagementException();
        Assert.Equal(ElevatedRunner.CouldNotFinish, (await RunAsync(Remove(pc))).Reason);   // it may be there still, and the log says so
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.DoesNotContain("limit-remove", pc.Log);   // one that could not be looked at is not touched

        pc.FindLimitFault = null;
        Assert.True((await RunAsync(Remove(pc))).Done);   // removing again, once Windows answers, takes what is left
        Assert.Empty(pc.Limits);
    }

    [Fact]
    public async Task RemovingGoesThroughWhenWindowsStopsAnsweringBeforeTheLimitIsTakenAway()
    {
        FakePc pc = await WithOldLimitAsync(5);
        (pc.FailRemoveLimit, pc.RemoveLimitFault) = (true, new System.Management.ManagementException());
        Assert.Equal(ElevatedRunner.CouldNotFinish, (await RunAsync(Remove(pc))).Reason);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);   // the files go too: the service is gone by then
    }

    [Theory]
    [InlineData(typeof(System.Management.ManagementException), true)]
    [InlineData(typeof(System.Runtime.InteropServices.COMException), true)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    [InlineData(typeof(InvalidOperationException), false)]
    public void OnlyWindowsNotAnsweringCountsAsAFailedLookup(Type kind, bool counts) =>
        Assert.Equal(counts, WindowsSpeedLimits.IsLookupFailure((Exception)Activator.CreateInstance(kind)!));

    [Fact]
    public async Task RemovingLeavesAnotherProgramsLimitAndTakesTheRest()
    {
        FakePc pc = await WithProxyAsync(null);
        pc.Limits[Name] = Another;
        Assert.True((await RunAsync(Remove(pc))).Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.Equal(Another, Assert.Single(pc.Limits).Value);
        Assert.DoesNotContain("limit-remove", pc.Log);
    }
}
