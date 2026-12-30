// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>
/// Where the proxy's connections came from: reading the proxy library's own per-country counter off the host's page, the country names,
/// and the one sentence the main window shows. The line format is the one the host's own Go test asserts (<c>snowflake\host\metrics_test.go</c>:
/// <c>tor_snowflake_proxy_connections_total{country="??"} 1</c>); a page of the host's own page code with real countries is read in <c>HostGoldenPageTests</c> (no live run on the network was captured).
/// </summary>
public sealed class CountryNamesTests
{
    private static string Page(params string[] countryLines) =>
        File.ReadAllText(Path.Join(AppContext.BaseDirectory, "TestData", "host-metrics-running.txt")) + "\n" +
        "# HELP tor_snowflake_proxy_connections_total The total number of connections handled by the snowflake proxy.\n# TYPE tor_snowflake_proxy_connections_total counter\n" +
        string.Join("\n", countryLines) + "\n";

    private static IReadOnlyList<CountryCount> Read(params string[] lines) => SnowflakeMetrics.Parse(Page(lines)).Countries;

    [Fact]
    public void ThePageGivesEachCountrysEndedConnections()
    {
        IReadOnlyList<CountryCount> c = Read(
            "tor_snowflake_proxy_connections_total{country=\"IR\"} 40",
            "tor_snowflake_proxy_connections_total{country=\"RU\"} 25",
            "tor_snowflake_proxy_connections_total{country=\"??\"} 3");
        Assert.Equal([new CountryCount("??", 3), new CountryCount("IR", 40), new CountryCount("RU", 25)], c);
    }

    [Fact]
    public void CodesAreUpperCasedAndAddedUp()
    {
        IReadOnlyList<CountryCount> c = Read("tor_snowflake_proxy_connections_total{country=\"ir\"} 2", "tor_snowflake_proxy_connections_total{country=\"IR\"} 5");
        Assert.Equal([new CountryCount("IR", 7)], c);
    }

    [Fact]
    public void AnythingThatIsNotATwoCharacterCodeOrHasNoConnectionsIsSkipped()
    {
        IReadOnlyList<CountryCount> c = Read(
            "tor_snowflake_proxy_connections_total{country=\"IRN\"} 4",
            "tor_snowflake_proxy_connections_total{country=\"I\"} 4",
            "tor_snowflake_proxy_connections_total{country=\"<b>\"} 4",
            "tor_snowflake_proxy_connections_total{country=\"CN\"} 0",
            "tor_snowflake_proxy_connections_total{other=\"CN\"} 9",
            "tor_snowflake_proxy_connections_total 9",
            "tor_snowflake_proxy_connections_totals{country=\"FR\"} 9",
            "tor_snowflake_proxy_connection_timeouts_total 9",
            "tor_snowflake_proxy_connections_total{country=\"DE\"} 1");
        Assert.Equal([new CountryCount("DE", 1)], c);
    }

    [Fact]
    public void APageWithNoCountryLinesHasNoCountries()
    {
        Assert.Empty(SnowflakeMetrics.Parse(File.ReadAllText(Path.Join(AppContext.BaseDirectory, "TestData", "host-metrics-running.txt"))).Countries);
    }

    [Fact]
    public void TooManyCountriesAreCapped()
    {
        string[] lines = [.. Enumerable.Range(0, 400).Select(i => $"tor_snowflake_proxy_connections_total{{country=\"{(char)('A' + (i / 26 % 26))}{(char)('A' + (i % 26))}\"}} 1")];
        IReadOnlyList<CountryCount> c = Read(lines);
        Assert.InRange(c.Count, 1, 300);
    }

    // ---- the sentence ----

    private static CountryCount C(string code, long n) => new(code, n);

    private static readonly string[] Others = ["TM", "BY", "MM", "EG", "SA", "AE", "TR", "VN", "PK"];

    [Fact]
    public void NoConnectionsMeansNoSentence()
    {
        Assert.Equal(string.Empty, CountryNames.Sentence([]));
        Assert.Equal(string.Empty, CountryNames.Sentence([C("IR", 0), C("??", 0)]));
    }

    [Fact]
    public void OneCountryIsNamed() =>
        Assert.Equal("Recent connections came from 1 country: Iran.", CountryNames.Sentence([C("IR", 12)]));

    [Fact]
    public void TwoOrThreeAreNamedBiggestFirstWithAnAnd()
    {
        Assert.Equal("Recent connections came from 2 countries: Russia and Iran.", CountryNames.Sentence([C("IR", 4), C("RU", 9)]));
        Assert.Equal("Recent connections came from 3 countries: China, Iran and the United States.", CountryNames.Sentence([C("US", 1), C("IR", 4), C("CN", 9)]));
    }

    [Fact]
    public void ManyCountriesAreCountedAndTheThreeBiggestNamed()
    {
        List<CountryCount> twelve = [C("IR", 50), C("RU", 40), C("CN", 30), .. Others.Select(c => C(c, 1))];
        Assert.Equal(12, twelve.Count);
        Assert.Equal("Recent connections came from 12 countries, most from Iran, Russia and China.", CountryNames.Sentence(twelve));
    }

