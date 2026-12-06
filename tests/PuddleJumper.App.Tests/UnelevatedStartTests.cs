// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Issue #73: a program started with the installer's full administrator token starts itself again as the person and ends; when it cannot,
/// it carries on and says so once. The decision and the flow around the shell call are tested with fakes: no test starts a process.
/// </summary>
public sealed class UnelevatedStartTests
{
    private const int Default = 1, Full = 2, Limited = 3;

    private sealed class FakeStarter : IUnelevatedStarter
    {
        public readonly List<(string Program, string Arguments, string Folder)> Started = [];
        public bool Result = true;
        public Exception? Throws;

        public bool TryStart(string program, string arguments, string workingDirectory)
        {
            Started.Add((program, arguments, workingDirectory));
            if (Throws is not null) { throw Throws; }
            return Result;
        }
    }

    private static Exception NoDesktop() => Marshal.GetExceptionForHR(unchecked((int)0x80004005))!;   // E_FAIL: a COMException, made the way the runtime makes it

    [Theory]
    [InlineData(Full, true, false, "Restart")]            // the installer's Finish page from an elevated prompt (measured in a VM)
    [InlineData(Full, true, true, "CarryOnAndSay")]       // restarted once and still elevated (Explorer itself is elevated): never again
    [InlineData(Default, true, false, "CarryOnAndSay")]   // UAC off or the built-in Administrator: nothing to restart into
    [InlineData(Default, true, true, "CarryOnAndSay")]
    [InlineData(Default, false, false, "CarryOn")]        // a standard account: how the program is meant to run
    [InlineData(Limited, false, false, "CarryOn")]        // an administrator's own, limited half: the Start menu
    [InlineData(Limited, false, true, "CarryOn")]
    [InlineData(Full, false, false, "CarryOn")]           // not elevated is never a reason to restart
    [InlineData(Limited, true, false, "CarryOn")]         // cannot be: a limited token is not elevated
    public void DecisionFollowsTheTypeTheFlagAndTheMarker(int type, bool elevated, bool marker, string expected) =>
        Assert.Equal(expected, UnelevatedStart.Decide(type, elevated, marker).ToString());

    [Fact]
    public void AnElevatedStartRestartsTheProgramWithTheSameArgumentsAndTheMarkerAndEnds()
    {
        FakeStarter starter = new();
        string program = Path.Combine(Path.GetTempPath(), "PuddleJumper", "current", "PuddleJumper.App.exe");

        StartOutcome outcome = UnelevatedStart.Resolve(["--tray"], new TokenFacts(Full, true), starter, program);

        Assert.Equal(StartOutcome.Ended, outcome);
        (string Program, string Arguments, string Folder) call = Assert.Single(starter.Started);
        Assert.Equal(program, call.Program);
        Assert.Equal("--tray --restarted-unelevated", call.Arguments);
        Assert.Equal(Path.GetDirectoryName(program), call.Folder);
    }

    [Fact]
    public void AStartWithNoArgumentsGetsOnlyTheMarker()
    {
        FakeStarter starter = new();
        _ = UnelevatedStart.Resolve([], new TokenFacts(Full, true), starter, Path.Combine(Path.GetTempPath(), "p.exe"));
        Assert.Equal("--restarted-unelevated", Assert.Single(starter.Started).Arguments);
    }

    [Fact]
    public void ARestartedCopyThatIsStillElevatedDoesNotRestartAgainAndSaysSo()
    {
        FakeStarter starter = new();
        StartOutcome outcome = UnelevatedStart.Resolve(["--tray", "--Restarted-Unelevated"], new TokenFacts(Full, true), starter, Path.Combine(Path.GetTempPath(), "p.exe"));
        Assert.Equal(StartOutcome.CarryOnAndSay, outcome);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public void ARestartThatFailsOrThrowsCarriesOnAndSaysSo()
    {
        string program = Path.Combine(Path.GetTempPath(), "p.exe");
        FakeStarter refused = new() { Result = false };
        Assert.Equal(StartOutcome.CarryOnAndSay, UnelevatedStart.Resolve([], new TokenFacts(Full, true), refused, program));
        Assert.Single(refused.Started);

        foreach (Exception fault in new Exception[] { NoDesktop(), new Win32Exception(5), new InvalidCastException(), new System.Reflection.TargetInvocationException(NoDesktop()), new IOException() })
        {
            FakeStarter broken = new() { Throws = fault };
            Assert.Equal(StartOutcome.CarryOnAndSay, UnelevatedStart.Resolve([], new TokenFacts(Full, true), broken, program));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("PuddleJumper.App.exe")]   // not a full path: never started by a guess
    public void WithNoFullPathToStartThereIsNoRestartAndTheNoteIsSaid(string program)
    {
        FakeStarter starter = new();
        Assert.Equal(StartOutcome.CarryOnAndSay, UnelevatedStart.Resolve([], new TokenFacts(Full, true), starter, program));
        Assert.Empty(starter.Started);
    }

    [Fact]
    public void AStartThePersonMadeIsLeftAloneAndATokenThatCannotBeReadChangesNothing()
    {
        FakeStarter starter = new();
        string program = Path.Combine(Path.GetTempPath(), "p.exe");
        Assert.Equal(StartOutcome.CarryOn, UnelevatedStart.Resolve(["--tray"], new TokenFacts(Limited, false), starter, program));
        Assert.Equal(StartOutcome.CarryOn, UnelevatedStart.Resolve(["--tray"], new TokenFacts(Default, false), starter, program));
        Assert.Equal(StartOutcome.CarryOn, UnelevatedStart.Resolve(["--tray"], null, starter, program));
        Assert.Equal(StartOutcome.CarryOnAndSay, UnelevatedStart.Resolve([], new TokenFacts(Default, true), starter, program));
        Assert.Empty(starter.Started);
    }

    [Theory]
    [InlineData("--tray", "--tray")]
    [InlineData("a b", "\"a b\"")]
    [InlineData("", "\"\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData("C:\\a b\\", "\"C:\\a b\\\\\"")]
    [InlineData("C:\\ab\\c", "C:\\ab\\c")]
    public void ArgumentsAreQuotedTheWayWindowsReadsThemBack(string arg, string expected) =>
        Assert.Equal(expected, UnelevatedStart.CommandLine([arg]));

    [Fact]
    public void TheNoteIsOnePlainSentencePairThatNamesTheStartMenu()
    {
        Assert.Contains("administrator rights", UnelevatedStart.RunningElevatedNote, StringComparison.Ordinal);
        Assert.Contains("Start menu", UnelevatedStart.RunningElevatedNote, StringComparison.Ordinal);
        Assert.DoesNotContain("gate", UnelevatedStart.RunningElevatedNote, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheTestProcessIsNotElevatedSoReadingTheTokenHereWouldNeverRestartIt()
    {
        // The real token read is only checked to answer and not to throw; what it answers depends on how the tests are run, so only the rule is asserted.
        TokenFacts? facts = UnelevatedStart.ReadToken();
        Assert.NotNull(facts);
        Assert.InRange(facts.Value.ElevationType, 1, 3);
        if (!facts.Value.Elevated) { Assert.NotEqual(StartDecision.Restart, UnelevatedStart.Decide(facts.Value.ElevationType, facts.Value.Elevated, markerPresent: false)); }
    }
}
