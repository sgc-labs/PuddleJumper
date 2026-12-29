// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>What the elevated helper's loop refuses, and how it behaves when the app misbehaves or goes away (lib/sgc-shared/docs/elevated-helper.md).</summary>
public sealed class ElevatedHostSafetyTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);   // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private const string StrangerSid = "S-1-5-21-1111111111-2222222222-3333333333-1002";

    private sealed class Op(string name, List<string> log, int steps = 2, bool irreversible = false, string say = "A step") : IElevatedOperation
    {
        public string Name => name;

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
        [
            .. Enumerable.Range(1, steps).Select(i => new ElevatedStep($"{say} {i}", _ => { log.Add("do " + i); return Task.CompletedTask; }, irreversible ? null : _ => { log.Add("undo " + i); return Task.CompletedTask; }, Irreversible: irreversible)),
        ];
    }

    private static string RequestLine(string op, params (string Key, object Value)[] args) =>
        ElevatedMessage.ToLine(new ElevatedRequest(op, args.ToDictionary(a => a.Key, a => JsonSerializer.SerializeToElement(a.Value)), Guid.NewGuid().ToString("D")));

    private static Dictionary<string, IElevatedOperation> Ops(IElevatedOperation op) => new() { [op.Name] = op };

    [Fact]
    public async Task AnotherProgramsPipeIsRefusedBeforeAnythingIsSaid()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, Ops(new Op("fake-op", log)), "fake-op", new AnyPeerRule(problem: "not the app"), limit.Token);
        bool gone = false;
        // the helper refuses the moment it connects, so it can connect and go before this wait starts: the pipe is then "being closed",
        // which is the refusal being tested (seen 8 times in 45 runs under load, PuddleJumper#41), as in SupportLogRunTests
        try { await server.WaitForConnectionAsync(limit.Token); }
        catch (IOException) { gone = true; }
        if (!gone)
        {
            try { await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op"), limit.Token); }
            catch (IOException) { /* the helper had already gone, which is the point */ }
        }
        Assert.Equal(ElevatedHost.Refused, await helper);
        if (!gone) { Assert.Null(await ElevatedPipe.ReadLineAsync(server, limit.Token)); }   // not even a refusal is said: the helper just goes
        Assert.Empty(log);
    }

    /// <summary>What the Settings of versions up to 0.9.3 could ask for, sent to this helper as an app left open over an upgrade would send it.</summary>
    [Fact]
    public async Task TheOldCountryListsRequestIsRefusedAsUnknown()
    {
        const string gone = "snowflake-geoip";
        IReadOnlyDictionary<string, IElevatedOperation> real = SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper");
        Assert.DoesNotContain(gone, real.Keys);
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        AnyPeerRule rule = new();
        Task<int> helper = ElevatedHost.RunAsync(name, real, gone, rule, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine(gone, ("userSid", rule.UserSid)), limit.Token);
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? r));   // the first line back is the refusal: no step was begun
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Equal((false, true, ElevatedRunner.NotUnderstood), (r!.Done, r.Undone, r.Reason));
    }

    [Fact]
    public async Task ARequestThatNamesTheAccountOfTheAppRuns()
    {
        List<string> log = [];
        string me = new AnyPeerRule().UserSid;
        foreach (string written in new[] { me, me.ToLowerInvariant() })
        {
            log.Clear();
            string name = ElevatedPipe.NewName();
            await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
            using CancellationTokenSource limit = new(Wait);
            Task<int> helper = ElevatedHost.RunAsync(name, Ops(new Op("fake-op", log)), "fake-op", new AnyPeerRule(), limit.Token);
            await server.WaitForConnectionAsync(limit.Token);
            await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op", ("userSid", written)), limit.Token);
            Assert.Equal(ElevatedHost.Worked, await helper);
            Assert.Equal(["do 1", "do 2"], log);
        }
    }

    [Theory]
    [InlineData("other")]       // another real-looking account: the permissions of a setup are never given to anyone but the person who started the helper
    [InlineData("number")]
    [InlineData("empty")]
    [InlineData("everyone")]
    public async Task ARequestForAnyOtherAccountIsRefusedAndNothingIsDone(string kind)
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, Ops(new Op("fake-op", log)), "fake-op", new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        object value = kind switch { "other" => StrangerSid, "number" => 5, "empty" => string.Empty, _ => "S-1-1-0" };
        await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op", ("userSid", value)), limit.Token);
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? r));
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Equal(ElevatedRunner.NotUnderstood, r!.Reason);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AnAppThatSendsNothingTimesOut()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Stopwatch clock = Stopwatch.StartNew();
        Task<int> helper = ElevatedHost.RunAsync(name, Ops(new Op("fake-op", log)), "fake-op", new AnyPeerRule(), TimeSpan.FromMilliseconds(400), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);   // and then says nothing
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), clock.Elapsed.ToString());
        Assert.Empty(log);
    }

    [Fact]
    public async Task AnAppThatSendsHalfALineTimesOut()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, Ops(new Op("fake-op", log)), "fake-op", new AnyPeerRule(), TimeSpan.FromMilliseconds(400), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await server.WriteAsync("{\"op\":\"fake-op\",\"args\":{"u8.ToArray(), limit.Token);   // no newline, ever
        await server.FlushAsync(limit.Token);
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AnAppThatStopsReadingMakesTheRunStopAndUndo()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        // 100 long sentences are far more than a pipe holds: with nobody reading, a write blocks.
        Op op = new("fake-op", log, steps: 100, say: new string('x', 180));
        Task<int> helper = ElevatedHost.RunAsync(name, Ops(op), "fake-op", new AnyPeerRule(), TimeSpan.FromMilliseconds(1500), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op"), limit.Token);   // and then never reads a thing
        int exit = await helper;
        Assert.Equal(ElevatedHost.Failed, exit);
        Assert.NotEmpty(log);
        Assert.Contains(log, l => l.StartsWith("undo", StringComparison.Ordinal));   // what had been done was put back
    }

    [Fact]
    public async Task AnIrreversibleRunFinishesWhenTheAppCloses()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, Ops(new Op("fake-op", log, steps: 4, irreversible: true)), "fake-op", new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op"), limit.Token);
        Assert.True(ElevatedMessage.TryReadProgress(await ElevatedPipe.ReadLineAsync(server, limit.Token), out _));   // the first step is announced...
        await server.DisposeAsync();   // ...and the app is gone
        Assert.Equal(ElevatedHost.Worked, await helper);   // it was finished all the same, and the exit code says it worked
        Assert.Equal(["do 1", "do 2", "do 3", "do 4"], log);
    }

    [Fact]
    public async Task ARemovalWhoseAppClosesFinishesAndLeavesNothing()
    {
        FakePc pc = new() { ServiceState = "RUNNING", Source = EventSourceKind.Own, Answer = string.Empty };
        string root = @"C:\ProgramData\SGC Labs\Snowflake";
        pc.ImagePath = SnowflakeLayout.ImagePath(root);
        pc.Create(root, FakePc.ServiceSid, FakePc.UserSid, new Dictionary<string, byte[]> { [SnowflakeLayout.MarkerName] = System.Text.Encoding.ASCII.GetBytes(SnowflakeLayout.Marker(SnowflakeProxy.ServiceName, DateTime.UtcNow, FakePc.ExeSha)) });
        pc.Limits[SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName)] = new SpeedLimit(Path.Join(root, SnowflakeLayout.ExeName), 5_000_000);
        pc.ParentFolderExists = true;
        SnowflakeRemove remove = new(pc, pc, pc, root, delay: (_, _) => Task.CompletedTask, limits: pc);

        string name = ElevatedPipe.NewName();
        NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, Ops(remove), SnowflakeRemove.OperationName, new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine(SnowflakeRemove.OperationName), limit.Token);   // any operation with several steps would do
        // The person closes the progress window as soon as the removal is under way: after the check, as the service is being removed.
        Assert.True(ElevatedMessage.TryReadProgress(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedProgress? check));
        Assert.True(ElevatedMessage.TryReadProgress(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedProgress? removing));
        Assert.Equal(2, removing!.Step);
        await server.DisposeAsync();

        Assert.Equal(ElevatedHost.Worked, await helper);
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Empty(pc.Limits);
        Assert.Null(pc.FolderRoot);
        Assert.False(pc.ParentFolderExists);
        Assert.NotNull(check);
    }
}
