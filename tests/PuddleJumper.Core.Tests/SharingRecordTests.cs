// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The record for troubleshooting's part about the sharing program (issue #105): what Windows and the sharing program say, and what its log shows, in words from
/// closed lists alone. Everything is read from fakes and folders of the test's own, never this PC's service or ProgramData.
/// </summary>
public sealed class SharingRecordTests
{
    private static readonly string[] Leaks = ["alice", "secret", "DESKTOP", "192.168", "8080", "S-1-5", "Users", "broker", "dial tcp", "[scrubbed]", "C:"];

    private sealed class Windows(ServiceStatus? status, ServiceConfig? config, bool refuseStatus = false, bool refuseConfig = false) : IServiceQuery
    {
        public ServiceStatus? Status(string name) => refuseStatus ? throw new Win32Exception(5) : status;

        public ServiceConfig? Config(string name) => refuseConfig ? throw new Win32Exception(5) : config;
    }

    private static readonly Windows Running = new(new ServiceStatus(4, 1234), new ServiceConfig(@"D:\Programs\secret\snowflake.exe", 2, true));

    private static string Lines(params string[] lines) => string.Concat(lines.Select(l => l + "\n"));

    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);

    private const string Began = " host: SGC Labs Snowflake host 0.9.1, proxy library v2.11.0 (go1.25), metrics on the loopback address, port 8080";

    [Fact]
    public void EachFixedLineOfTheProgramIsKnownAndNothingElseIs()
    {
        Assert.Equal(HostEvent.Began, SharingRecord.Read(Began[1..]));
        Assert.Equal(HostEvent.RunStarted, SharingRecord.Read("host: starting the proxy (run 3, people at once as many as it can)"));
        Assert.Equal(HostEvent.RunStopped, SharingRecord.Read("host: stopping the proxy (run 3)"));
        Assert.Equal(HostEvent.RunFailed, SharingRecord.Read("host: the proxy could not run: dial tcp 192.168.1.5:443: refused (trying again in 1m0s)"));
        Assert.Equal(HostEvent.Paused, SharingRecord.Read("host: paused"));
        Assert.Equal(HostEvent.Resumed, SharingRecord.Read("host: resumed"));
        Assert.Equal(HostEvent.PausedOnBattery, SharingRecord.Read("host: on battery: paused"));
        Assert.Equal(HostEvent.ResumedOnMains, SharingRecord.Read("host: on mains for 1m0s: resuming"));
        Assert.Equal(HostEvent.PausedByCap, SharingRecord.Read("host: data cap of 50 GB reached; paused until 2027-01-01 00:00"));
        Assert.Equal(HostEvent.PausedByCap, SharingRecord.Read("host: the day's share of the data cap (a thirtieth of 50 GB) is used; paused until 2026-12-16 00:00"));
        Assert.Equal(HostEvent.ResumedAfterCap, SharingRecord.Read("host: the data cap period or day started again (or the cap changed): resuming"));
        Assert.Equal(HostEvent.Stopping, SharingRecord.Read("host: stopping"));
        Assert.Equal(HostEvent.Stopped, SharingRecord.Read("host: stopped"));
        Assert.Equal(HostEvent.Restarting, SharingRecord.Read("host: the proxy has not stopped after 30s; exiting so the service starts again cleanly"));
        Assert.Equal(HostEvent.Restarting, SharingRecord.Read("host: 20 error answers from the broker or the NAT probe have left as many connections open; exiting so the service starts again cleanly"));
        Assert.Equal(HostEvent.Restarting, SharingRecord.Read("host: 500 proxy runs in this process; exiting so the service starts a clean one"));
        Assert.Equal(HostEvent.LogsOff, SharingRecord.Read("host: logs are off: nothing more is written to the log or the crash log"));
        Assert.Equal(HostEvent.LogsOn, SharingRecord.Read("host: logs are on again"));
        Assert.Equal(HostEvent.SettingsRefused, SharingRecord.Read("host: the new settings were refused, the previous ones stay: bad line"));
        // anything else is not counted: the library's lines, the hourly summary, a near miss
        Assert.Null(SharingRecord.Read("host: stopped early"));
        Assert.Null(SharingRecord.Read("host: starting the proxy (run x, people at once 5)"));
        Assert.Null(SharingRecord.Read("In the last 1h0m0s, there were 3 connections."));
        Assert.Null(SharingRecord.Read("host: paused "));
    }

    [Fact]
    public void TheLogIsCountedFromTheLastStartWithEarlierStartsByHowTheyEnded()
    {
        string older = Lines(
            "2026/12/10 08:00:00 host: starting the proxy (run 4, people at once 5)",   // a start older than the log: not counted as one
            "2026/12/10 09:00:00 host: stopped",
            "2026/12/10 09:01:00" + Began,
            "2026/12/10 09:01:01 host: starting the proxy (run 1, people at once 5)",
            "2026/12/10 10:00:00 host: stopping",
            "2026/12/10 10:00:01 host: stopping the proxy (run 1)",
            "2026/12/10 10:00:02 host: stopped",
            "2026/12/11 07:00:00" + Began,
            "2026/12/11 07:00:01 host: starting the proxy (run 1, people at once 5)");   // no ending: a crash, the process ended or the power lost
        string newer = Lines(
            "2026/12/12 07:00:00" + Began,
            "2026/12/12 07:00:01 host: 500 proxy runs in this process; exiting so the service starts a clean one",
            "2026/12/12 07:00:02 host: stopped",
            "2026/12/13 07:00:00" + Began,
            "2026/12/13 07:00:01 host: starting the proxy (run 1, people at once 5)",
            "2026/12/13 08:00:00 host: the proxy could not run: dial tcp 192.168.1.5:443: refused (trying again in 1m0s)",
            "2026/12/13 08:01:00 host: starting the proxy (run 2, people at once 5)",
            "2026/12/13 09:00:00 host: stopping the proxy (run 2)",
            "2026/12/13 09:00:01 host: paused",
            "\tgoroutine 1 [running]:",
            "C:/Users/alice/secret.go:12 +0x1d",
            "2026/12/13 09:30:00 sctp ERROR: DESKTOP-ALICE");
        SharingLog log = SharingRecord.Count(Bytes(older), Bytes(newer));
        Assert.Equal(new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc), log.From);
        Assert.Equal(new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Utc), log.LastStart);
        Assert.Equal(2, log.RunsStarted);
        Assert.Equal(1, log.RunsStopped);
        Assert.Equal(1, log.RunsFailed);
        Assert.False(log.LogsOffSince);
        Assert.Equal(1, log.EarlierStopped);
        Assert.Equal(1, log.EarlierRestarted);
        Assert.Equal(1, log.EarlierNoEnding);
        Assert.Equal(0, log.EarlierLogsOff);
        Assert.Equal((HostEvent.Paused, new DateTime(2026, 12, 13, 9, 0, 1, DateTimeKind.Utc)), log.Last);
    }

    [Fact]
    public void LogsTurnedOffAfterAStartLeaveItsEndingNotKnownRatherThanACrash()
    {
        string newer = Lines(
            "2026/12/12 07:00:00" + Began,
            "2026/12/12 07:00:01 host: starting the proxy (run 1, people at once 5)",
            "2026/12/12 08:00:00 host: logs are off: nothing more is written to the log or the crash log",
            "2026/12/14 07:00:00" + Began,
            "2026/12/14 07:00:01 host: logs are off: nothing more is written to the log or the crash log");
        SharingLog log = SharingRecord.Count(null, Bytes(newer));
        Assert.Equal(0, log.EarlierNoEnding);
        Assert.Equal(1, log.EarlierLogsOff);
        Assert.True(log.LogsOffSince);
        string text = SharingRecord.Section(new SharingFacts { WindowsSaid = true, LogState = SharingLogState.Read, Log = log, CrashRecords = 0 });
        Assert.Contains("  It last started at 14 Dec 2026 07:00 UTC or later.", text, StringComparison.Ordinal);
        Assert.Contains("  Logs were off for part of that time, so some of it, a start included, may not be in the log.", text, StringComparison.Ordinal);
        Assert.Contains("logs were off, so how it ended is not known, 1 time", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AStartWhileLogsWereOffIsNotGivenAsTheLastStartAndItsEndingIsNotTakenForAnEarlierOnes()
    {
        // A starts and turns logs off; Windows starts B with logs off, so B writes no first line; B turns them on and later stops
        string newer = Lines(
            "2026/12/12 07:00:00" + Began,
            "2026/12/12 08:00:00 host: logs are off: nothing more is written to the log or the crash log",
            "2026/12/13 09:00:00 host: logs are on again",
            "2026/12/13 10:00:00 host: stopped",
            "2026/12/14 07:00:00" + Began);
        SharingLog log = SharingRecord.Count(null, Bytes(newer));
        Assert.Equal(0, log.EarlierStopped);   // the stop may be B's, so A's ending is not known
        Assert.Equal(1, log.EarlierLogsOff);

        SharingLog afterOff = SharingRecord.Count(null, Bytes(Lines(
            "2026/12/12 07:00:00" + Began,
            "2026/12/12 08:00:00 host: logs are off: nothing more is written to the log or the crash log",
            "2026/12/13 09:00:00 host: logs are on again")));
        Assert.True(afterOff.LogsOffSince);
        string text = SharingRecord.Section(new SharingFacts { WindowsSaid = true, LogState = SharingLogState.Read, Log = afterOff, CrashRecords = 0 });
        Assert.Contains("  It last started at 12 Dec 2026 07:00 UTC or later.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("It last started 12 Dec", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AStampedLineInsideAnotherMessageIsNotCounted()
    {
        // the program writes every line of a message after its first indented (snowflake/host/logcap.go, laterLineIndent), so a client's
        // text shaped like one of its own lines does not start the line
        string newer = Lines(
            "2026/12/13 07:00:00" + Began,
            "2026/12/13 07:00:05 error: bad offer",
            "  2026/12/13 07:00:05 host: SGC Labs Snowflake host forged",
            "  2026/12/13 07:00:05 host: the proxy could not run: forged",
            "  2026/12/13 07:00:05 host: stopped");
        SharingLog log = SharingRecord.Count(null, Bytes(newer));
        Assert.Equal(new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Utc), log.LastStart);
        Assert.Equal(0, log.RunsFailed);
        Assert.Equal(0, log.EarlierNoEnding + log.EarlierStopped);
        Assert.Equal(HostEvent.Began, log.Last?.Event);
    }

    [Fact]
    public void ALogWhoseLastStartIsOlderThanItsOldestLineSaysSo()
    {
        SharingLog log = SharingRecord.Count(null, Bytes(Lines("2026/12/12 07:00:01 host: starting the proxy (run 9, people at once 5)")));
        Assert.Null(log.LastStart);
        Assert.Equal(1, log.RunsStarted);
        string text = SharingRecord.Section(new SharingFacts { WindowsSaid = true, LogState = SharingLogState.Read, Log = log, CrashRecords = 0 });
        Assert.Contains("  It started before the oldest line kept.", text, StringComparison.Ordinal);
        Assert.Contains("  Since then sharing started 1 time, was stopped 0 times, and stopped by itself with a problem 0 times.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSectionSaysWhatWindowsAndTheProgramSayInFixedWords()
    {
        SharingFacts facts = new()
        {
            WindowsSaid = true,
            Status = new ServiceStatus(1, 0),
            Config = new ServiceConfig(@"D:\Programs\secret\snowflake.exe", 2, true),
            Reading = new SnowflakeReading { State = ProxyState.Error, Starts = 3, NatType = "secret" },
            LogState = SharingLogState.Read,
            Log = SharingRecord.Count(null, Bytes(Lines("2026/12/13 07:00:00" + Began, "2026/12/13 07:00:01 host: starting the proxy (run 1, people at once 5)"))),
            CrashRecords = 1,
            NewestCrash = new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Utc),
        };
        string text = SharingRecord.Section(facts);
        Assert.Equal(
            "\r\nThe sharing program, when this record was made\r\n\r\n" +
            "This says what Windows and the sharing program said about it. It is made only from a fixed list of words and numbers: nothing is copied from its log.\r\n\r\n" +
            "What Windows says:\r\n  It is stopped.\r\n  Windows starts it a short while after Windows starts.\r\n\r\n" +
            "What the sharing program says:\r\n  Something went wrong.\r\n  Sharing started 3 times since the sharing program started.\r\n\r\n" +
            "The sharing program's log:\r\n  The oldest line kept is from 13 Dec 2026 07:00 UTC.\r\n  It last started 13 Dec 2026 07:00 UTC.\r\n" +
            "  Since then sharing started 1 time, was stopped 0 times, and stopped by itself with a problem 0 times.\r\n" +
            "  The newest line: sharing started, 13 Dec 2026 07:00 UTC.\r\n\r\n" +
            "Crash log:\r\n  There is one, last changed 13 Dec 2026 07:00 UTC. Only an administrator can open it.\r\n",
            text);
        foreach (string leaked in Leaks) { Assert.DoesNotContain(leaked, text, StringComparison.OrdinalIgnoreCase); }
    }

    [Theory]
    [InlineData(2, false, "Windows starts it when Windows starts.")]
    [InlineData(2, true, "Windows starts it a short while after Windows starts.")]
    [InlineData(3, false, "Windows starts it only when asked to.")]
    [InlineData(4, false, "It is switched off in Windows, so it cannot start.")]
    [InlineData(9, false, "It has a start type this version does not know.")]
    public void EveryStartTypeHasItsSentence(int code, bool delayed, string said) =>
        Assert.Equal(said, SharingRecord.StartSentence(new ServiceConfig("x", code, delayed)));

    [Fact]
    public void EveryStateHasWordsAndNoneIsANumber()
    {
        foreach (ProxyState s in Enum.GetValues<ProxyState>()) { Assert.False(string.IsNullOrWhiteSpace(SharingRecord.Say(s))); }
        foreach (HostEvent e in Enum.GetValues<HostEvent>()) { Assert.DoesNotContain("does not know", SharingRecord.Say(e), StringComparison.Ordinal); }
        for (int state = 1; state <= 7; state++) { Assert.DoesNotContain("does not know", SharingRecord.Say(new ServiceStatus(state, 0)), StringComparison.Ordinal); }
        Assert.Equal("in a state this version does not know", SharingRecord.Say(new ServiceStatus(99, 0)));
        Assert.Equal("in a state this version does not know", SharingRecord.Say((ProxyState)99));
    }

    private static string Proxy(TestFolder folder, string conf)
    {
        string root = folder.MakeDirectory("Snowflake");
        folder.MakeFile(@"Snowflake\snowflake.conf", conf);
        return root;
    }

    private static SharingFacts Gather(string root, IServiceQuery? query = null, SnowflakeReading? reading = null) =>
        SharingRecord.Gather(query ?? Running, "SgcSnowflake", root, Path.Combine(root, "snowflake.conf"), () => reading);

    [Fact]
    public void WithLogsKeptTheLogAndWhetherThereIsACrashLogAreRead()
    {
        using TestFolder folder = new();
        string root = Proxy(folder, "MetricsPort=2000\r\n");
        folder.MakeFile(@"Snowflake\data\snowflake.log", Lines("2026/12/13 07:00:00" + Began));
        folder.MakeFile(@"Snowflake\data\crash.log", "panic: secret at C:/Users/alice");
        folder.MakeFile(@"Snowflake\data\crash.log.1", "");   // empty: scrubbed with nothing in it, not a crash
        SharingFacts facts = Gather(root, reading: new SnowflakeReading { State = ProxyState.Running, Starts = 1 });
        Assert.Equal(SharingLogState.Read, facts.LogState);
        Assert.Equal(1, facts.CrashRecords);
        Assert.NotNull(facts.NewestCrash);
        string text = SharingRecord.Section(facts);
        Assert.Contains("  It is running.", text, StringComparison.Ordinal);
        Assert.Contains("  Sharing.", text, StringComparison.Ordinal);
        Assert.Contains("  It last started 13 Dec 2026 07:00 UTC.", text, StringComparison.Ordinal);
        Assert.Contains("  There is one, last changed ", text, StringComparison.Ordinal);
        foreach (string leaked in Leaks) { Assert.DoesNotContain(leaked, text, StringComparison.OrdinalIgnoreCase); }
    }

    [Fact]
    public void WithLogsTurnedOffNeitherLogIsReadAndTheRecordSaysWhy()
    {
        using TestFolder folder = new();
        string root = Proxy(folder, "MetricsPort=2000\r\nKeepLogs=0\r\n");
        folder.MakeFile(@"Snowflake\data\snowflake.log", Lines("2026/12/13 07:00:00" + Began));
        folder.MakeFile(@"Snowflake\data\crash.log", "panic");
        SharingFacts facts = Gather(root);
        Assert.Equal(SharingLogState.TurnedOff, facts.LogState);
        Assert.Null(facts.Log);
        Assert.Null(facts.CrashRecords);
        string text = SharingRecord.Section(facts);
        Assert.Contains("  Logs are turned off in Settings, so its log and crash log were not read.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Crash log:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("13 Dec", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsThatCannotBeReadAreNotTakenAsLogsKept()
    {
        using TestFolder folder = new();
        string root = Proxy(folder, "this is not a settings file");
        folder.MakeFile(@"Snowflake\data\snowflake.log", Lines("2026/12/13 07:00:00" + Began));
        SharingFacts facts = Gather(root);
        Assert.Equal(SharingLogState.ChoiceNotKnown, facts.LogState);
        Assert.Contains("  Its settings could not be read, so its log and crash log were not read.", SharingRecord.Section(facts), StringComparison.Ordinal);
    }

    [Fact]
    public void NoLogAndNoCrashLogAreSaidPlainly()
    {
        using TestFolder folder = new();
        string root = Proxy(folder, "MetricsPort=2000\r\n");
        SharingFacts facts = Gather(root);
        Assert.Equal(SharingLogState.NoLog, facts.LogState);
        Assert.Equal(0, facts.CrashRecords);
        string text = SharingRecord.Section(facts);
        Assert.Contains("  There is no log.", text, StringComparison.Ordinal);
        Assert.Contains("Crash log:\r\n  There is none.", text, StringComparison.Ordinal);
        Assert.Contains("What the sharing program says:\r\n  It did not answer.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALogOverTheSizeCapIsNotReadAndSaidSo()
    {
        using TestFolder folder = new();
        string root = Proxy(folder, "MetricsPort=2000\r\n");
        File.WriteAllBytes(folder.MakeFile(@"Snowflake\data\snowflake.log"), new byte[SharingRecord.MostLogBytes + 1]);
        Assert.Equal(SharingLogState.NotReadable, Gather(root).LogState);
    }

    [Fact]
    public void WhatWindowsWillNotSayIsSaidSoAndAMissingServiceIsNotSetUp()
    {
        using TestFolder folder = new();
        string root = Proxy(folder, "MetricsPort=2000\r\n");
        Assert.Contains("What Windows says:\r\n  Windows did not say.", SharingRecord.Section(Gather(root, new Windows(null, null, refuseStatus: true))), StringComparison.Ordinal);
        Assert.Contains("  It is running.\r\n  Windows did not say when it starts it.", SharingRecord.Section(Gather(root, new Windows(new ServiceStatus(4, 1), null, refuseConfig: true))), StringComparison.Ordinal);
        Assert.Contains("What Windows says:\r\n  The sharing program is not set up on this PC.", SharingRecord.Section(Gather(root, new Windows(null, null))), StringComparison.Ordinal);
    }

    [Fact]
    public void AStatusPageThatThrowsIsTakenAsNoAnswer()
    {
        using TestFolder folder = new();
        string root = Proxy(folder, "MetricsPort=2000\r\n");
        SharingFacts facts = SharingRecord.Gather(Running, "SgcSnowflake", root, Path.Combine(root, "snowflake.conf"), () => throw new HttpRequestException("refused"));
        Assert.Null(facts.Reading);
    }

    [Fact]
    public void TheSectionIsPlainAsciiWithWindowsLineEndings()
    {
        SharingFacts facts = new() { WindowsSaid = true, Status = new ServiceStatus(4, 1), Config = new ServiceConfig("x", 3, false), Reading = new SnowflakeReading { State = ProxyState.PausedByCap }, LogState = SharingLogState.NoLog, CrashRecords = 2, NewestCrash = DateTime.UtcNow };
        string text = SharingRecord.Section(facts);
        Assert.All(text, c => Assert.True(c < 0x80));
        Assert.DoesNotContain("\n", text.Replace("\r\n", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("There are 2, the newest last changed ", text, StringComparison.Ordinal);
    }
}
