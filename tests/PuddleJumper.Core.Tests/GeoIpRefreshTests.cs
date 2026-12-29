// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using static PuddleJumper.Core.Tests.Proxy;

namespace PuddleJumper.Core.Tests;

/// <summary>The country lists an update of the sharing program brings: only a pair known to be newer, at the update's one stop, and what was there comes back when the update fails.</summary>
public sealed class GeoIpRefreshTests
{
    private static readonly DateTime Old = new(2026, 8, 14, 4, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime New = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);
    private static readonly byte[] OldProgram = Encoding.ASCII.GetBytes("the program before the upgrade");

    private static Task<ElevatedResult> RunAsync(FakePc pc)
    {
        SnowflakeUpdate update = new(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, limits: pc, home: () => false);
        Dictionary<string, JsonElement> mine = new() { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid) };
        return ElevatedRunner.RunAsync(update, new ElevatedRequest(SnowflakeUpdate.OperationName, mine, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
    }

    /// <summary>A PC sharing with an earlier program and these lists (none when null), where the app now carries the offered ones.</summary>
    private static async Task<FakePc> WithProxyAsync(GeoIpFiles? installed, GeoIpFiles? offered)
    {
        FakePc pc = new() { Offered = installed };
        Assert.True((await Proxy.RunAsync(Proxy.SetUp(pc, limits: pc, geoIp: pc), SetUpArgs(("rateMbit", 0), ("pauseOnMetered", false)))).Done);
        pc.Folder![SnowflakeLayout.ExeName] = OldProgram;
        pc.Offered = offered;
        pc.Log.Clear();
        return pc;
    }

    /// <summary>What was done to the lists and the settings, between the stop and the start.</summary>
    private static List<string> Moves(FakePc pc) => [.. pc.Log.Where(l => l is "sc stop" or "sc start" or "sc pause" or "conf write" || l.StartsWith("list ", StringComparison.Ordinal))];

    private static void AssertLists(GeoIpFiles expected, FakePc pc)
    {
        Assert.Equal(expected.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(expected.V6, pc.Folder[GeoIpLists.V6Name]);
    }

    [Fact]
    public async Task AProxyWithNoListsGetsThemNamedInItsSettings()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        SnowflakeSettings before = pc.Settings();
        Assert.False(before.GeoIP);
        Assert.True((await RunAsync(pc)).Done);
        AssertLists(pc.Offered!, pc);
        Assert.Equal(before with { GeoIP = true, GeoIPv6 = true }, pc.Settings());   // nothing else of the settings moved
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "conf write", "sc start"], Moves(pc));
    }

    [Fact]
    public async Task NewerListsReplaceOlderWithoutTouchingSettings()
    {
        FakePc pc = await WithProxyAsync(GeoIpTestLists.Pair(Old), GeoIpTestLists.Pair(New, country: "NZ"));
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        Assert.True((await RunAsync(pc)).Done);
        AssertLists(pc.Offered!, pc);
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "sc start"], Moves(pc));
    }

    [Fact]
    public async Task TheSameAnOlderOrAnUndatedPairIsLeftOut()
    {
        foreach (GeoIpFiles offered in new[] { GeoIpTestLists.Pair(New), GeoIpTestLists.Pair(Old, country: "NZ"), GeoIpTestLists.Pair(null, country: "NZ"), GeoIpTestLists.Pair(New.AddSeconds(-1), country: "NZ") })
        {
            GeoIpFiles installed = GeoIpTestLists.Pair(New);
            FakePc pc = await WithProxyAsync(installed, offered);
            Assert.True((await RunAsync(pc)).Done);
            AssertLists(installed, pc);
            Assert.Equal(["sc stop", "sc start"], Moves(pc));
            Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        }
    }

    [Fact]
    public async Task ADatedPairReplacesAnUndatedOne()
    {
        FakePc pc = await WithProxyAsync(GeoIpTestLists.Pair(null), GeoIpTestLists.Pair(Old, country: "NZ"));
        Assert.True((await RunAsync(pc)).Done);
        AssertLists(pc.Offered!, pc);
    }

    [Fact]
    public async Task AMixedPairIsDatedByItsOlderList()
    {
        GeoIpFiles installed = new(GeoIpTestLists.Make(false, New), GeoIpTestLists.Make(true, Old));
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(Old.AddDays(1), country: "NZ"));
        Assert.True((await RunAsync(pc)).Done);
        AssertLists(pc.Offered!, pc);
    }

    [Fact]
    public async Task UnreadableListsAreReplacedByAnyReadablePair()
    {
        FakePc pc = await WithProxyAsync(GeoIpTestLists.Pair(New), GeoIpTestLists.Pair(Old, country: "NZ"));
        pc.Folder![GeoIpLists.V6Name] = Encoding.ASCII.GetBytes("damaged");
        Assert.True((await RunAsync(pc)).Done);
        AssertLists(pc.Offered!, pc);
    }

    [Fact]
    public async Task ListsInPlaceAreNamedWithoutRewriting()
    {
        GeoIpFiles same = GeoIpTestLists.Pair(New);
        FakePc pc = await WithProxyAsync(null, same);
        pc.Folder![GeoIpLists.V4Name] = same.V4;   // the files are there, the settings do not name them
        pc.Folder[GeoIpLists.V6Name] = same.V6;
        Assert.True((await RunAsync(pc)).Done);
        Assert.True(pc.Settings().GeoIP && pc.Settings().GeoIPv6);
        Assert.Equal(["sc stop", "conf write", "sc start"], Moves(pc));
    }

    [Fact]
    public async Task ListsTheProxyCouldNotReadAreNeverPutIn()
    {
        byte[] blank = GeoIpTestLists.WithLine(GeoIpTestLists.Make(true, New), 10, string.Empty);
        FakePc pc = await WithProxyAsync(null, new GeoIpFiles(GeoIpTestLists.Make(false, New), blank));
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(["sc stop", "sc start"], Moves(pc));
        Assert.False(pc.Settings().GeoIP);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedListWritePutsBackWhatWasThere(bool hadLists)
    {
        GeoIpFiles? installed = hadLists ? GeoIpTestLists.Pair(Old) : null;
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.FailListWriteNumber = pc.ListWrites + 2;   // the first list is written, the second is not
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, true, ElevatedRunner.PutBack), (r.Done, r.Undone, r.Reason));
        if (installed is not null) { AssertLists(installed, pc); }
        else { Assert.False(pc.Folder.ContainsKey(GeoIpLists.V4Name) || pc.Folder.ContainsKey(GeoIpLists.V6Name)); }
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(("RUNNING", OldProgram), (pc.ServiceState, pc.ProgramInUse!));
    }

    [Fact]
    public async Task ASettingsFileThatCannotBeWrittenPutsTheListsBackAndSaysNotAllWasPutBack()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.Folder![GeoIpLists.V4Name] = installed.V4;   // lists in place but not named in the settings
        pc.Folder[GeoIpLists.V6Name] = installed.V6;
        pc.ConfWriteFails = true;   // so it cannot be put back either
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, false, ElevatedRunner.NotAllPutBack), (r.Done, r.Undone, r.Reason));
        AssertLists(installed, pc);
        Assert.False(pc.Settings().GeoIP);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task AProgramThatNeverAnswersGetsTheOldListsBack()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, ElevatedRunner.PutBack), (r.Done, r.Reason));
        AssertLists(installed, pc);
        Assert.Equal(("RUNNING", OldProgram), (pc.ServiceState, pc.ProgramInUse!));
    }

    /// <summary>What the person does between the check and the stop is what the update leaves.</summary>
    [Theory]
    [InlineData("STOPPED", "STOPPED")]
    [InlineData("STOP_PENDING", "STOPPED")]
    [InlineData("PAUSED", "PAUSED")]
    [InlineData("PAUSE_PENDING", "PAUSED")]
    [InlineData("START_PENDING", "RUNNING")]
    public async Task AChangeWhileTheListsAreFoundIsKept(string meanwhile, string left)
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.WhileFetching = () =>
        {
            if (meanwhile.EndsWith("_PENDING", StringComparison.Ordinal)) { pc.Settling(meanwhile, 3, left); }
            else { pc.ServiceState = meanwhile; }
        };
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(left, pc.ServiceState);
        Assert.Equal(left != "STOPPED", pc.Log.Contains("sc start"));
        AssertLists(pc.Offered!, pc);
        Assert.True(pc.Settings().GeoIP);
    }

    [Fact]
    public async Task AStopThatNeverFinishesChangesNothing()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        pc.WhileFetching = () => pc.StoppingElsewhere(0);
        ElevatedResult r = await RunAsync(pc);
        // a named reason would say that nothing was changed, and the program may have been ended
        Assert.Equal((false, ElevatedWhy.None), (r.Done, r.Why));
        Assert.DoesNotContain(Moves(pc), m => m.StartsWith("list ", StringComparison.Ordinal));
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.False(pc.Folder.ContainsKey(GeoIpLists.V4Name));
        Assert.Equal(OldProgram, pc.ProgramInUse);
    }
}
