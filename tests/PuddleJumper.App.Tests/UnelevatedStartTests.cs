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
    [InlineData(Full, true, true, "SayStillElevated")]    // restarted once and still elevated (Explorer itself is elevated): never again, and no Start-menu advice
    [InlineData(Default, true, false, "CarryOn")]         // UAC off or the built-in Administrator: every program runs so, nothing to restart into or advise
    [InlineData(Default, true, true, "CarryOn")]
    [InlineData(Default, false, false, "CarryOn")]        // a standard account: how the program is meant to run
    [InlineData(Limited, false, false, "CarryOn")]        // an administrator's own, limited half: the Start menu
    [InlineData(Limited, false, true, "CarryOn")]
    [InlineData(Full, false, false, "CarryOn")]           // not elevated is never a reason to restart
    [InlineData(Full, false, true, "CarryOn")]
    [InlineData(Default, false, true, "CarryOn")]
    [InlineData(Limited, true, false, "SayStillElevated")]   // cannot be (a limited token is not elevated), but elevated is never passed over in silence
    [InlineData(Limited, true, true, "SayStillElevated")]
    [InlineData(0, true, false, "SayStillElevated")]      // a type Windows does not have: no restart on a guess, and not silent
    [InlineData(0, true, true, "SayStillElevated")]
    [InlineData(4, true, false, "SayStillElevated")]
    [InlineData(0, false, false, "CarryOn")]
    [InlineData(4, false, true, "CarryOn")]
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
        Assert.Equal(StartOutcome.SayStillElevated, outcome);
        Assert.Equal(UnelevatedStart.StillElevatedNote, UnelevatedStart.NoteFor(outcome));
        Assert.Empty(starter.Started);
    }

    [Fact]
    public void ARestartThatFailsOrThrowsCarriesOnAndSaysSo()
    {
        string program = Path.Combine(Path.GetTempPath(), "p.exe");
        FakeStarter refused = new() { Result = false };
        Assert.Equal(StartOutcome.SayRestartFailed, UnelevatedStart.Resolve([], new TokenFacts(Full, true), refused, program));
        Assert.Single(refused.Started);

        foreach (Exception fault in new Exception[]
        {
            NoDesktop(), new Win32Exception(5), new InvalidCastException(), new System.Reflection.TargetInvocationException(NoDesktop()), new IOException(),
            // what the late-bound (dynamic) shell call throws for a member or an argument the shell does not take
            new Microsoft.CSharp.RuntimeBinder.RuntimeBinderException("no such member"), new ArgumentException("type mismatch"), new MissingMemberException(),
            new System.Reflection.TargetParameterCountException(), new OverflowException(), new InvalidComObjectException(),
        })
        {
            FakeStarter broken = new() { Throws = fault };
            Assert.Equal(StartOutcome.SayRestartFailed, UnelevatedStart.Resolve([], new TokenFacts(Full, true), broken, program));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("PuddleJumper.App.exe")]   // not a full path: never started by a guess
    public void WithNoFullPathToStartThereIsNoRestartAndTheNoteIsSaid(string program)
    {
        FakeStarter starter = new();
        Assert.Equal(StartOutcome.SayRestartFailed, UnelevatedStart.Resolve([], new TokenFacts(Full, true), starter, program));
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
        Assert.Equal(StartOutcome.CarryOn, UnelevatedStart.Resolve(["--tray"], new TokenFacts(Default, true), starter, program));   // UAC off: said at no start, sign-in starts included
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
    public void OnlyAFailedRestartIsToldToUseTheStartMenu()
    {
        // The Start menu gives the person's own rights only when the desktop itself is not elevated: true after a failed restart, not for a copy
        // the desktop already started again with administrator rights.
        Assert.Contains("administrator rights", UnelevatedStart.RestartFailedNote, StringComparison.Ordinal);
        Assert.Contains("Start menu", UnelevatedStart.RestartFailedNote, StringComparison.Ordinal);
        Assert.Contains("administrator rights", UnelevatedStart.StillElevatedNote, StringComparison.Ordinal);
        Assert.DoesNotContain("Start menu", UnelevatedStart.StillElevatedNote, StringComparison.Ordinal);
        Assert.DoesNotContain("open it", UnelevatedStart.StillElevatedNote, StringComparison.OrdinalIgnoreCase);
        foreach (string note in new[] { UnelevatedStart.RestartFailedNote, UnelevatedStart.StillElevatedNote })
        {
            Assert.DoesNotContain("gate", note, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("CarryOn", null)]
    [InlineData("Ended", null)]
    [InlineData("SayRestartFailed", UnelevatedStart.RestartFailedNote)]
    [InlineData("SayStillElevated", UnelevatedStart.StillElevatedNote)]
    public void EachOutcomeSaysItsOwnNoteOrNothing(string outcome, string? note) =>
        Assert.Equal(note, UnelevatedStart.NoteFor(Enum.Parse<StartOutcome>(outcome)));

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
