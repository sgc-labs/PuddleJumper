// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Xml.Linq;

namespace PjPack;

/// <summary>Reads the tables of an MSI (read only: nothing is installed or changed). A table that is not there has no rows; any other failure to read one is thrown. Dispose it to let go of the file.</summary>
public interface IMsiTables : IDisposable
{
    /// <summary>The rows of a table, each as the text of the named columns in order (with no column named, each row is an empty array: only how many rows there are).</summary>
    IReadOnlyList<string[]> Rows(string table, params string[] columns);
}

/// <summary>What looking at a release came to.</summary>
/// <param name="Report">What is in it, line by line.</param>
/// <param name="Problems">What is wrong with it, each as one sentence; empty when it is as the design needs.</param>
public sealed record Inspection(IReadOnlyList<string> Report, IReadOnlyList<string> Problems);

/// <summary>
/// Looks at the release without installing anything: the one setup program in the release folder, read back as WiX's own tool takes it apart (Burn's
/// manifest, the setup window it runs, the MSI it carries), and the MSI's tables (where it puts the app, what it runs, what it changes on the PC). Each
/// fact the design relies on is a problem when it does not hold (docs\packaging-puddle-jumper.md, "What the setup does").
/// </summary>
public static class ReleaseInspector
{
    private const string Current = "current", RootDirectory = "InstallFolder";
    private static readonly XNamespace Burn = "http://wixtoolset.org/schemas/v4/2008/Burn";

    /// <summary>The folder, inside what <c>wix burn extract</c> writes, that holds Burn's manifest and the setup window (its <c>-oba</c>).</summary>
    public const string ReadBackWindowFolder = "ba";

    /// <summary>The folder, inside what <c>wix burn extract</c> writes, that holds the MSI (the bundle's attached container).</summary>
    public const string ReadBackPackageFolder = "WixAttachedContainer";

    /// <summary>The folder, inside the read-back folder, that the MSI's files are taken out into (Windows Installer's administrative extraction).</summary>
    public const string ReadBackFilesFolder = "files";

