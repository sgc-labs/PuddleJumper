// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's installer (docs\packaging-puddle-jumper.md, #31, sgc-labs/Chappaai#187), checked without installing anything: what the app tells Velopack at
/// start, what the installed program does when the installer starts it, the one version of Velopack and of its packing tool, and the command and
/// checks <c>tools\PjPack</c> uses. The real pack (<c>tests\check.ps1 -Pack</c>) runs vpk on a real publish and reads the real MSI's tables.
/// </summary>
public sealed partial class PjInstallHookTests
{
    private static string AppFolder()
    {
        // tests\PuddleJumper.App.Tests\bin\<configuration>\<framework>\ names the configuration the app was built in too
        DirectoryInfo framework = new(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        return Path.Combine(Repo.Root, "src", "PuddleJumper.App", "bin", framework.Parent!.Name, framework.Name);
    }

    private static string Built(string project)
    {
        DirectoryInfo framework = new(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        string path = Path.Combine(Repo.Root, "src", project, "bin", framework.Parent!.Name, framework.Name, project + ".dll");
        Assert.True(File.Exists(path), $"{path} was not built");
        return path;
    }

    [GeneratedRegex(@"\[STAThread\]\s*private static int Main\(string\[\] args\)\s*\{\s*if \(InstallHooks\.Run\(args\)\) \{ return 0; \}", RegexOptions.CultureInvariant)]
    private static partial Regex MainStartsWithTheHook();

    // Issue #73: straight after the hook, the restart as the person, and a copy that restarted ends at once, before the app (and so the lock, the window and the tray icon) exists.
    [GeneratedRegex(@"if \(InstallHooks\.Run\(args\)\) \{ return 0; \}(?:\s*//[^\n]*)*\s*StartOutcome (\w+) = UnelevatedStart\.Resolve\(args, [^;]*;\s*if \(\1 == StartOutcome\.Ended\) \{ return 0; \}\s*App app = new\(\)", RegexOptions.CultureInvariant)]
    private static partial Regex MainRestartsAsThePersonBeforeTheApp();

    [Fact]
    public void MainRunsTheInstallersStartupCodeBeforeAnythingElseAndTheProjectStartsThere()
    {
        string main = File.ReadAllText(Repo.File("src/PuddleJumper.App/Program.cs"));
        Assert.Matches(MainStartsWithTheHook(), main);   // the first statement: before any window, tray icon, lock or file
        Assert.True(main.IndexOf("InstallHooks.Run", StringComparison.Ordinal) < main.IndexOf("new()", StringComparison.Ordinal));
        Assert.Matches(MainRestartsAsThePersonBeforeTheApp(), main);   // the hook, then the restart and its end, then the app: nothing in between
        Assert.Single(Regex.Matches(main, @"UnelevatedStart\.Resolve\("));   // and not a second time, later
        Assert.Single(Regex.Matches(main, @"new\(\)"));
        XDocument project = XDocument.Load(Repo.File("src/PuddleJumper.App/PuddleJumper.App.csproj"));
        Assert.Equal("PuddleJumper.App.Program", project.Descendants("StartupObject").Single().Value);
    }

    /// <summary>The members of the Velopack library a program's code names (type and member), read from its metadata.</summary>
    private static SortedSet<string> VelopackMembers(string dll)
    {
        using FileStream file = File.OpenRead(dll);
        using PEReader pe = new(file);
        MetadataReader reader = pe.GetMetadataReader();
        SortedSet<string> used = new(StringComparer.Ordinal);
        foreach (TypeReferenceHandle handle in reader.TypeReferences)
        {
            TypeReference type = reader.GetTypeReference(handle);
            if (type.ResolutionScope.Kind == HandleKind.AssemblyReference && reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name) == "Velopack")
            {
                _ = used.Add("type " + reader.GetString(type.Namespace) + "." + reader.GetString(type.Name));
            }
        }
        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference) { continue; }
            TypeReference type = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
            if (type.ResolutionScope.Kind == HandleKind.AssemblyReference && reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name) == "Velopack")
            {
                _ = used.Add(reader.GetString(type.Name) + "." + reader.GetString(member.Name));
            }
        }
        return used;
    }

    [Fact]
    public void TheAppUsesVelopackForItsStartupCodeAndNothingElse()
    {
        // No callback (OnFirstRun, OnAfterInstallFastCallback, OnBeforeUninstallFastCallback...): an install, update or uninstall changes nothing of the PC's
        // but the installed files, and starts no helper. No UpdateManager or update source: the app makes no connection of its own through the library.
        SortedSet<string> used = VelopackMembers(Built("PuddleJumper.App"));
        Assert.Equal(
            ["VelopackApp.Build", "VelopackApp.Run", "VelopackApp.SetArgs", "VelopackApp.SetAutoApplyOnStartup", "type Velopack.VelopackApp"],
            used);
    }

    [Theory]
    [InlineData("PuddleJumper.Core")]
    [InlineData("PuddleJumper.Elevated")]
    public void NothingButPuddleJumpersAppReferencesVelopack(string project)
    {
        // the helper runs as administrator and must not load a library it does not need; the shared code is shared with apps that have no installer yet
        using FileStream file = File.OpenRead(Built(project));
        using PEReader pe = new(file);
        MetadataReader reader = pe.GetMetadataReader();
        Assert.DoesNotContain(reader.AssemblyReferences, h => reader.GetString(reader.GetAssemblyReference(h).Name).Contains("Velopack", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("--veloapp-install", "1.0.0")]
    [InlineData("--veloapp-updated", "1.0.0")]
    [InlineData("--veloapp-obsolete", "1.0.0")]
    [InlineData("--veloapp-uninstall", "1.0.0")]
    [InlineData("--VELOAPP-INSTALL", "1.0.0")]
    [InlineData("--squirrel-install", "1.0.0")]
    [InlineData("--squirrel-uninstall", "1.0.0")]
    public void EveryNoticeOfTheInstallerEndsTheProgramWithoutTheLibrary(string hook, string version)
    {
        Assert.True(InstallHooks.IsInstallerHook([hook, version]));
        Assert.True(InstallHooks.IsInstallerHook([version, hook]));   // wider than the library's own look, so none is ever skipped
        Assert.True(InstallHooks.IsNotice([hook, version]));
        Assert.True(InstallHooks.Run([hook, version]));   // ends without the library: calling it would end this test host
    }

    [Theory]
    [InlineData]
    [InlineData("--tray")]
    [InlineData("--tray", "1.0.0")]
    [InlineData("veloapp-install")]
    [InlineData("C:\\x\\--veloapp-install")]
    public void AnyOtherStartDoesNotCallTheLibrary(params string[] args)
    {
        // Velopack 1.2.161's startup code, on a start that is not a hook, copies Update.exe into %LocalAppData%\PuddleJumper and opens
        // %LocalAppData%\velopack\velopack_PuddleJumper.log (#25): its WindowsVelopackLocator does both when the install folder is not writable.
        Assert.False(InstallHooks.IsInstallerHook(args));
        Assert.False(InstallHooks.IsNotice(args));
        Assert.False(InstallHooks.Run(args));   // returns at once, having named nothing of the library: a hook would end this test host
    }

    [Theory]
    [InlineData("--veloapp-version")]
    [InlineData("--veloapp-install-later")]
    public void OnlyTheInstallersNoticesAreKeptFromTheLibrary(string argument)
    {
        // the packing tool asks for the version to see that the startup code is there, so that one must still reach it
        Assert.True(InstallHooks.IsInstallerHook([argument]));
        Assert.False(InstallHooks.IsNotice([argument]));
    }

    [Fact]
    public void RunReachesTheLibraryOnlyBehindTheHookCheck()
    {
        string source = File.ReadAllText(Repo.File("src/PuddleJumper.App/InstallHooks.cs"));
        int guard = source.IndexOf("if (IsNotice(args)) { return true; }", StringComparison.Ordinal);
        int run = source.IndexOf("Configure(VelopackApp.Build())", StringComparison.Ordinal);
        Assert.True(guard > 0 && run > guard, "the library's startup code runs before (or without) the hook check");
    }

    [Theory]
    [InlineData("--veloapp-install")]
    [InlineData("--veloapp-updated")]
    [InlineData("--veloapp-obsolete")]
    [InlineData("--veloapp-uninstall")]
    public async Task WhenTheInstallerStartsTheAppToSaySomethingHappenedItEndsAtOnceWithNothingShown(string hook)
    {
        // The real program, as built, told what the installer tells it. It must not reach a window, the tray, the one-copy lock or the helper:
        // so it ends by itself, quickly, with no output. (Run from the build folder, where Velopack finds no installation and so changes nothing.)
        string exe = Path.Combine(AppFolder(), "PuddleJumper.App.exe");
        Assert.True(File.Exists(exe), exe + " was not built");
        ProcessStartInfo start = new(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(hook);
        start.ArgumentList.Add("1.0.0");
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        bool ended = process.WaitForExit(30000);
        if (!ended) { process.Kill(entireProcessTree: true); }
        Assert.True(ended, "the app did not end by itself: it started up instead of leaving the installer's hook alone");
        Assert.Equal(0, process.ExitCode);
        Assert.Equal(string.Empty, await output + await errors);
    }
}

/// <summary>The one version of Velopack and its tool, and what the installer says and does (never more than the code does).</summary>
public sealed class PjInstallerFactsTests
{
    [Fact]
    public void VelopackAndItsToolAreExactlyTheApprovedVersionAndNothingElseIsAdded()
    {
        // the library: one reference, in the app's project, at exactly the version
        string[] referencing = [.. Directory.EnumerateFiles(Repo.File("src"), "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Repo.File("tests"), "*.csproj", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Repo.File("tools"), "*.csproj", SearchOption.AllDirectories))
            .Where(f => File.ReadAllText(f).Contains("Velopack", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(Repo.Root, f))];
        Assert.Equal([@"src\PuddleJumper.App\PuddleJumper.App.csproj"], referencing);
        XElement reference = XDocument.Load(Repo.File("src/PuddleJumper.App/PuddleJumper.App.csproj")).Descendants("PackageReference").Single(p => (string?)p.Attribute("Include") == "Velopack");
        Assert.Equal(PackFacts.VpkVersion, (string?)reference.Attribute("Version"));
        // the tool: a local tool in the manifest, at the same exact version, never rolled forward
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Repo.File(".config/dotnet-tools.json")));
        Assert.True(manifest.RootElement.GetProperty("isRoot").GetBoolean());
        JsonProperty tool = Assert.Single(manifest.RootElement.GetProperty("tools").EnumerateObject());
        Assert.Equal("vpk", tool.Name);
        Assert.Equal(PackFacts.VpkVersion, tool.Value.GetProperty("version").GetString());
        Assert.False(tool.Value.GetProperty("rollForward").GetBoolean());
        Assert.Equal("vpk", Assert.Single(tool.Value.GetProperty("commands").EnumerateArray()).GetString());
        // the notices name the same version
        string notices = File.ReadAllText(Repo.File("THIRD-PARTY-NOTICES.md"));
        Match section = Regex.Match(notices, @"### Velopack\s+- \*\*Version:\*\* ([0-9.]+)", RegexOptions.CultureInvariant);
        Assert.True(section.Success, "the notices have no Velopack section with a version");
        Assert.Equal(PackFacts.VpkVersion, section.Groups[1].Value);
    }

    [Fact]
    public void TheInstallerReadmeTellsOnlyWhatTheCodeDoes()
    {
        string readme = File.ReadAllText(Repo.File(PackFacts.ReadmePath));
        // what it is, in the app's own words (SharingNotice.What), and the one word the family's other windows never say: Snowflake is named here, in About and in the setup notice
        Assert.StartsWith("Puddle Jumper lets you help people in countries that block the open internet", readme, StringComparison.Ordinal);
        Assert.Contains("they can connect to the Tor network through your PC", readme, StringComparison.Ordinal);
        Assert.Contains("Snowflake", readme, StringComparison.Ordinal);
        Assert.Contains("is not made by the Tor Project", readme, StringComparison.Ordinal);
        // it is one thing to the person: no "proxy" anywhere in what they read
        Assert.DoesNotContain("proxy", readme, StringComparison.OrdinalIgnoreCase);
        // the installer puts the app in for everyone on the PC, and Windows may ask first (the MSI is per machine: PjReleaseInspector checks it)
        Assert.Contains("This installs Puddle Jumper for everyone who uses this PC. Windows may ask for permission first.", readme, StringComparison.Ordinal);
        // removing it is said once, in one plain sentence (decided 6 Dec 2026, #74): removing it from Windows' list stops sharing too (the custom action that does
        // it is checked by PjUninstallRemovalTests and PjReleaseInspector), and the page says so, so that is no surprise; it names no button and gives no steps
        const string Removal = "Removing Puddle Jumper later also removes the sharing it set up.";
        Assert.Contains(Removal, readme, StringComparison.Ordinal);
        Assert.DoesNotContain("remov", readme.Replace(Removal, string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("uninstall", readme, StringComparison.OrdinalIgnoreCase);
        // the old two-button wording, which made "Puddle Jumper" and "the proxy" two things, is gone
        Assert.DoesNotContain("Remove the proxy", readme, StringComparison.Ordinal);
        // no jargon, no command to run, no service to start, and never the product word the family must not use
        foreach (string banned in new[] { "service", "broker", "bridge", "NAT", "relay", "data folder", "command", "Stargate" })
        {
            Assert.DoesNotContain(banned, readme, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void NoUpdateCheckIsInTheAppSoTheNoUpdateCheckClaimStaysTrue()
    {
        // the release notes' "no update check" is true because the library's update classes are not named anywhere in the app
        foreach (string file in Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            foreach (string update in new[] { "UpdateManager", "GithubSource", "SimpleWebSource", "UpdateInfo", "DownloadUpdatesAsync", "CheckForUpdates" })
            {
                Assert.False(text.Contains(update, StringComparison.Ordinal), $"{Path.GetFileName(file)} names {update}");
            }
            if (Path.GetFileName(file) != "InstallHooks.cs") { Assert.DoesNotContain("Velopack", text, StringComparison.Ordinal); }
        }
        string hooks = File.ReadAllText(Repo.File("src/PuddleJumper.App/InstallHooks.cs"));
        Assert.Contains("SetAutoApplyOnStartup(false)", hooks, StringComparison.Ordinal);   // the library's default is to apply a package found at start: not here
    }
}

/// <summary>What <c>tools\PjPack</c> checks before it packs and the command it gives vpk.</summary>
public sealed class PjPackPlanTests : IDisposable
{
    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder: a shared parent was deleted by one class while another made its folder in it

    public PjPackPlanTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private PackRequest Request(string name = "good", string? version = null)
    {
        string publish = Path.Combine(_scratch, name, "publish");
        foreach (string file in PackFacts.LayoutFiles)
        {
            string path = Path.Combine(publish, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // a program stands in as a copy of the app's own build, which has our version information (#99)
            if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { File.Copy(typeof(PuddleJumper.App.AboutWindow).Assembly.Location, path, overwrite: true); }   // two files' names can make the same folder
            else { File.WriteAllText(path, "stand-in for " + file); }
        }
        return new PackRequest(version ?? CurrentVersion.Number, publish, Path.Combine(_scratch, name, "releases"), Path.Combine(_scratch, name, "staging"), Repo.Root);
    }

    [Fact]
    public void ALayoutWithEverythingInItAndANewOutputFolderMayGoAhead() => Assert.Empty(PackPlan.Problems(Request()));

    [Theory]
    [InlineData(@"snowflake\sgc-snowflake.exe")]
    [InlineData(PackFacts.HelperProgram)]
    [InlineData("extra.exe")]
    public void AProgramWithoutOurVersionInformationIsNotPacked(string file)
    {
        PackRequest request = Request("no-version-" + Path.GetFileNameWithoutExtension(file));
        File.WriteAllText(Path.Combine(request.PublishDir, file), "a program with no version information");
        Assert.Equal($"{file} has no version information of ours ({PackFacts.Authors}, {PackFacts.Title}, a description and a version): build it with them (#99).", Assert.Single(PackPlan.Problems(request)));

        File.Copy(Path.Combine(Path.GetDirectoryName(typeof(PjPackPlanTests).Assembly.Location)!, "xunit.core.dll"), Path.Combine(request.PublishDir, file), overwrite: true);   // someone else's version information
        Assert.Single(PackPlan.Problems(request));
    }

    [Fact]
    public void TheBuiltSharingProgramHasOurVersionInformation()
    {
        string exe = Repo.File("snowflake/sgc-snowflake.exe");
        if (!File.Exists(exe)) { return; }   // built by snowflake\build.ps1, which checks the same; not tracked
        Assert.True(PackPlan.HasOurVersionInfo(exe));
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(exe);
        Assert.Equal("Tor Snowflake, run by Puddle Jumper", info.FileDescription);
        Assert.Equal("sgc-snowflake.exe", info.OriginalFilename);
    }

    [Theory]
    [InlineData("0.9.0", true)]
    [InlineData("0.8.0", true)]
    [InlineData("1.20.300", true)]
    [InlineData("255.255.65535", true)]
    [InlineData("0.9", false)]
    [InlineData("0.9.0.1", false)]
    [InlineData("1.0.0-beta.1", false)]
    [InlineData("0.8.0-beta", false)]
    [InlineData("v0.9.0", false)]
    [InlineData("01.0.0", false)]
    [InlineData("256.0.0", false)]
    [InlineData("0.256.0", false)]
    [InlineData("0.0.65536", false)]
    [InlineData("", false)]
    public void AVersionIsThreePlainNumbersWithinWhatAnMsiAllows(string version, bool fine) =>
        Assert.Equal(fine, PackPlan.VersionProblem(version) is null);

    [Fact]
    public void TheVersionComesFromTheFileEveryProjectIsBuiltWith()
    {
        Assert.Equal("0.9.0", PackPlan.VersionFromProps("<Project><PropertyGroup><Version>0.9.0</Version></PropertyGroup></Project>"));
        // a label is in VersionSuffix, and the MSI gets the three numbers alone
        Assert.Equal("0.8.0", PackPlan.VersionFromProps("<Project><PropertyGroup><VersionPrefix>0.8.0</VersionPrefix><VersionSuffix>beta</VersionSuffix></PropertyGroup></Project>"));
        // MSBuild's own order: an explicit Version wins, and VersionPrefix and VersionSuffix are then ignored
        Assert.Equal("0.9.0", PackPlan.VersionFromProps("<Project><PropertyGroup><Version>0.9.0</Version><VersionPrefix>0.8.0</VersionPrefix></PropertyGroup></Project>"));
        Assert.NotNull(PackPlan.VersionProblem(PackPlan.VersionFromProps("<Project><PropertyGroup><Version>0.8.0-beta</Version></PropertyGroup></Project>")!));   // a label in Version is still refused
        Assert.Null(PackPlan.VersionFromProps("<Project />"));
        // a setting is an element of the file, not text that looks like one: a commented Version or VersionPrefix does not win over the real one
        Assert.Equal("0.8.0", PackPlan.VersionFromProps("<Project><PropertyGroup><!-- <Version>9.9.9</Version> --><VersionPrefix>0.8.0</VersionPrefix></PropertyGroup></Project>"));
        Assert.Equal("0.9.0", PackPlan.VersionFromProps("<Project><!-- <VersionPrefix>1.0.0</VersionPrefix> --><PropertyGroup><VersionPrefix>0.9.0</VersionPrefix></PropertyGroup></Project>"));
        Assert.Null(PackPlan.VersionFromProps("<Project><PropertyGroup><!-- <Version>9.9.9</Version> --></PropertyGroup></Project>"));
        Assert.Equal("0.8.0", PackPlan.VersionFromProps("<Project><PropertyGroup><Version>\n  0.8.0\n</Version></PropertyGroup></Project>"));   // as MSBuild reads it
        Assert.Equal("0.8.0", PackPlan.VersionFromProps("<Project><PropertyGroup><Version /><VersionPrefix>0.8.0</VersionPrefix></PropertyGroup></Project>"));   // an empty Version sets nothing
        // the Version of a package a project refers to is not the product's
        Assert.Equal("0.8.0", PackPlan.VersionFromProps("<Project><ItemGroup><PackageReference Include=\"X\"><Version>5.0.0</Version></PackageReference></ItemGroup><PropertyGroup><VersionPrefix>0.8.0</VersionPrefix></PropertyGroup></Project>"));
        Assert.Equal("0.8.0", PackPlan.VersionFromProps("<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"><PropertyGroup><VersionPrefix>0.8.0</VersionPrefix></PropertyGroup></Project>"));
        _ = Assert.Throws<System.Xml.XmlException>(() => PackPlan.VersionFromProps("<Project><PropertyGroup><Version>0.9.0</Version>"));   // not XML: refused, not guessed at
        string? real = PackPlan.VersionFromProps(File.ReadAllText(Repo.File("Directory.Build.props")));
        Assert.NotNull(real);
        Assert.Null(PackPlan.VersionProblem(real));
        Assert.Equal(real, CurrentVersion.Number);
    }

    [Theory]
    [InlineData("0.8.0-beta+abc123", "0.8.0", true)]
    [InlineData("0.8.0-beta", "0.8.0", true)]
    [InlineData("0.9.0+abc123", "0.9.0", true)]
    [InlineData("0.9.0.0", "0.9.0", true)]
    [InlineData("0.9.0", "0.9.0", true)]
    [InlineData("0.9.1+abc123", "0.9.0", false)]
    [InlineData("0.9.01", "0.9.0", false)]
    [InlineData("0.8.0-beta+abc123", "0.9.0", false)]
    public void AProgramBuiltWithALabelIsTheVersionPacked(string built, string version, bool same) => Assert.Equal(same, PackPlan.BuiltAs(built, version));

    [Fact]
    public void TheVersionTheBuildMadeIsTheOneThatIsPacked()
    {
        System.Diagnostics.FileVersionInfo info = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(PuddleJumper.App.AboutWindow).Assembly.Location);   // the app's own build, which the .exe is a copy of
        Assert.StartsWith(CurrentVersion.Number + ".", info.FileVersion, StringComparison.Ordinal);   // the file's four numbers, 0.8.0.0
        Assert.True(PackPlan.BuiltAs(info.ProductVersion!, CurrentVersion.Number), $"The program says it is {info.ProductVersion}, which PjPack would not take for {CurrentVersion.Number}.");
        // About shows the number and the label (0.8.0-beta), as the props give them, with no build metadata
        Match suffix = Regex.Match(File.ReadAllText(Repo.File("Directory.Build.props")), @"<VersionSuffix>\s*([^<\s]+)\s*</VersionSuffix>");
        Assert.Equal(suffix.Success ? CurrentVersion.Number + "-" + suffix.Groups[1].Value : CurrentVersion.Number, PuddleJumper.App.AboutWindow.VersionOf(typeof(PuddleJumper.App.AboutWindow).Assembly));
    }

    [Fact]
    public void EachFileTheAppNeedsInstalledIsRequired()
    {
        foreach (string file in PackFacts.LayoutFiles)
        {
            PackRequest request = Request("missing-" + Path.GetFileNameWithoutExtension(file));
            File.Delete(Path.Combine(request.PublishDir, file));
            Assert.Contains(PackPlan.Problems(request), p => p.Contains(file, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("PuddleJumper.App.pdb")]
    [InlineData("Update.exe")]
    [InlineData("Squirrel.exe")]
    [InlineData("tool.ps1")]
    [InlineData("tool.vbs")]
    public void SymbolsScriptsAndTheInstallersOwnProgramsAreNeverInTheLayout(string name)
    {
        PackRequest request = Request("forbidden-" + name);
        File.WriteAllText(Path.Combine(request.PublishDir, name), "x");
        Assert.Contains(PackPlan.Problems(request), p => p.Contains(name, StringComparison.Ordinal));
    }

    [Fact]
    public void ALinkInTheLayoutIsRefused()
    {
        PackRequest request = Request("link");
        string target = Path.Combine(_scratch, "link-target");
        Directory.CreateDirectory(target);
        string link = Path.Combine(request.PublishDir, "snowflake", "junction");
        using Process mk = Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "/c", "mklink", "/J", link, target }, RedirectStandardOutput = true })!;
        mk.WaitForExit();
        Assert.True(Directory.Exists(link), "the test could not make a junction");
        Assert.Contains(PackPlan.Problems(request), p => p.Contains("junction", StringComparison.Ordinal) && p.Contains("link", StringComparison.Ordinal));
        Directory.Delete(link);   // the junction only, not what it points at
    }

    [Fact]
    public void AReleaseIsAlwaysPackedIntoANewFolder()
    {
        PackRequest request = Request("old-releases");
        Directory.CreateDirectory(request.OutputDir);
        File.WriteAllText(Path.Combine(request.OutputDir, "PuddleJumper-0.8.0-full.nupkg"), "an older release");
        Assert.Contains(PackPlan.Problems(request), p => p.Contains("not empty", StringComparison.Ordinal));
    }

    [Fact]
    public void AMissingPublishFolderIsSaidPlainly()
    {
        PackRequest request = Request("no-publish") with { PublishDir = Path.Combine(_scratch, "nothing-here") };
        Assert.Contains(PackPlan.Problems(request), p => p.Contains("publish folder is not there", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCommandMakesAPerMachineMsiAndNothingThatSignsOrChecksForUpdates()
    {
        PackRequest request = Request("command");
        IReadOnlyList<string> args = PackPlan.VpkArguments(request);
        Assert.Equal("pack", args[0]);
        string Value(string option) => args[args.ToList().IndexOf(option) + 1];
        Assert.Equal("PerMachine", Value("--instLocation"));   // the helper runs only from a folder administrators alone can change
        Assert.Contains("--msi", args);                          // Setup.exe has no per-machine mode: the MSI is the installer
        Assert.Contains("--noPortable", args);                   // a zip unpacked where a person can write cannot set up a proxy
        Assert.Equal("PuddleJumper", Value("--packId"));
        Assert.Equal(CurrentVersion.Number, Value("--packVersion"));
        Assert.Equal("PuddleJumper.App.exe", Value("--mainExe"));
        Assert.Equal("Puddle Jumper", Value("--packTitle"));
        Assert.Equal("win-x64", Value("--runtime"));
        Assert.Equal("StartMenuRoot", Value("--shortcuts"));
        Assert.Equal(request.PublishDir, Value("--packDir"));
        Assert.Equal(request.OutputDir, Value("--outputDir"));
        Assert.True(File.Exists(Value("--icon")), "the icon is in the repository");
        Assert.EndsWith(@"assets\logo-pj\PuddleJumper.ico", Value("--icon"), StringComparison.Ordinal);   // this app's own assets only (AssetOwnershipTests)
        Assert.EndsWith(".txt", Value("--instLicense"), StringComparison.Ordinal);   // vpk refuses a licence with no extension
        Assert.EndsWith(".txt", Value("--instReadme"), StringComparison.Ordinal);
        // the installer's own look (#26): the repository's pictures and words, given by their full paths
        Assert.Equal(Path.Combine(Repo.Root, PackFacts.WelcomePath), Value("--instWelcome"));
        Assert.Equal(Path.Combine(Repo.Root, PackFacts.ConclusionPath), Value("--instConclusion"));
        Assert.Equal(Path.Combine(Repo.Root, PackFacts.DialogArtPath), Value("--msiDialogBackground"));
        Assert.Equal(Path.Combine(Repo.Root, PackFacts.BannerArtPath), Value("--msiTopBanner"));
        foreach (string option in new[] { "--instWelcome", "--instConclusion", "--msiDialogBackground", "--msiTopBanner" }) { Assert.True(File.Exists(Value(option)), $"{option} names a file that is not there"); }
        Assert.DoesNotContain(args, a => a.StartsWith("--sign", StringComparison.Ordinal) || a.StartsWith("--azure", StringComparison.Ordinal));   // signing is #98's, with its own approvals
        Assert.DoesNotContain("--noInst", args);   // vpk will not make the MSI without Setup.exe: PjPack deletes Setup.exe afterwards
        for (int i = 1; i < args.Count; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal) && args[i] is not ("--msi" or "--noPortable")) { Assert.False(args[i + 1].StartsWith("--", StringComparison.Ordinal), $"{args[i]} has no value"); }
        }
    }

    [Fact]
    public void TheLicenceAndReadmeAreStagedByteForByte()
    {
        PackRequest request = Request("stage");
        PackPlan.Stage(request);
        Assert.Equal(File.ReadAllBytes(Repo.File("LICENSE")), File.ReadAllBytes(PackPlan.StagedLicence(request)));
        Assert.Equal(File.ReadAllBytes(Repo.File(PackFacts.ReadmePath)), File.ReadAllBytes(PackPlan.StagedReadme(request)));
        PackPlan.Stage(request);   // again, over what is there
        Assert.Equal(2, Directory.GetFiles(request.StagingDir).Length);
    }

    [Fact]
    public void PjPackNeverDownloadsOrInstallsAnythingItself()
    {
        // it runs the pinned vpk tool and reads what came out; the MSI is opened read only, never run
        foreach (string file in Directory.EnumerateFiles(Repo.File("tools/PjPack"), "*.cs"))
        {
            string text = File.ReadAllText(file);
            foreach (string word in new[] { "HttpClient", "WebClient", "System.Net", "msiexec", "runas" })
            {
                Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), $"{Path.GetFileName(file)} names {word}");
            }
        }
    }
}

/// <summary>Fake MSI tables carrying what the real one for 0.9.0 holds (read on 2 Dec 2026 from the MSI vpk 1.2.161 made; the version is the repository's own unless a test says another), so the checks can be tested by changing one thing at a time.</summary>
internal sealed class FakeMsi : IMsiEditor
{
    private readonly Dictionary<string, List<Dictionary<string, string>>> _tables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _binary = new(StringComparer.Ordinal);

    /// <summary>How many times the changes were committed.</summary>
    public int Commits { get; private set; }

    /// <summary>Told after each commit (a test makes the file on disk say so).</summary>
    public Action? OnCommit { get; set; }

    /// <summary>The installer's pictures and words as the repository has them: what <see cref="AsVpkMakesIt"/> carries and what the inspector is told to expect.</summary>
    public static InstallerArtFiles RepoArt => InstallerArtFiles.FromRepo(Repo.Root);

    /// <summary>The release with the removal action and the size in the Apps list that PjPack adds after vpk has made the MSI, which is how a release must be to pass.</summary>
    public static FakeMsi Real(string? version = null)
    {
        version ??= CurrentVersion.Number;
        FakeMsi msi = AsVpkMakesIt(version);
        _ = UninstallRemoval.Apply(msi);
        _ = AppsListSize.Apply(msi);
        _ = WindowsUpdatesCheck.Apply(msi);
        msi.Commits = 0;
        return msi;
    }

    /// <summary>Each file's size in the fake: twelve files of this many bytes are 11,718.75 KB, so the size in the Apps list is 11719 (rounded up).</summary>
    public const int FileSize = 1_000_000;

    /// <summary>What vpk makes, before PjPack changes it.</summary>
    public static FakeMsi AsVpkMakesIt(string? version = null)
    {
        version ??= CurrentVersion.Number;
        FakeMsi msi = new();
        foreach ((string name, string value) in new[]
        {
            ("ALLUSERS", "1"), ("ApplicationFolderName", "PuddleJumper"), ("RustMainExeFileName", "PuddleJumper.App.exe"), ("RustAppVersion", version),
            ("ProductName", "Puddle Jumper"), ("ProductVersion", version + ".0"), ("Manufacturer", "SGC Labs"),
        })
        {
            msi.Add("Property", ("Property", name), ("Value", value));
        }
        // the installer's own look (#26), as vpk writes it: the pictures byte for byte, and the words as the file has them, CR LF and the last line end included
        InstallerArtFiles art = RepoArt;
        msi.WithBinary(InstallerArt.DialogStream, art.Dialog).WithBinary(InstallerArt.BannerStream, art.Banner)
            .Add("Property", ("Property", InstallerArt.WelcomeProperty), ("Value", art.Welcome))
            .Add("Property", ("Property", InstallerArt.ConclusionProperty), ("Value", art.Conclusion));
        msi.Add("CustomAction", ("Action", "SetQuietDefaultInstallFolder"), ("Type", "51"), ("Target", "[ProgramFiles64Folder][ApplicationFolderName]"));
        msi.Add("CustomAction", ("Action", "SetInstallHookData"), ("Type", "51"), ("Target", "[INSTALLFOLDER]\"[RustMainExeFileName]\"[RustAppVersion]"));
        msi.Add("CustomAction", ("Action", "InstallHookDeferred"), ("Type", "1089"), ("Source", "RustDll"), ("Target", "InstallHookDeferred"));
        msi.Add("CustomAction", ("Action", "SetUninstallHookData"), ("Type", "51"), ("Source", "UninstallHookDeferred"), ("Target", "[INSTALLFOLDER]\"[RustMainExeFileName]\"[RustAppVersion]"));
        msi.Add("CustomAction", ("Action", "UninstallHookDeferred"), ("Type", "1089"), ("Source", "RustDll"), ("Target", "UninstallHookDeferred"));
        msi.Add("CustomAction", ("Action", "SetRustCleanupData"), ("Type", "51"), ("Source", "RustCleanup"), ("Target", "[INSTALLFOLDER]\"[RustAppId]\"[TempFolder]"));
        msi.Add("CustomAction", ("Action", "RustCleanup"), ("Type", "3137"), ("Source", "RustDll"), ("Target", "CleanupDeferred"));
        msi.Add("CustomAction", ("Action", "SetPatchChannelData"), ("Type", "51"), ("Source", "PatchChannelDeferred"), ("Target", "[OriginalDatabase]\"[INSTALLFOLDER]"));   // read from the 0.9.99 MSI (#96)
        msi.Add("CustomAction", ("Action", "PatchChannelDeferred"), ("Type", "3137"), ("Source", "RustDll"), ("Target", "PatchChannelDeferred"));
        // vpk's start of the app at the Finish button, as the 0.8.0 MSI has it (read on 6 Dec 2026): an immediate action run by the last page, whose box is hidden and set to 1
        msi.Add("CustomAction", ("Action", "RustLaunchApplication"), ("Type", "65"), ("Source", "RustDll"), ("Target", "LaunchApplication"));
        msi.Add("ControlEvent", ("Dialog_", "ExitDialog"), ("Control_", "Finish"), ("Event", "DoAction"), ("Argument", "RustLaunchApplication"), ("Condition", "WIXUI_EXITDIALOGOPTIONALCHECKBOX = 1 and NOT Installed"));
        msi.Add("Directory", ("Directory", "INSTALLFOLDER"), ("Directory_Parent", "TARGETDIR"), ("DefaultDir", "b5gpjc8a|Puddle Jumper"));
        msi.Add("Directory", ("Directory", "dCurrent"), ("Directory_Parent", "INSTALLFOLDER"), ("DefaultDir", "current"));
        msi.Add("Directory", ("Directory", "dSnow"), ("Directory_Parent", "dCurrent"), ("DefaultDir", "7joijpop|snowflake"));
        foreach ((string file, string directory) in new[]
        {
            ("Update.exe", "INSTALLFOLDER"), ("qge3pox6.exe|Puddle Jumper.exe", "INSTALLFOLDER"), ("gdkopwef.msi|.msi-installed", "INSTALLFOLDER"),
            ("vsoyq8me.exe|PuddleJumper.App.exe", "dCurrent"), ("chenzhld.exe|PuddleJumper.Elevated.exe", "dCurrent"), ("k2lqa0ph.exe|PuddleJumper.Elevated.Helper.exe", "dCurrent"), ("LICENSE", "dCurrent"),
            ("v4lzwf9z.md|THIRD-PARTY-NOTICES.md", "dCurrent"), ("xbnr7xaj.txt|THIRD-PARTY-NOTICES-dotnet.txt", "dCurrent"),
            ("iejnesrr.exe|sgc-snowflake.exe", "dSnow"), ("66nhwmki.txt|THIRD-PARTY-NOTICES.txt", "dSnow"), ("jt0mpvay.txt|LICENSE-snowflake.txt", "dSnow"),
        })
        {
            string id = "f" + file.GetHashCode(StringComparison.Ordinal);
            msi.Add("Component", ("Component", id), ("Directory_", directory));
            msi.Add("File", ("File", "k" + id), ("Component_", id), ("FileName", file), ("FileSize", FileSize.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        // vpk's own record in Windows' list of apps, as the real 0.9.0 MSI writes it (row keys made up; the real ones are random): no EstimatedSize
        msi.Add("Component", ("Component", "ArpRegistration"), ("Directory_", "INSTALLFOLDER"));
        foreach ((string name, string value) in new[]
        {
            ("DisplayName", "Puddle Jumper"), ("DisplayVersion", version), ("DisplayIcon", "[INSTALLFOLDER]Puddle Jumper.exe"), ("Publisher", "SGC Labs"),
            ("UninstallString", "msiexec.exe /x [ProductCode]"), ("QuietUninstallString", "msiexec.exe /x [ProductCode] /qn"), ("InstallLocation", "[INSTALLFOLDER]"), ("NoModify", "#1"), ("NoRepair", "#1"),
        })
        {
            msi.Add("Registry", ("Registry", "reg" + name), ("Root", "-1"), ("Key", @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MSI:PuddleJumper"), ("Name", name), ("Value", value), ("Component_", "ArpRegistration"));
        }
        msi.Add("Upgrade", ("UpgradeCode", "{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}"), ("VersionMax", version + ".0"), ("ActionProperty", "WIX_UPGRADE_DETECTED"));
        // vpk's hooks and clean-up, with the conditions and numbers of the 0.8.0 MSI (read on 6 Dec 2026)
        foreach ((string action, string condition, string number) in new[]
        {
            ("SetUninstallHookData", "(REMOVE=\"ALL\")", "3498"), ("UninstallHookDeferred", "(REMOVE=\"ALL\")", "3499"), ("SetRustCleanupData", "(REMOVE=\"ALL\")", "3598"), ("RustCleanup", "(REMOVE=\"ALL\")", "3599"),
            ("SetInstallHookData", "NOT REMOVE", "4003"), ("InstallHookDeferred", "NOT REMOVE", "4004"), ("SetPatchChannelData", "NOT REMOVE", "4001"), ("PatchChannelDeferred", "NOT REMOVE", "4002"),
        })
        {
            msi.Add("InstallExecuteSequence", ("Action", action), ("Condition", condition), ("Sequence", number));
        }
        msi.Add("InstallExecuteSequence", ("Action", "RemoveExistingProducts"), ("Condition", string.Empty), ("Sequence", "1401"));
        // the start of both sequences and the one launch condition, as the 0.9.95 MSI has them (read on 7 Dec 2026): AppSearch only in the pages' sequence, and no AppSearch, Signature or DrLocator table
        foreach ((string action, string condition, string number) in new[]
        {
            ("FindRelatedProducts", "", "25"), ("RustSetLocaleStrings", "", "47"), ("RustEarlyBootstrap", "NOT REMOVE AND RustRuntimeDependencies", "48"), ("PrepareDlg", "", "49"), ("AppSearch", "", "50"), ("LaunchConditions", "", "100"),
        })
        {
            msi.Add("InstallUISequence", ("Action", action), ("Condition", condition), ("Sequence", number));
        }
        msi.Add("InstallExecuteSequence", ("Action", "FindRelatedProducts"), ("Condition", string.Empty), ("Sequence", "25"));
        msi.Add("InstallExecuteSequence", ("Action", "LaunchConditions"), ("Condition", string.Empty), ("Sequence", "100"));
        msi.Add("LaunchCondition", ("Condition", "NOT WIX_DOWNGRADE_DETECTED"), ("Description", "A newer version of [ProductName] is already installed."));
        // the MSI's _Validation table, which describes only the tables it has (two of the LaunchCondition table's rows stand for all of them)
        msi.Add("_Validation", ("Table", "LaunchCondition"), ("Column", "Description"), ("Nullable", "N"), ("Category", "Formatted"), ("Description", "Localizable text to display when condition fails and install must abort."));
        msi.Add("_Validation", ("Table", "LaunchCondition"), ("Column", "Condition"), ("Nullable", "N"), ("Category", "Condition"), ("Description", "Expression which must evaluate to TRUE in order for install to commence."));
        foreach ((string action, string number) in new[] { ("CostFinalize", "1000"), ("InstallValidate", "1400"), ("InstallInitialize", "1500"), ("RemoveFiles", "3500"), ("InstallFiles", "4000"), ("InstallFinalize", "6600") })
        {
            msi.Add("InstallExecuteSequence", ("Action", action), ("Condition", string.Empty), ("Sequence", number));
        }
        return msi;
    }

    public FakeMsi Add(string table, params (string Column, string Value)[] row)
    {
        if (!_tables.TryGetValue(table, out List<Dictionary<string, string>>? rows)) { _tables[table] = rows = []; }
        rows.Add(row.ToDictionary(c => c.Column, c => c.Value, StringComparer.Ordinal));
        return this;
    }

    /// <summary>Takes a whole table out, as an MSI that never had it.</summary>
    public FakeMsi WithoutTable(string table)
    {
        _ = _tables.Remove(table);
        return this;
    }

    public FakeMsi Without(string table, string column, string value)
    {
        _ = _tables[table].RemoveAll(r => r.TryGetValue(column, out string? v) && v == value);
        return this;
    }

    public FakeMsi Set(string table, string keyColumn, string key, string column, string value)
    {
        foreach (Dictionary<string, string> r in _tables[table].Where(r => r[keyColumn] == key)) { r[column] = value; }
        return this;
    }

    /// <summary>Puts a row in the Binary table, or takes it out (null).</summary>
    public FakeMsi WithBinary(string name, byte[]? data)
    {
        if (data is null) { _ = _binary.Remove(name); } else { _binary[name] = data; }
        return this;
    }

    public byte[]? Binary(string name) => _binary.GetValueOrDefault(name);

    public IReadOnlyList<string[]> Rows(string table, params string[] columns) =>
        _tables.TryGetValue(table, out List<Dictionary<string, string>>? rows)
            ? [.. rows.Select(r => columns.Select(c => r.GetValueOrDefault(c, string.Empty)).ToArray())]
            : [];

    /// <summary>The primary key of each table PjPack adds to whose key is not its first column alone (as Windows Installer's schema has them).</summary>
    private static readonly Dictionary<string, string[]> Keys = new(StringComparer.Ordinal)
    {
        ["_Validation"] = ["Table", "Column"], ["AppSearch"] = ["Property", "Signature_"],
    };

    public void Insert(string table, params (string Column, object Value)[] row)
    {
        Dictionary<string, string> made = row.ToDictionary(c => c.Column, c => Convert.ToString(c.Value, System.Globalization.CultureInfo.InvariantCulture)!, StringComparer.Ordinal);
        string[] key = Keys.GetValueOrDefault(table) ?? [row[0].Column];   // the others PjPack adds to (CustomAction, the sequences, Registry, RegLocator, LaunchCondition) are keyed by their first column
        if (!_tables.TryGetValue(table, out List<Dictionary<string, string>>? rows)) { throw new InvalidOperationException($"The MSI has no {table} table."); }   // as Windows Installer refuses a row for a table that is not there
        if (rows.Any(r => key.All(k => r.GetValueOrDefault(k, string.Empty) == made.GetValueOrDefault(k, string.Empty))))
        {
            throw new InvalidOperationException("A row with that key is already there.");   // as Windows Installer's own table refuses a second row with the same key
        }
        _ = Add(table, [.. row.Select(c => (c.Column, made[c.Column]))]);
    }

    /// <summary>The tables made by <see cref="CreateTable"/>, with the columns they were made with.</summary>
    public Dictionary<string, string> Created { get; } = new(StringComparer.Ordinal);

    public bool HasTable(string table) => _tables.ContainsKey(table);

    public void CreateTable(string table, string columns)
    {
        if (!_tables.TryAdd(table, [])) { throw new InvalidOperationException($"The MSI already has a {table} table."); }
        Created[table] = columns;
    }

    public void Delete(string table, string keyColumn, string key)
    {
        if (_tables.TryGetValue(table, out List<Dictionary<string, string>>? rows)) { _ = rows.RemoveAll(r => r.GetValueOrDefault(keyColumn) == key); }
    }

    public void Commit()
    {
        Commits++;
        OnCommit?.Invoke();
    }

    /// <summary>How many times it was let go of (a release that is inspected must let go of the MSI it opened).</summary>
    public int Disposals { get; private set; }

    public void Dispose() => Disposals++;
}

/// <summary>What <c>tools\PjPack</c> says about a release it has packed: the checks the design relies on, each failing when its fact is not so.</summary>
public sealed class PjReleaseInspectorTests : IDisposable
{
    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder: a shared parent was deleted by one class while another made its folder in it

    public PjReleaseInspectorTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>A release folder with a package as vpk makes it and a stand-in for the MSI.</summary>
    private string Release(string name, string? without = null, string? extra = null, bool setup = false, string? version = null)
    {
        version ??= CurrentVersion.Number;
        string folder = Path.Combine(_scratch, name);
        Directory.CreateDirectory(folder);
        using (ZipArchive zip = ZipFile.Open(Path.Combine(folder, PackFacts.PackageName(version)), ZipArchiveMode.Create))
        {
            foreach (string file in PackFacts.LayoutFiles.Append("Squirrel.exe").Where(f => f != without)) { Entry(zip, "lib/app/" + file.Replace('\\', '/'), "x"); }
            Entry(zip, "PuddleJumper.nuspec", $"<package><metadata><id>PuddleJumper</id><version>{version}</version><mainExe>PuddleJumper.App.exe</mainExe><rid>win-x64</rid><shortcutLocations>StartMenuRoot</shortcutLocations></metadata></package>");
            if (extra is not null) { Entry(zip, extra, "x"); }
        }
        File.WriteAllText(Path.Combine(folder, PackFacts.MsiName(version)), "an MSI");
        if (setup) { File.WriteAllText(Path.Combine(folder, PackFacts.SetupName), "a Setup"); }
        return folder;
    }

    private static void Entry(ZipArchive zip, string name, string text)
    {
        using StreamWriter writer = new(zip.CreateEntry(name).Open());
        writer.Write(text);
    }

    private static IReadOnlyList<string> Problems(string folder, FakeMsi msi, string? version = null) => ReleaseInspector.Inspect(folder, version ?? CurrentVersion.Number, FakeMsi.RepoArt, _ => msi).Problems;

    [Fact]
    public void TheReleaseAsVpkMakesItHasNoProblemAndTheReportSaysWhereItInstalls()
    {
        Inspection result = ReleaseInspector.Inspect(Release("good"), CurrentVersion.Number, FakeMsi.RepoArt, _ => FakeMsi.Real());
        Assert.Empty(result.Problems);
        Assert.Contains(result.Report, l => l.Contains("[ProgramFiles64Folder][ApplicationFolderName]", StringComparison.Ordinal) && l.Contains(@"C:\Program Files\PuddleJumper", StringComparison.Ordinal));
        Assert.Contains(@"  current\PuddleJumper.Elevated.exe", result.Report);   // the helper is beside the app, in the folder the app starts it from
        Assert.Contains(@"  current\snowflake\sgc-snowflake.exe", result.Report);   // and the proxy program where the setup looks for it
        Assert.Contains(result.Report, l => l.Contains("A newer MSI replaces an older one: yes", StringComparison.Ordinal));   // why the removal action has the condition it has
        Assert.Contains(result.Report, l => l.Contains("EstimatedSize = 11719 KB", StringComparison.Ordinal));   // the size Windows' list of apps shows (#49)
    }

    [Fact]
    public void LookingAtAReleaseLetsGoOfTheMsiItOpenedEvenWhenTheLookFails()
    {
        FakeMsi looked = FakeMsi.Real();
        _ = ReleaseInspector.Inspect(Release("let-go"), CurrentVersion.Number, FakeMsi.RepoArt, _ => looked);
        Assert.Equal(1, looked.Disposals);
        _ = Assert.Throws<InvalidOperationException>(() => ReleaseInspector.Inspect(Release("let-go-failed"), CurrentVersion.Number, FakeMsi.RepoArt, _ => new FailingMsi(looked)));
        Assert.Equal(2, looked.Disposals);   // a table that cannot be read ends the look, and the file is still let go of
    }

    /// <summary>An MSI whose tables cannot be read, as a damaged file's would not be; it lets go of the one it stands for.</summary>
    private sealed class FailingMsi(FakeMsi standsFor) : IMsiTables
    {
        public IReadOnlyList<string[]> Rows(string table, params string[] columns) => throw new InvalidOperationException("Windows Installer could not read the MSI's " + table + " table.");

        public byte[]? Binary(string name) => standsFor.Binary(name);

        public void Dispose() => standsFor.Dispose();
    }

    [Fact]
    public void AReleaseWithoutTheSizeInTheAppsListFailsThePack()
    {
        FakeMsi without = FakeMsi.Real().Without("Registry", "Registry", AppsListSize.RowKey);
        Assert.Contains(Problems(Release("nosize"), without), p => p.Contains("EstimatedSize", StringComparison.Ordinal) && p.Contains("no size", StringComparison.Ordinal));
    }

    [Fact]
    public void TheMsiPutsEachFileInTheFolderTheAppAndHelperNeedAndNamesTheLongNames()
    {
        IReadOnlyList<string> paths = ReleaseInspector.FilePaths(FakeMsi.Real());
        Assert.Contains(@"current\PuddleJumper.App.exe", paths);
        Assert.Contains(@"current\snowflake\LICENSE-snowflake.txt", paths);
        Assert.Contains("Update.exe", paths);
        Assert.Contains("Puddle Jumper.exe", paths);
    }

    [Fact]
    public void SetupExeAndAPortableZipAreProblemsBecauseTheyInstallWhereTheHelperRefuses()
    {
        Assert.Contains(Problems(Release("setup", setup: true), FakeMsi.Real()), p => p.Contains("Setup.exe", StringComparison.Ordinal) && p.Contains("never be published", StringComparison.Ordinal));
        string portable = Release("portable");
        File.WriteAllText(Path.Combine(portable, "PuddleJumper-win-Portable.zip"), "zip");
        Assert.Contains(Problems(portable, FakeMsi.Real()), p => p.Contains("Portable.zip", StringComparison.Ordinal));
    }

    [Fact]
    public void AnMsiThatIsNotPerMachineIsAProblem()
    {
        Assert.Contains(Problems(Release("peruser"), FakeMsi.Real().Without("Property", "Property", "ALLUSERS")), p => p.Contains("per-machine", StringComparison.Ordinal));
        Assert.Contains(Problems(Release("peruser2"), FakeMsi.Real().Set("Property", "Property", "ALLUSERS", "Value", "2")), p => p.Contains("per-machine", StringComparison.Ordinal));
    }

    [Fact]
    public void AnInstallFolderOutsideProgramFilesIsAProblem()
    {
        FakeMsi msi = FakeMsi.Real().Set("CustomAction", "Action", "SetQuietDefaultInstallFolder", "Target", "[LocalAppDataFolder][ApplicationFolderName]");
        Assert.Contains(Problems(Release("local"), msi), p => p.Contains("not Program Files", StringComparison.Ordinal));
    }

    [Fact]
    public void AnMsiThatNamesAnotherMainProgramIsAProblem()
    {
        FakeMsi other = FakeMsi.Real().Set("Property", "Property", "RustMainExeFileName", "Value", "PuddleJumper.Elevated.exe");
        Assert.Contains(Problems(Release("hook2"), other), p => p.Contains("PuddleJumper.Elevated.exe", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("SetInstallHookData")]
    [InlineData("InstallHookDeferred")]
    [InlineData("SetUninstallHookData")]
    [InlineData("UninstallHookDeferred")]
    public void AnMsiThatStillHasOneOfVpksHooksIsAProblemBecauseItStartsTheAppWithTheRightsAndEnvironmentOfWhoeverRunsTheInstaller(string hook)
    {
        // as vpk makes it (sgc-labs/PuddleJumper#57), and with the action in only one of the two tables
        Assert.Contains(Problems(Release("hook-" + hook), FakeMsi.AsVpkMakesIt()), p => p.Contains(hook + " is still in the MSI", StringComparison.Ordinal));
        FakeMsi onlyRow = FakeMsi.Real().Add("InstallExecuteSequence", ("Action", hook), ("Condition", "NOT REMOVE"), ("Sequence", "4010"));
        Assert.Contains(Problems(Release("hook-seq-" + hook), onlyRow), p => p.Contains(hook + " is still in the MSI", StringComparison.Ordinal));
        FakeMsi onlyAction = FakeMsi.Real().Add("CustomAction", ("Action", hook), ("Type", "1089"), ("Source", "RustDll"), ("Target", hook));
        Assert.Contains(Problems(Release("hook-act-" + hook), onlyAction), p => p.Contains(hook + " is still in the MSI", StringComparison.Ordinal));
    }

    [Fact]
    public void TheReleaseAsPjPackLeavesItHasNoneOfVpksHooksAndTheReportSaysSoAndSaysWhenVelopacksCleanUpRuns()
    {
        Inspection look = ReleaseInspector.Inspect(Release("nohooks"), CurrentVersion.Number, FakeMsi.RepoArt, _ => FakeMsi.Real());
        Assert.Empty(look.Problems);
        Assert.Contains(look.Report, l => l.Contains("hooks, which only start the app, are not in the MSI", StringComparison.Ordinal));
        Assert.Contains(look.Report, l => l.Contains("RustCleanup runs when: (REMOVE=\"ALL\")", StringComparison.Ordinal));   // reported, not judged: the virtual machine says whether an upgrade loses the support log
    }

    [Fact]
    public void TheReportSaysThatVpksStartOfTheAppAtFinishIsStillInTheMsiAndWhenItRunsAndDoesNotFailTheReleaseForIt()
    {
        // sgc-labs/PuddleJumper#57: the hooks are gone but the Finish button still starts the app from the installer's own process; that is reported (a decision for the owner), not judged
        Inspection look = ReleaseInspector.Inspect(Release("finish-launch"), CurrentVersion.Number, FakeMsi.RepoArt, _ => FakeMsi.Real());
        Assert.Empty(look.Problems);
        Assert.Contains(look.Report, l => l.Contains("RustLaunchApplication is in the MSI", StringComparison.Ordinal) && l.Contains("type 65", StringComparison.Ordinal)
            && l.Contains("ExitDialog/Finish (DoAction) when WIXUI_EXITDIALOGOPTIONALCHECKBOX = 1 and NOT Installed", StringComparison.Ordinal) && l.Contains("not run", StringComparison.Ordinal));
        Assert.DoesNotContain(look.Report, l => l.Contains("starts no copy", StringComparison.Ordinal));
        FakeMsi without = FakeMsi.Real().Without("CustomAction", "Action", "RustLaunchApplication").Without("ControlEvent", "Argument", "RustLaunchApplication");
        Assert.Contains(ReleaseInspector.Inspect(Release("finish-nolaunch"), CurrentVersion.Number, FakeMsi.RepoArt, _ => without).Report, l => l.Contains("is not in the MSI", StringComparison.Ordinal) && l.Contains("RustLaunchApplication", StringComparison.Ordinal));
    }

    [Fact]
    public void AnMsiWithAnotherUpgradeCodeIsAProblemBecauseTheAppFindsItsOwnPackageByThatCode()
    {
        FakeMsi msi = FakeMsi.Real().Set("Upgrade", "UpgradeCode", PackFacts.UpgradeCode, "UpgradeCode", "{00000000-0000-0000-0000-000000000000}");
        Assert.Contains(Problems(Release("upgcode"), msi), p => p.Contains("upgrade code", StringComparison.Ordinal) && p.Contains("Remove Puddle Jumper", StringComparison.Ordinal));
        Assert.DoesNotContain(Problems(Release("upgcode2"), FakeMsi.Real()), p => p.Contains("upgrade code", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ServiceInstall")]
    [InlineData("ServiceControl")]
    [InlineData("LockPermissions")]
    [InlineData("MsiLockPermissionsEx")]
    [InlineData("Environment")]
    public void AnMsiThatInstallsAServiceSetsPermissionsOrChangesTheEnvironmentIsAProblem(string table)
    {
        FakeMsi msi = FakeMsi.Real().Add(table, ("Anything", "x"));
        Assert.Contains(Problems(Release("table-" + table), msi), p => p.Contains(table, StringComparison.Ordinal));
    }

    [Fact]
    public void AStartWithWindowsEntryInTheMsiIsAProblemBecauseThatChoiceIsThePersons()
    {
        FakeMsi msi = FakeMsi.Real().Add("Registry", ("Root", "-1"), ("Key", @"Software\Microsoft\Windows\CurrentVersion\Run"));
        Assert.Contains(Problems(Release("run"), msi), p => p.Contains("start-with-Windows", StringComparison.Ordinal));
    }

    [Fact]
    public void AFileOutsideCurrentThatIsNotVelopacksOwnIsAProblem()
    {
        FakeMsi msi = FakeMsi.Real().Add("Component", ("Component", "cStray"), ("Directory_", "INSTALLFOLDER")).Add("File", ("Component_", "cStray"), ("FileName", "stray.dll"));
        Assert.Contains(Problems(Release("stray"), msi), p => p.Contains("stray.dll", StringComparison.Ordinal));
    }

    [Fact]
    public void AnMsiWithoutTheHelperOrTheProxyProgramInCurrentIsAProblem()
    {
        foreach (string name in new[] { "PuddleJumper.Elevated.exe", "PuddleJumper.Elevated.Helper.exe", "sgc-snowflake.exe" })
        {
            FakeMsi msi = FakeMsi.Real();
            string id = msi.Rows("File", "Component_", "FileName").Single(r => r[1].EndsWith(name, StringComparison.Ordinal))[0];
            _ = msi.Without("File", "Component_", id);
            Assert.Contains(Problems(Release("lost-" + name), msi), p => p.Contains(name, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void APackageMissingTheHelperTheUpdateProgramOrCarryingSymbolsIsAProblem()
    {
        Assert.Contains(Problems(Release("pkg1", without: "PuddleJumper.Elevated.exe"), FakeMsi.Real()), p => p.Contains("PuddleJumper.Elevated.exe", StringComparison.Ordinal));
        Assert.Contains(Problems(Release("pkg1b", without: "PuddleJumper.Elevated.Helper.exe"), FakeMsi.Real()), p => p.Contains("PuddleJumper.Elevated.Helper.exe", StringComparison.Ordinal));
        Assert.Contains(Problems(Release("pkg2", without: "Squirrel.exe"), FakeMsi.Real()), p => p.Contains("Update.exe", StringComparison.Ordinal));
        Assert.Contains(Problems(Release("pkg3", extra: "lib/app/PuddleJumper.App.pdb"), FakeMsi.Real()), p => p.Contains(".pdb", StringComparison.Ordinal));
    }

    [Fact]
    public void AReleaseThatIsAnotherVersionOrMissingItsFilesIsAProblem()
    {
        Assert.Contains(Problems(Release("version", version: "0.0.2"), FakeMsi.Real("0.0.2")), p => p.Contains("not in the release folder", StringComparison.Ordinal));
        Assert.Contains(Problems(Release("msiversion"), FakeMsi.Real("0.0.1")), p => p.Contains("MSI's version", StringComparison.Ordinal));
        string folder = Release("nomsi");
        File.Delete(Path.Combine(folder, PackFacts.MsiName(CurrentVersion.Number)));
        Assert.Contains(Problems(folder, FakeMsi.Real()), p => p.Contains(PackFacts.MsiName(CurrentVersion.Number), StringComparison.Ordinal));
        Assert.Contains(ReleaseInspector.Inspect(Path.Combine(_scratch, "not-there"), CurrentVersion.Number, FakeMsi.RepoArt, _ => FakeMsi.Real()).Problems, p => p.Contains("not there", StringComparison.Ordinal));
    }

    [Fact]
    public void TheInstallerHasItsVersionInItsNameAndNoUnversionedCopyIsLeft()
    {
        Assert.Equal("PuddleJumper-0.9.0-win.msi", PackFacts.MsiName("0.9.0"));   // #87: two downloads can be told apart
        string folder = Release("unversioned");
        Assert.Empty(Problems(folder, FakeMsi.Real()));
        File.WriteAllText(Path.Combine(folder, PackFacts.VpkMsiName), "vpk's MSI");
        Assert.Contains(Problems(folder, FakeMsi.Real()), p => p.StartsWith(PackFacts.VpkMsiName + " is here", StringComparison.Ordinal));
    }

    [Fact]
    public void TheReportSaysTheInstallersPagesCarryTheAppsOwnLook()
    {
        Inspection result = ReleaseInspector.Inspect(Release("look"), CurrentVersion.Number, FakeMsi.RepoArt, _ => FakeMsi.Real());
        Assert.Empty(result.Problems);
        Assert.Contains(result.Report, l => l.Contains(InstallerArt.DialogStream, StringComparison.Ordinal) && l.Contains("byte for byte as the repository has them", StringComparison.Ordinal));
    }

    [Fact]
    public void AnInstallerWithoutTheAppsPicturesOrWordsFailsThePack()
    {
        Assert.Contains(Problems(Release("nodialog"), FakeMsi.Real().WithBinary(InstallerArt.DialogStream, null)), p => p.Contains("no " + InstallerArt.DialogStream, StringComparison.Ordinal));
        byte[] other = [.. FakeMsi.RepoArt.Banner];
        other[^1] ^= 0xFF;   // one byte different: an old or default picture
        Assert.Contains(Problems(Release("oldbanner"), FakeMsi.Real().WithBinary(InstallerArt.BannerStream, other)), p => p.Contains(InstallerArt.BannerStream, StringComparison.Ordinal) && p.Contains("SHA-256", StringComparison.Ordinal));
        Assert.Contains(Problems(Release("nowelcome"), FakeMsi.Real().Without("Property", "Property", InstallerArt.WelcomeProperty)), p => p.Contains("no " + InstallerArt.WelcomeProperty, StringComparison.Ordinal));
        Assert.Contains(Problems(Release("oldend"), FakeMsi.Real().Set("Property", "Property", InstallerArt.ConclusionProperty, "Value", "Click Finish to exit the Setup Wizard.")), p => p.Contains(InstallerArt.ConclusionProperty, StringComparison.Ordinal));
    }

    [Fact]
    public void TheWordsMatchWhicheverLineEndsVpkWrites()
    {
        // vpk 1.2.161 keeps the file's CR LF and its last line end (read from a real pack); a later vpk or a checkout with LF must not fail a release whose words are the same
        InstallerArtFiles art = FakeMsi.RepoArt;
        Assert.Contains("\r\n", art.Welcome, StringComparison.Ordinal);   // .gitattributes: *.txt is CR LF
        FakeMsi lf = FakeMsi.Real().Set("Property", "Property", InstallerArt.WelcomeProperty, "Value", art.Welcome.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n'));
        Assert.Empty(InstallerArt.Problems(lf, art));
        FakeMsi oneWordLess = FakeMsi.Real().Set("Property", "Property", InstallerArt.WelcomeProperty, "Value", art.Welcome.Replace("help people", "help", StringComparison.Ordinal));
        Assert.NotEmpty(InstallerArt.Problems(oneWordLess, art));
    }
}

/// <summary>The installer's own pictures and words (#26): what Windows Installer can draw, and what they say.</summary>
public sealed class PjInstallerArtTests
{
    /// <summary>A BMP header and, unless <paramref name="cut"/>, all the pixel rows its size needs (each padded to four bytes).</summary>
    private static byte[] Bmp(int width, int height, short bits = 24, int compression = 0, bool cut = false)
    {
        byte[] b = new byte[54 + (cut ? 0 : ((width * 3 + 3) & ~3) * Math.Abs(height))];
        b[0] = (byte)'B';
        b[1] = (byte)'M';
        BitConverter.GetBytes(54).CopyTo(b, 10);   // the pixels start after the headers
        BitConverter.GetBytes(40).CopyTo(b, 14);   // BITMAPINFOHEADER
        BitConverter.GetBytes(width).CopyTo(b, 18);
        BitConverter.GetBytes(height).CopyTo(b, 22);
        BitConverter.GetBytes(bits).CopyTo(b, 28);
        BitConverter.GetBytes(compression).CopyTo(b, 30);
        return b;
    }

    [Theory]
    [InlineData("dialog")]
    [InlineData("banner")]
    public void TheInstallerArtsRingIsMarkSvgsOneBlueAndItsOnlyOrangeIsTheEngineGlow(string name)
    {
        // issue #80: the mark is copied from mark.svg into each picture; the ring is the one blue, with no gradient inside the mark's group
        XNamespace svgNs = "http://www.w3.org/2000/svg";
        XElement root = XDocument.Load(Repo.File($"assets/logo-pj/installer/{name}.svg")).Root!;
        XElement ring = root.Descendants(svgNs + "ellipse").Single(e => (string?)e.Attribute("id") == "ring");
        Assert.Equal("#338CED", (string)ring.Attribute("stroke")!);
        XElement markGroup = ring.Parent!;
        Assert.DoesNotContain(markGroup.Descendants(), e => ((string?)e.Attribute("fill") ?? string.Empty).StartsWith("url(", StringComparison.Ordinal)
            || ((string?)e.Attribute("stroke") ?? string.Empty).StartsWith("url(", StringComparison.Ordinal));
        XElement[] orange = [.. markGroup.Descendants().Where(e => string.Equals((string?)e.Attribute("fill"), "#E76624", StringComparison.OrdinalIgnoreCase)
            || string.Equals((string?)e.Attribute("stroke"), "#E76624", StringComparison.OrdinalIgnoreCase))];
        Assert.Single(orange);   // the engine glow's path
        Assert.Equal("M-44 -6 L-49 -5 Q-52 0 -49 5 L-44 6 Z", (string)orange[0].Attribute("d")!);
        // and the mark in the svg is mark.svg's own: its ring ellipse and the ship's paths are the same text
        XElement mark = XDocument.Load(Repo.File("assets/logo-pj/mark.svg")).Root!;
        Assert.Equal(mark.Descendants(svgNs + "path").Select(e => (string)e.Attribute("d")!), markGroup.Descendants(svgNs + "path").Select(e => (string)e.Attribute("d")!));
        Assert.Equal(mark.Descendants(svgNs + "ellipse").Select(e => e.ToString(SaveOptions.DisableFormatting)), markGroup.Descendants(svgNs + "ellipse").Select(e => e.ToString(SaveOptions.DisableFormatting)));
    }

    [Fact]
    public void TheDialogPicturesRingIsTheSameBlueAllRoundItsWall()
    {
        // the 24-bit BMP itself, not its source: twelve points round the middle of the ring's wall (the mark sits at translate(16.5, 49) scale(.5)) are all #338CED
        byte[] bmp = FakeMsi.RepoArt.Dialog;
        int width = BitConverter.ToInt32(bmp, 18);
        int height = BitConverter.ToInt32(bmp, 22);
        int start = BitConverter.ToInt32(bmp, 10);
        int stride = ((width * 3) + 3) & ~3;
        Assert.True(height > 0);   // stored bottom row first
        double turn = Math.PI / 4;
        for (int k = 0; k < 12; k++)
        {
            double t = k * Math.PI / 6;
            double lx = 50 * Math.Cos(t), ly = 20 * Math.Sin(t);
            double gx = 80 + (lx * Math.Cos(turn)) - (ly * Math.Sin(turn));
            double gy = 154 + (lx * Math.Sin(turn)) + (ly * Math.Cos(turn));
            int x = (int)Math.Round(16.5 + (gx * 0.5)), y = (int)Math.Round(49 + (gy * 0.5));
            int i = start + ((height - 1 - y) * stride) + (x * 3);   // blue, green, red
            int off = Math.Abs(bmp[i + 2] - 0x33) + Math.Abs(bmp[i + 1] - 0x8C) + Math.Abs(bmp[i] - 0xED);
            Assert.True(off <= 36, $"the ring at ({x},{y}) is #{bmp[i + 2]:X2}{bmp[i + 1]:X2}{bmp[i]:X2}, not the one blue #338CED");
        }
    }

    [Fact]
    public void TheRepositorysPicturesAreTheKindAndSizeWindowsInstallerDraws()
    {
        InstallerArtFiles art = FakeMsi.RepoArt;
        Assert.Null(InstallerArt.PictureProblem("dialog", art.Dialog, InstallerArt.Width, InstallerArt.DialogHeight));
        Assert.Null(InstallerArt.PictureProblem("banner", art.Banner, InstallerArt.Width, InstallerArt.BannerHeight));
    }

    [Fact]
    public void APictureOfAnotherSizeOrKindIsRefused()
    {
        Assert.Null(InstallerArt.PictureProblem("p", Bmp(493, 312), 493, 312));
        Assert.Null(InstallerArt.PictureProblem("p", Bmp(493, -312), 493, 312));   // stored top row first: the same size
        Assert.Contains("stretch", InstallerArt.PictureProblem("p", Bmp(494, 312), 493, 312), StringComparison.Ordinal);
        Assert.Contains("stretch", InstallerArt.PictureProblem("p", Bmp(493, 58), 493, 312), StringComparison.Ordinal);
        Assert.Contains("24-bit", InstallerArt.PictureProblem("p", Bmp(493, 312, bits: 32), 493, 312), StringComparison.Ordinal);
        Assert.Contains("24-bit", InstallerArt.PictureProblem("p", Bmp(493, 312, compression: 1), 493, 312), StringComparison.Ordinal);
        Assert.Contains("not a BMP", InstallerArt.PictureProblem("p", [0x89, (byte)'P', (byte)'N', (byte)'G'], 493, 312), StringComparison.Ordinal);
        byte[] oldHeader = Bmp(493, 312);
        BitConverter.GetBytes(12).CopyTo(oldHeader, 14);   // an OS/2 header: its sizes are not where this reads them
        Assert.Contains("not a BMP", InstallerArt.PictureProblem("p", oldHeader, 493, 312), StringComparison.Ordinal);
        Assert.Contains("cut short", InstallerArt.PictureProblem("p", Bmp(493, 312, cut: true), 493, 312), StringComparison.Ordinal);   // a run stopped half way
        byte[] shortByARow = Bmp(493, 312);
        Assert.Contains("cut short", InstallerArt.PictureProblem("p", shortByARow.AsSpan(0, shortByARow.Length - 1), 493, 312), StringComparison.Ordinal);
        Assert.Contains("stretch", InstallerArt.PictureProblem("p", Bmp(493, int.MinValue, cut: true), 493, 312), StringComparison.Ordinal);   // said, not thrown
    }

    [Theory]
    [InlineData("<b>bold</b>")]
    [InlineData("this & that")]
    [InlineData("say \"hi\"")]
    [InlineData("[ProductName]")]
    [InlineData("{\\b}")]
    [InlineData("  ")]
    [InlineData("Hello $(env.USERNAME)")]   // WiX would put the packer's name in the MSI
    [InlineData("!(loc.Something)")]
    public void WordsVpkOrWindowsInstallerWouldReadAsMarkupAreRefused(string text) => Assert.NotNull(InstallerArt.TextProblem("t", text));

    [Fact]
    public void TheFirstAndLastPagesSayOnlyWhatTheAppDoes()
    {
        InstallerArtFiles art = FakeMsi.RepoArt;
        Assert.Null(InstallerArt.TextProblem("welcome", art.Welcome));
        Assert.Null(InstallerArt.TextProblem("conclusion", art.Conclusion));
        // what it is, as the readme says it, and how to leave without installing anything (naming no Next: DESIGN_SYSTEM section 10, #120)
        Assert.StartsWith("Puddle Jumper lets this PC help people in countries that block the open internet.", art.Welcome, StringComparison.Ordinal);
        Assert.Contains("Cancel leaves without installing anything.", art.Welcome, StringComparison.Ordinal);
        // issue 12: the question a beginner has about the first page, whether the people who connect can reach this PC's files, is answered here in the very sentence Set up gives (one source, so the two cannot drift)
        Assert.Contains(PuddleJumper.App.SharingNotice.NoFiles, art.Welcome, StringComparison.Ordinal);
        Assert.Contains(PuddleJumper.App.SharingNotice.NoFiles, PuddleJumper.App.SetupNotice.LineWho, StringComparison.Ordinal);
        Assert.DoesNotContain("safely", art.Welcome, StringComparison.OrdinalIgnoreCase);   // a claim the code does not make
        // The last page shows after an update too (vpk's condition is "NOT Installed", and the new version is not yet installed then), when sharing may
        // already run and the main button is not Set up: so it says only what is true either way, and names no button.
        Assert.Equal("Open Puddle Jumper to see whether this PC is helping people, and what to do if it is not.", InstallerArt.Words(art.Conclusion));
        Assert.DoesNotContain("Nothing is shared", art.Conclusion, StringComparison.Ordinal);
        foreach (string banned in new[] { "proxy", "service", "Snowflake", "Tor", "Stargate", "Wizard" })
        {
            Assert.DoesNotContain(banned, art.Welcome + art.Conclusion, StringComparison.Ordinal);
        }
    }
}

/// <summary>The version the repository is built as (the three numbers of <c>Directory.Build.props</c>): the one place the installer tests read it from.</summary>
internal static class CurrentVersion
{
    public static string Number { get; } = PackPlan.VersionFromProps(File.ReadAllText(Repo.File("Directory.Build.props"))) ?? throw new InvalidOperationException("Directory.Build.props has no version.");
}
