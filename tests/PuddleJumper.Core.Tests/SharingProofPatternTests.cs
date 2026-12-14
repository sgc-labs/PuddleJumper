// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The installer test calls sharing proven when the window's status matches <c>sharing.prove.ready</c> in <c>docs/audit/lifecycle.json</c>
/// (sgc-labs/sgc-shared#115). The pattern is held here against what the window says in each running state, so a warning can never pass as proof.
/// </summary>
public sealed class SharingProofPatternTests
{
    private static Regex Ready()
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot.Path, "docs", "audit", "lifecycle.json")));
        string pattern = config.RootElement.GetProperty("sharing").GetProperty("prove").GetProperty("ready").GetString()!;
        return new Regex(pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));   // as PowerShell's -match, which the judge uses
    }

    // the start of the status area's spoken name, which is what the test reads: the headline, then the line
    private static string Said(SnowflakeReading reading)
    {
        SnowflakeSummary s = SnowflakeSummary.Of(reading);
        return s.Line.Length == 0 ? s.Headline : s.Headline + ". " + s.Line;
    }

    [Theory]
    [InlineData(0, "open")]
    [InlineData(0, "strict")]
    [InlineData(1, "open")]
    [InlineData(3, "strict")]
    public void SharingThatWorksIsProof(int people, string nat) =>
        Assert.Matches(Ready(), Said(new SnowflakeReading { State = ProxyState.Running, ClientsNow = people, NatType = nat }));

    [Theory]
    [InlineData(0, false, true, 0)]
    [InlineData(0, true, false, 0)]
    [InlineData(3, false, true, 0)]
    [InlineData(3, true, false, 0)]
    [InlineData(0, true, true, 1000)]
    public void AWarningIsNotProof(int people, bool broker, bool bridge, int unopened) =>
        Assert.DoesNotMatch(Ready(), Said(new SnowflakeReading { State = ProxyState.Running, ClientsNow = people, BrokerOk = broker, BridgeOk = bridge, UnopenedInARow = unopened }));
}
