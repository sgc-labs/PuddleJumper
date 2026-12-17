// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What the tray icon says and offers (issue #35).</summary>
public sealed class TrayModelTests
{
    private static readonly SnowflakeSummary Running = new(SummaryLevel.Good, "Ready to share", "Waiting for someone to connect.");

    [Fact]
    public void TheTooltipNamesTheAppAndSaysWhatItIsDoing()
    {
        TrayModel m = TrayModel.Of(Running, ControlAction.Pause);
        Assert.Equal("Puddle Jumper - Ready to share", m.Tooltip);   // whose it is, then the statement; the line is for the window
        Assert.Equal(SummaryLevel.Good, m.Level);
    }

    [Theory]
    [InlineData(ControlAction.Start, "Start sharing", TrayCommand.Start)]
    [InlineData(ControlAction.Pause, "Pause sharing", TrayCommand.Pause)]
    [InlineData(ControlAction.Continue, "Continue sharing", TrayCommand.Continue)]
    [InlineData(ControlAction.SwitchOn, "Switch sharing on", TrayCommand.SwitchOn)]   // sharing was switched off in its settings: the tray can switch it on again (sgc-labs/Chappaai#236)
    public void TheMenuOffersOnlyWhatWorksNow(ControlAction action, string text, TrayCommand command)
    {
        TrayModel m = TrayModel.Of(Running, action);
        Assert.Equal([TrayCommand.Open, command, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], m.Menu.Select(i => i.Command).ToArray());
        Assert.Equal(text, m.Menu[1].Text);
    }

    [Fact]
    public void WithNothingToDoTheMenuIsOpenAndClose()
    {
        TrayModel m = TrayModel.Of(Running, ControlAction.None);
        Assert.Equal([TrayCommand.Open, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], m.Menu.Select(i => i.Command).ToArray());
        Assert.Equal("Open Puddle Jumper", m.Menu[0].Text);
        Assert.Equal("Close Puddle Jumper", m.Menu[^1].Text);
    }

    [Fact]
    public void SettingsIsOfferedOnceAProxyIsSetUpAndNotBefore()
    {
        TrayModel notSetUp = TrayModel.Of(SnowflakeSummary.NotSetUp, ControlAction.SetUp);
        Assert.DoesNotContain(notSetUp.Menu, i => i.Command == TrayCommand.Settings);   // the same as the window's Settings button
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], notSetUp.Menu.Select(i => i.Command).ToArray());
        TrayModel standard = TrayModel.Of(SnowflakeSummary.NeedsAdministrator, ControlAction.None);   // a standard account's (sgc-labs/PuddleJumper#201)
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], standard.Menu.Select(i => i.Command).ToArray());
        TrayModel another = TrayModel.Of(SnowflakeSummary.SetUpByAnother, ControlAction.None);   // sharing another account set up
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], another.Menu.Select(i => i.Command).ToArray());
        foreach (ControlAction action in new[] { ControlAction.None, ControlAction.Start, ControlAction.Pause, ControlAction.Continue })
        {
            TrayMenuItem settings = Assert.Single(TrayModel.Of(Running, action).Menu, i => i.Command == TrayCommand.Settings);
            Assert.Equal("Settings", settings.Text);
        }
    }

    [Fact]
    public void WhileItIsStillCheckingTheMenuHasNoSettingsAndNothingToPress()
    {
        // the window has no Settings button yet either: nothing is known about whether anything is set up (#21)
        TrayModel m = TrayModel.Of(SnowflakeSummary.Looking, ControlAction.None);
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], m.Menu.Select(i => i.Command).ToArray());
        Assert.Equal("Puddle Jumper - Checking", m.Tooltip);
        Assert.Null(m.Level);   // no badge: the paused ring would say it is paused
    }

    [Fact]
    public void EveryMenuEntryHasItsOwnCommandAndNoTextIsEmpty()
    {
        foreach (ControlAction action in Enum.GetValues<ControlAction>())
        {
            TrayModel m = TrayModel.Of(Running, action);
            Assert.Equal(m.Menu.Count, m.Menu.Select(i => i.Command).Distinct().Count());
            Assert.All(m.Menu, i => Assert.False(string.IsNullOrWhiteSpace(i.Text)));
            Assert.Equal(TrayCommand.Exit, m.Menu[^1].Command);   // Close is always last, where people look for it
        }
    }

    [Fact]
    public void ALongSentenceIsCutAtWhatWindowsShowsWithAnEllipsis()
    {
        SnowflakeSummary long1 = new(SummaryLevel.Problem, new string('x', 300), string.Empty);
        string tip = TrayModel.Of(long1, ControlAction.None).Tooltip;
        Assert.Equal(TrayModel.MostTooltipCharacters, tip.Length);
        Assert.EndsWith("…", tip, StringComparison.Ordinal);
        Assert.StartsWith("Puddle Jumper - xxx", tip, StringComparison.Ordinal);
    }

    [Fact]
    public void EverySummaryTheProxyCanGiveFitsTheTooltip()
    {
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            SnowflakeSummary s = SnowflakeSummary.Of(new SnowflakeReading { State = state, ClientsNow = 1, BrokerOk = false });
            Assert.True(TrayModel.Of(s, ControlAction.None).Tooltip.Length <= TrayModel.MostTooltipCharacters);
        }
        Assert.True(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Tooltip.Length <= TrayModel.MostTooltipCharacters);
    }

    /// <summary>Every state the tray can name: each reading's state, no reading, and each of the summaries the app sets itself.</summary>
    private static IEnumerable<SnowflakeSummary> EveryState()
    {
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            yield return SnowflakeSummary.Of(new SnowflakeReading { State = state, ClientsNow = 1, BrokerOk = false });
            yield return SnowflakeSummary.Of(new SnowflakeReading { State = state, ClientsNow = 0, BrokerOk = true });
        }
        yield return SnowflakeSummary.Of(null);
        yield return SnowflakeSummary.Looking;
        yield return SnowflakeSummary.NotAnsweringYet;
        yield return SnowflakeSummary.NotRunningYet;
        yield return SnowflakeSummary.StartingSoon;
        yield return SnowflakeSummary.StartingUp;
        yield return SnowflakeSummary.NotStaying;
        yield return SnowflakeSummary.NotSetUp;
        yield return SnowflakeSummary.NeedsAdministrator;
        yield return SnowflakeSummary.SetUpByAnother;
        yield return SnowflakeSummary.OnButSilent;
        yield return SnowflakeSummary.PausedByPerson;
    }

    [Fact]
    public void EveryStatesNameStartsWithTheAppAndADashAndEndsInNoStopOrEllipsis()
    {
        // the tooltip is the icon's name for a screen reader: "Checking" was the one that ended differently from the rest (sgc-labs/Chappaai#312). This holds for the real headlines, which are short: a sentence cut at 127 characters ends in an ellipsis on purpose (ALongSentenceIsCut...)
        SnowflakeSummary[] all = [.. EveryState()];
        Assert.True(all.Length >= 15, "the states were not all collected");
        foreach (SnowflakeSummary s in all)
        {
            string name = TrayModel.Of(s, ControlAction.None).Tooltip;
            Assert.StartsWith("Puddle Jumper - ", name, StringComparison.Ordinal);
            Assert.True(name.Length > "Puddle Jumper - ".Length, $"'{name}' names no state");
            Assert.False(name.EndsWith('.') || name.EndsWith('…') || name.EndsWith(' '), $"'{name}' ends in a stop, an ellipsis or a space");
        }
    }
}
