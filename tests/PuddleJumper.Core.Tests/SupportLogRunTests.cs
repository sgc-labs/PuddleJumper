// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>The support log as the helper uses it: the runner, the host and the entry tell it what happened, and what they are given that is not in its vocabulary never gets in.</summary>
public sealed class SupportLogRunTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);   // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private static readonly DateTime At = new(2026, 12, 2, 10, 15, 0, DateTimeKind.Utc);

    /// <summary>Everything a log must never hold, in the places the helper meets free text: names, steps' sentences, exception messages.</summary>
    private static readonly string[] Hostile =
    [
        "alice", "DESKTOP-ALICE", "S-1-5-21", "1001", "192.168.1.5", "8080", "10.0.0.7", "2001:db8", "secret.txt", "hunter2", "Sgc-Core-Tests", "Users", "Windows\\", "C:\\",
    ];

    private const string HostileText = @"C:\Users\<you>\secret.txt of user alice as S-1-5-21-111-222-333-1001 on DESKTOP-ALICE at 192.168.1.5:8080 / 10.0.0.7 / 2001:db8::1 password hunter2";

    private sealed class Op(string name, IReadOnlyList<ElevatedStep> steps) : IElevatedOperation
    {
        public string Name => name;

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) => steps;
    }

    private static void AssertNothingHostile(string text)
    {
        foreach (string leaked in Hostile) { Assert.DoesNotContain(leaked, text, StringComparison.OrdinalIgnoreCase); }
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries)) { Assert.True(SupportLogFormat.TryParse(line, out _), line); }
    }

    /// <summary>The log with each line's time in milliseconds taken off, so what is left is the same on every run.</summary>
    private static string WithoutTimes(string log) => string.Join('\n', log.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l =>
        l.StartsWith("step ", StringComparison.Ordinal) || l.StartsWith("undo ", StringComparison.Ordinal) || l.StartsWith("end ", StringComparison.Ordinal) ? string.Join(' ', l.Split(' ')[..^1]) : l));

    private static ElevatedRequest Request(string op) => new(op, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D"));

    [Fact]
    public async Task AFailedRunLogsStepNamesFailureKindTimingAndUndos()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        Op op = new(SnowflakeSetup.OperationName,
        [
            new ElevatedStep("Checking your computer", _ => Task.CompletedTask, Checks: true),
            new ElevatedStep("Adding sharing to Windows", _ => Task.CompletedTask, _ => Task.CompletedTask),
            new ElevatedStep("Putting its files in their own folder", _ => throw new UnauthorizedAccessException(HostileText), _ => Task.CompletedTask),
            new ElevatedStep("Starting sharing", _ => Task.CompletedTask),
        ]);
        ElevatedResult r = await ElevatedRunner.RunAsync(op, Request(op.Name), _ => Task.CompletedTask, CancellationToken.None, log);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        string[] lines = store.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            "run 2026-12-02T10:15Z SnowflakeSetup\nbegin 1/4 CheckPc\nstep 1/4 CheckPc ok\nbegin 2/4 MakeService\nstep 2/4 MakeService ok\nbegin 3/4 MakeFolder\nstep 3/4 MakeFolder AccessDenied\nundo 3/4 MakeFolder ok\nundo 2/4 MakeService ok",
            WithoutTimes(store.Text));   // each step, undo and end line also ends in a time in milliseconds (a number, checked next)
        Assert.All(lines.Where(l => l.StartsWith("step ", StringComparison.Ordinal) || l.StartsWith("undo ", StringComparison.Ordinal)), l => Assert.True(long.TryParse(l[(l.LastIndexOf(' ') + 1)..], out long ms) && ms is >= 0 and < 60_000, l));
        Assert.DoesNotContain("StartProxy", store.Text, StringComparison.Ordinal);   // the step after the failure was never begun
        AssertNothingHostile(store.Text);
    }

    [Fact]
    public async Task AnUnknownStepIsLoggedAsUnnamed()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        Op op = new(@"C:\Users\<you>\op", [new ElevatedStep("Setting up S-1-5-21-111-222-333-1001 on DESKTOP-ALICE at 192.168.1.5:8080", _ => Task.CompletedTask)]);
        _ = await ElevatedRunner.RunAsync(op, Request("op"), _ => Task.CompletedTask, CancellationToken.None, log);
        Assert.Equal("run 2026-12-02T10:15Z Other\nbegin 1/1 Unnamed\nstep 1/1 Unnamed ok", WithoutTimes(store.Text));
        AssertNothingHostile(store.Text);
    }

    [Theory]
    [MemberData(nameof(HostileExceptions))]
    public async Task ExceptionsAreLoggedByKindOnly(Exception thrown, SupportError expected)
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        Op op = new("fake-op",
        [
            new ElevatedStep("Adding sharing to Windows", _ => throw thrown, _ => throw new IOException(HostileText)),
        ]);
        _ = await ElevatedRunner.RunAsync(op, Request("fake-op"), _ => Task.CompletedTask, CancellationToken.None, log);
        Assert.Contains($"step 1/1 MakeService {expected} ", store.Text, StringComparison.Ordinal);
        Assert.Contains("undo 1/1 MakeService InputOutput ", store.Text, StringComparison.Ordinal);   // an undo that fails is logged by kind too
        AssertNothingHostile(store.Text);
    }

    public static TheoryData<Exception, SupportError> HostileExceptions() => new()
    {
        { new IOException(HostileText), SupportError.InputOutput },
        { new FileNotFoundException(HostileText, @"C:\Users\<you>\secret.txt"), SupportError.NotFound },
        { new DirectoryNotFoundException(HostileText), SupportError.NotFound },
        { new UnauthorizedAccessException(HostileText), SupportError.AccessDenied },
        { new UnsafePathException(HostileText), SupportError.Unsafe },
        { new TimeoutException(HostileText), SupportError.TimedOut },
        { new ArgumentException(HostileText, "userSid"), SupportError.BadValue },
        { new FormatException(HostileText), SupportError.BadValue },
        { new InvalidOperationException(HostileText), SupportError.WrongState },
        { new System.ComponentModel.Win32Exception(5, HostileText), SupportError.Other },
        { new InvalidCastException(HostileText), SupportError.Other },
        { new AggregateException(HostileText, new IOException(HostileText)), SupportError.Other },
    };

    [Fact]
    public async Task AStopLogsCancelledAndSuccessLogsOk()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        using CancellationTokenSource stop = new();
        Op op = new("fake-op", [new ElevatedStep("Adding sharing to Windows", async c => { await stop.CancelAsync(); c.ThrowIfCancellationRequested(); }, _ => Task.CompletedTask)]);
        ElevatedResult r = await ElevatedRunner.RunAsync(op, Request("fake-op"), _ => Task.CompletedTask, stop.Token, log);
        Assert.Equal(ElevatedRunner.Stopped, r.Reason);
        Assert.Contains("step 1/1 MakeService Cancelled ", store.Text, StringComparison.Ordinal);

        MemoryStore ok = new();
        using SupportLogFile okLog = new(ok, () => At);
        _ = await ElevatedRunner.RunAsync(new Op("fake-op", [new ElevatedStep("Starting sharing", _ => Task.CompletedTask)]), Request("fake-op"), _ => Task.CompletedTask, CancellationToken.None, okLog);
        Assert.DoesNotContain("Other", ok.Text.Replace("run 2026-12-02T10:15Z Other", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("step 1/1 StartProxy ok ", ok.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunThatCannotBeLoggedIsRunAllTheSame()
    {
        MemoryStore store = new() { FailWrites = true };
        using SupportLogFile log = new(store, () => At);
        List<string> done = [];
        Op op = new("fake-op", [new ElevatedStep("Adding sharing to Windows", _ => { done.Add("do"); return Task.CompletedTask; })]);
        ElevatedResult r = await ElevatedRunner.RunAsync(op, Request("fake-op"), _ => Task.CompletedTask, CancellationToken.None, log);
        Assert.True(r.Done);
        Assert.Equal(["do"], done);
    }

    [Fact]
    public async Task EveryRealStepHasAVocabularyName()
    {
        // The plans of the real operations (putting sharing right on each of the PCs it may find), against in-memory PCs; a sentence changed or a step added without a name here fails this.
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        const string root = @"C:\ProgramData\SGC Labs\Snowflake";
        pc.Limits[SnowflakeProxy.SpeedLimitName("SgcSnowflake")] = new SpeedLimit(Path.Combine(root, SnowflakeLayout.ExeName), 5_000_000);
        IElevatedOperation[] real =
        [
            new SnowflakeSetup(pc, pc, pc, pc, pc, FakePc.ExeSha, root, "SgcSnowflake", delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc, limits: pc, geoIp: pc, blocks: blocks),
            new SnowflakeRemove(pc, pc, pc, root, "SgcSnowflake", (_, _) => Task.CompletedTask, limits: pc, blocks: blocks),
            new SnowflakeSettingsChange(pc, pc, pc, pc, pc, root, pc, "SgcSnowflake", (_, _) => Task.CompletedTask, limits: pc, logs: pc),
            new SnowflakeGeoIpUpdate(pc, pc, pc, pc, pc, pc, root, pc, "SgcSnowflake", (_, _) => Task.CompletedTask),
            new SnowflakeUpdate(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, root, "SgcSnowflake", (_, _) => Task.CompletedTask, blocks, limits: pc),   // with an earlier version's speed limit to move
            PutRight(new FakePc()),                                                                                        // no sharing
            PutRight(new FakePc { ServiceState = "STOPPED", ServiceRecord = RegistryServiceRecords.RecordValue }),         // a service whose folder is gone
            PutRight(new FakePc { ServiceState = "STOPPED", Folder = [], FolderRoot = root }),                             // sharing that is there
            PutRight(Ours(string.Empty)),                                                                                  // its settings gone, and the limit with them
            PutRight(Ours(SnowflakeConf.Write(SnowflakeSetup.StartingSettings with { MetricsPort = 23456, Enabled = false }).Replace("Capacity=10", "Capacity=ten", StringComparison.Ordinal))),   // damaged but for the limit, and switched off
        ];
        FakePc Ours(string settings) => new()
        {
            ServiceState = "STOPPED", ServiceRecord = RegistryServiceRecords.RecordValue, ImagePath = SnowflakeLayout.ImagePath(root), FolderRoot = root,
            Folder = new() { [SnowflakeLayout.MarkerName] = System.Text.Encoding.ASCII.GetBytes("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\n"), [SnowflakeLayout.ConfName] = System.Text.Encoding.ASCII.GetBytes(settings) },
        };
        SnowflakeInstall PutRight(FakePc on) => new(
            new SnowflakeSetup(on, on, on, on, on, FakePc.ExeSha, root, "SgcSnowflake", delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: on, limits: on, geoIp: on, blocks: blocks, records: on),
            new SnowflakeUpdate(on, on, on, on, on, FakePc.ExeSha, on, on, on, root, "SgcSnowflake", (_, _) => Task.CompletedTask, blocks, stop: on),
            on, on, on, on, on, on, root, "SgcSnowflake", on, (_, _) => Task.CompletedTask, () => false);
        Dictionary<string, JsonElement> setupArgs = new()
        {
            ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
            ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false), ["rateMbit"] = JsonSerializer.SerializeToElement(5),
        };
        Dictionary<string, JsonElement> settingsArgs = new()
        {
            ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(1), ["capDay"] = JsonSerializer.SerializeToElement(1),
            ["pauseOnBattery"] = JsonSerializer.SerializeToElement(true), ["enabled"] = JsonSerializer.SerializeToElement(true), ["rateMbit"] = JsonSerializer.SerializeToElement(5),
            ["keepLogs"] = JsonSerializer.SerializeToElement(false), ["deleteLogs"] = JsonSerializer.SerializeToElement(true),
        };
        HashSet<SupportStep> seen = [SupportStep.FindRelay, SupportStep.CopyRelaySettings, SupportStep.StopRelay, SupportStep.TurnOnRelayFigures, SupportStep.StartRelay];   // a Tor relay's five are another app's: no plan here has them
        foreach (IElevatedOperation op in real)
        {
            Assert.NotEqual(SupportOp.Other, SupportVocabulary.OpOf(op.Name));
            IReadOnlyList<ElevatedStep> steps = op.Plan(op.Name == SnowflakeSetup.OperationName ? setupArgs : op.Name == SnowflakeSettingsChange.OperationName ? settingsArgs : op.Name == SnowflakeInstall.OperationName ? [] : op.Name is SnowflakeUpdate.OperationName or SnowflakeGeoIpUpdate.OperationName ? new Dictionary<string, JsonElement> { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid) } : new Dictionary<string, JsonElement>());
            Assert.NotEmpty(steps);
            foreach (ElevatedStep step in steps)
            {
                SupportStep named = SupportVocabulary.StepOf(step.Say);
                Assert.True(named != SupportStep.Unnamed, $"\"{step.Say}\" of {op.Name} has no name in SupportStep");
                _ = seen.Add(named);
            }
        }
        // and no name is left over: every named step is one a real plan has, or one an earlier version wrote in a log that is still there (Remove sharing's first step, and the limit set-up made in Windows)
        Assert.Equal(Enum.GetValues<SupportStep>().Where(s => s is not (SupportStep.Unnamed or SupportStep.CheckRemovable or SupportStep.MakeSpeedLimit)).Order(), seen.Order());
        // the operations on the real allowlist are all named too
        foreach (string name in SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper").Keys) { Assert.NotEqual(SupportOp.Other, SupportVocabulary.OpOf(name)); }
        Assert.Equal(Enum.GetValues<SupportOp>().Count(o => o != SupportOp.Other), SupportVocabulary.KnownOperationNames.Count);
        await Task.CompletedTask;
    }

    [Fact]
    public void VocabularyRoundTripsKnownSentencesOnly()
    {
        foreach (string say in SupportVocabulary.KnownStepSentences)
        {
            Assert.True(ElevatedMessage.IsSentence(say));
            Assert.Equal(say, SupportVocabulary.SentenceOf(SupportVocabulary.StepOf(say)));
        }
        Assert.Equal(SupportStep.Unnamed, SupportVocabulary.StepOf(null));
        Assert.Equal(SupportStep.Unnamed, SupportVocabulary.StepOf("checking your computer"));   // exactly, not nearly
        Assert.Equal(string.Empty, SupportVocabulary.SentenceOf(SupportStep.Unnamed));
        Assert.Equal(SupportOp.Other, SupportVocabulary.OpOf(null));
        Assert.Equal(SupportOp.Other, SupportVocabulary.OpOf("Snowflake-Setup"));
        Assert.Equal(SupportError.None, SupportVocabulary.ErrorOf(null));
    }

    [Fact]
    public void EveryOutcomeTheRunnerCanGiveHasItsOwnOutcomeWord()
    {
        string[] reasons = [ElevatedRunner.NotUnderstood, ElevatedRunner.PutBack, ElevatedRunner.NotAllPutBack, ElevatedRunner.Stopped, ElevatedRunner.StoppedNotAllPutBack, ElevatedRunner.CouldNotGoAhead, ElevatedRunner.CouldNotFinish];
        SupportOutcome[] words = [.. reasons.Select(r => SupportVocabulary.OutcomeOf(new ElevatedResult(false, r, false)))];
        Assert.DoesNotContain(SupportOutcome.Other, words);
        Assert.Equal(reasons.Length, words.Distinct().Count());
        Assert.Equal(SupportOutcome.Worked, SupportVocabulary.OutcomeOf(new ElevatedResult(true, null, false)));
        Assert.Equal(SupportOutcome.Other, SupportVocabulary.OutcomeOf(new ElevatedResult(false, HostileText, false)));   // a sentence that is not one of these is never copied
    }

    // ---- the host ----

    private sealed class Pipe(string name, NamedPipeServerStream server) : IAsyncDisposable
    {
        public string Name => name;

        public NamedPipeServerStream Server => server;

        public ValueTask DisposeAsync() => server.DisposeAsync();
    }

    private static Pipe NewPipe()
    {
        string name = ElevatedPipe.NewName();
        return new Pipe(name, ElevatedPipe.CreateServer(name));
    }

    private static Dictionary<string, IElevatedOperation> Ops(bool fail = false) => new()
    {
        ["fake-op"] = new Op("fake-op",
        [
            new ElevatedStep("Adding sharing to Windows", _ => Task.CompletedTask, _ => Task.CompletedTask),
            new ElevatedStep("Starting sharing", _ => fail ? throw new InvalidOperationException(HostileText) : Task.CompletedTask),
        ]),
    };

    private static async Task<(int Exit, string Log)> HostRunAsync(Func<NamedPipeServerStream, CancellationToken, Task> app, bool fail = false, string? problem = null, string expectedOp = "fake-op", int helperWaitsMs = 30000)
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        await using Pipe pipe = NewPipe();
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(pipe.Name, Ops(fail), expectedOp, new AnyPeerRule(problem: problem), TimeSpan.FromMilliseconds(helperWaitsMs), limit.Token, log);   // long, so a slow build machine is not mistaken for a silent app; the silent-app test asks for a short one
        bool gone = false;
        try { await pipe.Server.WaitForConnectionAsync(limit.Token); }
        catch (IOException) { gone = true; }   // a helper that refuses the peer at once connects and goes before this looks: the pipe is closed, which is the refusal being tested
        if (!gone) { await app(pipe.Server, limit.Token); }
        int exit = await helper;
        return (exit, store.Text);
    }

    private static string RequestLine(string op = "fake-op", params (string Key, object Value)[] args) =>
        ElevatedMessage.ToLine(new ElevatedRequest(op, args.ToDictionary(a => a.Key, a => JsonSerializer.SerializeToElement(a.Value)), Guid.NewGuid().ToString("D")));

    private static async Task Drain(NamedPipeServerStream server, CancellationToken c)
    {
        while (await ElevatedPipe.ReadLineAsync(server, c) is { } line && !ElevatedMessage.TryReadResult(line, out _)) { }
    }

    [Fact]
    public async Task AWorkedRunEndsWithExitCodeZero()
    {
        (int exit, string log) = await HostRunAsync(async (s, c) => { await ElevatedPipe.WriteLineAsync(s, RequestLine(), c); await Drain(s, c); });
        Assert.Equal(ElevatedHost.Worked, exit);
        Assert.Equal("run 2026-12-02T10:15Z Other\nbegin 1/2 MakeService\nstep 1/2 MakeService ok\nbegin 2/2 StartProxy\nstep 2/2 StartProxy ok\nend Worked exit=0", WithoutTimes(log));
    }

    [Fact]
    public async Task AFailedRunEndsWithPutBackAndExitOne()
    {
        (int exit, string log) = await HostRunAsync(async (s, c) => { await ElevatedPipe.WriteLineAsync(s, RequestLine(), c); await Drain(s, c); }, fail: true);
        Assert.Equal(ElevatedHost.Failed, exit);
        Assert.Equal("run 2026-12-02T10:15Z Other\nbegin 1/2 MakeService\nstep 1/2 MakeService ok\nbegin 2/2 StartProxy\nstep 2/2 StartProxy WrongState\nundo 1/2 MakeService ok\nend PutBack exit=1", WithoutTimes(log));
        AssertNothingHostile(log);
    }

    [Fact]
    public async Task APipeNotMadeByTheAppIsLoggedAsSuchAndNothingElse()
    {
        (int exit, string log) = await HostRunAsync(async (s, c) =>
        {
            try { await ElevatedPipe.WriteLineAsync(s, RequestLine(), c); } catch (IOException) { /* the helper had already gone */ }
        }, problem: "Not the app: C:\\Users\\<you>\\evil.exe");
        Assert.Equal(ElevatedHost.Refused, exit);
        Assert.Equal("refused 2026-12-02T10:15Z NotTheApp\n", log);
    }

    [Fact]
    public async Task WrongOpAccountOrJsonIsLoggedOnlyAsNotUnderstood()
    {
        (int exit, string log) = await HostRunAsync(async (s, c) => { await ElevatedPipe.WriteLineAsync(s, RequestLine("fake-op", ("userSid", "S-1-5-21-111-222-333-1001")), c); _ = await ElevatedPipe.ReadLineAsync(s, c); });
        Assert.Equal(ElevatedHost.Refused, exit);
        Assert.Equal("refused 2026-12-02T10:15Z RequestNotUnderstood\n", log);
        (int exit2, string log2) = await HostRunAsync(async (s, c) => { await ElevatedPipe.WriteLineAsync(s, RequestLine("fake-op"), c); _ = await ElevatedPipe.ReadLineAsync(s, c); }, expectedOp: "other-op");
        Assert.Equal(ElevatedHost.Refused, exit2);
        Assert.Equal("refused 2026-12-02T10:15Z RequestNotUnderstood\n", log2);
        (int exit3, string log3) = await HostRunAsync(async (s, c) => { await ElevatedPipe.WriteLineAsync(s, "{ not json C:\\Users\\<you> }", c); _ = await ElevatedPipe.ReadLineAsync(s, c); });
        Assert.Equal(ElevatedHost.Refused, exit3);
        Assert.Equal("refused 2026-12-02T10:15Z RequestNotUnderstood\n", log3);
        AssertNothingHostile(log + log2 + log3);
    }

    [Fact]
    public async Task AnAppThatSendsNothingIsLoggedAsNoRequest()
    {
        (int exit, string log) = await HostRunAsync((s, c) => Task.Delay(TimeSpan.FromSeconds(3), c), helperWaitsMs: 600);   // silent past the 600 ms the helper gives it here
        Assert.Equal(ElevatedHost.Refused, exit);
        Assert.Equal("refused 2026-12-02T10:15Z NoRequest\n", log);
    }

    [Fact]
    public async Task NoOneListeningIsLogged()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        using CancellationTokenSource stop = new();
        await stop.CancelAsync();
        int exit = await ElevatedHost.RunAsync(ElevatedPipe.NewName(), Ops(), "fake-op", new AnyPeerRule(), TimeSpan.FromSeconds(1), stop.Token, log);
        Assert.Equal(ElevatedHost.Refused, exit);
        Assert.Equal("refused 2026-12-02T10:15Z NoOneListening\n", store.Text);
    }

    // ---- the entry ----

    private const string Folder = @"C:\Program Files\Fake";
    private static string Me => WindowsIdentity.GetCurrent().User!.Value;

    private sealed class Env(MemoryStore? store = null) : IElevatedEnvironment
    {
        public string? SelfPath { get; set; } = Folder + @"\Fake.Elevated.exe";

        public string? Problem { get; set; }

        public bool IsAdministrator { get; set; } = true;

        public string? UserSid { get; set; } = Me;

        public bool IsRealUser(string sid) => sid == Me;

        public IPipePeers Peers { get; } = new FakePeers(server: new ElevatedPeer(Me, Folder + @"\Fake.App.exe"));

        public List<string> OpenedFor { get; } = [];

        public SupportLogFile? Log { get; private set; }

        public string? CheckFolder(string path) => Problem;

        public void SetCurrentFolder(string folder)
        {
        }

        public ISupportLog OpenSupportLog(string folder)
        {
            OpenedFor.Add(folder);
            return Log = new SupportLogFile(store ?? new MemoryStore(), () => At);
        }
    }

    private static Func<string, IReadOnlyDictionary<string, IElevatedOperation>> Allowlist => _ => Ops();

    [Theory]
    [InlineData("bad-command-line")]
    [InlineData("no-path")]
    [InlineData("folder-others-can-change")]
    [InlineData("not-administrator")]
    public async Task FailingAFirstCheckOpensNoLog(string kind)
    {
        Env env = new();
        string[] args = ["--pipe", ElevatedPipe.NewName(), "--op", "fake-op"];
        switch (kind)
        {
            case "bad-command-line": args = ["--pipe", "x"]; break;
            case "no-path": env.SelfPath = null; break;
            case "folder-others-can-change": env.Problem = "Users can change it"; break;
            default: env.IsAdministrator = false; break;
        }
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync(args, Allowlist, "Fake.App.exe", env));
        Assert.Empty(env.OpenedFor);   // the log is opened only once the helper has shown it is where and what it must be
    }

    [Fact]
    public async Task AnAccountThatIsNotARealOneIsLoggedAndNothingMore()
    {
        MemoryStore store = new();
        Env env = new(store) { UserSid = "S-1-5-18" };
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync(["--pipe", ElevatedPipe.NewName(), "--op", "fake-op"], Allowlist, "Fake.App.exe", env));
        Assert.Equal([Folder], env.OpenedFor);   // opened in the helper's own folder, and no other
        Assert.Equal("refused 2026-12-02T10:15Z NotARealAccount\n", store.Text);
        Assert.DoesNotContain("S-1-5", store.Text, StringComparison.Ordinal);
        Assert.True(store.Disposed);
    }

    [Fact]
    public async Task OddRecordsAndSurprisesAreLoggedByKind()
    {
        MemoryStore odd = new();
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync(["--pipe", ElevatedPipe.NewName(), "--op", "fake-op"], _ => throw new InvalidOperationException(HostileText), "Fake.App.exe", new Env(odd)));
        Assert.Equal("refused 2026-12-02T10:15Z RecordsOdd\n", odd.Text);
        MemoryStore unforeseen = new();
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync(["--pipe", ElevatedPipe.NewName(), "--op", "fake-op"], _ => throw new DivideByZeroException(HostileText), "Fake.App.exe", new Env(unforeseen)));
        Assert.Equal("refused 2026-12-02T10:15Z Unexpected\n", unforeseen.Text);
        AssertNothingHostile(odd.Text + unforeseen.Text);
    }

    [Fact]
    public async Task APassingHelperLogsItsRunAndClosesTheLog()
    {
        MemoryStore store = new();
        Env env = new(store);
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(["--pipe", pipe, "--op", "fake-op"], Allowlist, "Fake.App.exe", env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op", ("userSid", Me)), limit.Token);
        await Drain(server, limit.Token);
        Assert.Equal(ElevatedHost.Worked, await helper);
        Assert.Equal("run 2026-12-02T10:15Z Other\nbegin 1/2 MakeService\nstep 1/2 MakeService ok\nbegin 2/2 StartProxy\nstep 2/2 StartProxy ok\nend Worked exit=0", WithoutTimes(store.Text));
        Assert.DoesNotContain(Me, store.Text, StringComparison.Ordinal);   // the person's own account number is nowhere in it
        Assert.True(store.Disposed);
    }

    [Fact]
    public async Task SupportLogOffOpensNoLogButStillWorks()
    {
        MemoryStore store = new();
        Env env = new(store);
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(["--pipe", pipe, "--op", "fake-op", "--support-log", "off"], Allowlist, "Fake.App.exe", env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op", ("userSid", Me)), limit.Token);
        await Drain(server, limit.Token);
        Assert.Equal(ElevatedHost.Worked, await helper);
        Assert.Empty(env.OpenedFor);   // not opened, so not made, not written and not read: a log from before is left as it was
        Assert.Equal(string.Empty, store.Text);
    }

    [Fact]
    public async Task SupportLogOffLogsNoRefusals()
    {
        MemoryStore store = new();
        Env env = new(store) { UserSid = "S-1-5-18" };
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync(["--pipe", ElevatedPipe.NewName(), "--op", "fake-op", "--support-log", "off"], Allowlist, "Fake.App.exe", env));
        Assert.Empty(env.OpenedFor);
        Assert.Equal(string.Empty, store.Text);
    }

    [Fact]
    public void RealEnvironmentOpensNoLogInAChangeableFolder()
    {
        using TestFolder temp = new();
        string folder = temp.MakeDirectory("helper");
        Assert.Same(NoSupportLog.Instance, new WindowsElevatedEnvironment().OpenSupportLog(folder));   // a folder the person can change: no log
        Assert.False(Directory.Exists(Path.Combine(folder, SupportLogStore.FolderName)));
    }
}
