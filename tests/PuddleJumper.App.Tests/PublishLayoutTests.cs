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
    private readonly Lazy<string> _uncompressed;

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
        _uncompressed = new Lazy<string>(() => Publish("uncompressed", "-p:EnableCompressionInSingleFile=false"), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    private string Root { get; }

    /// <summary>This run's own folder under .publish-test (ignored by git).</summary>
    public string Scratch { get; }

    /// <summary>What the publishes are given for the proxy program.</summary>
    internal ProxyInputs Inputs { get; }

    /// <summary>The publish folder made exactly as the release is.</summary>
    public string Shipped => _shipped.Value;

    /// <summary>The same publish without compression, so the code inside the single files can be read (compressed, it cannot be searched).</summary>
    public string Uncompressed => _uncompressed.Value;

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
/// issues sgc-labs/sgc-shared#6 and sgc-labs/Chappaai#179): the app and its elevated helper each with .NET inside, the one proxy program the code pins, and every licence. These
/// tests run the real publish on the real projects, so a change to a project that breaks the layout fails here and not in the installer.
/// </summary>
[Trait("Tier", "Slow")]   // real publishes, about 50 seconds: the full run and the push run it; tests\check.ps1 -Quick leaves it out (docs\review-checklist.md)
public sealed partial class PublishLayoutTests(PublishFixture fixture) : IClassFixture<PublishFixture>
{
    private const string App = "PuddleJumper.App.exe", Helper = "PuddleJumper.Elevated.exe", HelperProgram = "PuddleJumper.Elevated.Helper.exe";   // Helper is the launcher in front of HelperProgram (sgc-labs/Chappaai#183)

    // ---- what is in the folder ----

    [Fact]
    public void TheInstallFolderHoldsTheAppItsHelperTheProxyProgramAndEveryLicence()
    {
        string layout = fixture.Shipped;
        foreach (string file in new[] { App, Helper, HelperProgram, "LICENSE", "THIRD-PARTY-NOTICES.md", "THIRD-PARTY-NOTICES-dotnet.txt", @"snowflake\sgc-snowflake.exe", @"snowflake\THIRD-PARTY-NOTICES.txt", @"snowflake\LICENSE-snowflake.txt" })
        {
            Assert.True(File.Exists(Path.Combine(layout, file)), $"{file} is not in the publish folder; it holds: {string.Join(", ", Listing(layout))}");
        }
    }

    [Fact]
    public void TheLicencesShippedAreTheRepositorysOwnFiles()
    {
        string layout = fixture.Shipped;
        Assert.Equal(File.ReadAllBytes(Repo.File("LICENSE")), File.ReadAllBytes(Path.Combine(layout, "LICENSE")));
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
    public void NothingIsLooseButTheTwoProgramsTheirLicencesAndWpfsNativeFiles()
    {
        string layout = fixture.Shipped;
        string[] top = [.. Directory.EnumerateFileSystemEntries(layout).Select(Path.GetFileName)!];
        Assert.Contains("snowflake", top);
        Assert.All(Directory.EnumerateDirectories(layout), d => Assert.Equal("snowflake", Path.GetFileName(d)));
        foreach (string file in Directory.EnumerateFiles(layout))
        {
            string name = Path.GetFileName(file);
            if (name is App or Helper or HelperProgram or "LICENSE" or "THIRD-PARTY-NOTICES.md" or "THIRD-PARTY-NOTICES-dotnet.txt") { continue; }
            // .NET 11's WPF made these two mixed code, which cannot load from inside the single file (dotnet/wpf#11842): they stay beside the app,
            // Microsoft's own and only these, until sgc-labs/sgc-shared#44 takes them back in. Only WPF asks for them, and the helper has no WPF.
            if (name is "DirectWriteForwarder.dll" or "System.Printing.dll")
            {
                FileVersionInfo version = FileVersionInfo.GetVersionInfo(file);   // the runtime pack's file: product .NET, Microsoft's copyright (its company field is empty)
                Assert.Equal(".NET", version.ProductName);
                Assert.Contains("Microsoft Corporation", version.LegalCopyright ?? string.Empty, StringComparison.Ordinal);
                Assert.True(IsManaged(file), name + " is WPF's managed file");
                continue;
            }
            // what else may be there is native code WPF cannot carry inside the single file; a managed .dll beside a program would be code
            // the helper loads from its folder, and no symbols, settings or dependency lists belong in an install
            Assert.True(name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && !IsManaged(file), $"{name} should not be in the install folder");
        }
        Assert.Empty(Directory.EnumerateFiles(layout, "*.pdb", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(layout, "*.json", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(layout, "*.config", SearchOption.AllDirectories));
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
    public void TheAppStartsTheHelperByTheNameTheLayoutHasItUnderAndFindsTheProxyProgramBesideIt()
    {
        string layout = fixture.Shipped;
        string[] names = [.. Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs").SelectMany(f => HelperName().Matches(File.ReadAllText(f)).Select(m => m.Value))];
        Assert.NotEmpty(names);
        Assert.All(names, n => Assert.Equal(Helper, n));
        // the app builds the helper's path from its own folder (AppContext.BaseDirectory, which is the folder of a single-file program)
        Assert.All(Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs").Where(f => File.ReadAllText(f).Contains(Helper, StringComparison.Ordinal)),
            f => Assert.Contains("AppContext.BaseDirectory", File.ReadAllText(f), StringComparison.Ordinal));
        // and the helper, run from there, looks for the proxy program and the lists beside itself
        string helperFolder = Path.GetDirectoryName(Path.Combine(layout, Helper))!;
        Assert.True(File.Exists(SnowflakeOperations.InstalledExePath(helperFolder)), SnowflakeOperations.InstalledExePath(helperFolder));
    }

    [Fact]
    public void ABuildFolderOrAFolderInAUsersProfileIsNotSomewhereTheHelperWillRun()
    {
        // what stops a dev build, a downloaded zip and a per-user install from ever running the helper as administrator: this folder, a user's,
        // is not one only administrators can change
        Assert.NotNull(AdminOnly.CheckChain(Path.Combine(fixture.Shipped, Helper)));
    }

    // ---- the helper carries its own .NET (sgc-labs/Chappaai#179) ----

    [Fact]
    public async Task TheHelperRunsWithNoDotNetOnThePathAndAMadeUpDotNetRootAndHook()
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

    [Fact]
    public void TheHelperIsOneFileWithTheRuntimeInsideAndNoFileSaysWhereToFindDotNet()
    {
        string layout = fixture.Shipped;
        Assert.True(new FileInfo(Path.Combine(layout, HelperProgram)).Length > 20 * 1024 * 1024, "the helper is too small to hold .NET");
        // a framework-dependent program is next to these two files, which name the .NET it looks for
        Assert.False(File.Exists(Path.Combine(layout, "PuddleJumper.Elevated.runtimeconfig.json")));
        Assert.False(File.Exists(Path.Combine(layout, "PuddleJumper.Elevated.deps.json")));
        Assert.False(File.Exists(Path.Combine(layout, "PuddleJumper.App.runtimeconfig.json")));
        Assert.False(File.Exists(Path.Combine(layout, "hostfxr.dll")));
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
    public void AReleasePublishIsSelfContainedSingleFileCompressedAndNotTrimmed(string project)
    {
        Dictionary<string, string> p = Dotnet.Evaluate(project, releasePublish: true,
            "RuntimeIdentifier", "SelfContained", "PublishSingleFile", "EnableCompressionInSingleFile", "IncludeNativeLibrariesForSelfExtract", "PublishTrimmed", "PublishReadyToRun", "DebugType", "StartupHookSupport", "AppHostDotNetSearch");
        Assert.Equal("win-x64", p["RuntimeIdentifier"]);
        Assert.Equal("true", p["SelfContained"]);
        Assert.Equal("true", p["PublishSingleFile"]);
        Assert.Equal("true", p["EnableCompressionInSingleFile"]);
        Assert.Equal("false", p["IncludeNativeLibrariesForSelfExtract"]);   // never unpacked into a folder the environment can name
        Assert.Equal("false", p["PublishTrimmed"]);
        Assert.Equal("false", p["PublishReadyToRun"]);
        Assert.Equal("none", p["DebugType"], ignoreCase: true);
        Assert.Equal("AppLocal", p["AppHostDotNetSearch"]);
        Assert.Equal("false", p["StartupHookSupport"]);   // neither program reads DOTNET_STARTUP_HOOKS (sgc-labs/PuddleJumper#57)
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

    // ---- what Windows shows for the helper: its file properties (sgc-labs/sgc-shared#5) ----

    [Theory]
    [InlineData("src/PuddleJumper.Elevated/PuddleJumper.Elevated.csproj", "src/PuddleJumper.App/PuddleJumper.App.csproj", "Puddle Jumper")]
    public void HelpersFilePropertiesNameTheAppTheyBelongTo(string helper, string app, string product)
    {
        Dictionary<string, string> h = Dotnet.Evaluate(helper, releasePublish: false, "Product", "AssemblyTitle", "Description", "Company", "Version", "Copyright");
        Dictionary<string, string> a = Dotnet.Evaluate(app, releasePublish: false, "Product", "Company", "Version", "Copyright");
        Assert.Equal(product, h["Product"]);
        Assert.Equal(a["Product"], h["Product"]);                      // identical within a build (sgc-labs/Chappaai#98)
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
    }

    // ---- nothing in it names the folder it was built in ----

    [Fact]
    public void NothingPublishedNamesAUserFolderOrTheFolderItWasBuiltIn()
    {
        string layout = fixture.Uncompressed;
        // not compressed, the code inside the single files can be searched: prove the search sees it before trusting that it found nothing
        string helperText = Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(layout, HelperProgram)));
        Assert.Contains("SnowflakeOperations", helperText, StringComparison.Ordinal);
        Assert.Contains("PuddleJumper.App", Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(layout, App))), StringComparison.Ordinal);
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
    public void ALauncherThatIsMissingOrNotTheApprovedOneStopsThePublish()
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

    // ---- the launcher in front of the helper (sgc-labs/Chappaai#183) ----

    [Fact]
    public void TheLauncherStartsTheRealHelperWithoutTheEnvironmentItWasStartedWith()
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
    public void AProxyProgramThatIsNotTheApprovedOneStopsThePublish()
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
    public void NoProxyProgramStopsAPublishUnlessItIsAskedToLeaveItOut()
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
    public void CountryListsAreShippedOnlyAsAnApprovedPairAndNamedBySha256()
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
        // the approved pair goes beside the program, unchanged
        File.WriteAllText(sums, PublishFixture.Sha256(v4) + "  geoip\n" + PublishFixture.Sha256(v6) + "  geoip6\n");
        string layout = fixture.Publish("lists-approved", arg);
        (string four, string six) = SnowflakeOperations.InstalledGeoIpPaths(layout);
        Assert.Equal(File.ReadAllBytes(v4), File.ReadAllBytes(four));
        Assert.Equal(File.ReadAllBytes(v6), File.ReadAllBytes(six));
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
    public void TheCountryListsAreInTheRepositoryExactlyWhenTheCodePinsThem()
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

    [GeneratedRegex(@"[A-Za-z]+\.Elevated\.exe", RegexOptions.CultureInvariant)]
    private static partial Regex HelperName();
}