    /// <summary>Looks at a release folder.</summary>
    /// <param name="outputDir">The folder the setup program was put in.</param>
    /// <param name="version">The version that was packed.</param>
    /// <param name="readBackDir">An empty folder to take the setup program apart in.</param>
    /// <param name="readBack">Takes a setup program apart into a folder (<see cref="ReadBackWindowFolder"/> and <see cref="ReadBackPackageFolder"/>); the problem, or null.</param>
    /// <param name="openMsi">Opens an MSI's tables.</param>
    /// <param name="publishDir">The publish folder the pack was made from, to compare the MSI's files with; null when there is none to compare (<c>inspect</c>).</param>
    /// <param name="takeOutFiles">Takes an MSI's files out into a folder, installing nothing; the problem, or null. Needed with <paramref name="publishDir"/>.</param>
    public static Inspection Inspect(string outputDir, string version, string readBackDir, Func<string, string, string?> readBack, Func<string, IMsiTables> openMsi,
        string? publishDir = null, Func<string, string, string?>? takeOutFiles = null)
    {
        ArgumentNullException.ThrowIfNull(outputDir);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(readBackDir);
        ArgumentNullException.ThrowIfNull(readBack);
        ArgumentNullException.ThrowIfNull(openMsi);
        List<string> report = [], problems = [];
        if (!Directory.Exists(outputDir))
        {
            return new Inspection(report, [$"The release folder is not there: {outputDir}."]);
        }
        if (FinalPath.IsInside(outputDir, readBackDir) || FinalPath.IsInside(readBackDir, outputDir))
        {
            return new Inspection(report, [$"The folder to take the setup program apart in, {readBackDir}, and the release folder, {outputDir}, hold one another: it is emptied, so nothing was looked at."]);
        }
        report.Add("Files:");
        foreach (FileInfo file in new DirectoryInfo(outputDir).EnumerateFiles().OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            report.Add($"  {file.Name}  {file.Length:N0} bytes");
        }
        string setupName = PackFacts.SetupName(version), setup = Path.Join(outputDir, setupName);
        foreach (string other in Directory.EnumerateFileSystemEntries(outputDir).Select(Path.GetFileName).OfType<string>().Where(n => !n.Equals(setupName, StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"{other} is in the release folder: only {setupName} is published (one download, DESIGN_SYSTEM.md section 10).");
        }
        if (!File.Exists(setup))
        {
            problems.Add($"{setupName} is not in the release folder.");
            return new Inspection(report, problems);
        }
        report.Add($"The setup program to publish: {setupName}, SHA-256 {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(setup)))}");
        Expect(!PackPlan.IsTrial(setup), PackFacts.TrialRefusal(setupName), problems);
        Expect(PackPlan.HasOurVersionInfo(setup), $"{setupName} has no version information of ours ({PackFacts.Authors}, {PackFacts.Title}, a description and a version).", problems);
        Expect(PackPlan.FileVersionOf(setup) is { } built && PackPlan.BuiltAs(built, version), $"{setupName} says it is version '{PackPlan.FileVersionOf(setup)}', not {version}.", problems);

        // Held open while the folder is emptied, so that Windows refuses to delete it whatever the two folders are called.
        using (new FileStream(setup, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (Directory.Exists(readBackDir)) { Directory.Delete(readBackDir, recursive: true); }
        }
        Directory.CreateDirectory(readBackDir);
        if (readBack(setup, readBackDir) is { } failed)
        {
            problems.Add($"{setupName} could not be read back: {failed}");
            return new Inspection(report, problems);
        }
        string manifest = Path.Join(readBackDir, ReadBackWindowFolder, "manifest.xml");
        if (!File.Exists(manifest)) { problems.Add($"{setupName} has no Burn manifest: it is not a setup program WiX made."); }
        else { InspectManifest(XDocument.Load(manifest), version, report, problems); }
        InspectWindow(Path.Join(readBackDir, ReadBackWindowFolder), version, report, problems);

        string msiPath = Path.Join(readBackDir, ReadBackPackageFolder, PackFacts.MsiName(version));
        if (File.Exists(msiPath))
        {
            report.Add($"The MSI inside: {PackFacts.MsiName(version)}, SHA-256 {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(msiPath)))}");
            using (IMsiTables msi = openMsi(msiPath)) { InspectMsi(msi, version, report, problems); }
            if (publishDir is not null)
            {
                ArgumentNullException.ThrowIfNull(takeOutFiles);
                string files = Path.Join(readBackDir, ReadBackFilesFolder);
                Directory.CreateDirectory(files);
                if (takeOutFiles(msiPath, files) is { } notOut) { problems.Add($"The MSI's files could not be taken out to compare: {notOut}"); }
                else { CompareWithPublish(files, publishDir, report, problems); }
            }
        }
        else { problems.Add($"{setupName} does not carry {PackFacts.MsiName(version)}."); }
        return new Inspection(report, problems);
    }

    /// <summary>
    /// The MSI's files, taken out, against the publish folder the pack was made from: the same names and the same bytes, so a setup program built from
    /// anything else (an MSI left from an earlier build) is never passed.
    /// </summary>
    public static void CompareWithPublish(string takenOut, string publishDir, List<string> report, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(problems);
        string[] installed = [.. Directory.EnumerateDirectories(takenOut, Current, SearchOption.AllDirectories)
            .Where(d => string.Equals(Path.GetFileName(Path.GetDirectoryName(d)), PackFacts.FolderName, StringComparison.OrdinalIgnoreCase))];
        if (installed.Length != 1)
        {
            problems.Add($"The MSI's files, taken out, have {installed.Length} folders {PackFacts.FolderName}\\{Current}, not one.");
            return;
        }
        Dictionary<string, string> inMsi = Hashes(installed[0]), published = Hashes(publishDir);
        int before = problems.Count;
        foreach (string missing in published.Keys.Except(inMsi.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal))
        {
            problems.Add($"{missing} is in the publish folder but not in the MSI.");
        }
        foreach (string extra in inMsi.Keys.Except(published.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal))
        {
            problems.Add($"{extra} is in the MSI but not in the publish folder.");
        }
        foreach (string changed in inMsi.Keys.Where(k => published.TryGetValue(k, out string? hash) && hash != inMsi[k]).Order(StringComparer.Ordinal))
        {
            problems.Add($"{changed} in the MSI is not the published file: the MSI was built from something else.");
        }
        if (problems.Count == before) { report.Add($"The MSI's {inMsi.Count} files are byte for byte the publish folder's."); }
    }

    private static Dictionary<string, string> Hashes(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(
            f => Path.GetRelativePath(folder, f), f => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(f))), StringComparer.OrdinalIgnoreCase);

    /// <summary>Burn's manifest: who the setup is, where its entry in the Apps list goes, and the one package it installs (WiX's Burn manifest schema).</summary>
    public static void InspectManifest(XDocument manifest, string version, List<string> report, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(problems);
        XElement? root = manifest.Root;
        if (root is null || root.Name != Burn + "BurnManifest") { problems.Add("The Burn manifest is not one."); return; }
        string A(XElement? e, string name) => e?.Attribute(name)?.Value ?? string.Empty;

        XElement[] related = [.. root.Elements(Burn + "RelatedBundle")];
        report.Add($"Setup program: upgrade code {string.Join(", ", related.Select(r => A(r, "Code") + " (" + A(r, "Action") + ")"))}, Burn {A(root, "EngineVersion")}, 64-bit {A(root, "Win64")}");
        Expect(related.Length == 1 && string.Equals(A(related[0], "Code"), PackFacts.BundleUpgradeCode, StringComparison.OrdinalIgnoreCase) && A(related[0], "Action") == "Upgrade",
            $"The setup program's upgrade code is not {PackFacts.BundleUpgradeCode} alone: a newer setup would not replace an older one, and the app's own removal finds its setup by that code.", problems);
        Expect(A(root, "Win64") == "yes", "The setup program is not 64-bit.", problems);

        XElement? registration = root.Element(Burn + "Registration");
        XElement? arp = registration?.Element(Burn + "Arp");
        report.Add($"Its entry in Windows' list of apps: {A(arp, "DisplayName")} {A(arp, "DisplayVersion")} by {A(arp, "Publisher")}, for {A(registration, "Scope")}, Modify {(A(arp, "DisableModify") == "yes" ? "hidden" : "shown")}, help {A(arp, "HelpLink")}");
        Expect(A(registration, "Scope") == "perMachine", "The setup program does not install for everyone on the PC (its Scope is not perMachine): the helper refuses to run from a person's own folder.", problems);
        Expect(A(registration, "Version") == version, $"The setup program's version is '{A(registration, "Version")}', not {version}.", problems);
        Expect(string.Equals(A(registration, "PrimaryUpgradeCode"), PackFacts.BundleUpgradeCode, StringComparison.OrdinalIgnoreCase), $"The setup program's entry carries the upgrade code '{A(registration, "PrimaryUpgradeCode")}', not {PackFacts.BundleUpgradeCode}.", problems);
        Expect(A(arp, "DisplayName") == PackFacts.Title, $"The Apps list would show '{A(arp, "DisplayName")}', not {PackFacts.Title}.", problems);
        Expect(A(arp, "Publisher") == PackFacts.Authors, $"The Apps list would show the publisher '{A(arp, "Publisher")}', not {PackFacts.Authors}.", problems);
        Expect(A(arp, "DisplayVersion") == version, $"The Apps list would show version '{A(arp, "DisplayVersion")}', not {version}.", problems);
        Expect(A(arp, "DisableModify") == "yes", "The Apps list would offer Modify: Puddle Jumper has nothing to change, only to repair or remove.", problems);

        XElement[] packages = [.. root.Element(Burn + "Chain")?.Elements().Where(e => e.Name.LocalName.EndsWith("Package", StringComparison.Ordinal)) ?? []];
        if (packages is not [{ } package] || package.Name != Burn + "MsiPackage")
        {
            problems.Add($"The setup program installs {packages.Length} package(s), not exactly one MSI: it must carry {PackFacts.MsiName(version)} and nothing else.");
            return;
        }
        string hidden = package.Elements(Burn + "MsiProperty").FirstOrDefault(p => A(p, "Id") == "ARPSYSTEMCOMPONENT") is { } p ? A(p, "Value") : string.Empty;
        Expect(package.Elements(Burn + "MsiProperty").Any(p => A(p, "Id") == "DESKTOPSHORTCUT" && A(p, "Value") == "[DesktopShortcut]"),
            "The setup program does not pass the desktop shortcut's choice to the MSI: no DESKTOPSHORTCUT property from [DesktopShortcut].", problems);
        string[] codes = [.. package.Elements(Burn + "RelatedPackage").Select(r => A(r, "Id")).Distinct(StringComparer.OrdinalIgnoreCase)];
        report.Add($"It installs one MSI, for {A(package, "Scope")}, cached {A(package, "Cache")}, kept out of the Apps list: {(hidden == "1" ? "yes" : "no")}, its upgrade code {string.Join(", ", codes)}");
        Expect(A(package, "Scope") == "perMachine", "The MSI inside is not for everyone on the PC.", problems);
        Expect(A(package, "Cache") == "remove", $"The setup program keeps a copy of the MSI (Cache is '{A(package, "Cache")}', not remove): the whole MSI left in ProgramData for nothing.", problems);
        Expect(A(package, "Permanent") != "yes", "The MSI inside is permanent: removing Puddle Jumper would leave it installed.", problems);
        Expect(hidden == "1", "The MSI would show its own entry in the Apps list beside the setup program's (ARPSYSTEMCOMPONENT is not 1): two entries, and removing one leaves the other.", problems);
        Expect(codes.Length == 2 && codes.Contains(PackFacts.MsiUpgradeCode, StringComparer.OrdinalIgnoreCase) && codes.Contains(PackFacts.BetaUpgradeCode, StringComparer.OrdinalIgnoreCase),
            $"The MSI inside is not known by its upgrade code {PackFacts.MsiUpgradeCode} and the 0.8.0 beta's {PackFacts.BetaUpgradeCode} alone.", problems);
        // Burn tells the setup window about an installed beta only through this entry, and only when it is not detect-only: the run is then an update (sgc-shared's SetupFlow.ReplacesEarlier)
        Expect(package.Elements(Burn + "RelatedPackage").Where(r => string.Equals(A(r, "Id"), PackFacts.BetaUpgradeCode, StringComparison.OrdinalIgnoreCase)).ToArray() is [{ } betaRow] && A(betaRow, "OnlyDetect") == "no",
            "The setup program would not see the 0.8.0 beta as an earlier version it replaces (its MSI's entry for the beta's upgrade code is missing, doubled or detect-only).", problems);

        XElement? ux = root.Element(Burn + "UX");
        string primary = A(ux, "PrimaryPayloadId");
        string window = ux?.Elements(Burn + "Payload").FirstOrDefault(e => A(e, "Id") == primary) is { } w ? A(w, "FilePath") : string.Empty;
        report.Add($"The window it runs: {window}");
        Expect(window == PackFacts.SetupWindow, $"The setup program runs '{window}', not {PackFacts.SetupWindow}: it would not show the family's setup window.", problems);
    }

    private static void InspectWindow(string folder, string version, List<string> report, List<string> problems)
    {
        string window = Path.Join(folder, PackFacts.SetupWindow);
        if (!File.Exists(window))
        {
            problems.Add($"The setup program does not carry {PackFacts.SetupWindow}.");
            return;
        }
        Expect(PackPlan.HasOurVersionInfo(window), $"{PackFacts.SetupWindow} has no version information of ours.", problems);
        Expect(PackPlan.FileVersionOf(window) is { } built && PackPlan.BuiltAs(built, version), $"{PackFacts.SetupWindow} was built as '{PackPlan.FileVersionOf(window)}', not {version}.", problems);
        foreach (string pdb in Directory.EnumerateFiles(folder, "*.pdb", SearchOption.AllDirectories)) { problems.Add($"The setup program carries {Path.GetFileName(pdb)}."); }
        InspectWindowRuntime(folder, problems);
        report.Add($"{PackFacts.SetupWindow}: version {PackPlan.FileVersionOf(window)}, {Directory.EnumerateFiles(folder).Count()} files beside it in the setup program");
    }

    /// <summary>The files the setup window runs with: itself and exactly these, and no .NET of its own.</summary>
    public static readonly string[] SetupWindowFiles =
        [PackFacts.SetupWindow, PackFacts.SetupWindow + ".config", "Sgc.Setup.dll", "Sgc.Shell.dll", "WixToolset.BootstrapperApplicationApi.dll", "mbanative.dll"];

    /// <summary>What Burn itself puts beside the setup window when it runs it (and <c>wix burn extract</c> reads back): its manifest, the window's data and the bundle's icon.</summary>
    public static readonly string[] BurnFiles = ["manifest.xml", "BootstrapperApplicationData.xml", "BootstrapperExtensionData.xml", "WixBundle.ico"];

    /// <summary>
    /// The setup window runs on the .NET Framework 4.8 Windows has, and nothing else: it is built for 4.8; its .config is the
    /// family's (sgc-shared's src\Sgc.SetupProgram.props), naming one supportedRuntime, .NET Framework 4 (v4.0), and no sku, so on a PC with an older .NET
    /// Framework 4 the program still starts and the family's own check (Sgc.Setup's FrameworkCheck) stops it, where a sku would have .NET show its own message,
    /// which waits for an answer even in a quiet run; its manifest names Windows 10 and per-monitor DPI, which on 4.8 decide that Windows tells it its real
    /// version (the title bar's colour) and draws it sharp; and it carries the files it needs and no other.
    /// </summary>
    public static void InspectWindowRuntime(string folder, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        string[] files = [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.OrdinalIgnoreCase)];
        string[] missing = [.. SetupWindowFiles.Except(files, StringComparer.OrdinalIgnoreCase)];
        string[] extra = [.. files.Except(SetupWindowFiles, StringComparer.OrdinalIgnoreCase).Except(BurnFiles, StringComparer.OrdinalIgnoreCase)];
        Expect(missing.Length == 0, $"The setup window is missing {string.Join(", ", missing)}.", problems);
        Expect(extra.Length == 0, $"The setup window carries files it does not run with: {string.Join(", ", extra)}.", problems);
        string window = Path.Join(folder, PackFacts.SetupWindow);
        if (!File.Exists(window)) { return; }
        string framework = PackPlan.TargetFrameworkOf(window);
        Expect(framework == ".NETFramework,Version=v4.8", $"{PackFacts.SetupWindow} is built for '{framework}', not .NET Framework 4.8.", problems);
        string config = Path.Join(folder, PackFacts.SetupWindow + ".config");
        XElement[] runtimes = [];
        try
        {
            // every startup element, as the family's rule (SetupProgramConfig.Problems) reads them: a second one must not hide a sku
            XElement? root = File.Exists(config) ? XDocument.Load(config).Root : null;
            Expect(root is null || root.Name.LocalName == "configuration", $"{PackFacts.SetupWindow}.config is not a configuration.", problems);
            runtimes = [.. root?.Elements("startup").Elements("supportedRuntime") ?? []];
        }
        catch (System.Xml.XmlException e) { problems.Add($"{PackFacts.SetupWindow}.config is not XML Windows can read: {e.Message}"); }
        Expect(runtimes.Length == 1 && (string?)runtimes[0].Attribute("version") == "v4.0",
            $"{PackFacts.SetupWindow}.config does not name one supportedRuntime, .NET Framework 4 (v4.0).", problems);
        foreach (string sku in runtimes.Select(r => (string?)r.Attribute("sku")).OfType<string>())
        {
            problems.Add($"{PackFacts.SetupWindow}.config names the sku '{sku}': on a PC without that version, .NET Framework's own message would wait for an answer, even in a quiet run.");
        }
        // the program's own manifest resource, read as XML: a name in a comment, or in an element Windows does not read, is not a setting
        (bool windows10, bool perMonitorV2) = WindowManifestSettings(PackPlan.ManifestOf(window), problems);
        Expect(windows10, $"{PackFacts.SetupWindow}'s manifest does not name Windows 10: on 4.8 Windows would tell it it runs on Windows 8, and its title bar would stay light.", problems);
        Expect(perMonitorV2, $"{PackFacts.SetupWindow}'s manifest does not ask for per-monitor DPI: Windows would stretch it blurred.", problems);
    }

