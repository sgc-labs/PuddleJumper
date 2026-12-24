// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>Removing a Snowflake proxy: only what is proved Puddle Jumper's, checked first, and nothing at all when anything does not match.</summary>
public sealed class SnowflakeRemoveTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";

    private static SnowflakeRemove Remove(FakePc pc) => new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, records: pc);

    private static Task<ElevatedResult> RunAsync(FakePc pc, Dictionary<string, JsonElement>? args = null) =>
        ElevatedRunner.RunAsync(Remove(pc), new ElevatedRequest(SnowflakeRemove.OperationName, args ?? FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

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
    public async Task AProxyWeSetUpIsRemovedWhole()
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task WhoeverSetSharingUpItGoes()
    {
        // removing the app takes away the sharing it set up, on purpose without asking whose: no account is named
        FakePc pc = await WithProxyAsync();
        pc.Sddl = ServiceSddl.WithUser(FakePc.Original, "S-1-5-21-1000000000-2000000000-3000000000-1002", grant: true, ServiceSddl.StartStopPauseRights);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.DoesNotContain("sc sdshow", pc.Log);
    }

    [Theory]
    [InlineData("userSid", FakePc.UserSid)]
    [InlineData("mode", "PersonRemovingTheirOwn")]   // what 0.9.1's app sent
    [InlineData("root", @"C:\Windows")]
    public async Task ARemoveRequestWithAnyArgumentIsRefused(string key, string value)
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, new Dictionary<string, JsonElement> { [key] = JsonSerializer.SerializeToElement(value) });
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(pc.Log);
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
    public async Task AServiceRunningAnotherProgramIsLeftAlone()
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
        pc.ServiceRecord = RegistryServiceRecords.RecordValue;   // what set-up writes on the service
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

    // ---- one thing that stays leaves nothing else behind

    /// <summary>Everything a removal takes, and what is kept beside the folder.</summary>
    private static async Task<(FakePc Pc, FakeHomeNetworkBlocks Blocks, SnowflakeRemove Remove)> WithEverythingAsync()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.SavedBeside = [1];
        FakeHomeNetworkBlocks blocks = new();
        blocks.Rules[SnowflakeProxy.HomeNetworkBlockName(Service)] = Path.Combine(Root, SnowflakeLayout.ExeName);
        return (pc, blocks, new SnowflakeRemove(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, blocks, pc, pc));
    }

    private static readonly string[] Everything = ["service", "source", "limit", "folder", "kept", "rule"];

    private static string[] Left(FakePc pc, FakeHomeNetworkBlocks blocks)
    {
        bool[] there = [pc.ServiceState is not null, pc.Source != EventSourceKind.None, pc.Limits.Count != 0, pc.FolderRoot is not null, pc.SavedBeside is not null, blocks.Rules.Count != 0];
        return [.. Everything.Where((_, i) => there[i])];
    }

    private static Task<ElevatedResult> RunAsync(SnowflakeRemove remove) =>
        ElevatedRunner.RunAsync(remove, new ElevatedRequest(SnowflakeRemove.OperationName, FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    [Theory]
    [InlineData("nothing")]
    [InlineData("source", "source")]
    [InlineData("limit", "limit")]
    [InlineData("limit not found out", "limit")]
    [InlineData("folder", "folder")]
    [InlineData("kept", "kept")]
    [InlineData("folder and kept", "folder", "kept")]
    [InlineData("rule", "rule")]
    public async Task AStepThatFailsLeavesOnlyItsOwn(string failing, params string[] left)
    {
        (FakePc pc, FakeHomeNetworkBlocks blocks, SnowflakeRemove remove) = await WithEverythingAsync();
        switch (failing)
        {
            case "source": pc.RemoveSourceFault = new UnauthorizedAccessException("no"); break;
            case "limit": pc.FailRemoveLimit = true; break;
            case "limit not found out": pc.FindLimitFault = new System.Management.ManagementException(); break;
            case "folder": pc.FailRemoveFolder = true; break;
            case "kept": pc.FailForget = true; break;
            case "folder and kept": (pc.FailRemoveFolder, pc.FailForget) = (true, true); break;
            case "rule": blocks.RemoveRefused = true; break;
            default: break;
        }
        ElevatedResult r = await RunAsync(remove);
        Assert.Equal(left, Left(pc, blocks));
        Assert.Equal((left.Length == 0, left.Length == 0 ? null : ElevatedRunner.CouldNotFinish), (r.Done, r.Reason));
        Assert.True(remove.AppCanGo);   // none of these keeps the app
    }

    /// <summary>
    /// A service that is still there keeps everything else: its folder's place could be taken by any account, whose program the service would then run,
    /// and Windows Installer most likely keeps the app.
    /// </summary>
    [Theory]
    [InlineData("stop")]
    [InlineData("delete")]
    public async Task AServiceThatStaysKeepsAllTheRest(string refused)
    {
        (FakePc pc, FakeHomeNetworkBlocks blocks, SnowflakeRemove remove) = await WithEverythingAsync();
        pc.ServiceRecord = RegistryServiceRecords.RecordValue;
        string? start = pc.StartType;
        pc.FailCommand = refused;
        ElevatedResult r = await RunAsync(remove);
        Assert.Equal(start, pc.StartType);   // the app may stay, with sharing as it was
        Assert.Equal((false, ElevatedRunner.CouldNotFinish), (r.Done, r.Reason));
        Assert.Equal(Everything, Left(pc, blocks));
        Assert.Equal(refused == "delete", pc.Log.Contains("sc delete"));   // one that would not stop is not marked for deletion: it could not be started again if the app stays
        Assert.False(remove.AppCanGo);

        pc.FailCommand = null;
        Assert.True((await RunAsync(remove)).Done);   // and the next removal takes it all
        Assert.Empty(Left(pc, blocks));
        Assert.True(remove.AppCanGo);
    }

    [Theory]
    [InlineData(true, true, "delayed-auto")]
    [InlineData(true, false, "delayed-auto")]
    [InlineData(false, false, "disabled")]   // no record on the service: Windows Installer leaves it and takes the app, so nothing could stop it once Windows starts it
    public async Task AServiceThatStaysStartsWithWindowsOnlyWhereTheAppMayStayToo(bool record, bool saidToHaveFailed, string after)
    {
        (FakePc pc, _, SnowflakeRemove remove) = await WithEverythingAsync();
        Assert.Equal("delayed-auto", pc.StartType);
        pc.ServiceRecord = record ? RegistryServiceRecords.RecordValue : null;
        pc.FailCommand = "stop";
        pc.FailsAfterSwitchingOff = saidToHaveFailed;
        Assert.False((await RunAsync(remove)).Done);
        Assert.Equal((after, !record), (pc.StartType, remove.AppCanGo));
    }

    /// <summary>Everyone may start it, so nobody can once it is being stopped.</summary>
    [Fact]
    public async Task TheServiceIsSwitchedOffBeforeItIsStopped()
    {
        (FakePc pc, _, SnowflakeRemove remove) = await WithEverythingAsync();
        Assert.True((await RunAsync(remove)).Done);
        Assert.Equal("disabled", pc.StartType);
        Assert.InRange(pc.Log.IndexOf("sc config"), 0, pc.Log.IndexOf("sc stop"));
    }

    [Fact]
    public async Task AServiceStartedBetweenItsStopAndItsDeletionIsStoppedAgain()
    {
        (FakePc pc, FakeHomeNetworkBlocks blocks, SnowflakeRemove remove) = await WithEverythingAsync();
        (pc.StartedBeforeItsDeletion, pc.FailCommand) = (true, "config");   // Windows would not switch it off
        Assert.True((await RunAsync(remove)).Done);
        Assert.Empty(Left(pc, blocks));
        Assert.Equal(2, pc.Log.Count(l => l == "sc stop"));
        Assert.True(pc.Log.LastIndexOf("sc stop") < pc.Log.IndexOf("folder remove"));
    }

    [Fact]
    public async Task WhetherTheAppCanGoIsNotSaidBeforeTheServiceIsLookedAt()
    {
        (_, _, SnowflakeRemove remove) = await WithEverythingAsync();
        Assert.False(remove.AppCanGo);

        SnowflakeRemove nothing = Remove(new FakePc());
        _ = await RunAsync(nothing);
        Assert.True(nothing.AppCanGo);

        FakePc pc = await WithProxyAsync();
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(ChappaaisMarker);
        SnowflakeRemove another = Remove(pc);
        Assert.False((await RunAsync(another)).Done);
        Assert.True(another.AppCanGo);   // another app's sharing stays, and does not keep Puddle Jumper
    }

    /// <summary>Windows Installer stops the service only where our record is on it, and then keeps the app when it cannot. A run that leaves such a service, for whatever reason, says so.</summary>
    [Theory]
    [InlineData("others can change the folder")]
    [InlineData("the marker is held")]
    [InlineData("the service would not stop")]
    [InlineData("Windows does not answer")]
    public async Task OurServiceLeftThereMayKeepTheApp(string why)
    {
        foreach (string? record in new[] { RegistryServiceRecords.RecordValue, null })
        {
            (FakePc pc, _, SnowflakeRemove remove) = await WithEverythingAsync();
            pc.ServiceRecord = record;
            switch (why)
            {
                case "others can change the folder": pc.FolderUnsafe = "the folder can be changed by Users"; break;
                case "the marker is held": pc.HeldFile = "marker"; break;
                case "the service would not stop": pc.FailCommand = "stop"; break;
                default: pc.QueryRefused = 5; break;
            }
            Assert.False((await RunAsync(remove)).Done);
            Assert.NotNull(pc.ServiceState);
            Assert.Equal(record is null && why != "Windows does not answer", remove.AppCanGo);
        }
    }

    [Fact]
    public async Task AMarkerHeldForAMomentIsWaitedFor()
    {
        FakePc pc = await WithProxyAsync();
        pc.HeldFile = "marker";
        int waits = 0;
        SnowflakeRemove remove = new(pc, pc, pc, Root, Service, (_, _) =>
        {
            if (++waits == 2) { pc.HeldFile = null; }
            return Task.CompletedTask;
        }, pc, records: pc);
        Assert.True((await RunAsync(remove)).Done);
        Assert.Null(pc.FolderRoot);
    }

    /// <summary>The proxy's folder was deleted by hand, and another account made an empty one there: it is left, and the rest goes.</summary>
    [Theory]
    [InlineData(RegistryServiceRecords.RecordValue, true)]
    [InlineData(null, false)]   // nothing proves the service ours, so it is left whole
    public async Task AnEmptyFolderOfAnotherAccountHoldsNothingUp(string? record, bool goes)
    {
        (FakePc pc, FakeHomeNetworkBlocks blocks, SnowflakeRemove remove) = await WithEverythingAsync();
        pc.Folder!.Clear();
        pc.SavedBeside = null;   // it would be in a folder of that account's too
        (pc.LeftEmpty, pc.FolderUnsafe, pc.ServiceRecord) = (true, "the folder can be changed by Users", record);
        ElevatedResult r = await RunAsync(remove);
        Assert.Equal(goes, r.Done);
        Assert.Equal(goes ? ["folder"] : Everything.Where(e => e != "kept"), Left(pc, blocks));
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    // ---- only what Puddle Jumper is proved to have set up is removed

    /// <summary>What Chappa'ai's script and Puddle Jumper both wrote before the marker named the app.</summary>
    private const string OldMarker = "service=SgcSnowflake\r\nkind=snowflake\r\nset up=2026-12-02 00:00 UTC by Chappa'ai\r\nhost-sha256-at-setup=943a34adf5611c6332107ca8bd662952def5a9cb3cc6381c3c0e88785aa3f3f2\r\n";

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
    public async Task ItsSpeedLimitGoesWithIt()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Empty(pc.Limits);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task AMarkerAnotherProgramHoldsAsksForAnotherTryAndNothingIsRemoved()
    {
        FakePc pc = await WithProxyAsync();
        pc.HeldFile = "marker";
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, ElevatedWhy.FileInUse), (r.Done, r.Why));
        Assert.Equal(Root, pc.FolderRoot);
        Assert.NotNull(pc.ServiceState);
    }

    /// <summary>Chappa'ai's marker as its setup writes it: the same service, folder and kind as ours, and its own app line.</summary>
    private const string ChappaaisMarker = "service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\nset up=2026-12-04 00:00 UTC by Chappa'ai\r\n";

    private static void AssertNothingTouched(FakePc pc, ElevatedResult r, string state, Dictionary<string, byte[]> before)
    {
        AssertLeftWhole(pc, r);
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.NotThisProxy), r.Reason);
        Assert.Equal(state, pc.ServiceState);
        Assert.Equal(Root, pc.FolderRoot);
        Assert.Equal(before, pc.Folder);
    }

    [Fact]
    public async Task ChappaaisSharingIsLeftWhole()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(ChappaaisMarker);
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        AssertNothingTouched(pc, await RunAsync(pc), "RUNNING", before);
    }

    [Fact]
    public async Task ChappaaisSharingKeepsItsSpeedLimitAndRecord()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);   // the same names an earlier Puddle Jumper setup would use
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(ChappaaisMarker);
        EventSourceKind source = pc.Source;
        AssertLeftWhole(pc, await RunAsync(pc));
        _ = Assert.Single(pc.Limits);
        Assert.Equal(source, pc.Source);
    }

    [Theory]
    [InlineData(OldMarker, "RUNNING")]   // no app line: it may be Chappa'ai's
    [InlineData(OldMarker, "PAUSED")]
    [InlineData(OldMarker, "STOPPED")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=Chappaai\r\n", "RUNNING")]   // two names prove nothing
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=PuddleJumper\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=SomethingElse\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=puddlejumper\r\n", "RUNNING")]   // look-alikes of the one line that proves it
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\nAPP=PuddleJumper\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp= PuddleJumper\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\n app=PuddleJumper\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper \r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumperX\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper by Chappa'ai\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumpеr\r\n", "RUNNING")]   // a Cyrillic letter, read as ASCII
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\tx\r\n", "RUNNING")]
    [InlineData("service=sgcsnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\n", "RUNNING")]   // the app line with another service or kind
    [InlineData("service=SgcSnowflake\r\nkind=Snowflake\r\napp=PuddleJumper\r\n", "RUNNING")]
    [InlineData("service=SgcSnowflake\r\napp=PuddleJumper\r\n", "RUNNING")]
    [InlineData("app=PuddleJumper\r\n", "RUNNING")]
    [InlineData("\uFEFFservice=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\n", "RUNNING")]   // a byte order mark spoils the line it starts
    [InlineData("", "RUNNING")]
    public async Task AMarkerNotProvedOursIsLeft(string marker, string state)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.UTF8.GetBytes(marker);
        pc.ServiceState = state;
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        AssertNothingTouched(pc, await RunAsync(pc), state, before);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMarkerThatCannotBeTrustedIsLeft(bool alone)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.MarkerUnreadable = true;   // too big, or others can write it: what it says is never read
        if (alone) { pc.Folder = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [SnowflakeLayout.MarkerName] = pc.Folder![SnowflakeLayout.MarkerName] }; }
        Dictionary<string, byte[]> before = new(pc.Folder!, StringComparer.Ordinal);
        AssertNothingTouched(pc, await RunAsync(pc), "RUNNING", before);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUnmarkedFolderWithFilesIsLeft(bool service)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        _ = pc.Folder!.Remove(SnowflakeLayout.MarkerName);   // only setup's files: Chappa'ai's setup leaves the same
        if (!service) { pc.ServiceState = null; }
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        AssertLeftWhole(pc, await RunAsync(pc));
        Assert.Equal(before, pc.Folder);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEmptyFolderThatNothingProvesIsOursIsLeft(bool service)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.Folder!.Clear();   // a setup cut short before its marker
        if (!service) { pc.ServiceState = null; }
        AssertLeftWhole(pc, await RunAsync(pc));
        Assert.Equal(Root, pc.FolderRoot);
    }

    [Fact]
    public async Task AServiceWithNoFolderThatNothingProvesIsOursIsLeft()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.FolderRoot = null;
        pc.Folder = null;
        AssertLeftWhole(pc, await RunAsync(pc));
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task AServiceWithNoFolderRunningAnotherProgramIsLeft()
    {
        FakePc pc = await WithProxyAsync();
        pc.FolderRoot = null;
        pc.Folder = null;
        pc.ServiceRecord = RegistryServiceRecords.RecordValue;   // so only the program tells it is not ours
        pc.ImagePath = "\"C:\\Windows\\System32\\other.exe\"";
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain("sc delete", pc.Log);
    }

    [Fact]
    public async Task LeftoversWithNoFolderOrServiceAreCleared()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.FolderRoot = null;
        pc.Folder = null;
        pc.ServiceState = null;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Empty(pc.Limits);
    }

    [Fact]
    public async Task EveryCheckHoldsForAProxyPuddleJumperSetUp()
    {
        FakePc otherProgram = await WithProxyAsync();
        otherProgram.ImagePath = "\"C:\\Windows\\System32\\other.exe\"";
        FakePc openFolder = await WithProxyAsync();
        openFolder.FolderUnsafe = "the folder can be changed by Users";
        FakePc otherMarker = await WithProxyAsync();
        otherMarker.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SomethingElse\r\nkind=snowflake\r\napp=PuddleJumper\r\n");
        foreach ((FakePc pc, ElevatedWhy why) in new[] { (otherProgram, ElevatedWhy.NotThisProxy), (openFolder, ElevatedWhy.FolderNotSafe), (otherMarker, ElevatedWhy.NotThisProxy) })
        {
            ElevatedResult r = await RunAsync(pc);
            Assert.Equal(why, r.Why);
            Assert.Equal("RUNNING", pc.ServiceState);
            Assert.NotNull(pc.FolderRoot);
            Assert.DoesNotContain("sc delete", pc.Log);
        }
    }
}
