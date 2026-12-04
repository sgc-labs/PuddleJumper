// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The documents that tell a person what to press name only what the app has. One document said "Save a support report" for a button that
/// says "Save a record for troubleshooting"; <c>PjAboutSupportReportTests</c> holds one sentence against that name, and these hold every document against every name:
/// the real ones are read from the program (<see cref="PjUiNames"/>, no window is shown) and the documents are read the way they quote names (<see cref="UiNameScan"/>).
/// </summary>
public sealed class PjProseNamesTests
{
    /// <summary>The documents a person or a reviewer reads about Puddle Jumper, and whether the document is about something else as well.</summary>
    private static IEnumerable<(string Path, bool Shared)> Documents()
    {
        yield return ("README.md", true);   // the repository's front page is Midway's: only its sentences about Puddle Jumper
        yield return ("src/PuddleJumper.App/README.md", false);
        yield return ("docs/design/puddle-jumper-design.md", false);
        yield return ("docs/puddle-jumper-store-listing.md", false);
        yield return ("tools/split-pages/PuddleJumper/README.md", false);   // becomes the front page of the app's own repository
        yield return ("tools/PjPack/InstallerReadme.txt", false);   // the installer's own page
        foreach (string notes in Directory.EnumerateFiles(Repo.File("docs"), "release-notes*.md").Order(StringComparer.Ordinal))
        {
            yield return ("docs/" + Path.GetFileName(notes), false);
        }
    }

    /// <summary>
    /// Names in these documents that the app does not have, found when this test was written (the files are the project's front page and the app's own README, which
    /// were not to be edited in the same change). Each is to be fixed in the document and its line taken out of this list: the test below fails when a line here is no
    /// longer true, so the list can only get shorter. The fix is the name in the third column.
    /// </summary>
    private static readonly (string File, string Name, string Fix)[] Known =
    [
        ("README.md", "Keep logs to help fix problems", "Keep logs"),
        ("src/PuddleJumper.App/README.md", "Keep logs to help fix problems", "Keep logs (twice: the Settings list and the Logs section)"),
        ("src/PuddleJumper.App/README.md", "Delete the logs kept so far", "Delete logs..."),
        ("src/PuddleJumper.App/README.md", "Start when I sign in", "Start when I sign in to Windows (the tray menu entry)"),
    ];

    private static List<UiNameScan.Hit> HitsInTheDocuments(out int documentsRead)
    {
        List<UiNameScan.Hit> hits = [];
        documentsRead = 0;
        foreach ((string path, bool shared) in Documents())
        {
            string full = Repo.File(path);
            if (!File.Exists(full)) { continue; }   // a repository of one app has not every document
            documentsRead++;
            hits.AddRange(UiNameScan.Scan(path, File.ReadAllText(full), PjUiNames.Real, shared).Hits);
        }
        return hits;
    }

    [Fact]
    public void EveryButtonTheDocumentsTellAPersonToPressIsOneTheAppHas()
    {
        List<UiNameScan.Hit> hits = HitsInTheDocuments(out int read);
        Assert.True(read > 0, "none of the documents was found");
        string[] problems = [.. hits.Where(h => !Known.Any(k => k.File == h.File && k.Name == h.Name)).Select(h => h.ToString())];
        Assert.True(problems.Length == 0, "Names in the documents that the app does not have (fix the document, or the app's name if the document is right):\n" + string.Join("\n", problems));
    }

    [Fact]
    public void EveryNameKnownToBeWrongIsStillInItsDocumentSoTheListShrinksAndDoesNotRot()
    {
        List<UiNameScan.Hit> hits = HitsInTheDocuments(out int read);
        if (read == 0) { return; }
        string[] fixedAlready = [.. Known.Where(k => File.Exists(Repo.File(k.File)) && !hits.Any(h => h.File == k.File && h.Name == k.Name)).Select(k => $"{k.File}: \"{k.Name}\"")];
        Assert.True(fixedAlready.Length == 0, "These are fixed (or the scan no longer finds them): take them out of the list of known names.\n" + string.Join("\n", fixedAlready));
    }

    [Fact]
    public void TheScanReallyLooksAtNamesInEachDocumentSoItCannotPassByFindingNothing()
    {
        Dictionary<string, int> least = new()
        {
            ["src/PuddleJumper.App/README.md"] = 25,
            ["docs/design/puddle-jumper-design.md"] = 38,
            ["docs/puddle-jumper-store-listing.md"] = 7,
            ["docs/release-notes-puddle-jumper-0.9.0.md"] = 12,
            ["tools/PjPack/InstallerReadme.txt"] = 2,
            ["tools/split-pages/PuddleJumper/README.md"] = 1,
        };
        foreach ((string path, int atLeast) in least)
        {
            if (!File.Exists(Repo.File(path))) { continue; }
            UiNameScan.Result result = UiNameScan.Scan(path, File.ReadAllText(Repo.File(path)), PjUiNames.Real);
            Assert.True(result.Checked >= atLeast, $"{path}: only {result.Checked} names were looked up, expected at least {atLeast}: the scan has stopped seeing the way the document quotes names");
        }
    }

