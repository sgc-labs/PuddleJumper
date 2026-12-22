// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the documents put in quotation marks is what Puddle Jumper says. The release plan told a person to look for "Ready" and "Puddle Jumper is helping N people right now", and the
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

    /// <summary>
    /// Quoted texts that are not Puddle Jumper's words, with whose they are, for each document that quotes them: the same words quoted in another document must still be
    /// the app's (a short entry such as "put back" or "proxy" would otherwise let any later stale quote of it pass anywhere). One that its document no longer quotes is to
    /// be taken out (a test says so).
    /// </summary>
    private static readonly Dictionary<string, Dictionary<string, string>> NotTheApps = new(StringComparer.Ordinal)
    {
        ["docs/release-puddle-jumper.md"] = new(StringComparer.Ordinal)
        {
            ["Gaps that remain"] = "a section of the helper page",
            ["What the virtual machine run showed"] = "a section of the packaging page",
            ["Still to run in the virtual machines"] = "a list in the packaging page",
            ["To update, install the next version over this one."] = "the 0.8.0 beta page's words, as published",
            ["Steps to publish"] = "a section of the packaging page",
            ["Signing"] = "a section of the packaging page",
            ["What it shares"] = "a section of the release notes",
            ["Not verified"] = "a heading in issues",
            ["none in 0.9.0"] = "one of the plan's decisions",
            ["the proxy program"] = "a word of the plan",
            ["SGC Labs Snowflake proxy"] = "a name Windows shows",
            ["SGC Labs"] = "a file property",
            ["Skipped"] = "what the test runner writes",
            ["Publisher: Unknown"] = "Windows' permission prompt",
            ["Windows protected your PC"] = "SmartScreen",
            ["already released in the form to be signed"] = "SignPath's conditions",
            ["Pluggable transports"] = "a section of the awesome-tor list",
            ["An upgrade and the sharing program"] = "a section of the packaging page",
            ["The rule it sets for every later release"] = "a part of that section",
        },
        ["docs/proxy-host-facts.md"] = new(StringComparer.Ordinal)
        {
            ["Error polling broker"] = "a log line of the proxy library",
            ["Timed out waiting for client to open data channel."] = "a log line of the proxy library",
            ["no GeoIP files set: countries show as ??"] = "a log line of the host",
            ["the GeoIP files could not be read, countries show as ??"] = "a log line of the host",
            ["unknown key"] = "an error of the host",
            ["N connections finished, X traffic"] = "wording that must not be used",
            ["works with everyone"] = "wording that must not be used",
            ["continues by itself when a new period starts"] = "the older sentence, named as untrue",
        },
        ["docs/puddle-jumper-store-listing.md"] = new(StringComparer.Ordinal)
        {
            ["proxy"] = "a word the listing does not say",
            ["Snowflake proxy"] = "a tag of the listing",
            ["Snowflake"] = "a name",
            ["Tor"] = "a name",
            ["official"] = "a word that is never used",
        },
        ["docs/elevated-helper.md"] = new(StringComparer.Ordinal)
        {
            ["Firewall and network protection"] = "a page of Windows Security",
            ["Windows Firewall tools"] = "a page on Microsoft Learn",
            ["not all put back"] = "what a result of the helper's says, in short",
            ["What the virtual machine run showed"] = "a section of the packaging page",
            ["Still to run in the virtual machines"] = "a list in the packaging page",
            ["Uninstall and the proxy"] = "a section of the packaging page",
            ["Removal by the installer"] = "a section of the helper page",
            ["Gaps that remain"] = "a section of the helper page",
            ["The launcher"] = "a section of the helper page",
            ["Time limits"] = "a section of the helper page",
            ["the helper goes on without this program"] = "a comment in the launcher's code (main.go)",
            ["An update keeps the support log"] = "a decision in docs/decisions.md",
            ["try again"] = "words a refusal after approval leaves out",
            ["An upgrade and the sharing program"] = "a section of the packaging page",
            ["Country lists"] = "a section of the facts page",
            ["Tor's country lists"] = "a section of the notices file",
            ["Getting ready at the install"] = "a section of the helper page",
            ["Putting sharing right"] = "a section of the helper page",
            ["Commit Custom Actions"] = "a page of Microsoft Learn",
            ["UserSID property"] = "a page of Microsoft Learn",
            ["the user running the installation"] = "that page's words",
            ["A text file for someone helping you. Nothing is sent."] = "what the app says once it has Start and Stop (#278); the helper page is the library's own",
            ["There is nothing it can save yet."] = "what the app says once it has Start and Stop (#278); the helper page is the library's own",
            ["Nothing to save. Logs are turned off in Settings."] = "what the app says once it has Start and Stop (#278); the helper page is the library's own",
            ["The log file could not be saved there. Try another folder."] = "what the app says once it has Start and Stop (#278); the helper page is the library's own",
            ["It says what was done and when, and how sharing has run. It has no folders, account or computer names, or addresses."] = "what the app says once it has Start and Stop (#278); the helper page is the library's own",
            ["If sharing is on, it stops for a moment. Anyone you are helping moves to another volunteer."] = "what the app says once it has Start and Stop (#278); the helper page is the library's own",
            ["did not answer"] = "what a person saw before a fix",
            ["Windows' permission step did not finish, so nothing was changed. Try again."] = "what a person saw in a test run, before the wording changed",
            ["put back"] = "what the code could wrongly say before a fix",
            ["no program of the person's can pass itself off"] = "a claim that was corrected",
            ["removing is resumable"] = "a claim that was corrected",
            ["something else"] = "what the vocabulary writes for a value off its list",
            ["not valid"] = "what the message reader says, in short",
            ["Ended: a check refused to go ahead, so nothing was changed"] = "a line of the log file, put together from parts (SupportReport)",
            ["Why:"] = "the label of a line in the log file (SupportReport)",
            ["a reason this version does not know"] = "what the log file says for a reason off its list (SupportReport)",
            ["continue whatever it returns"] = "a flag of Windows Installer's",
            ["no log"] = "what a missing settings file counts as",
            ["i"] = "the small button of a setting",
        },
        ["docs/release-notes-puddle-jumper-0.9.0.md"] = new(StringComparer.Ordinal)
        {
            ["Start when I sign in"] = "0.9.0's name for the sign-in switch in Settings, since renamed to match setup's tick box",
            ["SGC Labs Snowflake proxy"] = "a name Windows shows",
            ["Tor Snowflake, run by Puddle Jumper"] = "a name Windows shows (the sharing program's file description, snowflake/verinfo/main.go)",
            ["Puddle Jumper needs the latest Windows updates"] = "the setup window's words, not the app's (SetupWording.WindowsUpdatesMore, checked below)",
            ["Updates: absent, on purpose"] = "a section of the packaging page",
            ["The installer"] = "a section of the packaging page",
            ["the proxy"] = "a word the app does not say",
            ["Snowflake"] = "a name",
            ["Stargate"] = "a word that is never used",
            ["official"] = "a word that is never used",
            ["not made by the Tor Project"] = "words that must stay in release text",
            ["Windows protected your PC"] = "SmartScreen",
            ["standalone (not browser-based)"] = "the Tor Project's README",
            ["if you saved the file in Downloads"] = "these notes' own words, quoted in their table of sources",
            ["i"] = "the small button of a setting",
        },
        ["docs/release-notes-puddle-jumper-0.8.0-beta.md"] = new(StringComparer.Ordinal)
        {
            ["SGC Labs Snowflake proxy"] = "a name Windows shows",
            ["Updates: absent, on purpose"] = "a section of the packaging page",
            ["What the MSI does"] = "a section of the packaging page",
            ["Stargate"] = "a word that is never used",
            ["Windows protected your PC"] = "SmartScreen",
            ["unknown publisher"] = "what Windows' own permission question says about an unsigned program",
            ["Start when I sign in to Windows"] = "0.8.0's tray menu entry, which 0.9.0 moved into Settings (#95)",
            ["standalone (not browser-based)"] = "the Tor Project's README",
            ["i"] = "the small button of a setting",
            ["Sent and received count together."] = "0.8.0's note on the monthly data limit, which 0.9.0 changed when the Tor side of the relay began to count",
        },
    };

    // ---- what the app says ----

    /// <summary>A text with <see cref="AnyNumber"/> written as N, however the culture writes it.</summary>
    private static string AnyNumberAsN(string text) =>
        text.Replace(AnyNumber.ToString("N0", CultureInfo.CurrentCulture), "N", StringComparison.Ordinal).Replace(AnyNumber.ToString(CultureInfo.InvariantCulture), "N", StringComparison.Ordinal);

    /// <summary>A text as it is compared: no white space round it, no full stop or ellipsis at its end.</summary>
    private static string Key(string text) => text.Replace('\u00A0', ' ').Trim().TrimEnd('.', '…', ' ');   // a no-break space, which keeps "try again." on one line, is quoted as a plain one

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
        foreach (ProgressHeadlines h in RefusalFixes.AllHeadlines.Append(ProgressHeadlines.Plain))   // the progress window's statement, which names the job (#253)
        {
            yield return h.Done;
            yield return h.Failed;
        }
        foreach (SharingProgramState state in Enum.GetValues<SharingProgramState>()) { yield return SettingsWindow.MeteredFirstText(state); }   // put together from a button's label
        foreach (ConfirmCopies.Real q in ConfirmCopies.Questions)
        {
            yield return q.Copy.Question;
            yield return q.Copy.Line;
            yield return q.Copy.More;
        }
        foreach (string p in SetupNotice.LinesFor(true).Concat(SetupNotice.ParagraphsFor(true)).Concat(SetupNotice.ParagraphsFor(false))
            .Concat(SetupNotice.LinesFor(true, home: true)).Concat(SetupNotice.ParagraphsFor(true, home: true)).Concat(SetupNotice.ParagraphsFor(false, home: true))) { yield return p; }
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
            typeof(MainWindow), typeof(SettingsWindow), typeof(AboutWindow), typeof(SupportReportFile), typeof(PjShell), typeof(AppUninstall), typeof(UpdatedWhileOpen),
            typeof(SharingNotice), typeof(PauseNotes), typeof(SetupNotice), typeof(ElevatedLauncher), typeof(ElevatedRunner), typeof(ElevatedFlow), typeof(ElevatedProgressModel), typeof(TrayModel),
        })
        {
            foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.IsLiteral && f.FieldType == typeof(string)))
            {
                yield return (string)f.GetRawConstantValue()!;
            }
        }
    }

    /// <summary>What the log file says for a kind of failure (<c>SupportReport.Say</c>, which is the library's own).</summary>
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

    /// <summary>Whether a quote is listed as someone else's words for the document it is in.</summary>
    private static bool Listed(Quote q) => NotTheApps.TryGetValue(q.File, out Dictionary<string, string>? listed) && listed.ContainsKey(q.Text);

    private static bool IsTheApps(string quote) => Words.Value.Contains(Key(quote)) || PjUiNames.Real.Contains(UiNameScan.Key(quote));

    private static List<Quote> All() => [.. Documents().SelectMany(d => QuotesIn(d, File.ReadAllText(Repo.File(d))))];

    [Fact]
    public void EveryQuoteIsTheAppsOrListedAsAnothers()
    {
        string[] wrong = [.. All().Where(q => !IsTheApps(q.Text) && !Listed(q)).Select(q => $"{q.File}:{q.Line}: \"{q.Text}\"")];
        Assert.True(wrong.Length == 0, "These quoted texts are not what Puddle Jumper says now. Quote the sentence in the code, or (when they are not the app's words) add them to NotTheApps:\n" + string.Join("\n", wrong));
    }

    [Fact]
    public void NotTheAppsEntriesAreStillQuotedByTheirDocument()
    {
        HashSet<(string, string)> quoted = [.. All().Select(q => (q.File, q.Text))];
        string[] gone = [.. NotTheApps.SelectMany(d => d.Value.Keys.Select(k => (d.Key, k))).Where(e => !quoted.Contains(e)).Select(e => $"{e.Item1}: \"{e.Item2}\"")];
        Assert.True(gone.Length == 0, "Their document does not quote these any more: take them out of NotTheApps:\n" + string.Join("\n", gone));
        Assert.All(NotTheApps.Keys, d => Assert.Contains(d, Documents()));
        Assert.StartsWith(NotTheApps["docs/release-notes-puddle-jumper-0.9.0.md"].Keys.Single(k => k.StartsWith("Puddle Jumper needs", StringComparison.Ordinal)), setup::PuddleJumper.Setup.SetupWording.WindowsUpdatesMore, StringComparison.Ordinal);   // the setup window still says it
    }

    [Fact]
    public void AnEntryIsSomeoneElsesOnlyInTheDocumentThatQuotesIt()
    {
        // short words such as "put back" or "proxy" are listed for the one place that quotes them; the same words quoted in another document must still be the app's
        Assert.True(Listed(new("docs/elevated-helper.md", 1, "put back")));
        Assert.False(Listed(new("docs/release-notes-puddle-jumper-0.9.0.md", 1, "put back")));
        Assert.True(Listed(new("docs/puddle-jumper-store-listing.md", 1, "proxy")));
        Assert.False(Listed(new("docs/proxy-host-facts.md", 1, "proxy")));
        Assert.True(Listed(new("docs/release-puddle-jumper.md", 1, "none in 0.9.0")));
        Assert.False(Listed(new("docs/elevated-helper.md", 1, "none in 0.9.0")));
        Assert.False(Listed(new("docs/release-puddle-jumper.md", 1, "off")));
    }

    /// <summary>What a Running summary says of the network under Learn more: the documents quote it alone, and the VPN advice follows it.</summary>
    private static string Network(SnowflakeSummary s)
    {
        string tail = SnowflakeSummary.WorkingMore;
        Assert.EndsWith(tail, s.More, StringComparison.Ordinal);
        return s.More[..^tail.Length];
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
        Assert.Contains(Network(SnowflakeSummary.Of(running with { NatType = "open" })), quoted);
        Assert.Contains(SnowflakeSummary.Of(running with { NatType = "strict" }).Line, quoted);
        Assert.Contains(Network(SnowflakeSummary.Of(running)), quoted);   // what is said while the network is not known
    }

    [Fact]
    public void TheFactsPageQuotesTheThreeNetworkSentences()
    {
        string[] quoted = [.. All().Where(q => q.File == "docs/proxy-host-facts.md").Select(q => q.Text)];
        SnowflakeReading running = new() { State = ProxyState.Running, BrokerOk = true, BridgeOk = true };
        Assert.Contains(Network(SnowflakeSummary.Of(running with { NatType = "open" })), quoted);
        Assert.Contains(Network(SnowflakeSummary.Of(running with { NatType = "moderate" })), quoted);
        Assert.Contains(SnowflakeSummary.Of(running with { NatType = "moderate" }).Line, quoted);
        Assert.Contains(Network(SnowflakeSummary.Of(running)), quoted);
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
    [InlineData("Not set up yet")]
    [InlineData("since the proxy last started up")]
    [InlineData("If the proxy is running, it stops for a moment and starts again")]
    [InlineData("Save a support report")]
    [InlineData("helping 3 people")]
    public void AnOldOrMadeUpSentenceIsNotTheApps(string quote)
    {
        Quote found = Assert.Single(QuotesIn("made-up.md", "Text.\r\n\r\nThe window says \"" + quote + "\" then.\r\n"));
        Assert.Equal((3, quote), (found.Line, found.Text));
        Assert.False(IsTheApps(found.Text), quote);
        Assert.False(Documents().Any(d => Listed(found with { File = d })), quote);   // listed for no document
    }

    [Theory]
    [InlineData("Starting up")]
    [InlineData("Ready to share")]
    [InlineData("Helping N people")]
    [InlineData("Helping 3 people")]
    [InlineData("Helping 1 person")]
    [InlineData("Not running")]
    [InlineData("Sharing has not been started on this PC.")]
    [InlineData("Not sharing yet")]
    [InlineData("Nothing is wrong, and nothing needs changing.")]
    [InlineData("Open Puddle Jumper when I sign in to Windows")]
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

    // ---- claims of these documents that no quote shows ----

    private static string[] LinesOf(string document) => File.ReadAllText(Repo.File(document)).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    [Fact]
    public void HelperPageGivesTheRefusingChecksReason()
    {
        // A check that refuses for a reason on the list gives that reason's own sentence (ElevatedRunner.RunAsync); "It could not go ahead" is only for a check
        // with no listed reason. The country lists' check refuses with lists-missing (SnowflakeGeoIpUpdateTests.ASourceWithNoListsTouchesNothing).
        string[] page = LinesOf("docs/elevated-helper.md");
        string geoip = page.Single(l => l.StartsWith("- `snowflake-geoip`:", StringComparison.Ordinal));   // the operations list
        Assert.Contains("`" + ElevatedReasons.NameOf(ElevatedWhy.ListsMissing) + "`", geoip, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(ElevatedRunner.CouldNotGoAhead), geoip, StringComparison.Ordinal);
        string[] mentions = [.. page.Where(l => l.Contains(nameof(ElevatedRunner) + "." + nameof(ElevatedRunner.CouldNotGoAhead), StringComparison.Ordinal))];   // the runner's sentence; the support log's outcome word of the same name is not it
        Assert.NotEmpty(mentions);
        Assert.All(mentions, l => Assert.Contains("no reason on the list", l, StringComparison.Ordinal));
    }

    [Fact]
    public void DocsPromiseAButtonOnlyWhenThereIsOne()
    {
        // Paused on battery, Paused: this connection is metered and Paused for now offer no button; Something went wrong offers the log file, Needs an update the download page
        ProxyState[] none = [.. Enum.GetValues<ProxyState>().Where(s => SnowflakeServiceControl.ActionFor(new SnowflakeReading { State = s }) == ControlAction.None)];
        Assert.Equal([ProxyState.PausedOnBattery, ProxyState.PausedOnMetered, ProxyState.PausedByCap], none);
        string listing = File.ReadAllText(Repo.File("docs/puddle-jumper-store-listing.md"));
        string notes = File.ReadAllText(Repo.File("docs/release-notes-puddle-jumper-0.9.0.md"));
        Assert.DoesNotContain("offers the button for it", listing, StringComparison.Ordinal);
        Assert.Contains("a button when one fits", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("one button that fits", notes, StringComparison.Ordinal);
    }

    [Fact]
    public void FirstShotAsksForTheHeadlineItsLineAndTwoFigures()
    {
        SnowflakeReading helping = new() { State = ProxyState.Running, BrokerOk = true, BridgeOk = true, ClientsNow = 3 };
        Assert.Equal(SnowflakeSummary.HelpingLine, SnowflakeSummary.Of(helping).Line);
        string shot = LinesOf("docs/puddle-jumper-store-listing.md").Single(l => l.StartsWith("1. The main window", StringComparison.Ordinal));
        Assert.Contains("its line", shot, StringComparison.Ordinal);
        Assert.Contains("the two figures", shot, StringComparison.Ordinal);
    }

    [Fact]
    public void HighContrastCheckNamesTheWholeQuestionWindow()
    {
        // the question window asks more than the removals: the Tor question, Lower how many people at once?, Update Snowflake?, Delete the logs?, the countries and Open the new version?
        Assert.Contains(ConfirmCopies.Questions, q => !q.Copy.Question.StartsWith("Remove", StringComparison.Ordinal));
        string check = LinesOf("docs/release-puddle-jumper.md").Single(l => l.StartsWith("- **High contrast switched while running**", StringComparison.Ordinal));
        Assert.Contains("the question window", check, StringComparison.Ordinal);
        Assert.Contains("any of its questions", check, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyPuddleJumperUsesTheProgressWindow()
    {
        string[] users = [.. Directory.EnumerateDirectories(Repo.File("src")).Where(d => !Path.GetFileName(d).StartsWith("Sgc.", StringComparison.Ordinal))
            .Where(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories).Any(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && File.ReadAllText(f).Contains(nameof(ElevatedFlow), StringComparison.Ordinal)))
            .Select(d => Path.GetFileName(d)).Order(StringComparer.Ordinal)];
        Assert.Equal(["PuddleJumper.App"], users);
        string what = LinesOf("docs/elevated-helper.md").SkipWhile(l => l != "## What it is for").Skip(1).First();
        Assert.DoesNotContain("the same for every app", what, StringComparison.Ordinal);
        Assert.Contains("Puddle Jumper is the only app with such runs so far", what, StringComparison.Ordinal);
    }

    // ---- words of these documents that no mark shows ----

    [Fact]
    public void NoneOfTheseDocumentsCallsTheRecordASupportReport()
    {
        // the name scan reads marked names only; "save a support report from About" was in plain words
        foreach (string d in Documents().Append("src/PuddleJumper.App/README.md").Append("docs/packaging-puddle-jumper.md"))
        {
            Assert.DoesNotContain("support report", File.ReadAllText(Repo.File(d)), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ListingSaysSnowflakeNotInNameNeverOfficialProxyInTag()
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
        Assert.Contains("exception is the tag \"Snowflake proxy\"", parts[0], StringComparison.Ordinal);
    }

    [Fact]
    public void DocsCountFiveHelperJobsLikeTheAllowlist()
    {
        Assert.Equal(5, SnowflakeOperations.Allowlist(AppContext.BaseDirectory).Count);
        string notes = File.ReadAllText(Repo.File(Documents().Single(d => d.EndsWith("0.9.0.md", StringComparison.Ordinal))));
        Assert.Contains("does one of five jobs", notes, StringComparison.Ordinal);
        Assert.Contains("| Five jobs, one at a time", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("Four jobs", notes, StringComparison.Ordinal);
        Assert.Contains("The helper does one of five jobs and ends", File.ReadAllText(Repo.File("docs/for-it-departments.md")), StringComparison.Ordinal);
    }
}
