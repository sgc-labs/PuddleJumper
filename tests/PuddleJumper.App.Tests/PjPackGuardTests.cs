// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using System.Xml.Linq;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>What the packer refuses, one case for each thing that could be wrong, by the kind of input it is in.</summary>
public sealed class PjPackGuardTests : IDisposable
{
    private const string Helper = InstallReady.ActionName;
    private const string Removal = UninstallRemoval.ActionName;
    private static readonly XNamespace B = "http://wixtoolset.org/schemas/v4/2008/Burn";
    private static readonly string Version = CurrentVersion.Number;

    private readonly string _scratch = Path.Join(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly List<string> _did = [];
    private readonly PackRequest _request;

    public PjPackGuardTests()
    {
        string publish = Path.Join(_scratch, "publish");
        FakeLayout.Publish(publish);
        _request = new PackRequest(Version, publish, Path.Join(_scratch, "releases"), Path.Join(_scratch, "work"), Repo.Root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Built => Path.Join(PackPlan.BundleDir(_request), PackFacts.SetupName(Version));

    private string Put => Path.Join(_request.OutputDir, PackFacts.SetupName(Version));

    private static void Has(string said, IEnumerable<string> problems) => Assert.Contains(problems, p => p.Contains(said, StringComparison.Ordinal));

    private string Write(string path, string text = "x")
    {
        string file = Path.Combine(_scratch, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    private static (int Exit, string Said) Saying(Func<int> run)
    {
        TextWriter was = Console.Error;
        using StringWriter said = new();
        Console.SetError(said);
        try { return (run(), said.ToString()); }
        finally { Console.SetError(was); }
    }

    // ---- the MSI's tables ----

    private static FakeMsi SecondHelper(FakeMsi msi) =>
        msi.Add("File", ("File", "HelperExe2"), ("Component_", "c0"), ("FileName", "x|" + PackFacts.HelperExe));

    private static FakeMsi Unplaced(FakeMsi msi, string action) => msi.Without("InstallExecuteSequence", "Action", action);

    private static FakeMsi AlsoIn(FakeMsi msi, string sequence, string action) =>
        msi.Add(sequence, ("Action", action), ("Condition", string.Empty), ("Sequence", "1300"));

    private const string NoRemovalPlace = "has no InstallInitialize, CostFinalize, RemoveFiles or InstallFiles.";
    private const string NoClosingPlace = "has no InstallInitialize, RemoveExistingProducts, RemoveFiles or InstallFiles.";
    private const string NotKept = "would not keep the desktop shortcut";

    private static readonly Dictionary<string, (Func<FakeMsi, FakeMsi> Change, string Said)> MsiCases = new(StringComparer.Ordinal)
    {
        ["the old installer's program"] = (m => m.Add("File", ("File", "old"), ("Component_", "c0"), ("FileName", "x|Squirrel.exe")), @"installs current\Squirrel.exe"),
        ["a shortcut under another name"] = (m => m.Set("Shortcut", "Shortcut", "StartMenu", "Name", "Other"), "exactly two shortcuts"),
        ["a shortcut in another folder"] = (m => m.Set("Shortcut", "Shortcut", "StartMenu", "Directory_", "StartupFolder"), "exactly two shortcuts"),
        ["the shortcut's choice from another root"] = (m => m.Set("RegLocator", "Signature_", "DesktopShortcutKept", "Root", "1"), NotKept),
        ["the shortcut's choice from another key"] = (m => m.Set("RegLocator", "Signature_", "DesktopShortcutKept", "Key", @"Software\Other"), NotKept),

        ["removal: two helpers"] = (SecondHelper, Removal + " does not run"),
        ["removal: no helper"] = (m => m.Without("File", "File", "HelperExe"), Removal + " does not run"),
        ["removal: no InstallInitialize"] = (m => Unplaced(m, "InstallInitialize"), NoRemovalPlace),
        ["removal: no CostFinalize"] = (m => Unplaced(m, "CostFinalize"), NoRemovalPlace),
        ["removal: no RemoveFiles"] = (m => Unplaced(m, "RemoveFiles"), NoRemovalPlace),
        ["removal: no InstallFiles"] = (m => Unplaced(m, "InstallFiles"), NoRemovalPlace),
        ["removal: the person's desktop"] = (m => m
            .Add("CustomAction", ("Action", "SetOther"), ("Type", "51"), ("Source", "OtherDeferred"), ("Target", "[DesktopFolder]x"))
            .Add("CustomAction", ("Action", "OtherDeferred"), ("Type", "3073"), ("Source", "Any"), ("Target", "Any")),
            "SetOther gives OtherDeferred, which runs as the system, [DesktopFolder]"),
        ["support log: the lock in another folder"] = (m => m.Set("RemoveFile", "FileKey", "Clean1SupportFiles", "DirProperty", "CurrentFolder"), "removes helper.lock in CurrentFolder"),

        ["install: two helpers"] = (SecondHelper, Helper + " does not run the helper"),
        ["install: no helper"] = (m => m.Without("File", "File", "HelperExe"), Helper + " does not run the helper"),
        ["install: placed twice"] = (m => m.Add("InstallExecuteSequence", ("Action", Helper), ("Condition", InstallReady.Condition), ("Sequence", "4100")), Helper + " is 2 times"),
        ["install: no InstallFiles"] = (m => Unplaced(m, "InstallFiles"), "not after InstallFiles ()"),
        ["install: no InstallFinalize"] = (m => Unplaced(m, "InstallFinalize"), "before InstallFinalize ()"),
        ["install: also administrative"] = (m => AlsoIn(m, "AdminExecuteSequence", Helper), Helper + " is in another sequence"),
        ["install: also advertised"] = (m => AlsoIn(m, "AdvtExecuteSequence", Helper), Helper + " is in another sequence"),

        ["stopping: also administrative"] = (m => AlsoIn(m, "AdminExecuteSequence", "StopServices"), "StopServices is in another sequence"),
        ["stopping: also advertised"] = (m => AlsoIn(m, "AdvtExecuteSequence", "StopServices"), "StopServices is in another sequence"),
        ["deleting: also administrative"] = (m => AlsoIn(m, "AdminExecuteSequence", "DeleteServices"), "DeleteServices is in another sequence"),
        ["deleting: also advertised"] = (m => AlsoIn(m, "AdvtExecuteSequence", "DeleteServices"), "DeleteServices is in another sequence"),

        ["closing: another kind of asking"] = (m => m.Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", "56"), "has attributes '56'"),
        ["closing: no InstallInitialize"] = (m => Unplaced(m, "InstallInitialize"), NoClosingPlace),
        ["closing: no RemoveExistingProducts"] = (m => Unplaced(m, "RemoveExistingProducts"), NoClosingPlace),
        ["closing: no RemoveFiles"] = (m => Unplaced(m, "RemoveFiles"), NoClosingPlace),
        ["closing: no InstallFiles"] = (m => Unplaced(m, "InstallFiles"), NoClosingPlace),
    };

    public static TheoryData<string> MsiNames => [.. MsiCases.Keys];

    [Theory]
    [MemberData(nameof(MsiNames))]
    public void AnMsiNotAsDesignedIsRefused(string name)
    {
        (Func<FakeMsi, FakeMsi> change, string said) = MsiCases[name];
        Assert.DoesNotContain(said, string.Join('\n', Problems(FakeMsi.Real())), StringComparison.Ordinal);
        Has(said, Problems(change(FakeMsi.Real())));

        static List<string> Problems(FakeMsi msi)
        {
            List<string> problems = [];
            ReleaseInspector.InspectMsi(msi, Version, [], problems);
            return problems;
        }
    }

    // ---- what was asked, and the publish folder ----

    [Theory]
    [InlineData("App.pdb")]
    [InlineData("setup.ps1")]
    [InlineData("setup.vbs")]
    [InlineData("App.msi")]
    [InlineData("Update.exe")]
    [InlineData("Squirrel.exe")]
    public void ANameNeverShippedIsRefusedAsOne(string name)
    {
        Write(Path.Join("publish", name));
        Has($"{name} must not be in the layout (symbols, scripts and installer programs are never shipped).", PackPlan.PublishProblems(_request));
    }

    [Theory]
    [InlineData(PackFacts.PackageProject)]
    [InlineData(PackFacts.BundleProject)]
    [InlineData(PackFacts.SetupWindowProject)]
    [InlineData(PackFacts.IconPath)]
    [InlineData(@"installer\Package.wxs")]
    [InlineData(@"installer\Bundle.wxs")]
    public void AMissingFileOfTheRepositoryIsRefused(string missing)
    {
        foreach (string file in new[] { PackFacts.PackageProject, PackFacts.BundleProject, PackFacts.SetupWindowProject, PackFacts.IconPath, @"installer\Package.wxs", @"installer\Bundle.wxs" })
        {
            Write(Path.Join("repo", file));
        }
        PackRequest request = _request with { RepoRoot = Path.Join(_scratch, "repo") };
        Assert.Empty(PackPlan.Problems(request));
        File.Delete(Path.Join(request.RepoRoot, missing));
        Assert.Equal([missing + " is not in the repository."], PackPlan.Problems(request));
    }

    [Theory]
    [InlineData(@"out\work", "out", "publish")]
    [InlineData("work", @"work\out", "publish")]
    [InlineData("work", "out", @"work\publish")]
    public void AWorkFolderNotApartFromTheOthersIsRefused(string work, string output, string publish)
    {
        Write(Path.Join(work, PackPlan.WorkMarker));
        PackRequest request = _request with { WorkDir = Path.Join(_scratch, work), OutputDir = Path.Join(_scratch, output), PublishDir = Path.Join(_scratch, publish) };
        Has("The work folder must be apart from the publish and output folders", PackPlan.RequestProblems(request));
    }

    [Fact]
    public void AnotherVersionIsRefused()
    {
        Has("'0.9' is not three plain numbers", PackPlan.Problems(_request with { Version = "0.9" }));
        Has($"{PackFacts.MainExe} was built as version ", PackPlan.PublishProblems(_request with { Version = "0.0.1" }));
    }

    [Fact]
    public void ADependencyListThatIsNotJsonIsRefused()
    {
        string list = PackFacts.DotNetPrograms[0] + ".deps.json";
        Write(Path.Join("publish", list), "{ not json");
        Has(list + " is not a dependency list .NET can read: ", PackPlan.PublishProblems(_request));
    }

    [Fact]
    public void EveryBuildStaysInTheWorkFolderAndLeavesNothingRunning()
    {
        IReadOnlyList<PackStep> steps = PackPlan.Steps(_request);
        Assert.All(steps, s => Assert.Contains("--disable-build-servers", s.Arguments));
        Assert.Contains("-p:UseArtifactsOutput=true", steps[1].Arguments);
        Assert.Contains("-p:ArtifactsPath=" + Path.Join(_request.WorkDir, "artifacts"), steps[1].Arguments);
    }

    [Fact]
    public void AFolderWindowsCannotOpenIsNotGuessedAt()
    {
        char free = Enumerable.Range('D', 'Z' - 'D' + 1).Select(c => (char)c).First(c => !Directory.GetLogicalDrives().Contains(c + @":\"));
        IOException refused = Assert.Throws<IOException>(() => FinalPath.Of(free + @":\folder"));
        Assert.EndsWith(new Win32Exception(3).Message, refused.Message, StringComparison.Ordinal);   // the drive is not there, not a handle that is not one
    }

    [Fact]
    public void AFileThatCannotBeReadHasNoFingerprint()
    {
        string file = Write("held.txt");
        Assert.NotNull(DefenderScan.Fingerprint(file));
        using FileStream held = new(file, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Null(DefenderScan.Fingerprint(file));
    }

    // ---- the command line ----

    [Theory]
    [InlineData("Say pack, inspect or trial.")]
    [InlineData("Say pack, inspect or trial.", "build")]
    [InlineData("Not understood: --other", "inspect", "--other")]
    [InlineData("Not understood: --version", "inspect", "--version")]
    public void ACommandLineItDoesNotKnowGivesOne(string expected, params string[] args)
    {
        string[] apart = args.Length == 0 ? [] : [args[0], "--out", _request.OutputDir, "--work", _request.WorkDir, .. args[1..]];
        (int exit, string said) = Saying(() => global::PjPack.Program.Main(apart));
        Assert.Equal(1, exit);
        Assert.StartsWith(expected, said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "No solution (*.sln) was found")]
    [InlineData("<Project><PropertyGroup><Version>0.9.0</Version>", "Directory.Build.props is not valid XML")]
    [InlineData("<Project />", "The version is not in Directory.Build.props")]
    public void AFolderThatIsNotTheRepositoryGivesOne(string? props, string expected)
    {
        string folder = Directory.CreateTempSubdirectory("pack-").FullName, was = Directory.GetCurrentDirectory();   // outside the repository, whose solution would be found
        try
        {
            if (props is not null)
            {
                File.WriteAllText(Path.Join(folder, "A.sln"), string.Empty);
                File.WriteAllText(Path.Join(folder, "Directory.Build.props"), props);
            }
            Directory.SetCurrentDirectory(folder);
            (int exit, string said) = Saying(() => global::PjPack.Program.Main(["inspect", "--out", _request.OutputDir, "--work", _request.WorkDir]));
            Assert.Equal(1, exit);
            Assert.StartsWith(expected, said, StringComparison.Ordinal);
        }
        finally
        {
            Directory.SetCurrentDirectory(was);
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---- inspect, from its command line ----

    private (int Exit, string Said) Inspect(string? output = null) =>
        Saying(() => global::PjPack.Program.Main(["inspect", "--version", Version, "--out", output ?? _request.OutputDir, "--work", _request.WorkDir]));

    [Fact]
    public void InspectLeavesSomeoneElsesFilesAlone()
    {
        string letter = Write(@"work\letter.txt");
        (int exit, string said) = Inspect();
        Assert.Equal(2, exit);
        Assert.StartsWith("Not looked at: The work folder holds files this program did not make", said, StringComparison.Ordinal);
        Assert.Equal([letter], Directory.EnumerateFileSystemEntries(_request.WorkDir));
    }

    [Fact]
    public void InspectEmptiesNothingWhenItCannotTellWhereAFolderIs()
    {
        Write(Path.Join("work", PackPlan.WorkMarker));
        string kept = Write(@"work\read-back\kept.txt");
        (int exit, string said) = Inspect(@"\\localhost\" + _request.OutputDir.Replace(':', '$'));
        Assert.Equal(2, exit);
        Assert.StartsWith("Not looked at: ", said, StringComparison.Ordinal);
        Assert.True(File.Exists(kept));
    }

    [Fact]
    public void InspectGivesTwoForAnyProblemAndForAFileItCannotRead()
    {
        Directory.CreateDirectory(_request.OutputDir);
        Assert.Equal((2, $"Problem: {PackFacts.SetupName(Version)} is not in the release folder.{Environment.NewLine}"), Inspect());

        using FileStream held = new(Put, FileMode.Create, FileAccess.Write, FileShare.None);
        (int exit, string said) = Inspect();
        Assert.Equal(2, exit);
        Assert.StartsWith("Problem: the release could not be looked at: ", said, StringComparison.Ordinal);
    }

    [Fact]
    public void InspectSaysWhenWixIsNotThereOrFails()
    {
        string packages = Path.Join(_scratch, "packages"), wix = Path.Join(packages, "wixtoolset.sdk", PackFacts.WixVersion, "tools", "net472", "x64", "wix.exe");
        string? was = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        FakeRelease();
        try
        {
            Environment.SetEnvironmentVariable("NUGET_PACKAGES", packages);
            Assert.Contains("command line is not in the NuGet packages folder", Inspect().Said, StringComparison.Ordinal);
            Directory.CreateDirectory(Path.GetDirectoryName(wix)!);
            File.Copy(Path.Join(Environment.SystemDirectory, "where.exe"), wix);   // it finds no such file, and ends with a code of its own
            Assert.Contains("wix burn extract ended with code ", Inspect().Said, StringComparison.Ordinal);
        }
        finally { Environment.SetEnvironmentVariable("NUGET_PACKAGES", was); }
    }

    // ---- reading a setup program back ----

    private void FakeRelease()
    {
        Directory.CreateDirectory(_request.OutputDir);
        File.Copy(typeof(AboutWindow).Assembly.Location, Put, overwrite: true);
    }

    private static readonly Dictionary<string, (Action<string> Change, Func<FakeMsi, FakeMsi> Msi, string Said)> ReadBackCases = new(StringComparer.Ordinal)
    {
        ["no manifest"] = (f => File.Delete(Path.Join(f, "manifest.xml")), m => m, "has no Burn manifest"),
        ["the manifest is looked at"] = (f => Manifest(f, m => m.Root!.SetAttributeValue("Win64", "no")), m => m, "64-bit"),
        ["one package that is not an MSI"] = (f => Manifest(f, m => m.Descendants(B + "MsiPackage").Single().Name = B + "ExePackage"), m => m, "installs 1 package(s), not exactly one MSI"),
        ["a window with no version information"] = (f => File.WriteAllText(Path.Join(f, PackFacts.SetupWindow), "text"), m => m, PackFacts.SetupWindow + " has no version information of ours."),
        ["symbols with the window"] = (f => File.WriteAllText(Path.Join(f, "x.pdb"), "x"), m => m, "The setup program carries x.pdb."),
        ["the window's files are looked at"] = (f => File.WriteAllText(Path.Join(f, "System.Runtime.dll"), "x"), m => m, "does not run with: System.Runtime.dll"),
        ["the MSI is looked at"] = (_ => { }, m => m.Set("Property", "Property", "ALLUSERS", "Value", string.Empty), "not a per-machine installer"),
    };

    private static void Manifest(string folder, Action<XDocument> change)
    {
        string path = Path.Join(folder, "manifest.xml");
        XDocument manifest = XDocument.Load(path);
        change(manifest);
        manifest.Save(path);
    }

    public static TheoryData<string> ReadBackNames => [.. ReadBackCases.Keys];

    [Theory]
    [MemberData(nameof(ReadBackNames))]
    public void ASetupProgramNotAsDesignedIsRefused(string name)
    {
        (Action<string> change, Func<FakeMsi, FakeMsi> msi, string said) = ReadBackCases[name];
        FakeRelease();
        Assert.Empty(Look(_ => { }, m => m));
        Has(said, Look(change, msi));

        IReadOnlyList<string> Look(Action<string> changed, Func<FakeMsi, FakeMsi> tables) =>
            ReleaseInspector.Inspect(_request.OutputDir, Version, PackPlan.ReadBackDir(_request), (setup, into) =>
            {
                string? problem = PjReleaseInspectorTests.ReadBackAs(PjReleaseInspectorTests.Manifest())(setup, into);
                changed(Path.Join(into, ReleaseInspector.ReadBackWindowFolder));
                return problem;
            }, _ => tables(FakeMsi.Real())).Problems;
    }

    [Fact]
    public void AReleaseThatIsNotThereOrNotOursIsRefused()
    {
        Assert.Equal([$"The release folder is not there: {_request.OutputDir}."], Look());
        Write(Put, "a text file");
        Has(PackFacts.SetupName(Version) + " has no version information of ours", Look());

        IReadOnlyList<string> Look() =>
            ReleaseInspector.Inspect(_request.OutputDir, Version, PackPlan.ReadBackDir(_request), (_, _) => "not read", _ => FakeMsi.Real()).Problems;
    }

    [Fact]
    public void NotExactlyOneInstalledFolderIsRefused()
    {
        string takenOut = Path.Join(_scratch, "files");
        Directory.CreateDirectory(takenOut);
        Has("have 0 folders", Compared());
        foreach (string place in new[] { "one", "two" }) { Directory.CreateDirectory(Path.Join(takenOut, place, PackFacts.FolderName, "current")); }
        Has("have 2 folders", Compared());

        List<string> Compared()
        {
            List<string> problems = [];
            ReleaseInspector.CompareWithPublish(takenOut, _request.PublishDir, [], problems);
            return problems;
        }
    }

    // ---- the programs it runs ----

    [Fact]
    public void AnMsiWindowsInstallerCannotTakeApartIsSaid()
    {
        string msi = Write("text.msi"), into = Path.Join(_scratch, "into");
        Assert.StartsWith("msiexec /a ended with code ", global::PjPack.Program.TakeOutFiles(msi, into, TimeSpan.FromMinutes(1)), StringComparison.Ordinal);
        Assert.StartsWith("msiexec /a did not end within ", global::PjPack.Program.TakeOutFiles(msi, into, TimeSpan.Zero), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AProgramThatRunsTooLongIsEnded()
    {
        string cmd = Path.Join(Environment.SystemDirectory, "cmd.exe"), held = Path.Join(_scratch, "held.txt");
        Assert.Equal(-1, global::PjPack.Program.Run(cmd, ["/d", "/c", "ping -n 60 localhost > held.txt"], _scratch, echo: false, TimeSpan.FromSeconds(1)).Exit);
        for (int tries = 0; File.Exists(held) && tries < 50; tries++)   // it can be deleted once the program that writes it is gone
        {
            try { File.Delete(held); } catch (IOException) { await Task.Delay(100); }
        }
        Assert.False(File.Exists(held));
    }

    // ---- a pack that stops ----

    private (int Exit, string Said) Pack(Func<PackStep, int>? build = null, Func<string, int>? scan = null, Func<int>? inspect = null) =>
        Saying(() => global::PjPack.Program.Pack(_request, new global::PjPack.Program.PackTools(
            (path, record) =>
            {
                _did.Add("scan");
                File.WriteAllText(record, "Microsoft Defender check of the release files\r\nResult: PASS\r\n");
                return scan?.Invoke(path) ?? 0;
            },
            step => { _did.Add("build"); return (build ?? Builds)(step); },
            () => { _did.Add("inspect"); return inspect?.Invoke() ?? 0; })));

    private int Builds(PackStep _)
    {
        Write(Built, "a setup program");
        return 0;
    }

    private int BuildsAndSpoils(PackStep step)
    {
        Write(@"publish\old.dll");
        return Builds(step);
    }

    private void Stopped((int Exit, string Said) pack, string said, params string[] did)
    {
        Assert.Equal(2, pack.Exit);
        Assert.Contains(said, pack.Said, StringComparison.Ordinal);
        Assert.Equal(did, _did);
        Assert.False(File.Exists(Put));
    }

    [Fact]
    public void APackStopsAtAProblemWithWhatWasAsked()
    {
        Write(@"releases\older.txt");
        Stopped(Pack(), "The output folder is not empty");
    }

    [Fact]
    public void APackWithNothingToPackLeavesItsWorkFolder()
    {
        Directory.Delete(_request.PublishDir, recursive: true);
        Write(Path.Join("work", PackPlan.WorkMarker));
        string kept = Write(@"work\kept.txt");
        Stopped(Pack(), "The publish folder is not there");
        Assert.True(File.Exists(kept));
    }

    [Fact]
    public void APackStopsAtALeftoverFileBeforeItBuilds()
    {
        Write(@"publish\old.dll");
        Stopped(Pack(), "old.dll is not part of the layout", "scan");
    }

    [Fact]
    public void APackStopsAtABuildThatFails() => Stopped(Pack(_ => 1), "ended with code 1", "scan", "build");

    [Fact]
    public void APackStopsAtAProgramThatIsNotThere() =>
        Stopped(Pack(_ => global::PjPack.Program.Run(Path.Join(_scratch, "none.exe"), [], _scratch, echo: false).Exit), "Not packed: ", "scan", "build");

    [Fact]
    public void APackStopsWhenNothingWasBuilt() => Stopped(Pack(_ => 0), "the build made no " + PackFacts.SetupName(Version), "scan", "build", "build", "build");

    [Fact]
    public void APackStopsWhenThePublishFolderChanged() =>
        Stopped(Pack(BuildsAndSpoils), "Not packed (the publish folder changed while building): old.dll", "scan", "build", "build", "build");

    [Fact]
    public void ASetupProgramThatCouldNotBeReadIsNotTheScannedOne()
    {
        FileStream? held = null;
        Stopped(
            Pack(
                step =>
                {
                    if (_did.Count(d => d == "build") == 3) { held = new FileStream(Built, FileMode.Open, FileAccess.Read, FileShare.None); return 0; }
                    return Builds(step);
                },
                _ =>
                {
                    held?.Dispose();   // in time for the copy, too late for the fingerprint
                    return 0;
                }),
            "is not known to be the file Microsoft Defender scanned", "scan", "build", "build", "build", "scan");
    }

    [Fact]
    public void ASetupProgramIsTakenOutWhenLookingAtItFails() =>
        Stopped(Pack(inspect: () => throw new InvalidOperationException("no answer")), "no answer", "scan", "build", "build", "build", "scan", "inspect");

    [Fact]
    public void ASetupProgramSomeoneElsePutOutIsLeftAlone()
    {
        (int exit, string said) = Pack(step => { Write(Put, "someone's"); return Builds(step); });
        Assert.Equal(2, exit);
        Assert.Contains(PackFacts.SetupName(Version) + " came into the output folder while this one was built", said, StringComparison.Ordinal);
        Assert.Equal("someone's", File.ReadAllText(Put));
    }

    // ---- a trial that stops ----

    [Theory]
    [InlineData("before", "old.dll is not part of the layout", 0)]
    [InlineData("fails", "ended with code 1", 1)]
    [InlineData("nothing", "the build made no ", 3)]
    [InlineData("spoils", "old.dll is not part of the layout", 3)]
    public void ATrialStopsWhereAPackDoes(string wrong, string expected, int builds)
    {
        if (wrong == "before") { Write(@"publish\old.dll"); }
        (int exit, string said) = Saying(() => TrialPack.Run(_request, new TrialPack.TrialTools(
            step =>
            {
                _did.Add("build");
                return wrong switch { "fails" => 1, "nothing" => 0, "spoils" => BuildsAndSpoils(step), _ => Builds(step) };
            },
            _ => new Inspection([], [PackFacts.TrialRefusal(PackFacts.SetupName(Version))]))));
        Assert.Equal(2, exit);
        Assert.Contains(expected, said, StringComparison.Ordinal);
        Assert.Equal(builds, _did.Count);
        Assert.False(Directory.Exists(_request.OutputDir));
    }
}
