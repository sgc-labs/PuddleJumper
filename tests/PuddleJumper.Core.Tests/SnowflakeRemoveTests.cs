// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>Removing a Snowflake proxy: only what is this proxy's, checked first, and nothing at all when anything does not match.</summary>
public sealed class SnowflakeRemoveTests
{
    private const string Root = @"C:\ProgramData\Midway\Snowflake";
    private const string Service = "MidwaySnowflake";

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
        pc.Folder[SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=MidwaySnowflake\r\nkind=tor\r\n");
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

    [Fact]
    public void TheCommandLineAndStartTypeAreReadFromScQc()
    {
        const string output = "[SC] QueryServiceConfig SUCCESS\r\n\r\nSERVICE_NAME: MidwaySnowflake\r\n        TYPE               : 10  WIN32_OWN_PROCESS \r\n        START_TYPE         : 2   AUTO_START  (DELAYED)\r\n        BINARY_PATH_NAME   : \"C:\\a b\\midway-snowflake.exe\" -config \"C:\\a b\\snowflake.conf\"\r\n        SERVICE_START_NAME : NT AUTHORITY\\LocalService\r\n";
        Assert.Equal("\"C:\\a b\\midway-snowflake.exe\" -config \"C:\\a b\\snowflake.conf\"", SnowflakeServiceCommands.ParseImagePath(output));
        Assert.Equal("delayed-auto", SnowflakeServiceCommands.ParseStartType(output));
        Assert.Equal("auto", SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 2   AUTO_START\r\n"));
        Assert.Equal("demand", SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 3   DEMAND_START\r\n"));
        Assert.Equal("disabled", SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 4   DISABLED\r\n"));
        Assert.Null(SnowflakeServiceCommands.ParseStartType("        START_TYPE         : 0   BOOT_START\r\n"));
        Assert.Null(SnowflakeServiceCommands.ParseImagePath("nothing"));
        Assert.Equal(["qc", "MidwaySnowflake"], SnowflakeServiceCommands.QueryConfig("MidwaySnowflake"));
    }
}
