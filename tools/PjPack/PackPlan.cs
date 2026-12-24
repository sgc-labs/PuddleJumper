// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PjPack;

/// <summary>What is fixed about Puddle Jumper's installer, in one place, so the command, the checks and the tests say the same thing.</summary>
public static class PackFacts
{
    /// <summary>The folder the app is installed in, under Program Files (<c>C:\Program Files\PuddleJumper</c>).</summary>
    public const string FolderName = "PuddleJumper";

    /// <summary>The name the person sees (Start menu, Apps list, the setup window).</summary>
    public const string Title = "Puddle Jumper";

    /// <summary>The publisher the Apps list shows.</summary>
    public const string Authors = "SGC Labs";

    /// <summary>The app's program, inside <c>current\</c> of the install folder.</summary>
    public const string MainExe = "PuddleJumper.App.exe";

    /// <summary>The elevated launcher, beside the app: the app starts it from its own folder by this name, and it starts the helper.</summary>
    public const string HelperExe = "PuddleJumper.Elevated.exe";

    /// <summary>The managed helper the launcher (<see cref="HelperExe"/>) starts, beside it.</summary>
    public const string HelperProgram = "PuddleJumper.Elevated.Helper.exe";

    /// <summary>The setup window (src\PuddleJumper.Setup) the setup program carries and runs.</summary>
    public const string SetupWindow = "PuddleJumper.Setup.exe";

    /// <summary>The MSI's upgrade code, the same in every version (<c>installer\Package.wxs</c>; a fresh one since 0.9.0, docs\decisions.md).</summary>
    public const string MsiUpgradeCode = "{DA699A74-CEF3-4AB4-BF24-C922A3A6926F}";

    /// <summary>
    /// The setup program's upgrade code, the same in every version (<c>installer\Bundle.wxs</c>): its entry in Windows' list of apps carries it, and
    /// the app's own "Remove Puddle Jumper" finds that entry by it (AppUninstall).
    /// </summary>
    public const string BundleUpgradeCode = "{52886EC8-B836-4757-A111-2FD85949E850}";

    /// <summary>The 0.8.0 beta's MSI upgrade code (Velopack's): never this installer's own; the MSI's Upgrade table removes every version of it, so 0.9.0 installs over the beta.</summary>
    public const string BetaUpgradeCode = "{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}";

    /// <summary>The one version of WiX the installer projects use (their <c>Sdk="WixToolset.Sdk/..."</c>); its command line reads the built setup back.</summary>
    public const string WixVersion = "7.0.1";

    /// <summary>The only platform built.</summary>
    public const string Runtime = "win-x64";

    /// <summary>The MSI's project.</summary>
    public const string PackageProject = @"installer\PuddleJumper.Package.wixproj";

    /// <summary>The setup program's project (WiX's bundle: Burn, with the setup window and the MSI inside).</summary>
    public const string BundleProject = @"installer\PuddleJumper.Bundle.wixproj";

    /// <summary>The setup window's project.</summary>
    public const string SetupWindowProject = @"src\PuddleJumper.Setup\PuddleJumper.Setup.csproj";

    /// <summary>The build of the setup window the setup program carries: .NET Framework 4.8, which Windows has built in, so it carries no .NET.</summary>
    public const string SetupWindowFramework = "net48";

    /// <summary>The program's icon, from this app's own folder of assets (the setup program's too).</summary>
    public const string IconPath = @"assets\logo-pj\PuddleJumper.ico";

    /// <summary>The MSI the package project makes for a version (its OutputName): carried inside the setup program, never published alone.</summary>
    public static string MsiName(string version) => $"PuddleJumper-{version}.msi";

    /// <summary>The setup program the bundle project makes for a version (its OutputName), with the version in the name: the one file that is published.</summary>
    public static string SetupName(string version) => $"PuddleJumperSetup-{version}.exe";

    /// <summary>The words in a trial's copyright line (<c>installer\Bundle.wxs</c>): never for release (<see cref="TrialPack"/>).</summary>
    public const string TrialMark = "Trial build, not for release";

