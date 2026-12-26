// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>The Connections window as the app fills it: from a look at sharing, by the same rules.</summary>
internal static class ConnectionsScenes
{
    /// <summary>When the look at sharing was taken, on this PC's clock: always the same, so the pictures are too.</summary>
    internal static DateTimeOffset Taken => new(s_taken, TimeZoneInfo.Local.GetUtcOffset(s_taken));

    private static readonly DateTime s_taken = new(2026, 12, 24, 10, 42, 0, DateTimeKind.Unspecified);

    // these come first: Full is made from them
    private static readonly (long Connections, long MB)[] s_days =
    [
        (3, 310), (1, 60), (2, 150), (0, 0), (4, 390), (2, 130), (1, 110),
        (2, 240), (1, 70), (0, 0), (3, 420), (1, 40), (2, 210), (1, 120),
    ];

    /// <summary>A month that is over.</summary>
    internal static readonly PastMonth November = new(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 3_486_000, 52);

    /// <summary>The first month of sharing, begun part of the way through.</summary>
    internal static readonly PastMonth October = new(new DateOnly(2026, 10, 15), new DateOnly(2026, 10, 31), 940_000, 218);

    /// <summary>Where connections came from, one place not known.</summary>
    internal static readonly CountryCount[] Countries = [new("IR", 20), new("RU", 13), new("CN", 6), new("??", 2)];

    /// <summary>Everything the window can show at once: three people helped, two past months and the countries.</summary>
    internal static readonly SnowflakeReading Full = new()
    {
        State = ProxyState.Running,
        ClientsNow = 3,
        NatType = "unrestricted",
        BrokerOk = true,
        BridgeOk = true,
        DayConnections = 5,
        PeriodConnections = 41,
        DayKB = 1_200_000,
        PeriodKB = 4_600_000,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
        PastMonths = [November, October],
        Countries = Countries,
        PastDays = Days(29),
    };

    /// <summary>Finished days up to yesterday, a few of them with nothing counted: the sharing program has no entry for those.</summary>
    /// <param name="count">How many days back it begins.</param>
    internal static PastDay[] Days(int count)
    {
        DateOnly today = DateOnly.FromDateTime(s_taken);
        return [.. Enumerable.Range(1, count).Reverse()
            .Select(back => (Day: today.AddDays(-back), Counted: s_days[back % s_days.Length]))
            .Where(day => day.Counted.Connections > 0)
            .Select(day => new PastDay(day.Day, day.Counted.MB * 1000, day.Counted.Connections))];
    }

    /// <summary>The window with a reading on show.</summary>
    /// <param name="reading">The reading, or null for sharing that did not answer.</param>
    /// <param name="countsOn">Whether the proxy counts by country.</param>
    internal static PjConnections With(SnowflakeReading? reading, bool countsOn = true) => Show(new PjConnections(), reading, countsOn);

    /// <summary>Shows a reading in a window that is already there.</summary>
    internal static PjConnections Show(PjConnections w, SnowflakeReading? reading, bool countsOn = true)
    {
        w.Apply(ConnectionNumbers.Of(new ProxyStatus().Show(reading, Taken), countsOn));
        return w;
    }
}
