// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>Publishes Puddle Jumper the way its release is made (docs\packaging-puddle-jumper.md).</summary>
internal static class PjPublish
{
    /// <summary>
    /// Publishes Puddle Jumper for an installer into <paramref name="output"/>, with every build file under <paramref name="artifacts"/>, so nothing
    /// is written beside the projects (a test run must not leave files where the next build or BuildOutputTests would look).
    /// </summary>
    public static DotnetResult Publish(string output, string artifacts, params string[] extra)
    {
        List<string> args =
        [
            "publish", Repo.File("src/PuddleJumper.App/PuddleJumper.App.csproj"), "-c", "Release", "-p:ReleasePublish=true",
            "-p:UseArtifactsOutput=true", "-p:ArtifactsPath=" + artifacts, "-o", output, "--nologo", "--disable-build-servers", "-p:UseSharedCompilation=false", "-v:minimal",
            .. extra,
        ];
        return Dotnet.Run(args);
    }
}


/// <summary>The proxy program and its licences a publish is given: the real ones when this checkout has built them, else stand-ins.</summary>
/// <param name="Args">The properties that point the publish at them (none for the real ones).</param>
/// <param name="ExeSha256">The SHA-256 the sums file names for the program.</param>
/// <param name="NoticesSha256">The SHA-256 the sums file names for the licence file.</param>
/// <param name="RealLauncher">True when the elevated launcher is the one src\Sgc.Launcher\build.ps1 made.</param>
/// <param name="Real">True when these are snowflake\sgc-snowflake.exe and its notices as snowflake\build.ps1 made them.</param>
internal sealed record ProxyInputs(string[] Args, string ExeSha256, string NoticesSha256, bool Real, bool RealLauncher, string[] LauncherArgs);

/// <summary>
/// Publishes Puddle Jumper into a folder of this test run's own and lets every test look at it. snowflake\build.ps1 is not run on GitHub's
/// build machine (the Go build has its own workflow), so the program may be missing; then stand-in files are named by a sums file of the
/// test's own, which checks everything the publish does with them and nothing about the real program (that is checked wherever it exists,
/// and <see cref="PublishLayoutTests.TheSumsFilePinsTheProgramSetupWillInstall"/> always).
/// </summary>
public sealed class PublishFixture : IDisposable
{
    private readonly Lazy<string> _shipped;

