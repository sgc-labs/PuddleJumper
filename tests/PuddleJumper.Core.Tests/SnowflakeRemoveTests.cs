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

    private static SnowflakeRemove Remove(FakePc pc) => new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask);

    private static Task<ElevatedResult> RunAsync(FakePc pc, Dictionary<string, JsonElement>? args = null) =>
        ElevatedRunner.RunAsync(Remove(pc), new ElevatedRequest(SnowflakeRemove.OperationName, args ?? ThePerson(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>The account the app runs as, which the helper has already checked is its own.</summary>
    private static Dictionary<string, JsonElement> ThePerson(string sid = FakePc.UserSid) => FakePc.OwnRemoval(sid);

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

    // ---- the buttons' removal takes away only the sharing of the account it is asked for

    private const string SomeoneElse = "S-1-5-21-1000000000-2000000000-3000000000-1002";

    private static void AssertNothingTaken(FakePc pc, ElevatedResult r)
    {
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.NotNull(pc.FolderRoot);
        Assert.Equal(EventSourceKind.Own, pc.Source);
        Assert.DoesNotContain(pc.Log, l => l is "sc stop" or "sc delete" or "source remove" or "folder remove");
    }

    [Fact]
    public async Task ARemovalThatDoesNotSayWhoseItIsIsNotUnderstood()
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, []);
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(pc.Log);
    }

    [Fact]
    public async Task SharingAnotherAccountSetUpIsLeftWhole()
    {
        FakePc pc = await WithProxyAsync();   // set up for FakePc.UserSid
        AssertNothingTaken(pc, await RunAsync(pc, ThePerson(SomeoneElse)));
    }

    [Fact]
    public async Task SharingWhoseRulesCannotBeReadIsLeftWhole()
    {
        FakePc pc = await WithProxyAsync();
        pc.FailCommand = "sdshow";
        AssertNothingTaken(pc, await RunAsync(pc, ThePerson()));
    }

    [Fact]
    public async Task SharingNoAccountWasLetStartIsAnyonesToClearAway()
    {
        // a setup cut short before "Letting you start and pause it" leaves a service no account may start: no one's sharing, so the button clears it
        FakePc pc = await WithProxyAsync();
        pc.Sddl = FakePc.Original;
        ElevatedResult r = await RunAsync(pc, ThePerson(SomeoneElse));
        Assert.True(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task TheInstallersRemovalTakesSharingWhoeverSetItUp()
    {
        // removing the app takes away the sharing it set up, on purpose without asking whose: the installer names no account
        FakePc pc = await WithProxyAsync();
        pc.Sddl = ServiceSddl.WithUser(FakePc.Original, SomeoneElse, grant: true, ServiceSddl.StartStopPauseRights);
        ElevatedResult r = await RunInstallersAsync(pc);
        Assert.True(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.DoesNotContain("sc sdshow", pc.Log);
    }

    /// <summary>What the main window's Remove sharing sends, from <paramref name="sid"/>: the removal for every account.</summary>
    private static Dictionary<string, JsonElement> ForEveryone(string sid = SomeoneElse) => new()
    {
        [SnowflakeRemove.ModeKey] = JsonSerializer.SerializeToElement(nameof(SnowflakeRemoveMode.AdministratorRemovingForEveryone)),
        ["userSid"] = JsonSerializer.SerializeToElement(sid),
    };

    [Fact]
    public async Task TheRemovalForEveryoneTakesSharingAnotherAccountSetUp()
    {
        // an administrator in another account, after a question that says it goes for every account: it does not ask whose sharing it is
        FakePc pc = await WithProxyAsync();   // set up for FakePc.UserSid
        ElevatedResult r = await RunAsync(pc, ForEveryone());
        Assert.True(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.DoesNotContain("sc sdshow", pc.Log);
    }

    [Fact]
    public async Task TheRemovalForEveryoneKeepsEveryCheckThatIsNotWhoseItIs()
    {
        FakePc otherProgram = await WithProxyAsync();
        otherProgram.ImagePath = "\"C:\\Windows\\System32\\other.exe\"";
        FakePc openFolder = await WithProxyAsync();
        openFolder.FolderUnsafe = "the folder can be changed by Users";
        FakePc noMarker = await WithProxyAsync();
        _ = noMarker.Folder!.Remove(SnowflakeLayout.MarkerName);
        FakePc otherMarker = await WithProxyAsync();
        otherMarker.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SomethingElse\r\nkind=snowflake\r\napp=PuddleJumper\r\n");
        FakePc otherLimit = await WithProxyAsync();
        otherLimit.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(@"C:\Other\other.exe", 1_000_000);
        foreach ((FakePc pc, ElevatedWhy why) in new[] { (otherProgram, ElevatedWhy.NotThisProxy), (openFolder, ElevatedWhy.FolderNotSafe), (noMarker, ElevatedWhy.NotThisProxy), (otherMarker, ElevatedWhy.NotThisProxy), (otherLimit, ElevatedWhy.NotThisProxy) })
        {
            // with the PC's speed limits, as the helper makes it, so that the limit's program is checked too
            SnowflakeRemove remove = new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc);
            ElevatedResult r = await ElevatedRunner.RunAsync(remove, new ElevatedRequest(SnowflakeRemove.OperationName, ForEveryone(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
            Assert.Equal((false, why), (r.Done, r.Why));
            Assert.Equal("RUNNING", pc.ServiceState);
            Assert.NotNull(pc.FolderRoot);
            Assert.DoesNotContain("sc delete", pc.Log);
        }
    }

    [Fact]
    public async Task TheRemovalForEveryoneStillNeedsAnAccount()
    {
        FakePc pc = await WithProxyAsync();
        Dictionary<string, JsonElement> args = ForEveryone();
        _ = args.Remove("userSid");
        Assert.Equal(ElevatedRunner.NotUnderstood, (await RunAsync(pc, args)).Reason);
        Assert.Equal(ElevatedRunner.NotUnderstood, (await RunAsync(pc, ForEveryone("not an account"))).Reason);
        Assert.Empty(pc.Log);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Everyone")]
    [InlineData("InstallerRemovingTheApp")]
    public async Task ARemovalThatNamesNoModeTheAppMayAskForIsNotUnderstood(string? mode)
    {
        FakePc pc = await WithProxyAsync();
        Dictionary<string, JsonElement> args = ThePerson();
        if (mode is null) { _ = args.Remove(SnowflakeRemove.ModeKey); } else { args[SnowflakeRemove.ModeKey] = JsonSerializer.SerializeToElement(mode); }
        Assert.Equal(ElevatedRunner.NotUnderstood, (await RunAsync(pc, args)).Reason);
        Assert.Empty(pc.Log);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public void OnlyTheButtonsCheckSaysTheSharingIsYours()
    {
        FakePc pc = new();
        Assert.Equal("Checking that this is yours to remove", Remove(pc).Plan(ThePerson())[0].Say);
        SnowflakeRemove installers = new(pc, pc, pc, Root, Service, byTheInstaller: true);
        Assert.DoesNotContain(installers.Plan(new Dictionary<string, JsonElement>()), s => s.Say.Contains("your", StringComparison.OrdinalIgnoreCase) && !s.Say.Contains("your computer", StringComparison.Ordinal));
        Assert.NotEqual(SupportStep.Unnamed, SupportVocabulary.StepOf(installers.Plan(new Dictionary<string, JsonElement>())[0].Say));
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

    // ---- only what Puddle Jumper is proved to have set up is removed; the installer, which asks nobody, also leaves a service with no folder

    /// <summary>What Chappa'ai's script and Puddle Jumper both wrote before the marker named the app.</summary>
    private const string OldMarker = "service=SgcSnowflake\r\nkind=snowflake\r\nset up=2026-12-02 00:00 UTC by Chappa'ai\r\nhost-sha256-at-setup=943a34adf5611c6332107ca8bd662952def5a9cb3cc6381c3c0e88785aa3f3f2\r\n";

    private static Task<ElevatedResult> RunInstallersAsync(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeRemove(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, byTheInstaller: true), new ElevatedRequest(SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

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
    public async Task InstallerRemovesAProxyWeSetUpWhole()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        Assert.True((await RunInstallersAsync(pc)).Done);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Empty(pc.Limits);
        Assert.Null(pc.FolderRoot);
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
    public async Task OnlyChappaaisSharingIsLeftWholeByBothRemovals()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(ChappaaisMarker);
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        AssertNothingTouched(pc, await RunAsync(pc), "RUNNING", before);
        AssertNothingTouched(pc, await RunInstallersAsync(pc), "RUNNING", before);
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
    public async Task AMarkerNotProvedOursIsLeftByBothRemovals(string marker, string state)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.UTF8.GetBytes(marker);
        pc.ServiceState = state;
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        AssertNothingTouched(pc, await RunAsync(pc), state, before);
        AssertNothingTouched(pc, await RunInstallersAsync(pc), state, before);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMarkerThatCannotBeTrustedIsLeftByBothRemovals(bool alone)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.MarkerUnreadable = true;   // too big, or others can write it: what it says is never read
        if (alone) { pc.Folder = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [SnowflakeLayout.MarkerName] = pc.Folder![SnowflakeLayout.MarkerName] }; }
        Dictionary<string, byte[]> before = new(pc.Folder!, StringComparer.Ordinal);
        AssertNothingTouched(pc, await RunAsync(pc), "RUNNING", before);
        AssertNothingTouched(pc, await RunInstallersAsync(pc), "RUNNING", before);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUnmarkedFolderWithFilesIsLeftByBothRemovals(bool service)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        _ = pc.Folder!.Remove(SnowflakeLayout.MarkerName);   // only setup's files: Chappa'ai's setup leaves the same
        if (!service) { pc.ServiceState = null; }
        Dictionary<string, byte[]> before = new(pc.Folder, StringComparer.Ordinal);
        AssertLeftWhole(pc, await RunAsync(pc));
        AssertLeftWhole(pc, await RunInstallersAsync(pc));
        Assert.Equal(before, pc.Folder);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheButtonRemovesAnEmptyFolderTheInstallerLeavesIt(bool service)
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.Folder!.Clear();   // a setup cut short before its marker
        if (!service) { pc.ServiceState = null; }
        AssertLeftWhole(pc, await RunInstallersAsync(pc));
        Assert.Equal(Root, pc.FolderRoot);

        Assert.True((await RunAsync(pc)).Done);
        Assert.Null(pc.FolderRoot);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
    }

    [Fact]
    public async Task TheButtonRemovesAServiceWithNoFolderTheInstallerLeavesIt()
    {
        FakePc pc = await WithProxyAsync();
        WithLimit(pc);
        pc.FolderRoot = null;
        pc.Folder = null;
        AssertLeftWhole(pc, await RunInstallersAsync(pc));
        Assert.Equal("RUNNING", pc.ServiceState);

        Assert.True((await RunAsync(pc)).Done);   // it cannot share with no program, whoever set it up
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task AServiceWithNoFolderRunningAnotherProgramIsLeft()
    {
        FakePc pc = await WithProxyAsync();
        pc.FolderRoot = null;
        pc.Folder = null;
        pc.ImagePath = "\"C:\\Windows\\System32\\other.exe\"";
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain("sc delete", pc.Log);
    }

    [Fact]
    public async Task InstallerClearsLeftoversWithNoFolderOrService()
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
}
