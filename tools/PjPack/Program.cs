// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Text;

namespace PjPack;

/// <summary>
/// <c>dotnet run -c Release --project tools\PjPack -- pack [--version 0.9.0] [--publish &lt;folder&gt;] [--out &lt;folder&gt;] [--work &lt;folder&gt;]</c>
/// <para>
/// Builds Puddle Jumper's setup program from the publish folder (docs\packaging-puddle-jumper.md): the per-machine MSI (<c>installer\Package.wxs</c>),
/// the family's setup window (src\PuddleJumper.Setup) and the setup program that carries both (<c>installer\Bundle.wxs</c>, WiX's Burn), with the
/// WiX the projects pin. Microsoft Defender scans the publish folder before the build, then the setup program and what is in it, and anything but a clean scan
/// stops the pack (<see cref="DefenderScan"/>). It puts only the setup program in the output folder, then reads it back with WiX's own tool and checks
/// what is inside without installing it. <c>inspect</c> does only the last part. Exit code: 0 done and as designed, 1 the command line was wrong, 2 refused before
/// building or something in the release is not as designed. It installs nothing.
/// </para>
/// <para>
/// <c>trial</c> takes the same options and makes a setup program for a test on a PC without Microsoft Defender: never scanned, and marked so that it can never
/// be a release (<see cref="TrialPack"/>). It goes in <c>dist\PuddleJumper\trial</c> unless <c>--out</c> says otherwise.
/// </para>
/// </summary>
public static class Program
{
    private static readonly TimeSpan StepLimit = TimeSpan.FromMinutes(15);

