// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>What <c>tools\PjPack</c> checks before it builds, and the commands it gives .NET's command line.</summary>
public sealed class PjPackPlanTests : IDisposable
{
    private readonly string _scratch = Path.Join(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder: a shared parent was deleted by one class while another made its folder in it

    public PjPackPlanTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private PackRequest Request(string name = "good", string? version = null)
    {
        string publish = Path.Join(_scratch, name, "publish");
        FakeLayout.Publish(publish);
        return new PackRequest(version ?? CurrentVersion.Number, publish, Path.Join(_scratch, name, "releases"), Path.Join(_scratch, name, "work"), Repo.Root);
    }

    [Fact]
    public void AFullLayoutPassesRuntimeChecksAndMayHoldCountryLists()
    {
        PackRequest request = Request();
        Assert.Empty(PackPlan.Problems(request));
        Assert.Empty(PackPlan.RuntimeLayoutProblems(request.PublishDir));
        // Tor's country lists are allowed beside the proxy program, not required
        foreach (string list in PackFacts.CountryListFiles) { File.WriteAllText(Path.Join(request.PublishDir, list), "a list"); }
        Assert.Empty(PackPlan.Problems(request));
    }

    [Fact]
    public void AWorkFolderThatHoldsTheRepositoryIsRefused()
    {
        PackRequest request = Request("work-holds-repo");
        foreach (string work in new[] { Repo.Root, Path.GetDirectoryName(Repo.Root)! })
        {
            // the pack deletes its work folder, all of it
            Assert.Contains("The work folder must not be the repository or a folder that holds it: it is emptied before the pack.",
                PackPlan.Problems(new PackRequest(request.Version, request.PublishDir, request.OutputDir, work, Repo.Root)));
        }
    }

    [Fact]
    public void AWorkFolderWithSomeoneElsesFilesIsRefused()
    {
        PackRequest request = Request("work-not-ours");
        Directory.CreateDirectory(request.WorkDir);
        File.WriteAllText(Path.Join(request.WorkDir, "letter.txt"), "someone's");
        Assert.StartsWith("The work folder holds files this program did not make", Assert.Single(PackPlan.Problems(request)), StringComparison.Ordinal);
        Assert.Equal(PackPlan.Problems(request)[0], PackPlan.WorkDirProblem(request));   // what inspect refuses too, before it empties the read-back folder
        File.WriteAllText(Path.Join(request.WorkDir, PackPlan.WorkMarker), "ours");
        Assert.Empty(PackPlan.Problems(request));
        Assert.Null(PackPlan.WorkDirProblem(request));
    }

    [Fact]
    public void ThePublishFolderCanBeLookedAtAgainOnItsOwn()
    {
        PackRequest request = Request("looked-at-again");
        Directory.CreateDirectory(request.OutputDir);
        File.WriteAllText(Path.Join(request.OutputDir, "something"), "made by the build");   // no matter of the publish folder's
        Assert.Empty(PackPlan.PublishProblems(request));
        File.WriteAllText(Path.Join(request.PublishDir, "left.pdb"), "symbols");
        Assert.NotEmpty(PackPlan.PublishProblems(request));
    }

    [Fact]
    public void ALibraryWithAnotherFileVersionIsNotPacked()
    {
        const string packed = "99.0.0";
        PackRequest request = Request("other-file-version", packed);
        string library = typeof(PuddleJumper.App.AboutWindow).Assembly.Location;
        File.Copy(library, Path.Join(request.PublishDir, "Sgc.Core.dll"), overwrite: true);
        Assert.Contains($"Sgc.Core.dll has the file version {CurrentVersion.Number}.0, not {packed}.0: publish again.", PackPlan.PublishProblems(request));
    }

    [Theory]
    [InlineData(@"snowflake\sgc-snowflake.exe")]
    [InlineData(PackFacts.HelperProgram)]
    [InlineData("extra.exe")]
    public void AProgramWithoutOurVersionInformationIsNotPacked(string file)
    {
        PackRequest request = Request("no-version-" + Path.GetFileNameWithoutExtension(file));
        File.WriteAllText(Path.Join(request.PublishDir, file), "a program with no version information");
        string noVersion = $"{file} has no version information of ours ({PackFacts.Authors}, {PackFacts.Title}, a description and a version): build it with them (#99).";
        // a program that is not part of the layout is refused for that as well
        string[] expected = file == "extra.exe" ? [FakeLayout.Stray(file), noVersion] : [noVersion];
        Assert.Equal(expected, PackPlan.Problems(request));

        File.Copy(Path.Combine(Path.GetDirectoryName(typeof(PjPackPlanTests).Assembly.Location)!, "xunit.core.dll"), Path.Join(request.PublishDir, file), overwrite: true);   // someone else's version information
        Assert.Equal(expected.Length, PackPlan.Problems(request).Count);
    }

    // ---- the shared .NET beside the two programs ----

    [Theory]
    [InlineData("framework")]
    [InlineData("frameworks")]
    public void AFrameworkDependentPublishIsRefused(string shape)
    {
        PackRequest request = Request("framework-dependent-" + shape);
        string settings = PackFacts.DotNetPrograms[1] + ".runtimeconfig.json";
        File.WriteAllText(Path.Join(request.PublishDir, settings), FakeLayout.FrameworkDependentSettings(shape == "frameworks"));
        Assert.Equal(
            [
                $"{settings} does not name the .NET included beside the program (includedFrameworks, Microsoft.NETCore.App): publish self-contained, with the command in docs\\packaging-puddle-jumper.md.",
                $"{settings} asks for a .NET installed on the PC (framework or frameworks): the program would load .NET from wherever the PC says. Publish self-contained, with the command in docs\\packaging-puddle-jumper.md.",
            ], PackPlan.Problems(request));
    }

    [Theory]
    [InlineData("true")]
    [InlineData("\"false\"")]
    [InlineData(null)]
    public void RuntimeSettingsThatLeaveStartupHooksOnAreRefused(string? value)
    {
        PackRequest request = Request("hooks-" + (value?.Trim('"') ?? "unset") + (value?.StartsWith('"') == true ? "-text" : string.Empty));
        string settings = PackFacts.DotNetPrograms[0] + ".runtimeconfig.json";
        File.WriteAllText(Path.Join(request.PublishDir, settings), FakeLayout.SelfContainedSettings(value));
        Assert.Equal(
            $"{settings} does not turn startup hooks off (System.StartupHookProvider.IsSupported false): DOTNET_STARTUP_HOOKS could load a library into the program before its own code.",
            Assert.Single(PackPlan.Problems(request)));
    }

    [Fact]
    public void UnreadableRuntimeSettingsOrDepsAreRefused()
    {
        PackRequest request = Request("not-json");
        string settings = PackFacts.DotNetPrograms[0] + ".runtimeconfig.json", list = PackFacts.DotNetPrograms[1] + ".deps.json";
        File.WriteAllText(Path.Join(request.PublishDir, settings), "{ not json");
        File.WriteAllText(Path.Join(request.PublishDir, list), "{}");
        IReadOnlyList<string> problems = PackPlan.Problems(request);
        Assert.Equal(2, problems.Count);
        Assert.StartsWith(settings + " is not a runtime settings file .NET can read: ", problems[0], StringComparison.Ordinal);
        Assert.Equal(list + " is not a dependency list .NET can read: it has no targets.", problems[1]);
        File.WriteAllText(Path.Join(request.PublishDir, settings), "{}");
        Assert.Contains(settings + " has no runtimeOptions: it is not the runtime settings a release publish writes.", PackPlan.Problems(request));
    }

    [Fact]
    public void AMissingRuntimeFileIsSaidOnceAndRefused()
    {
        PackRequest request = Request("no-coreclr");
        File.Delete(Path.Join(request.PublishDir, "coreclr.dll"));
        // once, though both dependency lists name it too
        Assert.Equal("The publish folder has no coreclr.dll.", Assert.Single(PackPlan.Problems(request)));
    }

    [Fact]
    public void AFileTheDepsListNamesButLacksIsRefused()
    {
        PackRequest request = Request("named-missing");
        string list = PackFacts.DotNetPrograms[0] + ".deps.json";
        File.WriteAllText(Path.Join(request.PublishDir, list), FakeLayout.DependencyList(PackFacts.DotNetPrograms[0], "System.Runtime.dll", "Microsoft.Win32.Primitives.dll"));
        Assert.Equal(
            $"{list} names files the publish folder does not have, which the program would look for elsewhere: Microsoft.Win32.Primitives.dll, System.Runtime.dll. Publish again into an emptied folder.",
            Assert.Single(PackPlan.Problems(request)));
        // a long list is cut short
        File.WriteAllText(Path.Join(request.PublishDir, list), FakeLayout.DependencyList(PackFacts.DotNetPrograms[0], [.. Enumerable.Range(10, 15).Select(n => $"Lib{n}.dll")]));
        Assert.EndsWith(": Lib10.dll, Lib11.dll, Lib12.dll, Lib13.dll, Lib14.dll, Lib15.dll, Lib16.dll, Lib17.dll, Lib18.dll, Lib19.dll and 5 more. Publish again into an emptied folder.", Assert.Single(PackPlan.Problems(request)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A resources file a dependency list names is where the .NET host looks for it: in its culture's folder beside the program, the last folder of its path
    /// in the list (hostpolicy's deps_entry_t::to_dir_path), so that folder and file belong, and the file missing from it is said with its folder.
    /// </summary>
    [Fact]
    public void AResourcesFileBelongsInItsCultureFolder()
    {
        Assert.Equal(Path.Join("de", "PresentationCore.resources.dll"), PackPlan.InCultureFolder("lib/net11.0/de/PresentationCore.resources.dll"));
        Assert.Equal("Loose.resources.dll", PackPlan.InCultureFolder("Loose.resources.dll"));

        PackRequest request = Request("resources");
        string list = PackFacts.DotNetPrograms[0] + ".deps.json";
        File.WriteAllText(Path.Join(request.PublishDir, list), FakeLayout.DependencyList(PackFacts.DotNetPrograms[0])
            .Replace("\"native\": {", "\"resources\": { \"lib/net11.0/de/PresentationCore.resources.dll\": { \"locale\": \"de\" } }, \"native\": {", StringComparison.Ordinal));
        Assert.Equal(
            $"{list} names files the publish folder does not have, which the program would look for elsewhere: {Path.Combine("de", "PresentationCore.resources.dll")}. Publish again into an emptied folder.",
            Assert.Single(PackPlan.Problems(request)));
        string resources = Path.Join(request.PublishDir, "de", "PresentationCore.resources.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(resources)!);
        File.WriteAllText(resources, "German");
        Assert.Empty(PackPlan.Problems(request));
        // flat beside the program instead, it is not where the host looks, and is left over
        File.Move(resources, Path.Join(request.PublishDir, "PresentationCore.resources.dll"));
        Assert.Contains(FakeLayout.Stray("PresentationCore.resources.dll"), PackPlan.Problems(request));
    }

    [Theory]
    [InlineData("PuddleJumper.App.Old.dll", "PuddleJumper.App.Old.dll")]
    [InlineData("old.runtimeconfig.json", "old.runtimeconfig.json")]
    [InlineData(@"snowflake\tor.exe.old", @"snowflake\tor.exe.old")]
    [InlineData(@"de\PresentationCore.resources.dll", "de")]
    [InlineData(@"snowflake\data\state.json", @"snowflake\data")]
    public void ALeftoverFileOrFolderIsRefused(string file, string said)
    {
        PackRequest request = Request("stray-" + Path.GetFileName(file));
        string path = Path.Join(request.PublishDir, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "left from an earlier publish");
        Assert.Equal(FakeLayout.Stray(said), Assert.Single(PackPlan.Problems(request)));
    }

    [Fact]
    public void TheCrashDumpProgramIsRefusedAndSaysWhatItIs()
    {
        PackRequest request = Request("createdump");
        File.Copy(typeof(PuddleJumper.App.AboutWindow).Assembly.Location, Path.Join(request.PublishDir, PackFacts.CreateDumpExe));
        IReadOnlyList<string> problems = PackPlan.Problems(request);
        Assert.Contains($"{PackFacts.CreateDumpExe} must not be in the layout: it is {PackFacts.CreateDumpIs}.", problems);
        Assert.Contains("crash dump", PackFacts.CreateDumpIs, StringComparison.Ordinal);
        Assert.Contains("Release.Publish.props", PackFacts.CreateDumpIs, StringComparison.Ordinal);
        Assert.Contains(FakeLayout.Stray(PackFacts.CreateDumpExe), problems);   // and no dependency list names it
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void OnlyTheHelperExeIsRenamedOtherFilesKeepTheirName()
    {
        // Launcher.targets renames only <helper>.exe to <helper>.Helper.exe; its .dll, .deps.json and .runtimeconfig.json keep the project's name
        string launcher = File.ReadAllText(Repo.LibraryFile("src/Sgc.Launcher/Launcher.targets"));
        Assert.Contains("DestinationFiles=\"$(SgcHelperStage)$(SgcHelperName).Helper.exe\"", launcher, StringComparison.Ordinal);
        Assert.Equal(PackFacts.HelperExe, PackFacts.DotNetPrograms[1] + ".exe");
        Assert.Equal(PackFacts.HelperProgram, PackFacts.DotNetPrograms[1] + ".Helper.exe");
        Assert.Equal(PackFacts.MainExe, PackFacts.DotNetPrograms[0] + ".exe");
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
            File.Delete(Path.Join(request.PublishDir, file));
            Assert.Contains(PackPlan.Problems(request), p => p.Contains(file, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("PuddleJumper.App.pdb")]
    [InlineData("Update.exe")]
    [InlineData("Squirrel.exe")]
    [InlineData("tool.ps1")]
    [InlineData("tool.vbs")]
    public void SymbolsScriptsAndInstallerProgramsAreNotInTheLayout(string name)
    {
        PackRequest request = Request("forbidden-" + name);
        File.WriteAllText(Path.Join(request.PublishDir, name), "x");
        Assert.Contains(PackPlan.Problems(request), p => p.Contains(name, StringComparison.Ordinal));
    }

    [Fact]
    public void ALinkInTheLayoutIsRefused()
    {
        PackRequest request = Request("link");
        string target = Path.Join(_scratch, "link-target");
        Directory.CreateDirectory(target);
        string link = Path.Join(request.PublishDir, "snowflake", "junction");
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
        File.WriteAllText(Path.Join(request.OutputDir, "PuddleJumper-0.8.0-full.nupkg"), "an older release");
        Assert.Contains(PackPlan.Problems(request), p => p.Contains("not empty", StringComparison.Ordinal));
    }

    [Fact]
    public void AMissingPublishFolderIsSaidPlainly()
    {
        PackRequest request = Request("no-publish") with { PublishDir = Path.Join(_scratch, "nothing-here") };
        Assert.Contains(PackPlan.Problems(request), p => p.Contains("publish folder is not there", StringComparison.Ordinal));
    }

    [Fact]
    public void TheWorkFolderMustBeApartFromTheOthers()
    {
        PackRequest request = Request("work-apart");
        Assert.Contains(PackPlan.Problems(request with { WorkDir = request.OutputDir }), p => p.Contains("work folder", StringComparison.Ordinal));
        Assert.Contains(PackPlan.Problems(request with { WorkDir = Path.Join(request.PublishDir, "work") }), p => p.Contains("work folder", StringComparison.Ordinal));
        Assert.Contains(PackPlan.Problems(request with { WorkDir = Path.GetDirectoryName(request.PublishDir)! }), p => p.Contains("work folder", StringComparison.Ordinal));
        Assert.DoesNotContain(PackPlan.Problems(request), p => p.Contains("work folder", StringComparison.Ordinal));
    }

    [Fact]
    public void MsiThenSetupWindowThenSetupCarryingBothAtTheVersion()
    {
        PackRequest request = Request("steps", "0.9.0");
        IReadOnlyList<PackStep> steps = PackPlan.Steps(request);
        Assert.Equal(3, steps.Count);
        static string Value(IReadOnlyList<string> args, string option) => args[args.ToList().IndexOf(option) + 1];
        static string Property(IReadOnlyList<string> args, string name) => args.Single(a => a.StartsWith("-p:" + name + "=", StringComparison.Ordinal))[(name.Length + 4)..];

        IReadOnlyList<string> msi = steps[0].Arguments, window = steps[1].Arguments, setup = steps[2].Arguments;
        Assert.Equal(["build", Path.Join(Repo.Root, PackFacts.PackageProject)], msi.Take(2));
        Assert.Equal("0.9.0", Property(msi, "PjVersion"));
        Assert.Equal(request.PublishDir, Property(msi, "PjPublish"));
        Assert.Equal(PackPlan.MsiDir(request), Value(msi, "-o"));

        Assert.Equal(["publish", Path.Join(Repo.Root, PackFacts.SetupWindowProject)], window.Take(2));
        Assert.Equal("0.9.0", Property(window, "PjVersion"));
        Assert.Equal("true", Property(window, "ReleasePublish"));   // published for an installer: no symbols (Directory.Build.props)
        Assert.Equal("net48", Value(window, "-f"));   // the .NET Framework 4.8 build, which Windows has built in, so the setup program carries no .NET
        Assert.Equal(PackPlan.SetupWindowDir(request), Value(window, "-o"));

        Assert.Equal(["build", Path.Join(Repo.Root, PackFacts.BundleProject)], setup.Take(2));
        Assert.Equal("0.9.0", Property(setup, "PjVersion"));
        Assert.Equal(Path.Join(PackPlan.MsiDir(request), PackFacts.MsiName("0.9.0")), Property(setup, "PjMsi"));   // the MSI the first step made
        Assert.Equal(PackPlan.SetupWindowDir(request), Property(setup, "PjSetup"));   // the window the second step made
        Assert.Equal(PackPlan.BundleDir(request), Value(setup, "-o"));

        foreach (IReadOnlyList<string> args in new[] { msi, window, setup })
        {
            Assert.Equal("Release", Value(args, "-c"));
            Assert.DoesNotContain(args, a => a.Contains("sign", StringComparison.OrdinalIgnoreCase));   // signing is #98's, with its own approvals
        }
        // the two WiX projects build from nothing, with their intermediate files in the work folder: their own obj once gave back an earlier pack's MSI
        foreach ((IReadOnlyList<string> args, string project) in new[] { (msi, "msi"), (setup, "setup") })
        {
            Assert.Contains("--no-incremental", args);
            Assert.Equal(PackPlan.IntermediateDir(request, project), Property(args, "BaseIntermediateOutputPath"));
        }
        foreach (IReadOnlyList<string> args in new[] { msi, window }) { Assert.Equal("true", Property(args, "RestoreLockedMode")); }   // the two that take packages
        Assert.NotEqual(PackPlan.IntermediateDir(request, "msi"), PackPlan.IntermediateDir(request, "setup"));
        Assert.Equal(Path.DirectorySeparatorChar, PackPlan.IntermediateDir(request, "msi")[^1]);   // MSBuild wants the folder to end in its separator
        foreach (string folder in new[] { PackPlan.MsiDir(request), PackPlan.SetupWindowDir(request), PackPlan.BundleDir(request), PackPlan.ReadBackDir(request), PackPlan.IntermediateDir(request, "msi") })
        {
            Assert.StartsWith(request.WorkDir + Path.DirectorySeparatorChar, folder, StringComparison.Ordinal);
        }
    }

    /// <summary>The setup window is built as the version it is given, and the shared libraries it is built with keep theirs.</summary>
    [Fact]
    public void TheVersionGivenReachesTheSetupWindowAlone()
    {
        static string Version(string project, params string[] extra)
        {
            DotnetResult r = Dotnet.Run(["msbuild", project, "-getProperty:Version", "-p:TargetFramework=net48", .. extra]);
            Assert.True(r.ExitCode == 0, r.Output);
            return r.Output.Trim();
        }
        string window = Repo.File(PackFacts.SetupWindowProject), library = Repo.LibraryFile("src/Sgc.Setup/Sgc.Setup.csproj");
        Assert.Equal("9.8.7", Version(window, "-p:PjVersion=9.8.7"));
        Assert.True(PackPlan.BuiltAs(Version(window), CurrentVersion.Number));
        Assert.Equal(Version(library), Version(library, "-p:PjVersion=9.8.7"));
    }

    [Fact]
    public void TheNamesTheStepsUseAreTheOnesTheProjectsMake()
    {
        string package = File.ReadAllText(Repo.File("installer/PuddleJumper.Package.wixproj")), bundle = File.ReadAllText(Repo.File("installer/PuddleJumper.Bundle.wixproj"));
        Assert.Contains("<OutputName>PuddleJumper-$(PjVersion)</OutputName>", package, StringComparison.Ordinal);
        Assert.Equal("PuddleJumper-0.9.0.msi", PackFacts.MsiName("0.9.0"));
        Assert.Contains("<OutputName>PuddleJumperSetup-$(PjVersion)</OutputName>", bundle, StringComparison.Ordinal);
        Assert.Equal("PuddleJumperSetup-0.9.0.exe", PackFacts.SetupName("0.9.0"));
        foreach (string project in new[] { package, bundle }) { Assert.Contains($"Sdk=\"WixToolset.Sdk/{PackFacts.WixVersion}\"", project, StringComparison.Ordinal); }
        Assert.Contains("$(PjVersion)", package, StringComparison.Ordinal);
        Assert.Contains("$(PjPublish)", package, StringComparison.Ordinal);
        Assert.Contains("$(PjMsi)", bundle, StringComparison.Ordinal);
        Assert.Contains("$(PjSetup)", bundle, StringComparison.Ordinal);
    }

    /// <summary>WiX's extension is taken only as the lock file has it: the version the project names, by its hash, whatever PC packs.</summary>
    [Fact]
    public void TheMsisPackageIsLockedByItsHash()
    {
        XElement project = XDocument.Load(Repo.File(PackFacts.PackageProject)).Root!;
        const string Name = "packages.PuddleJumper.Package.lock.json";
        Assert.Equal("$(MSBuildProjectDirectory)\\" + Name, project.Descendants("NuGetLockFilePath").Single().Value);
        Assert.Equal("true", project.Descendants("RestorePackagesWithLockFile").Single().Value);
        using JsonDocument locked = JsonDocument.Parse(File.ReadAllText(Repo.File("installer/" + Name)));
        JsonProperty[] packages = [.. locked.RootElement.GetProperty("dependencies").EnumerateObject().SelectMany(t => t.Value.EnumerateObject())];
        Assert.All(packages, p => Assert.NotEmpty(p.Value.GetProperty("contentHash").GetString()!));
        XElement[] named = [.. project.Descendants("PackageReference")];
        Assert.Equal(named.Select(p => (string)p.Attribute("Include")! + " " + (string)p.Attribute("Version")!), packages.Where(p => p.Value.GetProperty("type").GetString() == "Direct").Select(p => p.Name + " " + p.Value.GetProperty("resolved").GetString()));
        Assert.NotEmpty(named);
        Assert.Empty(XDocument.Load(Repo.File(PackFacts.BundleProject)).Descendants("PackageReference"));   // one that is added needs a lock file too
    }

    /// <summary>No package source, mapping or fallback folder of the PC's own is used: the first thing each part of the file does is to clear them.</summary>
    [Fact]
    public void PackagesComeFromNuGetOrgAlone()
    {
        XElement config = XDocument.Load(Repo.File("nuget.config")).Root!;
        foreach (string part in new[] { "packageSources", "disabledPackageSources", "packageSourceMapping", "fallbackPackageFolders" }) { Assert.Equal("clear", config.Element(part)!.Elements().First().Name.LocalName); }
        Assert.Equal("https://api.nuget.org/v3/index.json", (string?)Assert.Single(config.Descendants("add")).Attribute("value"));
    }

    [Fact]
    public void TheCodesAreTheOnesTheInstallerSourcesCarry()
    {
        string package = File.ReadAllText(Repo.File("installer/Package.wxs")), bundle = File.ReadAllText(Repo.File("installer/Bundle.wxs"));
        Assert.Contains($"UpgradeCode=\"{PackFacts.MsiUpgradeCode}\"", package, StringComparison.Ordinal);
        Assert.Contains($"UpgradeCode=\"{PackFacts.BundleUpgradeCode}\"", bundle, StringComparison.Ordinal);
        Assert.Equal(PackFacts.BundleUpgradeCode, PuddleJumper.App.AppUninstall.BundleUpgradeCode);   // the app's own removal finds the setup by it
        Assert.Contains($"<Upgrade Id=\"{PackFacts.BetaUpgradeCode}\">", package, StringComparison.Ordinal);   // the MSI replaces the beta (docs\decisions.md)
        Assert.DoesNotContain(PackFacts.BetaUpgradeCode, bundle, StringComparison.OrdinalIgnoreCase);   // the setup program is never related to the beta's
        Assert.Contains(PackFacts.BetaUpgradeCode, File.ReadAllText(Repo.File("docs/decisions.md")), StringComparison.Ordinal);
        Assert.Contains($"\"{UninstallRemoval.ActionTarget}\"", package, StringComparison.Ordinal);
        Assert.Contains($"Id=\"{UninstallRemoval.ActionName}\"", package, StringComparison.Ordinal);
        Assert.Contains($"Id=\"{InstallReady.ActionName}\" FileRef=\"HelperExe\" ExeCommand=\"{InstallReady.ActionTarget}\" Execute=\"commit\" Impersonate=\"no\" Return=\"ignore\"", package, StringComparison.Ordinal);
        Assert.StartsWith(InstallReady.ActionTarget.Split(' ')[0], Sgc.Core.ElevatedInstallJob.Argument, StringComparison.Ordinal);   // the word the helper knows
    }

    [Fact]
    public void TheEngineRefusesAnOlderWindows()
    {
        // before the setup window is started: the 0.9.0 setup, which refused from that window, then crashed on Windows 7
        XElement bundle = XDocument.Load(Repo.File("installer/Bundle.wxs")).Root!.Element(XName.Get("Bundle", "http://wixtoolset.org/schemas/v4/wxs"))!;
        Assert.Equal($"WindowsBuildNumber >= {Sgc.Setup.WindowsUpdates.FirstSupportedBuild}", (string?)bundle.Attribute("Condition"));
    }

    [Fact]
    public void WixIsFoundInNuGetsFolderAndReadsSetupBackWithEula()
    {
        string home = Path.Join(_scratch, "home"), mine = Path.Join(_scratch, "packages");
        string expected = Path.Join(home, ".nuget", "packages", "wixtoolset.sdk", PackFacts.WixVersion, "tools", "net472", "x64", "wix.exe");
        Assert.Equal(expected, WixTool.Find(null, home, p => p == expected));
        Assert.Equal(expected, WixTool.Find("", home, p => p == expected));
        string set = Path.Join(mine, "wixtoolset.sdk", PackFacts.WixVersion, "tools", "net472", "x64", "wix.exe");
        Assert.Equal(set, WixTool.Find(mine, home, p => p == set));   // NUGET_PACKAGES, when set, is where NuGet keeps them
        Assert.Null(WixTool.Find(null, home, _ => false));
        Assert.Equal(["burn", "extract", @"C:\r\PuddleJumperSetup-0.9.0.exe", "-o", @"C:\w", "-oba", @"C:\w\ba", "-acceptEula", "wix7"], WixTool.ReadBackArguments(@"C:\r\PuddleJumperSetup-0.9.0.exe", @"C:\w"));
    }

    [Fact]
    public void PjPackNeverDownloadsOrInstallsAnythingItself()
    {
        // it runs .NET's command line on the repository's own projects and reads what came out; the MSI's tables are opened read only, and its files are
        // taken out with Windows Installer's administrative extraction (/a), which installs nothing: no other msiexec command is named
        foreach (string file in Directory.EnumerateFiles(Repo.File("tools/PjPack"), "*.cs"))
        {
            string text = File.ReadAllText(file);
            foreach (string word in new[] { "HttpClient", "WebClient", "System.Net", "runas", "vpk" })
            {
                Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), $"{Path.GetFileName(file)} names {word}");
            }
            if (!text.Contains("msiexec", StringComparison.OrdinalIgnoreCase)) { continue; }
            Assert.Equal("Program.cs", Path.GetFileName(file));
            string[] commands = [.. text.Split('\n').Where(l => l.Contains("Arguments = ", StringComparison.Ordinal))];
            Assert.Equal("Arguments = $\"/a \\\"{msi}\\\" /qn TARGETDIR=\\\"{into}\\\"\",", Assert.Single(commands).Trim().Split("   //")[0]);
        }
    }
}

/// <summary>
/// Stand-ins for the shared .NET layout's two kinds of JSON, shaped as a release publish writes them (read from a publish of this repository:
/// PuddleJumper.Elevated.runtimeconfig.json and .deps.json), with only what the checks read.
/// </summary>
internal static class FakeLayout
{
    /// <summary>Fills a folder with stand-ins for every file of the layout. A program is a copy of the app's own build, which has our version information.</summary>
    public static void Publish(string folder)
    {
        foreach (string file in PackFacts.LayoutFiles)
        {
            string path = Path.Join(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { File.Copy(typeof(PuddleJumper.App.AboutWindow).Assembly.Location, path, overwrite: true); }
            else if (file.EndsWith(".runtimeconfig.json", StringComparison.Ordinal)) { File.WriteAllText(path, SelfContainedSettings()); }
            else if (file.EndsWith(".deps.json", StringComparison.Ordinal)) { File.WriteAllText(path, DependencyList(file[..^".deps.json".Length])); }
            else { File.WriteAllText(path, "stand-in for " + file); }
        }
    }

    /// <summary>A self-contained program's runtime settings; <paramref name="hooks"/> is the JSON of System.StartupHookProvider.IsSupported, or null to leave it out.</summary>
    public static string SelfContainedSettings(string? hooks = "false") =>
        $$"""
        {
          "runtimeOptions": {
            "tfm": "net11.0",
            "includedFrameworks": [
              { "name": "Microsoft.NETCore.App", "version": "11.0.0" },
              { "name": "Microsoft.WindowsDesktop.App", "version": "11.0.0" }
            ],
            "configProperties": {
              "System.Globalization.Invariant": false{{(hooks is null ? string.Empty : ",\n      \"System.StartupHookProvider.IsSupported\": " + hooks)}}
            }
          }
        }
        """;

    /// <summary>What a framework-dependent publish (<c>--self-contained false</c>) writes instead: the .NET to look for on the PC, as one framework or several.</summary>
    public static string FrameworkDependentSettings(bool several) =>
        $$"""
        {
          "runtimeOptions": {
            "tfm": "net11.0",
            {{(several
                ? "\"frameworks\": [ { \"name\": \"Microsoft.NETCore.App\", \"version\": \"11.0.0\" }, { \"name\": \"Microsoft.WindowsDesktop.App\", \"version\": \"11.0.0\" } ],"
                : "\"framework\": { \"name\": \"Microsoft.NETCore.App\", \"version\": \"11.0.0\" },")}}
            "configProperties": { "System.StartupHookProvider.IsSupported": false }
          }
        }
        """;

    /// <summary>A program's dependency list naming its own .dll and .NET's host and core (as the runtime pack's runtime and native files), and any other files given.</summary>
    public static string DependencyList(string program, params string[] more)
    {
        static string Files(IEnumerable<string> names) => string.Join(", ", names.Select(n => $"\"{n}\": {{ \"fileVersion\": \"11.0.26.53018\" }}"));
        return $$"""
            {
              "runtimeTarget": { "name": ".NETCoreApp,Version=v11.0/win-x64", "signature": "" },
              "compilationOptions": {},
              "targets": {
                ".NETCoreApp,Version=v11.0": {},
                ".NETCoreApp,Version=v11.0/win-x64": {
                  "{{program}}/0.9.0": { "dependencies": { "runtimepack.Microsoft.NETCore.App.Runtime.win-x64": "11.0.0" }, "runtime": { "{{program}}.dll": {} } },
                  "runtimepack.Microsoft.NETCore.App.Runtime.win-x64/11.0.0": {
                    "runtime": { {{Files(["System.Private.CoreLib.dll", .. more])}} },
                    "native": { {{Files(["coreclr.dll", "hostfxr.dll", "hostpolicy.dll"])}} }
                  }
                }
              },
              "libraries": {}
            }
            """;
    }

    /// <summary>What the packer says of a file or folder that is not part of the layout.</summary>
    public static string Stray(string relative) =>
        $"{relative} is not part of the layout: no program's dependency list names it, so it is left from an earlier publish or was put there by hand. Publish into an emptied folder.";
}

/// <summary>
/// Fake MSI tables carrying what the real one holds (read from the MSI WiX 7.0.1 made from installer\Package.wxs; the version is the
/// repository's own unless a test says another), so the checks can be tested by changing one thing at a time.
/// </summary>
internal sealed class FakeMsi : IMsiTables
{
    private readonly Dictionary<string, List<Dictionary<string, string>>> _tables = new(StringComparer.Ordinal);

    public int Disposals { get; private set; }

    /// <summary>What WiX makes from installer\Package.wxs.</summary>
    public static FakeMsi Real(string? version = null)
    {
        version ??= CurrentVersion.Number;
        FakeMsi msi = new();
        foreach ((string name, string value) in new[]
        {
            ("ALLUSERS", "1"), ("ProductName", "Puddle Jumper"), ("ProductVersion", version), ("Manufacturer", "SGC Labs"), ("UpgradeCode", PackFacts.MsiUpgradeCode),
            ("ProductCode", "{91DE24A6-88C4-4FAD-9DCE-1BA411D948BF}"),
        })
        {
            msi.Add("Property", ("Property", name), ("Value", value));
        }
        foreach ((string id, string parent, string dir) in new[]
        {
            ("TARGETDIR", "", "SourceDir"), ("ProgramFiles64Folder", "TARGETDIR", "PFiles64"), ("InstallFolder", "ProgramFiles64Folder", "jnqqx4ql|PuddleJumper"),
            ("CurrentFolder", "InstallFolder", "current"), ("SnowflakeFolder", "CurrentFolder", "snowflake"), ("ProgramMenuFolder", "TARGETDIR", "."),
            ("SupportFolder", "CurrentFolder", "support"), ("DesktopFolder", "TARGETDIR", "Desktop"),
        })
        {
            msi.Add("Directory", ("Directory", id), ("Directory_Parent", parent), ("DefaultDir", dir));
        }
        // the removal rows, as WiX 7.0.1 wrote them (read back from a built MSI): the lock by name, then the folders
        foreach ((string key, string name, string folder) in new[]
        {
            ("Clean1SupportFiles", "ofl51zyp|helper.lock", "SupportFolder"), ("Clean2SupportFolder", "", "SupportFolder"),
            ("Clean3CurrentFolder", "", "CurrentFolder"), ("Clean4InstallFolder", "", "InstallFolder"),
        })
        {
            msi.Add("RemoveFile", ("FileKey", key), ("Component_", "SupportCleanup"), ("FileName", name), ("DirProperty", folder), ("InstallMode", "2"));
        }
        int n = 0;
        foreach (string file in PackFacts.LayoutFiles)
        {
            string component = "c" + n, key = file == PackFacts.HelperExe ? "HelperExe" : file == PackFacts.MainExe ? "AppExe" : "f" + n;
            msi.Add("Component", ("Component", component), ("Directory_", file.StartsWith(@"snowflake\", StringComparison.Ordinal) ? "SnowflakeFolder" : "CurrentFolder"), ("Attributes", "256"));
            msi.Add("File", ("File", key), ("Component_", component), ("FileName", "short" + n + "|" + Path.GetFileName(file)));
            n++;
        }
        msi.Add("Shortcut", ("Shortcut", "StartMenu"), ("Directory_", "ProgramMenuFolder"), ("Name", "4yih8ecb|Puddle Jumper"), ("Target", "[CurrentFolder]PuddleJumper.App.exe"), ("Component_", "StartMenuShortcut"));
        // the desktop shortcut, made only when asked for, and the read-back that keeps it over an update or a repair
        msi.Add("Shortcut", ("Shortcut", "Desktop"), ("Directory_", "DesktopFolder"), ("Name", "4yih8ecb|Puddle Jumper"), ("Target", "[CurrentFolder]PuddleJumper.App.exe"), ("Component_", "DesktopShortcut"));
        msi.Add("Component", ("Component", "DesktopShortcut"), ("Directory_", "DesktopFolder"), ("Condition", "DESKTOPSHORTCUT=\"1\""));
        msi.Add("AppSearch", ("Property", "DESKTOPSHORTCUT"), ("Signature_", "DesktopShortcutKept"));
        msi.Add("RegLocator", ("Signature_", "DesktopShortcutKept"), ("Root", "2"), ("Key", @"Software\SGC Labs\PuddleJumper"), ("Name", "DesktopShortcut"), ("Type", "18"));
        msi.Add("Registry", ("Root", "-1"), ("Key", @"Software\SGC Labs\PuddleJumper"));
        msi.Add("Upgrade", ("UpgradeCode", PackFacts.MsiUpgradeCode), ("VersionMin", ""), ("VersionMax", version), ("Attributes", "1"), ("Remove", ""), ("ActionProperty", "WIX_UPGRADE_DETECTED"));
        msi.Add("Upgrade", ("UpgradeCode", PackFacts.MsiUpgradeCode), ("VersionMin", version), ("VersionMax", ""), ("Attributes", "2"), ("Remove", ""), ("ActionProperty", "WIX_DOWNGRADE_DETECTED"));
        msi.Add("Upgrade", ("UpgradeCode", PackFacts.BetaUpgradeCode), ("VersionMin", "0.0.0"), ("VersionMax", ""), ("Attributes", "256"), ("Remove", ""), ("ActionProperty", "PJBETAFOUND"));
        msi.Add("CustomAction", ("Action", UninstallRemoval.ActionName), ("Type", UninstallRemoval.ActionType.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("Source", "HelperExe"), ("Target", UninstallRemoval.ActionTarget));
        msi.Add("CustomAction", ("Action", InstallReady.ActionName), ("Type", "3666"), ("Source", "HelperExe"), ("Target", "--ready-for-install [UserSID]"));
        // WiX's closing of an open copy, as the 7.0.1 util extension writes it (read back from a built MSI)
        msi.Add(AppClose.Table, ("CloseApplication", "PjCloseOpenApp"), ("Target", PackFacts.MainExe), ("Attributes", "40"), ("TerminateExitCode", "1"), ("Timeout", "5000"), ("Sequence", "1"));
        msi.Add(AppClose.Table, ("CloseApplication", "PjWaitForClosed"), ("Target", PackFacts.MainExe), ("Attributes", "16"), ("Timeout", "10000"), ("Sequence", "2"));
        msi.Add("CustomAction", ("Action", AppClose.ActionName), ("Type", "1"), ("Source", AppClose.BinaryName), ("Target", "WixCloseApplications"));
        msi.Add("CustomAction", ("Action", AppClose.DeferredName), ("Type", "3073"), ("Source", AppClose.BinaryName), ("Target", "WixCloseApplicationsDeferred"));
        msi.Add("CustomAction", ("Action", AppClose.RebootCheckName), ("Type", "65"), ("Source", AppClose.BinaryName), ("Target", "WixCheckRebootRequired"));
        // Windows Installer's own removal of the sharing service, as WiX 7.0.1 writes it (read back from a built MSI)
        msi.Add("ServiceControl", ("ServiceControl", "SharingGoes"), ("Name", "SgcSnowflake"), ("Event", "160"), ("Wait", "1"), ("Component_", "c" + PackFacts.LayoutFiles.ToList().IndexOf(PackFacts.MainExe)));
        msi.Add("AppSearch", ("Property", "PJSHARINGAPP"), ("Signature_", "SharingApp"));
        msi.Add("RegLocator", ("Signature_", "SharingApp"), ("Root", "2"), ("Key", @"SYSTEM\CurrentControlSet\Services\SgcSnowflake"), ("Name", "SgcApp"), ("Type", "18"));
        msi.Add("AppSearch", ("Property", "PJSHARINGPROGRAM"), ("Signature_", "SharingProgram"));
        msi.Add("RegLocator", ("Signature_", "SharingProgram"), ("Root", "2"), ("Key", @"SYSTEM\CurrentControlSet\Services\SgcSnowflake"), ("Name", "ImagePath"), ("Type", "18"));
        msi.Add("Property", ("Property", "SecureCustomProperties"), ("Value", "DESKTOPSHORTCUT;PJBETAFOUND;PJSHARINGAPP;PJSHARINGPROGRAM;WIX_DOWNGRADE_DETECTED;WIX_UPGRADE_DETECTED"));
        foreach ((string action, string number) in new[] { ("AppSearch", "50"), ("CostFinalize", "1000"), ("InstallValidate", "1400"), ("InstallInitialize", "1500"), ("RemoveExistingProducts", "1501"), (AppClose.ActionName, "1502"), (UninstallRemoval.ActionName, "1899"), ("StopServices", "1900"), ("DeleteServices", "2000"), ("RemoveFiles", "3500"), ("InstallFiles", "4000"), (InstallReady.ActionName, "6599"), ("InstallFinalize", "6600"), (AppClose.RebootCheckName, "6601") })
        {
            string condition = action is "StopServices" or "DeleteServices" ? ServiceRemoval.Condition : action == UninstallRemoval.ActionName ? UninstallRemoval.Condition : action == InstallReady.ActionName ? "NOT Installed" : action == AppClose.RebootCheckName ? "NOT REMOVE~=\"ALL\" AND VersionNT > 400" : string.Empty;
            msi.Add("InstallExecuteSequence", ("Action", action), ("Condition", condition), ("Sequence", number));
        }
        return msi;
    }

    public FakeMsi Add(string table, params (string Column, string Value)[] row)
    {
        if (!_tables.TryGetValue(table, out List<Dictionary<string, string>>? rows)) { _tables[table] = rows = []; }
        rows.Add(row.ToDictionary(c => c.Column, c => c.Value, StringComparer.Ordinal));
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

    public IReadOnlyList<string[]> Rows(string table, params string[] columns) =>
        _tables.TryGetValue(table, out List<Dictionary<string, string>>? rows)
            ? [.. rows.Select(r => columns.Select(c => r.GetValueOrDefault(c, string.Empty)).ToArray())]
            : [];

    public void Dispose() => Disposals++;
}

/// <summary>What <c>tools\PjPack</c> reads back from a built setup program, without installing it.</summary>
public sealed class PjReleaseInspectorTests : IDisposable
{
    private readonly string _scratch = Path.Join(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);
    private static readonly XNamespace B = "http://wixtoolset.org/schemas/v4/2008/Burn";

    public PjReleaseInspectorTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Burn's manifest as WiX 7.0.1 wrote it for installer\Bundle.wxs (read with <c>wix burn extract</c>), for <paramref name="version"/>.
    /// </summary>
    internal static XDocument Manifest(string? version = null)
    {
        version ??= CurrentVersion.Number;
        string engine = string.Join('.', 7, 0, 1, 0);   // WiX 7.0.1's engine version, built so it is not read as an address
        return new XDocument(new XElement(B + "BurnManifest", new XAttribute("EngineVersion", engine), new XAttribute("ProtocolVersion", "1"), new XAttribute("Win64", "yes"),
            new XElement(B + "RelatedBundle", new XAttribute("Code", PackFacts.BundleUpgradeCode), new XAttribute("Action", "Upgrade")),
            new XElement(B + "UX", new XAttribute("PrimaryPayloadId", "bamPrimary"),
                new XElement(B + "Payload", new XAttribute("Id", "bamPrimary"), new XAttribute("FilePath", PackFacts.SetupWindow)),
                new XElement(B + "Payload", new XAttribute("Id", "bamOther"), new XAttribute("FilePath", "Sgc.Shell.dll"))),
            new XElement(B + "Registration", new XAttribute("Code", "{7306559F-725E-41EC-9BB7-4183C53ED2F5}"), new XAttribute("ExecutableName", PackFacts.SetupName(version)), new XAttribute("Scope", "perMachine"),
                new XAttribute("Version", version), new XAttribute("PrimaryUpgradeCode", PackFacts.BundleUpgradeCode),
                new XElement(B + "Arp", new XAttribute("DisplayName", "Puddle Jumper"), new XAttribute("DisplayVersion", version), new XAttribute("Publisher", "SGC Labs"),
                    new XAttribute("HelpLink", "https://github.com/sgc-labs/PuddleJumper"), new XAttribute("DisableModify", "yes"))),
            new XElement(B + "Chain",
                new XElement(B + "MsiPackage", new XAttribute("Id", "PuddleJumper_" + version + ".msi"), new XAttribute("Cache", "remove"), new XAttribute("Scope", "perMachine"), new XAttribute("Permanent", "no"), new XAttribute("Vital", "yes"),
                    new XElement(B + "MsiProperty", new XAttribute("Id", "ARPSYSTEMCOMPONENT"), new XAttribute("Value", "1")),
                    new XElement(B + "MsiProperty", new XAttribute("Id", "DESKTOPSHORTCUT"), new XAttribute("Value", "[DesktopShortcut]")),
                    new XElement(B + "MsiProperty", new XAttribute("Id", "MSIFASTINSTALL"), new XAttribute("Value", "7")),
                    new XElement(B + "RelatedPackage", new XAttribute("Id", PackFacts.MsiUpgradeCode), new XAttribute("OnlyDetect", "no")),
                    new XElement(B + "RelatedPackage", new XAttribute("Id", PackFacts.MsiUpgradeCode), new XAttribute("OnlyDetect", "yes")),
                    new XElement(B + "RelatedPackage", new XAttribute("Id", PackFacts.BetaUpgradeCode), new XAttribute("OnlyDetect", "no"))))));
    }

    private static List<string> ManifestProblems(XDocument manifest, string? version = null)
    {
        List<string> report = [], problems = [];
        ReleaseInspector.InspectManifest(manifest, version ?? CurrentVersion.Number, report, problems);
        return problems;
    }

    private static List<string> MsiProblems(FakeMsi msi, string? version = null)
    {
        List<string> report = [], problems = [];
        ReleaseInspector.InspectMsi(msi, version ?? CurrentVersion.Number, report, problems);
        return problems;
    }

    [Fact]
    public void TheManifestAsWixWritesItHasNoProblem() => Assert.Empty(ManifestProblems(Manifest()));

    [Fact]
    public void TheRealMsiPassesAndReportsWhereItInstalls()
    {
        List<string> report = [], problems = [];
        ReleaseInspector.InspectMsi(FakeMsi.Real(), CurrentVersion.Number, report, problems);
        Assert.Empty(problems);
        Assert.Contains(report, l => l.Contains("[ProgramFiles64Folder]PuddleJumper", StringComparison.Ordinal) && l.Contains(@"C:\Program Files\PuddleJumper", StringComparison.Ordinal));
        Assert.Contains(report, l => l.Contains("A newer MSI replaces an older one: yes", StringComparison.Ordinal));
        Assert.Contains(report, l => l.Contains("also removes sharing", StringComparison.Ordinal));
        Assert.Contains(report, l => l.Contains("An open copy of the app is closed", StringComparison.Ordinal));
        Assert.Contains(report, l => l.Contains("An update keeps the helper's support log", StringComparison.Ordinal));
        Assert.Contains(report, l => l.Contains(@"all in current\", StringComparison.Ordinal));
    }

    [Fact]
    public void AnMsiThatDeletesTheSupportLogFailsThePack()
    {
        List<string> report = [], problems = [];
        ReleaseInspector.InspectMsi(FakeMsi.Real().Set("RemoveFile", "FileKey", "Clean1SupportFiles", "FileName", "ofl51zyp|*"), CurrentVersion.Number, report, problems);
        Assert.Contains(problems, p => p.Contains("support log would go with every update", StringComparison.Ordinal));
        Assert.DoesNotContain(report, l => l.Contains("An update keeps the helper's support log", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("RelatedBundle", "Code", "{00000000-0000-0000-0000-000000000000}", "upgrade code")]
    [InlineData("RelatedBundle", "Action", "Detect", "upgrade code")]
    [InlineData("Registration", "Scope", "perUser", "everyone on the PC")]
    [InlineData("Registration", "Version", "0.0.1", "version")]
    [InlineData("Registration", "PrimaryUpgradeCode", "{00000000-0000-0000-0000-000000000000}", "upgrade code")]
    [InlineData("Arp", "DisplayName", "PuddleJumper", "Apps list would show")]
    [InlineData("Arp", "Publisher", "Someone", "publisher")]
    [InlineData("Arp", "DisplayVersion", "0.0.1", "version")]
    [InlineData("Arp", "DisableModify", "no", "Modify")]
    [InlineData("MsiPackage", "Cache", "keep", "keeps a copy")]
    [InlineData("MsiPackage", "Scope", "perUser", "not for everyone")]
    [InlineData("MsiPackage", "Permanent", "yes", "permanent")]
    [InlineData("RelatedPackage", "Id", "{00000000-0000-0000-0000-000000000000}", "upgrade code")]
    [InlineData("BurnManifest", "Win64", "no", "64-bit")]
    public void AnyChangeToWhatTheSetupProgramIsIsAProblem(string element, string attribute, string value, string said)
    {
        XDocument manifest = Manifest();
        XElement target = element == "BurnManifest" ? manifest.Root! : manifest.Descendants(B + element).First();
        target.SetAttributeValue(attribute, value);
        Assert.Contains(ManifestProblems(manifest), p => p.Contains(said, StringComparison.Ordinal));
    }

    [Fact]
    public void AnMsiWithItsOwnAppsListEntryIsAProblem()
    {
        XDocument manifest = Manifest();
        manifest.Descendants(B + "MsiProperty").First(p => (string?)p.Attribute("Id") == "ARPSYSTEMCOMPONENT").Remove();
        Assert.Contains(ManifestProblems(manifest), p => p.Contains("two entries", StringComparison.Ordinal));
    }

    [Fact]
    public void ADroppedDesktopShortcutChoiceIsAProblem()
    {
        XDocument manifest = Manifest();
        manifest.Descendants(B + "MsiProperty").First(p => (string?)p.Attribute("Id") == "DESKTOPSHORTCUT").Remove();
        Assert.Contains(ManifestProblems(manifest), p => p.Contains("desktop shortcut's choice", StringComparison.Ordinal));
    }

    [Fact]
    public void AWrongWindowOrPackageChainIsAProblem()
    {
        XDocument window = Manifest();
        window.Descendants(B + "UX").Single().SetAttributeValue("PrimaryPayloadId", "bamOther");
        Assert.Contains(ManifestProblems(window), p => p.Contains("family's setup window", StringComparison.Ordinal));

        XDocument two = Manifest();
        two.Descendants(B + "Chain").Single().Add(new XElement(B + "ExePackage", new XAttribute("Id", "extra")));
        Assert.Contains(ManifestProblems(two), p => p.Contains("not exactly one MSI", StringComparison.Ordinal));

        XDocument none = Manifest();
        none.Descendants(B + "MsiPackage").Single().Remove();
        Assert.Contains(ManifestProblems(none), p => p.Contains("installs 0 package", StringComparison.Ordinal));

        XDocument other = Manifest();
        other.Descendants(B + "RelatedBundle").Single().AddAfterSelf(new XElement(B + "RelatedBundle", new XAttribute("Code", PackFacts.BetaUpgradeCode), new XAttribute("Action", "Upgrade")));
        Assert.Contains(ManifestProblems(other), p => p.Contains("upgrade code", StringComparison.Ordinal));
    }

    [Fact]
    public void AnotherDocumentIsNotABurnManifest() =>
        Assert.Equal("The Burn manifest is not one.", Assert.Single(ManifestProblems(new XDocument(new XElement("BurnManifest")))));

    [Fact]
    public void AnMsiNotPerMachineOrOfAnotherProductFails()
    {
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Property", "Property", "ALLUSERS", "Value", "")), p => p.Contains("not a per-machine", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Property", "Property", "ProductVersion", "Value", "0.0.1")), p => p.Contains("version", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Property", "Property", "ProductName", "Value", "PuddleJumper")), p => p.Contains("name", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Property", "Property", "Manufacturer", "Value", "x")), p => p.Contains("publisher", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Property", "Property", "UpgradeCode", "Value", PackFacts.BetaUpgradeCode)), p => p.Contains("upgrade code", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ProgramFilesFolder", "jnqqx4ql|PuddleJumper")]
    [InlineData("LocalAppDataFolder", "jnqqx4ql|PuddleJumper")]
    [InlineData("ProgramFiles64Folder", "jnqqx4ql|Puddle Jumper")]
    public void InstallFolderOutsideProgramFilesOrRenamedIsAProblem(string parent, string name)
    {
        FakeMsi msi = FakeMsi.Real().Set("Directory", "Directory", "InstallFolder", "Directory_Parent", parent).Set("Directory", "Directory", "InstallFolder", "DefaultDir", name);
        Assert.Contains(MsiProblems(msi), p => p.Contains("not in Program Files", StringComparison.Ordinal));
    }

    [Fact]
    public void AFolderWithAPublicIdIsAProblem()
    {
        // INSTALLFOLDER=D:\Apps on msiexec's command line would put the helper the removal runs as the system in a folder others may change
        Assert.DoesNotContain(MsiProblems(FakeMsi.Real()), p => p.Contains("public id", StringComparison.Ordinal));
        FakeMsi open = FakeMsi.Real().Add("Directory", ("Directory", "INSTALLFOLDER"), ("Directory_Parent", "ProgramFiles64Folder"), ("DefaultDir", "PuddleJumper"));
        Assert.Contains(MsiProblems(open), p => p.Contains("folder INSTALLFOLDER has a public id", StringComparison.Ordinal));
        string package = File.ReadAllText(Repo.File("installer/Package.wxs"));
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(package, "<Directory Id=\"([^\"]+)\""))
        {
            Assert.True(m.Groups[1].Value.Any(char.IsLower), $"installer/Package.wxs: the folder {m.Groups[1].Value} has a public id");
        }
    }

    [Fact]
    public void StrayMissingOrSymbolFilesAreAProblem()
    {
        FakeMsi stray = FakeMsi.Real().Add("Component", ("Component", "top"), ("Directory_", "InstallFolder")).Add("File", ("File", "top"), ("Component_", "top"), ("FileName", "Update.exe"));
        List<string> problems = MsiProblems(stray);
        Assert.Contains(problems, p => p.Contains(@"Update.exe outside current\", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("installs Update.exe", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("File", "File", "HelperExe")), p => p.Contains($"does not put {PackFacts.HelperExe}", StringComparison.Ordinal));
        FakeMsi pdb = FakeMsi.Real().Add("File", ("File", "pdb"), ("Component_", "c0"), ("FileName", "PuddleJumper.App.pdb"));
        Assert.Contains(MsiProblems(pdb), p => p.Contains("PuddleJumper.App.pdb", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingDotNetOrACrashDumpProgramIsAProblem()
    {
        // each file of the shared .NET layout is one the MSI must put in current\, as the program files are
        foreach (string file in PackFacts.RuntimeLayoutFiles)
        {
            Assert.Contains(file, PackFacts.LayoutFiles);
            FakeMsi without = FakeMsi.Real().Without("File", "FileName", "short" + PackFacts.LayoutFiles.ToList().IndexOf(file) + "|" + file);
            Assert.Equal($"The MSI does not put {file} in current\\.", Assert.Single(MsiProblems(without)));
        }
        FakeMsi dump = FakeMsi.Real().Add("File", ("File", "dump"), ("Component_", "c0"), ("FileName", "x1|" + PackFacts.CreateDumpExe));
        Assert.Equal($"The MSI installs current\\{PackFacts.CreateDumpExe}: {PackFacts.CreateDumpIs}.", Assert.Single(MsiProblems(dump)));
    }

    [Theory]
    [InlineData("ServiceInstall")]
    [InlineData("LockPermissions")]
    [InlineData("MsiLockPermissionsEx")]
    [InlineData("Environment")]
    [InlineData("Extension")]
    [InlineData("ODBCDriver")]
    public void ServicePermissionOrEnvironmentTablesFail(string table) =>
        Assert.Contains(MsiProblems(FakeMsi.Real().Add(table, ("X", "y"))), p => p.Contains(table, StringComparison.Ordinal));

    [Fact]
    public void AStartWithWindowsEntryIsAProblem() =>
        Assert.Contains(MsiProblems(FakeMsi.Real().Add("Registry", ("Root", "2"), ("Key", @"Software\Microsoft\Windows\CurrentVersion\Run"))), p => p.Contains("start-with-Windows", StringComparison.Ordinal));

    [Fact]
    public void ExtraChangedOrMissingShortcutsAreProblems()
    {
        Assert.Empty(MsiProblems(FakeMsi.Real()));
        Assert.Contains(MsiProblems(FakeMsi.Real().Add("Shortcut", ("Shortcut", "Startup"), ("Directory_", "StartupFolder"), ("Name", "Puddle Jumper"), ("Target", "[CurrentFolder]PuddleJumper.App.exe"))), p => p.Contains("exactly two shortcuts", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Shortcut", "Shortcut", "StartMenu", "Target", "[CurrentFolder]PuddleJumper.Elevated.exe")), p => p.Contains("exactly two shortcuts", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Shortcut", "Shortcut", "Desktop", "Target", "[CurrentFolder]PuddleJumper.Elevated.exe")), p => p.Contains("exactly two shortcuts", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("Shortcut", "Shortcut", "StartMenu")), p => p.Contains("exactly two shortcuts", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("Shortcut", "Shortcut", "Desktop")), p => p.Contains("exactly two shortcuts", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUnaskedOrDroppedDesktopShortcutIsAProblem()
    {
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Component", "Component", "DesktopShortcut", "Condition", "")), p => p.Contains("whether or not it was asked for", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("AppSearch", "Property", "DESKTOPSHORTCUT")), p => p.Contains("would not keep the desktop shortcut", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("RegLocator", "Signature_", "DesktopShortcutKept", "Name", "Other")), p => p.Contains("would not keep the desktop shortcut", StringComparison.Ordinal));
    }

    [Fact]
    public void AnMsiNotReplacingOlderOnesOrABadBetaRowIsAProblem()
    {
        Assert.DoesNotContain(MsiProblems(FakeMsi.Real()), p => p.Contains("beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("InstallExecuteSequence", "Action", "RemoveExistingProducts")), p => p.Contains("does not replace", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("Upgrade", "UpgradeCode", PackFacts.MsiUpgradeCode)), p => p.Contains("does not replace", StringComparison.Ordinal));
        // the beta's row: missing, doubled, detect-only, up to a highest version, from a lowest one other than every version, or removing part of it
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("Upgrade", "UpgradeCode", PackFacts.BetaUpgradeCode)), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Add("Upgrade", ("UpgradeCode", PackFacts.BetaUpgradeCode), ("VersionMin", "0.0.0"), ("Attributes", "256"), ("ActionProperty", "PJBETAFOUND2"))), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Upgrade", "ActionProperty", "PJBETAFOUND", "Attributes", "258")), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Upgrade", "ActionProperty", "PJBETAFOUND", "Attributes", "0")), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Upgrade", "ActionProperty", "PJBETAFOUND", "VersionMax", "0.8.0")), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Upgrade", "ActionProperty", "PJBETAFOUND", "VersionMin", "0.8.0")), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Upgrade", "ActionProperty", "PJBETAFOUND", "Remove", "Main")), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Upgrade", "ActionProperty", "PJBETAFOUND", "ActionProperty", "")), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
    }

    /// <summary>The row that only looks for a newer version has the same upgrade code, and replaces nothing.</summary>
    [Theory]
    [InlineData("UpgradeCode", PackFacts.BetaUpgradeCode)]
    [InlineData("VersionMin", "0.9.0")]
    [InlineData("VersionMax", "")]
    [InlineData("VersionMax", "0.8.0")]
    [InlineData("Attributes", "3")]
    [InlineData("Attributes", "")]
    [InlineData("Remove", "Main")]
    [InlineData("ActionProperty", "")]
    public void AnMsiThatDoesNotRemoveEveryOlderVersionIsAProblem(string column, string value)
    {
        Assert.DoesNotContain(MsiProblems(FakeMsi.Real()), p => p.Contains("does not replace an older", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Set("Upgrade", "ActionProperty", "WIX_UPGRADE_DETECTED", column, value)),
            p => p.Contains("does not replace an older", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Without("Upgrade", "ActionProperty", "WIX_UPGRADE_DETECTED")),
            p => p.Contains("does not replace an older", StringComparison.Ordinal));
    }

    [Fact]
    public void TheBetaMustBeUpgradedAsAnEarlierVersion()
    {
        XElement Beta(XDocument m) => m.Descendants(B + "RelatedPackage").Single(r => (string?)r.Attribute("Id") == PackFacts.BetaUpgradeCode);
        Assert.DoesNotContain(ManifestProblems(Manifest()), p => p.Contains("beta", StringComparison.Ordinal));
        XDocument detectOnly = Manifest();
        Beta(detectOnly).SetAttributeValue("OnlyDetect", "yes");
        Assert.Contains(ManifestProblems(detectOnly), p => p.Contains("0.8.0 beta as an earlier version", StringComparison.Ordinal));
        XDocument missing = Manifest();
        Beta(missing).Remove();
        Assert.Contains(ManifestProblems(missing), p => p.Contains("0.8.0 beta", StringComparison.Ordinal));
        XDocument doubled = Manifest();
        Beta(doubled).AddAfterSelf(new XElement(B + "RelatedPackage", new XAttribute("Id", PackFacts.BetaUpgradeCode), new XAttribute("OnlyDetect", "yes")));
        Assert.Contains(ManifestProblems(doubled), p => p.Contains("0.8.0 beta as an earlier version", StringComparison.Ordinal));
    }

    [Fact]
    public void TheInstallsActionIsHeldToItsExactRows()
    {
        Assert.Empty(InstallReady.Problems(FakeMsi.Real()));
        static void Fails(FakeMsi msi) => Assert.Contains(MsiProblems(msi), p => p.Contains(InstallReady.ActionName, StringComparison.Ordinal) || p.Contains(InstallReady.AccountProperty, StringComparison.Ordinal));
        const string name = InstallReady.ActionName;
        Fails(FakeMsi.Real().Without("CustomAction", "Action", name));
        Fails(FakeMsi.Real().Without("InstallExecuteSequence", "Action", name));
        // impersonated; deferred, not on commit; on rollback; failing the install; another kind of action
        foreach (string type in new[] { "1618", "3154", "3410", "3602", "3650", "18", "" }) { Fails(FakeMsi.Real().Set("CustomAction", "Action", name, "Type", type)); }
        foreach (string target in new[] { "--ready-for-install", "--ready-for-install \"[UserSID]\"", "--ready-for-install [USERSID]", "--ready-for-install  [UserSID]", "--ready-for-install [UserSID] x", "--remove-for-uninstall", "" })
        {
            Fails(FakeMsi.Real().Set("CustomAction", "Action", name, "Target", target));
        }
        Fails(FakeMsi.Real().Set("CustomAction", "Action", name, "Source", "AppExe"));
        foreach (string condition in new[] { "", "1", "NOT REMOVE", "NOT Installed OR REINSTALL", "Installed", "NOT INSTALLED" }) { Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", name, "Condition", condition)); }
        foreach (string place in new[] { "3999", "4000", "6600", "7000", "", "-1" }) { Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", name, "Sequence", place)); }
        // a second row of the same name, or the action in another sequence
        Fails(FakeMsi.Real().Add("CustomAction", ("Action", name), ("Type", "3666"), ("Source", "HelperExe"), ("Target", InstallReady.ActionTarget)));
        Fails(FakeMsi.Real().Add("InstallUISequence", ("Action", name), ("Condition", "NOT Installed"), ("Sequence", "1300")));
        // the account's property, and the one that tells a repair from an install, are Windows Installer's alone
        foreach (string property in new[] { "UserSID", "Installed" })
        {
            void Refused(FakeMsi msi) => Assert.Contains(InstallReady.Problems(msi), p => p.StartsWith($"The MSI sets {property}:", StringComparison.Ordinal));
            Refused(FakeMsi.Real().Add("Property", ("Property", property), ("Value", "S-1-5-21-1-2-3-1001")));
            Refused(FakeMsi.Real().Add("CustomAction", ("Action", "SetIt"), ("Type", "51"), ("Source", property), ("Target", "[WHO]")));
            Refused(FakeMsi.Real().Add("CustomAction", ("Action", "SetIt"), ("Type", "35"), ("Source", property), ("Target", "[WHO]")));
            Refused(FakeMsi.Real().Add("AppSearch", ("Property", property), ("Signature_", "Any")));
            Refused(FakeMsi.Real().Add("Directory", ("Directory", property), ("Directory_Parent", "ProgramFiles64Folder"), ("DefaultDir", "x")));
            Refused(FakeMsi.Real().Add("Upgrade", ("UpgradeCode", PackFacts.BetaUpgradeCode), ("VersionMax", ""), ("ActionProperty", property)));
        }
    }

    [Fact]
    public void TheServiceStepIsHeldToItsExactRows()
    {
        Assert.Empty(ServiceRemoval.Problems(FakeMsi.Real()));
        Assert.Empty(MsiProblems(FakeMsi.Real()));
        // each change is refused by the whole inspection of the MSI, not only by its own check
        static void Fails(FakeMsi msi, string said)
        {
            Assert.Contains(ServiceRemoval.Problems(msi), p => p.Contains(said, StringComparison.Ordinal));
            Assert.Contains(MsiProblems(msi), p => p.Contains(said, StringComparison.Ordinal));
        }
        static FakeMsi Row(string column, string value) => FakeMsi.Real().Set("ServiceControl", "ServiceControl", "SharingGoes", column, value);
        // missing, a second one for our service, one for another service
        Fails(FakeMsi.Real().Without("ServiceControl", "ServiceControl", "SharingGoes"), "0 rows in its ServiceControl table");
        foreach (string second in new[] { "SgcSnowflake", "tor" })
        {
            Fails(FakeMsi.Real().Add("ServiceControl", ("ServiceControl", "Another"), ("Name", second), ("Event", "160"), ("Wait", "1"), ("Component_", "c0")), "2 rows in its ServiceControl table");
        }
        foreach (string name in new[] { "tor", "SgcSnowflake2", "sgcsnowflake", "[PJSHARINGAPP]", "" }) { Fails(Row("Name", name), "names the service"); }
        foreach (string when in new[] { "32", "128", "162", "168", "170", "161", "176", "0", "" }) { Fails(Row("Event", when), "has event"); }   // one of the two only; at an install too; started
        Fails(Row("Arguments", "x"), "gives the service arguments");
        foreach (string wait in new[] { "0", "" }) { Fails(Row("Wait", wait), "has wait"); }
        Fails(Row("Component_", "DesktopShortcut"), "goes with the component");
        Fails(FakeMsi.Real().Set("Component", "Component", "c" + PackFacts.LayoutFiles.ToList().IndexOf(PackFacts.MainExe), "Condition", "X=1"), "component has a condition");

        foreach (string action in new[] { "StopServices", "DeleteServices" })
        {
            Fails(FakeMsi.Real().Without("InstallExecuteSequence", "Action", action), action + " is 0 times");
            Fails(FakeMsi.Real().Add("InstallExecuteSequence", ("Action", action), ("Condition", ServiceRemoval.Condition), ("Sequence", "2001")), action + " is 2 times");
            Fails(FakeMsi.Real().Add("InstallUISequence", ("Action", action), ("Condition", ServiceRemoval.Condition), ("Sequence", "1300")), action + " is in another sequence");
            foreach (string condition in new[]
            {
                "", "1", "VersionNT", UninstallRemoval.Condition,   // WiX's own; anyone's service
                ServiceRemoval.Condition.Replace(" AND NOT UPGRADINGPRODUCTCODE", "", StringComparison.Ordinal),   // at an update too
                ServiceRemoval.Condition.Replace("REMOVE=\"ALL\" AND ", "", StringComparison.Ordinal),
                ServiceRemoval.Condition.Replace("PuddleJumper", "Chappaai", StringComparison.Ordinal),
                ServiceRemoval.Condition.Replace("PJSHARINGAPP=", "PJSHARINGAPP~=", StringComparison.Ordinal),
                ServiceRemoval.Condition.Replace("PJSHARINGAPP=\"PuddleJumper\" AND ", "", StringComparison.Ordinal),
                ServiceRemoval.Condition.Replace("AND PJSHARINGPROGRAM", "OR PJSHARINGPROGRAM", StringComparison.Ordinal),
                ServiceRemoval.Condition.Replace("Snowflake\\sgc-snowflake.exe", "", StringComparison.Ordinal),
                ServiceRemoval.Condition + " OR 1",
            })
            {
                Assert.NotEqual(ServiceRemoval.Condition, condition);
                Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", action, "Condition", condition), action + " runs on");
            }
        }
        foreach ((string action, string place) in new[] { ("StopServices", "1898"), ("StopServices", "2001"), ("StopServices", ""), ("DeleteServices", "3501"), ("DeleteServices", "1900"), (UninstallRemoval.ActionName, "3499") })
        {
            Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", action, "Sequence", place), "The order is not");
        }

        // the component is never removed, or not by every removal
        string main = "c" + PackFacts.LayoutFiles.ToList().IndexOf(PackFacts.MainExe);
        foreach (string attributes in new[] { "272", "320", "0", "" }) { Fails(FakeMsi.Real().Set("Component", "Component", main, "Attributes", attributes), "not a plain 64-bit one"); }
        Fails(FakeMsi.Real().Add("Condition", ("Feature_", "Main"), ("Level", "0"), ("Condition", "1")), "has a Condition table");
        // the search is gone, held back, too late or made twice; what says a complete removal is set
        Fails(FakeMsi.Real().Without("InstallExecuteSequence", "Action", "AppSearch"), "AppSearch is not in");
        Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", "AppSearch", "Condition", "NOT Installed"), "AppSearch is not in");
        Fails(FakeMsi.Real().Add("InstallExecuteSequence", ("Action", "AppSearch"), ("Condition", ""), ("Sequence", "60")), "AppSearch is not in");
        Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", "AppSearch", "Sequence", "1950"), "The order is not");
        foreach (string property in new[] { "REMOVE", "UPGRADINGPRODUCTCODE" })
        {
            Fails(FakeMsi.Real().Add("Property", ("Property", property), ("Value", "x")), $"The MSI sets {property}:");
            Fails(FakeMsi.Real().Add("CustomAction", ("Action", "SetIt"), ("Type", "307"), ("Source", property), ("Target", "x")), $"The MSI sets {property}:");
        }

        // where it reads whose the service is
        foreach ((string property, string signature) in new[] { ("PJSHARINGAPP", "SharingApp"), ("PJSHARINGPROGRAM", "SharingProgram") })
        {
            string notRead = property + " is not read from";
            Fails(FakeMsi.Real().Without("AppSearch", "Property", property), notRead);
            Fails(FakeMsi.Real().Add("AppSearch", ("Property", property), ("Signature_", "DesktopShortcutKept")), notRead);   // a second place that may win
            Fails(FakeMsi.Real().Without("RegLocator", "Signature_", signature), notRead);
            foreach (string table in new[] { "CompLocator", "IniLocator", "DrLocator" }) { Fails(FakeMsi.Real().Add(table, ("Signature_", signature)), notRead); }   // read before the registry, or in its place
            Fails(FakeMsi.Real().Add("Signature", ("Signature", signature), ("FileName", "x")), notRead);
            foreach ((string column, string value) in new[] { ("Root", "1"), ("Key", @"SYSTEM\CurrentControlSet\Services\tor"), ("Name", "DisplayName"), ("Type", "2"), ("Type", "16") })
            {
                Fails(FakeMsi.Real().Set("RegLocator", "Signature_", signature, column, value), notRead);
            }
            Fails(FakeMsi.Real().Set("Property", "Property", "SecureCustomProperties", "Value", "DESKTOPSHORTCUT"), property + " is not in SecureCustomProperties");
            string sets = $"The MSI sets {property} itself";
            Fails(FakeMsi.Real().Add("Property", ("Property", property), ("Value", "PuddleJumper")), sets);
            Fails(FakeMsi.Real().Add("CustomAction", ("Action", "SetIt"), ("Type", "51"), ("Source", property), ("Target", "PuddleJumper")), sets);
            Fails(FakeMsi.Real().Add("Directory", ("Directory", property), ("Directory_Parent", "TARGETDIR"), ("DefaultDir", "x")), sets);
            Fails(FakeMsi.Real().Add("Upgrade", ("UpgradeCode", PackFacts.BetaUpgradeCode), ("VersionMax", ""), ("ActionProperty", property)), sets);
        }
    }

    /// <summary>The rows name what the app's own code makes: the service, its record, and the program in its command line.</summary>
    [Fact]
    public void TheServiceStepNamesTheServiceTheAppMakes()
    {
        Assert.Equal(PuddleJumper.Core.SnowflakeProxy.ServiceName, ServiceRemoval.Service);
        Assert.Equal(PuddleJumper.Core.RegistryServiceRecords.RecordName, ServiceRemoval.AppValue);
        Assert.Contains($"{ServiceRemoval.AppProperty}=\"{PuddleJumper.Core.RegistryServiceRecords.RecordValue}\"", ServiceRemoval.Condition, StringComparison.Ordinal);
        string program = ServiceRemoval.Condition.Split("><")[1].Trim('"');
        Assert.Contains(program, PuddleJumper.Core.SnowflakeLayout.ImagePath(PuddleJumper.Core.SnowflakeProxy.RootPath), StringComparison.Ordinal);
    }

    [Fact]
    public void NoThirdActionMayStartTheHelper()
    {
        FakeMsi msi = FakeMsi.Real().Add("CustomAction", ("Action", "Another"), ("Type", "3666"), ("Source", "HelperExe"), ("Target", InstallReady.ActionTarget));
        Assert.Contains(UninstallRemoval.Problems(msi), p => p.Contains("Another also starts the helper", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUnexpectedCustomActionIsAProblem()
    {
        Assert.DoesNotContain(MsiProblems(FakeMsi.Real()), p => p.Contains("custom action", StringComparison.Ordinal));
        Assert.Contains(MsiProblems(FakeMsi.Real().Add("CustomAction", ("Action", "LaunchApplication"), ("Type", "18"), ("Source", "AppExe"), ("Target", ""))), p => p.Contains("LaunchApplication", StringComparison.Ordinal));
    }

    /// <summary>WiX does not wait for a copy it ended, so a second row does: without it Windows Installer can meet a file still held, and asks for a restart (#321).</summary>
    [Theory]
    [InlineData("Attributes", "0", "does not wait")]
    [InlineData("Attributes", "48", "does not wait")]                    // it ends programs too, by the first row's process numbers
    [InlineData("Target", PackFacts.HelperExe, "does not wait")]
    [InlineData("Timeout", "1", "does not wait")]
    [InlineData("Condition", "REINSTALL", "does not wait")]
    [InlineData("Property", "RUNNING", "sets a property")]
    [InlineData("Sequence", "", "in a set order")]
    [InlineData("Sequence", "1", "in a set order")]
    [InlineData("Sequence", "0", "does not wait")]                       // the waiting before the ending
    public void TheMsiMustWaitForTheEndedCopyToBeGone(string column, string value, string said) =>
        Assert.Contains(MsiProblems(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjWaitForClosed", column, value)), p => p.Contains(said, StringComparison.Ordinal));

    [Fact]
    public void AnMsiWithoutTheWaitingRowIsRefused() =>
        Assert.Contains(MsiProblems(FakeMsi.Real().Without(AppClose.Table, "CloseApplication", "PjWaitForClosed")), p => p.Contains("has 1 rows", StringComparison.Ordinal));

    /// <summary>
    /// An open copy of the app is closed before its files are replaced or removed: one row for the app, asked to end its session and ended if it
    /// does not, after 5 s, with no restart asked, WM_CLOSE, elevated message or question; a second row after it that only waits; WiX's three actions as WiX makes them; the immediate one after
    /// RemoveExistingProducts (ICE63) and before RemoveFiles and InstallFiles, every time. Each way it could be wrong is a problem.
    /// </summary>
    [Fact]
    public void TheMsiMustCloseTheOpenAppBeforeReplacing()
    {
        static bool Closing(string p) => p.Contains(AppClose.Table, StringComparison.Ordinal) || p.Contains("Wix4", StringComparison.Ordinal);
        void Fails(FakeMsi msi) => Assert.Contains(MsiProblems(msi), Closing);
        Assert.DoesNotContain(MsiProblems(FakeMsi.Real()), Closing);
        Fails(FakeMsi.Real().Without(AppClose.Table, "CloseApplication", "PjCloseOpenApp"));
        Fails(FakeMsi.Real().Add(AppClose.Table, ("CloseApplication", "Another"), ("Target", PackFacts.MainExe), ("Attributes", "32"), ("TerminateExitCode", "1"), ("Timeout", "5000"), ("Sequence", "3")));
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Target", PackFacts.HelperExe));
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Condition", "NOT Installed"));
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", "42"));   // + a restart prompt
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", "41"));   // + WM_CLOSE
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", "44"));   // + an elevated close
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", "104"));   // + a question
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", "8"));   // never ended
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", "32"));   // never asked
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Attributes", ""));
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "Timeout", "60000"));
        Fails(FakeMsi.Real().Set(AppClose.Table, "CloseApplication", "PjCloseOpenApp", "TerminateExitCode", "0"));
        Fails(FakeMsi.Real().Without("CustomAction", "Action", AppClose.DeferredName));
        Fails(FakeMsi.Real().Set("CustomAction", "Action", AppClose.DeferredName, "Type", "1025"));   // impersonated: not as the system
        Fails(FakeMsi.Real().Set("CustomAction", "Action", AppClose.ActionName, "Source", "AnotherDll"));
        foreach (string action in AppClose.Actions)
        {
            Fails(FakeMsi.Real().Set("CustomAction", "Action", action, "Target", "WixSilentExec"));   // the right name, another entry point
        }
        Fails(FakeMsi.Real().Add("InstallExecuteSequence", ("Action", AppClose.DeferredName), ("Condition", ""), ("Sequence", "1503")));
        Fails(FakeMsi.Real().Without("InstallExecuteSequence", "Action", AppClose.ActionName));
        Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", AppClose.ActionName, "Condition", "NOT Installed"));
        // its place: before RemoveExistingProducts (ICE63), before InstallInitialize, or after RemoveFiles or InstallFiles
        foreach (string place in new[] { "1500", "1450", "3550", "4001", "" })
        {
            Fails(FakeMsi.Real().Set("InstallExecuteSequence", "Action", AppClose.ActionName, "Sequence", place));
        }
    }

    /// <summary>A release folder holding a stand-in setup program, and the folders reading it back would make.</summary>
    private (string Release, string ReadBack) Folders(string name, bool setup = true, string? version = null, string? extra = null)
    {
        version ??= CurrentVersion.Number;
        string release = Path.Join(_scratch, name, "releases"), readBack = Path.Join(_scratch, name, "read-back");
        Directory.CreateDirectory(release);
        // the stand-in carries our version information: a copy of the app's own build, whose version is the repository's
        if (setup) { File.Copy(typeof(PuddleJumper.App.AboutWindow).Assembly.Location, Path.Join(release, PackFacts.SetupName(version))); }
        if (extra is not null) { File.WriteAllText(Path.Join(release, extra), "x"); }
        return (release, readBack);
    }

    /// <summary>Stands in for <c>wix burn extract</c>: writes the manifest, the window and an MSI as WiX lays them out.</summary>
    internal static Func<string, string, string?> ReadBackAs(XDocument manifest, string? version = null, bool window = true, bool msi = true) => (_, into) =>
    {
        version ??= CurrentVersion.Number;
        string ba = Path.Join(into, ReleaseInspector.ReadBackWindowFolder), container = Path.Join(into, ReleaseInspector.ReadBackPackageFolder);
        Directory.CreateDirectory(ba);
        Directory.CreateDirectory(container);
        manifest.Save(Path.Join(ba, "manifest.xml"));
        if (window) { CopyRealWindow(ba); }
        if (msi) { File.WriteAllText(Path.Join(container, PackFacts.MsiName(version)), "an MSI"); }
        return null;
    };

    /// <summary>The setup window as the build made it for .NET Framework 4.8, with the files it runs with (ReleaseInspector.SetupWindowFiles).</summary>
    private static void CopyRealWindow(string into)
    {
        string from = Path.GetDirectoryName(BuiltOutput.Find(Repo.File("src/PuddleJumper.Setup/bin"), PackFacts.SetupWindow, "net48"))!;   // this configuration's, not a publish folder's
        Directory.CreateDirectory(into);
        foreach (string file in ReleaseInspector.SetupWindowFiles) { File.Copy(Path.Join(from, file), Path.Join(into, file), overwrite: true); }
    }

    /// <summary>
    /// The setup window runs on the .NET Framework 4.8 Windows has: the real 4.8 build with its files and Burn's has no problem, and each way it could be
    /// wrong is one: a file missing, a file it does not run with (a copy of .NET), a .config that names a sku (any version, 4.8's included: .NET's own message
    /// would wait for an answer, even in a quiet run) or does not name .NET Framework 4, a build for .NET 11, a manifest that does not name Windows 10.
    /// </summary>
    [Fact]
    public void SetupWindowIsFourEightWithFilesConfigAndManifest()
    {
        string folder = Path.Join(_scratch, "window");
        List<string> Check()
        {
            List<string> problems = [];
            ReleaseInspector.InspectWindowRuntime(folder, problems);
            return problems;
        }
        void Fresh()
        {
            if (Directory.Exists(folder)) { Directory.Delete(folder, recursive: true); }
            CopyRealWindow(folder);
            foreach (string burn in ReleaseInspector.BurnFiles) { File.WriteAllText(Path.Join(folder, burn), "Burn's"); }
        }

        Fresh();
        Assert.Empty(Check());
        string manifest = PackPlan.ManifestOf(Path.Join(folder, PackFacts.SetupWindow));
        Assert.StartsWith("<?xml", manifest.TrimStart('\uFEFF'), StringComparison.Ordinal);   // the manifest itself, whole
        Assert.EndsWith("</assembly>", manifest.TrimEnd('\0', '\r', '\n', ' '), StringComparison.Ordinal);

        File.Delete(Path.Join(folder, "mbanative.dll"));
        Assert.Contains(Check(), p => p.Contains("is missing mbanative.dll", StringComparison.Ordinal));

        Fresh();
        File.WriteAllText(Path.Join(folder, "System.Runtime.dll"), "a copy of .NET");
        Assert.Contains(Check(), p => p.Contains("does not run with: System.Runtime.dll", StringComparison.Ordinal));

        // the shipped .config names .NET Framework 4 and no sku (sgc-shared's src\Sgc.SetupProgram.props); one with a sku, even 4.8's, is a problem
        SetupProgramConfig.AssertNamesDotNetFramework4AndNoSku(Path.Join(folder, PackFacts.SetupWindow + ".config"));
        foreach (string sku in new[] { ".NETFramework,Version=v4.8", ".NETFramework,Version=v4.7.2" })
        {
            Fresh();
            File.WriteAllText(Path.Join(folder, PackFacts.SetupWindow + ".config"),
                $"<configuration><startup><supportedRuntime version=\"v4.0\" sku=\"{sku}\" /></startup></configuration>");
            List<string> withSku = Check();
            Assert.Contains(withSku, p => p.Contains($"names the sku '{sku}'", StringComparison.Ordinal));
            Assert.DoesNotContain(withSku, p => p.Contains("does not name one supportedRuntime", StringComparison.Ordinal));
        }
        Fresh();
        File.WriteAllText(Path.Join(folder, PackFacts.SetupWindow + ".config"),
            "<configuration><startup><supportedRuntime version=\"v2.0.50727\" /></startup></configuration>");
        Assert.Contains(Check(), p => p.Contains("does not name one supportedRuntime, .NET Framework 4 (v4.0)", StringComparison.Ordinal));
        Fresh();
        File.WriteAllText(Path.Join(folder, PackFacts.SetupWindow + ".config"),
            "<configuration><startup><supportedRuntime version=\"v4.0\" /><supportedRuntime version=\"v4.0\" /></startup></configuration>");
        Assert.Contains(Check(), p => p.Contains("does not name one supportedRuntime", StringComparison.Ordinal));
        // a second startup element is read too: its sku is not hidden behind a first one that is right
        Fresh();
        File.WriteAllText(Path.Join(folder, PackFacts.SetupWindow + ".config"),
            "<configuration><startup><supportedRuntime version=\"v4.0\" /></startup>" +
            "<startup><supportedRuntime version=\"v4.0\" sku=\".NETFramework,Version=v4.8\" /></startup></configuration>");
        List<string> twoStartups = Check();
        Assert.Contains(twoStartups, p => p.Contains("names the sku '.NETFramework,Version=v4.8'", StringComparison.Ordinal));
        Assert.Contains(twoStartups, p => p.Contains("does not name one supportedRuntime", StringComparison.Ordinal));
        // and the root must be a configuration: the same startup under another root is not one Windows reads
        Fresh();
        File.WriteAllText(Path.Join(folder, PackFacts.SetupWindow + ".config"),
            "<settings><startup><supportedRuntime version=\"v4.0\" /></startup></settings>");
        Assert.Contains(Check(), p => p.Contains(".config is not a configuration", StringComparison.Ordinal));

        Fresh();
        File.Copy(typeof(PuddleJumper.App.AboutWindow).Assembly.Location, Path.Join(folder, PackFacts.SetupWindow), overwrite: true);
        Assert.Contains(Check(), p => p.Contains("is built for '.NETCoreApp", StringComparison.Ordinal));

        // a 4.8 build without the window's manifest: the family's setup library in the window's place, 4.8 and with no manifest of its own
        Fresh();
        File.Copy(Path.Join(folder, "Sgc.Setup.dll"), Path.Join(folder, PackFacts.SetupWindow), overwrite: true);
        Assert.Equal(string.Empty, PackPlan.ManifestOf(Path.Join(folder, PackFacts.SetupWindow)));
        List<string> bare = Check();
        Assert.DoesNotContain(bare, p => p.Contains("is built for", StringComparison.Ordinal));
        Assert.Contains(bare, p => p.Contains("manifest does not name Windows 10", StringComparison.Ordinal));
        Assert.Contains(bare, p => p.Contains("manifest does not ask for per-monitor DPI", StringComparison.Ordinal));

        // a .config that is not XML, and a window cut short: each is a problem in the list, not an exception that stops the inspection
        Fresh();
        File.WriteAllText(Path.Join(folder, PackFacts.SetupWindow + ".config"), "<configuration><startup>");
        List<string> broken = Check();
        Assert.Contains(broken, p => p.Contains(".config is not XML Windows can read", StringComparison.Ordinal));
        Assert.Contains(broken, p => p.Contains("does not name one supportedRuntime", StringComparison.Ordinal));
        Fresh();
        string exe = Path.Join(folder, PackFacts.SetupWindow);
        File.WriteAllBytes(exe, File.ReadAllBytes(exe)[..512]);   // the DOS and PE headers' start, and nothing after
        Assert.Equal(string.Empty, PackPlan.TargetFrameworkOf(exe));
        Assert.Equal(string.Empty, PackPlan.ManifestOf(exe));
        List<string> cut = Check();
        Assert.Contains(cut, p => p.Contains("is built for '', not .NET Framework 4.8", StringComparison.Ordinal));
        Assert.Contains(cut, p => p.Contains("manifest does not name Windows 10", StringComparison.Ordinal));
        File.WriteAllText(exe, "not a program");
        Assert.Equal(string.Empty, PackPlan.TargetFrameworkOf(exe));
        Assert.Equal(string.Empty, PackPlan.ManifestOf(exe));
    }

    /// <summary>
    /// The setup window's manifest is read as XML, as Windows reads it: the Windows 10 GUID and PerMonitorV2 count only in their own elements and namespaces,
    /// never in a comment or another element, and per-monitor DPI version 2 only when it is the first value of the list (Windows takes the first it knows).
    /// </summary>
    [Theory]
    [InlineData("<compatibility xmlns='urn:schemas-microsoft-com:compatibility.v1'><application><supportedOS Id='" + ReleaseInspector.Windows10Id + "'/></application></compatibility>"
        + "<application xmlns='urn:schemas-microsoft-com:asm.v3'><windowsSettings><dpiAwareness xmlns='http://schemas.microsoft.com/SMI/2016/WindowsSettings'>PerMonitorV2</dpiAwareness></windowsSettings></application>", true, true)]
    [InlineData("<!-- <supportedOS Id='" + ReleaseInspector.Windows10Id + "'/> PerMonitorV2 -->", false, false)]
    [InlineData("<compatibility xmlns='urn:schemas-microsoft-com:compatibility.v1'><application><maxversiontested Id='" + ReleaseInspector.Windows10Id + "'/></application></compatibility>"
        + "<application xmlns='urn:schemas-microsoft-com:asm.v3'><windowsSettings><dpiAwareness xmlns='http://schemas.microsoft.com/SMI/2016/WindowsSettings'>PerMonitor, PerMonitorV2</dpiAwareness></windowsSettings></application>", false, false)]
    [InlineData("<compatibility><application><supportedOS Id='" + ReleaseInspector.Windows10Id + "'/></application></compatibility>"
        + "<application><windowsSettings><dpiAwareness>PerMonitorV2</dpiAwareness></windowsSettings></application>", false, false)]
    [InlineData("<application xmlns='urn:schemas-microsoft-com:asm.v3'><windowsSettings><dpiAwareness xmlns='http://schemas.microsoft.com/SMI/2016/WindowsSettings'> PerMonitorV2 , PerMonitor</dpiAwareness></windowsSettings></application>", false, true)]
    public void TheWindowsManifestCountsOnlyWhatWindowsReads(string inside, bool windows10, bool perMonitorV2)
    {
        List<string> problems = [];
        string manifest = "\uFEFF<?xml version='1.0' encoding='UTF-8' standalone='yes'?><assembly manifestVersion='1.0' xmlns='urn:schemas-microsoft-com:asm.v1'>" + inside + "</assembly>\0\0";
        Assert.Equal((windows10, perMonitorV2), ReleaseInspector.WindowManifestSettings(manifest, problems));
        Assert.Empty(problems);

        Assert.Equal((false, false), ReleaseInspector.WindowManifestSettings("<assembly>" + inside, problems));
        Assert.Contains(problems, p => p.Contains("manifest is not XML Windows can read", StringComparison.Ordinal));
    }

    /// <summary>A runtime settings file that names more folders to load libraries from is refused, like one that asks for an installed .NET.</summary>
    [Fact]
    public void ExtraProbingPathsAreAProblem()
    {
        Directory.CreateDirectory(_scratch);
        string settings = Path.Join(_scratch, "Probe.runtimeconfig.json");
        const string Good = """{ "runtimeOptions": { "includedFrameworks": [ { "name": "Microsoft.NETCore.App", "version": "11.0.0" } ], "configProperties": { "System.StartupHookProvider.IsSupported": false } } }""";
        File.WriteAllText(settings, Good);
        Assert.Empty(PackPlan.RuntimeSettingsProblems(settings));
        File.WriteAllText(settings, Good.Replace("\"configProperties\"", "\"additionalProbingPaths\": [ \"C:\\\\Users\\\\Public\" ], \"configProperties\"", StringComparison.Ordinal));
        Assert.Contains(PackPlan.RuntimeSettingsProblems(settings), p => p.Contains("additionalProbingPaths", StringComparison.Ordinal));
    }

    /// <summary>The release it is asked to read is never in the folder it empties, whatever the folders are called.</summary>
    [Theory]
    [InlineData(@"work\read-back")]
    [InlineData("work")]
    [InlineData(@"work\kept")]
    [InlineData(".")]
    public void InspectNeverDeletesTheReleaseItReads(string release)
    {
        string root = Path.Join(_scratch, "inspect-" + Guid.NewGuid().ToString("N")), work = Path.Join(root, "work"), folder = Path.GetFullPath(Path.Join(root, release));
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(work);
        File.WriteAllText(Path.Join(work, PackPlan.WorkMarker), "a work folder this program made");
        AssertInspectLeavesAlone(folder, work, folder);
    }

    /// <summary>Asks for the release in <paramref name="folder"/>, by the name <paramref name="asked"/>, to be inspected: refused, with nothing in it deleted or added.</summary>
    private static void AssertInspectLeavesAlone(string folder, string work, string asked)
    {
        string setup = Path.Join(folder, PackFacts.SetupName(CurrentVersion.Number)), beside = Path.Join(folder, "SHA256SUMS.txt");
        File.WriteAllText(setup, "the release");
        File.WriteAllText(beside, "its list");
        string[] before = [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        Assert.Contains("must be apart from the release folder", PackPlan.InspectProblem(new PackRequest(CurrentVersion.Number, folder, asked, work, Repo.Root)), StringComparison.Ordinal);
        Assert.Equal(2, global::PjPack.Program.Main(["inspect", "--version", CurrentVersion.Number, "--out", asked, "--work", work]));
        Assert.Equal(before, Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal));
        Assert.Equal(("the release", "its list"), (File.ReadAllText(setup), File.ReadAllText(beside)));
    }

    /// <summary>One folder under two names is one folder: a junction, a drive letter's own root, and the longest form of a path.</summary>
    [Fact]
    public void InspectTellsOneFolderUnderTwoNames()
    {
        string root = Path.Join(_scratch, "two-names"), work = Path.Join(root, "work"), readBack = Path.Join(work, "read-back"), release = Path.Join(root, "release"), toReadBack = Path.Join(root, "to-read-back"), toRelease = Path.Join(root, "to-release");
        Directory.CreateDirectory(readBack);
        Directory.CreateDirectory(release);
        File.WriteAllText(Path.Join(work, PackPlan.WorkMarker), "a work folder this program made");
        Junction(toReadBack, readBack);
        Junction(toRelease, release);
        AssertInspectLeavesAlone(readBack, work, toReadBack);
        AssertInspectLeavesAlone(readBack, work, @"\\?\" + readBack);
        AssertInspectLeavesAlone(release, Path.Join(toRelease, "work"), release);      // a work folder not there yet, inside the release
        AssertInspectLeavesAlone(release, @"\\?\" + Path.Join(release, "work"), release);
        // a link inside the work folder leads out of it, and goes with it all the same
        string inside = Path.Join(work, "out");
        Junction(inside, release);
        AssertInspectLeavesAlone(release, work, inside);
        Assert.True(Directory.Exists(inside));
        // by whatever names the two are given
        Junction(inside + "-2", release);
        string toWork = Path.Join(root, "to-work");
        Junction(toWork, work);
        AssertInspectLeavesAlone(release, work, @"\\?\" + inside);
        AssertInspectLeavesAlone(release, toWork, inside);
        AssertInspectLeavesAlone(release, work, Path.Join(toWork, "out-2"));
        Assert.True(Directory.Exists(inside) && Directory.Exists(inside + "-2"));
        // a network name for a folder of this PC cannot be told to be that folder
        Assert.Contains("network path", Assert.Throws<IOException>(() => FinalPath.Of(@"\\localhost\" + root.Replace(':', '$'))).Message, StringComparison.Ordinal);
        string drive = Path.GetPathRoot(root)!;
        Assert.True(FinalPath.IsInside(root, drive) && !FinalPath.IsInside(drive, root) && FinalPath.IsInside(drive, drive));
        Assert.False(FinalPath.IsInside(release + "-2", release));

        static void Junction(string link, string target)
        {
            using System.Diagnostics.Process made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Join(Environment.SystemDirectory, "cmd.exe"), $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
            _ = made.StandardOutput.ReadToEnd();
            made.WaitForExit();
            Assert.Equal(0, made.ExitCode);
        }
    }

    /// <summary>The inspector itself refuses too, whoever calls it.</summary>
    [Fact]
    public void TheInspectorNeverEmptiesTheReleaseFolder()
    {
        string root = Path.Join(_scratch, "linked"), readBack = Path.Join(root, "read-back"), setup = Path.Join(readBack, PackFacts.SetupName(CurrentVersion.Number));
        Directory.CreateDirectory(readBack);
        File.WriteAllText(setup, "the release");
        Inspection found = ReleaseInspector.Inspect(readBack, CurrentVersion.Number, readBack, (_, _) => throw new InvalidOperationException("not reached"), _ => FakeMsi.Real());
        Assert.Contains("hold one another", Assert.Single(found.Problems), StringComparison.Ordinal);
        Assert.Equal("the release", File.ReadAllText(setup));
    }

    [Fact]
    public void AGoodReleaseHasNoProblemAndFreesTheMsi()
    {
        (string release, string readBack) = Folders("good");
        FakeMsi msi = FakeMsi.Real();
        Inspection result = ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest()), _ => msi);
        Assert.Empty(result.Problems);
        Assert.Equal(1, msi.Disposals);
        Assert.Contains(result.Report, l => l.StartsWith("The setup program to publish: " + PackFacts.SetupName(CurrentVersion.Number) + ", SHA-256 ", StringComparison.Ordinal));
        Assert.Contains(result.Report, l => l.StartsWith("The MSI inside: ", StringComparison.Ordinal));
    }

    /// <summary>A publish folder with the files given, and a stand-in for <c>msiexec /a</c> that lays the files given out as Windows Installer does.</summary>
    private (string Publish, Func<string, string, string?> TakeOut) Compared(string name, (string Path, string Text)[] published, (string Path, string Text)[] inMsi)
    {
        string publish = Path.Join(_scratch, name, "publish");
        foreach ((string path, string text) in published) { Write(Path.Join(publish, path), text); }
        return (publish, (_, into) =>
        {
            foreach ((string path, string text) in inMsi) { Write(Path.Join(into, "PFiles64", PackFacts.FolderName, "current", path), text); }
            File.WriteAllText(Path.Join(into, PackFacts.MsiName(CurrentVersion.Number)), "msiexec leaves a copy of the MSI here");
            return null;
        });
        static void Write(string file, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }

    [Fact]
    public void MsiFilesMustMatchThePublishFolder()
    {
        (string Path, string Text)[] layout = [(PackFacts.MainExe, "app"), (@"snowflake\sgc-snowflake.exe", "proxy")];
        (string release, string readBack) = Folders("same");
        (string publish, Func<string, string, string?> takeOut) = Compared("same", layout, layout);
        Inspection same = ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest()), _ => FakeMsi.Real(), publish, takeOut);
        Assert.Empty(same.Problems);
        Assert.Contains("The MSI's 2 files are byte for byte the publish folder's.", same.Report);

        (release, readBack) = Folders("stale");
        (publish, takeOut) = Compared("stale", layout, [(PackFacts.MainExe, "an older app"), (@"snowflake\sgc-snowflake.exe", "proxy"), ("Old.dll", "x")]);
        List<string> problems = [.. ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest()), _ => FakeMsi.Real(), publish, takeOut).Problems];
        Assert.Equal(
            [
                "Old.dll is in the MSI but not in the publish folder.",
                PackFacts.MainExe + " in the MSI is not the published file: the MSI was built from something else.",
            ], problems);

        (release, readBack) = Folders("missing");
        (publish, takeOut) = Compared("missing", layout, [(PackFacts.MainExe, "app")]);
        Assert.Equal([@"snowflake\sgc-snowflake.exe is in the publish folder but not in the MSI."],
            ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest()), _ => FakeMsi.Real(), publish, takeOut).Problems);

        (release, readBack) = Folders("not-out");
        Assert.Equal(["The MSI's files could not be taken out to compare: msiexec /a ended with code 1603."],
            ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest()), _ => FakeMsi.Real(), publish, (_, _) => "msiexec /a ended with code 1603.").Problems);
    }

    [Fact]
    public void PackComparesTheMsiWithThePublishFolderAndInspectAloneCannot()
    {
        string program = File.ReadAllText(Repo.File("tools/PjPack/Program.cs"));
        Assert.Contains("() => Inspect(request, compare: true)", program, StringComparison.Ordinal);
        Assert.Contains("Inspect(request, compare: false)", program, StringComparison.Ordinal);
        Assert.Contains("\"msiexec.exe\"", program, StringComparison.Ordinal);
        Assert.Contains("/a ", program, StringComparison.Ordinal);   // the administrative extraction, which installs nothing
        // PjPackDefenderTests: a setup program that did not pass is taken out again
    }

    [Fact]
    public void AnExtraFileInTheReleaseFolderIsAProblem()
    {
        (string release, string readBack) = Folders("extra", extra: PackFacts.MsiName(CurrentVersion.Number));
        Inspection result = ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest()), _ => FakeMsi.Real());
        Assert.Contains(result.Problems, p => p.Contains("only " + PackFacts.SetupName(CurrentVersion.Number) + " is published", StringComparison.Ordinal));
    }

    [Fact]
    public void AMissingOrUnreadableSetupStopsTheCheck()
    {
        (string release, string readBack) = Folders("none", setup: false);
        Assert.Contains(ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, (_, _) => throw new InvalidOperationException("not reached"), _ => throw new InvalidOperationException("not reached")).Problems,
            p => p.Contains("is not in the release folder", StringComparison.Ordinal));
        (string release2, string readBack2) = Folders("unreadable");
        Inspection failed = ReleaseInspector.Inspect(release2, CurrentVersion.Number, readBack2, (_, _) => "it is not a bundle", _ => throw new InvalidOperationException("not reached"));
        Assert.Contains(failed.Problems, p => p.Contains("could not be read back: it is not a bundle", StringComparison.Ordinal));
    }

    [Fact]
    public void AMissingWindowOrMsiOrWrongVersionIsAProblem()
    {
        (string release, string readBack) = Folders("no-window");
        Assert.Contains(ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest(), window: false), _ => FakeMsi.Real()).Problems, p => p.Contains("does not carry " + PackFacts.SetupWindow, StringComparison.Ordinal));
        (release, readBack) = Folders("no-msi");
        Assert.Contains(ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest(), msi: false), _ => FakeMsi.Real()).Problems, p => p.Contains("does not carry " + PackFacts.MsiName(CurrentVersion.Number), StringComparison.Ordinal));
        (release, readBack) = Folders("other-version", version: "0.0.1");
        List<string> other = [.. ReleaseInspector.Inspect(release, "0.0.1", readBack, ReadBackAs(Manifest("0.0.1"), "0.0.1"), _ => FakeMsi.Real("0.0.1")).Problems];
        Assert.Contains(other, p => p.Contains("says it is version", StringComparison.Ordinal));   // the stand-in program is the repository's version, not 0.0.1
        Assert.Contains(other, p => p.Contains("was built as", StringComparison.Ordinal));
    }

    [Fact]
    public void AnOldMsiInTheReadBackFolderIsIgnored()
    {
        (string release, string readBack) = Folders("stale");
        Directory.CreateDirectory(Path.Join(readBack, ReleaseInspector.ReadBackPackageFolder));
        File.WriteAllText(Path.Join(readBack, ReleaseInspector.ReadBackPackageFolder, PackFacts.MsiName(CurrentVersion.Number)), "an old MSI");
        Inspection result = ReleaseInspector.Inspect(release, CurrentVersion.Number, readBack, ReadBackAs(Manifest(), msi: false), _ => FakeMsi.Real());
        Assert.Contains(result.Problems, p => p.Contains("does not carry", StringComparison.Ordinal));
    }
}

/// <summary>The version the repository builds (Directory.Build.props), read as the pack reads it.</summary>
internal static class CurrentVersion
{
    public static string Number { get; } = PackPlan.VersionFromProps(File.ReadAllText(Repo.File("Directory.Build.props"))) ?? throw new InvalidOperationException("Directory.Build.props has no version.");
}
