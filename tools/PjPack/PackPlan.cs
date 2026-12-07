// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PjPack;

/// <summary>What is fixed about Puddle Jumper's installer, in one place, so the command, the checks and the tests say the same thing.</summary>
public static class PackFacts
{
    /// <summary>Velopack's id for the app: also the name of the folder it is installed in (<c>C:\Program Files\PuddleJumper</c>).</summary>
    public const string PackId = "PuddleJumper";

    /// <summary>The name the person sees (Start menu, Apps list, the installer's windows).</summary>
    public const string Title = "Puddle Jumper";

    /// <summary>The publisher the Apps list shows.</summary>
    public const string Authors = "SGC Labs";

    /// <summary>The app's program, inside <c>current\</c> of the install folder.</summary>
    public const string MainExe = "PuddleJumper.App.exe";

    /// <summary>The elevated launcher, beside the app: the app starts it from its own folder by this name, and it starts the helper (issue sgc-labs/Chappaai#183).</summary>
    public const string HelperExe = "PuddleJumper.Elevated.exe";

    /// <summary>The managed helper the launcher (<see cref="HelperExe"/>) starts, beside it.</summary>
    public const string HelperProgram = "PuddleJumper.Elevated.Helper.exe";

    /// <summary>
    /// The MSI's upgrade code, the same in every version of the package (read from the 0.9.0 MSI). The app asks Windows Installer for its own
    /// package by this code when it removes itself (issue sgc-labs/Chappaai#193), so a pack whose MSI carries another fails.
    /// </summary>
    public const string UpgradeCode = "{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}";

    /// <summary>The only platform built.</summary>
    public const string Runtime = "win-x64";

    /// <summary>The one version of the packing tool the owner approved; <c>.config\dotnet-tools.json</c> and the Velopack package reference name the same.</summary>
    public const string VpkVersion = "1.2.161";

    /// <summary>
    /// Where the MSI puts the app. Setup.exe has no such setting (checked in <c>docs\packaging-puddle-jumper.md</c>: it installs per user, where the
    /// helper refuses to run), so the MSI is the only installer that is published.
    /// </summary>
    public const string InstallLocation = "PerMachine";

    /// <summary>One Start menu entry and no desktop icon.</summary>
    public const string Shortcuts = "StartMenuRoot";

    /// <summary>The program's icon, from this app's own folder of assets.</summary>
    public const string IconPath = @"assets\logo-pj\PuddleJumper.ico";

    /// <summary>The licence text the installer shows (the repository's own file, copied as .txt: vpk refuses a licence with no extension).</summary>
    public const string LicencePath = "LICENSE";

    /// <summary>What the installer says before it installs (a plain-text file kept with the tool).</summary>
    public const string ReadmePath = @"tools\PjPack\InstallerReadme.txt";

    /// <summary>The picture on the installer's first and last pages (issue #26): 493 x 312, made by <c>assets\logo-pj\installer\build-installer-art.ps1</c>.</summary>
    public const string DialogArtPath = @"assets\logo-pj\installer\dialog.bmp";

    /// <summary>The strip at the top of the installer's other pages: 493 x 58, made by the same script.</summary>
    public const string BannerArtPath = @"assets\logo-pj\installer\banner.bmp";

    /// <summary>The text of the installer's first page (a plain-text file kept with the tool).</summary>
    public const string WelcomePath = @"tools\PjPack\InstallerWelcome.txt";

    /// <summary>The text of the installer's last page, above the box that opens the app.</summary>
    public const string ConclusionPath = @"tools\PjPack\InstallerConclusion.txt";

    /// <summary>The file vpk makes for the MSI: it names the package and the channel (<c>win</c>), not the version.</summary>
    public const string VpkMsiName = PackId + "-win.msi";

    /// <summary>The MSI as it is published, with its version in the name (#87): the packer renames vpk's file to this straight away.</summary>
    public static string MsiName(string version) => $"{PackId}-{version}-win.msi";

    /// <summary>The per-user installer vpk makes whatever is asked: not published, because the helper refuses to run from where it installs.</summary>
    public const string SetupName = PackId + "-win-Setup.exe";

    /// <summary>The files the publish folder must hold (relative to it) for the app to work once installed.</summary>
    public static IReadOnlyList<string> LayoutFiles { get; } =
    [
        MainExe,
        HelperExe,
        HelperProgram,
        @"snowflake\sgc-snowflake.exe",
        @"snowflake\THIRD-PARTY-NOTICES.txt",
        @"snowflake\LICENSE-snowflake.txt",
        "LICENSE",
        "THIRD-PARTY-NOTICES.md",
        "THIRD-PARTY-NOTICES-dotnet.txt",
    ];

    /// <summary>The package file vpk makes for a version.</summary>
    public static string PackageName(string version) => $"{PackId}-{version}-full.nupkg";
}

