// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Text;

namespace PjPack;

/// <summary>
/// <c>dotnet run -c Release --project tools\PjPack -- pack [--version 0.9.0] [--publish &lt;folder&gt;] [--out &lt;folder&gt;]</c>
/// <para>
/// Packs the publish folder (docs\packaging-puddle-jumper.md) into Puddle Jumper's per-machine installer with the vpk tool the repository pins
/// (<c>.config\dotnet-tools.json</c>, restored by <c>dotnet tool restore</c>), takes away the one installer that must never be published, and
/// adds the one custom action that makes uninstalling from Windows' list of apps remove sharing too and the size that list shows (<c>patch</c> does only those two, for a
/// folder packed earlier), and looks at what came out without installing it. <c>inspect</c> does only the last part. Exit code: 0 done and as
/// designed, 1 the command line was wrong, 2 refused before packing or something in the release is not as designed. It installs nothing.
/// </para>
/// </summary>
public static class Program
{
    private static readonly TimeSpan PackLimit = TimeSpan.FromMinutes(15);

    /// <summary>The program's entry.</summary>
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is not ("pack" or "inspect" or "patch")) { return Usage("Say pack, patch or inspect."); }
        string command = args[0];
        string? version = null, publish = null, output = null;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--version" when i + 1 < args.Length: version = args[++i]; break;
                case "--publish" when i + 1 < args.Length: publish = args[++i]; break;
                case "--out" when i + 1 < args.Length: output = args[++i]; break;
                default: return Usage($"Not understood: {args[i]}");
            }
        }
        string? root = FindRoot();
        if (root is null) { return Usage("No solution (*.sln) was found above the current folder: run this from inside the repository."); }
        try { version ??= PackPlan.VersionFromProps(File.ReadAllText(Path.Combine(root, "Directory.Build.props"))); }
        catch (System.Xml.XmlException e) { return Usage($"Directory.Build.props is not valid XML ({e.Message}): fix it or give --version."); }
        if (version is null) { return Usage("The version is not in Directory.Build.props: give --version."); }
        string dist = Path.Combine(root, "dist", "PuddleJumper");
        PackRequest request = new(version, Path.GetFullPath(publish ?? Path.Combine(dist, "publish")), Path.GetFullPath(output ?? Path.Combine(dist, "releases")), Path.Combine(dist, "pack-staging"), root);
        return command switch
        {
            "pack" => Pack(request),
            "patch" => Patch(request) ?? Inspect(request),
            _ => Inspect(request),
        };
    }

    private static int Pack(PackRequest request)
    {
        IReadOnlyList<string> problems = PackPlan.Problems(request);
        if (problems.Count > 0)
        {
            foreach (string p in problems) { Console.Error.WriteLine("Not packed: " + p); }
            return 2;
        }
        PackPlan.Stage(request);
        List<string> args = ["tool", "run", "vpk", "--", .. PackPlan.VpkArguments(request)];
        Console.WriteLine($"Packing version {request.Version} with vpk {PackFacts.VpkVersion} (restored from .config\\dotnet-tools.json; run `dotnet tool restore` first if this says the tool is not there).");
        (int exit, string output) = Run(DotnetExe(), args, request.RepoRoot);
        if (exit != 0)
        {
            Console.Error.WriteLine($"vpk ended with code {exit}.");
            return 2;
        }
        if (!output.Contains($"Velopack CLI {PackFacts.VpkVersion}", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"The tool that ran says it is not vpk {PackFacts.VpkVersion} (the owner approved that version only). Check .config\\dotnet-tools.json.");
            return 2;
        }
        string setup = Path.Combine(request.OutputDir, PackFacts.SetupName);
        if (File.Exists(setup))
        {
            File.Delete(setup);
            Console.WriteLine($"Deleted {PackFacts.SetupName}: it installs for one person only, in their profile, where the helper refuses to run. Only {PackFacts.MsiName(request.Version)} is published.");
        }
        string made = Path.Combine(request.OutputDir, PackFacts.VpkMsiName);
        if (File.Exists(made))
        {
            File.Move(made, Path.Combine(request.OutputDir, PackFacts.MsiName(request.Version)), overwrite: true);   // the version in the name (#87): two downloads can be told apart
            Console.WriteLine($"Renamed {PackFacts.VpkMsiName} to {PackFacts.MsiName(request.Version)}.");
        }
        return Patch(request) ?? Inspect(request);
    }

    /// <summary>
    /// Adds the removal action (issue sgc-labs/Chappaai#222) and then the size in Windows' list of apps (issue #49) to the MSI vpk made: each on a copy, in a transaction, read back and
    /// checked, then put in place of the original.
    /// Null when it is done (or was already there), the exit code when it could not be.
    /// </summary>
    private static int? Patch(PackRequest request)
    {
        string msi = Path.Combine(request.OutputDir, PackFacts.MsiName(request.Version));
        if (!File.Exists(msi))
        {
            Console.Error.WriteLine($"Not patched: {PackFacts.MsiName(request.Version)} is not in {request.OutputDir}.");
            return 2;
        }
        try
        {
            bool changed = UninstallRemoval.PatchFile(msi, path => new WindowsInstallerTables(path, write: true), path => new WindowsInstallerTables(path));
            Console.WriteLine(changed
                ? $"Added {UninstallRemoval.ActionName} to {PackFacts.MsiName(request.Version)}: removing Puddle Jumper from Windows' list of apps now removes sharing too."
                : $"{PackFacts.MsiName(request.Version)} already had {UninstallRemoval.ActionName}.");
            bool sized = AppsListSize.PatchFile(msi, path => new WindowsInstallerTables(path, write: true), path => new WindowsInstallerTables(path));
            Console.WriteLine(sized
                ? $"Added {AppsListSize.ValueName} to {PackFacts.MsiName(request.Version)}'s record in Windows' list of apps: Settings > Apps should show its size (issue #49)."
                : $"{PackFacts.MsiName(request.Version)} already had {AppsListSize.ValueName}.");
            bool checks = WindowsUpdatesCheck.PatchFile(msi, path => new WindowsInstallerTables(path, write: true), path => new WindowsInstallerTables(path));
            Console.WriteLine(checks
                ? $"Added the Windows updates check to {PackFacts.MsiName(request.Version)}: it stops on a Windows 10 (builds {WindowsUpdatesCheck.FirstBuild} to {WindowsUpdatesCheck.LastBuild}) whose update number is below {WindowsUpdatesCheck.FirstFixedUpdate} and says to install Windows updates (issue #92)."
                : $"{PackFacts.MsiName(request.Version)} already had the Windows updates check.");
            if (changed || sized || checks) { Console.WriteLine("Sign the MSI after this, never before."); }
            return null;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or System.Reflection.TargetInvocationException or System.Runtime.InteropServices.COMException)
        {
            // the removal action may already be in the MSI when the size is what failed: a rerun finds it and adds only what is missing
            Console.Error.WriteLine("Not fully patched: " + (e is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner.Message : e.Message));
            return 2;
        }
    }

    private static int Inspect(PackRequest request)
    {
        Inspection result;
        try { result = ReleaseInspector.Inspect(request.OutputDir, request.Version, InstallerArtFiles.FromRepo(request.RepoRoot), path => new WindowsInstallerTables(path)); }
        catch (Exception e) when (e is InvalidOperationException or System.Reflection.TargetInvocationException or System.Runtime.InteropServices.COMException)
        {
            // a table that could not be read is not a table with nothing in it: the release is not passed
            Console.Error.WriteLine("Problem: the release could not be looked at: " + (e is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner.Message : e.Message));
            return 2;
        }
        foreach (string line in result.Report) { Console.WriteLine(line); }
        foreach (string problem in result.Problems) { Console.Error.WriteLine("Problem: " + problem); }
        Console.WriteLine(result.Problems.Count == 0 ? "The release is as the design needs." : $"{result.Problems.Count} problem(s) found.");
        return result.Problems.Count == 0 ? 0 : 2;
    }

    private static (int Exit, string Output) Run(string exe, IReadOnlyList<string> args, string folder)
    {
        ProcessStartInfo start = new(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = folder };
        foreach (string a in args) { start.ArgumentList.Add(a); }
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        StringBuilder captured = new();
        object gate = new();
        void Take(string? line)
        {
            if (line is null) { return; }
            lock (gate) { _ = captured.AppendLine(line); Console.WriteLine(line); }
        }
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
        process.OutputDataReceived += (_, e) => Take(e.Data);
        process.ErrorDataReceived += (_, e) => Take(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(PackLimit))
        {
            process.Kill(entireProcessTree: true);
            return (-1, captured.ToString());
        }
        process.WaitForExit();   // the output handlers are finished after this
        return (process.ExitCode, captured.ToString());
    }

    /// <summary>The .NET command line this was started from, else the user-level SDK the routine check uses, else the one on the path.</summary>
    private static string DotnetExe()
    {
        string? host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (host is not null && File.Exists(host)) { return host; }
        string user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet", "dotnet.exe");
        return File.Exists(user) ? user : "dotnet";
    }

    private static string? FindRoot()
    {
        for (DirectoryInfo? d = new(Directory.GetCurrentDirectory()); d is not null; d = d.Parent)
        {
            if (d.EnumerateFiles("*.sln").Any()) { return d.FullName; }
        }
        return null;
    }

    private static int Usage(string problem)
    {
        Console.Error.WriteLine(problem);
        Console.Error.WriteLine("PjPack pack|patch|inspect [--version 0.9.0] [--publish <publish folder>] [--out <release folder>]");
        return 1;
    }
}
