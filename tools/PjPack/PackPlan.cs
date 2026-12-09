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
    /// <summary>The folder the app is installed in, under Program Files (<c>C:\Program Files\PuddleJumper</c>).</summary>
    public const string FolderName = "PuddleJumper";

    /// <summary>The name the person sees (Start menu, Apps list, the setup window).</summary>
    public const string Title = "Puddle Jumper";

    /// <summary>The publisher the Apps list shows.</summary>
    public const string Authors = "SGC Labs";

    /// <summary>The app's program, inside <c>current\</c> of the install folder.</summary>
    public const string MainExe = "PuddleJumper.App.exe";

    /// <summary>The elevated launcher, beside the app: the app starts it from its own folder by this name, and it starts the helper (issue sgc-labs/Chappaai#183).</summary>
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

    /// <summary>The 0.8.0 beta's MSI upgrade code (Velopack's): never this installer's own, as the setup asks for the beta to be removed first.</summary>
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

    /// <summary>The build of the setup window the setup program carries: .NET Framework 4.8, which Windows has built in, so it carries no .NET (#130).</summary>
    public const string SetupWindowFramework = "net48";

    /// <summary>The program's icon, from this app's own folder of assets (the setup program's too).</summary>
    public const string IconPath = @"assets\logo-pj\PuddleJumper.ico";

    /// <summary>The MSI the package project makes for a version (its OutputName): carried inside the setup program, never published alone.</summary>
    public static string MsiName(string version) => $"PuddleJumper-{version}.msi";

    /// <summary>The setup program the bundle project makes for a version (its OutputName), with the version in the name (#87): the one file that is published.</summary>
    public static string SetupName(string version) => $"PuddleJumperSetup-{version}.exe";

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
        return problems;
    }

    /// <summary>Where the MSI is built.</summary>
    public static string MsiDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "msi");

    /// <summary>Where the setup window is published.</summary>
    public static string SetupWindowDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "setup-window");

    /// <summary>Where the setup program is built.</summary>
    public static string BundleDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "setup");

    /// <summary>
    /// Where each WiX project keeps its intermediate files for this pack (<c>BaseIntermediateOutputPath</c>), never the project's own <c>obj</c>: WiX's
    /// incremental build does not count the published files as inputs, so an <c>obj</c> left by an earlier pack gave back that pack's MSI (seen 9 Dec 2026).
    /// </summary>
    public static string IntermediateDir(PackRequest request, string project) => Path.Combine(Need(request).WorkDir, "obj", project) + Path.DirectorySeparatorChar;

    /// <summary>Where the built setup program is read back (<c>wix burn extract</c>).</summary>
    public static string ReadBackDir(PackRequest request) => Path.Combine(Need(request).WorkDir, "read-back");

    /// <summary>
    /// The three commands that make the setup program, in order: the MSI from the publish folder, the setup window, then the setup program carrying both.
    /// Each builds in Release, into the work folder, with the version given (never what a project would guess); the two WiX projects build from nothing
    /// (<c>--no-incremental</c>, with their intermediate files in the work folder, <see cref="IntermediateDir"/>).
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
                "-p:BaseIntermediateOutputPath=" + IntermediateDir(request, "msi"),
                "-p:PjVersion=" + request.Version, "-p:PjPublish=" + request.PublishDir, "-o", MsiDir(request),
            ]),
            new PackStep($"the setup window, {PackFacts.SetupWindow}",
            [
                "publish", Path.Combine(root, PackFacts.SetupWindowProject), "-c", "Release", "-f", PackFacts.SetupWindowFramework, "--nologo", "--disable-build-servers",
                "-p:ReleasePublish=true", "-p:UseArtifactsOutput=true", "-p:ArtifactsPath=" + Path.Combine(request.WorkDir, "artifacts"), "-o", SetupWindowDir(request),
            ]),
            new PackStep($"the setup program, {PackFacts.SetupName(request.Version)}",
            [
                "build", Path.Combine(root, PackFacts.BundleProject), "-c", "Release", "--nologo", "--disable-build-servers", "--no-incremental",
                "-p:BaseIntermediateOutputPath=" + IntermediateDir(request, "setup"),
                "-p:PjVersion=" + request.Version, "-p:PjMsi=" + Path.Combine(MsiDir(request), PackFacts.MsiName(request.Version)), "-p:PjSetup=" + SetupWindowDir(request), "-o", BundleDir(request),
            ]),
        ];
    }

    private static PackRequest Need(PackRequest request) => request ?? throw new ArgumentNullException(nameof(request));

    private static bool IsInside(string folder, string other)
    {
        string a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)) + Path.DirectorySeparatorChar;
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasForbiddenName(string name) =>
        name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".vbs", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Update.exe", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Squirrel.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a program's product version (<c>0.8.0-beta+abc123</c>, <c>0.9.0+abc123</c> or <c>0.9.0.0</c>) is the version being packed.</summary>
    public static bool BuiltAs(string built, string version) =>
        built == version || (built.StartsWith(version, StringComparison.Ordinal) && built.Length > version.Length && built[version.Length] is '.' or '+' or '-');

    /// <summary>A program's product version, or null.</summary>
    public static string? FileVersionOf(string path) => FileVersionInfo.GetVersionInfo(path).ProductVersion;

    /// <summary>The framework a .NET program was built for (its TargetFrameworkAttribute, such as <c>.NETFramework,Version=v4.8</c>), or empty.</summary>
    public static string TargetFrameworkOf(string path)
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
            if (md.GetString(type.Name) != "TargetFrameworkAttribute") { continue; }
            System.Reflection.Metadata.BlobReader blob = md.GetBlobReader(a.Value);
            _ = blob.ReadUInt16();   // the prolog, 0x0001
            return blob.ReadSerializedString() ?? string.Empty;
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

    /// <summary>Whether a shipped program says who made it, what it is and its version, as Properties and Task Manager show them (#99).</summary>
    public static bool HasOurVersionInfo(string path)
    {
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        return info.CompanyName == PackFacts.Authors && info.ProductName == PackFacts.Title
            && !string.IsNullOrWhiteSpace(info.FileDescription) && !string.IsNullOrWhiteSpace(info.FileVersion);
    }
}
