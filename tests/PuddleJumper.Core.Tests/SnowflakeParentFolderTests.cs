// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>The folder above the proxy's (ProgramData\SGC Labs): a setup that makes it and fails, or a removal, leaves the PC as it was found, and never touches one that holds anything else.</summary>
public sealed class SnowflakeParentFolderTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";

    private static Dictionary<string, JsonElement> SetupArgs() => new()
    {
        ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
        ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false),
    };

    private static Task<ElevatedResult> SetUp(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeSetup(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc),
            new ElevatedRequest(SnowflakeSetup.OperationName, SetupArgs(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static Task<ElevatedResult> Remove(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeRemove(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask),
            new ElevatedRequest(SnowflakeRemove.OperationName, FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    [Fact]
    public async Task UninstallOnlyForOurFolderEmptyOtherDoesNotStopSetup()
    {
        FakePc ours = new() { FolderRoot = Root };
        Assert.Equal(ElevatedWhy.FolderInTheWay, (await SetUp(ours)).Why);
        FakePc theirs = new() { FolderRoot = Root, FolderUnsafe = "others can change it" };
        Assert.Equal(ElevatedWhy.FolderNotSafe, (await SetUp(theirs)).Why);
        FakePc empty = new() { FolderRoot = Root, FolderUnsafe = "others can change it", LeftEmpty = true };
        Assert.True((await SetUp(empty)).Done);
    }

    private static string OurMarker() => SnowflakeLayout.Marker(Service, new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), FakePc.ExeSha);

    private static FakePc LeftWith(Dictionary<string, byte[]> files) => new() { FolderRoot = Root, Folder = files };

    public static TheoryData<string> NotProvenOurs => new()
    {
        "service=SgcSnowflake\r\nkind=snowflake\r\n",                                     // an older marker, from either app: its owner cannot be told
        "service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\n",                     // another app's
        "service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=Chappaai\r\n",   // two app lines prove nothing
        "service=OtherProxy\r\nkind=snowflake\r\napp=PuddleJumper\r\n",                   // another service's
    };

    [Fact]
    public async Task ASetupClearsAnEmptyFolderOfItsOwnAndGoesAhead()
    {
        FakePc pc = LeftWith([]);   // admin-only and empty: what a removal cut short after taking the marker leaves
        (ElevatedResult r, List<string> said) = await SetUpSaying(pc);
        Assert.True(r.Done);
        Assert.Equal(1, pc.Log.Count(l => l == "folder remove"));
        Assert.True(pc.Log.IndexOf("folder remove") < pc.Log.IndexOf("folder create"));
        Assert.Contains(SnowflakeSetup.ClearStep, said);
        Assert.True(SnowflakeLayout.MarkerProvesPuddleJumper(pc.ReadMarker(Root), Service));   // the new folder, with the new marker
    }

    [Fact]
    public async Task ASetupClearsAFolderItsMarkerProvesOursAndGoesAhead()
    {
        FakePc pc = LeftWith(new(StringComparer.Ordinal)
        {
            [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(OurMarker()),
            [SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("old"),
            ["snowflake.log"] = [1, 2, 3],
        });
        ElevatedResult r = await SetUp(pc);
        Assert.True(r.Done);
        Assert.Contains("folder remove", pc.Log);
        Assert.False(pc.Folder!.ContainsKey("snowflake.log"));   // nothing of the old folder is kept
        Assert.Equal(Root, pc.FolderRoot);
    }

    [Fact]
    public async Task AFolderWithFilesAndNoMarkerIsNeverDeleted()
    {
        FakePc pc = LeftWith(new(StringComparer.Ordinal) { ["notes.txt"] = [1] });
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.FolderInTheWay, r.Why);
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.FolderInTheWay), r.Reason);
        Assert.DoesNotContain("install", r.Reason, StringComparison.OrdinalIgnoreCase);   // uninstalling would leave this folder: the message does not send the person there
        Assert.DoesNotContain("folder remove", pc.Log);
        Assert.DoesNotContain("sc create", pc.Log);
        Assert.True(pc.Folder!.ContainsKey("notes.txt"));
    }

    [Theory]
    [MemberData(nameof(NotProvenOurs))]
    public async Task AFolderWhoseMarkerDoesNotProveItOursIsNeverDeleted(string marker)
    {
        FakePc pc = LeftWith(new(StringComparer.Ordinal) { [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(marker) });
        ElevatedResult r = await SetUp(pc);
        Assert.Equal(ElevatedWhy.FolderInTheWay, r.Why);
        Assert.DoesNotContain("folder remove", pc.Log);
        Assert.NotNull(pc.Folder);
    }

    [Fact]
    public async Task AMarkerThatCannotBeTrustedIsNotProof()
    {
        // over 4 KB, or one others can write: it reads as none, and the folder holding it is not empty
        FakePc pc = LeftWith(new(StringComparer.Ordinal) { [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(OurMarker()) });
        pc.MarkerUnreadable = true;
        ElevatedResult r = await SetUp(pc);
        Assert.Equal(ElevatedWhy.FolderInTheWay, r.Why);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Fact]
    public async Task AFolderOfOursThatOthersCanChangeIsNeverCleared()
    {
        FakePc pc = LeftWith(new(StringComparer.Ordinal) { [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(OurMarker()) });
        pc.FolderUnsafe = "others can change it";
        ElevatedResult r = await SetUp(pc);
        Assert.Equal(ElevatedWhy.FolderNotSafe, r.Why);   // the person is told to fix the folder, not to delete it
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Fact]
    public async Task ASetupThatFailsAfterClearingLeavesNoFolderAndTheNextGoesAhead()
    {
        FakePc pc = LeftWith(new(StringComparer.Ordinal) { [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(OurMarker()) });
        pc.Answer = "its status page does not answer";   // the last step fails
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBackButRepairs, r.Reason);
        Assert.Null(pc.FolderRoot);
        Assert.Null(pc.ServiceState);
        pc.Answer = string.Empty;
        Assert.True((await SetUp(pc)).Done);   // "Try again" works: nothing is left in the way
    }

    /// <summary>
    /// What was left from before and is taken away does not come back, so a set-up that then fails does not say that everything was
    /// undone.
    /// </summary>
    [Theory]
    [InlineData("nothing")]
    [InlineData("a speed limit")]
    [InlineData("a firewall rule")]
    [InlineData("an empty folder")]
    public async Task ASetupThatFailsSaysWhetherSomethingLeftFromBeforeIsGone(string left)
    {
        FakePc pc = new() { Answer = "its status page does not answer" };
        FakeHomeNetworkBlocks blocks = new();
        string exe = Path.Combine(Root, SnowflakeLayout.ExeName);
        switch (left)
        {
            case "a speed limit": pc.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(exe, 5_000_000); break;
            case "a firewall rule": blocks.Rules[SnowflakeProxy.HomeNetworkBlockName(Service)] = exe; break;
            case "an empty folder": (pc.FolderRoot, pc.LeftEmpty) = (Root, true); break;
        }
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service,
            delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc, limits: pc, blocks: blocks);
        ElevatedRequest request = new(SnowflakeSetup.OperationName, SetupArgs(), Guid.NewGuid().ToString("D"));
        ElevatedResult r = await ElevatedRunner.RunAsync(setup, request, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(left == "nothing" ? (ElevatedRunner.PutBack, true) : (ElevatedRunner.PutBackButRepairs, false), (r.Reason, r.Undone));
        Assert.Empty(pc.Limits);
        Assert.Empty(blocks.Rules);
    }

    [Fact]
    public async Task AClearingThatFailsChangesNothingElse()
    {
        FakePc pc = LeftWith(new(StringComparer.Ordinal) { [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(OurMarker()) });
        pc.FailRemoveFolder = true;   // a file in it held open
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.DoesNotContain("sc create", pc.Log);
        Assert.Equal(Root, pc.FolderRoot);   // the marker goes last, so a try cut short is still proven ours next time
        pc.FailRemoveFolder = false;
        Assert.True((await SetUp(pc)).Done);
    }

    [Fact]
    public async Task ASetupWithNothingLeftDeletesNothing()
    {
        FakePc pc = new();
        (ElevatedResult r, List<string> said) = await SetUpSaying(pc);
        Assert.True(r.Done);
        Assert.DoesNotContain("folder remove", pc.Log);
        Assert.Contains(SnowflakeSetup.ClearStep, said);   // shown on every set-up, as "if needed" says
    }

    private static async Task<(ElevatedResult, List<string>)> SetUpSaying(FakePc pc)
    {
        List<string> said = [];
        ElevatedResult r = await ElevatedRunner.RunAsync(new SnowflakeSetup(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc),
            new ElevatedRequest(SnowflakeSetup.OperationName, SetupArgs(), Guid.NewGuid().ToString("D")), p => { said.Add(p.Say); return Task.CompletedTask; }, CancellationToken.None);
        return (r, said);
    }

    [Fact]
    public async Task AnUnsafeFolderAboveIsNamedOnlyIfDeletingItHelps()
    {
        FakePc withOurs = new() { FolderRoot = Root, FolderUnsafe = "others can change it", Parent = "others can change it" };
        Assert.Equal(ElevatedWhy.SharedFolderBlocks, (await SetUp(withOurs)).Why);
        FakePc parentOnly = new() { Parent = "others can change it" };
        Assert.Equal(ElevatedWhy.SharedFolderBlocks, (await SetUp(parentOnly)).Why);
        FakePc furtherUp = new() { Parent = "others can change it", ProblemIsFurtherUp = true };
        Assert.Equal(ElevatedWhy.FolderNotSafe, (await SetUp(furtherUp)).Why);   // deleting the SGC Labs folder would mend nothing
        FakePc notThere = new() { Parent = "cannot be made", ParentFolderExists = false };
        Assert.Equal(ElevatedWhy.FolderNotSafe, (await SetUp(notThere)).Why);   // nothing to delete
    }

    [Fact]
    public async Task ASetupThatMakesTheFolderAboveItKeepsIt()
    {
        FakePc pc = new() { ParentFolderExists = false };
        ElevatedResult r = await SetUp(pc);
        Assert.True(r.Done);
        Assert.True(pc.ParentFolderExists);
        Assert.DoesNotContain("parent remove", pc.Log);
    }

    [Fact]
    public async Task AFailedSetupRemovesTheParentItMade()
    {
        FakePc pc = new() { ParentFolderExists = false, Answer = "its status page does not answer" };   // the proxy never answers: the last step fails
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Null(pc.FolderRoot);
        Assert.Null(pc.ServiceState);
        Assert.False(pc.ParentFolderExists);   // nothing of this setup is left, not even the empty folder it made
    }

    [Fact]
    public async Task FailingToMakeTheFolderLeavesNoParent()
    {
        FakePc pc = new() { ParentFolderExists = false, ThrowOnCreateFolder = true };
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.Null(pc.FolderRoot);
        Assert.False(pc.ParentFolderExists);
    }

    [Fact]
    public async Task AFailedSetupKeepsAParentThatWasThere()
    {
        FakePc pc = new() { ParentFolderExists = true, Answer = "its status page does not answer" };
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.True(pc.ParentFolderExists);
        Assert.DoesNotContain("parent remove", pc.Log);   // not even asked: it was not this setup's
    }

    [Fact]
    public async Task AParentHoldingOtherThingsSurvivesAFailure()
    {
        FakePc pc = new() { ParentFolderExists = false, ParentHoldsOtherThings = true, Answer = "its status page does not answer" };
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.True(pc.ParentFolderExists);   // someone put something in it meanwhile: the helper asked, and was told no
        Assert.Contains("parent remove", pc.Log);
    }

    [Fact]
    public async Task ARemovalTakesTheEmptyFolderAboveTheProxysAway()
    {
        FakePc pc = new();
        Assert.True((await SetUp(pc)).Done);
        Assert.True(pc.ParentFolderExists);
        ElevatedResult r = await Remove(pc);
        Assert.True(r.Done);
        Assert.Null(pc.FolderRoot);
        Assert.False(pc.ParentFolderExists);
    }

    [Fact]
    public async Task ARemovalKeepsAParentHoldingOtherThings()
    {
        FakePc pc = new();
        Assert.True((await SetUp(pc)).Done);
        pc.ParentHoldsOtherThings = true;
        Assert.True((await Remove(pc)).Done);
        Assert.Null(pc.FolderRoot);
        Assert.True(pc.ParentFolderExists);
    }

    [Fact]
    public async Task ARemovalClearsAnEmptyLeftoverParent()
    {
        FakePc pc = new() { ParentFolderExists = true };   // no service, no source, no proxy folder: just the folder a failed setup left
        ElevatedResult r = await Remove(pc);
        Assert.True(r.Done);
        Assert.False(pc.ParentFolderExists);
    }

    [Fact]
    public async Task AFailedRemovalKeepsTheParentUntilRerun()
    {
        FakePc pc = new();
        Assert.True((await SetUp(pc)).Done);
        pc.FailRemoveFolder = true;
        ElevatedResult r = await Remove(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.True(pc.ParentFolderExists);
        pc.FailRemoveFolder = false;
        Assert.True((await Remove(pc)).Done);   // run again: it finishes, as it says
        Assert.False(pc.ParentFolderExists);
    }
}
