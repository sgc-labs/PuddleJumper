// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The documents that tell a person what to press name only what the app has. One document said "Save a support report" for a button that
/// says "Save a log file"; <c>PjAboutSupportReportTests</c> holds one sentence against that name, and these hold every document listed in <see cref="Documents"/> against every name:
/// the real ones are read from the program (<see cref="PjUiNames"/>, no window is shown) and the documents are read the way they quote names (<see cref="UiNameScan"/>).
/// What a document marks as pressed (after "press", "choose" or "tick", as "the button X", in a column of buttons, in a sketch) is held to the buttons, switches and menu entries only
/// (<see cref="PjUiNames.Buttons"/>); the other conventions (a step of Settings &gt; X, "X in Settings", a bold name with words added or taken away) are held to every name, headings and titles too.
/// A document that is listed and missing fails, except the files under <c>tools</c>, which a repository of one app may not have.
/// </summary>
public sealed class PjProseNamesTests
{
    /// <param name="Path">The document, from the repository's root.</param>
    /// <param name="Shared">Whether the document is about something else as well: only its sentences that say Puddle Jumper are looked at.</param>
    /// <param name="Optional">Whether the repository of the one app may not have it (a file under <c>tools</c>).</param>
    /// <param name="ChappaaiOwn">Whether it is Chappa'ai's file (its front page or manual): looked at only where Chappa'ai is (<c>Chappaai.ps1</c>), since the app's own repository after the split has its own front page and no manual.</param>
    private sealed record Document(string Path, bool Shared, bool Optional, bool ChappaaiOwn = false);

    /// <summary>Whether this checkout holds Chappa'ai as well (the one repository before the split).</summary>
    private static bool ChappaaiIsHere => File.Exists(Repo.File("Chappaai.ps1"));

    /// <summary>The documents a person or a reviewer reads about Puddle Jumper.</summary>
    private static IEnumerable<Document> Documents()
    {
        yield return new("README.md", true, false, ChappaaiOwn: true);   // the repository's front page is Chappa'ai's: only its sentences about Puddle Jumper
        yield return new("README.txt", true, false, ChappaaiOwn: true);   // Chappa'ai's manual, which has a part on Puddle Jumper
        yield return new("PRIVACY.md", false, false);
        yield return new("src/PuddleJumper.App/README.md", false, false);
        yield return new("docs/design/puddle-jumper-design.md", false, false);
        yield return new("docs/puddle-jumper-store-listing.md", false, false);
        yield return new("docs/elevated-helper.md", false, false);
        yield return new("docs/packaging-puddle-jumper.md", false, false);
        yield return new("docs/geoip-lists.md", false, false);
        yield return new("docs/for-it-departments.md", false, false);
        yield return new("docs/release-puddle-jumper.md", false, false);
        yield return new("tools/split-pages/PuddleJumper/README.md", false, true);   // becomes the front page of the app's own repository
        foreach (string notes in ReleaseNotes()) { yield return new(notes, false, false); }
    }

