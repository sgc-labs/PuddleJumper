// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PjPack;

/// <summary>
/// <c>PjPack trial</c>: a setup program for a test on a PC without Microsoft Defender, such as GitHub's Windows machine (#310). It is built and looked at as a
/// pack is, and never scanned, so it can never be a release: its file name ends with <c>-trial</c>, and its own copyright line, which Windows shows in its
/// properties, says <see cref="PackFacts.TrialMark"/>. <see cref="ReleaseInspector"/>, <c>tools\Get-ReleaseSums.ps1</c>, and the shared library's release gate
/// and installer test each refuse one. A trial that lacks the mark is not made.
/// </summary>
public static class TrialPack
{
    /// <summary>The one property a trial's last build step has that a pack's has not (<c>installer\PuddleJumper.Bundle.wixproj</c>).</summary>
    public const string MarkProperty = "-p:PjTrial=yes";

    /// <summary>What a trial runs, so the tests can stand in for each.</summary>
    /// <param name="Build">Runs one build step and gives its exit code.</param>
    /// <param name="LookAt">Looks at the setup program in a folder, compared with the publish folder, as a pack does.</param>
    public sealed record TrialTools(Func<PackStep, int> Build, Func<string, Inspection> LookAt);

    /// <summary>A pack's own steps, the last one with the mark.</summary>
    public static IReadOnlyList<PackStep> Steps(PackRequest request)
    {
        IReadOnlyList<PackStep> steps = PackPlan.Steps(request);
        PackStep last = steps[^1];
        return [.. steps.SkipLast(1), last with { Arguments = [.. last.Arguments, MarkProperty] }];
    }

    /// <summary>What is wrong with where a trial is to go: never the folder of the releases.</summary>
    public static IReadOnlyList<string> OutputProblems(PackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string releases = Path.GetFullPath(Path.Combine(request.RepoRoot, "dist", "PuddleJumper", "releases"));
        return (Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.OutputDir)) + Path.DirectorySeparatorChar).StartsWith(releases + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? [$"A trial never goes in the folder of the releases: {request.OutputDir}."] : [];
    }

    /// <summary>One trial: 0 when it was made, 2 when anything about it was not as it must be.</summary>
    public static int Run(PackRequest request, TrialTools tools)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(tools);
        string name = PackFacts.SetupName(request.Version);
        IReadOnlyList<string> problems = [.. OutputProblems(request), .. PackPlan.Problems(request)];
        if (Refused(problems)) { return 2; }
        if (Directory.Exists(request.WorkDir)) { Directory.Delete(request.WorkDir, recursive: true); }
        Directory.CreateDirectory(request.WorkDir);
        File.WriteAllText(Path.Combine(request.WorkDir, PackPlan.WorkMarker), "PjPack's work folder: emptied at each pack.");
        try { return Make(request, tools, name); }
        finally
        {
            // no copy stays under a release's name, made or refused: the build leaves one of its own beside the one it puts out
            foreach (string left in Directory.EnumerateFiles(request.WorkDir, name, SearchOption.AllDirectories).ToList()) { File.Delete(left); }
        }
    }

    private static int Make(PackRequest request, TrialTools tools, string name)
    {
        foreach (PackStep step in Steps(request))
        {
            Console.WriteLine($"Building {step.What}.");
            int exit = tools.Build(step);
            if (exit != 0) { _ = Refused([$"building {step.What} ended with code {exit}."]); return 2; }
        }
        string built = Path.Combine(PackPlan.BundleDir(request), name);
        if (!File.Exists(built)) { _ = Refused([$"the build made no {name}."]); return 2; }
        if (Refused(PackPlan.PublishProblems(request))) { return 2; }

        // looked at under a release's name, in a folder of its own: the one thing wrong with it must be that it is a trial
        string look = Path.Combine(request.WorkDir, "trial");
        Directory.CreateDirectory(look);
        File.Copy(built, Path.Combine(look, name));
        Inspection found = tools.LookAt(look);
        foreach (string line in found.Report) { Console.WriteLine(line); }
        if (Refused([.. found.Problems.Where(p => p != PackFacts.TrialRefusal(name))])) { return 2; }
        if (!found.Problems.Contains(PackFacts.TrialRefusal(name)))
        {
            _ = Refused([$"{name} does not carry the mark of a trial, so it could be taken for a release."]);
            return 2;
        }
        Directory.CreateDirectory(request.OutputDir);
        string put = Path.Combine(request.OutputDir, PackFacts.TrialSetupName(request.Version));
        File.Move(Path.Combine(look, name), put);
        Console.WriteLine($"Put {Path.GetFileName(put)} in {request.OutputDir}: a trial. Microsoft Defender did not scan it, and it is never released.");
        return 0;
    }

    private static bool Refused(IReadOnlyList<string> problems)
    {
        foreach (string p in problems) { Console.Error.WriteLine("No trial made: " + p); }
        return problems.Count > 0;
    }
}
