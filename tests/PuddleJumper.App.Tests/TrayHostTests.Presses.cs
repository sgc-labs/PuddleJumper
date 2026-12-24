// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;

namespace PuddleJumper.App.Tests;

/// <summary>What the tray says after every answer to Start sharing and Stop sharing, and after a fault in the middle of one.</summary>
public sealed partial class TrayHostTests
{
    private static readonly string[] AlwaysInTheMenu = ["Open Puddle Jumper", "Settings", "About Puddle Jumper", "Close Puddle Jumper"];

    [Fact]
    public void EveryPressInTheTrayEndsAsListed() =>
        PressCase.AssertAsListed("Presses.tray.txt", one => PressInTheTrayAsync(one).GetAwaiter().GetResult());

    private static async Task<List<string>> PressInTheTrayAsync(PressCase one)
    {
        List<string> lines = [];
        bool pressed = false;
        using Rig rig = new()
        {
            Probe = _ => Task.FromResult(one.Service(pressed)),
            Details = (_, _) => Task.FromResult(one.Details(pressed)),
            Program = _ => Task.FromResult(pressed ? one.Program : SharingProgramState.UpToDate),
            Control = (_, _) => { pressed = true; return Task.FromResult(one.Result); },
        };
        _ = rig.Build(_ =>
        {
            if (pressed && lines.Count == 1) { lines.Add("at once: " + Shown(rig)); }
            return Task.FromResult(one.Reading(pressed));
        });
        if (!one.Early)
        {
            rig.Clock += ProxyStatus.SignInGrace + TimeSpan.FromSeconds(1);
            await rig.Host.AskAsync();
        }
        lines.Add("before: " + Shown(rig));
        await rig.Host.RunAsync(one.Starts ? TrayCommand.Start : TrayCommand.Stop);
        if (!pressed) { return ["not offered"]; }
        lines.Add("after the look: " + Shown(rig));
        await rig.Host.AskAsync();
        lines.Add("a look later: " + Shown(rig));
        return lines;
    }

    private static string Shown(Rig rig)
    {
        string[] offered = [.. rig.Icon.MenuText.Except(AlwaysInTheMenu)];
        string notes = rig.Icon.Notes.Count == 0 ? "says nothing" : "says " + string.Join(" / ", rig.Icon.Notes);
        string choices = offered.Length == 0 ? "no choice" : string.Join(", ", offered);
        return $"{rig.Icon.ToolTips[^1]["Puddle Jumper - ".Length..]} | {choices} | {notes}";
    }

    /// <summary>No "Starting up" is left behind by a press that Windows did not take: an open window draws from the same status.</summary>
    [Theory]
    [InlineData(PressFault.TheRequestThrows)]
    [InlineData(PressFault.TheLookThrows)]
    [InlineData(PressFault.ClosedDuringTheRequest)]
    [InlineData(PressFault.ClosedDuringTheWait)]
    public async Task AFaultInAStartInTheTrayTakesStartingUpBack(PressFault fault)
    {
        bool pressed = false;
        using Rig rig = new Rig().Build();
        rig.Probe = _ => LookAs(ControlResult.NotRunning);
        rig.Control = async (_, cancel) =>
        {
            pressed = true;
            Assert.Equal("Starting up", rig.Status.Current!.Summary.Headline);
            if (fault == PressFault.TheRequestThrows) { throw new InvalidOperationException("planted"); }
            if (fault == PressFault.ClosedDuringTheRequest) { await Task.Delay(Timeout.Infinite, cancel); }
            if (fault == PressFault.ClosedDuringTheWait) { rig.Host.Dispose(); }
            return ControlResult.Failed;
        };
        rig.Read = _ => LookAs<SnowflakeReading?>(null);
        Task press = rig.Host.RunAsync(TrayCommand.Start);
        if (fault == PressFault.ClosedDuringTheRequest) { rig.Host.Dispose(); }
        await press;
        Assert.True(pressed);
        Assert.NotEqual("Starting up", rig.Status.Current!.Summary.Headline);
        Assert.Equal(ControlAction.Start, rig.Status.Current.Action);

        Task<T> LookAs<T>(T found) =>
            pressed && fault == PressFault.TheLookThrows ? throw new InvalidOperationException("planted") : Task.FromResult(found);
    }
}