    /// <summary>A trial's file name: a release's with -trial, so no one takes it for one.</summary>
    public static string TrialSetupName(string version) => $"PuddleJumperSetup-{version}-trial.exe";

    /// <summary>What every look at a release says of a trial.</summary>
    public static string TrialRefusal(string file) => $"{file} is a trial build ({TrialMark}): Microsoft Defender never scanned it, and it is never released.";

    /// <summary>
    /// The two .NET programs, by the name of their .dll, dependency list (.deps.json) and runtime settings (.runtimeconfig.json). The helper's .exe alone is
    /// renamed (<see cref="HelperProgram"/>) when the launcher takes its place, so its other files keep this name (sgc-shared's Launcher.targets).
    /// </summary>
    public static IReadOnlyList<string> DotNetPrograms { get; } = ["PuddleJumper.App", "PuddleJumper.Elevated"];

    /// <summary>.NET's own host and core, beside the programs since they share one self-contained copy of .NET: without them neither program starts.</summary>
    public static IReadOnlyList<string> RuntimeFiles { get; } = ["hostfxr.dll", "hostpolicy.dll", "coreclr.dll", "System.Private.CoreLib.dll"];

    /// <summary>The files of the shared .NET layout the publish folder must hold: each program's three and .NET's own four (<see cref="PackPlan.RuntimeLayoutProblems"/>).</summary>
    public static IReadOnlyList<string> RuntimeLayoutFiles { get; } =
        [.. DotNetPrograms.SelectMany(p => new[] { p + ".dll", p + ".deps.json", p + ".runtimeconfig.json" }), .. RuntimeFiles];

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
        "LICENSE-EXCEPTION.md",
        "THIRD-PARTY-NOTICES.md",
        "THIRD-PARTY-NOTICES-dotnet.txt",
        .. RuntimeLayoutFiles,
    ];

    /// <summary>Tor's country lists and their notice, beside the proxy program only when the repository pins a pair (src\PuddleJumper.Publish.targets): allowed, not required.</summary>
    public static IReadOnlyList<string> CountryListFiles { get; } = [@"snowflake\geoip", @"snowflake\geoip6", @"snowflake\geoip-NOTICE.txt"];

    /// <summary>The program .NET starts only to write a crash dump; a release publish leaves it out (sgc-shared's Release.Publish.props, SgcLeaveOutCreateDump).</summary>
    public const string CreateDumpExe = "createdump.exe";

    /// <summary>What <see cref="CreateDumpExe"/> is and why it is never shipped, as the checks say it.</summary>
    public const string CreateDumpIs =
        "the program .NET starts to write a crash dump where a variable of the environment names, which Release.Publish.props leaves out so the helper, running as administrator, never does";
}

/// <summary>One run of the packer.</summary>
/// <param name="Version">The version, such as 0.9.0.</param>
/// <param name="PublishDir">The folder <c>dotnet publish -p:ReleasePublish=true</c> filled with the app.</param>
/// <param name="OutputDir">Where the release file goes: empty or not there yet.</param>
/// <param name="WorkDir">Where the MSI, the setup window and the setup program are built, and the setup program is read back: emptied first.</param>
/// <param name="RepoRoot">The folder holding the solution (*.sln).</param>
public sealed record PackRequest(string Version, string PublishDir, string OutputDir, string WorkDir, string RepoRoot);

/// <summary>One command the packer gives .NET's command line, and what it is for.</summary>
/// <param name="What">What it makes, as the packer says it.</param>
/// <param name="Arguments">The arguments, one string each (nothing is quoted or joined, so a path with a space cannot split).</param>
public sealed record PackStep(string What, IReadOnlyList<string> Arguments);

/// <summary>What is checked before anything is built, and the commands that build the setup program.</summary>
public static partial class PackPlan
{
    private const int MaxMajorOrMinor = 255, MaxPatch = 65535;   // the MSI's own limits on a product version

