// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>Changing a running proxy's settings: the file is rewritten, the proxy must show it took it, and any failure puts the old file back.</summary>
public sealed class SnowflakeSettingsChangeTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";

    private static SnowflakeSettingsChange Change(FakePc pc) => new(pc, pc, pc, pc, pc, Root, pc, pc, Service, (_, _) => Task.CompletedTask, logs: pc, program: pc, pinnedSha256: FakePc.ExeSha);

    private static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    /// <summary>The request the app sends: these settings, for the account it runs as.</summary>
    private static Dictionary<string, JsonElement> Mine(params (string Key, object Value)[] values) => Args([("userSid", FakePc.UserSid), .. values]);

    private static Task<ElevatedResult> RunAsync(FakePc pc, params (string Key, object Value)[] values) =>
        ElevatedRunner.RunAsync(Change(pc), new ElevatedRequest(SnowflakeSettingsChange.OperationName, Mine(values), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static async Task<FakePc> WithProxyAsync()
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1);
        ElevatedResult r = await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName,
            Args(("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        pc.Log.Clear();
        return pc;
    }

    private static SnowflakeSettings Conf(FakePc pc)
    {
        Assert.True(SnowflakeConf.TryParse(Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), out SnowflakeSettings? s, out string why), why);
        return s!;
    }

    [Fact]
    public async Task ARunningProxyReloadsWithoutRestarting()
    {
        FakePc pc = await WithProxyAsync();
        int pid = pc.Pid;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25), ("capGB", 5));
        Assert.True(r.Done);
        Assert.Equal((25, 5), (Conf(pc).Capacity, Conf(pc).CapGB));
        Assert.Contains("sc control", pc.Log);
        Assert.Equal(SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]), pc.TookSha);
        Assert.Equal(5_000_000, pc.TookCapKB);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(pid, pc.Pid);
    }

    [Fact]
    public async Task ASettingThatIsAlreadyTheCurrentOneChangesNothing()
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, ("capacity", 10), ("pauseOnBattery", false));
        Assert.True(r.Done);
        Assert.DoesNotContain("conf write", pc.Log);
        Assert.DoesNotContain("sc control", pc.Log);
    }

    [Fact]
    public async Task OnlyTheSettingsGivenChangeAndThePortAndTheRestStay()
    {
        FakePc pc = await WithProxyAsync();
        SnowflakeSettings before = Conf(pc);
        _ = await RunAsync(pc, ("capDay", 9));
        Assert.Equal(before with { CapDay = 9 }, Conf(pc));
    }

    [Fact]
    public async Task ASpreadCapIsWrittenAndCanBeTakenOff()
    {
        FakePc pc = await WithProxyAsync();
        SnowflakeSettings before = Conf(pc);
        ElevatedResult r = await RunAsync(pc, ("capGB", 30), ("capSpread", true));
        Assert.True(r.Done);
        Assert.Equal(before with { CapGB = 30, CapSpread = true }, Conf(pc));
        Assert.Contains("CapSpread=1", System.Text.Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), StringComparison.Ordinal);
        Assert.Equal(SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]), pc.TookSha);
        Assert.True((await RunAsync(pc, ("capSpread", false))).Done);
        Assert.DoesNotContain("CapSpread", System.Text.Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), StringComparison.Ordinal);
        Assert.False(Conf(pc).CapSpread);
    }

    [Fact]
    public async Task TurningOffStopsTheProxyAndItsAutostart()
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, ("enabled", false));
        Assert.True(r.Done);
        Assert.False(Conf(pc).Enabled);
        Assert.Equal("STOPPED", pc.ServiceState);
        Assert.Equal("demand", pc.StartType);
        Assert.DoesNotContain("sc control", pc.Log);
    }

    [Fact]
    public async Task TurningOnStartsDelayedAutoAndWaitsForTheProxy()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("enabled", false))).Done);
        pc.Log.Clear();
        ElevatedResult r = await RunAsync(pc, ("enabled", true));
        Assert.True(r.Done);
        Assert.True(Conf(pc).Enabled);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal("delayed-auto", pc.StartType);
        Assert.Contains("wait up", pc.Log);
    }

    /// <summary>Windows may change the start type and still report a failure: the undo puts it back all the same.</summary>
    [Fact]
    public async Task AStartTypeChangedWithAFailureReportedIsPutBack()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("enabled", false))).Done);
        pc.FailsAfterStartingWithWindows = true;
        ElevatedResult r = await RunAsync(pc, ("enabled", true));
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal("demand", pc.StartType);
    }

    [Fact]
    public async Task AProxyThatWillNotStartIsPutBackOff()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("enabled", false))).Done);
        byte[] offConf = pc.Folder![SnowflakeLayout.ConfName];
        pc.Answer = "its status page does not answer";
        ElevatedResult r = await RunAsync(pc, ("enabled", true));
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal("STOPPED", pc.ServiceState);
        Assert.Equal("demand", pc.StartType);
        Assert.Equal(offConf, pc.Folder[SnowflakeLayout.ConfName]);
    }

    [Fact]
    public async Task AStartCutShortAfterWindowsStartedItIsStoppedAgain()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("enabled", false))).Done);
        byte[] offConf = pc.Folder![SnowflakeLayout.ConfName];
        pc.StartThrowsAfterStarting = new OperationCanceledException("stopped while sc.exe ran");
        ElevatedResult r = await RunAsync(pc, ("enabled", true));
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal("STOPPED", pc.ServiceState);   // off, as it was: not left sharing with the old settings
        Assert.Equal("demand", pc.StartType);
        Assert.Equal(offConf, pc.Folder[SnowflakeLayout.ConfName]);
    }

    [Fact]
    public async Task AStoppedProxyJustGetsTheNewFile()
    {
        FakePc pc = await WithProxyAsync();
        _ = await pc.RunAsync(SnowflakeServiceCommands.Stop(Service), CancellationToken.None);
        pc.Log.Clear();
        ElevatedResult r = await RunAsync(pc, ("capacity", 3));
        Assert.True(r.Done);
        Assert.Equal(3, Conf(pc).Capacity);
        Assert.DoesNotContain("sc control", pc.Log);
        Assert.DoesNotContain("sc start", pc.Log);
        Assert.Equal("STOPPED", pc.ServiceState);
    }

    /// <summary>
    /// Sharing that starts between the look at the service and the write has read the old settings, with their data limit. The save asks it to read them again and is done only when it has.
    /// </summary>
    [Theory]
    [InlineData(1, "RUNNING", false)]
    [InlineData(3, "RUNNING", false)]
    [InlineData(3, "PAUSED", false)]
    [InlineData(3, "RUNNING", true)]   // the save turns it on too, and it is on already, with the old settings
    public async Task AStartThatCameJustBeforeTheWriteTakesTheNewSettings(int queries, string end, bool turnsOn)
    {
        FakePc pc = await StoppedAsync();
        pc.ConfWriting = () => pc.StartedElsewhere(queries, end);
        ElevatedResult r = await (turnsOn ? RunAsync(pc, ("capGB", 5), ("enabled", true)) : RunAsync(pc, ("capGB", 5)));
        Assert.True(r.Done, r.Reason);
        Assert.Equal((5, 5_000_000L), (Conf(pc).CapGB, pc.TookCapKB));
        Assert.Equal(SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]), pc.TookSha);
        Assert.Equal(end, pc.ServiceState);
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public async Task ASaveFailsWhenTheServiceWentWhileItWasWritten()
    {
        FakePc pc = await StoppedAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.ConfWriting = () => pc.ServiceState = null;
        Assert.False((await RunAsync(pc, ("capGB", 5))).Done);
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
    }

    /// <summary>With no status page nobody sees what the program has: the save fails, and the old settings are back and asked for, which nothing speaks against.</summary>
    [Fact]
    public async Task WithNoStatusPageTheSaveFailsAndIsUndone()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.NoPage = true;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.Equal((false, true), (r.Done, r.Undone));
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(SnowflakeLayout.Sha256(old), pc.TookSha);
    }

    /// <summary>One that does not take them, or is not up in time to be asked, fails the save, and the old settings are back.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task ASaveIsNotDoneWhileAProgramThatJustStartedHasTheOldSettings(int queries, bool undone)
    {
        FakePc pc = await StoppedAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.IgnoreReload = true;
        pc.ConfWriting = () => { pc.ConfWriting = null; pc.StartedElsewhere(queries); };
        ElevatedResult r = await RunAsync(pc, ("capGB", 5));
        Assert.Equal((false, undone), (r.Done, r.Undone));   // still on its way at the end, it cannot be asked, and nobody says that all is as it was
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
    }

    /// <summary>The program read the new settings and was starting again when the save failed: it is waited for and asked to read the old ones, or it would keep a higher limit.</summary>
    [Fact]
    public async Task AnUndoneSaveIsTakenBackFromAProgramThatIsStarting()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.StartsAgainOnReload = 2;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.Equal((false, true), (r.Done, r.Undone));
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(SnowflakeLayout.Sha256(old), pc.TookSha);
        Assert.Equal(pc.Pid, pc.StatusAskedForPids[^1]);   // the page is the new program's, not the one that ended
    }

    /// <summary>Somebody stops sharing just as it is to be asked for its old settings: nothing has the new ones, so all is as it was.</summary>
    [Fact]
    public async Task AProgramThatEndsBeforeItIsAskedForItsOldSettingsLeavesNothingToPutBack()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.IgnoreReload = true;
        pc.Asking = () => pc.Asking = () => pc.ServiceState = "STOPPED";   // the second time
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.Equal((false, true), (r.Done, r.Undone));
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
    }

    /// <summary>A program that does not show the old settings again may still have the new ones, so nobody says that nothing was changed.</summary>
    [Fact]
    public async Task AnUndoTheProgramDoesNotTakeIsNotCalledDone()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.RestartOnReload = true;
        pc.ConfWriting = () => pc.ConfWriting = () => pc.IgnoreReload = true;   // from the second write on
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.Equal((false, false), (r.Done, r.Undone));
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
    }

    /// <summary>After such an undo the file says what the person wants and the program does not: a save with nothing new to write still gets it across.</summary>
    [Fact]
    public async Task ASaveWithNothingNewReachesAProgramThatHasOtherSettings()
    {
        FakePc pc = await WithProxyAsync();
        pc.RestartOnReload = true;
        pc.ConfWriting = () => pc.ConfWriting = () => pc.IgnoreReload = true;   // from the second write on
        Assert.False((await RunAsync(pc, ("capacity", 25))).Done);
        string file = SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]);
        Assert.NotEqual(file, pc.TookSha);
        (pc.RestartOnReload, pc.IgnoreReload) = (false, false);
        pc.Log.Clear();
        Assert.True((await RunAsync(pc, ("capGB", pc.Settings().CapGB))).Done);
        Assert.Equal(file, pc.TookSha);
        Assert.DoesNotContain("conf write", pc.Log);
        pc.Log.Clear();
        Assert.True((await RunAsync(pc, ("capGB", pc.Settings().CapGB))).Done);
        Assert.DoesNotContain("sc control", pc.Log);   // it has them: it is not asked
    }

    private static async Task<FakePc> StoppedAsync()
    {
        FakePc pc = await WithProxyAsync();
        _ = await pc.RunAsync(SnowflakeServiceCommands.Stop(Service), CancellationToken.None);
        pc.Log.Clear();
        return pc;
    }

    [Fact]
    public async Task AnIgnoredReloadPutsTheOldFileBack()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.IgnoreReload = true;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(2, pc.Log.Count(l => l == "sc control"));   // once for the new file, once for the old
    }

    [Fact]
    public async Task ARestartOnReloadFailsAndPutsTheOldFileBack()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.RestartOnReload = true;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.False(r.Done);
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
    }

    [Fact]
    public async Task AFileThatCannotBeWrittenChangesNothing()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.ConfWriteFails = true;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.False(r.Done);
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.DoesNotContain("sc control", pc.Log);
    }

    [Fact]
    public async Task AWriteThatFailsWithTheNewFileInPlaceIsPutBack()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.ConfWriteFailsAfter = true;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
    }

    [Fact]
    public async Task AServiceThatDoesNotSettleChangesNothing()
    {
        FakePc pc = await WithProxyAsync();
        pc.ServiceState = "START_PENDING";
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.False(r.Done);
        Assert.DoesNotContain("conf write", pc.Log);
    }

    [Theory]
    [InlineData("marker")]
    [InlineData("settings")]
    public async Task AFileAnotherProgramHoldsAsksForAnotherTryAndNothingIsChanged(string held)
    {
        FakePc pc = await WithProxyAsync();
        pc.HeldFile = held;
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.Equal((false, ElevatedWhy.FileInUse), (r.Done, r.Why));
        Assert.DoesNotContain("conf write", pc.Log);
    }

    [Fact]
    public async Task SettingsThatCannotBeReadAreSaidToBeSoAndNothingIsChanged()
    {
        FakePc pc = await WithProxyAsync();
        pc.Folder![SnowflakeLayout.ConfName] = "Capacity=10\r\nSomethingElse=1\r\n"u8.ToArray();
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.Equal((false, ElevatedWhy.SettingsNotUsable), (r.Done, r.Why));
        Assert.DoesNotContain("conf write", pc.Log);
    }

    [Fact]
    public async Task AFolderThatIsNotThisProxysOrIsUnsafeIsNeverChanged()
    {
        FakePc pc = await WithProxyAsync();
        pc.FolderUnsafe = "the folder can be changed by Users";
        Assert.False((await RunAsync(pc, ("capacity", 25))).Done);
        pc.FolderUnsafe = null;
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=Other\r\nkind=snowflake\r\n");
        Assert.False((await RunAsync(pc, ("capacity", 25))).Done);
        pc.Folder[SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(SnowflakeLayout.Marker(Service, DateTime.UtcNow, new string('a', 64)));
        pc.ImagePath = "\"C:\\Windows\\System32\\evil.exe\"";
        Assert.False((await RunAsync(pc, ("capacity", 25))).Done);
        Assert.DoesNotContain("conf write", pc.Log);
        Assert.DoesNotContain("sc control", pc.Log);
    }

    [Theory]
    [InlineData("app=Chappaai", null)]
    [InlineData("app=Chappaai", RegistryServiceRecords.RecordValue)]   // the marker is never outvoted
    [InlineData(SnowflakeLayout.SetUpByPuddleJumperLine, "Chappaai")]
    [InlineData("", "Chappaai")]
    [InlineData("", null)]   // nothing says whose it is
    public async Task SharingAnotherAppMayHaveMadeIsNeverChanged(string appLine, string? record)
    {
        FakePc pc = await WithProxyAsync();
        pc.NameApp(appLine, record);
        ElevatedResult r = await RunAsync(pc, ("capacity", 25));
        Assert.Equal((false, ElevatedWhy.NotThisProxy), (r.Done, r.Why));
        Assert.DoesNotContain("conf write", pc.Log);
        Assert.DoesNotContain("sc control", pc.Log);
    }

    [Theory]
    [InlineData(SnowflakeLayout.SetUpByPuddleJumperLine, null)]
    [InlineData(SnowflakeLayout.SetUpByPuddleJumperLine, RegistryServiceRecords.RecordValue)]
    [InlineData("", RegistryServiceRecords.RecordValue)]
    public async Task SharingPuddleJumperMadeIsChanged(string appLine, string? record)
    {
        FakePc pc = await WithProxyAsync();
        pc.NameApp(appLine, record);
        Assert.True((await RunAsync(pc, ("capacity", 25))).Done);
        Assert.Contains("conf write", pc.Log);
    }

    [Fact]
    public async Task ASettingsFileChappaaiDidNotWriteIsNeverRewritten()
    {
        FakePc pc = await WithProxyAsync();
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("Capacity=10\r\nSomethingElse=1\r\n");
        Assert.False((await RunAsync(pc, ("capacity", 25))).Done);
        Assert.DoesNotContain("conf write", pc.Log);
    }

    [Fact]
    public async Task WhereNoProxyIsNothingIsChanged()
    {
        FakePc pc = new();
        Assert.False((await RunAsync(pc, ("capacity", 25))).Done);
        Assert.DoesNotContain("conf write", pc.Log);
    }

    public static TheoryData<string, object> BadArguments => new()
    {
        { "capacity", -1 }, { "capacity", 201 }, { "capacity", "ten" }, { "capGB", 1_000_000 }, { "capDay", 0 }, { "capDay", 29 },
        { "capSpread", 1 }, { "capSpread", "yes" },
        { "pauseOnBattery", 1 }, { "enabled", "yes" }, { "port", 80 }, { "metricsPort", 80 }, { "GeoIP", true },
    };

    [Theory]
    [MemberData(nameof(BadArguments))]
    public async Task ABadArgumentIsRefusedAndNothingIsDone(string key, object value)
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, (key, value));
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(pc.Log);
    }

    [Fact]
    public async Task OnlyTheOwnerMayChangeTheSettings()
    {
        FakePc pc = await WithProxyAsync();
        SnowflakeSettings before = Conf(pc);
        Dictionary<string, JsonElement>[] notUnderstood =
        [
            Args(("capacity", 25)),   // no account: the helper cannot tell whose sharing it is
            Args(("userSid", "S-1-5-18"), ("capacity", 25)),   // not a person's account
            Args(("userSid", 5), ("capacity", 25)),
        ];
        foreach (Dictionary<string, JsonElement> args in notUnderstood)
        {
            ElevatedResult r = await ElevatedRunner.RunAsync(Change(pc), new ElevatedRequest(SnowflakeSettingsChange.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
            Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        }
        Assert.Empty(pc.Log);

        // another account: the service does not let it start, stop or pause, so the sharing is not theirs
        ElevatedResult other = await ElevatedRunner.RunAsync(Change(pc), new ElevatedRequest(SnowflakeSettingsChange.OperationName,
            Args(("userSid", "S-1-5-21-1000000000-2000000000-3000000000-1002"), ("enabled", false)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.False(other.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, other.Why);
        Assert.DoesNotContain("conf write", pc.Log);
        Assert.DoesNotContain("sc stop", pc.Log);
        Assert.DoesNotContain("sc control", pc.Log);

        _ = pc.Accounts.Add(FakePc.UserSid);   // an account Windows knows can be signed in to
        other = await ElevatedRunner.RunAsync(Change(pc), new ElevatedRequest(SnowflakeSettingsChange.OperationName,
            Args(("userSid", "S-1-5-21-1000000000-2000000000-3000000000-1002"), ("enabled", false)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal((false, ElevatedWhy.AnotherAccountHasSettings), (other.Done, other.Why));
        Assert.DoesNotContain("conf write", pc.Log);

        pc.Sddl = FakePc.Original;   // the person's rights are gone
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(pc, ("capacity", 25))).Why);
        Assert.Equal(before, Conf(pc));
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    // ---- logs

    [Fact]
    public async Task LogsOffKeyIsTakenDeletesNothingAndOnRemovesIt()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True(Conf(pc).KeepLogs);
        ElevatedResult r = await RunAsync(pc, ("keepLogs", false));
        Assert.True(r.Done);
        SnowflakeSettings now = Conf(pc);
        Assert.False(now.KeepLogs);
        Assert.Equal(SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]), pc.TookSha);   // the proxy showed it took the file with the key
        Assert.Contains("sc control", pc.Log);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("logs delete", StringComparison.Ordinal));
        Assert.Contains("KeepLogs=0", Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]), StringComparison.Ordinal);
        // and on again: the key goes, and the file is the one setup made
        Assert.True((await RunAsync(pc, ("keepLogs", true))).Done);
        Assert.DoesNotContain("KeepLogs", Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LogsAreDeletedLastAfterTheReloadTook()
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, ("keepLogs", false), ("deleteLogs", true));
        Assert.True(r.Done);
        int wrote = pc.Log.IndexOf("conf write");
        int control = pc.Log.IndexOf("sc control");
        int read = pc.Log.LastIndexOf("status read");
        int proxy = pc.Log.IndexOf("logs delete proxy");
        int support = pc.Log.IndexOf("logs delete support");
        Assert.True(wrote >= 0 && wrote < control && control < read && read < proxy && proxy < support, string.Join(", ", pc.Log));
        Assert.Equal(support, pc.Log.Count - 1);   // the very last thing
    }

    [Fact]
    public async Task LogsAlreadyOffAreDeletedWithoutAReload()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("keepLogs", false))).Done);
        pc.Log.Clear();
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        ElevatedResult r = await RunAsync(pc, ("keepLogs", false), ("deleteLogs", true));
        Assert.True(r.Done);
        Assert.Equal(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.DoesNotContain("conf write", pc.Log);
        Assert.DoesNotContain("sc control", pc.Log);
        Assert.Contains("logs delete proxy", pc.Log);
        Assert.Contains("logs delete support", pc.Log);
    }

    [Fact]
    public async Task AProxyThatIsStoppedHasItsLogsDeletedToo()
    {
        FakePc pc = await WithProxyAsync();
        pc.ServiceState = "STOPPED";
        ElevatedResult r = await RunAsync(pc, ("keepLogs", false), ("deleteLogs", true));
        Assert.True(r.Done);
        Assert.False(Conf(pc).KeepLogs);
        Assert.DoesNotContain("sc control", pc.Log);
        Assert.Contains("logs delete proxy", pc.Log);
    }

    [Fact]
    public async Task NoLogsAreDeletedWhenTheReloadFails()
    {
        FakePc pc = await WithProxyAsync();
        byte[] old = pc.Folder![SnowflakeLayout.ConfName];
        pc.IgnoreReload = true;
        ElevatedResult r = await RunAsync(pc, ("keepLogs", false), ("deleteLogs", true));
        Assert.False(r.Done);
        Assert.Equal(old, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("logs delete", StringComparison.Ordinal));   // the proxy was still writing them: not touched
    }

    [Fact]
    public async Task AStuckLogCouldNotFinishKeepsLogsOnAndRetryWorks()
    {
        FakePc pc = await WithProxyAsync();
        pc.ProxyLogsStuck = true;
        ElevatedResult r = await RunAsync(pc, ("keepLogs", false), ("deleteLogs", true));
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);   // the same button again finishes it
        Assert.True(Conf(pc).KeepLogs);   // not left half way: logs on as before, and the person presses the button again
        Assert.DoesNotContain("logs delete support", pc.Log);
        pc.ProxyLogsStuck = false;
        Assert.True((await RunAsync(pc, ("keepLogs", false), ("deleteLogs", true))).Done);
    }

    [Fact]
    public async Task ADeletionIsOnlyUnderstoodTogetherWithLogsOff()
    {
        FakePc pc = await WithProxyAsync();
        foreach ((string, object)[] request in new[]
        {
            new (string, object)[] { ("deleteLogs", true) },                                  // no keepLogs: the proxy may go on writing
            new (string, object)[] { ("deleteLogs", true), ("keepLogs", true) },              // logs kept
            new (string, object)[] { ("deleteLogs", true), ("capacity", 20) },
            new (string, object)[] { ("deleteLogs", "yes"), ("keepLogs", false) },            // not a bool
            new (string, object)[] { ("keepLogs", 0) },                                       // not a bool
            new (string, object)[] { ("keepLogs", "no") },
        })
        {
            ElevatedResult r = await RunAsync(pc, request);
            Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        }
        Assert.Empty(pc.Log);
        // deleteLogs false is no request to delete: it changes nothing else and is fine alongside a change
        Assert.True((await RunAsync(pc, ("deleteLogs", false), ("capacity", 12))).Done);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("logs delete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnOperationWithNoWayToDeleteLogsDoesNotPretendTo()
    {
        FakePc pc = await WithProxyAsync();
        SnowflakeSettingsChange bare = new(pc, pc, pc, pc, pc, Root, pc, pc, Service, (_, _) => Task.CompletedTask);
        ElevatedResult r = await ElevatedRunner.RunAsync(bare, new ElevatedRequest(SnowflakeSettingsChange.OperationName, Mine(("keepLogs", false), ("deleteLogs", true)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
        Assert.Empty(pc.Log);
    }

    [Fact]
    public async Task TheDeletionStepIsPlainAndLast()
    {
        FakePc pc = await WithProxyAsync();
        IReadOnlyList<ElevatedStep> steps = Change(pc).Plan(Mine(("keepLogs", false), ("deleteLogs", true)));
        Assert.Equal(SnowflakeSettingsChange.DeleteLogsStep, steps[^1].Say);
        Assert.True(steps[^1].Irreversible);
        Assert.Equal("Deleting the logs kept so far", SnowflakeSettingsChange.DeleteLogsStep);
        Assert.Equal(4, Change(pc).Plan(Mine(("keepLogs", false))).Count);   // without the request, no step for it
    }

    [Fact]
    public async Task OnlyWhatTheSaveChangesIsSaidInTheProgressWindow()
    {
        // a save of the number of people is not told "Setting how fast it can send" or "Setting whether it starts with Windows", which it does not do
        FakePc pc = await WithProxyAsync();
        string[] Say(params (string, object)[] args) => [.. Change(pc).Plan(Mine(args)).Select(s => s.Say)];
        string[] people = Say(("capacity", 20));
        Assert.DoesNotContain("Setting how fast it can send", people);
        Assert.DoesNotContain("Setting whether it starts with Windows", people);
        Assert.Equal("Making Puddle Jumper use them", people[^1]);
        Assert.Contains("Setting whether it starts with Windows", Say(("enabled", false)));
    }

    [Fact]
    public async Task ARequestWithNothingToSetIsRefused()
    {
        FakePc pc = await WithProxyAsync();
        Assert.Equal(ElevatedRunner.NotUnderstood, (await RunAsync(pc)).Reason);
        Assert.Empty(pc.Log);
    }

    [Fact]
    public void TheStartTypeAndReloadCommandsAreExact()
    {
        Assert.Equal(["control", Service, "paramchange"], SnowflakeServiceCommands.ParamChange(Service));
        Assert.Equal(["config", Service, "start=", "delayed-auto"], SnowflakeServiceCommands.StartType(Service, "delayed-auto"));
        _ = Assert.Throws<ArgumentException>(() => SnowflakeServiceCommands.StartType(Service, "auto obj= x"));
    }

    // ---- pause on a metered connection

    [Fact]
    public async Task OffRemovesPauseOnMeteredAndOnIsWrittenAndTaken()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("pauseOnMetered", false))).Done);
        Assert.DoesNotContain("PauseOnMetered", Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), StringComparison.Ordinal);
        SnowflakeSettings before = Conf(pc);
        Assert.False(before.PauseOnMetered);
        Assert.True((await RunAsync(pc, ("pauseOnMetered", true))).Done);
        Assert.Equal(before with { PauseOnMetered = true }, Conf(pc));
        Assert.Contains("PauseOnMetered=1", Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), StringComparison.Ordinal);
        Assert.Equal(SnowflakeLayout.Sha256(pc.Folder![SnowflakeLayout.ConfName]), pc.TookSha);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PauseIsRefusedForAnUnpinnedProgram(bool there)
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("pauseOnMetered", false))).Done);
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        if (there) { pc.Folder[SnowflakeLayout.ExeName] = [1, 2, 3]; }
        else { pc.Folder.Remove(SnowflakeLayout.ExeName); }
        pc.Log.Clear();
        ElevatedResult r = await RunAsync(pc, ("pauseOnMetered", true), ("capacity", 7));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.DoesNotContain("conf write", pc.Log);
    }

    [Fact]
    public async Task PauseStaysWhenCapacityIsSavedOnAnOlderProgram()
    {
        // After the pin moves on, a PC that has not updated the sharing program yet keeps its pause when another setting is saved.
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("pauseOnMetered", true))).Done);
        pc.Folder![SnowflakeLayout.ExeName] = [1, 2, 3];
        SnowflakeSettingsChange change = new(pc, pc, pc, pc, pc, Root, pc, pc, Service, (_, _) => Task.CompletedTask, logs: pc, program: pc, pinnedSha256: FakePc.ExeSha,
            earlierMeteredSha256: [SnowflakeLayout.Sha256([1, 2, 3])]);
        ElevatedResult r = await ElevatedRunner.RunAsync(change, new ElevatedRequest(SnowflakeSettingsChange.OperationName, Mine(("capacity", 7)), Guid.NewGuid().ToString("D")),
            _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        Assert.True(Conf(pc).PauseOnMetered);
        Assert.Equal(7, Conf(pc).Capacity);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PauseStaysWhenTheProgramIsUnlistedOrMissing(bool there)
    {
        // A save that does not name the pause leaves the line as it was: a restored or replaced program does not cost the person their pause.
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("pauseOnMetered", true))).Done);
        if (there) { pc.Folder![SnowflakeLayout.ExeName] = [1, 2, 3]; }
        else { pc.Folder!.Remove(SnowflakeLayout.ExeName); }
        Assert.True((await RunAsync(pc, ("capacity", 7))).Done);
        Assert.Contains("PauseOnMetered=1", Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]), StringComparison.Ordinal);
        Assert.True(Conf(pc).PauseOnMetered);
        Assert.Equal(7, Conf(pc).Capacity);
    }

    [Fact]
    public async Task PauseCanBeTurnedOffForAnUnlistedProgram()
    {
        FakePc pc = await WithProxyAsync();
        Assert.True((await RunAsync(pc, ("pauseOnMetered", true))).Done);
        pc.Folder![SnowflakeLayout.ExeName] = [1, 2, 3];
        Assert.True((await RunAsync(pc, ("pauseOnMetered", false))).Done);
        Assert.DoesNotContain("PauseOnMetered", Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData("yes")]
    public async Task NonBooleanPauseOnMeteredIsRefused(object value)
    {
        FakePc pc = await WithProxyAsync();
        ElevatedResult r = await RunAsync(pc, ("pauseOnMetered", value));
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(pc.Log);
    }
}