    /// <summary>The Windows 10 GUID in a manifest's compatibility section (Microsoft Learn, "Application manifests", supportedOS).</summary>
    public const string Windows10Id = "{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}";

    /// <summary>
    /// Whether a program's manifest names Windows 10 (a <c>supportedOS</c> element with its Id in the compatibility.v1 namespace) and asks for per-monitor
    /// DPI version 2 (a <c>dpiAwareness</c> element in the 2016 WindowsSettings namespace whose first value is PerMonitorV2: Windows takes the first value it
    /// knows, so a list that starts with another one does not get V2). A manifest that is not XML is a problem and names neither.
    /// </summary>
    public static (bool Windows10, bool PerMonitorV2) WindowManifestSettings(string manifest, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(problems);
        string text = manifest.Trim('\uFEFF', '\0', ' ', '\r', '\n', '\t');
        if (text.Length == 0) { return (false, false); }
        XDocument doc;
        try { doc = XDocument.Parse(text); }
        catch (System.Xml.XmlException e)
        {
            problems.Add($"{PackFacts.SetupWindow}'s manifest is not XML Windows can read: {e.Message}");
            return (false, false);
        }
        XNamespace compatibility = "urn:schemas-microsoft-com:compatibility.v1", settings = "http://schemas.microsoft.com/SMI/2016/WindowsSettings";
        bool windows10 = doc.Descendants(compatibility + "supportedOS").Any(e => string.Equals((string?)e.Attribute("Id"), Windows10Id, StringComparison.OrdinalIgnoreCase));
        bool perMonitorV2 = doc.Descendants(settings + "dpiAwareness").Any(e => e.Value.Split(',')[0].Trim() == "PerMonitorV2");
        return (windows10, perMonitorV2);
    }

