// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the documents put in quotation marks is what Puddle Jumper says (#235, #220). The release plan told a person to look for "Ready" and "Puddle Jumper is helping N people right now", and the
/// facts file quoted two network sentences, long after the app's words had changed; <see cref="PjProseNamesTests"/> holds the names of buttons only, so nothing noticed. Here every quoted text in
/// <see cref="Documents"/> must be a sentence the program gives now (read from its constants and from the summaries it builds for every state), a name it shows (<see cref="PjUiNames"/>), or one of
/// the few texts in <see cref="NotTheApps"/>, each listed with whose words it is. A document that quotes an old sentence, or a sentence that is changed in the code, fails.
/// </summary>
public sealed class PjQuotedSentencesTests
{
    /// <summary>A number of people no document says, so that "Helping N people" in a document can be held to the sentence with any number.</summary>
    private const int AnyNumber = 7919;

    private static readonly Lazy<HashSet<string>> Words = new(Collect);

    private static IEnumerable<string> Documents() =>
    [
        "docs/release-puddle-jumper.md",
        "docs/proxy-host-facts.md",
        "docs/puddle-jumper-store-listing.md",
        "docs/elevated-helper.md",
        .. Directory.EnumerateFiles(Repo.File("docs"), "release-notes-puddle-jumper-*.md").Select(f => "docs/" + Path.GetFileName(f)).Order(StringComparer.Ordinal),
    ];

    /// <summary>Quoted texts that are not Puddle Jumper's words, with whose they are. One that no document quotes any more is to be taken out (a test says so).</summary>
    private static readonly Dictionary<string, string> NotTheApps = new(StringComparer.Ordinal)
    {
        // sections and tables of the documents themselves
        ["What the virtual machine run showed"] = "a section of the packaging page",
        ["Still not verified"] = "a list in the packaging page",
        ["Uninstall and the proxy"] = "a section of the packaging page",
        ["What the owner still must do to publish"] = "a section of the packaging page",
        ["Signing"] = "a section of the packaging page",
        ["Updates: absent, on purpose"] = "a section of the packaging page",
        ["What the MSI does"] = "a section of the packaging page",
        ["What it shares"] = "a section of the release notes",
        ["Removal by the installer"] = "a section of the helper page",
        ["Gaps that remain"] = "a section of the helper page",
        ["Country lists"] = "a section of the facts page",
        ["Tor's country lists"] = "a section of the notices file",
        ["Not verified"] = "a heading in issues",
        ["Early development. Not released."] = "the README's status line (checked below)",
        ["Fixed jobs ... add or update the list of countries ... update the sharing program"] = "a sentence of the listing, in its own table",
        ["none in 0.9.0"] = "one of the plan's decisions",
        ["updates"] = "one of the plan's decisions",
        // words the rules of writing are about
        ["the proxy program"] = "a word of the plan",
        ["the proxy"] = "a word the app does not say",
        ["proxy"] = "a word the listing does not say",
        ["Snowflake proxy"] = "a tag of the listing",
        ["Snowflake"] = "a name",
        ["Tor"] = "a name",
        ["Stargate"] = "a word that is never used",
        ["official"] = "a word that is never used",
        ["not made by the Tor Project"] = "words that must stay in release text",
        ["Not made by the Tor Project"] = "the listing's own sentence",
        ["is not made by the Tor Project"] = "the listing's own sentence",
        ["is not made, endorsed or supported by the Tor Project"] = "the listing's own sentence",
        // Windows, and other programs and pages
        ["Midway"] = "a name Windows shows",
        ["Midway Snowflake proxy"] = "a name Windows shows",
        ["SGC Labs"] = "a file property",
        ["Skipped"] = "what the test runner writes",
        ["Publisher: Unknown"] = "Windows' permission prompt",
        ["Windows protected your PC"] = "SmartScreen",
        ["already released in the form to be signed"] = "SignPath's conditions",
        ["Pluggable transports"] = "a section of the awesome-tor list",
        ["standalone (not browser-based)"] = "the Tor Project's README",
        ["Error polling broker"] = "a log line of the proxy library",
        ["no GeoIP files set: countries show as ??"] = "a log line of the host",
        ["the GeoIP files could not be read, countries show as ??"] = "a log line of the host",
        ["unknown key"] = "an error of the host",
        ["off"] = "a state of the host",
        ["Using specified additional deps.json"] = "a trace line of .NET",
        // wording that is named because it is not used, or was what the code got wrong
        ["N connections finished, X traffic"] = "wording that must not be used",
        ["works with everyone"] = "wording that must not be used",
        ["continues by itself when a new period starts"] = "the older sentence, named as untrue",
        ["did not answer"] = "what a person saw before a fix",
        ["put back"] = "what the code could wrongly say before a fix",
        ["no program of the person's can pass itself off"] = "a claim that was corrected",
        ["removing is resumable"] = "a claim that was corrected",
        ["something else"] = "what the vocabulary writes for a value off its list",
        ["not valid"] = "what the message reader says, in short",
        ["continue whatever it returns"] = "a flag of Windows Installer's",
        ["no log"] = "what a missing settings file counts as",
        ["i"] = "the small button of a setting",
    };

