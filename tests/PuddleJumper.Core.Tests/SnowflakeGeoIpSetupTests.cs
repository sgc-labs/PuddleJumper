// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>The country lists in a new proxy's folder: where they come from, that they are checked, and that they stay through a settings change and go with a removal.</summary>
public sealed class SnowflakeGeoIpSetupTests
{
    private const string Root = @"C:\ProgramData\Midway\Snowflake";
    private const string Service = "MidwaySnowflake";
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);

    private static SnowflakeSetup Setup(FakePc pc, IGeoIpSource? source) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 5, inventory: pc, geoIp: source);

    private static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] more)
    {
        Dictionary<string, object> values = new() { ["userSid"] = FakePc.UserSid, ["capacity"] = 10, ["capGB"] = 0, ["capDay"] = 1, ["pauseOnBattery"] = false };
        foreach ((string key, object value) in more) { values[key] = value; }
        return values.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value));
    }

    private static async Task<(ElevatedResult Result, List<string> Said)> SetUpAsync(FakePc pc, IGeoIpSource? source)
    {
        List<string> said = [];
        ElevatedResult result = await ElevatedRunner.RunAsync(Setup(pc, source), new ElevatedRequest(SnowflakeSetup.OperationName, Args(), Guid.NewGuid().ToString("D")),
            p => { said.Add(p.Say); return Task.CompletedTask; }, CancellationToken.None);
        return (result, said);
    }

    [Fact]
    public async Task AProxySetUpWithListsHasBothInItsFolderAndItsSettingsNameThem()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        (ElevatedResult r, List<string> said) = await SetUpAsync(pc, pc);
        Assert.True(r.Done);
        Assert.Equal(pc.Offered.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(pc.Offered.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.Equal(new[] { GeoIpLists.V4Name, GeoIpLists.V6Name, SnowflakeLayout.ExeName, SnowflakeLayout.ConfName, SnowflakeLayout.MarkerName }.Order(StringComparer.Ordinal), pc.Folder.Keys.Order(StringComparer.Ordinal));
        SnowflakeSettings s = pc.Settings();
        Assert.True(s.GeoIP);
        Assert.True(s.GeoIPv6);
        Assert.Contains("GeoIP=geoip\r\nGeoIPv6=geoip6\r\n", Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]), StringComparison.Ordinal);   // as the host's own test data has them
        Assert.Equal(7, said.Count);
        Assert.Equal("Looking for the list of which country each visitor is in", said[1]);
        Assert.All(said, line => Assert.DoesNotContain("geoip", line, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TheListsAreLookedForAfterTheChecksAndBeforeAnythingIsMade()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        _ = await SetUpAsync(pc, pc);
        Assert.True(pc.Log.IndexOf("lists fetch") < pc.Log.IndexOf("sc create"));
        Assert.Equal(1, pc.Fetches);
    }

    [Fact]
    public async Task AChecksThatFailsMeansTheListsAreNeverLookedFor()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made), ServiceState = "RUNNING" };
        (ElevatedResult r, _) = await SetUpAsync(pc, pc);
        Assert.False(r.Done);
        Assert.Equal(0, pc.Fetches);
    }

    [Fact]
    public async Task WithNoSourceTheSetupIsTheSixStepsItWasAndTheSettingsNameNoLists()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        (ElevatedResult r, List<string> said) = await SetUpAsync(pc, source: null);
        Assert.True(r.Done);
        Assert.Equal(6, said.Count);
        Assert.Equal(0, pc.Fetches);
        Assert.False(pc.Folder!.ContainsKey(GeoIpLists.V4Name));
        Assert.False(pc.Settings().GeoIP);
        Assert.False(pc.Settings().GeoIPv6);
    }

    [Fact]
    public async Task ASourceWithNoListsMeansASetupWithoutThemNotAFailure()
    {
        FakePc pc = new() { Offered = null };
        (ElevatedResult r, _) = await SetUpAsync(pc, pc);
        Assert.True(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain(GeoIpLists.V4Name, pc.Folder!.Keys);
        Assert.DoesNotContain(GeoIpLists.V6Name, pc.Folder.Keys);
        Assert.False(pc.Settings().GeoIP);
        Assert.False(pc.Settings().GeoIPv6);
        Assert.DoesNotContain("GeoIP", Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListsTheProxyCouldNotReadAreNeverInstalledAndTheSetupGoesOnWithoutThem()
    {
        byte[] blank = GeoIpTestLists.WithLine(GeoIpTestLists.Make(false, Made), 10, string.Empty);
        FakePc pc = new() { Offered = new GeoIpFiles(blank, GeoIpTestLists.Make(true, Made), GeoIpFiles.FromInstalled) };
        (ElevatedResult r, _) = await SetUpAsync(pc, pc);
        Assert.True(r.Done);
        Assert.DoesNotContain(GeoIpLists.V4Name, pc.Folder!.Keys);
        Assert.DoesNotContain(GeoIpLists.V6Name, pc.Folder.Keys);   // not even the good one: a conf names both or neither
        Assert.False(pc.Settings().GeoIP);
    }

    public static TheoryData<Exception> SourceFailures => new()
    {
        new IOException("cannot be read"), new InvalidOperationException("not the pinned pair"), new UnsafePathException("a link"),
        new UnauthorizedAccessException("denied"), new ArgumentException("not a full path"),
    };

    [Theory]
    [MemberData(nameof(SourceFailures))]
    public async Task ASourceThatFailsMeansASetupWithoutListsNotAFailure(Exception failure)
    {
        FakePc pc = new() { SourceThrows = failure };
        (ElevatedResult r, _) = await SetUpAsync(pc, pc);
        Assert.True(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.False(pc.Settings().GeoIP);
        Assert.DoesNotContain(GeoIpLists.V4Name, pc.Folder!.Keys);
    }

    [Fact]
    public async Task AProxyThatDoesNotStartTakesItsListsAwayWithTheRestOfItsFolder()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made), Answer = "nothing listens on its port" };
        (ElevatedResult r, _) = await SetUpAsync(pc, pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Null(pc.FolderRoot);
        Assert.Null(pc.Folder);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task AChangeOfSettingsKeepsTheListsAndTheNamesInTheSettingsFile()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        Assert.True((await SetUpAsync(pc, pc)).Result.Done);
        pc.Log.Clear();
        SnowflakeSettingsChange change = new(pc, pc, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask);
        Dictionary<string, JsonElement> args = new() { ["capacity"] = JsonSerializer.SerializeToElement(25), ["capGB"] = JsonSerializer.SerializeToElement(5), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(true) };
        ElevatedResult r = await ElevatedRunner.RunAsync(change, new ElevatedRequest(SnowflakeSettingsChange.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        SnowflakeSettings s = pc.Settings();
        Assert.Equal((25, 5, true), (s.Capacity, s.CapGB, s.PauseOnBattery));
        Assert.True(s.GeoIP);
        Assert.True(s.GeoIPv6);
        Assert.Equal(pc.Offered!.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(pc.Offered.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("list ", StringComparison.Ordinal));
        Assert.DoesNotContain("folder create", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Fact]
    public async Task ARemovalTakesTheListsAwayWithTheFolder()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        Assert.True((await SetUpAsync(pc, pc)).Result.Done);
        SnowflakeRemove remove = new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask);
        ElevatedResult r = await ElevatedRunner.RunAsync(remove, new ElevatedRequest(SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        Assert.Null(pc.FolderRoot);
        Assert.Null(pc.Folder);
        Assert.Null(pc.Read(Root, GeoIpLists.V4Name));
        Assert.Null(pc.Read(Root, GeoIpLists.V6Name));
    }

    [Fact]
    public async Task ARemovalThatCannotDeleteTheFolderLeavesTheListsAndSaysNotAllWasDone()
    {
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        Assert.True((await SetUpAsync(pc, pc)).Result.Done);
        pc.FailRemoveFolder = true;
        SnowflakeRemove remove = new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask);
        ElevatedResult r = await ElevatedRunner.RunAsync(remove, new ElevatedRequest(SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.NotNull(pc.Read(Root, GeoIpLists.V4Name));   // the folder is still there with its lists: the next removal finishes the job
    }
}