    // the desktop shortcut is made only when the person asked (DESKTOPSHORTCUT), and an update or a repair reads that back from what the shortcut's own
    // component wrote, so it is kept
    private static void InspectDesktopShortcut(IMsiTables msi, string[][] shortcuts, List<string> problems)
    {
        string component = shortcuts.FirstOrDefault(s => s[1] == "DesktopFolder") is { } desktop ? desktop[4] : string.Empty;
        Expect(msi.Rows("Component", "Component", "Condition").Any(c => c[0] == component && c[1] == "DESKTOPSHORTCUT=\"1\""),
            "The MSI makes the desktop shortcut whether or not it was asked for: its component's condition is not DESKTOPSHORTCUT=\"1\".", problems);
        string signature = msi.Rows("AppSearch", "Property", "Signature_").FirstOrDefault(r => r[0] == "DESKTOPSHORTCUT") is { } found ? found[1] : string.Empty;
        Expect(msi.Rows("RegLocator", "Signature_", "Root", "Key", "Name").Any(r => r[0] == signature && r[1] == "2" && r[2] == @"Software\SGC Labs\PuddleJumper" && r[3] == "DesktopShortcut"),
            "An update or a repair would not keep the desktop shortcut: the MSI does not read back whether it was asked for.", problems);
    }

