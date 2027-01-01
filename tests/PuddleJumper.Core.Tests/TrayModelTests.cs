// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What the tray icon says and offers.</summary>
public sealed class TrayModelTests
{
    private static readonly SnowflakeSummary Running = new(SummaryLevel.Good, "Sharing", "Waiting for someone to connect.");

    [Fact]
    public void BothCloseLinesAreTheFormsTheDesignSystemGives()
    {
        // DESIGN_SYSTEM.md section 8: "Close <App>", or while something carries on without the app, "Close <App> (<what> stays on)", with this app's line as the example
        string doc = File.ReadAllText(Path.Join(RepoRoot.Library, "DESIGN_SYSTEM.md"));
        int from = doc.IndexOf("## 8. Tray", StringComparison.Ordinal), to = doc.IndexOf("## 9.", from + 1, StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from, "DESIGN_SYSTEM.md has no section 8, Tray");
        string tray = doc[from..to];
        Assert.Contains("Close <App>, or, while something carries on without the app, Close <App> (<what> stays on)", tray, StringComparison.Ordinal);
        Assert.Contains($"\"{TrayModel.CloseWhileSharing}\"", tray, StringComparison.Ordinal);
        Assert.Equal("Close Puddle Jumper", TrayModel.Close);
        Assert.Equal(TrayModel.Close + " (sharing stays on)", TrayModel.CloseWhileSharing);
        Assert.Contains($"\"{TrayModel.StartSharing}\"", tray, StringComparison.Ordinal);   // the one verb that turns sharing on, in every state
    }

    [Fact]
    public void TheTooltipNamesTheAppAndSaysWhatItIsDoing()
    {
        TrayModel m = TrayModel.Of(Running, ControlAction.Stop);
        Assert.Equal("Puddle Jumper - Sharing", m.Tooltip);   // whose it is, then the statement; the line is for the window
        Assert.Equal(SummaryLevel.Good, m.Level);
    }

    [Theory]
    [InlineData(ControlAction.Start, "Start sharing", TrayCommand.Start)]
    [InlineData(ControlAction.Stop, "Stop sharing", TrayCommand.Stop)]
    [InlineData(ControlAction.PutRight, "Start sharing", TrayCommand.PutRight)]   // one verb turns sharing on in every state
    public void TheMenuOffersOnlyWhatWorksNow(ControlAction action, string text, TrayCommand command)
    {
        TrayModel m = TrayModel.Of(Running, action);
        Assert.Equal([TrayCommand.Open, command, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], m.Menu.Select(i => i.Command).ToArray());
        Assert.Equal(text, m.Menu[1].Text);
    }

    [Fact]
    public void WhileSharingIsOnCloseSaysThatItStaysOn()
    {
        TrayModel on = TrayModel.Of(Running, ControlAction.Stop, sharingOn: true);
        Assert.Equal(("Close Puddle Jumper (sharing stays on)", TrayCommand.Exit), (on.Menu[^1].Text, on.Menu[^1].Command));
        Assert.Equal([TrayCommand.Open, TrayCommand.Stop, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], on.Menu.Select(i => i.Command).ToArray());   // one Stop, one Close
        TrayModel off = TrayModel.Of(Running, ControlAction.Start, sharingOn: false);
        Assert.Equal(("Close Puddle Jumper", TrayCommand.Exit), (off.Menu[^1].Text, off.Menu[^1].Command));
    }

