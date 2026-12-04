// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>Pause and Continue for the proxy's service (issue #169). The real service is never touched: tests use a name that does not exist.</summary>
public sealed class SnowflakeServiceControlTests
{
    private const string NoSuchService = "MidwayNoSuchServiceForTests";

    [Theory]
    [InlineData(0, ControlResult.Done)]
    [InlineData(1056, ControlResult.Done)]     // already running: what a start wanted
    [InlineData(5, ControlResult.NotAllowed)]
    [InlineData(1060, ControlResult.NotInstalled)]
    [InlineData(1062, ControlResult.NotRunning)]
    [InlineData(1052, ControlResult.Refused)]  // the service does not take that now, and trying again will not help
    [InlineData(1061, ControlResult.Failed)]   // it cannot take a request just now
    [InlineData(1, ControlResult.Failed)]
    [InlineData(-1, ControlResult.Failed)]
    public void ScsExitCodeIsTheResult(int exit, ControlResult expected)
    {
        Assert.Equal(expected, SnowflakeServiceControl.ResultOf(exit));
    }

    [Theory]
    [InlineData(ProxyState.Running, ControlAction.Pause)]
    [InlineData(ProxyState.Starting, ControlAction.Pause)]
    [InlineData(ProxyState.PausedByUser, ControlAction.Continue)]
    [InlineData(ProxyState.PausedOnBattery, ControlAction.None)]   // it continues by itself; the person did not pause it
    [InlineData(ProxyState.PausedByCap, ControlAction.None)]
    [InlineData(ProxyState.Off, ControlAction.SwitchOn)]   // the summary says "Press Switch on": the button is there
    [InlineData(ProxyState.Error, ControlAction.None)]
    [InlineData(ProxyState.Unknown, ControlAction.None)]
    public void TheActionOfferedFollowsTheState(ProxyState state, ControlAction expected)
    {
        Assert.Equal(expected, SnowflakeServiceControl.ActionFor(new SnowflakeReading { State = state }));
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
        Assert.Equal("Use the Windows account that set up sharing.", SnowflakeServiceControl.Sentence(ControlResult.NotAllowed));
    }

    [Fact]
    public void TheSentencesAreTheOnesTheDesignGivesAndNoneSaysTheProxy()
    {
        // docs\design\puddle-jumper-design.md, 11.7: each is one line, in the words of the person ("sharing"), never "the proxy"
        Assert.Equal("Sharing is not set up yet.", SnowflakeServiceControl.Sentence(ControlResult.NotInstalled));
        Assert.Equal("Sharing is not running right now.", SnowflakeServiceControl.Sentence(ControlResult.NotRunning));
        Assert.Equal("Sharing cannot do that in its current state.", SnowflakeServiceControl.Sentence(ControlResult.Refused));
        Assert.Equal("Windows did not take that. Try again.", SnowflakeServiceControl.Sentence(ControlResult.Failed));
        foreach (ControlResult r in Enum.GetValues<ControlResult>())
        {
            Assert.DoesNotContain("proxy", SnowflakeServiceControl.Sentence(r), StringComparison.OrdinalIgnoreCase);
            Assert.InRange(SnowflakeServiceControl.Sentence(r).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 0, 8);   // it takes the place of the window's line, which is eight words at most
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a&b")]
    [InlineData("a\"b")]
    [InlineData("..\\x")]
    [InlineData("a\nb")]
    public async Task ANameThatIsNotAServiceNameNeverReachesScExe(string name)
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

    [Theory]
    [InlineData("SERVICE_NAME: MidwaySnowflake\r\n        TYPE               : 10  WIN32_OWN_PROCESS\r\n        STATE              : 1  STOPPED\r\n        WIN32_EXIT_CODE    : 0  (0x0)\r\n", true)]
    [InlineData("SERVICE_NAME: MidwaySnowflake\r\n        TYPE               : 10  WIN32_OWN_PROCESS\r\n        STATE              : 4  RUNNING\r\n                                (STOPPABLE, PAUSABLE, ACCEPTS_SHUTDOWN)\r\n", false)]
    [InlineData("        STATE              : 2  START_PENDING\r\n", false)]    // starting: not stopped, so the grace stays
    [InlineData("        STATE              : 3  STOP_PENDING\r\n", false)]
    [InlineData("        STATE              : 7  PAUSED\r\n", false)]
    [InlineData("", false)]                                                       // nothing readable is not "stopped"
    [InlineData("something else entirely", false)]
    public void OnlyStateOneIsStopped(string output, bool stopped)
    {
        Assert.Equal(stopped, SnowflakeServiceControl.IsStopped(output));
    }

    [Fact]
    public async Task AServiceThatIsUpIsDoneForAProbeAndOneThatIsNotThereIsNotInstalled()
    {
        Assert.Equal(ControlResult.Done, await SnowflakeServiceControl.ProbeAsync("EventLog"));   // Windows' own event log service is always up
        Assert.Equal(ControlResult.NotInstalled, await SnowflakeServiceControl.ProbeAsync(NoSuchService));
    }

    private const string StoppedOutput = "SERVICE_NAME: MidwaySnowflake\r\n        TYPE               : 10  WIN32_OWN_PROCESS\r\n        STATE              : 1  STOPPED\r\n        WIN32_EXIT_CODE    : 0  (0x0)\r\n";

    private static Func<string, string, CancellationToken, Task<(ControlResult Result, string Output)>> Prints(int exitCode, string output, List<string>? asked = null) =>
        (verb, service, _) =>
        {
            asked?.Add(verb + " " + service);
            return Task.FromResult((SnowflakeServiceControl.ResultOf(exitCode), output));
        };

    [Theory]
    [InlineData(0, StoppedOutput, ControlResult.NotRunning)]                                                    // sc query succeeds for a stopped service: only what it prints says so
    [InlineData(0, "        STATE              : 4  RUNNING\r\n", ControlResult.Done)]
    [InlineData(0, "        STATE              : 2  START_PENDING\r\n", ControlResult.Done)]                   // starting: not stopped
    [InlineData(0, "", ControlResult.Done)]                                                                     // unreadable output is not "stopped"
    [InlineData(1060, "", ControlResult.NotInstalled)]
    [InlineData(1060, StoppedOutput, ControlResult.NotInstalled)]                                               // only a successful query can turn into NotRunning
    [InlineData(5, "", ControlResult.NotAllowed)]
    public async Task AProbeTurnsWhatScPrintsIntoWhatWindowsSaysAboutTheService(int exitCode, string output, ControlResult expected)
    {
        List<string> asked = [];
        Assert.Equal(expected, await SnowflakeServiceControl.ProbeAsync(Prints(exitCode, output, asked), "MidwaySnowflake", CancellationToken.None));
        Assert.Equal(["query MidwaySnowflake"], asked);
    }

    [Fact]
    public async Task ACancelTheCallerAskedForIsSeen()
    {
        using CancellationTokenSource cancel = new();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SnowflakeServiceControl.PauseAsync(NoSuchService, cancel.Token));
    }
}