    /// <summary>The MSI's tables: who it is, where it puts the app, what it runs and what it changes on the PC.</summary>
    public static void InspectMsi(IMsiTables msi, string version, List<string> report, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(msi);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(problems);
        Dictionary<string, string> property = msi.Rows("Property", "Property", "Value").ToDictionary(r => r[0], r => r[1], StringComparer.Ordinal);
        string P(string name) => property.TryGetValue(name, out string? value) ? value : string.Empty;
        report.Add($"MSI: product {P("ProductName")} {P("ProductVersion")}, by {P("Manufacturer")}, for everyone on the PC: ALLUSERS={P("ALLUSERS")}, upgrade code {P("UpgradeCode")}");
        Expect(P("ALLUSERS") == "1", "The MSI is not a per-machine installer (ALLUSERS is not 1): it would install in the person's profile, where the helper refuses to run.", problems);
        Expect(P("ProductVersion") == version, $"The MSI's version is '{P("ProductVersion")}', not {version}.", problems);
        Expect(P("ProductName") == PackFacts.Title, $"The MSI's name is '{P("ProductName")}', not {PackFacts.Title}.", problems);
        Expect(P("Manufacturer") == PackFacts.Authors, $"The MSI's publisher is '{P("Manufacturer")}', not {PackFacts.Authors}.", problems);
        Expect(string.Equals(P("UpgradeCode"), PackFacts.MsiUpgradeCode, StringComparison.OrdinalIgnoreCase), $"The MSI's upgrade code is '{P("UpgradeCode")}', not {PackFacts.MsiUpgradeCode}.", problems);

        Dictionary<string, (string Parent, string Name)> directories = msi.Rows("Directory", "Directory", "Directory_Parent", "DefaultDir").ToDictionary(r => r[0], r => (r[1], LongName(r[2])), StringComparer.Ordinal);
        (string Parent, string Name) install = directories.TryGetValue(RootDirectory, out var d) ? d : (string.Empty, string.Empty);
        report.Add($"Where it installs: [{install.Parent}]{install.Name}  (C:\\Program Files\\{install.Name} on a 64-bit PC)");
        Expect(install.Parent == "ProgramFiles64Folder" && install.Name == PackFacts.FolderName, $"The MSI installs in [{install.Parent}]{install.Name}, not in Program Files\\{PackFacts.FolderName}.", problems);

        // A folder whose id has no small letter is a public property, which whoever starts Windows Installer may set on its command line; a private one "cannot be
        // overridden at a command line" (Microsoft Learn, "Private Properties"). A public install folder could be one others can change, and the removal runs
        // the helper in it as the system. TARGETDIR is Windows Installer's own root.
        foreach (string open in directories.Keys.Where(id => id != "TARGETDIR" && !id.Any(char.IsLower)).Order(StringComparer.Ordinal))
        {
            problems.Add($"The MSI's folder {open} has a public id: it can be moved from the command line.");
        }

        IReadOnlyList<string> files = FilePaths(msi);
        report.Add($"Where the files go (under the install folder): {files.Count} files, all in {Current}\\");
        foreach (string layout in PackFacts.LayoutFiles)
        {
            if (!files.Contains(Current + "\\" + layout, StringComparer.OrdinalIgnoreCase)) { problems.Add($"The MSI does not put {layout} in {Current}\\."); }
        }
        foreach (string stray in files.Where(f => !f.StartsWith(Current + "\\", StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"The MSI puts {stray} outside {Current}\\.");
        }
        foreach (string unwanted in files.Where(f => f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(f) is "Update.exe" or "Squirrel.exe"))
        {
            problems.Add($"The MSI installs {unwanted}: symbols and the old installer's programs are never shipped.");
        }
        foreach (string dump in files.Where(f => Path.GetFileName(f).Equals(PackFacts.CreateDumpExe, StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"The MSI installs {dump}: {PackFacts.CreateDumpIs}.");
        }

        foreach (string table in new[] { "ServiceInstall", "LockPermissions", "MsiLockPermissionsEx", "Environment", "Extension", "ODBCDriver" })
        {
            int rows = msi.Rows(table).Count;
            if (rows > 0) { problems.Add($"The MSI has {rows} row(s) in its {table} table: it changes more of the PC than the design says."); }
        }
        foreach (string[] reg in msi.Rows("Registry", "Root", "Key"))
        {
            if (reg[1].Contains("\\Run", StringComparison.OrdinalIgnoreCase)) { problems.Add($"The MSI writes a start-with-Windows entry ({reg[1]}); that choice belongs to the person, in the app."); }
        }
        report.Add("It sets no permissions of its own: the folders get Program Files' (no LockPermissions table), and it makes no service, no start-with-Windows entry and no environment change.");

        string[][] shortcuts = [.. msi.Rows("Shortcut", "Shortcut", "Directory_", "Name", "Target", "Component_")];
        report.Add($"Shortcuts: {string.Join("; ", shortcuts.Select(s => $"{LongName(s[2])} in [{s[1]}] to {s[3]}"))}");
        bool Ours(string[] s, string folder) => s[1] == folder && LongName(s[2]) == PackFacts.Title && s[3].EndsWith("]" + PackFacts.MainExe, StringComparison.OrdinalIgnoreCase);
        Expect(shortcuts.Length == 2 && shortcuts.Count(s => Ours(s, "ProgramMenuFolder")) == 1 && shortcuts.Count(s => Ours(s, "DesktopFolder")) == 1,
            $"The MSI does not make exactly two shortcuts, \"{PackFacts.Title}\" to {PackFacts.MainExe}: one in the Start menu and one on the desktop.", problems);
        InspectDesktopShortcut(msi, shortcuts, problems);

        string[][] sequence = [.. msi.Rows("InstallExecuteSequence", "Action", "Condition")];
        bool replaces = msi.Rows("Upgrade", "UpgradeCode", "VersionMin", "VersionMax", "Attributes", "Remove", "ActionProperty").Any(u => RemovesEveryOlderOne(u, version))
            && sequence.Any(s => s[0] == "RemoveExistingProducts");
        report.Add($"A newer MSI replaces an older one: {(replaces ? "yes (it removes the old product first)" : "no")}.");
        Expect(replaces, $"The MSI does not replace an older Puddle Jumper (no Upgrade row for {PackFacts.MsiUpgradeCode} that removes every version below {version}, or no RemoveExistingProducts).", problems);
        // The 0.8.0 beta came from Velopack under an upgrade code of its own (docs\decisions.md): one row that removes every version of it, the way
        // an older Puddle Jumper is removed (not detect-only, no highest version, the whole product), so 0.9.0 installs over the beta (Microsoft Learn, "Upgrade table").
        string[][] beta = [.. msi.Rows("Upgrade", "UpgradeCode", "VersionMin", "VersionMax", "Attributes", "Remove", "ActionProperty").Where(u => string.Equals(u[0], PackFacts.BetaUpgradeCode, StringComparison.OrdinalIgnoreCase))];
        bool replacesBeta = beta is [{ } row] && row[1] == "0.0.0" && row[2].Length == 0 && int.TryParse(row[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int attributes)
            && (attributes & UpgradeOnlyDetect) == 0 && (attributes & UpgradeVersionMinInclusive) != 0 && row[4].Length == 0 && row[5].Length > 0;
        report.Add($"It replaces the 0.8.0 beta: {(replacesBeta ? "yes (every version of its upgrade code, removed first)" : "no")}.");
        Expect(replacesBeta, $"The MSI does not replace the 0.8.0 beta: it needs exactly one Upgrade row for {PackFacts.BetaUpgradeCode} that removes every version of it, or the beta stays beside it.", problems);

        // Nothing in the MSI runs but the helper's two actions (sharing made ready, sharing removed) and WiX's closing of an open copy of the app: no start of the
        // app, as the setup window offers "Open Puddle Jumper" itself.
        string[] actions = [.. msi.Rows("CustomAction", "Action").Select(a => a[0])];
        foreach (string other in actions.Where(a => a != UninstallRemoval.ActionName && a != InstallReady.ActionName && !AppClose.Actions.Contains(a)))
        {
            problems.Add($"The MSI has the custom action {other}: only {UninstallRemoval.ActionName}, {InstallReady.ActionName} and WiX's {string.Join(", ", AppClose.Actions)} are designed.");
        }
        IReadOnlyList<string> removal = UninstallRemoval.Problems(msi);
        problems.AddRange(removal);
        if (removal.Count == 0)
        {
            report.Add($"Removing Puddle Jumper from Windows' list of apps also removes sharing: {UninstallRemoval.ActionName} runs {PackFacts.HelperExe} {UninstallRemoval.ActionTarget} as the system, before the files go, on a complete removal only.");
        }
        IReadOnlyList<string> service = ServiceRemoval.Problems(msi);
        problems.AddRange(service);
        if (service.Count == 0)
        {
            report.Add($"Sharing is never left on by an uninstall: if {ServiceRemoval.Service} is still there after the helper, and it is ours, Windows Installer stops and deletes it, or the uninstall fails. The MSI names no other service.");
        }
        IReadOnlyList<string> ready = InstallReady.Problems(msi);
        problems.AddRange(ready);
        if (ready.Count == 0)
        {
            report.Add($"Installing or updating gets sharing ready and leaves it stopped: {InstallReady.ActionName} runs {PackFacts.HelperExe} {InstallReady.ActionTarget} as the system once the install has succeeded, never in a repair.");
        }
        IReadOnlyList<string> keptLog = SupportLogKept.Problems(msi);
        problems.AddRange(keptLog);
        if (keptLog.Count == 0)
        {
            report.Add($"An update keeps the helper's support log: the only file the MSI removes by name is {SupportLogKept.LockName} in {SupportLogKept.FolderName}, on removal only; the other removal rows are folders, which go only when empty.");
        }
        IReadOnlyList<string> closing = AppClose.Problems(msi);
        problems.AddRange(closing);
        if (closing.Count == 0)
        {
            report.Add($"An open copy of the app is closed before the files are replaced or removed: {AppClose.ActionName} asks every {AppClose.Target} on the installing person's desktop to end its session, waits up to {AppClose.TimeoutMilliseconds / 1000} s, and {AppClose.DeferredName} ends any copy still running, in any session, as the system (exit code {AppClose.TerminateExitCode}, no restart asked), then waits up to {AppClose.WaitMilliseconds / 1000} s for it to be gone. After RemoveExistingProducts, before RemoveFiles and InstallFiles.");
        }
    }

    /// <summary>Each file's path under the install folder, from the MSI's File, Component and Directory tables (a name is "short|long": the long one is used).</summary>
    public static IReadOnlyList<string> FilePaths(IMsiTables msi) => [.. FileKeys(msi).Select(f => f.Path)];

    /// <summary>Each file's key in the File table and its path under the install folder.</summary>
    public static IReadOnlyList<(string Key, string Path)> FileKeys(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        Dictionary<string, (string Parent, string Name)> directories = msi.Rows("Directory", "Directory", "Directory_Parent", "DefaultDir")
            .ToDictionary(r => r[0], r => (r[1], LongName(r[2])), StringComparer.Ordinal);
        Dictionary<string, string> componentDirectory = msi.Rows("Component", "Component", "Directory_").ToDictionary(r => r[0], r => r[1], StringComparer.Ordinal);
        List<(string Key, string Path)> paths = [];
        foreach (string[] file in msi.Rows("File", "File", "Component_", "FileName"))
        {
            if (!componentDirectory.TryGetValue(file[1], out string? directory)) { continue; }
            List<string> parts = [LongName(file[2])];
            for (int depth = 0; directory is { Length: > 0 } && depth < 20; depth++)
            {
                if (directory == RootDirectory) { break; }
                if (!directories.TryGetValue(directory, out (string Parent, string Name) dir)) { parts.Add("?"); break; }
                parts.Add(dir.Name);
                directory = dir.Parent;
            }
            parts.Reverse();
            paths.Add((file[0], string.Join('\\', parts)));
        }
        return paths;
    }

    private static string LongName(string defaultDir)
    {
        int colon = defaultDir.IndexOf(':', StringComparison.Ordinal);   // a Directory row's "target:source" names: the target is where it installs
        string target = colon >= 0 ? defaultDir[..colon] : defaultDir;
        int bar = target.IndexOf('|', StringComparison.Ordinal);
        return bar >= 0 ? target[(bar + 1)..] : target;
    }

    // the Upgrade table's attribute bits (Microsoft Learn, "Upgrade table"): msidbUpgradeAttributesOnlyDetect and msidbUpgradeAttributesVersionMinInclusive
    private const int UpgradeOnlyDetect = 0x2, UpgradeVersionMinInclusive = 0x100;

    // the other row with this upgrade code only looks for a newer version
    private static bool RemovesEveryOlderOne(string[] row, string version) =>
        string.Equals(row[0], PackFacts.MsiUpgradeCode, StringComparison.OrdinalIgnoreCase)
        && row[1].Length == 0
        && row[2] == version
        && int.TryParse(row[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int attributes)
        && (attributes & UpgradeOnlyDetect) == 0
        && row[4].Length == 0
        && row[5].Length > 0;

    private static void Expect(bool holds, string problem, List<string> problems)
    {
        if (!holds) { problems.Add(problem); }
    }
}
