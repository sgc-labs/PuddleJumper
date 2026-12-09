// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's setup window as the setup program ships it (#130): the .NET Framework 4.8 build, run on 4.8 with Puddle Jumper's own words and mark by the
/// shared library's Sgc.Setup.Net48Run, shows every screen of every job in the light, dark and high contrast sets. The rest of the setup tests run the .NET 11 build.
/// </summary>
public sealed class PjSetupNet48Tests
{
    private static string Newest(string folder, string name, string mustContain)
    {
        string[] found = [.. Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories)
            .Where(f => f.Contains(mustContain, StringComparison.Ordinal)).OrderByDescending(File.GetLastWriteTimeUtc)];
        Assert.True(found.Length > 0, $"no {name} under {folder}: build the solution first (tests\\check.ps1 does)");
        return found[0];
    }

    [Fact]
    public async Task TheShippedSetupWindowRunsOnDotNetFramework48WithPuddleJumpersWords()
    {
        string runner = Newest(Repo.LibraryFile("tests/Sgc.Setup.Net48Run/bin"), "Sgc.Setup.Net48Run.exe", Path.DirectorySeparatorChar + "net48");
        string setup = Newest(Repo.File("src/PuddleJumper.Setup/bin"), "PuddleJumper.Setup.exe", Path.DirectorySeparatorChar + "net48" + Path.DirectorySeparatorChar);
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
