// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>Putting country lists into a proxy that has none, or newer ones into one that has older ones: only a pair known to be newer, the proxy restarted to use it, and every failure putting back what was there.</summary>
public sealed class SnowflakeGeoIpUpdateTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private static readonly DateTime Old = new(2026, 8, 14, 4, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime New = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);

    private static SnowflakeGeoIpUpdate Update(FakePc pc, Func<TimeSpan, CancellationToken, Task>? delay = null) => new(pc, pc, pc, pc, pc, pc, Root, pc, Service, delay ?? ((_, _) => Task.CompletedTask));

    /// <summary>The request the app sends: the account it runs as, and nothing else.</summary>
    private static Dictionary<string, JsonElement> Mine(string userSid = FakePc.UserSid) => new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    private static Task<ElevatedResult> RunAsync(FakePc pc, Dictionary<string, JsonElement>? args = null) => RunAsync(pc, null, args);

    private static Task<ElevatedResult> RunAsync(FakePc pc, Func<TimeSpan, CancellationToken, Task>? delay, Dictionary<string, JsonElement>? args = null) =>
        ElevatedRunner.RunAsync(Update(pc, delay), new ElevatedRequest(SnowflakeGeoIpUpdate.OperationName, args ?? Mine(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>A PC with a running proxy set up with these lists (none when null), then offering these.</summary>
    private static async Task<FakePc> WithProxyAsync(GeoIpFiles? installed, GeoIpFiles? offered)
    {
        FakePc pc = new() { Offered = installed };
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, geoIp: pc);
        Dictionary<string, JsonElement> args = new()
        {
            ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
            ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false),
        };
        ElevatedResult r = await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        pc.Offered = offered;
        pc.Log.Clear();
        return pc;
    }

    private static List<string> Moves(FakePc pc) => [.. pc.Log.Where(l => l is "sc stop" or "sc start" or "sc pause" or "conf write" or "wait up" || l.StartsWith("list ", StringComparison.Ordinal))];

    [Fact]
    public async Task AProxyWithNoListsGetsThemAndIsRestarted()
    {
        GeoIpFiles offered = GeoIpTestLists.Pair(New);
        FakePc pc = await WithProxyAsync(null, offered);
        Assert.False(pc.Settings().GeoIP);
        SnowflakeSettings before = pc.Settings();
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal(offered.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(offered.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.Equal(before with { GeoIP = true, GeoIPv6 = true }, pc.Settings());   // nothing else of the settings moved, and the port is the same
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "conf write", "sc start", "wait up"], Moves(pc));   // stopped before anything changes, started after everything is in place
    }

    [Fact]
    public async Task NewerListsReplaceOlderWithoutTouchingSettings()
    {
        FakePc pc = await WithProxyAsync(GeoIpTestLists.Pair(Old), GeoIpTestLists.Pair(New, country: "NZ"));
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal(pc.Offered!.V4, pc.Folder[GeoIpLists.V4Name]);
        Assert.Equal(pc.Offered.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.DoesNotContain("conf write", pc.Log);
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "sc start", "wait up"], Moves(pc));
    }

    [Fact]
    public async Task TheSamePairChangesNothingAndTheProxyIsNotStopped()
    {
        GeoIpFiles same = GeoIpTestLists.Pair(New);
        FakePc pc = await WithProxyAsync(same, GeoIpTestLists.Pair(New));   // equal content, other arrays
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Empty(Moves(pc));
    }

    [Fact]
    public async Task AnOlderOrUndatedPairChangesNothing()
    {
        foreach (GeoIpFiles offered in new[] { GeoIpTestLists.Pair(Old, country: "NZ"), GeoIpTestLists.Pair(null, country: "NZ"), GeoIpTestLists.Pair(New.AddSeconds(-1), country: "NZ") })
        {
            GeoIpFiles installed = GeoIpTestLists.Pair(New);
            FakePc pc = await WithProxyAsync(installed, offered);
            ElevatedResult r = await RunAsync(pc);
            Assert.True(r.Done);   // nothing newer to put in is not a failure
            Assert.Equal(installed.V4, pc.Folder![GeoIpLists.V4Name]);
            Assert.Equal(installed.V6, pc.Folder[GeoIpLists.V6Name]);
            Assert.Empty(Moves(pc));
        }
    }

    [Fact]
    public async Task ADatedPairReplacesAnUndatedOne()
    {
        FakePc pc = await WithProxyAsync(GeoIpTestLists.Pair(null), GeoIpTestLists.Pair(Old, country: "NZ"));
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(pc.Offered!.V4, pc.Folder![GeoIpLists.V4Name]);
    }

    [Fact]
    public async Task AMixedPairIsDatedByItsOlderList()
    {
        // the pair in place is dated by its older list (Old); an offered pair is newer only when its older list is newer than that
        GeoIpFiles installed = new(GeoIpTestLists.Make(false, New), GeoIpTestLists.Make(true, Old), GeoIpFiles.FromInstalled);
        GeoIpFiles sameDayBothLists = new(GeoIpTestLists.Make(false, Old.AddDays(1), country: "NZ"), GeoIpTestLists.Make(true, Old.AddDays(1), country: "NZ"), GeoIpFiles.FromInstalled);
        FakePc pc = await WithProxyAsync(installed, sameDayBothLists);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(sameDayBothLists.V4, pc.Folder![GeoIpLists.V4Name]);
    }

    [Fact]
    public async Task UnreadableListsAreReplacedByAnyReadablePair()
    {
        FakePc pc = await WithProxyAsync(GeoIpTestLists.Pair(New), GeoIpTestLists.Pair(Old, country: "NZ"));
        pc.Folder![GeoIpLists.V6Name] = Encoding.ASCII.GetBytes("damaged");
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(pc.Offered!.V4, pc.Folder[GeoIpLists.V4Name]);
        Assert.Equal(pc.Offered.V6, pc.Folder[GeoIpLists.V6Name]);
    }

    [Fact]
    public async Task ListsInPlaceAreNamedWithoutRewriting()
    {
        GeoIpFiles same = GeoIpTestLists.Pair(New);
        FakePc pc = await WithProxyAsync(null, same);
        pc.Folder![GeoIpLists.V4Name] = same.V4;   // the files are there, the settings do not name them
        pc.Folder[GeoIpLists.V6Name] = same.V6;
        Assert.True((await RunAsync(pc)).Done);
        Assert.True(pc.Settings().GeoIP);
        Assert.True(pc.Settings().GeoIPv6);
        Assert.Equal(["sc stop", "conf write", "sc start", "wait up"], Moves(pc));
    }

    [Fact]
    public async Task ASourceWithNoListsTouchesNothing()
    {
        FakePc pc = await WithProxyAsync(null, null);
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.ListsMissing, r.Why);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Empty(Moves(pc));
    }

    [Fact]
    public async Task ListsTheProxyCouldNotReadAreNeverPutIn()
    {
        byte[] blank = GeoIpTestLists.WithLine(GeoIpTestLists.Make(true, New), 10, string.Empty);
        FakePc pc = await WithProxyAsync(null, new GeoIpFiles(GeoIpTestLists.Make(false, New), blank, GeoIpFiles.FromRelay));
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ElevatedWhy.ListsMissing, r.Why);
        Assert.Empty(Moves(pc));
        Assert.False(pc.Settings().GeoIP);
    }

    [Fact]
    public async Task ASourceThatThrowsIsACouldNotGoAheadToo()
    {
        FakePc pc = await WithProxyAsync(null, null);
        pc.SourceThrows = new InvalidOperationException("not the pinned pair");
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
        Assert.Empty(Moves(pc));
    }

    [Fact]
    public async Task AStoppedProxyGetsTheListsButIsNotStarted()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.ServiceState = "STOPPED";
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("STOPPED", pc.ServiceState);
        Assert.True(pc.Settings().GeoIP);
        Assert.Equal(pc.Offered!.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(["list write geoip", "list write geoip6", "conf write"], Moves(pc));
    }

    [Fact]
    public async Task APausedProxyIsRestartedThenPausedAgain()
    {
        // a pause keeps the program running with the lists it has, and Continue does not read them again
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.ServiceState = "PAUSED";
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.True(pc.Settings().GeoIP);
        Assert.Equal(pc.Offered!.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "conf write", "sc start", "wait up", "sc pause"], Moves(pc));
    }

    [Fact]
    public async Task AProxyStoppedByThePersonComesBackStoppedByItselfAndNoPauseIsSent()
    {
        // the program that keeps the person's stop in its data folder pauses by itself when it starts; Windows refuses a pause sent to a paused service
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.ServiceState = "PAUSED";
        pc.StopContent = ProxyStop.Since(new DateTimeOffset(New));
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.True(pc.Settings().GeoIP);
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "conf write", "sc start", "wait up"], Moves(pc));
        Assert.Equal(ProxyStop.Since(new DateTimeOffset(New)), pc.StopContent);   // with its time
    }

    [Fact]
    public async Task AProxyThatShowsPausedAMomentAfterAPauseWasRefusedIsNotAFailure()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.ServiceState = "PAUSED";
        pc.StopContent = ProxyStop.NoTime;
        pc.StopShowsAfterQueries = 4;   // still shows as running when the update looks; pausing itself when the pause arrives
        pc.FailCommand = "pause";
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
    }

    [Fact]
    public async Task AFailureWhilePausedRestoresAndPausesAgain()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.ServiceState = "PAUSED";
        pc.FailListWriteNumber = 2;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(installed.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(installed.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(["sc stop", "sc start", "wait up", "sc pause"], Moves(pc).Where(m => !m.StartsWith("list ", StringComparison.Ordinal)));   // started again with the old lists, then paused
    }

    [Fact]
    public async Task APauseThatNeverShowsRestoresListsAndSaysNotAllPutBack()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.ServiceState = "PAUSED";
        pc.PauseNeverShows = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.False(r.Undone);   // it runs with the old lists but could not be paused again, so it cannot say all is as it was
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
        Assert.Equal(installed.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(installed.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.Equal(2, pc.Log.Count(l => l == "sc pause"));   // after the new lists answered, and after the old ones were put back
        Assert.Equal("STOPPED", pc.ServiceState);   // it could not be paused again, so it is not left sharing
    }

    [Fact]
    public async Task AMutePausedProxyGetsOldListsStaysPausedNotAllPutBack()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.ServiceState = "PAUSED";
        pc.Answer = "it did not answer";   // its page answers neither with the new lists nor with the old
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
        Assert.Equal(installed.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal("PAUSED", pc.ServiceState);
    }

    [Fact]
    public async Task ASilentPausedProxyThatWillNotPauseIsStopped()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.ServiceState = "PAUSED";
        pc.Answer = "it did not answer";
        pc.PauseNeverShows = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
        Assert.Equal("STOPPED", pc.ServiceState);
    }

    [Fact]
    public async Task APausedProxyThatWillNotStopIsLeftPaused()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.ServiceState = "PAUSED";
        pc.FailCommand = "stop";
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.All(Moves(pc), m => Assert.Equal("sc stop", m));   // asked to stop (more than once), and nothing written, started or paused
    }

    [Fact]
    public async Task AStopThatGivesUpWhileStillStoppingIsWaitedForBeforeTheStartAgain()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.StopTakesQueries = 130;   // longer than the three tries of a stop, shorter than the wait to put it back
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal("RUNNING", pc.ServiceState);   // a start sent while it was still stopping would have been refused, and the proxy left stopped
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("list ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APauseWhileTheListsAreFoundIsKept()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.WhileFetching = () => pc.ServiceState = "PAUSED";   // the person pauses sharing after the check and before the stop
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);   // started with the new lists, then paused again as the person left it
        Assert.True(pc.Settings().GeoIP);
    }

    [Fact]
    public async Task AStopStillGoingOnAfterTheListsAreFoundIsWaitedFor()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.WhileFetching = () => pc.StoppingElsewhere(3);   // the person stops sharing while the lists are found, and it is still stopping at the Stop step
        int waits = 0;
        Assert.True((await RunAsync(pc, Counting(() => waits++))).Done);
        Assert.Equal("STOPPED", pc.ServiceState);   // waited for, not given up on: the lists are in place for its next start
        Assert.True(pc.Settings().GeoIP);
        Assert.DoesNotContain("sc start", pc.Log);
        Assert.Equal(2, waits);   // a second between questions to Windows, not asked again at once
    }

    [Fact]
    public async Task AStartStillGoingOnAfterTheListsAreFoundIsWaitedForThenRestarted()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.WhileFetching = () => pc.Settling("START_PENDING", 3, "RUNNING");   // the person starts sharing while the lists are found
        int waits = 0;
        Assert.True((await RunAsync(pc, Counting(() => waits++))).Done);
        Assert.Equal(3, waits);   // two until it had started, then the one a stop takes
        Assert.Equal("RUNNING", pc.ServiceState);   // stopped once it had started, and started again with the new lists
        Assert.True(pc.Settings().GeoIP);
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "conf write", "sc start", "wait up"], Moves(pc));
    }

    [Fact]
    public async Task APauseStillGoingOnAfterTheListsAreFoundIsWaitedForAndKept()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.WhileFetching = () => pc.Settling("PAUSE_PENDING", 3, "PAUSED");   // the person pauses sharing while the lists are found
        int waits = 0;
        Assert.True((await RunAsync(pc, Counting(() => waits++))).Done);
        Assert.Equal(3, waits);   // two until it had paused, then the one a stop takes
        Assert.Equal(["sc stop", "list write geoip", "list write geoip6", "conf write", "sc start", "wait up", "sc pause"], Moves(pc));
        Assert.Equal("PAUSED", pc.ServiceState);   // started with the new lists, then paused again as the person left it
        Assert.True(pc.Settings().GeoIP);
    }

    [Fact]
    public async Task AServiceStillBusyPastTheLimitChangesNothing()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        pc.WhileFetching = () => pc.StoppingElsewhere(0);   // a stop that never finishes
        int waits = 0;
        ElevatedResult r = await RunAsync(pc, Counting(() => waits++));
        Assert.False(r.Done);
        Assert.Equal("STOP_PENDING", pc.ServiceState);
        Assert.Empty(Moves(pc));   // nothing stopped, started or written
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.False(pc.Folder.ContainsKey(GeoIpLists.V4Name));
        Assert.Equal((int)SnowflakeSettingsChange.SettleLimit.TotalSeconds + 1, waits);   // waited out its limit, a second at a time, then gave up
    }

    /// <summary>A wait that takes no time and is counted.</summary>
    private static Func<TimeSpan, CancellationToken, Task> Counting(Action counted) => (_, _) => { counted(); return Task.CompletedTask; };

    [Fact]
    public async Task AStopWhileTheListsAreFoundIsKept()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.WhileFetching = () => pc.ServiceState = "STOPPED";   // the person stops sharing after the check and before the stop
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("STOPPED", pc.ServiceState);   // the lists are in place for its next start, and it is not started
        Assert.True(pc.Settings().GeoIP);
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public async Task AFailedListWriteRestoresAndRestarts()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.FailListWriteNumber = 2;   // the first list is written, the second is not
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(installed.V4, pc.Folder[GeoIpLists.V4Name]);
        Assert.Equal(installed.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(1, pc.Log.Count(l => l == "sc stop"));
        Assert.Equal(1, pc.Log.Count(l => l == "sc start"));   // started again, with the old lists
    }

    [Fact]
    public async Task NewListsAreRemovedWhenALaterStepFails()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.FailListWriteNumber = 2;
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Undone);
        Assert.DoesNotContain(GeoIpLists.V4Name, pc.Folder!.Keys);
        Assert.DoesNotContain(GeoIpLists.V6Name, pc.Folder.Keys);
        Assert.False(pc.Settings().GeoIP);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task ASettingsFileThatCannotBeWrittenPutsBackTheListsAndStartsTheProxyAgainAndSaysItCouldNotPutBackTheFile()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.Folder![GeoIpLists.V4Name] = installed.V4;   // lists in place but not named in the settings
        pc.Folder[GeoIpLists.V6Name] = installed.V6;
        pc.ConfWriteFails = true;   // the file cannot be written, so it cannot be put back either: that is said, and the rest is still put back
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
        Assert.Equal(installed.V4, pc.Folder[GeoIpLists.V4Name]);
        Assert.Equal(installed.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.False(pc.Settings().GeoIP);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task AMuteRunningProxyGetsOldListsRestartedNotAllPutBack()
    {
        GeoIpFiles installed = GeoIpTestLists.Pair(Old);
        FakePc pc = await WithProxyAsync(installed, GeoIpTestLists.Pair(New, country: "NZ"));
        pc.Answer = "nothing listens on its port";
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(installed.V4, pc.Folder![GeoIpLists.V4Name]);   // the old lists are back
        Assert.Equal(installed.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.Equal(2, pc.Log.Count(l => l == "sc start"));   // the try, and the try to put it back as it was
        Assert.False(r.Undone);   // the old lists answer no better in this fake, so it cannot say the proxy is running again
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
    }

    [Fact]
    public async Task AProxyThatWillNotStopGetsNoNewLists()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.FailCommand = "stop";
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("list ", StringComparison.Ordinal));
        Assert.DoesNotContain("conf write", pc.Log);
    }

    [Fact]
    public async Task ThingsThatAreNotThisProxysAreNeverActedOn()
    {
        GeoIpFiles offered = GeoIpTestLists.Pair(New);
        FakePc other = await WithProxyAsync(null, offered);
        other.ImagePath = @"""C:\Elsewhere\sgc-snowflake.exe"" -config ""C:\Elsewhere\snowflake.conf""";   // the service runs another folder
        FakePc unsafeFolder = await WithProxyAsync(null, offered);
        unsafeFolder.FolderUnsafe = "the folder can be changed by Users";
        FakePc foreignMarker = await WithProxyAsync(null, offered);
        foreignMarker.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SomeoneElse\r\nkind=snowflake\r\n");
        FakePc notOurConf = await WithProxyAsync(null, offered);
        notOurConf.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("Capacity=10\r\nSomethingElse=1\r\n");
        FakePc gone = new() { Offered = offered };
        foreach ((FakePc pc, ElevatedWhy why) in new[] { (other, ElevatedWhy.NotThisProxy), (unsafeFolder, ElevatedWhy.FolderNotSafe), (foreignMarker, ElevatedWhy.NotThisProxy), (notOurConf, ElevatedWhy.SettingsNotUsable), (gone, ElevatedWhy.NoProxy) })
        {
            ElevatedResult r = await RunAsync(pc);
            Assert.False(r.Done);
            Assert.Equal(why, r.Why);
            Assert.Empty(Moves(pc));
            Assert.DoesNotContain("lists fetch", pc.Log);   // not even looked for
        }
    }

    [Theory]
    [InlineData("app=Chappaai", RegistryServiceRecords.RecordValue, false)]   // the marker is never outvoted
    [InlineData(SnowflakeLayout.SetUpByPuddleJumperLine, "Chappaai", false)]
    [InlineData("", null, false)]   // nothing says whose it is
    [InlineData("", RegistryServiceRecords.RecordValue, true)]
    [InlineData(SnowflakeLayout.SetUpByPuddleJumperLine, null, true)]
    public async Task OnlySharingPuddleJumperMadeGetsTheLists(string appLine, string? record, bool ours)
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.NameApp(appLine, record);
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ours, r.Done);
        if (ours) { return; }
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Empty(Moves(pc));
        Assert.DoesNotContain("lists fetch", pc.Log);
    }

    [Fact]
    public async Task AServiceThatIsStartingOrStoppingIsNotTouched()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        pc.ServiceState = "STOP_PENDING";
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ElevatedWhy.ProxyBusy, r.Why);
        Assert.Empty(Moves(pc));

        pc.ServiceState = "STOPPED";
        foreach (string held in new[] { "marker", "settings" })
        {
            pc.HeldFile = held;   // nor one with a file another program holds
            Assert.Equal(ElevatedWhy.FileInUse, (await RunAsync(pc)).Why);
            Assert.Empty(Moves(pc));
        }
    }

    [Fact]
    public async Task AnyArgumentButTheAccountIsRefusedAndNothingIsDone()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        Dictionary<string, JsonElement>[] bad =
        [
            [],   // no account: the helper cannot tell whose sharing it is
            new() { ["userSid"] = JsonSerializer.SerializeToElement("S-1-5-18") },   // not a person's account
            new() { ["userSid"] = JsonSerializer.SerializeToElement(5) },
            new() { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["path"] = JsonSerializer.SerializeToElement(@"C:\Windows") },
        ];
        foreach (Dictionary<string, JsonElement> args in bad)
        {
            ElevatedResult r = await RunAsync(pc, args);
            Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
            Assert.Empty(pc.Log);
        }
    }

    [Fact]
    public async Task OnlyTheOwnerMayUpdateTheLists()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        ElevatedResult r = await RunAsync(pc, Mine("S-1-5-21-1000000000-2000000000-3000000000-1002"));   // another account: the service does not let it start, stop or pause
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Empty(Moves(pc));

        _ = pc.Accounts.Add(FakePc.UserSid);   // an account Windows knows can be signed in to
        Assert.Equal(ElevatedWhy.AnotherAccountHasSettings, (await RunAsync(pc, Mine("S-1-5-21-1000000000-2000000000-3000000000-1002"))).Why);

        FakePc noRights = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        noRights.Sddl = FakePc.Original;   // the person's rights are gone
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(noRights)).Why);
        Assert.Empty(Moves(noRights));
    }

    [Fact]
    public async Task EveryStepIsAPlainSentenceTheAppCanShow()
    {
        FakePc pc = await WithProxyAsync(null, GeoIpTestLists.Pair(New));
        List<string> said = [];
        _ = await ElevatedRunner.RunAsync(Update(pc), new ElevatedRequest(SnowflakeGeoIpUpdate.OperationName, Mine(), Guid.NewGuid().ToString("D")), p => { said.Add(p.Say); return Task.CompletedTask; }, CancellationToken.None);
        Assert.Equal(6, said.Count);
        Assert.All(said, s =>
        {
            Assert.DoesNotContain("\\", s, StringComparison.Ordinal);
            Assert.DoesNotContain("geoip", s, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void TheOperationIsOnTheAllowlistUnderItsOwnName()
    {
        Assert.Equal("snowflake-geoip", SnowflakeGeoIpUpdate.OperationName);
        Assert.Equal(SnowflakeGeoIpUpdate.OperationName, Update(new FakePc()).Name);
    }
}