    // ---- what the app says ----

    /// <summary>A text with <see cref="AnyNumber"/> written as N, however the culture writes it.</summary>
    private static string AnyNumberAsN(string text) =>
        text.Replace(AnyNumber.ToString("N0", CultureInfo.CurrentCulture), "N", StringComparison.Ordinal).Replace(AnyNumber.ToString(CultureInfo.InvariantCulture), "N", StringComparison.Ordinal);

    /// <summary>A text as it is compared: no white space round it, no full stop or ellipsis at its end.</summary>
    private static string Key(string text) => text.Trim().TrimEnd('.', '…', ' ');

    private static HashSet<string> Collect()
    {
        HashSet<string> words = new(StringComparer.Ordinal);
        foreach (string text in Texts().Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            string said = AnyNumberAsN(text);
            _ = words.Add(Key(said));
            string[] sentences = Regex.Split(said, @"(?<=[.?!])\s+", RegexOptions.CultureInvariant);
            for (int from = 0; from < sentences.Length; from++)
            {
                for (int to = from; to < sentences.Length; to++) { _ = words.Add(Key(string.Join(" ", sentences[from..(to + 1)]))); }   // any run of whole sentences
                // the start of a sentence up to a comma, when it is long enough to be only that sentence
                for (int comma = sentences[from].IndexOf(','); comma >= 0; comma = sentences[from].IndexOf(',', comma + 1))
                {
                    if (sentences[from][..comma].Split(' ').Length >= 8) { _ = words.Add(Key(sentences[from][..comma])); }
                }
            }
        }
        return words;
    }