/// <summary>One run of the packer.</summary>
/// <param name="Version">The version, such as 0.9.0.</param>
/// <param name="PublishDir">The folder <c>dotnet publish -p:ReleasePublish=true</c> filled.</param>
/// <param name="OutputDir">Where the release files go: empty or not there yet.</param>
/// <param name="StagingDir">Where the licence and readme are copied for vpk.</param>
/// <param name="RepoRoot">The folder holding the solution (*.sln).</param>
public sealed record PackRequest(string Version, string PublishDir, string OutputDir, string StagingDir, string RepoRoot);

/// <summary>What is checked before vpk runs, and the command it is given.</summary>
public static partial class PackPlan
{
    private const int MostMajorOrMinor = 255, MostPatch = 65535;   // the MSI's own limits on a product version

    [GeneratedRegex(@"^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainVersion();

    /// <summary>Why this version cannot be packed, or null. Three plain numbers, because an MSI's version is three numbers (255, 255 and 65535 at most).</summary>
    public static string? VersionProblem(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        Match m = PlainVersion().Match(version);
        if (!m.Success) { return $"The version '{version}' is not three plain numbers such as 0.9.0."; }
        int major = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), minor = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), patch = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        return major > MostMajorOrMinor || minor > MostMajorOrMinor || patch > MostPatch
            ? $"The version '{version}' is too big for an MSI: the first two numbers may be at most {MostMajorOrMinor} and the third at most {MostPatch}."
            : null;
    }