    [GeneratedRegex(@"^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainVersion();

    /// <summary>Why this version cannot be packed, or null. Three plain numbers, because an MSI's version is three numbers (255, 255 and 65535 at most).</summary>
    public static string? VersionProblem(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        Match m = PlainVersion().Match(version);
        if (!m.Success) { return $"The version '{version}' is not three plain numbers such as 0.9.0."; }
        int major = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), minor = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), patch = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        return major > MaxMajorOrMinor || minor > MaxMajorOrMinor || patch > MaxPatch
            ? $"The version '{version}' is too big for an MSI: the first two numbers may be at most {MaxMajorOrMinor} and the third at most {MaxPatch}."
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

    /// <summary>Left in a work folder the packer made, so it may empty it again.</summary>
    public const string WorkMarker = "pjpack-work.txt";

    private static bool IsDefaultWorkDir(PackRequest request) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.WorkDir)),
        Path.GetFullPath(Path.Combine(request.RepoRoot, "dist", "PuddleJumper", "pack-work")), StringComparison.OrdinalIgnoreCase);

    /// <summary>Everything that stops a pack, each as one plain sentence; empty when it may go ahead. Nothing is changed.</summary>
    public static IReadOnlyList<string> Problems(PackRequest request) => [.. RequestProblems(request), .. PublishProblems(request)];

    /// <summary>What is wrong with what was asked: the version, the folders and the repository's own files. Not what is in the publish folder.</summary>
    public static IReadOnlyList<string> RequestProblems(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<string> problems = [];
        if (VersionProblem(request.Version) is { } version) { problems.Add(version); }
        foreach (string repoFile in new[] { PackFacts.PackageProject, PackFacts.BundleProject, PackFacts.SetupWindowProject, PackFacts.IconPath, @"installer\Package.wxs", @"installer\Bundle.wxs" })
        {
            if (!File.Exists(Path.Combine(request.RepoRoot, repoFile))) { problems.Add($"{repoFile} is not in the repository."); }
        }
        if (Directory.Exists(request.OutputDir) && Directory.EnumerateFileSystemEntries(request.OutputDir).Any())
        {
            problems.Add($"The output folder is not empty: {request.OutputDir}. A release is always packed into a new folder, so nothing older is published with it by mistake.");
        }
        if (IsInside(request.WorkDir, request.OutputDir) || IsInside(request.OutputDir, request.WorkDir) || IsInside(request.WorkDir, request.PublishDir) || IsInside(request.PublishDir, request.WorkDir))
        {
            problems.Add("The work folder must be apart from the publish and output folders: it is emptied before the pack.");
        }
        if (IsInside(request.RepoRoot, request.WorkDir))
        {
            problems.Add("The work folder must not be the repository or a folder that holds it: it is emptied before the pack.");
        }
        if (WorkDirProblem(request) is { } work) { problems.Add(work); }
        return problems;
    }

    /// <summary>The work folder holds files this program did not make, so nothing in it may be emptied: the problem, or null.</summary>
    public static string? WorkDirProblem(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Directory.Exists(request.WorkDir) && Directory.EnumerateFileSystemEntries(request.WorkDir).Any()
            && !File.Exists(Path.Combine(request.WorkDir, WorkMarker)) && !IsDefaultWorkDir(request)
            ? $"The work folder holds files this program did not make: {request.WorkDir}. It is emptied before the pack, so give a folder that is empty or not there yet."
            : null;
    }

    /// <summary>What is wrong with the publish folder itself, looked at again once the builds that read it are done.</summary>
    public static IReadOnlyList<string> PublishProblems(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<string> problems = [];
        if (!Directory.Exists(request.PublishDir))
        {
            problems.Add($"The publish folder is not there: {request.PublishDir}. Make it with the publish command in docs\\packaging-puddle-jumper.md.");
            return problems;
        }
        foreach (string file in PackFacts.LayoutFiles.Except(PackFacts.RuntimeLayoutFiles, StringComparer.OrdinalIgnoreCase))   // those, RuntimeLayoutProblems requires
        {
            string path = Path.Combine(request.PublishDir, file);
            if (!File.Exists(path)) { problems.Add($"The publish folder has no {file}."); }
        }
        problems.AddRange(RuntimeLayoutProblems(request.PublishDir));
        foreach (string entry in Directory.EnumerateFileSystemEntries(request.PublishDir, "*", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(entry), relative = Path.GetRelativePath(request.PublishDir, entry);
            if (new FileInfo(entry).Attributes.HasFlag(FileAttributes.ReparsePoint)) { problems.Add($"{relative} is a link: an installed layout holds no links."); }
            else if (name.Equals(PackFacts.CreateDumpExe, StringComparison.OrdinalIgnoreCase)) { problems.Add($"{relative} must not be in the layout: it is {PackFacts.CreateDumpIs}."); }
            else if (HasForbiddenName(name)) { problems.Add($"{relative} must not be in the layout (symbols, scripts and installer programs are never shipped)."); }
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
        problems.AddRange(FileVersionProblems(request.PublishDir, request.Version));
        return problems;
    }

    /// <summary>
    /// Which programs and libraries of ours beside the app carry another file version than the release. Windows Installer tells two files of one name
    /// apart by it, so an equal number on a changed file could keep the old one.
    /// </summary>
    public static IReadOnlyList<string> FileVersionProblems(string publishDir, string version)
    {
        List<string> problems = [];
        foreach (string path in Directory.EnumerateFiles(publishDir).Where(IsProgramOrLibrary))
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
            if (info.CompanyName == PackFacts.Authors && info.FileVersion != version + ".0")
            {
                problems.Add($"{Path.GetFileName(path)} has the file version {info.FileVersion}, not {version}.0: publish again.");
            }
        }
        return problems;
    }

    private static bool IsProgramOrLibrary(string path) =>
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What is wrong with the shared .NET the two programs run on, each as one plain sentence; empty when the folder is what a release publish makes. The
    /// folder is published by hand, so nothing here is taken on trust: each program's .dll, dependency list and runtime settings and .NET's own host and core
    /// are there (<see cref="PackFacts.RuntimeLayoutFiles"/>); each runtime settings file names the .NET beside it and none on the PC, and turns startup hooks
    /// off (<see cref="RuntimeSettingsProblems"/>); every file a dependency list names is there, as the .NET host would otherwise look for it elsewhere; and
    /// nothing else is, so a folder holding files left from an earlier publish, or put there by hand, is refused. PublishLayoutTests runs it on a real publish.
    /// </summary>
    public static IReadOnlyList<string> RuntimeLayoutProblems(string publishDir)
    {
        ArgumentNullException.ThrowIfNull(publishDir);
        List<string> problems = [];
        foreach (string file in PackFacts.RuntimeLayoutFiles.Where(f => !File.Exists(Path.Combine(publishDir, f))))
        {
            problems.Add($"The publish folder has no {file}.");
        }
        // the files that belong: the layout's own (each top-level one, and those in its folders) and every file a program's dependency list names
        HashSet<string> belong = new(PackFacts.LayoutFiles.Concat(PackFacts.CountryListFiles), StringComparer.OrdinalIgnoreCase);
        bool listsRead = true;
        foreach (string program in PackFacts.DotNetPrograms)
        {
            string settings = Path.Combine(publishDir, program + ".runtimeconfig.json");
            if (File.Exists(settings)) { problems.AddRange(RuntimeSettingsProblems(settings)); }
            string list = program + ".deps.json", listPath = Path.Combine(publishDir, list);
            if (!File.Exists(listPath)) { listsRead = false; continue; }
            HashSet<string> named;
            try { named = NamedBy(listPath); }
            catch (JsonException e) { problems.Add($"{list} is not a dependency list .NET can read: {e.Message}"); listsRead = false; continue; }
            catch (InvalidDataException e) { problems.Add($"{list} is not a dependency list .NET can read: {e.Message}"); listsRead = false; continue; }
            belong.UnionWith(named);
            string[] missing = [.. named.Where(n => !File.Exists(Path.Combine(publishDir, n)) && !PackFacts.RuntimeLayoutFiles.Contains(n, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)];
            if (missing.Length > 0) { problems.Add($"{list} names files the publish folder does not have, which the program would look for elsewhere: {Few(missing)}. Publish again into an emptied folder."); }
        }
        if (!listsRead) { return problems; }   // without both lists, which files belong cannot be told
        HashSet<string> folders = new(belong.Select(f => Path.GetDirectoryName(f)).OfType<string>().Where(d => d.Length > 0), StringComparer.OrdinalIgnoreCase);
        foreach (string entry in Directory.EnumerateFileSystemEntries(publishDir).Order(StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(entry);
            if (Directory.Exists(entry) && folders.Contains(name))
            {
                // the layout's own folder (snowflake\), or a culture's a dependency list names: its known files, and no folder inside it
                foreach (string inner in Directory.EnumerateFileSystemEntries(entry).Order(StringComparer.OrdinalIgnoreCase))
                {
                    string relative = Path.Combine(name, Path.GetFileName(inner));
                    if (Directory.Exists(inner) || !belong.Contains(relative)) { problems.Add(Stray(relative)); }
                }
            }
            else if (Directory.Exists(entry) || !belong.Contains(name)) { problems.Add(Stray(name)); }
        }
        return problems;

        static string Stray(string relative) =>
            $"{relative} is not part of the layout: no program's dependency list names it, so it is left from an earlier publish or was put there by hand. Publish into an emptied folder.";
    }

    /// <summary>
    /// What is wrong with a program's runtime settings (its .runtimeconfig.json, as the .NET host reads it), each as one plain sentence: they must name the
    /// .NET included beside the program (<c>includedFrameworks</c> with Microsoft.NETCore.App, which a self-contained publish writes) and no .NET to look for
    /// on the PC (<c>framework</c> or <c>frameworks</c>, which a framework-dependent one writes), name no other folder to look for libraries in
    /// (<c>additionalProbingPaths</c>), and turn startup hooks off, so DOTNET_STARTUP_HOOKS loads
    /// nothing into the helper before its own code.
    /// </summary>
    public static IReadOnlyList<string> RuntimeSettingsProblems(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string file = Path.GetFileName(path);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(File.ReadAllText(path)); }
        catch (JsonException e) { return [$"{file} is not a runtime settings file .NET can read: {e.Message}"]; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("runtimeOptions", out JsonElement options) || options.ValueKind != JsonValueKind.Object)
            {
                return [$"{file} has no runtimeOptions: it is not the runtime settings a release publish writes."];
            }
            List<string> problems = [];
            bool included = options.TryGetProperty("includedFrameworks", out JsonElement frameworks) && frameworks.ValueKind == JsonValueKind.Array
                && frameworks.EnumerateArray().Any(f => f.ValueKind == JsonValueKind.Object && f.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String && n.GetString() == "Microsoft.NETCore.App");
            if (!included) { problems.Add($"{file} does not name the .NET included beside the program (includedFrameworks, Microsoft.NETCore.App): publish self-contained, with the command in docs\\packaging-puddle-jumper.md."); }
            if (options.TryGetProperty("framework", out _) || options.TryGetProperty("frameworks", out _))
            {
                problems.Add($"{file} asks for a .NET installed on the PC (framework or frameworks): the program would load .NET from wherever the PC says. Publish self-contained, with the command in docs\\packaging-puddle-jumper.md.");
            }
            if (options.TryGetProperty("additionalProbingPaths", out _))
            {
                problems.Add($"{file} names more folders to look for libraries in (additionalProbingPaths): the program could load a library from outside its own folder in Program Files, which only administrators can change.");
            }
            bool hooksOff = options.TryGetProperty("configProperties", out JsonElement config) && config.ValueKind == JsonValueKind.Object
                && config.TryGetProperty("System.StartupHookProvider.IsSupported", out JsonElement hooks) && hooks.ValueKind == JsonValueKind.False;
            if (!hooksOff) { problems.Add($"{file} does not turn startup hooks off (System.StartupHookProvider.IsSupported false): DOTNET_STARTUP_HOOKS could load a library into the program before its own code."); }
            return problems;
        }
    }

    /// <summary>
    /// Every file a program's dependency list (.deps.json) names, its code's, the runtime's and the libraries', by the path it has in the install folder
    /// (the <c>runtime</c> and <c>native</c> files of each library of each target by their names, and its <c>resources</c> files in their cultures' folders,
    /// <see cref="InCultureFolder"/>). Throws <see cref="JsonException"/> for a file that is not
    /// JSON and <see cref="InvalidDataException"/> for one that is not shaped as a dependency list.
    /// </summary>
    public static HashSet<string> NamedBy(string depsJson)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(depsJson));
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("targets", out JsonElement targets) || targets.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("it has no targets.");
        }
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty target in targets.EnumerateObject().Where(t => t.Value.ValueKind == JsonValueKind.Object))
        {
            foreach (JsonProperty library in target.Value.EnumerateObject().Where(l => l.Value.ValueKind == JsonValueKind.Object))
            {
                foreach (string kind in new[] { "runtime", "native", "resources" })
                {
                    if (library.Value.TryGetProperty(kind, out JsonElement files) && files.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty file in files.EnumerateObject()) { names.Add(kind == "resources" ? InCultureFolder(file.Name) : Path.GetFileName(file.Name)); }
                    }
                }
            }
        }
        return names;
    }

    /// <summary>
    /// Where the .NET host looks for a resources file a dependency list names: in the folder named by the culture, the last folder of its path in the list
    /// (<c>lib/net8.0/de/X.resources.dll</c> is <c>de\X.resources.dll</c>), beside the program (dotnet/runtime, hostpolicy's deps_entry_t::to_dir_path).
    /// </summary>
    public static string InCultureFolder(string listed)
    {
        ArgumentNullException.ThrowIfNull(listed);
        string file = Path.GetFileName(listed), culture = Path.GetFileName(Path.GetDirectoryName(listed) ?? string.Empty);
        return culture.Length == 0 ? file : Path.Combine(culture, file);
    }

    // a list of names short enough to read in one sentence
    private static string Few(string[] names, int most = 10) =>
        names.Length <= most ? string.Join(", ", names) : string.Join(", ", names.Take(most)) + $" and {names.Length - most} more";

    /// <summary>Where the MSI is built.</summary>
    public static string MsiDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "msi");

    /// <summary>Where the setup window is published.</summary>
    public static string SetupWindowDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "setup-window");

    /// <summary>Where the setup program is built.</summary>
    public static string BundleDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "setup");

    /// <summary>
    /// Where each WiX project keeps its intermediate files for this pack (<c>BaseIntermediateOutputPath</c>), never the project's own <c>obj</c>: WiX's
    /// incremental build does not count the published files as inputs, so an <c>obj</c> left by an earlier pack gave back that pack's MSI.
    /// </summary>
    public static string IntermediateDir(PackRequest request, string project) => Path.Combine(Need(request).WorkDir, "obj", project) + Path.DirectorySeparatorChar;

    /// <summary>Where Microsoft Defender's records of this pack go.</summary>
    public static string ScanDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "defender");

    /// <summary>Where the built setup program is read back (<c>wix burn extract</c>).</summary>
    public static string ReadBackDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "read-back");

    /// <summary>
    /// The three commands that make the setup program, in order: the MSI from the publish folder, the setup window, then the setup program carrying both.
    /// Each builds in Release, into the work folder, with the version given (never what a project would guess); the two WiX projects build from nothing
    /// (<c>--no-incremental</c>, with their intermediate files in the work folder, <see cref="IntermediateDir"/>). The packages of the MSI and of the setup window must be the ones their lock files name.
    /// </summary>
    public static IReadOnlyList<PackStep> Steps(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string root = request.RepoRoot;
        return
        [
            new PackStep($"the MSI, {PackFacts.MsiName(request.Version)}",
            [
                "build", Path.Combine(root, PackFacts.PackageProject), "-c", "Release", "--nologo", "--disable-build-servers", "--no-incremental",
                "-p:BaseIntermediateOutputPath=" + IntermediateDir(request, "msi"), "-p:RestoreLockedMode=true",
                "-p:PjVersion=" + request.Version, "-p:PjPublish=" + request.PublishDir, "-o", MsiDir(request),
            ]),
            new PackStep($"the setup window, {PackFacts.SetupWindow}",
            [
                "publish", Path.Combine(root, PackFacts.SetupWindowProject), "-c", "Release", "-f", PackFacts.SetupWindowFramework, "--nologo", "--disable-build-servers", "-p:RestoreLockedMode=true",
                "-p:PjVersion=" + request.Version, "-p:ReleasePublish=true", "-p:UseArtifactsOutput=true", "-p:ArtifactsPath=" + Path.Combine(request.WorkDir, "artifacts"), "-o", SetupWindowDir(request),
            ]),
            new PackStep($"the setup program, {PackFacts.SetupName(request.Version)}",
            [
                "build", Path.Combine(root, PackFacts.BundleProject), "-c", "Release", "--nologo", "--disable-build-servers", "--no-incremental",
                "-p:BaseIntermediateOutputPath=" + IntermediateDir(request, "setup"),
                "-p:PjVersion=" + request.Version, "-p:PjMsi=" + Path.Combine(MsiDir(request), PackFacts.MsiName(request.Version)), "-p:PjSetup=" + SetupWindowDir(request), "-o", BundleDir(request),
            ]),
        ];
    }

    /// <summary>
    /// Why a release may not be looked at with this work folder, or null: the folder is not this program's, or it and the release folder hold one another.
    /// Reading a setup program back empties a folder inside the work folder.
    /// </summary>
    public static string? InspectProblem(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return IsInside(request.WorkDir, request.OutputDir) || IsInside(request.OutputDir, request.WorkDir)
            ? $"The work folder must be apart from the release folder, {request.OutputDir}: a folder inside it is emptied."
            : WorkDirProblem(request);
    }

    private static PackRequest Need(PackRequest request) => request ?? throw new ArgumentNullException(nameof(request));

    private static bool IsInside(string folder, string other) => FinalPath.IsInside(folder, other);

    private static bool HasForbiddenName(string name) =>
        name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".vbs", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Update.exe", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Squirrel.exe", StringComparison.OrdinalIgnoreCase)
        || name.Equals(PackFacts.CreateDumpExe, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a program's product version (<c>0.8.0-beta+abc123</c>, <c>0.9.0+abc123</c> or <c>0.9.0.0</c>) is the version being packed.</summary>
    public static bool BuiltAs(string built, string version) =>
        built == version || (built.StartsWith(version, StringComparison.Ordinal) && built.Length > version.Length && built[version.Length] is '.' or '+' or '-');

    /// <summary>Whether a setup program is a trial: by its name, or by the mark in its copyright line, which stays when it is renamed.</summary>
    public static bool IsTrial(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Path.GetFileNameWithoutExtension(path).EndsWith("-trial", StringComparison.OrdinalIgnoreCase)
            || FileVersionInfo.GetVersionInfo(path).LegalCopyright?.Contains(PackFacts.TrialMark, StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>A program's product version, or null.</summary>
    public static string? FileVersionOf(string path) => FileVersionInfo.GetVersionInfo(path).ProductVersion;

    /// <summary>The framework a .NET program was built for (its TargetFrameworkAttribute, such as <c>.NETFramework,Version=v4.8</c>), or empty.</summary>
    public static string TargetFrameworkOf(string path)
    {
        try { return ReadTargetFramework(path); }
        catch (BadImageFormatException) { return string.Empty; }   // not a program, or one cut short: built for nothing the release can use
    }

    private static string ReadTargetFramework(string path)
    {
        using FileStream file = File.OpenRead(path);
        using System.Reflection.PortableExecutable.PEReader pe = new(file);
        if (!pe.HasMetadata) { return string.Empty; }
        System.Reflection.Metadata.MetadataReader md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        foreach (System.Reflection.Metadata.CustomAttributeHandle h in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            System.Reflection.Metadata.CustomAttribute a = md.GetCustomAttribute(h);
            if (a.Constructor.Kind != System.Reflection.Metadata.HandleKind.MemberReference) { continue; }
            System.Reflection.Metadata.MemberReference ctor = md.GetMemberReference((System.Reflection.Metadata.MemberReferenceHandle)a.Constructor);
            if (ctor.Parent.Kind != System.Reflection.Metadata.HandleKind.TypeReference) { continue; }
            System.Reflection.Metadata.TypeReference type = md.GetTypeReference((System.Reflection.Metadata.TypeReferenceHandle)ctor.Parent);
            if (md.GetString(type.Namespace) != "System.Runtime.Versioning" || md.GetString(type.Name) != "TargetFrameworkAttribute") { continue; }
            System.Reflection.Metadata.BlobReader blob = md.GetBlobReader(a.Value);
            if (blob.RemainingBytes < 2 || blob.ReadUInt16() != 0x0001) { return string.Empty; }   // a custom attribute's value starts with the prolog 0x0001 (ECMA-335 II.23.3)
            try { return blob.ReadSerializedString() ?? string.Empty; }
            catch (BadImageFormatException) { return string.Empty; }   // a string that runs past the blob
        }
        return string.Empty;
    }

    /// <summary>
    /// A program's Windows manifest (its first RT_MANIFEST resource, type 24) as text, or empty when it has none. Read from the program's resource table as
    /// Microsoft Learn's "PE Format" lays it out (The .rsrc Section): three levels of directories (type, name, language), each a 16-byte header whose counts of
    /// named and numbered entries are at 12 and 14, followed by 8-byte entries (a name or number, then an offset into the table whose top bit marks a directory),
    /// and at the bottom a data entry giving the manifest's address and size.
    /// </summary>
    public static string ManifestOf(string path)
    {
        try { return ReadManifest(path); }
        catch (BadImageFormatException) { return string.Empty; }   // not a program, or one cut short: it has no manifest Windows would read
    }

    private static string ReadManifest(string path)
    {
        const uint Directory = 0x80000000, Manifest = 24;
        using FileStream file = File.OpenRead(path);
        using System.Reflection.PortableExecutable.PEReader pe = new(file);
        System.Reflection.PortableExecutable.DirectoryEntry table = pe.PEHeaders.PEHeader?.ResourceTableDirectory ?? default;
        if (table.Size == 0) { return string.Empty; }
        byte[] rsrc = [.. pe.GetSectionData(table.RelativeVirtualAddress).GetContent()];
        uint U32(uint at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(rsrc.AsSpan((int)at, 4));
        int U16(uint at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(rsrc.AsSpan((int)at, 2));
        // the entry for this number in a directory, or its first entry; null when the table is shorter than it says
        uint? Entry(uint directory, uint? number)
        {
            if ((long)directory + 16 > rsrc.Length) { return null; }
            int count = U16(directory + 12) + U16(directory + 14);
            for (uint i = 0; i < count; i++)
            {
                uint entry = directory + 16 + (8 * i);
                if ((long)entry + 8 > rsrc.Length) { return null; }
                if (number is null || U32(entry) == number) { return U32(entry + 4); }
            }
            return null;
        }
        if (Entry(0, Manifest) is not { } type || (type & Directory) == 0) { return string.Empty; }
        if (Entry(type & ~Directory, null) is not { } name || (name & Directory) == 0) { return string.Empty; }
        if (Entry(name & ~Directory, null) is not { } language || (language & Directory) != 0 || (long)language + 8 > rsrc.Length) { return string.Empty; }
        int address = (int)U32(language), size = (int)U32(language + 4);
        System.Reflection.PortableExecutable.PEMemoryBlock data = pe.GetSectionData(address);
        return size <= 0 || size > data.Length ? string.Empty : System.Text.Encoding.UTF8.GetString([.. data.GetContent(0, size)]);
    }

    /// <summary>Whether a shipped program says who made it, what it is and its version, as Properties and Task Manager show them.</summary>
    public static bool HasOurVersionInfo(string path)
    {
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        return info.CompanyName == PackFacts.Authors && info.ProductName == PackFacts.Title
            && !string.IsNullOrWhiteSpace(info.FileDescription) && !string.IsNullOrWhiteSpace(info.FileVersion);
    }
}