    [Theory]
    [InlineData(ControlAction.Start)]
    [InlineData(ControlAction.PutRight)]
    public void AFirstStartIsMadeInTheWindowWhereItsWordsAre(ControlAction action)
    {
        TrayModel m = TrayModel.Of(SnowflakeSummary.ReadyToStart, action);
        Assert.DoesNotContain(m.Menu, i => i.Command is TrayCommand.Start or TrayCommand.PutRight);
        Assert.Equal((TrayCommand.Open, TrayCommand.Exit), (m.Menu[0].Command, m.Menu[^1].Command));
        Assert.Equal("Puddle Jumper - Ready to start", m.Tooltip);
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
    [InlineData(ProxyState.PausedUntilSaved, false)]
    [InlineData(ProxyState.PausedForLostTotals, false)]
    [InlineData(ProxyState.Off, false)]
    [InlineData(ProxyState.Error, false)]
    [InlineData(ProxyState.Unknown, false)]
    public void CloseSaysSharingStaysOnOnlyWhileAReadingShowsItOn(ProxyState state, bool on)
    {
        SnowflakeReading reading = new() { State = state, ClientsNow = 0, BrokerOk = true };
        SnowflakeSummary summary = SnowflakeSummary.Of(reading);
        TrayModel m = TrayModel.Of(new ProxyView(reading, summary, SnowflakeServiceControl.ActionFor(reading), DateTimeOffset.UnixEpoch));
        TrayMenuItem close = m.Menu[^1];
        Assert.Equal(TrayCommand.Exit, close.Command);
        Assert.Equal(on ? "Close Puddle Jumper (sharing stays on)" : "Close Puddle Jumper", close.Text);
    }

    [Fact]
    public void CloseClaimsNothingWithoutAReading()
    {
        // no reading: not set up, not answering, or a silent service whose sharing is unknown (Stop is still offered then)
        foreach ((SnowflakeSummary s, ControlAction a) in new[] { (SnowflakeSummary.OnButSilent, ControlAction.Stop), (SnowflakeSummary.Of(null), ControlAction.Start), (SnowflakeSummary.ReadyToStart, ControlAction.PutRight), (SnowflakeSummary.Looking, ControlAction.None) })
        {
            Assert.Equal("Close Puddle Jumper", TrayModel.Of(new ProxyView(null, s, a, DateTimeOffset.UnixEpoch)).Menu[^1].Text);
        }
    }

    [Fact]
    public void SettingsIsOfferedOnlyWhereThereAreSettingsToSee()
    {
        // the same as the window's Settings button: nothing is there, or another Windows account's sharing keeps its settings closed
        TrayModel none = TrayModel.Of(SnowflakeSummary.ReadyToStart with { HasNoSharingHere = true }, ControlAction.PutRight);
        Assert.Equal([TrayCommand.Open, TrayCommand.About, TrayCommand.Exit], none.Menu.Select(i => i.Command).ToArray());
        TrayModel another = TrayModel.Of(SnowflakeSummary.SharingWithoutNumbers, ControlAction.Stop);
        Assert.Equal([TrayCommand.Open, TrayCommand.Stop, TrayCommand.About, TrayCommand.Exit], another.Menu.Select(i => i.Command).ToArray());
        foreach (ControlAction action in new[] { ControlAction.None, ControlAction.Start, ControlAction.Stop, ControlAction.PutRight })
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
        SnowflakeReading alone = new() { State = ProxyState.Running, ClientsNow = 0, BrokerOk = false };
        yield return SnowflakeSummary.Of(alone);
        yield return SnowflakeSummary.Of(alone with { BrokerNameBlocked = true });
        yield return SnowflakeSummary.Of(alone with { BrokerOk = true, UnopenedInARow = SnowflakeSummary.UnreachableAfter });
        yield return SnowflakeSummary.SettingsWereReset;
        yield return SnowflakeSummary.SettingsWereReset.NeedingAnAdministrator();
        yield return SnowflakeSummary.TotalsWereLost;
        yield return SnowflakeSummary.TotalsWereLost.WithoutTheButtons();
        yield return SnowflakeSummary.Of(null);
        yield return SnowflakeSummary.Looking;
        yield return SnowflakeSummary.NotAnsweringYet;
        yield return SnowflakeSummary.NotRunningYet;
        yield return SnowflakeSummary.StartingSoon;
        yield return SnowflakeSummary.StartingUp;
        yield return SnowflakeSummary.NotStaying;
        yield return SnowflakeSummary.ReadyToStart;
        yield return SnowflakeSummary.SharingWithoutNumbers;
        yield return ServerNotAnswering;
        yield return SnowflakeSummary.OnButSilent;
        yield return SnowflakeSummary.ProgramMissing;
        yield return SnowflakeSummary.ProgramAndCopyMissing;
        yield return SnowflakeSummary.NeedsPuttingRight;
        yield return SnowflakeSummary.ProgramBlocked;
        yield return SnowflakeSummary.SwitchedOff;
        yield return SnowflakeSummary.Stopped(new StopFound(true));
        yield return SnowflakeSummary.Stopped(new StopFound(true, DateTimeOffset.UnixEpoch));
        yield return EndsAtARestart;
    }

    [Fact]
    public void TheTooltipIsTheAppsNameTheStateAndUnderAWarningItsSentence()
    {
        foreach (SnowflakeSummary s in EveryState())
        {
            TrayModel m = TrayModel.Of(s, ControlAction.None);
            bool warns = s.Level == SummaryLevel.Warning;
            Assert.Equal(warns ? s.Line : string.Empty, m.Reason);
            Assert.Equal("Puddle Jumper - " + m.State.TrimEnd('…') + (m.Reason.Length > 0 ? ". " + m.Reason.TrimEnd('.') : ""), m.Tooltip);
            Assert.Equal(s.Headline, m.State);   // word for word as in the window, "Checking…" with its ellipsis
            Assert.DoesNotContain(". ", m.State, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ConnectionsAndTodaysNumbersAreThereOnceThereIsSomethingToCount()
    {
        SnowflakeReading reading = new() { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 };
        TrayModel on = TrayModel.Of(new ProxyView(reading, SnowflakeSummary.Of(reading), ControlAction.Stop, DateTimeOffset.UnixEpoch));
        Assert.Equal([TrayCommand.Open, TrayCommand.Stop, TrayCommand.Connections, TrayCommand.Settings, TrayCommand.About, TrayCommand.Exit], on.Menu.Select(i => i.Command));
        Assert.Equal("Connections", on.Menu[2].Text);
        Assert.Equal([new TrayNumber("Connections", "8"), new TrayNumber("Data used", "350 KB")], on.Today!);   // who is connected now counts, as in the window
        Assert.Equal(("Helping 3 people now", SummaryLevel.Good, "Today"), (on.State, on.Level, on.TodayTitle));
        SharedNumbers hourly = new(new DateTimeOffset(2026, 12, 2, 14, 0, 0, TimeSpan.Zero), 8, 350, new DateOnly(2026, 12, 1), 44, 4600);
        TrayModel other = TrayModel.Of(new ProxyView(null, SnowflakeSummary.SharingWithoutNumbers, ControlAction.None, DateTimeOffset.UnixEpoch) { Shared = hourly });
        Assert.Equal("Today, up to " + hourly.Written.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture), other.TodayTitle);   // they can be two hours old
        foreach (ProxyView none in new[] { new ProxyView(null, SnowflakeSummary.Of(null), ControlAction.Start, DateTimeOffset.UnixEpoch), new ProxyView(reading, SnowflakeSummary.ReadyToStart, ControlAction.Start, DateTimeOffset.UnixEpoch) })
        {
            TrayModel m = TrayModel.Of(none);
            Assert.Null(m.Today);
            Assert.DoesNotContain(m.Menu, i => i.Command == TrayCommand.Connections);
        }
    }

    /// <summary>Another account's view where the server had not answered at the last hour.</summary>
    private static readonly SnowflakeSummary ServerNotAnswering = SnowflakeSummary.WithNumbers(SnowflakeSummary.SharingWithoutNumbers, new SharedNumbers(DateTimeOffset.UtcNow, 8, 350, new DateOnly(2026, 12, 1), 44, 4600) { ServersAnswered = false });

    /// <summary>A stop an earlier sharing program keeps only while it runs.</summary>
    private static readonly SnowflakeSummary EndsAtARestart = SnowflakeSummary.Stopped(new StopFound(false));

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
