// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using PuddleJumper.Core;

namespace PuddleJumper.App.Tests;

/// <summary>One press of Start sharing or Stop sharing and what Windows answers.</summary>
/// <param name="Early">In the first minutes after the app started.</param>
/// <param name="Recorded">Sharing was stopped by a person, and that is on file.</param>
/// <param name="Program">What a look at the sharing program finds after the press.</param>
internal sealed record PressCase(ControlAction Action, ControlResult Result, bool Early, bool Recorded, SharingProgramState Program)
{
    internal static readonly DateTimeOffset Began = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    internal bool Starts => Action == ControlAction.Start;

    internal string Name =>
        $"{Action} {Result}{(Program == SharingProgramState.UpToDate ? "" : $" ({Program})")}"
        + (Early ? ", early" : ", later") + (Recorded ? ", stop on file" : "");

    /// <summary>What Windows says of the service: before the press, and after it when the press was taken.</summary>
    internal ControlResult Service(bool pressed) =>
        Starts != (pressed && Result == ControlResult.Done) ? ControlResult.NotRunning : ControlResult.Done;

    internal ServiceDetails Details(bool pressed) =>
        Service(pressed) == ControlResult.NotRunning && (Recorded || !Starts)
            ? new ServiceDetails(Stop: new StopFound(true, Began))
            : ServiceDetails.None;

    /// <summary>What the sharing program itself says: nothing while it is stopped, or just started.</summary>
    internal SnowflakeReading? Reading(bool pressed) => Starts || (pressed && Result == ControlResult.Done)
        ? null
        : new SnowflakeReading { State = ProxyState.Running, ClientsNow = 3, NatType = "open", BrokerOk = true, BridgeOk = true };

    internal static IEnumerable<PressCase> All()
    {
        foreach (ControlAction action in new[] { ControlAction.Start, ControlAction.Stop })
        {
            foreach (ControlResult result in Enum.GetValues<ControlResult>())
            {
                SharingProgramState[] found = result == ControlResult.ProgramMissing
                    ? [SharingProgramState.UpToDate, SharingProgramState.NeedsRepair, SharingProgramState.NotSetUp]
                    : [SharingProgramState.UpToDate];
                foreach (SharingProgramState program in found)
                {
                    foreach (bool early in new[] { true, false })
                    {
                        if (action == ControlAction.Start) { yield return new(action, result, early, Recorded: true, program); }
                        yield return new(action, result, early, Recorded: false, program);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Compares what every press came to with the list kept in the repository, so that a change to it is seen and meant. With
    /// <c>PJ_PRESS_OUT</c> set to a folder the list of today is written there.
    /// </summary>
    internal static void AssertAsListed(string file, Func<PressCase, IEnumerable<string>> press)
    {
        StringBuilder now = new();
        foreach (PressCase one in All())
        {
            _ = now.Append(one.Name).Append('\n');
            foreach (string line in press(one)) { _ = now.Append("  ").Append(line).Append('\n'); }
        }
        if (Environment.GetEnvironmentVariable("PJ_PRESS_OUT") is { Length: > 0 } folder)
        {
            File.WriteAllText(Path.Combine(folder, file), now.ToString());
        }
        string kept = File.ReadAllText(Repo.File("tests/PuddleJumper.App.Tests/" + file)).ReplaceLineEndings("\n");
        Assert.Equal(kept.Split('\n'), now.ToString().Split('\n'));
    }
}