    /// <summary>
    /// The version to pack, from Directory.Build.props (the one every project is built with), or null: a <c>Version</c> if one is set (MSBuild then
    /// ignores <c>VersionPrefix</c> and <c>VersionSuffix</c>, so this does too), else the three numbers of <c>VersionPrefix</c> (a label such as -beta
    /// is in <c>VersionSuffix</c>, and is not part of what an MSI can hold). The file is read as XML, so a tag inside a comment is not a setting, and
    /// only the properties of a <c>PropertyGroup</c> count (an item's own <c>Version</c> is not the product's). A file that is not XML throws.
    /// </summary>
    public static string? VersionFromProps(string propsText)
    {
        ArgumentNullException.ThrowIfNull(propsText);
        IReadOnlyList<XElement> properties = [.. XDocument.Parse(propsText).Descendants().Where(e => e.Parent?.Name.LocalName == "PropertyGroup")];
        foreach (string name in new[] { "Version", "VersionPrefix" })
        {
            string? value = properties.Where(e => e.Name.LocalName == name).Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0);
            if (value is not null) { return value; }
        }
        return null;
    }

    /// <summary>Everything that stops a pack, each as one plain sentence; empty when it may go ahead. Nothing is changed.</summary>
    public static IReadOnlyList<string> Problems(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<string> problems = [];
        if (VersionProblem(request.Version) is { } version) { problems.Add(version); }
        if (!Directory.Exists(request.PublishDir))
        {
            problems.Add($"The publish folder is not there: {request.PublishDir}. Make it with the publish command in docs\\packaging-puddle-jumper.md.");
            return problems;
        }
        foreach (string file in PackFacts.LayoutFiles)
        {
            string path = Path.Combine(request.PublishDir, file);
            if (!File.Exists(path)) { problems.Add($"The publish folder has no {file}."); }
        }
        foreach (string entry in Directory.EnumerateFileSystemEntries(request.PublishDir, "*", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(entry), relative = Path.GetRelativePath(request.PublishDir, entry);
            if (new FileInfo(entry).Attributes.HasFlag(FileAttributes.ReparsePoint)) { problems.Add($"{relative} is a link: an installed layout holds no links."); }
            else if (HasForbiddenName(name)) { problems.Add($"{relative} must not be in the layout (symbols, scripts and the installer's own programs are never shipped)."); }
            else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !HasOurVersionInfo(entry))
            {
                problems.Add($"{relative} has no version information of ours ({PackFacts.Authors}, {PackFacts.Title}, a description and a version): build it with them (#99).");
            }
        }
        string app = Path.Combine(request.PublishDir, PackFacts.MainExe);
        if (File.Exists(app) && FileVersionOf(app) is { } built && !BuiltAs(built, request.Version))
        {
            problems.Add($"{PackFacts.MainExe} was built as version {built}, not {request.Version}: publish again, or pack the version it was built as.");
        }
        foreach (string repoFile in new[] { PackFacts.IconPath, PackFacts.LicencePath, PackFacts.ReadmePath, PackFacts.DialogArtPath, PackFacts.BannerArtPath, PackFacts.WelcomePath, PackFacts.ConclusionPath })
        {
            if (!File.Exists(Path.Combine(request.RepoRoot, repoFile))) { problems.Add($"{repoFile} is not in the repository."); }
        }
        problems.AddRange(InstallerArtProblems(request.RepoRoot));
        if (Directory.Exists(request.OutputDir) && Directory.EnumerateFileSystemEntries(request.OutputDir).Any())
        {
            problems.Add($"The output folder is not empty: {request.OutputDir}. vpk adds to what is there (older releases make delta packages), so a release is always packed into a new folder.");
        }
        return problems;
    }

    /// <summary>The arguments vpk is given, one string each (nothing is quoted or joined, so a path with a space cannot split).</summary>
    public static IReadOnlyList<string> VpkArguments(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return
        [
            "pack",
            "--packId", PackFacts.PackId,
            "--packVersion", request.Version,
            "--packDir", request.PublishDir,
            "--mainExe", PackFacts.MainExe,
            "--packTitle", PackFacts.Title,
            "--packAuthors", PackFacts.Authors,
            "--runtime", PackFacts.Runtime,
            "--icon", Path.Combine(request.RepoRoot, PackFacts.IconPath),
            "--instLocation", PackFacts.InstallLocation,
            "--shortcuts", PackFacts.Shortcuts,
            "--msi",
            "--noPortable",
            "--instLicense", StagedLicence(request),
            "--instReadme", StagedReadme(request),
            "--instWelcome", Path.Combine(request.RepoRoot, PackFacts.WelcomePath),
            "--instConclusion", Path.Combine(request.RepoRoot, PackFacts.ConclusionPath),
            "--msiDialogBackground", Path.Combine(request.RepoRoot, PackFacts.DialogArtPath),
            "--msiTopBanner", Path.Combine(request.RepoRoot, PackFacts.BannerArtPath),
            "--outputDir", request.OutputDir,
        ];
    }

    /// <summary>Why the installer's pictures or words cannot go in the MSI as they are, each as one sentence (a file that is not there is said once, above).</summary>
    private static IEnumerable<string> InstallerArtProblems(string repoRoot)
    {
        string dialog = Path.Combine(repoRoot, PackFacts.DialogArtPath), banner = Path.Combine(repoRoot, PackFacts.BannerArtPath);
        string welcome = Path.Combine(repoRoot, PackFacts.WelcomePath), conclusion = Path.Combine(repoRoot, PackFacts.ConclusionPath);
        string?[] found =
        [
            File.Exists(dialog) ? InstallerArt.PictureProblem(PackFacts.DialogArtPath, File.ReadAllBytes(dialog), InstallerArt.Width, InstallerArt.DialogHeight) : null,
            File.Exists(banner) ? InstallerArt.PictureProblem(PackFacts.BannerArtPath, File.ReadAllBytes(banner), InstallerArt.Width, InstallerArt.BannerHeight) : null,
            File.Exists(welcome) ? InstallerArt.TextProblem(PackFacts.WelcomePath, File.ReadAllText(welcome)) : null,
            File.Exists(conclusion) ? InstallerArt.TextProblem(PackFacts.ConclusionPath, File.ReadAllText(conclusion)) : null,
        ];
        return found.OfType<string>();
    }

    /// <summary>The licence copy vpk is given.</summary>
    public static string StagedLicence(PackRequest request) => Path.Combine(request.StagingDir, "LICENSE.txt");

    /// <summary>The readme copy vpk is given.</summary>
    public static string StagedReadme(PackRequest request) => Path.Combine(request.StagingDir, "InstallerReadme.txt");

    /// <summary>Copies the repository's licence and the readme into a new staging folder, byte for byte.</summary>
    public static void Stage(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Directory.Exists(request.StagingDir)) { Directory.Delete(request.StagingDir, recursive: true); }
        Directory.CreateDirectory(request.StagingDir);
        File.Copy(Path.Combine(request.RepoRoot, PackFacts.LicencePath), StagedLicence(request));
        File.Copy(Path.Combine(request.RepoRoot, PackFacts.ReadmePath), StagedReadme(request));
    }

    private static bool HasForbiddenName(string name) =>
        name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".vbs", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Update.exe", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Squirrel.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a program's product version (<c>0.8.0-beta+abc123</c>, <c>0.9.0+abc123</c> or <c>0.9.0.0</c>) is the version being packed.</summary>
    public static bool BuiltAs(string built, string version) =>
        built == version || (built.StartsWith(version, StringComparison.Ordinal) && built.Length > version.Length && built[version.Length] is '.' or '+' or '-');

    private static string? FileVersionOf(string path) => FileVersionInfo.GetVersionInfo(path).ProductVersion;

    /// <summary>Whether a shipped program says who made it, what it is and its version, as Properties and Task Manager show them (#99).</summary>
    public static bool HasOurVersionInfo(string path)
    {
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        return info.CompanyName == PackFacts.Authors && info.ProductName == PackFacts.Title
            && !string.IsNullOrWhiteSpace(info.FileDescription) && !string.IsNullOrWhiteSpace(info.FileVersion);
    }
}
