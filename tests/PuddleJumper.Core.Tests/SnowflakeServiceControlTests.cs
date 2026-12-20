// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>Pause and Continue for the proxy's service. The real service is never touched: tests use a name that does not exist.</summary>
public sealed class SnowflakeServiceControlTests
{
    private const string NoSuchService = "ChappaaiNoSuchServiceForTests";

    [Theory]
    [InlineData(2, true, 60, true)]       // delayed automatic start, a minute after Windows started: Windows starts it shortly
    [InlineData(2, true, 299, true)]
    [InlineData(2, true, 300, false)]     // five minutes on: it is stopped
    [InlineData(2, false, 60, false)]     // automatic without the delay would be running already
    [InlineData(3, false, 60, false)]     // started by hand
    [InlineData(4, false, 60, false)]     // disabled
    [InlineData(2, true, -1, false)]
    public void OnlyADelayedStartJustAfterBootStartsSoon(int startCode, bool delayed, int secondsSinceBoot, bool soon)
    {
        Configured query = new(new ServiceConfig(@"C:\x.exe", startCode, delayed));
        Assert.Equal(soon, SnowflakeServiceControl.StartsByItselfSoon(query, "SgcSnowflake", TimeSpan.FromSeconds(secondsSinceBoot)));
    }

    [Fact]
    public void ItIsNotSoonWhenWindowsWillNotSayOrThereIsNoService()
    {
        Assert.False(SnowflakeServiceControl.StartsByItselfSoon(new Configured(null), "SgcSnowflake", TimeSpan.FromSeconds(30)));
        Assert.False(SnowflakeServiceControl.StartsByItselfSoon(new Configured(null, refuse: true), "SgcSnowflake", TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task AServiceManagerThatDoesNotAnswerIsNotSoon()
    {
        using ManualResetEventSlim hung = new();
        bool soon = await SnowflakeServiceControl.StartsByItselfSoonAsync(new Hung(hung), "SgcSnowflake", TimeSpan.FromSeconds(30), CancellationToken.None, TimeSpan.FromMilliseconds(100));
        hung.Set();
        Assert.False(soon);
    }

    private sealed class Hung(ManualResetEventSlim release) : IServiceQuery
    {
        public ServiceStatus? Status(string name) => throw new InvalidOperationException("only the settings are read");

        public ServiceConfig? Config(string name)
        {
            release.Wait(TimeSpan.FromSeconds(30));
            return new ServiceConfig(@"C:\x.exe", 2, true);
        }
    }

    private sealed class Configured(ServiceConfig? config, bool refuse = false) : IServiceQuery
    {
        public ServiceStatus? Status(string name) => throw new InvalidOperationException("only the settings are read");

        public ServiceConfig? Config(string name) => refuse ? throw new System.ComponentModel.Win32Exception(5) : config;
    }

    [Theory]
    [InlineData(0, ControlResult.Done)]
    [InlineData(1056, ControlResult.Done)]     // already running: what a start wanted
    [InlineData(5, ControlResult.NotAllowed)]
    [InlineData(1060, ControlResult.NotInstalled)]
    [InlineData(1062, ControlResult.NotRunning)]
    [InlineData(1052, ControlResult.Refused)]  // the service does not take that now, and trying again will not help
    [InlineData(1061, ControlResult.Failed)]   // it cannot take a request just now
    [InlineData(2, ControlResult.ProgramMissing)]   // StartService: the program the service runs is not there
    [InlineData(3, ControlResult.ProgramMissing)]   // nor its folder
    [InlineData(226, ControlResult.ProgramMissing)]   // ERROR_VIRUS_DELETED: an antivirus removed it
    [InlineData(225, ControlResult.ProgramBlocked)]   // ERROR_VIRUS_INFECTED: an antivirus would not let it run
    [InlineData(224, ControlResult.Failed)]   // its neighbours mean nothing of the kind
    [InlineData(227, ControlResult.Failed)]
    [InlineData(1, ControlResult.Failed)]
    [InlineData(-1, ControlResult.Failed)]
    public void WindowsErrorNumberIsTheResult(int exit, ControlResult expected)
    {
        Assert.Equal(expected, SnowflakeServiceControl.ResultOf(exit));
    }

    [Theory]
    [InlineData(ProxyState.Running, ControlAction.Pause)]
    [InlineData(ProxyState.Starting, ControlAction.Pause)]
    [InlineData(ProxyState.PausedByUser, ControlAction.Continue)]
    [InlineData(ProxyState.PausedOnBattery, ControlAction.None)]   // it continues by itself; the person did not pause it
    [InlineData(ProxyState.PausedOnMetered, ControlAction.None)]   // the same: it continues by itself a minute after the connection is not metered
    [InlineData(ProxyState.PausedByCap, ControlAction.None)]
    [InlineData(ProxyState.Off, ControlAction.SwitchOn)]   // the summary says "Press Switch on": the button is there
    [InlineData(ProxyState.Error, ControlAction.SaveRecord)]   // a problem always has a button: the record to give to whoever helps
    [InlineData(ProxyState.Unknown, ControlAction.GetUpdate)]   // "Needs an update": the download page has the newer version
    [InlineData((ProxyState)99, ControlAction.GetUpdate)]
    public void TheActionOfferedFollowsTheState(ProxyState state, ControlAction expected)
    {
        Assert.Equal(expected, SnowflakeServiceControl.ActionFor(new SnowflakeReading { State = state }));
    }

    [Fact]
    public void EveryProblemTheProxyReportsOffersAButton()
    {
        // DESIGN_SYSTEM section 12: a problem has a button that fixes it or says what to do
        foreach (ProxyState state in Enum.GetValues<ProxyState>().Append((ProxyState)99))
        {
            SnowflakeReading reading = new() { State = state };
            if (SnowflakeSummary.Of(reading).Level != SummaryLevel.Problem) { continue; }
            Assert.NotEqual(ControlAction.None, SnowflakeServiceControl.ActionFor(reading));
        }
    }

    [Fact]
    public void WithNoAnswerStartIsOffered()
    {
        Assert.Equal(ControlAction.Start, SnowflakeServiceControl.ActionFor(null));
    }

    [Fact]
    public void EveryResultButDoneHasASentence()
    {
        Assert.Equal(string.Empty, SnowflakeServiceControl.Sentence(ControlResult.Done));
        foreach (ControlResult r in Enum.GetValues<ControlResult>().Where(r => r != ControlResult.Done))
        {
            Assert.NotEmpty(SnowflakeServiceControl.Sentence(r));
        }
    }

    [Fact]
    public void AnAccountThatMayNotGetsAWayForwardNotAMystery()
    {
        // only the account that ran Set up is given the right (SnowflakeSetup's GrantUser), so a second Windows account on the PC sees this
        Assert.Equal("Use the Windows account that first started sharing.", SnowflakeServiceControl.Sentence(ControlResult.NotAllowed));
    }

    [Fact]
    public void SentencesMatchTheDesignAndNeverSayProxy()
    {
        // docs\design\puddle-jumper-design.md, 11.7: each is one line, in the words of the person ("sharing"), never "the proxy"
        Assert.Equal("Sharing has not been started on this PC.", SnowflakeServiceControl.Sentence(ControlResult.NotInstalled));
        Assert.Equal("Sharing is not running right now.", SnowflakeServiceControl.Sentence(ControlResult.NotRunning));
        // a refusal says what did not happen and what to do (#253)
        Assert.Equal("Sharing was not paused. Try again shortly.", SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Pause));
        Assert.Equal("Sharing did not start. Try again shortly.", SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Continue));
        Assert.Equal("Sharing is switched off in Windows. Remove sharing in Settings, then start sharing again.", SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Start));
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), SnowflakeServiceControl.Sentence(ControlResult.Refused));   // nothing pressed: no guess at what did not happen
        Assert.Equal("Windows did not take that, so try again.", SnowflakeServiceControl.Sentence(ControlResult.Failed));
        foreach (ControlResult r in Enum.GetValues<ControlResult>())
        {
            foreach (ControlAction a in Enum.GetValues<ControlAction>())
            {
                Assert.DoesNotContain("proxy", SnowflakeServiceControl.Sentence(r, a), StringComparison.OrdinalIgnoreCase);
                // it takes the place of the window's line, which aims for eight words; the refused start says what to do in full, as clear beats short there (it wraps to a second line)
                int most = SnowflakeServiceControl.Sentence(r, a) == SnowflakeServiceControl.SwitchedOffInWindows ? 15 : 8;
                Assert.InRange(SnowflakeServiceControl.Sentence(r, a).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 0, most);
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a&b")]
    [InlineData("a\"b")]
    [InlineData("..\\x")]
    [InlineData("a\nb")]
    public async Task ANameThatIsNotAServiceNameNeverReachesWindows(string name)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => SnowflakeServiceControl.StartAsync(name));
        await Assert.ThrowsAsync<ArgumentException>(() => SnowflakeServiceControl.PauseAsync(name));
        await Assert.ThrowsAsync<ArgumentException>(() => SnowflakeServiceControl.ContinueAsync(name));
    }

    [Fact]
    public async Task AServiceThatDoesNotExistIsNotInstalled()
    {
        Assert.Equal(ControlResult.NotInstalled, await SnowflakeServiceControl.StartAsync(NoSuchService));
        Assert.Equal(ControlResult.NotInstalled, await SnowflakeServiceControl.PauseAsync(NoSuchService));
        Assert.Equal(ControlResult.NotInstalled, await SnowflakeServiceControl.ContinueAsync(NoSuchService));
    }

    [Fact]
    public async Task ACancelBeforeTheCallIsTheCallersToSee()
    {
        using CancellationTokenSource gone = new();
        await gone.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SnowflakeServiceControl.StartAsync(NoSuchService, gone.Token));
    }

    [Fact]
    public void SourceUsesServiceControlSendNotProcessOrScExe()
    {
        // the same service functions the status check uses, judged by Windows' error number; no child process
        string source = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.Core", "SnowflakeServiceControl.cs"));
        Assert.DoesNotContain("Process", source, StringComparison.Ordinal);
        Assert.DoesNotContain("sc.exe", source, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ServiceControlCalls.Send", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, ControlResult.NotRunning)]   // SERVICE_STOPPED: the only number that counts as stopped
    [InlineData(2, ControlResult.Changing)]     // starting: not stopped, so the grace stays, and not yet on
    [InlineData(3, ControlResult.Changing)]     // stopping: no longer up
    [InlineData(4, ControlResult.Done)]
    [InlineData(5, ControlResult.Changing)]
    [InlineData(6, ControlResult.Changing)]
    [InlineData(7, ControlResult.Paused)]       // SERVICE_PAUSED: a person paused it
    [InlineData(0, ControlResult.Changing)]     // a number Windows does not document is neither "stopped" nor on
    [InlineData(99, ControlResult.Changing)]
    public async Task OnlyStateOneIsStopped(int state, ControlResult expected)
    {
        Answers query = new(new ServiceStatus(state, 0));
        Assert.Equal(expected, await SnowflakeServiceControl.ProbeAsync(query, "SgcSnowflake", CancellationToken.None));
        Assert.Equal(["SgcSnowflake"], query.Asked);
    }

    [Fact]
    public async Task ProbeIsDoneWhenRunningAndNotInstalledWhenMissing()
    {
        Assert.Equal(ControlResult.Done, await SnowflakeServiceControl.ProbeAsync("EventLog"));   // Windows' own event log service is always up
        Assert.Equal(ControlResult.NotInstalled, await SnowflakeServiceControl.ProbeAsync(NoSuchService));
    }

    [Theory]
    [InlineData(5, ControlResult.NotAllowed)]      // ERROR_ACCESS_DENIED: this account may not look
    [InlineData(1115, ControlResult.Failed)]       // ERROR_SHUTDOWN_IN_PROGRESS
    [InlineData(6, ControlResult.Failed)]
    public async Task AProbeWindowsRefusesIsNotAllowedOrFailedNeverNotInstalled(int error, ControlResult expected)
    {
        Assert.Equal(expected, await SnowflakeServiceControl.ProbeAsync(new Answers(error), "SgcSnowflake", CancellationToken.None));
    }

    [Fact]
    public async Task AServiceThatIsNotThereIsNotInstalledForAProbe()
    {
        Assert.Equal(ControlResult.NotInstalled, await SnowflakeServiceControl.ProbeAsync(new Answers(null), "SgcSnowflake", CancellationToken.None));
    }

    [Theory]
    [InlineData(ControlResult.Done)]
    [InlineData(ControlResult.Paused)]
    [InlineData(ControlResult.NotRunning)]
    [InlineData(ControlResult.Changing)]
    public void RefusedSettingsMeanSetUpByAnotherAccount(ControlResult probed)
    {
        Assert.Equal(ControlResult.SetUpByAnother, SnowflakeServiceControl.ForThisAccount(probed, () => true));
        Assert.Equal(probed, SnowflakeServiceControl.ForThisAccount(probed, () => false));
    }

    [Theory]
    [InlineData(ControlResult.NotInstalled)]
    [InlineData(ControlResult.NotAllowed)]
    [InlineData(ControlResult.Failed)]
    public void AProbeThatFoundNoServiceNeverLooksAtTheSettings(ControlResult probed)
    {
        Assert.Equal(probed, SnowflakeServiceControl.ForThisAccount(probed, () => throw new InvalidOperationException("the settings were looked at")));
    }
    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a&b")]
    public async Task AProbeNeverAsksAboutANameThatIsNotAServiceName(string name)
    {
        Answers query = new(new ServiceStatus(4, 0));
        await Assert.ThrowsAsync<ArgumentException>(() => SnowflakeServiceControl.ProbeAsync(query, name, CancellationToken.None));
        Assert.Empty(query.Asked);
    }

    /// <summary>A service query that gives one answer, or refuses with one Windows error, and notes each name it was asked about.</summary>
    private sealed class Answers : IServiceQuery
    {
        private readonly ServiceStatus? _status;
        private readonly int _error;

        public Answers(ServiceStatus? status) => _status = status;

        public Answers(int error) => _error = error;

        public List<string> Asked { get; } = [];

        public ServiceStatus? Status(string name)
        {
            lock (Asked) { Asked.Add(name); }
            return _error != 0 ? throw new System.ComponentModel.Win32Exception(_error) : _status;
        }

        public ServiceConfig? Config(string name) => throw new InvalidOperationException("a probe reads the state only");
    }

    [Fact]
    public async Task ALateAnswerFailsTheProbeAndIsNeverUnobserved()
    {
        // The app counts an unobserved task exception as an unexpected error and shows the tray notice. A read that is still blocked when the time
        // limit passes, and is then refused (for example 1115 while Windows shuts down), must not end that way.
        string marker = $"late refusal {Guid.NewGuid():N}";
        bool unobserved = false;
        void Seen(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            if (e.Exception.Flatten().InnerExceptions.Any(x => x.Message == marker)) { unobserved = true; }
        }

        TaskScheduler.UnobservedTaskException += Seen;
        try
        {
            using Stuck query = new(marker);
            Assert.Equal(ControlResult.Failed, await SnowflakeServiceControl.ProbeAsync(query, "SgcSnowflake", CancellationToken.None, TimeSpan.FromMilliseconds(100)));
            Assert.Equal(ControlResult.Failed, await SnowflakeServiceControl.ProbeAsync(query, "SgcSnowflake", CancellationToken.None, TimeSpan.FromMilliseconds(100)));
            Assert.Equal(1, query.Asked);   // the first read is still blocked, so the second probe waits on it and does not block one more thread

            query.Release.Set();
            await query.Refused.Task.WaitAsync(TimeSpan.FromSeconds(10));
            DateTime until = DateTime.UtcNow.AddSeconds(10);
            while (query.Asked < 2 && DateTime.UtcNow < until)
            {
                Assert.Equal(ControlResult.Failed, await SnowflakeServiceControl.ProbeAsync(query, "SgcSnowflake", CancellationToken.None, TimeSpan.FromSeconds(10)));
                await Task.Delay(20);
            }

            Assert.Equal(2, query.Asked);   // once the late read has ended, the next probe asks again
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.False(unobserved);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Seen;
        }
    }

    [Fact]
    public async Task TwoProbesAtOnceShareOneReadAndNeitherFailsEarly()
    {
        // the tray and the window ask on their own: while Windows has not answered, the second waits on the first one's read for the rest of the
        // limit, and neither gives up before it
        using Stuck query = new($"shared read {Guid.NewGuid():N}");
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        Task<ControlResult> first = SnowflakeServiceControl.ProbeAsync(query, "SgcSnowflake", CancellationToken.None, TimeSpan.FromMilliseconds(400));
        Task<ControlResult> second = SnowflakeServiceControl.ProbeAsync(query, "SgcSnowflake", CancellationToken.None, TimeSpan.FromMilliseconds(400));
        Assert.Equal([ControlResult.Failed, ControlResult.Failed], await Task.WhenAll(first, second));
        Assert.True(took.Elapsed >= TimeSpan.FromMilliseconds(300), took.Elapsed.ToString());
        Assert.Equal(1, query.Asked);
        query.Release.Set();
        await query.Refused.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>A service query that blocks until released, then refuses with ERROR_SHUTDOWN_IN_PROGRESS.</summary>
    private sealed class Stuck(string marker) : IServiceQuery, IDisposable
    {
        private int _asked;

        public ManualResetEventSlim Release { get; } = new();

        public TaskCompletionSource Refused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Asked => Volatile.Read(ref _asked);

        public ServiceStatus? Status(string name)
        {
            _ = Interlocked.Increment(ref _asked);
            Release.Wait();
            _ = Refused.TrySetResult();
            throw new System.ComponentModel.Win32Exception(1115, marker);
        }

        public ServiceConfig? Config(string name) => throw new InvalidOperationException("a probe reads the state only");

        public void Dispose() => Release.Dispose();
    }

    [Fact]
    public async Task ACancelTheCallerAskedForIsSeen()
    {
        using CancellationTokenSource cancel = new();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SnowflakeServiceControl.PauseAsync(NoSuchService, cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SnowflakeServiceControl.ProbeAsync(NoSuchService, cancel.Token));
    }
}