    [Fact]
    public void TiedCountsAreOrderedByNameForAStableSentence() =>
        Assert.Equal("Recent connections came from 5 countries, most from China, Egypt and Iran.", CountryNames.Sentence([C("IR", 2), C("EG", 2), C("CN", 2), C("RU", 1), C("TM", 1)]));

    [Theory]
    [InlineData(3, 0, true)]
    [InlineData(4, 0, false)]    // half is not most
    [InlineData(3, 1, false)]    // nor is it when the rest came from places that are not known
    public void TheBiggestAreNamedOnlyWhenMostCameFromThem(int others, long notKnown, bool named)
    {
        List<CountryCount> counts = [C("IR", 2), C("RU", 1), C("CN", 1), .. Others.Take(others).Select(c => C(c, 1)), C("??", notKnown)];
        string s = CountryNames.Sentence(counts);
        string end = notKnown > 0 ? " Some came from places that are not known." : string.Empty;
        Assert.Equal($"Recent connections came from {others + 3} countries" + (named ? ", most from Iran, Belarus and China." : ".") + end, s);
    }

    [Fact]
    public void TwoCodesForOneCountryAreOneCountry()
    {
        Assert.Equal("Recent connections came from 1 country: the United Kingdom.", CountryNames.Sentence([C("GB", 3), C("UK", 1)]));
        Assert.Equal("Recent connections came from 2 countries: the United Kingdom and Iran.",
            CountryNames.Sentence([C("GB", 3), C("IR", 4), C("UK", 2)]));
    }

    [Fact]
    public void UnknownPlacesAreSaidButNotCounted()
    {
        Assert.Equal("Recent connections came from 1 country: Iran. Some came from places that are not known.", CountryNames.Sentence([C("IR", 3), C("??", 90)]));
        Assert.Equal("The countries people connected from are not known.", CountryNames.Sentence([C("??", 90)]));
    }

    [Fact]
    public void UnknownIsNeverInTheTopThree()
    {
        string s = CountryNames.Sentence([C("??", 4), C("IR", 3), C("RU", 2), C("CN", 1), C("EG", 1)]);
        Assert.Contains("4 countries, most from Iran, Russia and China", s, StringComparison.Ordinal);
        Assert.EndsWith("Some came from places that are not known.", s, StringComparison.Ordinal);
    }

    [Fact]
    public void NameGivesCountryOrLettersOrPlainWordsForUnknown()
    {
        Assert.Equal("ZZ", CountryNames.Name("ZZ"));
        Assert.Equal("Iran", CountryNames.Name("IR"));
        Assert.Equal("places that are not known", CountryNames.Name("??"));
        Assert.Contains("ZZ", CountryNames.Sentence([C("ZZ", 1)]), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSentenceIsPlainAndShortAndNeverSaysPeopleItCannotCount()
    {
        string s = CountryNames.Sentence([C("IR", 50), C("RU", 40), C("CN", 30), C("TM", 1), C("??", 2)]);
        Assert.InRange(s.Length, 1, 200);
        foreach (string jargon in new[] { "country code", "metric", "counter", "label", "helped", "people" })
        {
            Assert.DoesNotContain(jargon, s, StringComparison.OrdinalIgnoreCase);   // the proxy counts ended connections, not people (docs\proxy-host-facts.md)
        }
        Assert.Contains("Recent connections", s, StringComparison.Ordinal);   // true: its counter is in memory (the sharing program's, not the window's) (host.go: one upstream metrics set per process), not the month's
    }

    // ---- the names ----

    [Fact]
    public void EveryShippedGeoipCodeHasAName()
    {
        HashSet<string> shownAsLetters = ["??", "ZZ", "NT", "AB", "OS", "SU"];   // codes that are not countries today or are disputed: the letters are shown, not a guess at a name
        HashSet<string> used = [];
        foreach (string file in new[] { "geoip", "geoip6" })
        {
            foreach (string line in File.ReadLines(Path.Join(RepoRoot.Path, "assets", "geoip", file)))
            {
                if (line.Length == 0 || line[0] == '#') { continue; }
                int last = line.LastIndexOf(',');
                _ = used.Add(line[(last + 1)..].Trim());
            }
        }
        Assert.NotEmpty(used);
        string[] missing = [.. used.Where(c => !CountryNames.Codes.Contains(c) && !shownAsLetters.Contains(c)).Order(StringComparer.Ordinal)];
        Assert.True(missing.Length == 0, "no name for: " + string.Join(" ", missing));
    }

    [Fact]
    public void NamesAreWellFormed()
    {
        foreach (string code in CountryNames.Codes)
        {
            Assert.Matches("^[A-Z]{2}$", code);
            string name = CountryNames.Name(code);
            Assert.False(string.IsNullOrWhiteSpace(name), code);
            Assert.Equal(name.Trim(), name);
            Assert.All(name, ch => Assert.True(ch is >= ' ' and <= '~', code + ": " + name));   // plain letters: nothing a screen reader or the window font could drop
        }
        Assert.Equal("the United States", CountryNames.Name("US"));
        Assert.Equal("Russia", CountryNames.Name("RU"));
        Assert.Equal("China", CountryNames.Name("CN"));
    }
}