    /// <summary>The release notes of Puddle Jumper in <c>docs</c> (<c>release-notes-puddle-jumper-*.md</c>), from the folder as it is: none is named here, so the next version's file is read when it is added.</summary>
    private static IReadOnlyList<string> ReleaseNotes()
    {
        string docs = Repo.File("docs");
        return Directory.Exists(docs)
            ? [.. Directory.EnumerateFiles(docs, "release-notes-puddle-jumper-*.md").Select(f => "docs/" + Path.GetFileName(f)).Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    /// Names in these documents that the app does not have, found when this test was written, in documents that another change owns (the packaging, helper, release and country-list
    /// pages and the manual): each is to be fixed in its document and its line taken out of this list. A name is known by its document, the name and its line: the test below fails
    /// when a line here is no longer true (fixed, or the text moved), and the one above fails for the same name on any other line (a new use, or a second one left when one is fixed),
    /// so the list can only get shorter and cannot hide more. The fix is the name in the last column.
    /// </summary>
    private static readonly (string File, string Name, int Line, string Fix)[] Known =
    [
    ];

    /// <summary>
    /// Names a published version's notes use that a later version renamed or moved: those notes describe the app as it was released and are not edited after. Each is its file, the
    /// name and its line, so a new use elsewhere still fails; the test below fails when one is no longer there.
    /// </summary>
    private static readonly (string File, string Name, int Line, string Now)[] Retired =
    [
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Start when I sign in to Windows", 85,"Open Puddle Jumper when I sign in to Windows, in Settings (#95)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Update sharing", 84,"Update Snowflake (#102)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Update sharing", 122,"Update Snowflake (#102)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Start sharing, Pause sharing, Continue sharing and Switch sharing on", 82, "Start sharing, Pause sharing (#247)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Continue sharing or the PC restarts", 116, "Start sharing or the PC restarts (#247)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Start sharing, Pause sharing, Continue sharing and Switch sharing on", 49, "Start sharing, Pause sharing (#247)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Continue sharing or the PC restarts", 88, "Start sharing or the PC restarts (#247)"),
        // one name for each removal, said the same everywhere (#251): the button Settings called "Remove sharing but keep the app" is "Remove sharing"
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Remove sharing but keep the app", 86, "Remove sharing (#251)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Remove sharing but keep the app", 125, "Remove sharing (#251)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Remove sharing but keep the app", 29, "Remove sharing (#251)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Remove sharing but keep the app", 86, "Remove sharing (#251)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Remove sharing but keep the app", 130, "Remove sharing (#251)"),
        // one verb for the first step (#277): the button that was Set up is Start sharing; the first time it shows the notice before it starts
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Set up", 13, "Start sharing (#277)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Set up once", 13, "Start sharing (#277)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Set up", 21, "Start sharing (#277)"),
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Set up", 91, "Start sharing (#277)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Set up", 11, "Start sharing (#277)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Set up once", 11, "Start sharing (#277)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Set up", 21, "Start sharing (#277)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Set up", 91, "Start sharing (#277)"),
        // Start and Stop only (#278): the setup program and Start sharing do what these buttons did
        ("docs/release-notes-puddle-jumper-0.8.0-beta.md", "Remove sharing but keep the app", 124, "Remove Puddle Jumper (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Update Snowflake", 3, "installing the next version, or Start sharing (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Update Snowflake", 86, "installing the next version, or Start sharing (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Update Snowflake", 129, "installing the next version, or Start sharing (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.0.md", "Remove sharing but keep the app", 129, "Remove Puddle Jumper (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Update Snowflake", 20, "installing the next version, or Start sharing (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Put back Snowflake", 24, "Start sharing (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Remove what is left", 34, "Start sharing, or removing the app (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Pause sharing", 50, "Stop sharing (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Update Snowflake", 82, "installing the next version, or Start sharing (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Remove sharing", 86, "Remove Puddle Jumper (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Remove sharing… to take it off", 86, "Remove Puddle Jumper (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Remove sharing", 90, "Remove Puddle Jumper (#278)"),
        ("docs/release-notes-puddle-jumper-0.9.1.md", "Remove sharing… in Settings", 90, "Remove Puddle Jumper (#278)"),
    ];

    [Fact]
    public void RetiredNamesAreStillOnTheirLines()
    {
        List<UiNameScan.Hit> hits = HitsInTheDocuments();
        Assert.All(Retired, r => Assert.Contains(hits, h => h.File == r.File && h.Name == r.Name && h.Line == r.Line));
    }

    /// <summary>The listed documents that are not there and are not optional.</summary>
    private static string[] MissingRequired(IEnumerable<Document> documents, Func<string, bool> exists, bool chappaaiIsHere) =>
        [.. documents.Where(d => !d.Optional && (chappaaiIsHere || !d.ChappaaiOwn) && !exists(d.Path)).Select(d => d.Path)];

    /// <summary>The listed documents this checkout has to look at: Chappa'ai's only where Chappa'ai is.</summary>
    private static IEnumerable<Document> Here() => Documents().Where(d => ChappaaiIsHere || !d.ChappaaiOwn);

    [Fact]
    public void MissingDocumentsAreReportedUnlessUnderTools()
    {
        Document[] listed = [new("a.md", false, false), new("tools/b.md", false, true), new("c.md", true, false), new("README.txt", true, false, ChappaaiOwn: true)];
        Assert.Equal(["a.md", "c.md", "README.txt"], MissingRequired(listed, _ => false, chappaaiIsHere: true));
        Assert.Equal(["a.md", "c.md"], MissingRequired(listed, _ => false, chappaaiIsHere: false));
        Assert.Empty(MissingRequired(listed, _ => true, chappaaiIsHere: true));
        Assert.All(Documents().Where(d => d.ChappaaiOwn), d => Assert.False(d.Optional));
        Assert.All(Documents().Where(d => d.Optional), d => Assert.StartsWith("tools/", d.Path, StringComparison.Ordinal));
        Assert.All(Documents().Where(d => d.Path.StartsWith("tools/", StringComparison.Ordinal)), d => Assert.True(d.Optional));
    }

    private static List<UiNameScan.Hit> HitsInTheDocuments()
    {
        string[] missing = MissingRequired(Documents(), p => File.Exists(Repo.File(p)), ChappaaiIsHere);
        Assert.True(missing.Length == 0, "These documents are not there (a renamed or removed document is to be taken out of Documents() here, on purpose):\n" + string.Join("\n", missing));
        List<UiNameScan.Hit> hits = [];
        foreach (Document d in Here().Where(d => File.Exists(Repo.File(d.Path))))
        {
            hits.AddRange(UiNameScan.Scan(d.Path, File.ReadAllText(Repo.File(d.Path)), PjUiNames.Real, d.Shared, PjUiNames.Buttons).Hits);
        }
        return hits;
    }

    [Fact]
    public void ListedDocumentsAndReleaseNotesExist()
    {
        string[] missing = MissingRequired(Documents(), p => File.Exists(Repo.File(p)), ChappaaiIsHere);
        Assert.True(missing.Length == 0, "These documents are not there:\n" + string.Join("\n", missing));
        Assert.True(ReleaseNotes().Count > 0, "docs has no release-notes-puddle-jumper-*.md: the notes of the version are the document a person reads first");
        Assert.True(Directory.Exists(Repo.File("docs")), "docs is not there");
    }

    [Fact]
    public void DocumentsNameOnlyButtonsTheAppHas()
    {
        string[] problems = [.. HitsInTheDocuments()
            .Where(h => !Known.Any(k => k.File == h.File && k.Name == h.Name && k.Line == h.Line) && !Retired.Any(r => r.File == h.File && r.Name == h.Name && r.Line == h.Line))
            .Select(h => h.ToString())];
        Assert.True(problems.Length == 0, "Names in the documents that the app does not have (fix the document, or the app's name if the document is right):\n" + string.Join("\n", problems));
    }

    [Fact]
    public void EachKnownWrongNameIsStillOnItsDocumentLine()
    {
        List<UiNameScan.Hit> hits = HitsInTheDocuments();
        string[] fixedAlready = [.. Known.Where(k => !hits.Any(h => h.File == k.File && h.Name == k.Name && h.Line == k.Line)).Select(k => $"{k.File}:{k.Line}: \"{k.Name}\" (should be \"{k.Fix}\")")];
        Assert.True(fixedAlready.Length == 0, "These are fixed, or have moved (or the scan no longer finds them): take them out of the list of known names, or give them their new line.\n" + string.Join("\n", fixedAlready));
    }

    [Fact]
    public void EachDocumentHasAFloorOfNamesScanned()
    {
        // every document has a floor, so a document added to the list is not left to pass by finding nothing (the release notes are below)
        Dictionary<string, int> least = new()
        {
            ["README.md"] = 1,
            ["README.txt"] = 1,
            ["PRIVACY.md"] = 5,
            ["src/PuddleJumper.App/README.md"] = 1,   // 25 until the page's account of every window went
            ["docs/design/puddle-jumper-design.md"] = 27,   // 38 until the page stopped listing every word of the windows
            ["docs/puddle-jumper-store-listing.md"] = 5,   // 7 until the listing was shortened
            ["docs/elevated-helper.md"] = 3,
            ["docs/packaging-puddle-jumper.md"] = 5,   // 6 until the Velopack installer's text went
            ["docs/geoip-lists.md"] = 3,
            ["docs/for-it-departments.md"] = 4,
            ["docs/release-puddle-jumper.md"] = 1,
            ["tools/split-pages/PuddleJumper/README.md"] = 1,
        };
        string[] release = [.. ReleaseNotes()];
        string[] noFloor = [.. Documents().Select(d => d.Path).Where(p => !least.ContainsKey(p) && !release.Contains(p))];
        Assert.True(noFloor.Length == 0, "These documents have no floor in this test:\n" + string.Join("\n", noFloor));
        // after the split README.md is the app's own front page (tools/split-pages/PuddleJumper/README.md, which has its own floor), so Chappa'ai's floors apply only where Chappa'ai is
        foreach (Document d in Here().Where(d => least.ContainsKey(d.Path) && File.Exists(Repo.File(d.Path))))
        {
            UiNameScan.Result result = UiNameScan.Scan(d.Path, File.ReadAllText(Repo.File(d.Path)), PjUiNames.Real, d.Shared, PjUiNames.Buttons);
            Assert.True(result.Checked >= least[d.Path], $"{d.Path}: only {result.Checked} names were looked up, expected at least {least[d.Path]}: the scan has stopped seeing the way the document quotes names");
        }
        // the release notes are not named here: every file found is read, and together they hold at least as many names as the first version's did
        int inNotes = ReleaseNotes().Sum(n => UiNameScan.Scan(n, File.ReadAllText(Repo.File(n)), PjUiNames.Real, buttonNames: PjUiNames.Buttons).Checked);
        Assert.True(inNotes >= 12, $"the release notes: only {inNotes} names were looked up in all of them, expected at least 12: the scan has stopped seeing the way they quote names");
    }

    [Fact]
    public void RealNamesHaveTheQuotedOnesButNotOldWording()
    {
        foreach (string name in new[]
        {
            PuddleJumper.App.SupportReportFile.ButtonLabel, "Save", "Close", "Settings", "About", "Licence", "Source code", "Other software", "Learn more",
            "Start sharing", "Stop sharing", "Open the new version", "Keep logs", "Delete logs",
            "Remove Puddle Jumper", "Keep it", "Legal",
            "Add the list of countries", "Update the list of countries", "About Puddle Jumper", "Close Puddle Jumper", "Open Puddle Jumper",
            "Limit people at once", "Spread it across the month", "Pause on battery", "Countries", "Privacy",
        })
        {
            Assert.Contains(UiNameScan.Key(name), PjUiNames.Real);
        }
        // the old name of the About button, the old name of the first start, and wording that is not a name, are not
        Assert.DoesNotContain("Save a support report", PjUiNames.Real);
        Assert.DoesNotContain("Set up", PjUiNames.Real);
        Assert.DoesNotContain("Set up sharing on this PC", PjUiNames.Real);
        Assert.DoesNotContain("Keep logs to help fix problems", PjUiNames.Real);
    }

    [Fact]
    public void TheButtonNamesAreOnlyWhatIsPressedAndAHeadingOrAQuestionIsNotOne()
    {
        foreach (string name in new[]
        {
            PuddleJumper.App.SupportReportFile.ButtonLabel, "Save", "Close", "Settings", "About", "Licence", "Source code", "Other software", "Learn more",
            "Start sharing", "Stop sharing", "Open the new version", "Keep logs", "Delete logs",
            "Remove Puddle Jumper", "Keep it", "Legal", "Fix it",
            "Add the list of countries", "Update the list of countries", "About Puddle Jumper", "Close Puddle Jumper", "Open Puddle Jumper",
            "Limit people at once", "Spread it across the month", "Pause on battery", "Limit data each month", "Limit speed",
        })
        {
            Assert.Contains(UiNameScan.Key(name), PjUiNames.Buttons);
        }
        // a heading is a name the app has and is not pressed; a question a confirmation asks, and the help text of the main button, are sentences and not names at all
        Assert.Contains("Limits", PjUiNames.Real);
        Assert.DoesNotContain("Limits", PjUiNames.Buttons);
        Assert.DoesNotContain(UiNameScan.Key(ConfirmCopies.All[0].Question), PjUiNames.Real);
        Assert.DoesNotContain(UiNameScan.Key(ConfirmCopies.All[0].Question), PjUiNames.Buttons);
        Assert.DoesNotContain(UiNameScan.Key(PuddleJumper.App.SwitchNotes.PutRightHelp), PjUiNames.Real);
        Assert.DoesNotContain("Pause sharing", PjUiNames.Real);
        Assert.DoesNotContain("Remove sharing", PjUiNames.Real);
        Assert.True(PjUiNames.Buttons.IsSubsetOf(PjUiNames.Real));
        Assert.True(PjUiNames.Buttons.Count < PjUiNames.Real.Count, "every name is a button: the buttons are not told from the headings and titles");
        Assert.All(PjUiNames.Buttons, b => Assert.True(b.Split(' ').Length <= 10, $"\"{b}\" is longer than the scanner reads as a name"));
    }

    // ---- the scanner can fail: each convention, with a made-up document and a made-up set of names ----

    private static readonly IReadOnlySet<string> Fake = new HashSet<string>(StringComparer.Ordinal)
    {
        "Set up", "Cancel", "Settings", "About", "Save a log file", "Keep logs", "Remove Puddle Jumper", "Start sharing", "Pause sharing", "Start when I sign in to Windows",
        "Keep it", "Remove sharing", "Legal, and what is shared",
    };

    private static IReadOnlyList<string> NamesNotReal(string document, bool shared = false) => [.. UiNameScan.Scan("fake.md", document, Fake, shared).Hits.Select(h => h.Name)];

    [Theory]
    [InlineData("Press **Save a support report** in About.", "Save a support report")]
    [InlineData("To save it, press **Save a support report**.", "Save a support report")]
    [InlineData("Choose Save a support report in About.", "Save a support report")]
    [InlineData("Open About and press Save a support report, then send the file.", "Save a support report")]
    [InlineData("There is one button, \"Send a report\", in About.", "Send a report")]
    [InlineData("You can tick \"Start when I sign in\" in the tray menu.", "Start when I sign in")]
    [InlineData("It starts only if you tick Start when I sign in, and then nothing else.", "Start when I sign in")]
    [InlineData("Press **Set up** or **Begin**.", "Begin")]
    [InlineData("Open Settings, then press Remove everything.", "Remove everything")]
    [InlineData("One switch, **Keep logs to help fix problems** in **Settings**, is on by default.", "Keep logs to help fix problems")]
    [InlineData("The **Delete the logs** button asks first.", "Delete the logs")]
    [InlineData("**Delete the logs kept so far** is also a button of its own, which is on only while the box is unticked.", "Delete the logs kept so far")]
    [InlineData("**Stop sharing** is in Settings.", "Stop sharing")]
    [InlineData("It is under Settings > Privacy > Keep history.", "Privacy")]
    [InlineData("It is under Settings > Keep logs to help fix problems, with its own note.", "Keep logs to help fix problems")]
    [InlineData("The buttons are Set up, Start sharing and Stop sharing.", "Stop sharing")]
    [InlineData("Press **Start sharing, Pause sharing and Resume sharing**, in the window.", "Start sharing, Pause sharing and Resume sharing")]
    public void AWrongNameIsFoundWhereTheDocumentQuotesIt(string document, string name) => Assert.Contains(name, NamesNotReal(document));

    [Fact]
    public void WrongNameFoundOnlyInTheButtonColumn()
    {
        const string Table = "| State | Button | Line |\n|---|---|---|\n| Ready | Pause sharing | Waiting |\n| Stopped | Restart sharing | Start it |\n| Paused | none | Save a support report |\n";
        UiNameScan.Result result = UiNameScan.Scan("fake.md", Table, Fake);
        UiNameScan.Hit hit = Assert.Single(result.Hits);
        Assert.Equal("Restart sharing", hit.Name);
        Assert.Equal(4, hit.Line);
        Assert.Equal(2, result.Checked);   // "none" is not a name and the Line column is not a column of buttons
    }

    [Fact]
    public void WrongNameInASketchGivesItsLine()
    {
        const string Sketch = "Text\n\n```\n|  [ Cancel ]  [ Save it ]   |\n|  [on ] Keep logs  [ 10 ] |\n```\n";
        UiNameScan.Hit hit = Assert.Single(UiNameScan.Scan("fake.md", Sketch, Fake).Hits);
        Assert.Equal(("fake.md", 4, "Save it"), (hit.File, hit.Line, hit.Name));
        Assert.Contains("fake.md:4", hit.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Press **Set up** and then Windows asks.")]
    [InlineData("Press Set up. A window opens.")]
    [InlineData("Open About and press Save a log file, then give the file to someone.")]
    [InlineData("Open it, press Settings, then press Remove Puddle Jumper...; it asks first.")]
    [InlineData("Tick \"Start when I sign in to Windows\" in the tray menu.")]
    [InlineData("**Remove Puddle Jumper...** in Settings asks first.")]
    [InlineData("You choose **Set up** or **Cancel**.")]
    [InlineData("Press Enter, or Esc to close it.")]
    [InlineData("Windows may show a warning: choose More info, then Run anyway.")]
    [InlineData("Follows Windows' Settings > Accessibility > Text size, and nothing else.")]
    [InlineData("Uninstall it from Settings > Apps and features, then press Set up.")]
    [InlineData("**Keep logs** is on by default, in Settings > Keep logs.")]
    [InlineData("**Start sharing, Pause sharing** and the rest, in the window.")]
    [InlineData("**Legal, and what is shared** is closed until you open it.")]
    [InlineData("**Brand.** A calm band, and **Two figures**: connections and data.")]
    [InlineData("The window says \"Helping 3 people\" or \"Paused\" and offers one button, Pause sharing.")]
    [InlineData("It is `press Nothing` in code, and `**Nothing**` too.")]
    public void ARealNameOrWordsThatAreNotANameAreLeftAlone(string document) => Assert.Empty(NamesNotReal(document));

    [Fact]
    public void AnEllipsisAndAFullStopDoNotMakeARealNameWrong()
    {
        Assert.Empty(NamesNotReal("Press **Remove Puddle Jumper...** or **Remove Puddle Jumper…** or **Remove Puddle Jumper**."));
        Assert.Equal("Remove Puddle Jumper", UiNameScan.Key("\"Remove Puddle Jumper...\""));
    }

    [Fact]
    public void SharedDocumentIsReadOnlyAboutPuddleJumper()
    {
        const string Page = "Chappa'ai has Settings > Privacy > Keep history and logs. Puddle Jumper has its own, Settings > Keep logs to help fix problems, for its log.";
        Assert.Equal(["Keep logs to help fix problems"], NamesNotReal(Page, shared: true));
        Assert.Contains("Privacy", NamesNotReal(Page, shared: false));
    }

    // ---- what is pressed is held to the buttons: a heading or a title is a real name and not a button ----

    private static readonly IReadOnlySet<string> FakeButtons = new HashSet<string>(StringComparer.Ordinal)
    {
        "Set up", "Cancel", "Save a log file", "Keep logs", "Remove Puddle Jumper", "Start sharing", "Pause sharing", "Keep it",
    };

    private static IReadOnlyList<string> NamesNotAButton(string document) => [.. UiNameScan.Scan("fake.md", document, Fake, false, FakeButtons).Hits.Select(h => h.Name)];

    [Theory]
    [InlineData("Press **Legal, and what is shared** to read it.", "Legal, and what is shared")]
    [InlineData("Open it and press Settings, then close it.", "Settings")]
    [InlineData("Choose About, in the window.", "About")]
    [InlineData("There is one button, \"Legal, and what is shared\", in About.", "Legal, and what is shared")]
    [InlineData("**Legal, and what is shared** is also a button.", "Legal, and what is shared")]
    [InlineData("The buttons are Set up, Cancel and About.", "About")]
    [InlineData("Press **Set up** or **Legal, and what is shared**.", "Legal, and what is shared")]
    [InlineData("Tick **Settings** to turn it on.", "Settings")]
    public void NonButtonSaidToBePressedIsFound(string document, string name)
    {
        Assert.Contains(name, NamesNotAButton(document));
        Assert.DoesNotContain(name, NamesNotReal(document));   // with every name as the set, as before, it passed: this is the precision the second set adds
    }

    [Fact]
    public void NonButtonInButtonColumnOrSketchIsFound()
    {
        const string Table = "| State | Button |\n|---|---|\n| Ready | Pause sharing |\n| Stopped | Settings |\n";
        UiNameScan.Hit inTable = Assert.Single(UiNameScan.Scan("fake.md", Table, Fake, false, FakeButtons).Hits);
        Assert.Equal(("Settings", 4), (inTable.Name, inTable.Line));
        Assert.Contains("not the name of any button, switch or menu entry", inTable.ToString(), StringComparison.Ordinal);
        UiNameScan.Hit inSketch = Assert.Single(UiNameScan.Scan("fake.md", "Text\n\n```\n[ Cancel ]  [ About ]\n```\n", Fake, false, FakeButtons).Hits);
        Assert.Equal(("About", 4), (inSketch.Name, inSketch.Line));
    }

    [Theory]
    [InlineData("**Legal, and what is shared** in Settings is closed until you open it.")]
    [InlineData("It is under Settings > About, and nothing else.")]
    [InlineData("**Legal, and what is shared** shows in the window.")]
    [InlineData("Press **Set up** or **Cancel**; Windows may ask: choose More info, then Run anyway.")]
    [InlineData("Press Enter, or **Keep logs** in Settings.")]
    public void AHeadingThatIsOnlyLocatedIsLeftAlone(string document) => Assert.Empty(NamesNotAButton(document));
}
