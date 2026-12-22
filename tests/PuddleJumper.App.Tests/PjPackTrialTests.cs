// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A trial (<c>PjPack trial</c>, #310) is built and looked at as a pack is and never scanned by Microsoft Defender, so nothing may take it for a release: by
/// its name, and under another name by the mark in its copyright line. The release gate and the installer test of a release refuse one too
/// (sgc-shared, <c>tests\Lifecycle.Tests.ps1</c>).
/// </summary>
public sealed class PjPackTrialTests : IDisposable
{
    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly PackRequest _request;

    public PjPackTrialTests()
    {
        string publish = Path.Combine(_scratch, "publish");
        foreach (string file in PackFacts.LayoutFiles)
        {
            string path = Path.Combine(publish, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { File.Copy(typeof(PuddleJumper.App.AboutWindow).Assembly.Location, path, overwrite: true); }
            else if (file.EndsWith(".runtimeconfig.json", StringComparison.Ordinal)) { File.WriteAllText(path, FakeLayout.SelfContainedSettings()); }
            else if (file.EndsWith(".deps.json", StringComparison.Ordinal)) { File.WriteAllText(path, FakeLayout.DependencyList(file[..^".deps.json".Length])); }
            else { File.WriteAllText(path, "stand-in for " + file); }
        }
        _request = new PackRequest(CurrentVersion.Number, publish, Path.Combine(_scratch, "out"), Path.Combine(_scratch, "work"), Repo.Root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Name => PackFacts.SetupName(_request.Version);

    /// <summary>A real program with this copyright line, made by the C# compiler Windows has built in.</summary>
    private string Program(string name, string copyright)
    {
        string source = Path.Combine(_scratch, "p.cs"), made = Path.Combine(_scratch, name);
        File.WriteAllText(source, $"[assembly: System.Reflection.AssemblyCopyright(\"{copyright}\")] public static class P {{ public static void Main() {{ }} }}");
        ProcessStartInfo start = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (string a in new[] { "/nologo", "/target:exe", "/out:" + made, source }) { start.ArgumentList.Add(a); }
        using Process csc = Process.Start(start)!;
        string said = csc.StandardOutput.ReadToEnd();
        Assert.True(csc.WaitForExit(TimeSpan.FromMinutes(1)) && csc.ExitCode == 0, said);
        return made;
    }

    private (int Exit, string Said) Trial(PackRequest request, params string[] problems)
    {
        TextWriter was = Console.Error;
        using StringWriter said = new();
        Console.SetError(said);
        try
        {
            int exit = TrialPack.Run(request, new TrialPack.TrialTools(
                step =>
                {
                    Directory.CreateDirectory(PackPlan.BundleDir(request));
                    File.WriteAllText(Path.Combine(PackPlan.BundleDir(request), Name), "a setup program");
                    string own = Path.Combine(request.WorkDir, "obj", "setup");   // WiX keeps one of its own
                    Directory.CreateDirectory(own);
                    File.WriteAllText(Path.Combine(own, Name), "a setup program");
                    return 0;
                },
                folder =>
                {
                    Assert.Equal([Name], Directory.EnumerateFiles(folder).Select(Path.GetFileName));   // alone, under the name a release has
                    return new Inspection([], problems);
                }));
            return (exit, said.ToString());
        }
        finally { Console.SetError(was); }
    }

    [Fact]
    public void ATrialIsAPacksOwnBuildWithTheMarkAndAPackNeverHasIt()
    {
        IReadOnlyList<PackStep> pack = PackPlan.Steps(_request), trial = TrialPack.Steps(_request);
        Assert.Equal(pack.Count, trial.Count);
        for (int i = 0; i < pack.Count - 1; i++) { Assert.Equal(pack[i].Arguments, trial[i].Arguments); }
        Assert.Equal([.. pack[^1].Arguments, TrialPack.MarkProperty], trial[^1].Arguments);
        Assert.DoesNotContain(pack.SelectMany(s => s.Arguments), a => a.Contains("Trial", StringComparison.OrdinalIgnoreCase));
        // and the mark the build writes is the one every look for
        string source = File.ReadAllText(Repo.File("installer/Bundle.wxs"));
        Assert.Contains("<?if $(var.Trial) = \"yes\" ?>", source, StringComparison.Ordinal);
        Assert.Contains("SetupCopyright = \"" + PackFacts.TrialMark + ".", source, StringComparison.Ordinal);
        Assert.Contains("Copyright=\"$(var.SetupCopyright)\"", source, StringComparison.Ordinal);
        Assert.Contains("Trial=$(PjTrial)", File.ReadAllText(Repo.File("installer/PuddleJumper.Bundle.wixproj")), StringComparison.Ordinal);
    }

    [Fact]
    public void ATrialIsPutOutUnderATrialsNameAlone()
    {
        (int exit, string said) = Trial(_request, PackFacts.TrialRefusal(Name));
        Assert.True(exit == 0, said);
        Assert.Equal([PackFacts.TrialSetupName(_request.Version)], Directory.EnumerateFileSystemEntries(_request.OutputDir).Select(Path.GetFileName));
        Assert.Empty(Directory.EnumerateFiles(_request.WorkDir, Name, SearchOption.AllDirectories));   // no copy stays under a release's name
        Assert.EndsWith("-trial.exe", PackFacts.TrialSetupName(_request.Version), StringComparison.Ordinal);
    }

    [Fact]
    public void ATrialWithoutItsMarkOrWithAnythingElseWrongIsNotMade()
    {
        (int exit, string said) = Trial(_request);   // nothing wrong with it: then it is not marked, and could pass for a release
        Assert.Equal(2, exit);
        Assert.Contains("does not carry the mark of a trial", said, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(_request.WorkDir, Name, SearchOption.AllDirectories));   // least of all one that could pass for a release
        (exit, said) = Trial(_request, PackFacts.TrialRefusal(Name), "The setup program is not 64-bit.");
        Assert.Equal(2, exit);
        Assert.Contains("not 64-bit", said, StringComparison.Ordinal);
        Assert.False(Directory.Exists(_request.OutputDir));
    }

    [Fact]
    public void ATrialNeverGoesInTheFolderOfTheReleases()
    {
        string releases = Path.Combine(Repo.Root, "dist", "PuddleJumper", "releases");
        Assert.Single(TrialPack.OutputProblems(_request with { OutputDir = releases + Path.DirectorySeparatorChar }));
        Assert.Single(TrialPack.OutputProblems(_request with { OutputDir = Path.Combine(releases, "a folder in it") }));
        Assert.Empty(TrialPack.OutputProblems(_request with { OutputDir = releases + "-not" }));
        Assert.Empty(TrialPack.OutputProblems(_request));
        (int exit, string said) = Trial(_request with { OutputDir = releases }, PackFacts.TrialRefusal(Name));
        Assert.Equal(2, exit);
        Assert.Contains("never goes in the folder of the releases", said, StringComparison.Ordinal);
    }

    [Fact]
    public void TheInspectionRefusesATrialByItsNameAndByItsMark()
    {
        string marked = Program("renamed.exe", PackFacts.TrialMark + ". Copyright (C) 2026 a test"), plain = Program("PuddleJumperSetup-1.2.3.exe", "Copyright (C) 2026 a test");
        Assert.True(PackPlan.IsTrial(marked));
        Assert.False(PackPlan.IsTrial(plain));
        string named = Path.Combine(_scratch, "PuddleJumperSetup-1.2.3-trial.exe");
        File.Copy(plain, named);
        Assert.True(PackPlan.IsTrial(named));

        // under a release's very name, in a folder of its own
        Directory.CreateDirectory(_request.OutputDir);
        File.Copy(marked, Path.Combine(_request.OutputDir, Name));
        Inspection found = ReleaseInspector.Inspect(_request.OutputDir, _request.Version, Path.Combine(_scratch, "read"), (_, _) => "not read in this test", _ => throw new InvalidOperationException());
        Assert.Contains(PackFacts.TrialRefusal(Name), found.Problems);
        File.Copy(plain, Path.Combine(_request.OutputDir, Name), overwrite: true);
        Assert.DoesNotContain(PackFacts.TrialRefusal(Name), ReleaseInspector.Inspect(_request.OutputDir, _request.Version, Path.Combine(_scratch, "read"), (_, _) => "not read in this test", _ => throw new InvalidOperationException()).Problems);
    }

    /// <summary>The script that writes SHA256SUMS.txt, a release's last step, stops at a trial before it does anything else.</summary>
    [Theory]
    [InlineData("PuddleJumperSetup-1.2.3-trial.exe", "Copyright (C) 2026 a test")]
    [InlineData("PuddleJumperSetup-1.2.3.exe", "Trial build, not for release. Copyright (C) 2026 a test")]
    public async Task TheReleaseSumsRefuseATrial(string name, string copyright)
    {
        string setup = Program(name, copyright), sums = Path.Combine(_scratch, "SHA256SUMS.txt");
        File.WriteAllText(sums, new string('A', 64) + "  from an earlier run");
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (string a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Repo.File("tools/Get-ReleaseSums.ps1"), "-Setup", setup, "-Out", sums }) { start.ArgumentList.Add(a); }
        _ = start.Environment.Remove("PSModulePath");
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync(), output = process.StandardOutput.ReadToEndAsync();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)));
        string said = System.Text.RegularExpressions.Regex.Replace(await error + await output, @"\s+", " ");
        Assert.NotEqual(0, process.ExitCode);
        Assert.Contains("is a trial build, never for release", said, StringComparison.Ordinal);
        Assert.False(File.Exists(sums));
    }
}
