// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using Xunit.Sdk;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's setup window as the setup program ships it (#130): the .NET Framework 4.8 build, run on 4.8 with Puddle Jumper's own words and mark by the
/// shared library's Sgc.Setup.Net48Run, shows every screen of every job in the light, dark and high contrast sets. The rest of the setup tests run the .NET 11 build.
/// </summary>
public sealed class PjSetupNet48Tests
{
    [Fact]
    public void TheBuildItRunsIsThisConfigurationsAndNeverAPublishFolders()
    {
        string bin = Path.Combine(Path.GetTempPath(), "pj-built-" + Guid.NewGuid().ToString("N"));
        string other = BuiltOutput.Configuration == "Debug" ? "Release" : "Debug";
        try
        {
            // no bin at all (a clean tree): the test says to build first, as a failed check and not a DirectoryNotFoundException
            XunitException none = Assert.ThrowsAny<XunitException>(() => BuiltOutput.Find(bin, "Setup.exe", "net48"));
            Assert.Contains("build the solution first", none.Message, StringComparison.Ordinal);
            string mine = Path.Combine(bin, BuiltOutput.Configuration, "net48", "win-x64", "Setup.exe");
            string[] newer = [Path.Combine(bin, other, "net48", "win-x64", "Setup.exe"), Path.Combine(bin, BuiltOutput.Configuration, "net48", "win-x64", "publish", "Setup.exe"),
                Path.Combine(bin, BuiltOutput.Configuration, "net11.0-windows", "Setup.exe")];
            foreach (string f in newer.Prepend(mine)) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "a build"); }
            File.SetLastWriteTimeUtc(mine, DateTime.UtcNow.AddHours(-1));
            foreach (string f in newer) { File.SetLastWriteTimeUtc(f, DateTime.UtcNow); }   // each newer, and none of them the one to run
            Assert.Equal(mine, BuiltOutput.Find(bin, "Setup.exe", "net48"));
            File.Delete(mine);
            Assert.ThrowsAny<XunitException>(() => BuiltOutput.Find(bin, "Setup.exe", "net48"));   // only the other configuration's or a publish folder's: not used
        }
        finally
        {
            if (Directory.Exists(bin)) { Directory.Delete(bin, recursive: true); }
        }
    }

    /// <summary>
    /// The setup program takes the family's configuration (sgc-shared's src\Sgc.SetupProgram.props), and nothing of its own: built, its .config names .NET
    /// Framework 4 (v4.0) and no sku, so on a PC without 4.8 it starts and the family's own check stops it, rather than .NET's message waiting for an answer.
    /// What that run does on such a PC is still to be seen on the Windows 10 LTSC 1809 test machine (#117).
    /// </summary>
    [Fact]
    public void TheSetupProgramTakesTheFamilysConfigurationWithNoSku()
    {
        SetupProgramProject.AssertEverySetupProgramTakesTheSharedConfig();
        Assert.Equal(["PuddleJumper.Setup.csproj"], SetupProgramProject.SetupPrograms().Select(Path.GetFileName));
        SetupProgramConfig.AssertBuiltProgramNamesDotNetFramework4AndNoSku(BuiltOutput.Find(Repo.File("src/PuddleJumper.Setup/bin"), "PuddleJumper.Setup.exe", "net48"));
    }

    [Fact]
    public async Task TheShippedSetupWindowRunsOnDotNetFramework48WithPuddleJumpersWords()
    {
        string runner = BuiltOutput.Find(Repo.LibraryFile("tests/Sgc.Setup.Net48Run/bin"), "Sgc.Setup.Net48Run.exe", "net48");
        string setup = BuiltOutput.Find(Repo.File("src/PuddleJumper.Setup/bin"), "PuddleJumper.Setup.exe", "net48");
        ProcessStartInfo start = new(runner) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string a in new[] { "--app", setup, "PuddleJumper.Setup.SetupWording" }) { start.ArgumentList.Add(a); }
        using Process run = Process.Start(start)!;
        Task<string> output = run.StandardOutput.ReadToEndAsync(), errors = run.StandardError.ReadToEndAsync();
        using CancellationTokenSource limit = new(TimeSpan.FromMinutes(3));
        try { await run.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            run.Kill();
            Assert.Fail("the 4.8 run did not end in 3 minutes");
        }
        string said = await output + await errors;
        Assert.True(run.ExitCode == 0, $"the 4.8 run ended with {run.ExitCode}: {said}");
        Assert.StartsWith(".NET Framework 4.8", said, StringComparison.Ordinal);
        Assert.Matches(@"drew [1-9][0-9]* screens", said);
    }
}
