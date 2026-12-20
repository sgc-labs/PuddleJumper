// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What the tray icon says and offers.</summary>
public sealed class TrayModelTests
{
    private static readonly SnowflakeSummary Running = new(SummaryLevel.Good, "Ready to share", "Waiting for someone to connect.");

    [Fact]
    public void BothCloseLinesAreTheFormsTheDesignSystemGives()
    {
        // DESIGN_SYSTEM.md section 8: "Close <App>", or while something carries on without the app, "Close <App> (<what> stays on)" and "Pause <what> and close <App>", with this app's lines as the example
        string doc = File.ReadAllText(Path.Combine(RepoRoot.Library, "DESIGN_SYSTEM.md"));
        int from = doc.IndexOf("## 8. Tray", StringComparison.Ordinal), to = doc.IndexOf("## 9.", from + 1, StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from, "DESIGN_SYSTEM.md has no section 8, Tray");
        string tray = doc[from..to];
        Assert.Contains("Close <App>, or, while something carries on without the app, two items that each say what happens to it: Close <App> (<what> stays on)", tray, StringComparison.Ordinal);
        Assert.Contains("Pause <what> and close <App>", tray, StringComparison.Ordinal);
        Assert.Contains($"\"{TrayModel.CloseWhileSharing}\"", tray, StringComparison.Ordinal);
        Assert.Contains($"\"{TrayModel.PauseAndClose}\"", tray, StringComparison.Ordinal);
        Assert.Equal("Close Puddle Jumper", TrayModel.Close);
        Assert.Equal(TrayModel.Close + " (sharing stays on)", TrayModel.CloseWhileSharing);
        Assert.Equal("Pause sharing and close Puddle Jumper", TrayModel.PauseAndClose);   // "Pause <what> and close <App>"
        Assert.Contains($"\"{TrayModel.StartSharing}\"", tray, StringComparison.Ordinal);   // the one verb that turns sharing on, in every state
    }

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
    [InlineData(ControlAction.Continue, "Start sharing", TrayCommand.Continue)]   // one verb turns sharing on in every state
    [InlineData(ControlAction.SwitchOn, "Start sharing", TrayCommand.SwitchOn)]   // sharing was switched off in its settings: the tray can switch it on again
    public void TheMenuOffersOnlyWhatWorksNow(ControlAction action, string text, TrayCommand command)
    {
        TrayModel m = TrayModel.Of(Running, action);
        Assert.Equal([TrayCommand.Open, command, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], m.Menu.Select(i => i.Command).ToArray());
        Assert.Equal(text, m.Menu[1].Text);
    }

    [Fact]
    public void WhileSharingIsOnTheTwoClosesSayWhatHappensToSharing()
    {
        TrayModel on = TrayModel.Of(Running, ControlAction.Pause, sharingOn: true);
        Assert.Equal(
            [("Close Puddle Jumper (sharing stays on)", TrayCommand.Exit), ("Pause sharing and close Puddle Jumper", TrayCommand.PauseAndExit)],
            on.Menu.TakeLast(2).Select(i => (i.Text, i.Command)).ToArray());
        TrayModel off = TrayModel.Of(Running, ControlAction.Continue, sharingOn: false);
        Assert.Equal(("Close Puddle Jumper", TrayCommand.Exit), (off.Menu[^1].Text, off.Menu[^1].Command));   // nothing carries on: one plain Close
        Assert.DoesNotContain(off.Menu, i => i.Command == TrayCommand.PauseAndExit);
    }

    [Fact]
    public void AnAccountThatCannotPauseSharingIsNotOfferedToStopItOnClosing()
    {
        TrayModel m = TrayModel.Of(Running, ControlAction.None, sharingOn: true);   // sharing set up from another account: this one may not pause it
        Assert.DoesNotContain(m.Menu, i => i.Command == TrayCommand.PauseAndExit);
        Assert.Equal(("Close Puddle Jumper (sharing stays on)", TrayCommand.Exit), (m.Menu[^1].Text, m.Menu[^1].Command));   // closing still says sharing carries on
    }

    [Fact]
    public void WithNothingToDoTheMenuIsOpenAndClose()
    {
        TrayModel m = TrayModel.Of(Running, ControlAction.None);
        Assert.Equal([TrayCommand.Open, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], m.Menu.Select(i => i.Command).ToArray());
        Assert.Equal("Open Puddle Jumper", m.Menu[0].Text);
        Assert.Equal("Close Puddle Jumper", m.Menu[^1].Text);
    }

