// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace PjPack;

/// <summary>Reads the tables of an MSI (read only: nothing is installed or changed). A table that is not there has no rows; any other failure to read one is thrown. Dispose it to let go of the file.</summary>
public interface IMsiTables : IDisposable
{
    /// <summary>The rows of a table, each as the text of the named columns in order (with no column named, each row is an empty array: only how many rows there are).</summary>
    IReadOnlyList<string[]> Rows(string table, params string[] columns);

    /// <summary>The bytes of the Binary table's row with this name (a picture or a program the installer carries), or null when there is none.</summary>
    byte[]? Binary(string name);
}

/// <summary>What looking at a release came to.</summary>
/// <param name="Report">What is in it, line by line.</param>
/// <param name="Problems">What is wrong with it, each as one sentence; empty when it is as the design needs.</param>
public sealed record Inspection(IReadOnlyList<string> Report, IReadOnlyList<string> Problems);

/// <summary>
/// Looks at what vpk made, without installing anything: the files and their sizes, the package's own list and manifest, and the MSI's tables (where it
/// puts the app, what it runs when it installs and uninstalls, what it changes on the PC). Each fact the design relies on is a problem when it does not
/// hold (docs\packaging-puddle-jumper.md, "What the MSI does").
/// </summary>
public static class ReleaseInspector
{
    private const string Current = "current", RootDirectory = "INSTALLFOLDER";

    /// <summary>Looks at a release folder.</summary>
    /// <param name="outputDir">The folder vpk wrote to.</param>
    /// <param name="version">The version that was packed.</param>
    /// <param name="art">The pictures and words the installer's pages must carry, as the repository has them.</param>
    /// <param name="openMsi">Opens an MSI's tables.</param>
    public static Inspection Inspect(string outputDir, string version, InstallerArtFiles art, Func<string, IMsiTables> openMsi)
    {
        ArgumentNullException.ThrowIfNull(outputDir);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(openMsi);
        List<string> report = [], problems = [];
        if (!Directory.Exists(outputDir))
        {
            return new Inspection(report, [$"The release folder is not there: {outputDir}."]);
        }
        report.Add("Files:");
        foreach (FileInfo file in new DirectoryInfo(outputDir).EnumerateFiles().OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            report.Add($"  {file.Name}  {file.Length:N0} bytes");
        }
        string msiPath = Path.Combine(outputDir, PackFacts.MsiName(version)), packagePath = Path.Combine(outputDir, PackFacts.PackageName(version));
        if (File.Exists(Path.Combine(outputDir, PackFacts.SetupName)))
        {
            problems.Add($"{PackFacts.SetupName} is here: it installs for one person only (in their profile), where the elevated helper refuses to run. It must never be published; delete it.");
        }
        if (Directory.EnumerateFiles(outputDir, "*Portable.zip").Any())
        {
            problems.Add("A Portable.zip is here: unzipped anywhere a person can write, the app cannot set up a proxy. It must never be published.");
        }
        if (File.Exists(Path.Combine(outputDir, PackFacts.VpkMsiName)))
        {
            problems.Add($"{PackFacts.VpkMsiName} is here, with no version in its name: only {PackFacts.MsiName(version)} is published. Delete it.");
        }
        if (File.Exists(packagePath)) { InspectPackage(packagePath, version, report, problems); }
        else { problems.Add($"{PackFacts.PackageName(version)} is not in the release folder."); }
        if (File.Exists(msiPath))
        {
            report.Add($"The installer to publish: {PackFacts.MsiName(version)}, SHA-256 {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(msiPath)))}");
            using IMsiTables msi = openMsi(msiPath);
            InspectMsi(msi, version, art, report, problems);
        }
        else { problems.Add($"{PackFacts.MsiName(version)} is not in the release folder."); }
        return new Inspection(report, problems);
    }

