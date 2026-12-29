// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The installer test calls sharing proven when the window's status matches <c>sharing.prove.ready</c> in <c>docs/audit/lifecycle.json</c>.
/// The pattern is held here against what the window says in each running state, so a warning can never pass as proof.
/// </summary>
public sealed class SharingProofPatternTests
{
    private static JsonElement Sharing()
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Join(RepoRoot.Path, "docs", "audit", "lifecycle.json")));
        return config.RootElement.GetProperty("sharing").Clone();
    }

    private static Regex Pattern(string part, string name) =>
        new(Sharing().GetProperty(part).GetProperty(name).GetString()!, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));   // as PowerShell's -match, which the judge uses

    private static Regex Ready() => Pattern("prove", "ready");

    // the start of the status area's spoken name, which is what the test reads: the headline, then the line
    private static string Said(SnowflakeSummary s) => s.Line.Length == 0 ? s.Headline : s.Headline + ". " + s.Line;

    private static string Said(SnowflakeReading reading) => Said(SnowflakeSummary.Of(reading));

    /// <summary>
    /// The test installs as the system, so no account sees the numbers yet, and an account that sees none is never told that sharing works.
    /// Settings names the account first, as it does for a person. The helper that does that on a new installation keeps no log, and a save with nothing changed
    /// starts no helper; so the monthly limit is turned on as well, and the helper that saves it writes the log the test asks for.
    /// Close is pressed only in the window that says the settings are saved (RefusalFixesTests holds its title); Settings closes with it.
    /// </summary>
    [Fact]
    public void TheAccountIsNamedInSettingsBeforeSharingIsStarted()
    {
        Assert.DoesNotMatch(Ready(), Said(SnowflakeSummary.SharingWithoutNumbers));
        Assert.DoesNotMatch(Ready(), Said(SnowflakeSummary.WithNumbers(SnowflakeSummary.SharingWithoutNumbers, new SharedNumbers(DateTimeOffset.UtcNow, 8, 350, new DateOnly(2026, 12, 1), 44, 4600) { ServersAnswered = false })));
        Assert.DoesNotMatch(Ready(), Said(SnowflakeSummary.SharingWithoutNumbers));
        Assert.Equal(["ASettings=^Settings$", "on:ALimitMonth=^Limit data each month$", "ASave=^Save$", "in[^Puddle Jumper: Settings are saved$]:AClose=^Close$", "AAction=^" + TrayModel.StartSharing + "$"],
            Sharing().GetProperty("rules").EnumerateArray().Select(r => r.GetString()!));
        Assert.Matches(Pattern("started", "before"), Said(SnowflakeSummary.ReadyToStart));
        string app = Path.Join(RepoRoot.Path, "src", "PuddleJumper.App");
        Assert.Matches("x:Name=\"ASettings\"[^>]* AutomationProperties.Name=\"Settings\"", File.ReadAllText(Path.Join(RepoRoot.Library, "src", "Sgc.Shell", "Design", "BrandParts.xaml")));
        string settings = File.ReadAllText(Path.Join(app, "SettingsWindow.xaml"));
        Assert.Matches("x:Name=\"ASave\"[^>]* Content=\"Save\"", settings);
        // the family's Switch is a check box to the test, which finds it by its spoken name; the words beside it are the same
        Assert.Matches("<d:Switch x:Name=\"ALimitMonth\"[^>]* AutomationProperties.Name=\"Limit data each month\"", settings);
        Assert.Matches("<TextBlock x:Name=\"AMonthWords\" Text=\"Limit data each month\"", settings);
        Assert.Matches("x:Name=\"AClose\"[^>]* Content=\"Close\"", File.ReadAllText(Path.Join(RepoRoot.Library, "src", "Sgc.Shell", "ProgressWindow.xaml")));
    }

    /// <summary>On a new installation the monthly limit is off, so the test can turn it on, and that is the one change there is to save.</summary>
    [Fact]
    public void TurningTheMonthlyLimitOnIsAChangeToSave()
    {
        SnowflakeSettingsForm form = new(SnowflakeSetup.StartingSettings);
        Assert.False(form.LimitMonth);
        Assert.Null(form.Changes());
        form.LimitMonth = true;
        Assert.Null(form.Problem);
        Assert.Equal(["capGB"], form.Changes()!.Keys);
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
