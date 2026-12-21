// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>The speed limit through setup, settings and removal: made with the proxy, changed on request, taken away with it, and always put back when a later step fails.</summary>
public sealed class SnowflakeSpeedLimitTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private const string Name = "SgcLabs-SgcSnowflake";
    private static readonly string Exe = Path.Combine(Root, SnowflakeLayout.ExeName);

    private static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    private static Task<ElevatedResult> RunAsync(IElevatedOperation op, params (string Key, object Value)[] values) =>
        ElevatedRunner.RunAsync(op, new ElevatedRequest(op.Name, Args(values), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static SnowflakeSetup Setup(FakePc pc) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc, limits: pc);

    private static Task<ElevatedResult> SetUpAsync(FakePc pc, int? rate) =>
        RunAsync(Setup(pc), [("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false), .. rate is { } r ? new[] { ("rateMbit", (object)r) } : []]);

    private static SnowflakeSettingsChange Change(FakePc pc) => new(pc, pc, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc);

    private static SnowflakeRemove Remove(FakePc pc) => new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc);

    private static async Task<FakePc> WithProxyAsync(int? rate)
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc, rate)).Done);
        pc.Log.Clear();
        return pc;
    }

    [Fact]
    public async Task ASetupWithASpeedMakesALimitForTheProxysProgram()
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc, 5)).Done);
        Assert.Equal(new SpeedLimit(Exe, 5_000_000), pc.Limits[Name]);
    }

    [Fact]
    public async Task ASetupWithoutASpeedMakesNoLimit()
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc, null)).Done);
        Assert.True((await SetUpAsync(new FakePc(), 0)).Done);
        Assert.Empty(pc.Limits);
    }

    [Fact]
    public async Task AFailedSetupTakesTheLimitBackAway()
    {
        FakePc pc = new() { FailCommand = "sdset" };
        ElevatedResult r = await SetUpAsync(pc, 5);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Empty(pc.Limits);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task ASetupRefusesATakenLimitNameAndChangesNothing()
    {
        FakePc pc = new();
        pc.Limits[Name] = new SpeedLimit(@"C:\Other\x.exe", 1);
        ElevatedResult r = await SetUpAsync(pc, 5);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.SpeedLimitInTheWay, r.Why);
        Assert.Null(pc.ServiceState);
        Assert.Equal(1, pc.Limits[Name].BitsPerSecond);
    }

    [Fact]
    public async Task ASetupMakesAgainALimitLeftForItsOwnProgram()
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc, 5)).Done);
        string exe = pc.Limits[Name].ExePath;
        FakePc again = new();
        again.Limits[Name] = new SpeedLimit(exe.ToUpperInvariant(), 1);
        ElevatedResult r = await SetUpAsync(again, 7);
        Assert.True(r.Done);
        Assert.Equal(new SpeedLimit(exe, 7_000_000), again.Limits[Name]);
    }

    [Fact]
    public async Task ALimitThatAppearsMidSetupIsLeftAlone()
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask,
            random: _ => { pc.Limits[Name] = new SpeedLimit(@"C:\Other\x.exe", 1); return 1; }, inventory: pc, limits: pc);   // the port is picked after the check has looked
        ElevatedResult r = await RunAsync(setup, [("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false), ("rateMbit", 5)]);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Null(pc.ServiceState);
        Assert.Equal(new SpeedLimit(@"C:\Other\x.exe", 1), pc.Limits[Name]);
    }

    [Fact]
    public async Task NoSpeedRemovesOnlyItsOwnLeftoverLimit()
    {
        FakePc pc = new();
        pc.Limits[Name] = new SpeedLimit(Exe, 1);
        Assert.True((await SetUpAsync(pc, 0)).Done);
        Assert.Empty(pc.Limits);
        FakePc other = new();
        other.Limits[Name] = new SpeedLimit(@"C:\Other\x.exe", 1);
        Assert.True((await SetUpAsync(other, 0)).Done);
        Assert.Equal(new SpeedLimit(@"C:\Other\x.exe", 1), other.Limits[Name]);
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

    [Fact]
    public async Task TheSettingsMakeChangeAndRemoveTheLimit()
    {
        FakePc pc = await WithProxyAsync(null);
        Assert.True((await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("rateMbit", 8))).Done);
        Assert.Equal(new SpeedLimit(Exe, 8_000_000), pc.Limits[Name]);
        Assert.True((await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("rateMbit", 3))).Done);
        Assert.Equal(3_000_000, pc.Limits[Name].BitsPerSecond);
        Assert.True((await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("rateMbit", 0))).Done);
        Assert.Empty(pc.Limits);
        Assert.True((await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("rateMbit", 0))).Done);   // none to remove is fine
    }

    [Fact]
    public async Task AFailedSettingsChangePutsTheLimitBack()
    {
        FakePc pc = await WithProxyAsync(5);
        pc.IgnoreReload = true;   // the proxy never shows it took the new file, so the change fails after the limit was set
        ElevatedResult r = await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("capacity", 25), ("rateMbit", 9));
        Assert.False(r.Done);
        Assert.Equal(5_000_000, pc.Limits[Name].BitsPerSecond);

        FakePc none = await WithProxyAsync(5);
        none.IgnoreReload = true;
        Assert.False((await RunAsync(Change(none), ("userSid", FakePc.UserSid), ("capacity", 25), ("rateMbit", 0))).Done);
        Assert.Equal(new SpeedLimit(Exe, 5_000_000), none.Limits[Name]);   // a limit taken away is made again as it was
    }

    [Fact]
    public async Task ALimitMadeBySettingsIsTakenAwayWhenALaterStepFails()
    {
        FakePc pc = await WithProxyAsync(null);
        pc.IgnoreReload = true;
        Assert.False((await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("capacity", 25), ("rateMbit", 9))).Done);
        Assert.Empty(pc.Limits);
    }

    [Fact]
    public async Task AnUndoDoesNotMakeAgainALimitThatWasNeverTakenAway()
    {
        FakePc pc = await WithProxyAsync(5);
        pc.FailRemoveLimit = true;   // taking it away fails, so it is still there as it was
        ElevatedResult r = await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("rateMbit", 0));
        Assert.False(r.Done);
        Assert.True(r.Undone);   // nothing was lost, so nothing is reported as lost
        Assert.Equal(5_000_000, pc.Limits[Name].BitsPerSecond);
        Assert.DoesNotContain("limit-create", pc.Log);
    }

    [Fact]
    public async Task TheProgramOfALimitIsMatchedWithoutRegardToCase()
    {
        FakePc pc = await WithProxyAsync(null);
        pc.Limits[Name] = new SpeedLimit(Exe.ToUpperInvariant(), 2_000_000);
        Assert.True((await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("rateMbit", 4))).Done);
        Assert.Equal(4_000_000, pc.Limits[Name].BitsPerSecond);
    }

    [Fact]
    public async Task ALimitForAnotherProgramIsNeverChanged()
    {
        FakePc pc = await WithProxyAsync(null);
        pc.Limits[Name] = new SpeedLimit(@"C:\Other\x.exe", 1);
        byte[] confBefore = pc.Folder![SnowflakeLayout.ConfName];
        string stateBefore = pc.ServiceState!;
        ElevatedResult r = await RunAsync(Change(pc), ("userSid", FakePc.UserSid), ("rateMbit", 4));
        Assert.False(r.Done);
        Assert.Equal(confBefore, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(stateBefore, pc.ServiceState);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal(new SpeedLimit(@"C:\Other\x.exe", 1), pc.Limits[Name]);
    }

    [Fact]
    public async Task RemovingTheProxyTakesAwayItsLimitToo()
    {
        FakePc pc = await WithProxyAsync(5);
        Assert.True((await RunAsync(Remove(pc), FakePc.OwnMode, ("userSid", FakePc.UserSid))).Done);
        Assert.Empty(pc.Limits);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task RemovingGoesThroughWhenWindowsDoesNotAnswerAboutSpeedLimits()
    {
        FakePc pc = await WithProxyAsync(5);
        pc.FindLimitFault = new System.Management.ManagementException();
        Assert.True((await RunAsync(Remove(pc), FakePc.OwnMode, ("userSid", FakePc.UserSid))).Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.DoesNotContain("limit-remove", pc.Log);   // one that could not be looked at is not touched

        pc.FindLimitFault = null;
        Assert.True((await RunAsync(Remove(pc), FakePc.OwnMode, ("userSid", FakePc.UserSid))).Done);   // removing again, once Windows answers, takes what is left
        Assert.Empty(pc.Limits);
    }

    [Fact]
    public async Task RemovingGoesThroughWhenWindowsStopsAnsweringBeforeTheLimitIsTakenAway()
    {
        FakePc pc = await WithProxyAsync(5);
        (pc.FailRemoveLimit, pc.RemoveLimitFault) = (true, new System.Management.ManagementException());
        Assert.True((await RunAsync(Remove(pc), FakePc.OwnMode, ("userSid", FakePc.UserSid))).Done);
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
    public async Task RemovingStopsAtAnotherProgramsLimit()
    {
        FakePc pc = await WithProxyAsync(null);
        pc.Limits[Name] = new SpeedLimit(@"C:\Other\x.exe", 1);
        ElevatedResult r = await RunAsync(Remove(pc), FakePc.OwnMode, ("userSid", FakePc.UserSid));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.NotNull(pc.FolderRoot);
        Assert.Single(pc.Limits);
    }
}
