// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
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
            new ElevatedRequest(SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    [Fact]
    public async Task UninstallingIsAdvisedOnlyForAFolderOfOurOwnAndAnEmptyOneOfAnothersDoesNotStopASetup()
    {
        FakePc ours = new() { FolderRoot = Root };
        Assert.Equal(ElevatedWhy.FolderInTheWay, (await SetUp(ours)).Why);
        FakePc theirs = new() { FolderRoot = Root, FolderUnsafe = "others can change it" };
        Assert.Equal(ElevatedWhy.FolderNotSafe, (await SetUp(theirs)).Why);
        FakePc empty = new() { FolderRoot = Root, FolderUnsafe = "others can change it", LeftEmpty = true };
        Assert.True((await SetUp(empty)).Done);
    }

    [Fact]
    public async Task ALeftoverFolderAboveThatOthersCanChangeIsNamedAsTheOneToDelete()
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
    public async Task ASetupThatFailsAfterMakingTheFolderAboveItTakesBothAway()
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
    public async Task ASetupThatFailsWhileMakingItsFolderLeavesNoFolderAboveItEither()
    {
        FakePc pc = new() { ParentFolderExists = false, ThrowOnCreateFolder = true };
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.Null(pc.FolderRoot);
        Assert.False(pc.ParentFolderExists);
    }

    [Fact]
    public async Task AFolderAboveItThatWasThereBeforeIsLeftAloneWhenASetupFails()
    {
        FakePc pc = new() { ParentFolderExists = true, Answer = "its status page does not answer" };
        ElevatedResult r = await SetUp(pc);
        Assert.False(r.Done);
        Assert.True(pc.ParentFolderExists);
        Assert.DoesNotContain("parent remove", pc.Log);   // not even asked: it was not this setup's
    }

    [Fact]
    public async Task AFolderAboveItThatHoldsAnythingElseIsNeverTakenAway()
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
    public async Task ARemovalLeavesTheFolderAboveItWhenSomethingElseIsInIt()
    {
        FakePc pc = new();
        Assert.True((await SetUp(pc)).Done);
        pc.ParentHoldsOtherThings = true;
        Assert.True((await Remove(pc)).Done);
        Assert.Null(pc.FolderRoot);
        Assert.True(pc.ParentFolderExists);
    }

    [Fact]
    public async Task ARemovalThatFindsOnlyTheEmptyFolderAboveLeftByACutShortRunTakesItAway()
    {
        FakePc pc = new() { ParentFolderExists = true };   // no service, no source, no proxy folder: just the folder a failed setup left
        ElevatedResult r = await Remove(pc);
        Assert.True(r.Done);
        Assert.False(pc.ParentFolderExists);
    }

    [Fact]
    public async Task ARemovalThatCannotDeleteTheProxysFolderLeavesTheFolderAboveItToo()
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
