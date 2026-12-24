// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The pack step's Microsoft Defender scan (#276): only a clean scan lets a pack go on. The scan, the builds and the reading back are stand-ins here, so
/// nothing asks this PC's Defender anything; one test runs the real script on a path that is not there, to see that it is started as it must be.
/// </summary>
public sealed class PjPackDefenderTests : IDisposable
{
    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly PackRequest _request;
    private readonly List<string> _did = [];

    private const string Pass = "Microsoft Defender check of the release files\r\nResult: PASS\r\nTime: 2026-12-22T00:00:00Z\r\n";

    private const string Detected = """
        Microsoft Defender check of the release files
        Result: DETECTED
        Time: 2026-12-22T00:00:00Z
        Defender: platform 4.18.26110.5, engine 1.1.26110.6, security intelligence 1.465.77.0 (updated 2026-12-22T00:00:00Z)
        - publish: DETECTED: Trojan:Win32/Wacatac.B!ml
          Threat               : Trojan:Win32/Wacatac.B!ml
              file             : publish\PuddleJumper.Elevated.exe
        """;

    public PjPackDefenderTests()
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
        _request = new PackRequest(CurrentVersion.Number, publish, Path.Combine(_scratch, "releases"), Path.Combine(_scratch, "work"), Repo.Root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Built => Path.Combine(PackPlan.BundleDir(_request), PackFacts.SetupName(_request.Version));

    private string Put => Path.Combine(_request.OutputDir, PackFacts.SetupName(_request.Version));

    private string Launcher => Path.Combine(_request.PublishDir, PackFacts.HelperExe);

    private static int Clean(string path, string record)
    {
        File.WriteAllText(record, Pass);
        return 0;
    }

    private static int Hit(string path, string record)
    {
        File.WriteAllText(record, Detected);
        return 1;
    }

    /// <summary>Packs with stand-ins: the exit code and what was said on the error stream.</summary>
    private (int Exit, string Said) Pack(Func<string, string, int> scan, Action<PackStep>? building = null, int inspected = 0)
    {
        TextWriter was = Console.Error;
        using StringWriter said = new();
        Console.SetError(said);
        try
        {
            int exit = PjPack.Program.Pack(_request, new PjPack.Program.PackTools(
                (path, record) => { _did.Add("scan " + Path.GetRelativePath(_scratch, path)); return scan(path, record); },
                step =>
                {
                    _did.Add("build");
                    Directory.CreateDirectory(PackPlan.SetupWindowDir(_request));
                    Directory.CreateDirectory(PackPlan.BundleDir(_request));
                    File.WriteAllText(Built, "a setup program");
                    building?.Invoke(step);
                    return 0;
                },
                () => { _did.Add("inspect"); return inspected; }));
            return (exit, said.ToString());
        }
        finally { Console.SetError(was); }
    }

    [Fact]
    public void ACleanScanOfTheLayoutTheSetupProgramAndWhatIsInItPacks()
    {
        (int exit, string said) = Pack(Clean);
        Assert.Equal(string.Empty, said);
        Assert.Equal(0, exit);
        Assert.Equal(["scan publish", "build", "build", "build", @"scan work\setup\" + PackFacts.SetupName(_request.Version), "inspect", @"scan work\read-back"], _did);
        Assert.True(File.Exists(Put));
    }

    [Fact]
    public void ASetupProgramNotAsDesignedIsTakenOutAgain()
    {
        (int exit, string said) = Pack(Clean, inspected: 2);
        Assert.Equal(2, exit);
        Assert.Equal("inspect", _did[^1]);
        Assert.Contains("was taken out of", said, StringComparison.Ordinal);
        Assert.False(File.Exists(Put));
    }

    [Fact]
    public void ADetectionStopsBeforeAnythingIsBuiltAndNamesFileThreatAndDefinitions()
    {
        (int exit, string said) = Pack(Hit);
        Assert.Equal(2, exit);
        Assert.Equal(@"Not packed: Microsoft Defender found Trojan:Win32/Wacatac.B!ml in the publish folder, in publish\PuddleJumper.Elevated.exe. Its security intelligence is 1.465.77.0.", said.Trim());
        Assert.Equal(["scan publish"], _did);
        Assert.False(File.Exists(Put));
    }

    [Theory]
    [InlineData("setup", false)]
    [InlineData("read-back", true)]
    public void ADetectionInWhatWasBuiltLeavesNothingOut(string where, bool inspected)
    {
        (int exit, string said) = Pack((path, record) => Path.GetFileName(record) == where + ".txt" ? Hit(path, record) : Clean(path, record));
        Assert.Equal(2, exit);
        Assert.Contains("Microsoft Defender found Trojan:Win32/Wacatac.B!ml", said, StringComparison.Ordinal);
        Assert.False(File.Exists(Put));
        Assert.Equal(inspected, _did.Contains("inspect"));
    }

    /// <summary>Defender may be holding the very file it found something in, so it cannot be deleted: the pack says so.</summary>
    [Fact]
    public void ASetupProgramThatCannotBeTakenOutAgainIsSaidToBeStillThere()
    {
        List<FileStream> held = [];
        try
        {
            (int exit, string said) = Pack((path, record) =>
            {
                if (Path.GetFileName(record) != "read-back.txt") { return Clean(path, record); }
                held.Add(new FileStream(Put, FileMode.Open, FileAccess.Read, FileShare.None));
                return Hit(path, record);
            });
            Assert.Equal(2, exit);
            Assert.Contains("Microsoft Defender found", said, StringComparison.Ordinal);
            Assert.Contains(Put + " is still there and could not be deleted. Do not publish it.", said, StringComparison.Ordinal);
        }
        finally { held.ForEach(file => file.Dispose()); }
    }

    [Fact]
    public void AFileInTheWayIsSaidPlainlyAndLeavesNothingOut()
    {
        (int exit, string said) = Pack(Clean, _ => File.WriteAllText(_request.OutputDir, "a file where the folder goes"));
        Assert.Equal(2, exit);
        Assert.StartsWith("Not packed: ", said, StringComparison.Ordinal);
        Assert.False(File.Exists(Put));
    }

    /// <summary>A launcher Defender blocks cannot be read, so it seemed to have no version information (#272). Defender's word comes first.</summary>
    [Fact]
    public void ALauncherThatCannotBeReadIsNamedByDefenderNotCalledUnversioned()
    {
        using FileStream held = new(Launcher, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        (int exit, string said) = Pack(Hit);
        Assert.Equal(2, exit);
        Assert.Contains("Microsoft Defender found", said, StringComparison.Ordinal);
        Assert.DoesNotContain("version information", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, null, "no clean result")]                                                       // ended well and wrote nothing: it scanned nothing
    [InlineData(0, "Result: NOT CHECKED\r\nWhy: Defender is off.\r\n", "Defender is off.")]
    [InlineData(0, "Result: DETECTED\r\n", "found something (it gave no name)")]
    [InlineData(0, "Result: PASS\r\nResult: DETECTED\r\n", "found something")]
    [InlineData(0, "  Result: PASS\r\n", "no clean result")]                                       // Defender's own words, which the script keeps two spaces in
    [InlineData(1, "Result: PASS\r\n", "ended with code 1")]
    [InlineData(1, null, "ended with code 1")]                                                     // Windows PowerShell's own faults end so too: not called a detection
    [InlineData(2, "Result: NOT CHECKED\r\nWhy: The definitions could not be updated.\r\n", "The definitions could not be updated.")]
    [InlineData(-1, "Result: PASS\r\n", "did not end in time")]
    [InlineData(-196608, null, "ended with code -196608")]                                         // the script is not there
    public void AnythingButACleanScanStopsThePack(int code, string? record, string said)
    {
        Assert.Contains(said, Assert.Single(DefenderScan.Read("the publish folder", code, record)), StringComparison.Ordinal);
        (int exit, _) = Pack((_, to) => { if (record is not null) { File.WriteAllText(to, record); } return code; });
        Assert.Equal(2, exit);
        Assert.Equal(["scan publish"], _did);
    }

    [Fact]
    public void ARecordLeftFromAnEarlierScanIsNotRead()
    {
        string record = Path.Combine(_scratch, "old.txt");
        File.WriteAllText(record, Pass);
        Assert.NotEmpty(DefenderScan.Problems("it", _scratch, record, (_, _) => 0));
        Assert.False(File.Exists(record));
    }

    [Fact]
    public void AScanThatCannotBeStartedStopsThePack()
    {
        (int exit, string said) = Pack((_, _) => throw new System.ComponentModel.Win32Exception(2));
        Assert.Equal(2, exit);
        Assert.Contains("could not be made", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("while it was scanned")]
    [InlineData("while it was built")]
    public void AFileChangedAfterItWasLookedAtStopsThePack(string when)
    {
        void Swap() => File.WriteAllText(Path.Combine(_request.PublishDir, "LICENSE"), "another file");
        (int exit, string said) = Pack(
            (path, record) => { if (when == "while it was scanned" && path == _request.PublishDir) { Swap(); } return Clean(path, record); },
            _ => { if (when == "while it was built") { Swap(); } });
        Assert.Equal(2, exit);
        Assert.Contains("LICENSE is not known to be the file Microsoft Defender scanned", said, StringComparison.Ordinal);
        Assert.False(File.Exists(Put));
    }

    [Fact]
    public void ASetupProgramSwappedWhileItWasScannedIsNotPutOut()
    {
        (int exit, string said) = Pack((path, record) => { if (path == Built) { File.WriteAllText(Built, "another program"); } return Clean(path, record); });
        Assert.Equal(2, exit);
        Assert.Contains(PackFacts.SetupName(_request.Version) + " is not known to be the file Microsoft Defender scanned", said, StringComparison.Ordinal);
        Assert.False(File.Exists(Put));
        Assert.DoesNotContain("inspect", _did);
    }

    [Fact]
    public void AFileThatCouldNotBeReadIsNeverTakenForTheSameOne()
    {
        Dictionary<string, string?> unread = new() { ["a.dll"] = null }, one = new() { ["a.dll"] = "1" };
        Assert.Single(DefenderScan.Changed(unread, unread));
        Assert.Empty(DefenderScan.Changed(one, one));
        Assert.Single(DefenderScan.Changed(one, new Dictionary<string, string?>()));                                    // taken away, as by Defender
        Assert.Single(DefenderScan.Changed(one, new Dictionary<string, string?> { ["a.dll"] = "1", ["b.dll"] = "2" }));  // added
    }

    /// <summary>The script is started with these very arguments: a path that is not there ends it with 2 and a record that says why, before it looks for Defender.</summary>
    [Fact]
    public void TheRealScriptTakesTheArgumentsItIsGiven()
    {
        string record = Path.Combine(_scratch, "a folder", "record.txt"), missing = Path.Combine(_scratch, "not there [1]") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in DefenderScan.Arguments(Repo.Root, missing, record)) { start.ArgumentList.Add(a); }
        _ = start.Environment.Remove("PSModulePath");
        IReadOnlyList<string> problems = DefenderScan.Problems("it", missing, record, (_, _) =>
        {
            using Process process = Process.Start(start)!;
            Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)));
            return process.ExitCode;
        });
        Assert.Contains("There is no file or folder", Assert.Single(problems), StringComparison.Ordinal);
        Assert.EndsWith("not there [1].", problems[0], StringComparison.Ordinal);   // the whole path, with no quote or separator left on it
        Assert.Contains("Result: NOT CHECKED", File.ReadAllText(record), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingInThePackerChangesDefender()
    {
        foreach (string file in Directory.EnumerateFiles(Repo.File("tools/PjPack"), "*.cs").Append(Repo.File("tools/Test-Defender.ps1")))
        {
            string text = File.ReadAllText(file);
            foreach (string word in new[] { "Set-MpPreference", "Add-MpPreference", "Remove-MpPreference", "Remove-MpThreat", "-Restore", "-RemoveDefinitions" })
            {
                Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), $"{Path.GetFileName(file)} names {word}");
            }
        }
    }
}
