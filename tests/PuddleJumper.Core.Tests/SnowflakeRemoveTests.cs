// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>Removing a Snowflake proxy: only what is this proxy's, checked first, and nothing at all when anything does not match.</summary>
public sealed class SnowflakeRemoveTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";

    private static SnowflakeRemove Remove(FakePc pc) => new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask);

    private static Task<ElevatedResult> RunAsync(FakePc pc, Dictionary<string, JsonElement>? args = null) =>
        ElevatedRunner.RunAsync(Remove(pc), new ElevatedRequest(SnowflakeRemove.OperationName, args ?? [], Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>A PC with a proxy set up by the real setup.</summary>
    private static async Task<FakePc> WithProxyAsync()
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1);
        ElevatedResult r = await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName,
            new Dictionary<string, JsonElement>
            {
                ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
                ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false),
            }, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        pc.Log.Clear();
        return pc;
    }

    [Fact]
    public async Task AProxyThatWasSetUpIsRemovedWholeAndThePcIsAsItWasFound()
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task ARunningProxyIsStoppedBeforeItsFolderIsDeleted()
    {
        FakePc pc = await WithProxyAsync();
        _ = await RunAsync(pc);
        Assert.True(pc.Log.IndexOf("sc stop") < pc.Log.IndexOf("folder remove"));
        Assert.True(pc.Log.IndexOf("sc delete") < pc.Log.IndexOf("folder remove"));
    }

    [Fact]
    public async Task WhenThereIsNothingThereNothingIsDone()
    {
        FakePc pc = new();
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
        Assert.DoesNotContain("source remove", pc.Log);
    }

    [Fact]
    public async Task AFolderWithNoMarkerIsNeverDeleted()
    {
        FakePc pc = await WithProxyAsync();
        _ = pc.Folder!.Remove(SnowflakeLayout.MarkerName);
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.NotNull(pc.FolderRoot);
        Assert.Equal("RUNNING", pc.ServiceState);   // checked first: nothing was touched
        Assert.DoesNotContain("sc delete", pc.Log);
    }

    [Fact]
    public async Task AMarkerForAnotherServiceOrKindIsNeverTrusted()
    {
        FakePc pc = await WithProxyAsync();
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SomethingElse\r\nkind=snowflake\r\n");
        Assert.False((await RunAsync(pc)).Done);
        pc.Folder[SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SgcSnowflake\r\nkind=tor\r\n");
        Assert.False((await RunAsync(pc)).Done);
        Assert.NotNull(pc.FolderRoot);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task AFolderOthersCouldChangeIsNeverDeleted()
    {
        FakePc pc = await WithProxyAsync();
        pc.FolderUnsafe = "the folder can be changed by Users";
        Assert.False((await RunAsync(pc)).Done);
        Assert.NotNull(pc.FolderRoot);
        Assert.DoesNotContain("sc delete", pc.Log);
    }

    [Fact]
    public async Task AServiceThatRunsSomethingElseIsNeverStoppedOrDeleted()
    {
        FakePc pc = await WithProxyAsync();
        pc.ImagePath = "\"C:\\Windows\\System32\\evil.exe\"";
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain("sc stop", pc.Log);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Fact]
    public async Task AnEventSourceThatIsNotOursIsLeftAlone()
    {
        FakePc pc = await WithProxyAsync();
        pc.Source = EventSourceKind.Other;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(EventSourceKind.Other, pc.Source);
        Assert.DoesNotContain("source remove", pc.Log);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task WhatIsLeftOfACutShortRemovalIsStillTakenAway()
    {
        FakePc pc = await WithProxyAsync();
        pc.FolderRoot = null;   // the folder is gone already
        pc.Folder = null;
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
    }

    [Fact]
    public async Task AFolderThatCannotBeDeletedSaysItCouldNotBeFinished()
    {
        FakePc pc = await WithProxyAsync();
        pc.FailRemoveFolder = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);
    }

    [Fact]
    public async Task ARemoveRequestWithAnyArgumentIsRefused()
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, new Dictionary<string, JsonElement> { ["root"] = JsonSerializer.SerializeToElement(@"C:\Windows") });
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(pc.Log);
    }

    // ---- the removal Windows Installer starts asks nobody, so it removes only what Puddle Jumper is proved to have set up (sgc-labs/Chappaai#229)

    /// <summary>What Chappa'ai's script and Puddle Jumper both wrote before the marker named the app.</summary>
    private const string OldMarker = "service=SgcSnowflake\r\nkind=snowflake\r\nset up=2026-12-02 00:00 UTC by Midway\r\nhost-sha256-at-setup=943a34adf5611c6332107ca8bd662952def5a9cb3cc6381c3c0e88785aa3f3f2\r\n";

    private static Task<ElevatedResult> RunInstallersAsync(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeRemove(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, onlyPuddleJumpers: true), new ElevatedRequest(SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static void WithLimit(FakePc pc) => pc.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(Path.Combine(Root, SnowflakeLayout.ExeName), 1_000_000);

    private static void AssertLeftWhole(FakePc pc, ElevatedResult r)
    {
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.True(r.Undone);   // a check refused, so nothing was changed
        Assert.Equal(EventSourceKind.Own, pc.Source);
        _ = Assert.Single(pc.Limits);
        Assert.DoesNotContain(pc.Log, l => l is "sc stop" or "sc delete" or "source remove" or "limit-remove" or "folder remove" or "parent remove");
    }

    [Fact]
    public async Task TheInstallersRemovalTakesAwayAProxyPuddleJumperSetUpWhole()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        Assert.True((await RunInstallersAsync(pc)).Done);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Empty(pc.Limits);
        Assert.Null(pc.FolderRoot);
    }

    [Theory]
    [InlineData(OldMarker, "RUNNING")]   // made before markers named the app: it may be Chappa'ai's
    [InlineData(OldMarker, "PAUSED")]
    [InlineData(OldMarker, "STOPPED")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=Midway\r\nset up=2026-12-04 00:00 UTC by Midway\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=Midway\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\nset up=2026-12-04 00:00 UTC by Chappa'ai\r\n", "RUNNING")]   // sgc-labs/Chappaai#318: the same app under its new name
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=SomethingElse\r\n", "RUNNING")]
    public async Task TheInstallersRemovalLeavesAProxyThatIsNotProvedToBePuddleJumpersExactlyAsItIsAndTheButtonThatAsksStillRemovesIt(string marker, string state)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(marker);
        pc.ServiceState = state;
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        AssertLeftWhole(pc, await RunInstallersAsync(pc));
        Assert.Equal(state, pc.ServiceState);
        Assert.Equal(Root, pc.FolderRoot);
        Assert.Equal(before, pc.Folder);

        Assert.True((await RunAsync(pc)).Done);   // the person's own button, which asks and says it is removed for Chappa'ai too
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheInstallersRemovalLeavesAFolderWithNoMarkerWithOrWithoutItsService(bool service)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        _ = pc.Folder!.Remove(SnowflakeLayout.MarkerName);
        pc.HoldsOnlyOurs = true;   // the button takes this one away
        if (!service) { pc.ServiceState = null; }
        AssertLeftWhole(pc, await RunInstallersAsync(pc));
        Assert.Equal(Root, pc.FolderRoot);
        Assert.True((await RunAsync(pc)).Done);
    }

    [Fact]
    public async Task TheInstallersRemovalLeavesAServiceWhoseFolderIsGoneBecauseNothingSaysWhoseItWas()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.FolderRoot = null;
        pc.Folder = null;
        AssertLeftWhole(pc, await RunInstallersAsync(pc));
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task TheInstallersRemovalStillTakesAwayWhatIsLeftOnceThereIsNeitherAFolderNorAService()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.FolderRoot = null;
        pc.Folder = null;
        pc.ServiceState = null;
        Assert.True((await RunInstallersAsync(pc)).Done);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Empty(pc.Limits);
    }

    [Fact]
    public async Task TheInstallersRemovalKeepsEveryCheckTheButtonsHasForAProxyPuddleJumperSetUp()
    {
        FakePc otherProgram = await WithProxyAsync();
        otherProgram.ImagePath = "\"C:\\Windows\\System32\\other.exe\"";
        FakePc openFolder = await WithProxyAsync();
        openFolder.FolderUnsafe = "the folder can be changed by Users";
        FakePc otherMarker = await WithProxyAsync();
        otherMarker.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SomethingElse\r\nkind=snowflake\r\napp=PuddleJumper\r\n");
        FakePc otherLimit = await WithProxyAsync();
        otherLimit.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(@"C:\Other\other.exe", 1_000_000);
        foreach ((FakePc pc, ElevatedWhy why) in new[] { (otherProgram, ElevatedWhy.NotThisProxy), (openFolder, ElevatedWhy.FolderNotSafe), (otherMarker, ElevatedWhy.NotThisProxy), (otherLimit, ElevatedWhy.NotThisProxy) })
        {
            ElevatedResult r = await RunInstallersAsync(pc);
            Assert.Equal(why, r.Why);
            Assert.Equal("RUNNING", pc.ServiceState);
            Assert.NotNull(pc.FolderRoot);
            Assert.DoesNotContain("sc delete", pc.Log);
        }
    }

    [Fact]
    public void TheCommandLineAndStartTypeAreReadFromScQc()
    {
        const string output = "[SC] QueryServiceConfig SUCCESS\r\n\r\nSERVICE_NAME: SgcSnowflake\r\n        TYPE               : 10  WIN32_OWN_PROCESS \r\n        START_TYPE         : 2   AUTO_START  (DELAYED)\r\n        BINARY_PATH_NAME   : \"C:\\a b\\sgc-snowflake.exe\" -config \"C:\\a b\\snowflake.conf\"\r\n        SERVICE_START_NAME : NT AUTHORITY\\LocalService\r\n";
        Assert.Equal("\"C:\\a b\\sgc-snowflake.exe\" -config \"C:\\a b\\snowflake.conf\"", SnowflakeServiceCommands.ParseImagePath(output));
        Assert.Equal("delayed-auto", SnowflakeServiceCommands.ParseStartType(output));
        Assert.Equal("auto", SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 2   AUTO_START\r\n"));
        Assert.Equal("demand", SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 3   DEMAND_START\r\n"));
        Assert.Equal("disabled", SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 4   DISABLED\r\n"));
        Assert.Null(SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 0   BOOT_START\r\n"));
        Assert.Null(SnowflakeServiceCommands.ParseImagePath("nothing"));
        Assert.Equal(["qc", "SgcSnowflake"], SnowflakeServiceCommands.QueryConfig("SgcSnowflake"));
    }
}