    [Theory]
    [InlineData(ProxyState.Running, true)]
    [InlineData(ProxyState.Starting, true)]
    [InlineData(ProxyState.PausedByUser, false)]
    [InlineData(ProxyState.PausedOnBattery, false)]
    [InlineData(ProxyState.PausedOnMetered, false)]
    [InlineData(ProxyState.PausedByCap, false)]
    [InlineData(ProxyState.Off, false)]
    [InlineData(ProxyState.Error, false)]
    [InlineData(ProxyState.Unknown, false)]
    public void CloseSaysSharingStaysOnOnlyWhileAReadingShowsItOn(ProxyState state, bool on)
    {
        SnowflakeReading reading = new() { State = state, ClientsNow = 0, BrokerOk = true };
        SnowflakeSummary summary = SnowflakeSummary.Of(reading);
        TrayModel m = TrayModel.Of(new ProxyView(reading, summary, SnowflakeServiceControl.ActionFor(reading), DateTimeOffset.UnixEpoch));
        TrayMenuItem close = on ? m.Menu[^2] : m.Menu[^1];
        Assert.Equal(TrayCommand.Exit, close.Command);
        Assert.Equal(on ? "Close Puddle Jumper (sharing stays on)" : "Close Puddle Jumper", close.Text);
        Assert.Equal(on, m.Menu.Any(i => i.Command == TrayCommand.PauseAndExit));   // and the entry that pauses it first is there only then
    }

    [Fact]
    public void CloseClaimsNothingWithoutAReading()
    {
        // no reading: not set up, not answering, or a silent service whose sharing is unknown (Pause is still offered then)
        foreach ((SnowflakeSummary s, ControlAction a) in new[] { (SnowflakeSummary.OnButSilent, ControlAction.Pause), (SnowflakeSummary.Of(null), ControlAction.Start), (SnowflakeSummary.NotSetUp, ControlAction.SetUp), (SnowflakeSummary.Looking, ControlAction.None) })
        {
            Assert.Equal("Close Puddle Jumper", TrayModel.Of(new ProxyView(null, s, a, DateTimeOffset.UnixEpoch)).Menu[^1].Text);
        }
    }

    [Fact]
    public void SettingsIsOfferedOnceAProxyIsSetUpAndNotBefore()
    {
        TrayModel notSetUp = TrayModel.Of(SnowflakeSummary.NotSetUp, ControlAction.SetUp);
        Assert.DoesNotContain(notSetUp.Menu, i => i.Command == TrayCommand.Settings);   // the same as the window's Settings button
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], notSetUp.Menu.Select(i => i.Command).ToArray());
        TrayModel standard = TrayModel.Of(SnowflakeSummary.NeedsAdministrator, ControlAction.None);   // a standard account's
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], standard.Menu.Select(i => i.Command).ToArray());
        TrayModel another = TrayModel.Of(SnowflakeSummary.SetUpByAnother, ControlAction.RemoveSharing);   // sharing another account set up: removal is only in the window
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], another.Menu.Select(i => i.Command).ToArray());
        TrayModel anotherStandard = TrayModel.Of(SnowflakeSummary.SetUpByAnotherStandard, ControlAction.None);
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], anotherStandard.Menu.Select(i => i.Command).ToArray());
        foreach (ControlAction action in new[] { ControlAction.None, ControlAction.Start, ControlAction.Pause, ControlAction.Continue })
        {
            TrayMenuItem settings = Assert.Single(TrayModel.Of(Running, action).Menu, i => i.Command == TrayCommand.Settings);
            Assert.Equal("Settings", settings.Text);
        }
    }

    [Fact]
    public void WhileCheckingTheMenuIsOpenAboutExitAndNoBadge()
    {
        // the window has no Settings button yet either: nothing is known about whether anything is set up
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
        Assert.Equal(TrayModel.MaxTooltipCharacters, tip.Length);
        Assert.EndsWith("…", tip, StringComparison.Ordinal);
        Assert.StartsWith("Puddle Jumper - xxx", tip, StringComparison.Ordinal);
    }

    [Fact]
    public void EverySummaryTheProxyCanGiveFitsTheTooltip()
    {
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            SnowflakeSummary s = SnowflakeSummary.Of(new SnowflakeReading { State = state, ClientsNow = 1, BrokerOk = false });
            Assert.True(TrayModel.Of(s, ControlAction.None).Tooltip.Length <= TrayModel.MaxTooltipCharacters);
        }
        Assert.True(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Tooltip.Length <= TrayModel.MaxTooltipCharacters);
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
    public void APausedTooltipSaysThatARestartEndsThePauseAndNoOtherStateAddsItsLine()
    {
        Assert.Equal("Puddle Jumper - Paused. A restart of this PC ends the pause", TrayModel.Of(SnowflakeSummary.PausedByPerson, ControlAction.Continue).Tooltip);   // #252: the window says it under "Paused"; the tray, with the window closed, says it too
        // the line stays the window's for every other state ("Ready to share" says its line in the window only), and every tooltip fits Windows' limit
        foreach (SnowflakeSummary s in EveryState().Where(s => !ReferenceEquals(s, SnowflakeSummary.PausedByPerson)))
        {
            Assert.DoesNotContain(". ", TrayModel.Of(s, ControlAction.None).Tooltip, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryStateIsNamedAfterTheAppWithNoStop()
    {
        // the tooltip is the icon's name for a screen reader: "Checking" was the one that ended differently from the rest. This holds for the real headlines, which are short: a sentence cut at 127 characters ends in an ellipsis on purpose (ALongSentenceIsCut...)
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