    private static void InspectPackage(string path, string version, List<string> report, List<string> problems)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        HashSet<string> names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        report.Add($"The package {Path.GetFileName(path)} holds {names.Count} entries; the app's files are under lib/app/:");
        foreach (ZipArchiveEntry e in zip.Entries.Where(e => e.FullName.StartsWith("lib/app/", StringComparison.Ordinal)).OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            report.Add($"  {e.FullName["lib/app/".Length..]}  {e.Length:N0} bytes");
        }
        foreach (string file in PackFacts.LayoutFiles)
        {
            if (!names.Contains("lib/app/" + file.Replace('\\', '/'))) { problems.Add($"The package has no {file}."); }
        }
        if (!names.Contains("lib/app/Squirrel.exe")) { problems.Add("The package has no Update.exe (Velopack's, stored as Squirrel.exe): an install could not be repaired or removed."); }
        foreach (string pdb in names.Where(n => n.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))) { problems.Add($"The package holds {pdb}."); }
        ZipArchiveEntry? nuspec = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
        if (nuspec is null) { problems.Add("The package has no manifest."); return; }
        using Stream stream = nuspec.Open();
        XElement? meta = XDocument.Load(stream).Descendants().FirstOrDefault(e => e.Name.LocalName == "metadata");
        string Field(string name) => meta?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value ?? string.Empty;
        report.Add($"Manifest: id {Field("id")}, version {Field("version")}, main program {Field("mainExe")}, runtime {Field("rid")}, shortcuts {Field("shortcutLocations")}");
        Expect(Field("id") == PackFacts.PackId, $"The manifest's id is '{Field("id")}', not {PackFacts.PackId}.", problems);
        Expect(Field("version") == version, $"The manifest's version is '{Field("version")}', not {version}.", problems);
        Expect(Field("mainExe") == PackFacts.MainExe, $"The manifest's main program is '{Field("mainExe")}', not {PackFacts.MainExe}.", problems);
        Expect(Field("rid") == PackFacts.Runtime, $"The manifest's runtime is '{Field("rid")}', not {PackFacts.Runtime}.", problems);
    }

    /// <summary>vpk's custom action that starts the app from the installer's last page.</summary>
    private const string LaunchAction = "RustLaunchApplication";

    private static void InspectMsi(IMsiTables msi, string version, InstallerArtFiles art, List<string> report, List<string> problems)
    {
        Dictionary<string, string> property = msi.Rows("Property", "Property", "Value").ToDictionary(r => r[0], r => r[1], StringComparer.Ordinal);
        string P(string name) => property.TryGetValue(name, out string? value) ? value : string.Empty;
        report.Add($"MSI: product {P("ProductName")} {P("ProductVersion")}, by {P("Manufacturer")}, for everyone on the PC: ALLUSERS={P("ALLUSERS")}");
        Expect(P("ALLUSERS") == "1", "The MSI is not a per-machine installer (ALLUSERS is not 1): it would install in the person's profile, where the helper refuses to run.", problems);
        Expect(P("ProductVersion").StartsWith(version + ".", StringComparison.Ordinal) || P("ProductVersion") == version, $"The MSI's version is '{P("ProductVersion")}', not {version}.", problems);
        Expect(P("ApplicationFolderName") == PackFacts.PackId, $"The MSI's folder name is '{P("ApplicationFolderName")}', not {PackFacts.PackId}.", problems);
        Expect(P("RustMainExeFileName") == PackFacts.MainExe, $"The MSI names '{P("RustMainExeFileName")}' as the main program, not {PackFacts.MainExe}.", problems);

        string[][] actions = [.. msi.Rows("CustomAction", "Action", "Target")];
        string? quiet = actions.FirstOrDefault(a => a[0] == "SetQuietDefaultInstallFolder")?[1];
        report.Add($"Where it installs when no one picks a folder: {quiet}  (that is C:\\Program Files\\{P("ApplicationFolderName")} on a 64-bit PC)");
        Expect(quiet == "[ProgramFiles64Folder][ApplicationFolderName]", $"The MSI's own choice of folder is '{quiet}', not Program Files.", problems);

        IReadOnlyList<string> files = FilePaths(msi);
        report.Add("Where the files go (under the install folder):");
        foreach (string f in files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)) { report.Add("  " + f); }
        foreach (string layout in PackFacts.LayoutFiles)
        {
            if (!files.Contains(Current + "\\" + layout, StringComparer.OrdinalIgnoreCase)) { problems.Add($"The MSI does not put {layout} in {Current}\\."); }
        }
        if (!files.Contains("Update.exe", StringComparer.OrdinalIgnoreCase)) { problems.Add("The MSI does not put Update.exe in the install folder."); }
        foreach (string stray in files.Where(f => !f.StartsWith(Current + "\\", StringComparison.OrdinalIgnoreCase) && f is not ("Update.exe" or ".msi-installed") && f != PackFacts.Title + ".exe"))
        {
            problems.Add($"The MSI puts {stray} outside {Current}\\ and it is not one of Velopack's own files.");
        }

        foreach (string table in new[] { "ServiceInstall", "ServiceControl", "LockPermissions", "MsiLockPermissionsEx", "Environment", "Extension", "ODBCDriver" })
        {
            int rows = msi.Rows(table).Count;
            if (rows > 0) { problems.Add($"The MSI has {rows} row(s) in its {table} table: it changes more of the PC than the design says."); }
        }
        foreach (string[] reg in msi.Rows("Registry", "Root", "Key"))
        {
            if (reg[1].Contains("\\Run", StringComparison.OrdinalIgnoreCase)) { problems.Add($"The MSI writes a start-with-Windows entry ({reg[1]}); that choice belongs to the person, in the app."); }
        }
        report.Add($"It sets no permissions of its own: the folders get Program Files' (no LockPermissions table), and it makes no service, no start-with-Windows entry and no environment change.");

        string[][] upgrade = [.. msi.Rows("Upgrade", "UpgradeCode", "VersionMax", "ActionProperty")];
        string[][] sequence = [.. msi.Rows("InstallExecuteSequence", "Action", "Condition")];
        bool replaces = upgrade.Length > 0 && sequence.Any(s => s[0] == "RemoveExistingProducts");
        report.Add($"A newer MSI replaces an older one: {(replaces ? "yes (it removes the old product first)" : "no")}.");
        Expect(upgrade.Any(u => string.Equals(u[0], PackFacts.UpgradeCode, StringComparison.OrdinalIgnoreCase)),
            $"The MSI's upgrade code is not {PackFacts.UpgradeCode}: the app's own \"Remove Puddle Jumper\" button finds its package by that code.", problems);

        // Nothing in the MSI starts the managed app (sgc-labs/PuddleJumper#57): vpk's install and uninstall hooks would start it with the rights and the environment of whoever runs the installer.
        // The check is UninstallRemoval.Problems, below; here only what was found.
        string[][] hooks = [.. actions.Where(a => UninstallRemoval.HookActions.Contains(a[0], StringComparer.Ordinal))];
        report.Add(hooks.Length == 0
            ? "vpk's deferred install and uninstall hooks, which only start the app, are not in the MSI."
            : $"vpk's hooks are still in it: {string.Join(", ", hooks.Select(h => h[0]))}.");
        // The one start that is left (sgc-labs/PuddleJumper#57): vpk's launch at the Finish button. It is reported, not judged: whether to keep "opens after install" is the owner's decision,
        // and what the app gets when the installer was started elevated is for the virtual machine to say (docs/packaging-puddle-jumper.md, "What the MSI does").
        string[][] launches = [.. msi.Rows("CustomAction", "Action", "Type").Where(a => a[0] == LaunchAction)];
        string[][] launchEvents = [.. msi.Rows("ControlEvent", "Dialog_", "Control_", "Event", "Argument", "Condition").Where(e => e[3] == LaunchAction)];
        report.Add(launches.Length == 0 && launchEvents.Length == 0
            ? $"{LaunchAction}, vpk's start of the app at the Finish button, is not in the MSI."
            : $"{LaunchAction} is in the MSI (custom action: {(launches.Length == 0 ? "none" : string.Join("; ", launches.Select(l => $"type {l[1]}")))}; " +
              $"run by {(launchEvents.Length == 0 ? "no control event" : string.Join("; ", launchEvents.Select(e => $"{e[0]}/{e[1]} ({e[2]}) when {e[4]}")))}): " +
              "the app is started at Finish by the installer's own window, with the rights and the environment of that process (not run, not read from Velopack's DLL).");
        string? cleanup = sequence.FirstOrDefault(s => s[0] == "RustCleanup")?[1];
        if (cleanup is not null)
        {
            // Velopack's own clean-up at removal, run by its library as the system. What it deletes has not been read; sgc-labs/PuddleJumper#57 decides in a virtual machine whether an upgrade loses the support log.
            report.Add($"Velopack's RustCleanup runs when: {cleanup}. A newer MSI replaces an older one by removing it first, so this runs on an upgrade unless the condition says otherwise.");
        }

        // The removal of the proxy when Windows removes the app (issue sgc-labs/Chappaai#222): the one custom action PjPack adds after vpk has made the MSI.
        IReadOnlyList<string> removal = UninstallRemoval.Problems(msi);
        problems.AddRange(removal);
        if (removal.Count == 0)
        {
            report.Add($"Removing Puddle Jumper from Windows' list of apps also removes sharing: {UninstallRemoval.ActionName} runs {PackFacts.HelperExe} {UninstallRemoval.ActionTarget} as the system, at sequence {UninstallRemoval.Sequence} (after InstallInitialize, before RemoveFiles), when {UninstallRemoval.Condition}; an upgrade or a repair does not run it.");
        }

        // The size Windows' list of apps shows (issue #49): the one Registry row PjPack adds after vpk has made the MSI.
        IReadOnlyList<string> size = AppsListSize.Problems(msi);
        problems.AddRange(size);
        if (size.Count == 0)
        {
            report.Add($"Windows' list of apps shows a size: {AppsListSize.ValueName} = {AppsListSize.Kilobytes(msi)} KB (the installed files), written with the rest of the record in {AppsListSize.Component}.");
        }

        // The refusal of a Windows 10 missing its updates (issue #92), where the app would close at start: the search and launch condition PjPack adds after vpk.
        IReadOnlyList<string> updates = WindowsUpdatesCheck.Problems(msi);
        problems.AddRange(updates);
        if (updates.Count == 0)
        {
            report.Add($"The installer stops on a Windows 10 (builds {WindowsUpdatesCheck.FirstBuild} to {WindowsUpdatesCheck.LastBuild}, read from the registry) whose update number is below {WindowsUpdatesCheck.FirstFixedUpdate}, in its pages and in a silent install, and says: {WindowsUpdatesCheck.Message}");
        }

        // Puddle Jumper's own look in the installer's pages (issue #26), instead of Windows Installer's grey ones.
        IReadOnlyList<string> look = InstallerArt.Problems(msi, art);
        problems.AddRange(look);
        if (look.Count == 0)
        {
            report.Add($"The installer's pages show Puddle Jumper's picture ({InstallerArt.DialogStream}, {InstallerArt.BannerStream}) byte for byte as the repository has them, and its own first and last words (line ends aside).");
        }
    }

    /// <summary>Each file's path under the install folder, from the MSI's File, Component and Directory tables (a name is "short|long": the long one is used).</summary>
    public static IReadOnlyList<string> FilePaths(IMsiTables msi) => [.. FileKeys(msi).Select(f => f.Path)];

    /// <summary>Each file's key in the File table and its path under the install folder.</summary>
    public static IReadOnlyList<(string Key, string Path)> FileKeys(IMsiTables msi)
    {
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
                if (!directories.TryGetValue(directory, out (string Parent, string Name) d)) { parts.Add("?"); break; }
                parts.Add(d.Name);
                directory = d.Parent;
            }
            parts.Reverse();
            paths.Add((file[0], string.Join('\\', parts)));
        }
        return paths;
    }

    private static string LongName(string defaultDir)
    {
        int bar = defaultDir.IndexOf('|', StringComparison.Ordinal);
        return bar >= 0 ? defaultDir[(bar + 1)..] : defaultDir;
    }

    private static void Expect(bool holds, string problem, List<string> problems)
    {
        if (!holds) { problems.Add(problem); }
    }
}
