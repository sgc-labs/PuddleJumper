// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>The sc.exe command lines a Snowflake proxy's service needs, how sc.exe's results are judged, and the service's reads.</summary>
public sealed class SnowflakeServiceCommandsTests
{
    [Fact]
    public void CreateMakesADemandStartLocalService()
    {
        string[] a = SnowflakeServiceCommands.Create("SgcSnowflake", "SGC Labs Snowflake proxy", "\"C:\\ProgramData\\SGC Labs\\Snowflake\\sgc-snowflake.exe\" -config \"C:\\ProgramData\\SGC Labs\\Snowflake\\snowflake.conf\"");
        Assert.Equal(["create", "SgcSnowflake", "binPath=", "\"C:\\ProgramData\\SGC Labs\\Snowflake\\sgc-snowflake.exe\" -config \"C:\\ProgramData\\SGC Labs\\Snowflake\\snowflake.conf\"", "DisplayName=", "SGC Labs Snowflake proxy", "type=", "own", "start=", "demand", "obj=", "NT AUTHORITY\\LocalService"], a);
    }

    [Fact]
    public void EachCommandIsExactlyWhatTheSetupToolRuns()
    {
        const string n = "SgcSnowflake";
        Assert.Equal(["sidtype", n, "unrestricted"], SnowflakeServiceCommands.SidType(n));
        Assert.Equal(["privs", n, "SeChangeNotifyPrivilege"], SnowflakeServiceCommands.Privs(n));
        Assert.Equal(["failure", n, "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/300000"], SnowflakeServiceCommands.FailureActions(n));
        Assert.Equal(["failureflag", n, "1"], SnowflakeServiceCommands.FailureFlag(n));
        Assert.Equal(["config", n, "start=", "delayed-auto"], SnowflakeServiceCommands.DelayedStart(n));
        Assert.Equal(["description", n, SnowflakeServiceCommands.Description], SnowflakeServiceCommands.Describe(n));
        Assert.Equal(["sdset", n, "D:(A;;GA;;;SY)"], SnowflakeServiceCommands.SdSet(n, "D:(A;;GA;;;SY)"));
        Assert.Equal(["start", n], SnowflakeServiceCommands.Start(n));
        Assert.Equal(["stop", n], SnowflakeServiceCommands.Stop(n));
        Assert.Equal(["delete", n], SnowflakeServiceCommands.Delete(n));
        Assert.Equal(["sdshow", n], SnowflakeServiceCommands.SdShow(n));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1Chappaai")]
    [InlineData("Sgc Snowflake")]
    [InlineData("Chappaai&calc")]
    [InlineData("Chappaai\"x")]
    [InlineData("..\\x")]
    [InlineData("SgcSnowflake\n")]
    public void NonPlainServiceNamesAreRefused(string name)
    {
        Assert.Throws<ArgumentException>(() => SnowflakeServiceCommands.Start(name));
        Assert.Throws<ArgumentException>(() => SnowflakeServiceCommands.Create(name, "x", "y"));
        Assert.Throws<ArgumentException>(() => SnowflakeServiceCommands.SdSet(name, "D:"));
    }

    [Fact]
    public async Task RealQueryexOfAMissingServicePrints1060NotMarkedDeleted()
    {
        ScResult r = await new ScExe().RunAsync(["queryex", "PjNoSuch" + Guid.NewGuid().ToString("N")], CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal(1060, r.ExitCode);
        Assert.True(r.Said(SnowflakeService.NotFound), r.Output);
        Assert.False(r.Said(SnowflakeService.MarkedForDeletion));
    }

    // ---- an sc.exe another program ended early: it chose the exit code, and sc.exe printed nothing

    [Fact]
    public void ASuccessThatPrintedNothingIsNotASuccess()
    {
        Assert.False(new ScResult(0, "").Ok);
        Assert.False(new ScResult(0, " \r\n").Ok);
        Assert.True(new ScResult(0, "[SC] ChangeServiceConfig SUCCESS\r\n").Ok);
    }

    [Theory]
    [InlineData(1060, "[SC] OpenService FAILED 1060:\r\n\r\nThe specified service does not exist as an installed service.\r\n\r\n", 1060, true)]
    [InlineData(1060, "[SC] EnumQueryServicesStatus:OpenService FAILED 1060:\r\n\r\n", 1060, true)]
    [InlineData(1060, "[SC] OpenService \u00C9CHEC 1060 :\r\n\r\n", 1060, true)]   // the words in another language, and a space before the colon
    [InlineData(1060, "[SC] OpenService FAILED 1060\u00A0:\r\n", 1060, true)]
    [InlineData(1060, "[SC] OpenService FAILED 1060\uFF1A\r\n", 1060, true)]
    [InlineData(1072, "[SC] DeleteService FAILED 1072:\r\n\r\nThe specified service has been marked for deletion.\r\n", 1072, true)]
    [InlineData(1060, "", 1060, false)]   // ended early: nothing printed
    [InlineData(1072, "", 1072, false)]
    [InlineData(1060, "[SC] OpenService FAILED 11060:\r\n", 1060, false)]
    [InlineData(1060, "[SC] OpenService FAILED 10601:\r\n", 1060, false)]
    [InlineData(1060, "        PID                : 1060\r\n", 1060, false)]   // the number, but not as sc.exe's failure
    [InlineData(1072, "[SC] OpenService FAILED 1060:\r\n", 1072, false)]   // printed one error, ended with another
    [InlineData(1060, "[SC] OpenService FAILED 1060:\r\n", 1072, false)]
    [InlineData(0, "[SC] DeleteService SUCCESS\r\n", 0, false)]
    public void AFailureNeedsTheExitCodeAndThePrintedNumber(int exitCode, string output, int asked, bool said) =>
        Assert.Equal(said, new ScResult(exitCode, output).Said(asked));

    [Theory]
    [InlineData("[SC] OpenService FAILEDx1060:\r\n", false)]   // an ASCII letter straight before the number: part of a word, not sc.exe's number
    [InlineData("[SC] OpenService \u5931\u65571060:\r\n", true)]   // a translated word in ideographs straight before it (they count as letters in .NET)
    [InlineData("[SC] OpenService FAILED \u00C91060:\r\n", true)]   // nor is any other letter outside ASCII refused
    [InlineData("[SC] OpenService FAILED \uFFFD1060:\r\n", false)]   // a character that could not be read is not known to be a space
    [InlineData("[SC] OpenService FAILED \uFF111060:\r\n", false)]   // a full-width digit straight before it is still a digit
    [InlineData("[SC] OpenService FAILED \u06611060:\r\n", false)]   // and so is an Arabic-Indic one
    [InlineData("1060:\r\n", true)]   // at the start of the text
    [InlineData("[SC] OpenService FAILED\r\n1060:\r\n", true)]   // at the start of a line
    [InlineData("[SC] OpenService FAILED (1060):\r\n", false)]
    [InlineData("[SC] OpenService FAILED -1060:\r\n", true)]
    public void NumberCountsAtLineStartOrAfterNoAsciiLetterOrDigit(string output, bool said) =>
        Assert.Equal(said, new ScResult(1060, output).Said(1060));

    [Theory]
    [InlineData("[SC] OpenService FAILED 1060:\r\n\r\nThe specified service does not exist as an installed service.\r\n", false)]   // ended with 0 after printing a failure
    [InlineData("  [SC] DeleteService FAILED 5 :\r\n", false)]
    [InlineData("[SC] ChangeServiceConfig2 SUCCESS\r\n", true)]   // a digit that is part of a word, and no colon after it
    [InlineData("SERVICE_NAME: SgcSnowflake\r\n        PID                : 1060\r\n        FLAGS              :\r\n", true)]   // numbers, but no [SC] failure line
    [InlineData("DISPLAY_NAME : Proxy 2: the second\r\n[SC] QueryServiceConfig SUCCESS\r\n", true)]   // a number before a colon on a line that is not sc.exe's own
    public void ExitZeroWithAPrintedFailureIsNotOk(string output, bool ok) =>
        Assert.Equal(ok, new ScResult(0, output).Ok);

    // ---- what sc.exe writes is in the PC's OEM code page, not UTF-8

    private static readonly string[] Letters = ["\u00C4", "\u0416", "\u0391", "\u30A2"];   // A-umlaut, Zhe, Alpha, katakana A: none is ASCII

    [Fact]
    public void ACodePage850NoBreakSpaceFailureIsRead()
    {
        byte[] bytes = [.. "[SC] OpenService FAILED 1060"u8, 0xFF, .. ":\r\n"u8];   // 0xFF is the no-break space in 850
        string text = ScExe.Decode(bytes, 850);
        Assert.Contains("1060\u00A0:", text, StringComparison.Ordinal);
        Assert.True(new ScResult(1060, text).Said(1060), text);
    }

    [Fact]
    public void ACodePage932FullWidthColonFailureIsRead()
    {
        byte[] bytes = [.. "[SC] OpenService "u8, 0x8E, 0xB8, 0x94, 0x73, .. " 1060"u8, 0x81, 0x46, .. "\r\n"u8];   // two kanji for "failed", then the full-width colon
        string text = ScExe.Decode(bytes, 932);
        Assert.Contains("\u5931\u6557 1060\uFF1A", text, StringComparison.Ordinal);
        Assert.True(new ScResult(1060, text).Said(1060), text);
    }

    [Fact]
    public async Task TheRealScExeIsReadInTheCodePageItWritesIn()
    {
        Encoding oem = ScExe.OutputEncoding(ScExe.OemCodePage);
        string? letter = Letters.FirstOrDefault(c => oem.GetString(oem.GetBytes(c)) == c);
        Assert.NotNull(letter);   // one of them is in every OEM code page these tests run on
        string name = "Pj" + letter + "NoSuch291";
        ScResult r = await new ScExe().RunAsync(["showsid", name], CancellationToken.None);
        Assert.Contains(name, r.Output, StringComparison.Ordinal);   // the name it was given, whatever word for "name" a translated sc.exe prints before it
    }

    [Fact]
    public async Task TheRealScExeSaysTwelveSixtyForAServiceThatDoesNotExistWhenAsked()
    {
        ScResult r = await new ScExe().RunAsync(["query", "NoSuchService_291"], CancellationToken.None);
        Assert.True(r.Said(1060), r.Output);
        Assert.False(r.Ok);
    }

    [Fact]
    public async Task AServiceWindowsWillNotDescribeIsNotAServiceThatIsGone()
    {
        FakePc pc = new() { ServiceState = "RUNNING", QueryRefused = 5 };   // access denied
        SnowflakeService service = new(pc, (_, _) => Task.CompletedTask);
        InvalidOperationException e = await Assert.ThrowsAsync<InvalidOperationException>(() => service.StateAsync("SgcSnowflake", CancellationToken.None));
        Assert.Contains("(Windows said 5)", e.Message, StringComparison.Ordinal);
        Assert.Equal(0, await service.ProcessIdAsync("SgcSnowflake", CancellationToken.None));
        Assert.Null(service.Config("SgcSnowflake"));   // as a failed sc qc was: a service that cannot be proved to be this proxy's
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => service.StopAsync("SgcSnowflake", CancellationToken.None));   // nor is it taken as stopped
        Assert.DoesNotContain("sc stop", pc.Log);
    }

    [Fact]
    public async Task AMissingServiceHasNoStateProcessOrConfig()
    {
        SnowflakeService service = new(new FakePc(), (_, _) => Task.CompletedTask);
        Assert.Null(await service.StateAsync("SgcSnowflake", CancellationToken.None));
        Assert.Equal(0, await service.ProcessIdAsync("SgcSnowflake", CancellationToken.None));
        Assert.Null(service.Config("SgcSnowflake"));
    }

    [Fact]
    public async Task StateAndPidAreReadWithoutScExe()
    {
        FakePc pc = new() { ServiceState = "RUNNING", Pid = 1234 };
        SnowflakeService service = new(pc, (_, _) => Task.CompletedTask);
        Assert.Equal("RUNNING", await service.StateAsync("SgcSnowflake", CancellationToken.None));
        Assert.Equal(1234, await service.ProcessIdAsync("SgcSnowflake", CancellationToken.None));
        pc.ServiceState = "PAUSED";
        Assert.Equal("PAUSED", await service.StateAsync("SgcSnowflake", CancellationToken.None));
        Assert.Contains("service status", pc.Log);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("sc ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("PAUSED", false, true, "PAUSED")]
    [InlineData("RUNNING", false, true, "PAUSED")]
    [InlineData("RUNNING", true, false, "STOPPED")]   // it would not pause: stopped, never left sharing
    [InlineData("START_PENDING", false, false, "STOPPED")]
    [InlineData("STOPPED", false, false, "STOPPED")]
    [InlineData(null, false, false, null)]
    public async Task AProxyThatWasPausedIsHeldPausedOrElseStopped(string? state, bool pauseNeverShows, bool paused, string? after)
    {
        FakePc pc = new() { ServiceState = state, PauseNeverShows = pauseNeverShows };
        if (state == "START_PENDING") { pc.Settling(state, 3, "RUNNING"); }   // Windows takes no stop before it runs
        SnowflakeService service = new(pc, (_, _) => Task.CompletedTask);
        Assert.Equal(paused, await service.HoldPausedAsync("SgcSnowflake", CancellationToken.None));
        Assert.Equal(after, pc.ServiceState);
    }

    [Fact]
    public async Task AStateWindowsDoesNotDocumentIsNotReadAsAnyState()
    {
        SnowflakeService service = new(new OneStatus(new ServiceStatus(9, 0)), (_, _) => Task.CompletedTask);
        InvalidOperationException e = await Assert.ThrowsAsync<InvalidOperationException>(() => service.StateAsync("SgcSnowflake", CancellationToken.None));
        Assert.Contains("state 9", e.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sgc Snowflake")]
    [InlineData("a\\b")]
    public async Task AServiceNameThatIsNotPlainIsNeverAskedAbout(string name)
    {
        FakePc pc = new() { ServiceState = "RUNNING" };
        SnowflakeService service = new(pc, (_, _) => Task.CompletedTask);
        _ = await Assert.ThrowsAsync<ArgumentException>(() => service.StateAsync(name, CancellationToken.None));
        _ = Assert.Throws<ArgumentException>(() => service.Config(name));
        Assert.Empty(pc.Log);
    }

    /// <summary>A service manager that gives one status and runs nothing.</summary>
    private sealed class OneStatus(ServiceStatus status) : IServiceManager
    {
        public Task<ScResult> RunAsync(IReadOnlyList<string> args, CancellationToken cancel) => throw new InvalidOperationException("nothing is run");

        public ServiceStatus? Status(string name) => status;

        public ServiceConfig? Config(string name) => null;
    }

    /// <summary>A program that keeps the person's stop pauses by itself as it starts, and refuses a pause sent meanwhile.</summary>
    [Fact]
    public async Task AProxyThatShowsPausedAMomentAfterAPauseWasRefusedIsNotAFailure()
    {
        FakePc pc = new() { ServiceState = "RUNNING", FailCommand = "pause" };
        SnowflakeService service = new(pc, Moment);
        await service.PauseAgainAsync("SgcSnowflake", CancellationToken.None);
        Assert.Contains("sc pause", pc.Log);
        Assert.Equal("PAUSED", pc.ServiceState);

        Task Moment(TimeSpan span, CancellationToken cancel)
        {
            pc.ServiceState = "PAUSED";
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData(SnowflakeService.MarkedForDeletion)]
    [InlineData(SnowflakeService.NotFound)]
    [InlineData(0)]
    public async Task ADeleteThatPrintedNothingIsNeverTakenAsDone(int exitCode)
    {
        FakePc pc = new() { ServiceState = "STOPPED", DeleteExitCode = exitCode, DeleteOutput = "" };
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => new SnowflakeService(pc, (_, _) => Task.CompletedTask).DeleteAsync("SgcSnowflake", CancellationToken.None));
    }

    [Fact]
    public async Task AHungServiceManagerFailsTheReadInTime()
    {
        // the helper's reads once went through sc.exe, which had a 15 s limit: Windows' own functions block, so a hung service manager would hold the
        // helper and its run lock for good. The read must fail in time (and the operation undo), and the read left running must not surface later.
        using Hung pc = new();
        SnowflakeService service = new(pc, (_, _) => Task.CompletedTask, TimeSpan.FromMilliseconds(100));
        TimeoutException state = await Assert.ThrowsAsync<TimeoutException>(() => service.StateAsync("SgcSnowflake", CancellationToken.None));
        Assert.Contains("did not answer", state.Message, StringComparison.Ordinal);
        _ = Assert.Throws<TimeoutException>(() => service.Config("SgcSnowflake"));
        Assert.Equal(0, await service.ProcessIdAsync("SgcSnowflake", CancellationToken.None));   // "Windows did not say", as before

        // a run cancelled while Windows has not answered is a cancel at once, not a 15 s wait ending as a failure
        using CancellationTokenSource cancelled = new();
        SnowflakeService slow = new(pc, (_, _) => Task.CompletedTask, TimeSpan.FromSeconds(30));
        cancelled.CancelAfter(TimeSpan.FromMilliseconds(100));
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        _ = Assert.ThrowsAny<OperationCanceledException>(() => slow.Config("SgcSnowflake", cancelled.Token));
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(10), took.Elapsed.ToString());

        int unobserved = 0;
        void Count(object? sender, UnobservedTaskExceptionEventArgs e) { if (e.Exception.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 1115 }) { _ = Interlocked.Increment(ref unobserved); } }
        TaskScheduler.UnobservedTaskException += Count;
        try
        {
            pc.Release();   // the late reads now fail
            await Task.Delay(200);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Assert.Equal(0, unobserved);
        }
        finally { TaskScheduler.UnobservedTaskException -= Count; }
    }

    /// <summary>A service manager whose reads block until released, then fail as Windows does while it shuts down (1115).</summary>
    private sealed class Hung : IServiceManager, IDisposable
    {
        private readonly ManualResetEventSlim _go = new();
        public void Release() => _go.Set();
        public void Dispose() { _go.Set(); _go.Dispose(); }
        public Task<ScResult> RunAsync(IReadOnlyList<string> args, CancellationToken cancel) => throw new InvalidOperationException("not used");
        public ServiceStatus? Status(string name) { _go.Wait(); throw new System.ComponentModel.Win32Exception(1115); }
        public ServiceConfig? Config(string name) { _go.Wait(); throw new System.ComponentModel.Win32Exception(1115); }
    }
}