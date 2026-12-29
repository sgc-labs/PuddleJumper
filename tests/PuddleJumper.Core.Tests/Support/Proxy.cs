// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>A proxy set up by the real set-up on a <see cref="FakePc"/>.</summary>
internal static class Proxy
{
    internal const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    internal const string Service = "SgcSnowflake";

    internal static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    /// <summary>The least a set-up is asked for, and these.</summary>
    internal static Dictionary<string, JsonElement> SetUpArgs(params (string Key, object Value)[] more) =>
        Args([("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false), .. more]);

    /// <summary>The set-up, with no waiting. A part left out is not given to it.</summary>
    internal static SnowflakeSetup SetUp(FakePc pc, IPcInventory? inventory = null, ISpeedLimits? limits = null, IGeoIpSource? geoIp = null,
        IHomeNetworkBlocks? blocks = null, IServiceRecords? records = null, Func<bool>? home = null) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1,
            inventory: inventory, limits: limits, geoIp: geoIp, blocks: blocks, records: records, home: home);

    internal static Task<ElevatedResult> RunAsync(IElevatedOperation op, params (string Key, object Value)[] values) => RunAsync(op, Args(values));

    internal static Task<ElevatedResult> RunAsync(IElevatedOperation op, Dictionary<string, JsonElement> args) =>
        ElevatedRunner.RunAsync(op, new ElevatedRequest(op.Name, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>A PC with a running proxy, its log empty.</summary>
    internal static async Task<FakePc> WithProxyAsync()
    {
        FakePc pc = new();
        Assert.True((await RunAsync(SetUp(pc), SetUpArgs())).Done);
        pc.Log.Clear();
        return pc;
    }
}