    /// <summary>The program's entry.</summary>
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is not ("pack" or "inspect" or "trial")) { return Usage("Say pack, inspect or trial."); }
        string command = args[0];
        string? version = null, publish = null, output = null, work = null;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--version" when i + 1 < args.Length: version = args[++i]; break;
                case "--publish" when i + 1 < args.Length: publish = args[++i]; break;
                case "--out" when i + 1 < args.Length: output = args[++i]; break;
                case "--work" when i + 1 < args.Length: work = args[++i]; break;
                default: return Usage($"Not understood: {args[i]}");
            }
        }
        string? root = FindRoot();
        if (root is null) { return Usage("No solution (*.sln) was found above the current folder: run this from inside the repository."); }
        try { version ??= PackPlan.VersionFromProps(File.ReadAllText(Path.Join(root, "Directory.Build.props"))); }
        catch (System.Xml.XmlException e) { return Usage($"Directory.Build.props is not valid XML ({e.Message}): fix it or give --version."); }
        if (version is null) { return Usage("The version is not in Directory.Build.props: give --version."); }
        string dist = Path.Join(root, "dist", "PuddleJumper");
        PackRequest request = new(version, Path.GetFullPath(publish ?? Path.Join(dist, "publish")), Path.GetFullPath(output ?? Path.Join(dist, command == "trial" ? "trial" : "releases")),
            Path.GetFullPath(work ?? Path.Join(dist, "pack-work")), root);
        if (command == "trial")
        {
            return TrialPack.Run(request, new TrialPack.TrialTools(step => Run(DotnetExe(), step.Arguments, request.RepoRoot, echo: true).Exit,
                folder => ReleaseInspector.Inspect(folder, request.Version, PackPlan.ReadBackDir(request), ReadBack, path => new WindowsInstallerTables(path), request.PublishDir, TakeOutFiles)));
        }
        return command == "pack" ? Pack(request, new PackTools(Scan(request), step => Run(DotnetExe(), step.Arguments, request.RepoRoot, echo: true).Exit, () => Inspect(request, compare: true))) : Inspect(request, compare: false);   // a setup program already made: no publish to compare with
    }

    /// <summary>What a pack runs, so the tests can stand in for each.</summary>
    /// <param name="Scan">Runs Microsoft Defender's check on a path, with the place for its record, and gives the script's exit code.</param>
    /// <param name="Build">Runs one build step and gives its exit code.</param>
    /// <param name="Inspect">Reads the setup program in the output folder back: 0 when it is as designed.</param>
    public sealed record PackTools(Func<string, string, int> Scan, Func<PackStep, int> Build, Func<int> Inspect);

    /// <summary>One pack: 0 only when Microsoft Defender found nothing, every build ended well and the setup program is as designed.</summary>
    public static int Pack(PackRequest request, PackTools tools)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(tools);
        string put = Path.Join(request.OutputDir, PackFacts.SetupName(request.Version));
        bool ours = false, packed = false;   // whether this pack put the setup program out, and whether it may stay
        try
        {
            packed = Pack(request, tools, put, () => ours = true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { _ = Refused([e.Message]); }
        finally
        {
            if (!packed && ours) { TakeOut(put); }   // a setup program that did not pass is not left under its release name
        }
        if (!packed) { return 2; }
        Console.WriteLine($"Put {PackFacts.SetupName(request.Version)} in {request.OutputDir}: the one file to publish. Sign it after this, never before.");
        return 0;
    }

    private static void TakeOut(string put)
    {
        if (!File.Exists(put)) { return; }
        try
        {
            File.Delete(put);
            Console.Error.WriteLine($"Not packed: {Path.GetFileName(put)} was taken out of {Path.GetDirectoryName(put)} again.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Not packed: {put} is still there and could not be deleted. Do not publish it. {e.Message}");
        }
    }

    private static bool Pack(PackRequest request, PackTools tools, string put, Action putting)
    {
        if (Refused(PackPlan.RequestProblems(request))) { return false; }
        if (!Directory.Exists(request.PublishDir)) { _ = Refused(PackPlan.PublishProblems(request)); return false; }
        if (Directory.Exists(request.WorkDir)) { Directory.Delete(request.WorkDir, recursive: true); }
        Directory.CreateDirectory(request.WorkDir);
        File.WriteAllText(Path.Join(request.WorkDir, PackPlan.WorkMarker), "PjPack's work folder: emptied at each pack.");
        Directory.CreateDirectory(PackPlan.ScanDir(request));
        // before the files are looked at one by one: a program Defender blocks cannot be read, and would be called one without our version information (#272)
        IReadOnlyDictionary<string, string?> scanned = DefenderScan.Fingerprints(request.PublishDir);
        if (Refused(Scanned(request, tools, "the publish folder", request.PublishDir, "publish"))) { return false; }
        if (Refused(PackPlan.PublishProblems(request))) { return false; }
        foreach (PackStep step in PackPlan.Steps(request))
        {
            Console.WriteLine($"Building {step.What}.");
            int exit = tools.Build(step);
            if (exit != 0)
            {
                Console.Error.WriteLine($"Not packed: building {step.What} ended with code {exit}.");
                return false;
            }
        }
        string built = Path.Join(PackPlan.BundleDir(request), PackFacts.SetupName(request.Version));
        if (!File.Exists(built))
        {
            Console.Error.WriteLine($"Not packed: the build made no {PackFacts.SetupName(request.Version)}.");
            return false;
        }
        // the builds took minutes and read the publish folder: what was looked at before them is looked at again, before anything is put out
        IReadOnlyList<string> since = PackPlan.PublishProblems(request);
        if (since.Count > 0)
        {
            foreach (string p in since) { Console.Error.WriteLine("Not packed (the publish folder changed while building): " + p); }
            return false;
        }
        if (Refused(DefenderScan.Changed(scanned, DefenderScan.Fingerprints(request.PublishDir)))) { return false; }
        string? setup = DefenderScan.Fingerprint(built);
        if (Refused(Scanned(request, tools, "the setup program", built, "setup"))) { return false; }
        Directory.CreateDirectory(request.OutputDir);
        if (File.Exists(put))
        {
            return !Refused([$"{PackFacts.SetupName(request.Version)} came into the output folder while this one was built. It is not this pack's, and was left there: do not publish it."]);
        }
        putting();   // from here on, a file of this name there is this pack's
        File.Copy(built, put);
        if (setup is null || DefenderScan.Fingerprint(put) != setup)
        {
            return !Refused([$"{PackFacts.SetupName(request.Version)} is not known to be the file Microsoft Defender scanned: it changed, or could not be read."]);
        }
        if (tools.Inspect() != 0) { return false; }
        // what the setup program really carries, as it was just taken out of it: the setup window, the MSI with WiX's own parts in it, and the MSI's files.
        // Defender looking at the setup program alone may not look inside all three
        return !Refused(Scanned(request, tools, "what is in the setup program", PackPlan.ReadBackDir(request), "read-back"));
    }

    private static bool Refused(IReadOnlyList<string> problems)
    {
        foreach (string p in problems) { Console.Error.WriteLine("Not packed: " + p); }
        return problems.Count > 0;
    }

    private static IReadOnlyList<string> Scanned(PackRequest request, PackTools tools, string what, string path, string name)
    {
        Console.WriteLine($"Microsoft Defender is scanning {what}.");
        return DefenderScan.Problems(what, path, Path.Join(PackPlan.ScanDir(request), name + ".txt"), tools.Scan);
    }

    private static Func<string, string, int> Scan(PackRequest request) => (path, record) =>
        Run(Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"), DefenderScan.Arguments(request.RepoRoot, path, record), request.RepoRoot, echo: true).Exit;

    private static int Inspect(PackRequest request, bool compare)
    {
        // the read-back folder inside the work folder is emptied: only in a work folder this program made, and never with the release in it
        string? work;
        try { work = PackPlan.InspectProblem(request); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { work = e.Message; }
        if (work is not null)
        {
            Console.Error.WriteLine("Not looked at: " + work);
            return 2;
        }
        Directory.CreateDirectory(request.WorkDir);
        File.WriteAllText(Path.Join(request.WorkDir, PackPlan.WorkMarker), "PjPack's work folder: emptied at each pack.");
        Inspection result;
        try
        {
            result = ReleaseInspector.Inspect(request.OutputDir, request.Version, PackPlan.ReadBackDir(request), ReadBack, path => new WindowsInstallerTables(path),
                compare ? request.PublishDir : null, compare ? TakeOutFiles : null);
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or System.Xml.XmlException or BadImageFormatException or System.Reflection.TargetInvocationException or System.Runtime.InteropServices.COMException)
        {
            // a table or a file that could not be read is not one with nothing in it: the release is not passed
            Console.Error.WriteLine("Problem: the release could not be looked at: " + (e is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner.Message : e.Message));
            return 2;
        }
        foreach (string line in result.Report) { Console.WriteLine(line); }
        foreach (string problem in result.Problems) { Console.Error.WriteLine("Problem: " + problem); }
        Console.WriteLine(result.Problems.Count == 0 ? "The release is as the design needs." : $"{result.Problems.Count} problem(s) found.");
        return result.Problems.Count == 0 ? 0 : 2;
    }

    /// <summary>
    /// Takes an MSI's files out into a folder with Windows Installer's administrative extraction (<c>msiexec /a</c>): it installs nothing and needs no
    /// administrator rights. The problem, or null.
    /// </summary>
    public static string? TakeOutFiles(string msi, string into, TimeSpan limit)
    {
        ProcessStartInfo start = new(Path.Join(Environment.SystemDirectory, "msiexec.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            Arguments = $"/a \"{msi}\" /qn TARGETDIR=\"{into}\"",   // msiexec reads its own command line: PROPERTY="value", not a quoted whole
        };
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("msiexec did not start.");
        if (!process.WaitForExit(limit))
        {
            process.Kill(entireProcessTree: true);
            return $"msiexec /a did not end within {limit.TotalMinutes:0} minutes.";
        }
        return process.ExitCode == 0 ? null : $"msiexec /a ended with code {process.ExitCode}.";
    }

    /// <summary>Takes the setup program apart with WiX's own tool, the version the projects pin: the problem, or null.</summary>
    private static string? ReadBack(string setup, string into)
    {
        string? wix = WixTool.Find(Environment.GetEnvironmentVariable("NUGET_PACKAGES"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), File.Exists);
        if (wix is null) { return $"WiX {PackFacts.WixVersion}'s command line is not in the NuGet packages folder: build the installer projects first (they restore it)."; }
        (int exit, string output) = Run(wix, WixTool.ReadBackArguments(setup, into), into, echo: false);
        return exit == 0 ? null : $"wix burn extract ended with code {exit}: {output.Trim()}";
    }

    private static string? TakeOutFiles(string msi, string into) => TakeOutFiles(msi, into, StepLimit);

    /// <summary>Runs a program to its end: its exit code, or -1 when it was ended at the limit, and what it said.</summary>
    public static (int Exit, string Output) Run(string exe, IReadOnlyList<string> args, string folder, bool echo, TimeSpan? limit = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ProcessStartInfo start = new(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = folder };
        foreach (string a in args) { start.ArgumentList.Add(a); }
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        _ = start.Environment.Remove("PSModulePath");   // from PowerShell 7 it points Windows PowerShell at 7's modules; without it, it makes its own
        StringBuilder captured = new();
        object gate = new();
        void Take(string? line)
        {
            if (line is null) { return; }
            lock (gate)
            {
                _ = captured.AppendLine(line);
                if (echo) { Console.WriteLine(line); }
            }
        }
        using Process process = Process.Start(start) ?? throw new InvalidOperationException($"{Path.GetFileName(exe)} did not start.");
        process.OutputDataReceived += (_, e) => Take(e.Data);
        process.ErrorDataReceived += (_, e) => Take(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(limit ?? StepLimit))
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
        string user = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet", "dotnet.exe");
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
        Console.Error.WriteLine("PjPack pack|inspect|trial [--version 0.9.0] [--publish <publish folder>] [--out <release folder>] [--work <work folder>]");
        return 1;
    }
}

/// <summary>WiX's own command line, as the installer projects restored it: used only to read a built setup program back.</summary>
public static class WixTool
{
    /// <summary>
    /// wix.exe of the pinned version in the NuGet packages folder (<paramref name="nugetPackages"/> when set, else <c>.nuget\packages</c> in
    /// <paramref name="userProfile"/>, NuGet's own default), or null. The 64-bit one, for the .NET Framework WiX's command line runs on.
    /// </summary>
    public static string? Find(string? nugetPackages, string userProfile, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(userProfile);
        ArgumentNullException.ThrowIfNull(exists);
        string packages = string.IsNullOrEmpty(nugetPackages) ? Path.Join(userProfile, ".nuget", "packages") : nugetPackages;
        string wix = Path.Join(packages, "wixtoolset.sdk", PackFacts.WixVersion, "tools", "net472", "x64", "wix.exe");
        return exists(wix) ? wix : null;
    }

    /// <summary>
    /// <c>wix burn extract</c>: the setup window and Burn's manifest into <see cref="ReleaseInspector.ReadBackWindowFolder"/>, the MSI into
    /// <see cref="ReleaseInspector.ReadBackPackageFolder"/>. WiX v7 asks for its licence to be accepted on every run (accepted 9 Dec 2026).
    /// </summary>
    public static IReadOnlyList<string> ReadBackArguments(string setup, string into) =>
        ["burn", "extract", setup, "-o", into, "-oba", Path.Join(into, ReleaseInspector.ReadBackWindowFolder), "-acceptEula", "wix7"];
}
