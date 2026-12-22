// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The record set-up writes on the service it makes, so the removal Windows runs at uninstall, which asks nobody, can take away a service
/// left by a set-up cut short before the folder's marker was written, and still leaves anything else.
/// </summary>
public sealed class SnowflakeServiceRecordTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";

    private static Dictionary<string, JsonElement> SetupArgs() => new()
    {
        ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
        ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false),
    };

    private static Task<ElevatedResult> SetUpAsync(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeSetup(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, records: pc),
            new ElevatedRequest(SnowflakeSetup.OperationName, SetupArgs(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static Task<ElevatedResult> RemoveAsync(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeRemove(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, records: pc),
            new ElevatedRequest(SnowflakeRemove.OperationName, FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>A PC set up whole by the real set-up, with its speed limit, then cut back to what a set-up stopped after making the service leaves.</summary>
    private static async Task<FakePc> LeftAfterTheServiceAsync(bool emptyFolder)
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc)).Done);
        pc.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(Path.Combine(Root, SnowflakeLayout.ExeName), 1_000_000);
        if (emptyFolder) { pc.Folder!.Clear(); }
        else
        {
            pc.FolderRoot = null;
            pc.Folder = null;
        }
        pc.Log.Clear();
        return pc;
    }

    private static void AssertLeftWhole(FakePc pc, ElevatedResult r, string? record)
    {
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(record, pc.ServiceRecord);
        Assert.Equal(EventSourceKind.Own, pc.Source);
        _ = Assert.Single(pc.Limits);
        Assert.DoesNotContain(pc.Log, l => l is "sc stop" or "sc delete" or "source remove" or "limit-remove" or "folder remove" or "parent remove");
    }

    [Fact]
    public async Task SetUpWritesTheRecordRightAfterMakingTheService()
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc)).Done);
        Assert.Equal(RegistryServiceRecords.RecordValue, pc.ServiceRecord);
        int made = pc.Log.IndexOf("sc create");
        Assert.True(made >= 0);
        Assert.Equal("record write", pc.Log[made + 1]);   // before anything else is done to the service
        Assert.Equal("sc description", pc.Log[made + 2]);
    }

    [Fact]
    public async Task ARecordThatCannotBeWrittenUndoesTheService()
    {
        FakePc pc = new() { RecordWriteFails = true };
        ElevatedResult r = await SetUpAsync(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.ServiceRecord);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task ASetUpUndoneLaterTakesTheRecordWithTheService()
    {
        FakePc pc = new() { SourceCreateFails = true };   // the step after the service's
        ElevatedResult r = await SetUpAsync(pc);
        Assert.False(r.Done);
        Assert.Contains("record write", pc.Log);
        Assert.Contains("sc delete", pc.Log);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.ServiceRecord);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheInstallerRemovesARecordedServiceLeftWithoutItsMarker(bool emptyFolder)
    {
        FakePc pc = await LeftAfterTheServiceAsync(emptyFolder);
        ElevatedResult r = await RemoveAsync(pc);
        Assert.True(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.ServiceRecord);
        Assert.Null(pc.FolderRoot);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Empty(pc.Limits);
    }

    [Theory]
    [InlineData(null)]   // a service no set-up of this version made: 0.9.0's and Chappa'ai's carry none
    [InlineData("puddlejumper")]
    [InlineData("PuddleJumper ")]
    [InlineData(" PuddleJumper")]
    [InlineData("PuddleJumperX")]
    [InlineData("Chappaai")]
    [InlineData("PuddleJumpеr")]   // a Cyrillic letter
    [InlineData("")]
    public async Task TheInstallerLeavesAServiceWithoutTheRecord(string? record)
    {
        foreach (bool emptyFolder in new[] { false, true })
        {
            FakePc pc = await LeftAfterTheServiceAsync(emptyFolder);
            pc.ServiceRecord = record;
            AssertLeftWhole(pc, await RemoveAsync(pc), record);
        }
    }

    [Fact]
    public async Task TheInstallerLeavesAServiceWhoseRecordCannotBeRead()
    {
        FakePc pc = await LeftAfterTheServiceAsync(emptyFolder: false);
        pc.RecordUnreadable = true;
        AssertLeftWhole(pc, await RemoveAsync(pc), RegistryServiceRecords.RecordValue);
    }

    [Fact]
    public async Task TheInstallerLeavesARecordedServiceRunningAnotherProgram()
    {
        FakePc pc = await LeftAfterTheServiceAsync(emptyFolder: false);
        pc.ImagePath = "\"C:\\Windows\\System32\\other.exe\"";
        AssertLeftWhole(pc, await RemoveAsync(pc), RegistryServiceRecords.RecordValue);
    }

    [Theory]
    [InlineData(null)]   // setup's files without a marker
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\nset up=2026-12-04 00:00 UTC by Chappa'ai\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\nset up=2026-12-02 00:00 UTC by Chappa'ai\r\n")]
    public async Task TheRecordNeverVouchesForAFolderWithFiles(string? marker)
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc)).Done);
        pc.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(Path.Combine(Root, SnowflakeLayout.ExeName), 1_000_000);
        if (marker is null) { _ = pc.Folder!.Remove(SnowflakeLayout.MarkerName); }
        else { pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(marker); }
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        pc.Log.Clear();
        AssertLeftWhole(pc, await RemoveAsync(pc), RegistryServiceRecords.RecordValue);
        Assert.Equal(Root, pc.FolderRoot);
        Assert.Equal(before, pc.Folder);
    }

    [Fact]
    public async Task ARemovalTakesAWholeSetUpAndItsRecord()
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc)).Done);
        Assert.True((await RemoveAsync(pc)).Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.ServiceRecord);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task ARecordThatCannotBeReadLeavesTheFolderToDecide()
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc)).Done);
        pc.RecordUnreadable = true;
        Assert.True((await RemoveAsync(pc)).Done);
        Assert.Null(pc.ServiceState);
    }

    [Theory]
    [InlineData("Chappaai", false)]
    [InlineData("puddlejumper", false)]
    [InlineData("", true)]
    [InlineData(null, true)]   // 0.9.0's
    public async Task AWholeSetUpAnotherAppsRecordClaimsIsLeftWhole(string? record, bool taken)
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc)).Done);
        pc.ServiceRecord = record;
        ElevatedResult r = await RemoveAsync(pc);
        Assert.Equal(taken, r.Done);
        if (taken) { Assert.Null(pc.ServiceState); }
        else
        {
            Assert.Equal((ElevatedWhy.NotThisProxy, record, Root), (r.Why, pc.ServiceRecord, pc.FolderRoot));
            Assert.NotNull(pc.ServiceState);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sgc Snowflake")]
    [InlineData(@"..\Tcpip")]
    [InlineData("SgcSnowflake\\Parameters")]
    [InlineData("1Snowflake")]
    public void TheRealRecordTakesOnlyAPlainServiceName(string name)
    {
        RegistryServiceRecords records = new();
        _ = Assert.Throws<ArgumentException>(() => records.Write(name));
        _ = Assert.Throws<ArgumentException>(() => records.ProvesPuddleJumper(name));
        _ = Assert.Throws<ArgumentException>(() => records.NamesAnother(name));
    }

    [Fact]
    public void TheRealRecordOfAServiceThatIsNotThereProvesNothing() =>
        Assert.False(new RegistryServiceRecords().ProvesPuddleJumper("SgcNoSuchServiceForTests") || new RegistryServiceRecords().NamesAnother("SgcNoSuchServiceForTests"));   // only reads
}