    public PublishFixture()
    {
        Root = Path.Combine(Repo.Root, ".publish-test");
        // a folder left by a run that was killed
        if (Directory.Exists(Root))
        {
            foreach (string old in Directory.EnumerateDirectories(Root).Where(d => Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddHours(-6)))
            {
                try { Directory.Delete(old, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        Scratch = Path.Combine(Root, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Scratch);
        Inputs = MakeInputs(Scratch);
        _shipped = new Lazy<string>(() => Publish("shipped"), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    private string Root { get; }

    /// <summary>This run's own folder under .publish-test (ignored by git).</summary>
    public string Scratch { get; }

    /// <summary>What the publishes are given for the proxy program.</summary>
    internal ProxyInputs Inputs { get; }

    /// <summary>The publish folder made exactly as the release is.</summary>
    public string Shipped => _shipped.Value;

    /// <summary>One shared set of build files, so every publish after the first only compiles what it must.</summary>
    internal string Artifacts => Path.Combine(Scratch, "artifacts");

    /// <summary>Publishes into a new folder and requires that it worked.</summary>
    public string Publish(string name, params string[] extra)
    {
        string output = Path.Combine(Scratch, name);
        DotnetResult result = PjPublish.Publish(output, Artifacts, [.. Inputs.Args, .. extra]);
        Assert.True(result.ExitCode == 0, "dotnet publish failed:\n" + result.Output);
        return output;
    }

    /// <summary>A publish that is expected to fail: its result, and the folder it was asked to fill.</summary>
    internal (DotnetResult Result, string Output) PublishExpectingFailure(string name, params string[] args)
    {
        string output = Path.Combine(Scratch, name);
        return (PjPublish.Publish(output, Artifacts, [.. Inputs.LauncherArgs, .. args]), output);   // a later property wins, so a test may still give its own launcher
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try { Directory.Delete(Scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        try { if (!Directory.EnumerateFileSystemEntries(Root).Any()) { Directory.Delete(Root); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    internal static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>The elevated launcher a publish is given: the real one when this checkout has built it, else a Windows program named by a sums file of the test's own.</summary>
    private static string[] MakeLauncher(string scratch)
    {
        if (File.Exists(Repo.LibraryFile("src/Sgc.Launcher/sgc-launcher.exe"))) { return []; }
        string folder = Path.Combine(scratch, "stand-in-launcher");
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, "sgc-launcher.exe"), sums = Path.Combine(folder, "SHA256SUMS");
        File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), exe);
        File.WriteAllText(sums, Sha256(exe) + "  sgc-launcher.exe\n");
        return ["-p:SgcLauncherForTests=true", $"-p:SgcLauncherExe={exe}", $"-p:SgcLauncherSums={sums}"];
    }

    private static ProxyInputs MakeInputs(string scratch)
    {
        string[] launcher = MakeLauncher(scratch);
        bool real = launcher.Length == 0;
        string exe = Repo.File("snowflake/sgc-snowflake.exe"), notices = Repo.File("snowflake/THIRD-PARTY-NOTICES.txt"), sums = Repo.File("snowflake/SHA256SUMS");
        if (File.Exists(exe) && File.Exists(notices) && File.Exists(sums))
        {
            return new ProxyInputs(launcher, Named(File.ReadAllLines(sums), "sgc-snowflake.exe"), Named(File.ReadAllLines(sums), "THIRD-PARTY-NOTICES.txt"), Real: true, real, launcher);
        }
        string folder = Path.Combine(scratch, "stand-in");
        Directory.CreateDirectory(folder);
        string fakeExe = Path.Combine(folder, "sgc-snowflake.exe"), fakeNotices = Path.Combine(folder, "THIRD-PARTY-NOTICES.txt"), fakeSums = Path.Combine(folder, "SHA256SUMS");
        File.WriteAllText(fakeExe, "not a program: a stand-in the publish test names in its own sums file");
        File.WriteAllText(fakeNotices, "not the notices: a stand-in");
        string exeSha = Sha256(fakeExe), noticesSha = Sha256(fakeNotices);
        File.WriteAllText(fakeSums, $"{exeSha}  sgc-snowflake.exe\n{noticesSha}  THIRD-PARTY-NOTICES.txt\n");
        return new ProxyInputs([.. launcher, $"-p:PjSnowflakeExe={fakeExe}", $"-p:PjSnowflakeNotices={fakeNotices}", $"-p:PjSnowflakeSums={fakeSums}"], exeSha, noticesSha, Real: false, real, launcher);
    }

    /// <summary>The hash a sums file ("hash  name" per line) gives a file, or an empty text.</summary>
    internal static string Named(IEnumerable<string> lines, string name) =>
        lines.Select(l => Regex.Match(l, @"^([0-9a-fA-F]{64})\s+\*?(.+?)\s*$")).Where(m => m.Success && m.Groups[2].Value == name).Select(m => m.Groups[1].Value.ToLowerInvariant()).SingleOrDefault() ?? string.Empty;
}

/// <summary>
/// Puddle Jumper's install layout, as <c>dotnet publish -c Release -p:ReleasePublish=true</c> makes it (docs\packaging-puddle-jumper.md,
/// sgc-labs/sgc-shared#6): the app and its elevated helper sharing one copy of .NET in the install folder, the one proxy
/// program the code pins, and every licence. These
/// tests run the real publish on the real projects, so a change to a project that breaks the layout fails here and not in the installer.
/// </summary>
[Trait("Tier", "Slow")]   // real publishes, about 50 seconds: the full run and the push run it; tests\check.ps1 -Quick leaves it out (lib\sgc-shared\docs\review-checklist.md)
public sealed partial class PublishLayoutTests(PublishFixture fixture) : IClassFixture<PublishFixture>
{
    private const string App = "PuddleJumper.App.exe", Helper = "PuddleJumper.Elevated.exe", HelperProgram = "PuddleJumper.Elevated.Helper.exe";   // Helper is the launcher in front of HelperProgram

    // ---- what is in the folder ----

    [Fact]
    public void InstallFolderHasProgramsProxyAndLicences()
    {
        string layout = fixture.Shipped;
        foreach (string file in new[] { App, Helper, HelperProgram, "LICENSE", "LICENSE-EXCEPTION.md", "THIRD-PARTY-NOTICES.md", "THIRD-PARTY-NOTICES-dotnet.txt", @"snowflake\sgc-snowflake.exe", @"snowflake\THIRD-PARTY-NOTICES.txt", @"snowflake\LICENSE-snowflake.txt" })
        {
            Assert.True(File.Exists(Path.Combine(layout, file)), $"{file} is not in the publish folder; it holds: {string.Join(", ", Listing(layout))}");
        }
    }

    [Fact]
    public void TheLicencesShippedAreTheRepositorysOwnFiles()
    {
        string layout = fixture.Shipped;
        Assert.Equal(File.ReadAllBytes(Repo.File("LICENSE")), File.ReadAllBytes(Path.Combine(layout, "LICENSE")));
        Assert.Equal(File.ReadAllBytes(Repo.File("LICENSE-EXCEPTION.md")), File.ReadAllBytes(Path.Combine(layout, "LICENSE-EXCEPTION.md")));
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", File.ReadAllText(Path.Combine(layout, "LICENSE")), StringComparison.Ordinal);
        Assert.Equal(File.ReadAllBytes(Repo.File("THIRD-PARTY-NOTICES.md")), File.ReadAllBytes(Path.Combine(layout, "THIRD-PARTY-NOTICES.md")));
        Assert.Equal(File.ReadAllBytes(Repo.File("snowflake/LICENSE-snowflake.txt")), File.ReadAllBytes(Path.Combine(layout, "snowflake", "LICENSE-snowflake.txt")));
        // the runtime's own notices (THIRD-PARTY-NOTICES.md promises them with each .exe)
        Assert.Contains(".NET Runtime uses third-party libraries", File.ReadAllText(Path.Combine(layout, "THIRD-PARTY-NOTICES-dotnet.txt")), StringComparison.Ordinal);
        // the proxy's own notices are the file the sums file names (a stand-in only where the real one has not been built here)
        Assert.Equal(fixture.Inputs.NoticesSha256, PublishFixture.Sha256(Path.Combine(layout, "snowflake", "THIRD-PARTY-NOTICES.txt")));
    }

    [Fact]
    public void TheProxyProgramShippedIsTheOneTheSumsFileNames()
    {
        string shipped = PublishFixture.Sha256(Path.Combine(fixture.Shipped, "snowflake", "sgc-snowflake.exe"));
        Assert.Equal(fixture.Inputs.ExeSha256, shipped);
        // where this checkout has built the real program, it is also the one setup will install
        if (fixture.Inputs.Real) { Assert.Equal(SnowflakeOperations.PinnedExeSha256, shipped); }
    }

    [Fact]
    public void EveryProgramAndLibraryOfOursHasTheReleasesFileVersion()
    {
        Assert.Empty(PjPack.PackPlan.FileVersionProblems(fixture.Shipped, CurrentVersion.Number));
        string[] ours = ["PuddleJumper.App.dll", "PuddleJumper.Core.dll", "Sgc.Core.dll", "Sgc.Shell.dll"];
        IReadOnlyList<string> asAnother = PjPack.PackPlan.FileVersionProblems(fixture.Shipped, "99.0.0");
        Assert.All(ours, file => Assert.Contains(asAnother, problem => problem.StartsWith(file + " ", StringComparison.Ordinal)));
    }

    [Fact]
    public void EachFileIsInADepsListOrIsAProgramOrLicenceOfOurs()
    {
        // one shared copy of .NET: the runtime, WPF and the libraries are loose files beside the programs. Nothing else may be: a file
        // no dependency list names is never loaded by .NET, so it would only be code or data no one asked for in a folder an administrator's program runs from.
        // The packer refuses a folder that is not so (PackPlan.RuntimeLayoutProblems): a real publish passes that one check
        string layout = fixture.Shipped;
        IReadOnlyList<string> problems = PjPack.PackPlan.RuntimeLayoutProblems(layout);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        // and the check had something to look at: the dependency lists name the runtime, WPF and our own code
        HashSet<string> named = PjPack.PackPlan.NamedBy(Path.Combine(layout, "PuddleJumper.App.deps.json"));
        Assert.True(named.Count > 100, $"the app's dependency list names only {named.Count} files");
        Assert.Contains("coreclr.dll", named);
        Assert.Contains("PresentationFramework.dll", named);
        Assert.Contains("PuddleJumper.App.dll", named);
        Assert.Contains("PuddleJumper.Elevated.dll", PjPack.PackPlan.NamedBy(Path.Combine(layout, "PuddleJumper.Elevated.deps.json")));
        // what the publish recipe leaves out
        Assert.Equal("snowflake", Path.GetFileName(Assert.Single(Directory.EnumerateDirectories(layout))));
        Assert.Empty(Directory.EnumerateFiles(layout, "*.pdb", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(layout, "*.config", SearchOption.AllDirectories));
        Assert.False(File.Exists(Path.Combine(layout, "createdump.exe")));   // a program the runtime starts only to write a crash dump (Release.Publish.props)
        Assert.Equal(4, Directory.EnumerateFiles(layout, "*.json").Count());   // each program's dependency list and runtime settings, nothing else
    }

    /// <summary>
    /// Some of .NET's files are under Microsoft's own terms and not under MIT. One that comes with a new .NET, or with a package, fails here until it is looked up
    /// and put in <see cref="DotNetFiles"/>, and DotNetNoticesTests then wants it in THIRD-PARTY-NOTICES.md. Only files with native code are looked at: every file
    /// Microsoft names is one, so a file of .NET code alone under other terms would not be seen here.
    /// </summary>
    [Fact]
    public void EachNativeFileOfDotNetHasItsLicenceLookedUp()
    {
        string layout = fixture.Shipped;
        string[] ours = [App, Helper, HelperProgram, @"snowflake\sgc-snowflake.exe"];
        string[] native = [.. Listing(layout).Where(f => !ours.Contains(f, StringComparer.OrdinalIgnoreCase) && HasNativeCode(Path.Combine(layout, f)))];
        Assert.True(native.Length > 10, $"only {native.Length} files with native code were found");
        string[] unknown = [.. native.Where(f => !DotNetFiles.IsKnown(f))];
        Assert.True(unknown.Length == 0, "look up the licence of these (.NET's own files in https://github.com/dotnet/core/blob/main/license-information-windows.md, a package's in the package), then add them to DotNetFiles: " + string.Join(", ", unknown));
        Assert.Empty(DotNetFiles.NotMit.Keys.Except(native, StringComparer.OrdinalIgnoreCase));   // and the notices name no file that is not shipped
    }

    [Fact]
    public void TheTwoFilesTheHelperTakesFromWpfAreSafeForIt()
    {
        // WPF's runtime pack has its own WindowsBase.dll and System.CodeDom.dll, and the app's copies are the ones in the folder (PuddleJumper.Publish.targets)
        string layout = fixture.Shipped;
        using JsonDocument helperDeps = JsonDocument.Parse(File.ReadAllText(Path.Combine(layout, "PuddleJumper.Elevated.deps.json")));
        // System.CodeDom.dll: what System.Management needs, the same library at the same version the helper was published with, from the same .NET release
        JsonElement wanted = helperDeps.RootElement.GetProperty("targets").EnumerateObject().Single(t => t.Name.EndsWith("/win-x64", StringComparison.Ordinal)).Value.EnumerateObject()
            .Where(l => l.Value.TryGetProperty("runtime", out JsonElement r) && r.EnumerateObject().Any(f => Path.GetFileName(f.Name) == "System.CodeDom.dll"))
            .Select(l => l.Value.GetProperty("runtime").EnumerateObject().First(f => Path.GetFileName(f.Name) == "System.CodeDom.dll").Value)
            .Single();
        string codeDom = Path.Combine(layout, "System.CodeDom.dll");
        Assert.Equal(wanted.GetProperty("assemblyVersion").GetString(), System.Reflection.AssemblyName.GetAssemblyName(codeDom).Version!.ToString());
        string? wantedFile = wanted.GetProperty("fileVersion").GetString(), shippedFile = FileVersionInfo.GetVersionInfo(codeDom).FileVersion;
        Assert.True(wantedFile == shippedFile, $"System.CodeDom.dll in the folder is {shippedFile} (WPF's runtime pack, from the .NET SDK global.json names) but the helper"
            + $" was published with {wantedFile} (the System.Management package): the package and the SDK must come from the same .NET release");
        // WindowsBase.dll: nothing the helper can load refers to it (every managed file its dependency list names, as they are in the folder)
        string[] refersToWindowsBase = [.. PjPack.PackPlan.NamedBy(Path.Combine(layout, "PuddleJumper.Elevated.deps.json"))
            .Select(n => Path.Combine(layout, n))
            .Where(f => File.Exists(f) && IsManaged(f) && !Path.GetFileName(f).Equals("WindowsBase.dll", StringComparison.OrdinalIgnoreCase))
            .Where(f => References(f).Contains("WindowsBase"))
            .Select(Path.GetFileName)!];
        Assert.True(refersToWindowsBase.Length == 0, "the helper could load WindowsBase.dll through: " + string.Join(", ", refersToWindowsBase));
    }

    /// <summary>
    /// What the helper can reach binds from the folder as its runtime binds it: every library, from the helper's own code down, is in the folder at the
    /// version asked for or later, and loads there. Then System.Management, the helper's way into Windows' management data and the one library that reaches into
    /// System.CodeDom, runs from the folder: its CodeDom types resolve, and a query of Windows gives one answer.
    /// </summary>
    [Fact]
    public void AllHelperLibrariesLoadFromTheFolderAndManagementRuns()
    {
        string layout = fixture.Shipped;
        FolderOnly context = new(layout);
        Queue<System.Reflection.AssemblyName> next = new([new System.Reflection.AssemblyName("PuddleJumper.Elevated")]);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        List<string> problems = [];
        while (next.TryDequeue(out System.Reflection.AssemblyName? wanted))
        {
            string name = wanted.Name!;
            if (!seen.Add(name) || name == "System.Private.CoreLib") { continue; }   // the runtime's own core, never a file a program brings
            if (!File.Exists(Path.Combine(layout, name + ".dll"))) { problems.Add(name + " is not in the folder"); continue; }
            System.Reflection.Assembly loaded = context.LoadFromAssemblyName(wanted);
            if (wanted.Version is { } asked && loaded.GetName().Version < asked) { problems.Add($"{name} is {loaded.GetName().Version}, {asked} was asked for"); }
            foreach (System.Reflection.AssemblyName reference in loaded.GetReferencedAssemblies()) { next.Enqueue(reference); }
        }
        Assert.True(problems.Count == 0, "the helper cannot bind: " + string.Join("; ", problems));
        Assert.Contains("System.Management", seen);
        Assert.Contains("System.CodeDom", seen);

        System.Reflection.Assembly management = context.LoadFromAssemblyName(new System.Reflection.AssemblyName("System.Management"));
        Assert.Equal(layout, Path.GetDirectoryName(management.Location), StringComparer.OrdinalIgnoreCase);
        _ = management.GetTypes();   // every type's base and interfaces resolve
        Type managementClass = management.GetType("System.Management.ManagementClass", throwOnError: true)!;
        Type code = managementClass.GetMethods().First(m => m.Name == "GetStronglyTypedClassCode" && m.ReturnType.Name == "CodeTypeDeclaration").ReturnType;
        Assert.Equal(Path.Combine(layout, "System.CodeDom.dll"), code.Assembly.Location, StringComparer.OrdinalIgnoreCase);
        Type searcher = management.GetType("System.Management.ManagementObjectSearcher", throwOnError: true)!;
        using IDisposable query = (IDisposable)Activator.CreateInstance(searcher, "SELECT Caption FROM Win32_OperatingSystem")!;
        object answers = searcher.GetMethod("Get", Type.EmptyTypes)!.Invoke(query, null)!;
        Assert.Equal(1, (int)answers.GetType().GetProperty("Count")!.GetValue(answers)!);
    }

    // loads only from the published folder; the runtime's own core is the one exception, as it is for any program
    private sealed class FolderOnly(string folder) : System.Runtime.Loader.AssemblyLoadContext("the helper's folder")
    {
        protected override System.Reflection.Assembly? Load(System.Reflection.AssemblyName assemblyName)
        {
            string file = Path.Combine(folder, assemblyName.Name + ".dll");
            return assemblyName.Name != "System.Private.CoreLib" && File.Exists(file) ? LoadFromAssemblyPath(file) : null;
        }
    }

    private static HashSet<string> References(string file)
    {
        using FileStream stream = File.OpenRead(file);
        using PEReader pe = new(stream);
        System.Reflection.Metadata.MetadataReader md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        return [.. md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name))];
    }

    [Fact]
    public void NoFileInTheLayoutIsALink()
    {
        // an installer's folder is checked link by link before the helper runs; a link inside it would only be refused later, at the person's first use
        foreach (string entry in Directory.EnumerateFileSystemEntries(fixture.Shipped, "*", SearchOption.AllDirectories))
        {
            Assert.False(File.GetAttributes(entry).HasFlag(FileAttributes.ReparsePoint), entry + " is a link");
        }
    }

    // ---- where the app and the helper look ----

    [Fact]
    public void AppFindsTheHelperAndTheProxyBesideIt()
    {
        string layout = fixture.Shipped;
        string[] names = [.. Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs").SelectMany(f => HelperName().Matches(File.ReadAllText(f)).Select(m => m.Value))];
        Assert.NotEmpty(names);
        Assert.All(names, n => Assert.Equal(Helper, n));
        // the app builds the helper's path from its own folder (AppContext.BaseDirectory, the program's folder)
        Assert.All(Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs").Where(f => File.ReadAllText(f).Contains(Helper, StringComparison.Ordinal)),
            f => Assert.Contains("AppContext.BaseDirectory", File.ReadAllText(f), StringComparison.Ordinal));
        // and the helper, run from there, looks for the proxy program and the lists beside itself
        string helperFolder = Path.GetDirectoryName(Path.Combine(layout, Helper))!;
        Assert.True(File.Exists(SnowflakeOperations.InstalledExePath(helperFolder)), SnowflakeOperations.InstalledExePath(helperFolder));
    }

    [Fact]
    public void HelperWillNotRunFromAUserFolder()
    {
        // what stops a dev build, a downloaded zip and a per-user install from ever running the helper as administrator: this folder, a user's,
        // is not one only administrators can change
        Assert.NotNull(AdminOnly.CheckChain(Path.Combine(fixture.Shipped, Helper)));
    }

    // ---- the helper carries its own .NET ----

    [Fact]
    public async Task HelperRunsWithNoDotNetOnPathAndAFakeRootAndHook()
    {
        string extract = Path.Combine(fixture.Scratch, "extract");
        Directory.CreateDirectory(extract);
        string system = Environment.SystemDirectory;
        string nowhere = Path.Combine(fixture.Scratch, "no-dotnet-here");
        ProcessStartInfo start = new(Path.Combine(fixture.Shipped, HelperProgram)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = fixture.Shipped };
        start.Environment.Clear();
        start.Environment["SystemRoot"] = Path.GetDirectoryName(system)!;
        start.Environment["PATH"] = system;   // no dotnet.exe anywhere on it
        start.Environment["DOTNET_ROOT"] = nowhere;
        start.Environment["DOTNET_ROOT_X64"] = nowhere;
        start.Environment["DOTNET_ROOT(x86)"] = nowhere;
        start.Environment["DOTNET_MULTILEVEL_LOOKUP"] = "0";
        start.Environment["DOTNET_STARTUP_HOOKS"] = Path.Combine(nowhere, "hook.dll");
        start.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = extract;
        foreach (string a in new[] { "--pipe", Guid.NewGuid().ToString("N"), "--op", "snowflake-setup" }) { start.ArgumentList.Add(a); }
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("the helper did not end by itself: it could not find .NET, or it is waiting on a window");
        }
        process.WaitForExit();
        // 2 is ElevatedHost.Refused: the helper's own code ran (a helper without .NET of its own cannot exit with it) and refused, as it must outside an install
        Assert.Equal(2, process.ExitCode);
        Assert.Equal(string.Empty, await output + await errors);
        // and nothing was unpacked into a folder the person's environment can name
        Assert.Empty(Directory.EnumerateFileSystemEntries(extract));
    }

    [Theory]
    [InlineData("PuddleJumper.App.runtimeconfig.json")]
    [InlineData("PuddleJumper.Elevated.runtimeconfig.json")]
    public void BothProgramsUseOnlyTheirOwnDotNet(string settings)
    {
        string layout = fixture.Shipped;
        // self-contained: the runtime settings name the .NET that is included, and no framework to look for elsewhere (DOTNET_ROOT, the PATH, Program Files\dotnet);
        // and neither program reads DOTNET_STARTUP_HOOKS: the switch now lives in this file, which only administrators can change.
        // The packer refuses runtime settings that are not so (PackPlan.RuntimeSettingsProblems): the real publish's pass that one check
        IReadOnlyList<string> problems = PjPack.PackPlan.RuntimeSettingsProblems(Path.Combine(layout, settings));
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.Contains(settings, PjPack.PackFacts.LayoutFiles);
        foreach (string runtime in PjPack.PackFacts.RuntimeFiles)
        {
            Assert.True(File.Exists(Path.Combine(layout, runtime)), runtime + " is not beside the programs");
        }
    }

    [Fact]
    public void BothProgramsKeepTheirSettingsAfterPublishing()
    {
        // the helper keeps its console-less program and its manifest; the app its icon and its single copy (checked by the smoke run)
        foreach (string program in fixture.Inputs.RealLauncher ? new[] { Helper, HelperProgram } : [HelperProgram])
        {
            using FileStream file = File.OpenRead(Path.Combine(fixture.Shipped, program));
            using PEReader pe = new(file);
            Assert.Equal(Subsystem.WindowsGui, pe.PEHeaders.PEHeader!.Subsystem);
        }
        Assert.All(new[] { Helper, HelperProgram }, f =>
            Assert.Contains("requestedExecutionLevel level=\"asInvoker\" uiAccess=\"false\"", Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(fixture.Shipped, f))), StringComparison.Ordinal));
        using FileStream appFile = File.OpenRead(Path.Combine(fixture.Shipped, App));
        using PEReader app = new(appFile);
        Assert.Equal(Subsystem.WindowsGui, app.PEHeaders.PEHeader!.Subsystem);
    }

    // ---- the project settings that make it so, read without building ----

    [Theory]
    [InlineData("src/PuddleJumper.App/PuddleJumper.App.csproj")]
    [InlineData("src/PuddleJumper.Elevated/PuddleJumper.Elevated.csproj")]
    public void ReleasePublishIsSelfContainedAndUntrimmed(string project)
    {
        Dictionary<string, string> p = Dotnet.Evaluate(project, releasePublish: true,
            "RuntimeIdentifier", "SelfContained", "PublishSingleFile", "SgcSharedRuntimeLayout", "IncludeNativeLibrariesForSelfExtract", "PublishTrimmed", "PublishReadyToRun", "DebugType", "StartupHookSupport", "AppHostDotNetSearch",
            "IncludeSourceRevisionInInformationalVersion");
        Assert.Equal("win-x64", p["RuntimeIdentifier"]);
        Assert.Equal("true", p["SelfContained"]);
        Assert.Equal("true", p["SgcSharedRuntimeLayout"]);   // the app and the helper share one copy of .NET
        Assert.Equal("false", p["PublishSingleFile"]);
        Assert.Equal("false", p["IncludeNativeLibrariesForSelfExtract"]);   // nothing is ever unpacked into a folder the environment can name
        Assert.Equal("false", p["PublishTrimmed"]);
        Assert.Equal("false", p["PublishReadyToRun"]);
        Assert.Equal("none", p["DebugType"], ignoreCase: true);
        Assert.Equal("AppLocal", p["AppHostDotNetSearch"]);
        Assert.Equal("false", p["StartupHookSupport"]);   // neither program reads DOTNET_STARTUP_HOOKS
        Assert.Equal("false", p["IncludeSourceRevisionInInformationalVersion"]);   // no commit id in the version block (#271)
    }

    [Theory]
    [InlineData("src/PuddleJumper.App/PuddleJumper.App.csproj")]
    [InlineData("src/PuddleJumper.Elevated/PuddleJumper.Elevated.csproj")]
    public void WithoutReleasePublishABuildIsAsItWas(string project)
    {
        Dictionary<string, string> p = Dotnet.Evaluate(project, releasePublish: false, "RuntimeIdentifier", "SelfContained", "PublishSingleFile", "DebugType");
        Assert.Equal(string.Empty, p["RuntimeIdentifier"]);
        Assert.NotEqual("true", p["SelfContained"]);
        Assert.NotEqual("true", p["PublishSingleFile"]);
        Assert.NotEqual("none", p["DebugType"].ToLowerInvariant());
    }

    // ---- what Windows shows for the helper: its file properties ----

    [Theory]
    [InlineData("src/PuddleJumper.Elevated/PuddleJumper.Elevated.csproj", "src/PuddleJumper.App/PuddleJumper.App.csproj", "Puddle Jumper")]
    public void HelpersFilePropertiesNameTheAppTheyBelongTo(string helper, string app, string product)
    {
        Dictionary<string, string> h = Dotnet.Evaluate(helper, releasePublish: false, "Product", "AssemblyTitle", "Description", "Company", "Version", "Copyright");
        Dictionary<string, string> a = Dotnet.Evaluate(app, releasePublish: false, "Product", "Company", "Version", "Copyright");
        Assert.Equal(product, h["Product"]);
        Assert.Equal(a["Product"], h["Product"]);                      // identical within a build
        Assert.Equal(product + " setup helper", h["AssemblyTitle"]);   // the approval prompt's program name
        Assert.Contains(product, h["Description"], StringComparison.Ordinal);
        Assert.Equal("SGC Labs", h["Company"]);
        Assert.Equal(a["Company"], h["Company"]);
        Assert.Equal(a["Version"], h["Version"]);
        Assert.Equal(a["Copyright"], h["Copyright"]);
    }

    [Theory]
    [InlineData(Helper)]          // what the app starts, and what Windows' approval prompt names
    [InlineData(HelperProgram)]
    public void ThePublishedHelperSaysWhoItIsInItsFileProperties(string program)
    {
        FileVersionInfo helper = FileVersionInfo.GetVersionInfo(Path.Combine(fixture.Shipped, program));
        FileVersionInfo app = FileVersionInfo.GetVersionInfo(Path.Combine(fixture.Shipped, App));
        Assert.Equal("Puddle Jumper setup helper", helper.FileDescription);   // what Windows' approval prompt and Task Manager show
        Assert.Equal("Puddle Jumper", helper.ProductName);
        Assert.Equal("SGC Labs", helper.CompanyName);
        Assert.False(string.IsNullOrWhiteSpace(helper.LegalCopyright));
        Assert.Equal(app.ProductName, helper.ProductName);
        Assert.Equal(app.CompanyName, helper.CompanyName);
        Assert.Equal(app.FileVersion, helper.FileVersion);
        Assert.Equal(app.ProductVersion, helper.ProductVersion);
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", helper.FileVersion ?? string.Empty);
        Assert.DoesNotContain("+", helper.ProductVersion ?? "+", StringComparison.Ordinal);   // no commit id: the same sources make the same launcher at any commit (#271)
    }

    // ---- nothing in it names the folder it was built in ----

    [Fact]
    public void PublishNamesNoUserOrBuildFolder()
    {
        string layout = fixture.Shipped;
        // every file is loose and uncompressed, so the code can be searched: prove the search sees it before trusting that it found nothing
        Assert.Contains("SnowflakeOperations", Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(layout, "PuddleJumper.Core.dll"))), StringComparison.Ordinal);
        Assert.Contains("PuddleJumper.App", Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(layout, "PuddleJumper.App.dll"))), StringComparison.Ordinal);
        Regex[] built = [BuildOutputCheck.ProfilePattern(Repo.Root)!, BuildOutputCheck.ProfilePattern(fixture.Scratch)!];
        List<string> found = [];
        foreach (string file in Directory.EnumerateFiles(layout, "*", SearchOption.AllDirectories))
        {
            found.AddRange(BuildOutputCheck.CheckFile(file));
            byte[] bytes = File.ReadAllBytes(file);
            foreach (string text in new[] { Encoding.Latin1.GetString(bytes), Encoding.Unicode.GetString(bytes), bytes.Length > 1 ? Encoding.Unicode.GetString(bytes, 1, bytes.Length - 1) : string.Empty })
            {
                foreach (Regex re in built)
                {
                    Match m = re.Match(text);
                    if (m.Success) { found.Add($"{Path.GetFileName(file)}: names {m.Value}"); }
                }
            }
        }
        Assert.True(found.Count == 0, "the publish names the folder it was made in:\n" + string.Join("\n", found.Distinct(StringComparer.Ordinal).Take(20)));
    }

    // ---- what stops a publish ----

    [Fact]
    public void MissingOrWrongLauncherStopsThePublish()
    {
        string folder = Path.Combine(fixture.Scratch, "wrong-launcher");
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, "sgc-launcher.exe"), sums = Path.Combine(folder, "SHA256SUMS");
        string[] own = [.. fixture.Inputs.Args, "-p:SgcLauncherForTests=true", $"-p:SgcLauncherExe={exe}", $"-p:SgcLauncherSums={sums}"];
        Assert.Contains("SL0001", fixture.PublishExpectingFailure("no-launcher", own).Result.Output, StringComparison.Ordinal);
        File.WriteAllText(exe, "another program");
        Assert.Contains("SL0002", fixture.PublishExpectingFailure("unnamed-launcher", own).Result.Output, StringComparison.Ordinal);
        File.WriteAllText(sums, new string('e', 64) + "  sgc-launcher.exe\n");
        (DotnetResult result, string output) = fixture.PublishExpectingFailure("other-launcher", own);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("SL0003", result.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(output, App)), "a launcher that failed its check was still published");
    }

    [Fact]
    public void AnotherLauncherIsRefusedUnlessATestAsksForItOnTheCommandLine()
    {
        string folder = Path.Combine(fixture.Scratch, "another-launcher");
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, "sgc-launcher.exe"), sums = Path.Combine(folder, "SHA256SUMS");
        File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), exe);
        File.WriteAllText(sums, PublishFixture.Sha256(exe) + "  sgc-launcher.exe\n");
        foreach (string[] named in new[] { new[] { $"-p:SgcLauncherExe={exe}", $"-p:SgcLauncherSums={sums}" }, [$"-p:SgcLauncherExe={exe}"], [$"-p:SgcLauncherSums={sums}"] })
        {
            (DotnetResult result, string output) = fixture.PublishExpectingFailure("another-launcher-out", [.. named, "-p:SgcLauncherForTests=false"]);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("SL0005", result.Output, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(output, Helper)), "another launcher was published");
        }
        // a variable of the environment changes none of the three (the names are no one else's, so it does not matter that the whole test run has them meanwhile)
        (string Name, string Value)[] variables = [("SgcLauncherForTests", "true"), ("SgcLauncherExe", exe), ("SgcLauncherSums", sums)];
        Dictionary<string, string> p;
        try
        {
            foreach ((string name, string value) in variables) { Environment.SetEnvironmentVariable(name, value); }
            p = Dotnet.Evaluate("src/PuddleJumper.App/PuddleJumper.App.csproj", releasePublish: true, [.. variables.Select(v => v.Name)]);
        }
        finally
        {
            foreach ((string name, _) in variables) { Environment.SetEnvironmentVariable(name, null); }
        }
        Assert.Equal("false", p["SgcLauncherForTests"]);
        Assert.Equal(Path.GetFullPath(Repo.LibraryFile("src/Sgc.Launcher/sgc-launcher.exe")), Path.GetFullPath(p["SgcLauncherExe"]), ignoreCase: true);
        Assert.Equal(Path.GetFullPath(Repo.LibraryFile("src/Sgc.Launcher/SHA256SUMS")), Path.GetFullPath(p["SgcLauncherSums"]), ignoreCase: true);
    }

    // ---- the launcher in front of the helper ----

    [Theory]
    [InlineData("--depsfile", "other.deps.json")]
    [InlineData("--runtimeconfig", "other.runtimeconfig.json")]
    [InlineData("--additionalprobingpath", "")]
    public void LauncherRefusesDotNetHostOptions(string option, string file)
    {
        if (!fixture.Inputs.RealLauncher) { return; }   // the stand-in launcher is not the one under test
        // the .NET host takes these from the front of the helper's command line, before any of the helper's code runs: from a folder the
        // person can write, .NET and its settings would come from there; the launcher passes the helper only a line that starts with its own first word
        string rogue = Path.Combine(fixture.Scratch, "rogue-" + option.TrimStart('-'));
        Directory.CreateDirectory(rogue);
        string value = file.Length == 0 ? rogue : Path.Combine(rogue, file);
        if (file.Length != 0) { File.Copy(Path.Combine(fixture.Shipped, "PuddleJumper.Elevated" + file[5..]), value, overwrite: true); }
        string[] line = [option, value, "--pipe", Guid.NewGuid().ToString("N"), "--op", "snowflake-setup"];
        Assert.Equal(3, Run(Path.Combine(fixture.Shipped, Helper), line));   // the launcher's own "started nothing"
        Assert.Equal(2, Run(Path.Combine(fixture.Shipped, Helper), [.. line.Skip(2)]));   // and the same line without the option is the helper's refusal

        int Run(string program, string[] args)
        {
            ProcessStartInfo start = new(program) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = fixture.Scratch };
            foreach (string a in args) { start.ArgumentList.Add(a); }
            using Process process = Process.Start(start)!;
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(program + " did not end by itself");
            }
            return process.ExitCode;
        }
    }

    [Fact]
    public void LauncherDropsItsEnvironmentForTheHelper()
    {
        if (!fixture.Inputs.RealLauncher) { return; }   // not built here (its own workflow builds it and runs its tests): the publish was given a stand-in
        // the .NET host of the helper alone writes the trace its environment names; started by the launcher it is told nothing of it
        Assert.True(Traces(HelperProgram), "the check can see nothing: the helper itself did not write the trace");
        Assert.False(Traces(Helper), "the helper's .NET wrote the file the launcher's environment named");

        // what the launcher says when it starts no helper is not what a helper says when it refuses, so the 2 above is the helper's
        string alone = Path.Combine(fixture.Scratch, "launcher-alone", Helper);
        Directory.CreateDirectory(Path.GetDirectoryName(alone)!);
        File.Copy(Path.Combine(fixture.Shipped, Helper), alone);
        Assert.Equal(3, Run(alone, _ => { }));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(alone)!, HelperProgram), "not a program");
        Assert.Equal(3, Run(alone, _ => { }));

        bool Traces(string program)
        {
            string trace = Path.Combine(fixture.Scratch, program + ".trace.txt");
            int code = Run(Path.Combine(fixture.Shipped, program), environment =>
            {
                environment["COREHOST_TRACE"] = environment["DOTNET_HOST_TRACE"] = "1";
                environment["COREHOST_TRACEFILE"] = environment["DOTNET_HOST_TRACEFILE"] = trace;
            });
            Assert.Equal(2, code);   // the helper's own refusal, through the launcher too
            return File.Exists(trace);
        }

        int Run(string program, Action<IDictionary<string, string?>> set)
        {
            ProcessStartInfo start = new(program) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = fixture.Scratch };
            set(start.Environment);
            foreach (string a in new[] { "--pipe", Guid.NewGuid().ToString("N"), "--op", "snowflake-setup" }) { start.ArgumentList.Add(a); }
            using Process process = Process.Start(start)!;
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(program + " did not end by itself");
            }
            return process.ExitCode;
        }
    }

    [Fact]
    public void WrongProxyProgramStopsThePublish()
    {
        string folder = Path.Combine(fixture.Scratch, "wrong-program");
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, "sgc-snowflake.exe"), notices = Path.Combine(folder, "THIRD-PARTY-NOTICES.txt"), sums = Path.Combine(folder, "SHA256SUMS");
        File.WriteAllText(exe, "a different program");
        File.WriteAllText(notices, "notices");
        File.WriteAllText(sums, new string('a', 64) + "  sgc-snowflake.exe\n" + PublishFixture.Sha256(notices) + "  THIRD-PARTY-NOTICES.txt\n");
        (DotnetResult result, string output) = fixture.PublishExpectingFailure("wrong-program-out", $"-p:PjSnowflakeExe={exe}", $"-p:PjSnowflakeNotices={notices}", $"-p:PjSnowflakeSums={sums}");
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("PJ0005", result.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(output, App)), "a program that failed its check was still published");
    }

    [Fact]
    public void ALicenceFileThatIsNotTheApprovedOneStopsThePublish()
    {
        string folder = Path.Combine(fixture.Scratch, "wrong-notices");
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, "sgc-snowflake.exe"), notices = Path.Combine(folder, "THIRD-PARTY-NOTICES.txt"), sums = Path.Combine(folder, "SHA256SUMS");
        File.WriteAllText(exe, "program");
        File.WriteAllText(notices, "other notices");
        File.WriteAllText(sums, PublishFixture.Sha256(exe) + "  sgc-snowflake.exe\n" + new string('b', 64) + "  THIRD-PARTY-NOTICES.txt\n");
        (DotnetResult result, _) = fixture.PublishExpectingFailure("wrong-notices-out", $"-p:PjSnowflakeExe={exe}", $"-p:PjSnowflakeNotices={notices}", $"-p:PjSnowflakeSums={sums}");
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("PJ0007", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingProxyStopsPublishUnlessLeftOut()
    {
        string missing = Path.Combine(fixture.Scratch, "missing", "sgc-snowflake.exe");
        (DotnetResult stopped, _) = fixture.PublishExpectingFailure("missing-out", $"-p:PjSnowflakeExe={missing}");
        Assert.NotEqual(0, stopped.ExitCode);
        Assert.Contains("PJ0001", stopped.Output, StringComparison.Ordinal);
        (DotnetResult allowed, string output) = fixture.PublishExpectingFailure("left-out", $"-p:PjSnowflakeExe={missing}", "-p:PjRequireSnowflake=false");
        Assert.True(allowed.ExitCode == 0, allowed.Output);
        Assert.Contains("PJ0002", allowed.Output, StringComparison.Ordinal);   // it says so
        Assert.True(File.Exists(Path.Combine(output, Helper)));
        // nothing of the proxy is in it: not the program, not its licences, and not Tor's country lists either (PuddleJumper.Publish.targets copies
        // them only into a layout that has the program: nothing reads them without it)
        string proxyFolder = Path.Combine(output, "snowflake");
        string[] carried = Directory.Exists(proxyFolder) ? [.. Directory.EnumerateFiles(proxyFolder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(proxyFolder, f))] : [];
        Assert.True(carried.Length == 0, "a layout with no proxy program must not carry anything in snowflake\\: " + string.Join(", ", carried));
    }

    [Fact]
    public void CountryListsShipOnlyAsAPairApprovedBySha256()
    {
        string lists = Path.Combine(fixture.Scratch, "lists");
        Directory.CreateDirectory(lists);
        string v4 = Path.Combine(lists, "geoip"), v6 = Path.Combine(lists, "geoip6"), sums = Path.Combine(lists, "SHA256SUMS");
        File.WriteAllText(v4, "# stand-in list\n");
        string arg = "-p:PjGeoIpFolder=" + lists + Path.DirectorySeparatorChar;
        // with the proxy program this run uses, so the checks on the lists are reached on a build machine that has not built the real one (its absence is the first error)
        string[] withProgram = [.. fixture.Inputs.Args, arg];
        // one of the two
        Assert.Contains("PJ0009", fixture.PublishExpectingFailure("lists-one", withProgram).Result.Output, StringComparison.Ordinal);
        File.WriteAllText(v6, "# stand-in list six\n");
        // a pair nobody approved
        Assert.Contains("PJ0010", fixture.PublishExpectingFailure("lists-unapproved", withProgram).Result.Output, StringComparison.Ordinal);
        // a pair that is not the one approved
        File.WriteAllText(sums, new string('c', 64) + "  geoip\n" + new string('d', 64) + "  geoip6\n");
        Assert.Contains("PJ0011", fixture.PublishExpectingFailure("lists-other", withProgram).Result.Output, StringComparison.Ordinal);
        // a pair approved only by the sums file beside it: with no licence notice, then with one but not the pair the app accepts
        File.WriteAllText(sums, PublishFixture.Sha256(v4) + "  geoip\n" + PublishFixture.Sha256(v6) + "  geoip6\n");
        Assert.Contains("PJ0014", fixture.PublishExpectingFailure("lists-no-notice", withProgram).Result.Output, StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(lists, "NOTICE.txt"), "a stand-in notice");
        Assert.Contains("PJ0015", fixture.PublishExpectingFailure("lists-not-pinned", withProgram).Result.Output, StringComparison.Ordinal);
        // a folder with no lists, or not there: never a layout quietly without them
        foreach (string none in new[] { Directory.CreateDirectory(Path.Combine(fixture.Scratch, "no-lists")).FullName, Path.Combine(fixture.Scratch, "not-there") })
        {
            Assert.Contains("PJ0014", fixture.PublishExpectingFailure("lists-none", [.. fixture.Inputs.Args, "-p:PjGeoIpFolder=" + none]).Result.Output, StringComparison.Ordinal);
        }
        // nor does a publish that builds nothing pass them by
        Assert.Contains("PJ0015", fixture.PublishExpectingFailure("lists-no-build", [.. withProgram, "--no-build"]).Result.Output, StringComparison.Ordinal);
        // the app's own pair goes beside the program, unchanged, also from a folder given with no separator at its end
        foreach (string file in new[] { "geoip", "geoip6", "SHA256SUMS", "NOTICE.txt" }) { File.Copy(Repo.File("assets/geoip/" + file), Path.Combine(lists, file), overwrite: true); }
        File.AppendAllText(Path.Combine(lists, "NOTICE.txt"), "one line more");
        Assert.Contains("PJ0015", fixture.PublishExpectingFailure("lists-other-notice", withProgram).Result.Output, StringComparison.Ordinal);
        File.Copy(Repo.File("assets/geoip/NOTICE.txt"), Path.Combine(lists, "NOTICE.txt"), overwrite: true);
        string layout = fixture.Publish("lists-approved", "-p:PjGeoIpFolder=" + lists);
        Assert.True(File.Exists(Path.Combine(layout, "snowflake", "geoip-NOTICE.txt")));
        (string four, string six) = SnowflakeOperations.InstalledGeoIpPaths(layout);
        Assert.Equal(File.ReadAllBytes(v4), File.ReadAllBytes(four));
        Assert.Equal(File.ReadAllBytes(v6), File.ReadAllBytes(six));
    }

    /// <summary>
    /// A second publish into the same folder replaces what the first left there: the helper's own files are not taken for the app's.
    /// A file that the app and the helper really ship differently still stops it, the first time and the second.
    /// </summary>
    [Fact]
    public void ASecondPublishIntoTheSameFolderReplacesTheHelpersFiles()
    {
        const string Again = "published-twice", HelperOwn = "PuddleJumper.Elevated.dll", Shared = "coreclr.dll";
        string folder = fixture.Publish(Again), own = Path.Combine(folder, HelperOwn);
        // the helper's own, the app's own, one that both ship and the data beside them: each changed since, and newer than what the second publish puts there
        string[] files = [own, Path.Combine(folder, "PuddleJumper.App.dll"), Path.Combine(folder, Shared), Path.Combine(folder, "snowflake", "geoip"), Path.Combine(folder, "snowflake", "sgc-snowflake.exe")];
        string[] first = [.. files.Select(PublishFixture.Sha256)];
        foreach (string file in files) { File.AppendAllText(file, "from an earlier build"); }
        Assert.Equal(folder, fixture.Publish(Again));
        Assert.Equal(first, files.Select(PublishFixture.Sha256));

        // the helper's copy of a file both ship is changed between its publish and the comparison
        string spoil = Path.Combine(fixture.Scratch, "spoil.targets");
        File.WriteAllText(spoil, $"""
            <Project>
              <Target Name="SpoilForTheTest" AfterTargets="PjPublishHelper">
                <WriteLinesToFile File="$(_PjHelperStage){Shared}" Lines="another file" Overwrite="true" />
              </Target>
            </Project>
            """);
        foreach (string into in new[] { "clash-first", Again })
        {
            (DotnetResult stopped, _) = fixture.PublishExpectingFailure(into, [.. fixture.Inputs.Args, "-p:CustomAfterMicrosoftCommonTargets=" + spoil]);
            Assert.NotEqual(0, stopped.ExitCode);
            Assert.Contains("PJ0012", stopped.Output, StringComparison.Ordinal);
            Assert.Contains(Shared, stopped.Output, StringComparison.Ordinal);
        }
    }

    // ---- what the code pins and the repository holds ----

    [Fact]
    public void TheSumsFilePinsTheProgramSetupWillInstall()
    {
        string[] sums = File.ReadAllLines(Repo.File("snowflake/SHA256SUMS"));
        Assert.Equal(SnowflakeOperations.PinnedExeSha256, PublishFixture.Named(sums, "sgc-snowflake.exe"));
        Assert.NotEqual(string.Empty, PublishFixture.Named(sums, "THIRD-PARTY-NOTICES.txt"));
    }

    [Fact]
    public void CountryListsInTheRepoMatchTheCodesPin()
    {
        GeoIpPin? pin = SnowflakeOperations.BundledGeoIpPin;
        string sumsFile = Repo.File("assets/geoip/SHA256SUMS");
        // a pair that is shipped and not pinned is 26 MB nothing will install; a pin with no pair is a pin nothing can meet
        Assert.Equal(pin is not null, File.Exists(Repo.File("assets/geoip/geoip")) && File.Exists(Repo.File("assets/geoip/geoip6")));
        Assert.Equal(pin is not null, File.Exists(sumsFile));
        if (pin is null) { return; }
        string[] sums = File.ReadAllLines(sumsFile);
        Assert.Equal(pin.V4Sha256, PublishFixture.Named(sums, "geoip"));
        Assert.Equal(pin.V6Sha256, PublishFixture.Named(sums, "geoip6"));
        Assert.Equal(pin.V4Sha256, PublishFixture.Sha256(Repo.File("assets/geoip/geoip")));
        Assert.Equal(pin.V6Sha256, PublishFixture.Sha256(Repo.File("assets/geoip/geoip6")));
        // and a thing set up from the app's own files must find them where the layout puts them
        (string four, string six) = SnowflakeOperations.InstalledGeoIpPaths(fixture.Shipped);
        Assert.Equal(pin.V4Sha256, PublishFixture.Sha256(four));
        Assert.Equal(pin.V6Sha256, PublishFixture.Sha256(six));
    }

    private static IEnumerable<string> Listing(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f));

    private static bool IsManaged(string file)
    {
        using FileStream stream = File.OpenRead(file);
        using PEReader pe = new(stream);
        return pe.HasMetadata;
    }

    /// <summary>A Windows program or library, whatever its name ends in, with native code of its own: all of it, or beside .NET code. What .NET compiles ahead (ReadyToRun) is not that.</summary>
    private static bool HasNativeCode(string file)
    {
        using FileStream stream = File.OpenRead(file);
        if (stream.ReadByte() != 'M' || stream.ReadByte() != 'Z') { return false; }
        stream.Position = 0;
        using PEReader pe = new(stream);
        return pe.PEHeaders.CorHeader is not { } net || (!net.Flags.HasFlag(CorFlags.ILOnly) && net.ManagedNativeHeaderDirectory.Size == 0);
    }

    [GeneratedRegex(@"[A-Za-z]+\.Elevated\.exe", RegexOptions.CultureInvariant)]
    private static partial Regex HelperName();
}