    /// <summary>Every sentence the program can show, from the code.</summary>
    private static IEnumerable<string> Texts()
    {
        foreach (SnowflakeSummary s in Summaries())
        {
            yield return s.Headline;
            yield return s.Line;
            yield return s.More;
        }
        foreach (SnowflakeSummary.Figure figure in SnowflakeSummary.Figures(new SnowflakeReading { DayConnections = 5, DayKB = 350 }))
        {
            yield return figure.Label;
            yield return figure.Detail;
        }
        foreach (ControlResult r in Enum.GetValues<ControlResult>()) { yield return SnowflakeServiceControl.Sentence(r); }
        foreach (string note in MainWindow.AllNotes) { yield return note; }
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            yield return q.Copy.Question;
            yield return q.Copy.Line;
            yield return q.Copy.More;
        }
        foreach (string p in SetupNotice.Lines.Concat(SetupNotice.ParagraphsFor(true)).Concat(SetupNotice.ParagraphsFor(false))) { yield return p; }
        foreach (ElevatedWhy why in ElevatedReasons.All) { yield return ElevatedReasons.Say(why); }
        foreach (SupportStep step in Enum.GetValues<SupportStep>()) { yield return SupportVocabulary.SentenceOf(step); }   // the progress window's sentences
        foreach (SupportError e in Enum.GetValues<SupportError>()) { yield return RecordWords(e); }
        foreach (GeoIpState state in Enum.GetValues<GeoIpState>())
        {
            GeoIpReport report = new(state, new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc), true);
            yield return report.Headline;
            yield return report.Sentence;
        }
        yield return CountryNames.Sentence([new CountryCount("AU", 1)]);
        // the words the windows' XAML sets itself (the notes behind a setting's "i", the help a screen reader gives)
        foreach (string file in Directory.EnumerateFiles(Repo.Src("PuddleJumper.App"), "*.xaml", SearchOption.AllDirectories))
        {
            string xaml = Regex.Replace(File.ReadAllText(file), "<!--.*?-->", string.Empty, RegexOptions.Singleline | RegexOptions.CultureInvariant);
            foreach (Match m in Regex.Matches(xaml, @"\b(?:Text|Content|AutomationProperties\.HelpText)=""([^""{]+)""", RegexOptions.CultureInvariant)) { yield return m.Groups[1].Value; }
        }
        foreach (Type t in new[]
        {
            typeof(MainWindow), typeof(SettingsWindow), typeof(AboutWindow), typeof(SupportReportFile), typeof(AppShell), typeof(AppUninstall), typeof(UpdatedWhileOpen),
            typeof(SharingNotice), typeof(PauseNotes), typeof(SetupNotice), typeof(ElevatedLauncher), typeof(ElevatedRunner), typeof(ElevatedFlow),
        })
        {
            foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.IsLiteral && f.FieldType == typeof(string)))
            {
                yield return (string)f.GetRawConstantValue()!;
            }
        }
    }

    /// <summary>What the record for troubleshooting says for a kind of failure (<c>SupportReport.Say</c>, which is the library's own).</summary>
    private static string RecordWords(SupportError error)
    {
        MethodInfo say = typeof(SupportReport).GetMethod("Say", BindingFlags.Static | BindingFlags.NonPublic, [typeof(SupportError)]) ?? throw new InvalidOperationException("SupportReport.Say(SupportError) is gone");
        return (string)say.Invoke(null, [error])!;
    }

    /// <summary>Every summary: the fixed ones, and the one for each state, number of people, network type and server answer.</summary>
    private static IEnumerable<SnowflakeSummary> Summaries()
    {
        foreach (PropertyInfo p in typeof(SnowflakeSummary).GetProperties(BindingFlags.Static | BindingFlags.Public).Where(p => p.PropertyType == typeof(SnowflakeSummary)))
        {
            yield return (SnowflakeSummary)p.GetValue(null)!;
        }
        yield return SnowflakeSummary.Of(null);
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            foreach (int people in new[] { 0, 1, 3, AnyNumber })
            {
                foreach (string nat in new[] { "unknown", "open", "moderate" })
                {
                    foreach (bool broker in new[] { true, false })
                    {
                        foreach (bool bridge in new[] { true, false })
                        {
                            yield return SnowflakeSummary.Of(new SnowflakeReading { State = state, ClientsNow = people, NatType = nat, BrokerOk = broker, BridgeOk = bridge });
                        }
                    }
                }
            }
        }
    }

    // ---- what the documents quote ----

    private sealed record Quote(string File, int Line, string Text);

    /// <summary>The texts in quotation marks, outside code.</summary>
    private static List<Quote> QuotesIn(string file, string document)
    {
        List<Quote> quotes = [];
        bool fenced = false;
        int line = 0;
        foreach (string raw in document.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            line++;
            if (raw.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; continue; }
            if (fenced) { continue; }
            string text = Regex.Replace(raw, "`[^`]*`", "`", RegexOptions.CultureInvariant);
            foreach (Match m in Regex.Matches(text, "\"([^\"]+)\"", RegexOptions.CultureInvariant)) { quotes.Add(new(file, line, m.Groups[1].Value)); }
        }
        return quotes;
    }

    private static bool IsTheApps(string quote) => Words.Value.Contains(Key(quote)) || PjUiNames.Real.Contains(UiNameScan.Key(quote));

    private static List<Quote> All() => [.. Documents().SelectMany(d => QuotesIn(d, File.ReadAllText(Repo.File(d))))];

    [Fact]
    public void EverythingTheDocumentsQuoteIsWhatTheAppSaysNowOrIsListedAsSomeoneElses()
    {
        string[] wrong = [.. All().Where(q => !IsTheApps(q.Text) && !NotTheApps.ContainsKey(q.Text)).Select(q => $"{q.File}:{q.Line}: \"{q.Text}\"")];
        Assert.True(wrong.Length == 0, "These quoted texts are not what Puddle Jumper says now. Quote the sentence in the code, or (when they are not the app's words) add them to NotTheApps:\n" + string.Join("\n", wrong));
    }

    [Fact]
    public void EveryTextListedAsSomeoneElsesIsStillQuotedSomewhere()
    {
        HashSet<string> quoted = [.. All().Select(q => q.Text)];
        string[] gone = [.. NotTheApps.Keys.Where(k => !quoted.Contains(k))];
        Assert.True(gone.Length == 0, "No document quotes these any more: take them out of NotTheApps:\n" + string.Join("\n", gone));
        Assert.Contains(NotTheApps.Keys.First(k => k.StartsWith("Early", StringComparison.Ordinal)), File.ReadAllText(Repo.File("src/PuddleJumper.App/README.md")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheLiveRunInThePlanNamesTheHeadlinesAPersonWillSee()
    {
        // not only "what is quoted is right" but "what must be looked for is quoted": the run's step would pass the test above by quoting nothing
        string[] quoted = [.. All().Where(q => q.File == "docs/release-puddle-jumper.md").Select(q => q.Text)];
        SnowflakeReading running = new() { State = ProxyState.Running, BrokerOk = true, BridgeOk = true };
        Assert.Contains(SnowflakeSummary.StartingUp.Headline, quoted);
        Assert.Contains(SnowflakeSummary.Of(running).Headline, quoted);
        Assert.Contains(AnyNumberAsN(SnowflakeSummary.Of(running with { ClientsNow = AnyNumber }).Headline), quoted);
        Assert.Contains(SnowflakeSummary.Of(running with { NatType = "open" }).More, quoted);
        Assert.Contains(SnowflakeSummary.Of(running with { NatType = "strict" }).Line, quoted);
        Assert.Contains(SnowflakeSummary.Of(running).More, quoted);   // what is said while the network is not known
    }

    [Fact]
    public void TheFactsPageQuotesTheThreeNetworkSentences()
    {
        string[] quoted = [.. All().Where(q => q.File == "docs/proxy-host-facts.md").Select(q => q.Text)];
        SnowflakeReading running = new() { State = ProxyState.Running, BrokerOk = true, BridgeOk = true };
        Assert.Contains(SnowflakeSummary.Of(running with { NatType = "open" }).More, quoted);
        Assert.Contains(SnowflakeSummary.Of(running with { NatType = "moderate" }).More, quoted);
        Assert.Contains(SnowflakeSummary.Of(running with { NatType = "moderate" }).Line, quoted);
        Assert.Contains(SnowflakeSummary.Of(running).More, quoted);
    }

    // ---- the check can fail ----

    [Theory]
    [InlineData("Ready")]
    [InlineData("Puddle Jumper is helping N people right now")]
    [InlineData("not checked yet")]
    [InlineData("suits every kind of visitor")]
    [InlineData("suits fewer kinds of visitor")]
    [InlineData("Ready, but this network suits fewer kinds of visitor")]
    [InlineData("Sharing is not set up on this PC yet.")]
    [InlineData("since the proxy last started up")]
    [InlineData("If the proxy is running, it stops for a moment and starts again")]
    [InlineData("Save a support report")]
    [InlineData("helping 3 people")]
    public void AnOldOrMadeUpSentenceIsNotTheApps(string quote)
    {
        Quote found = Assert.Single(QuotesIn("made-up.md", "Text.\r\n\r\nThe window says \"" + quote + "\" then.\r\n"));
        Assert.Equal((3, quote), (found.Line, found.Text));
        Assert.False(IsTheApps(found.Text), quote);
        Assert.False(NotTheApps.ContainsKey(found.Text), quote);
    }

    [Theory]
    [InlineData("Starting up")]
    [InlineData("Ready to share")]
    [InlineData("Helping N people")]
    [InlineData("Helping 3 people")]
    [InlineData("Helping 1 person")]
    [InlineData("Not running")]
    [InlineData("Sharing is not set up yet.")]
    [InlineData("This is normal, not a fault")]
    [InlineData("Start when I sign in to Windows")]
    [InlineData("Remove Puddle Jumper...")]
    [InlineData("This copy of the app is running from a folder that is not safe for making changes to your PC, such as Downloads.")]
    [InlineData("This copy of the app is running from a folder that is not safe for making changes to your PC")]
    public void ASentenceOrANameOfTheAppIsFound(string quote) => Assert.True(IsTheApps(quote), quote);

    [Fact]
    public void ATextInCodeIsNotAQuote()
    {
        Assert.Empty(QuotesIn("made-up.md", "It is `\"Ready\"` here.\n```\nsay \"Ready\"\n```\n"));
        Assert.Equal(["Ready"], QuotesIn("made-up.md", "```\n\"code\"\n```\nand \"Ready\" here").Select(q => q.Text));
    }

    // ---- words of these documents that no mark shows ----

    [Fact]
    public void NoneOfTheseDocumentsCallsTheRecordASupportReport()
    {
        // the name scan reads marked names only; "save a support report from About" was in plain words (#277)
        foreach (string d in Documents().Append("src/PuddleJumper.App/README.md").Append("docs/packaging-puddle-jumper.md"))
        {
            Assert.DoesNotContain("support report", File.ReadAllText(Repo.File(d)), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheListingSaysSnowflakeNeverOfficialAndProxyOnlyInItsTag()
    {
        string[] parts = Regex.Split(File.ReadAllText(Repo.File("docs/puddle-jumper-store-listing.md")).Replace("\r\n", "\n", StringComparison.Ordinal), @"\n---\n");
        Assert.Equal(3, parts.Length);   // the rules, the listing, the sources
        string listing = parts[1];
        string Section(string title) => Regex.Match(listing, @"\n## " + Regex.Escape(title) + @"[^\n]*\n(.*?)(?=\n## |\z)", RegexOptions.Singleline).Groups[1].Value;
        string tags = Section("Tags");
        Assert.Contains("Snowflake", Section("Short description"), StringComparison.Ordinal);
        Assert.Contains("Snowflake", Section("Long description"), StringComparison.Ordinal);
        Assert.Contains("Snowflake,", tags, StringComparison.Ordinal);
        Assert.DoesNotContain("Snowflake", Section("Name"), StringComparison.Ordinal);
        Assert.DoesNotContain("Tor", Section("Name"), StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?i)\bofficial", listing);
        Assert.Contains("Not made by the Tor Project.", Section("Short description"), StringComparison.Ordinal);
        Assert.Contains("is not made by the Tor Project", Section("Long description"), StringComparison.Ordinal);
        Assert.Contains("is not made, endorsed or supported by the Tor Project", Section("Long description"), StringComparison.Ordinal);
        Assert.Equal(1, Regex.Count(listing, @"(?i)\bprox(y|ies)\b"));
        Assert.Contains("Snowflake proxy", tags, StringComparison.Ordinal);
        Assert.Contains("the one exception is the tag \"Snowflake proxy\"", parts[0], StringComparison.Ordinal);
    }

    [Fact]
    public void TheNotesAndTheListingCountTheHelpersJobsAsTheAllowlistDoes()
    {
        Assert.Equal(5, SnowflakeOperations.Allowlist(AppContext.BaseDirectory).Count);
        string notes = File.ReadAllText(Repo.File(Documents().Single(d => d.EndsWith("0.9.0.md", StringComparison.Ordinal))));
        Assert.Contains("does one of five jobs", notes, StringComparison.Ordinal);
        Assert.Contains("| Five jobs, one at a time", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("Four jobs", notes, StringComparison.Ordinal);
        Assert.Contains("does five fixed jobs (set up, change settings, remove, add or update the list of countries, and update the sharing program)", File.ReadAllText(Repo.File("docs/puddle-jumper-store-listing.md")), StringComparison.Ordinal);
    }
}