    [Fact]
    public void TheRealNamesIncludeTheOnesTheDocumentsQuoteMostAndAreReadFromTheProgram()
    {
        foreach (string name in new[]
        {
            PuddleJumper.App.SupportReportFile.ButtonLabel, "Set up", "Cancel", "Save", "Close", "Settings", "About", "Licence", "Source code", "Other software", "Learn more",
            "Start sharing", "Pause sharing", "Continue sharing", "Switch sharing on", "Update sharing", "Open the new version", "Keep logs", "Delete logs",
            "Remove Puddle Jumper", "Remove sharing but keep the app", "Keep it", "Exactly what is shared", "Legal, and what is shared",
            "Add the list of countries", "Update the list of countries", "About Puddle Jumper", "Start when I sign in to Windows", "Close Puddle Jumper", "Open Puddle Jumper",
            "Limit people at once", "Spread it across the month", "Pause on battery", "Countries", "Privacy",
        })
        {
            Assert.Contains(UiNameScan.Key(name), PjUiNames.Real);
        }
        // the old name of the About button, and wording that is not a name, are not
        Assert.DoesNotContain("Save a support report", PjUiNames.Real);
        Assert.DoesNotContain("Keep logs to help fix problems", PjUiNames.Real);
    }

    // ---- the scanner can fail: each convention, with a made-up document and a made-up set of names ----

    private static readonly IReadOnlySet<string> Fake = new HashSet<string>(StringComparer.Ordinal)
    {
        "Set up", "Cancel", "Settings", "About", "Save a record for troubleshooting", "Keep logs", "Remove Puddle Jumper", "Start sharing", "Pause sharing", "Start when I sign in to Windows",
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
    public void AWrongNameIsFoundInATableColumnOfButtonsAndNotInOtherColumns()
    {
        const string Table = "| State | Button | Line |\n|---|---|---|\n| Ready | Pause sharing | Waiting |\n| Stopped | Restart sharing | Start it |\n| Paused | none | Save a support report |\n";
        UiNameScan.Result result = UiNameScan.Scan("fake.md", Table, Fake);
        UiNameScan.Hit hit = Assert.Single(result.Hits);
        Assert.Equal("Restart sharing", hit.Name);
        Assert.Equal(4, hit.Line);
        Assert.Equal(2, result.Checked);   // "none" is not a name and the Line column is not a column of buttons
    }

    [Fact]
    public void AWrongNameIsFoundInASketchOfAWindowAndTheHitSaysWhereItIs()
    {
        const string Sketch = "Text\n\n```\n|  [ Cancel ]  [ Save it ]   |\n|  [on ] Keep logs  [ 10 ] |\n```\n";
        UiNameScan.Hit hit = Assert.Single(UiNameScan.Scan("fake.md", Sketch, Fake).Hits);
        Assert.Equal(("fake.md", 4, "Save it"), (hit.File, hit.Line, hit.Name));
        Assert.Contains("fake.md:4", hit.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Press **Set up** and then Windows asks.")]
    [InlineData("Press Set up. A window opens.")]
    [InlineData("Open About and press Save a record for troubleshooting, then give the file to someone.")]
    [InlineData("Open it, press Settings, then press Remove Puddle Jumper...; it asks first.")]
    [InlineData("Tick \"Start when I sign in to Windows\" in the tray menu.")]
    [InlineData("**Remove Puddle Jumper...** in Settings asks first.")]
    [InlineData("You choose **Set up** or **Cancel**.")]
    [InlineData("Press Enter, or Esc to close it.")]
    [InlineData("Windows may show a warning: choose More info, then Run anyway.")]
    [InlineData("Follows Windows' Settings > Accessibility > Text size, and nothing else.")]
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
    public void ADocumentAboutMoreThanThisAppIsReadOnlyWhereItSaysPuddleJumper()
    {
        const string Page = "Midway has Settings > Privacy > Keep history and logs. Puddle Jumper has its own, Settings > Keep logs to help fix problems, for its log.";
        Assert.Equal(["Keep logs to help fix problems"], NamesNotReal(Page, shared: true));
        Assert.Contains("Privacy", NamesNotReal(Page, shared: false));
    }
}
