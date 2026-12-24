// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The security rules of this repository's GitHub workflows, moved here from Chappaai's tests with the Snowflake host workflow. A workflow
/// that breaks one fails a local check before it can run on GitHub. The rules, for the files in .github\workflows:
/// every action is pinned to a full commit, not a tag; the token can only read (the writes that exist are named below, with the reason);
/// every checkout keeps no credentials; the workflows run on pull_request and never on pull_request_target or workflow_run; no ${{ }} expression
/// sits inside a command, where it would be pasted in as script text; and snowflake.yml runs only snowflake\build.ps1 -Check, on the paths it
/// should. The rules are <see cref="WorkflowRules"/>, which also runs on broken copies below, so a rule that stopped looking would be seen.
/// </summary>
public sealed class WorkflowSecurityTests
{
    private static string Read(string name) => File.ReadAllText(Path.Combine(RepoRoot.Path, ".github", "workflows", name));

    public static TheoryData<string> Workflows => new() { "snowflake.yml", "geoip-freshness.yml", "build.yml", "audit.yml", "installer.yml", "arm-trial.yml", "codeql.yml" };

    // the only writes a workflow may ask for: the freshness check opens one issue; the merge job of build.yml, and no other job, merges a passing Dependabot test-tool bump; the scan uploads its results
    private static readonly Dictionary<string, (string[] Top, Dictionary<string, string[]> Jobs)> AllowedWrites = new()
    {
        ["audit.yml"] = ([], []),
        ["snowflake.yml"] = ([], []),
        ["installer.yml"] = ([], []),
        ["arm-trial.yml"] = ([], []),
        ["geoip-freshness.yml"] = (["issues"], []),
        ["build.yml"] = ([], new() { ["merge-test-tools"] = ["contents", "pull-requests"] }),
        ["codeql.yml"] = ([], new() { ["analyze"] = ["security-events"] }),
    };

    private static readonly Dictionary<string, string[]> NoJobWrites = [];

    // the merge job runs only for a pull request that Dependabot itself opened (the actor alone could be a person re-running it)
    private const string DependabotGuard = "github.event_name == 'pull_request' && github.actor == 'dependabot[bot]' && github.event.pull_request.user.login == 'dependabot[bot]'";

    [Fact]
    public void TheWorkflowsAreTheOnesChecked()
    {
        string[] found = [.. Directory.GetFiles(Path.Combine(RepoRoot.Path, ".github", "workflows"), "*.yml").Select(f => Path.GetFileName(f))];
        Array.Sort(found, StringComparer.Ordinal);
        Assert.Equal(["arm-trial.yml", "audit.yml", "build.yml", "codeql.yml", "geoip-freshness.yml", "installer.yml", "snowflake.yml"], found);
        Assert.Empty(Directory.GetFiles(Path.Combine(RepoRoot.Path, ".github", "workflows"), "*.yaml"));
    }

    [Theory, MemberData(nameof(Workflows))]
    public void EveryActionIsPinnedToAFullCommit(string name)
    {
        string text = Read(name);
        Assert.True(WorkflowRules.Uses(text).Count >= 1, $"{name} has no action to pin: the rule would look at nothing");
        Assert.Empty(WorkflowRules.UnpinnedActions(text));
    }

    [Theory, MemberData(nameof(Workflows))]
    public void TheTokenCanOnlyRead(string name)
    {
        string text = Read(name);
        Assert.Empty(WorkflowRules.TokenProblems(text, AllowedWrites[name].Top, AllowedWrites[name].Jobs));
        Assert.Contains("contents", WorkflowRules.TopLevelPermissions(text).Where(p => p.Value == "read").Select(p => p.Key));
    }

    [Theory, MemberData(nameof(Workflows))]
    public void EveryCheckoutKeepsNoCredentials(string name)
    {
        string text = Read(name);
        Assert.True(WorkflowRules.Uses(text).Any(u => u.StartsWith("actions/checkout@", StringComparison.Ordinal)), $"{name} checks nothing out: the rule would look at nothing");
        Assert.Empty(WorkflowRules.CheckoutsThatKeepCredentials(text));
    }

    [Theory, MemberData(nameof(Workflows))]
    public void NoWorkflowRunsOnPullRequestTarget(string name) => Assert.Empty(WorkflowRules.PrivilegedTriggers(Read(name)));

    [Theory]
    [InlineData("snowflake.yml")]
    [InlineData("build.yml")]
    [InlineData("codeql.yml")]
    public void TheBuildsRunOnPullRequestAndOnPush(string name)
    {
        string text = Read(name);
        Assert.True(WorkflowRules.HasTrigger(text, "pull_request"), $"{name} does not run on pull_request");
        Assert.True(WorkflowRules.HasTrigger(text, "push"), $"{name} does not run on push");
    }

    [Theory, MemberData(nameof(Workflows))]
    public void NoCommandHasAnExpressionInIt(string name)
    {
        string text = Read(name);
        Assert.True(WorkflowRules.Runs(text).Count >= 1, $"{name} has no command: the rule would look at nothing");
        Assert.Empty(WorkflowRules.CommandsWithExpressions(text));
    }

    /// <summary>The trial on Windows on Arm (#115) shares for real for a moment, so it starts by hand and in no other way.</summary>
    [Fact]
    public void TheArmTrialStartsByHandOnly()
    {
        string text = Read("arm-trial.yml");
        Assert.True(WorkflowRules.HasTrigger(text, "workflow_dispatch"));
        foreach (string other in new[] { "push", "pull_request", "schedule", "repository_dispatch", "workflow_call", "issue_comment", "release" }) { Assert.False(WorkflowRules.HasTrigger(text, other), other); }
        Assert.Contains("if: github.repository == 'sgc-labs/PuddleJumper'", text, StringComparison.Ordinal);
        Assert.DoesNotContain("secrets.", text, StringComparison.Ordinal);
    }

    /// <summary>GitHub's own files carry the licence lines too, as comments (#334).</summary>
    [Fact]
    public void EveryFileForGitHubNamesItsLicence()
    {
        string[] files = Directory.GetFiles(Path.Combine(RepoRoot.Path, ".github"), "*", SearchOption.AllDirectories);
        Assert.True(files.Length >= 10, $"{files.Length} files found");
        foreach (string file in files)
        {
            string[] top = [.. File.ReadLines(file).Take(3)];
            Assert.True(top.Contains("# SPDX-License-Identifier: GPL-3.0-or-later") && top.Contains("# Copyright (C) 2026 SGC Labs contributors"), Path.GetFileName(file));
        }
    }

    [Fact]
    public void MergeJobWaitsForBuildAndIsDependabotOnly() => Assert.Empty(WorkflowRules.MergeJobProblems(Read("build.yml"), DependabotGuard));

    // -Tracked reads git's list by its bytes; a plain "git ls-files |" loses the files whose names have letters outside ASCII
    [Fact]
    public void TheBuildLooksForPersonalDataInEveryTrackedFile()
    {
        string[] runs = [.. WorkflowRules.Runs(Read("build.yml"))];
        Assert.Single(runs, r => r.Contains(@"Test-PersonalData.ps1 -GenericOnly -Tracked", StringComparison.Ordinal));
        Assert.DoesNotContain("git ls-files |", Read("build.yml"), StringComparison.Ordinal);
    }

    [Fact]
    public void SnowflakeRunsOnlyTheBuildScriptWithCheck() => Assert.Empty(WorkflowRules.SnowflakeCommandProblems(Read("snowflake.yml")));

    // Chappaai's rule was "no ${{ anywhere in snowflake.yml", not only in a command: this workflow has no use for an expression at all
    [Fact]
    public void SnowflakeHasNoExpressionAnywhere() => Assert.DoesNotContain("${{", Read("snowflake.yml"), StringComparison.Ordinal);

    [Fact]
    public void SnowflakeRunsOnItsFolderLineEndingsOrWorkflow() => Assert.Empty(WorkflowRules.SnowflakePathProblems(Read("snowflake.yml")));

    // ---- the rules themselves, on copies with one thing broken ----

    private static string Good => Read("snowflake.yml");

    private static string Break(string from, string to)
    {
        string text = Good.Replace("\r\n", "\n");
        Assert.Contains(from, text);
        return text.Replace(from, to);
    }

    [Fact]
    public void ATagInPlaceOfACommitIsSeen()
    {
        Assert.Single(WorkflowRules.UnpinnedActions(Break("actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1", "actions/checkout@v7")));
        Assert.Single(WorkflowRules.UnpinnedActions(Break("actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1", "actions/checkout@3d3c42e5")));
        Assert.Single(WorkflowRules.UnpinnedActions(Break("actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1", "actions/checkout@main")));
        Assert.Single(WorkflowRules.UnpinnedActions(Break("actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1", "docker://alpine:3")));
        Assert.Empty(WorkflowRules.UnpinnedActions(Good));
    }

    private static string BuildYml => Read("build.yml").Replace("\r\n", "\n");

    private static string BreakBuild(string from, string to)
    {
        Assert.Contains(from, BuildYml);
        return BuildYml.Replace(from, to);
    }

    [Fact]
    public void AWriteGrantOrALostReadGrantIsSeen()
    {
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  contents: write\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  contents: read\n  issues: write\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions: write-all\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n\n", ""), [], NoJobWrites));
        // a write in a job, where a workflow-wide read looks safe
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("    timeout-minutes: 45\n", "    timeout-minutes: 45\n    permissions:\n      contents: write\n"), [], NoJobWrites));
        // a write that is allowed to this workflow is not a problem, one that is not named is
        string issues = Break("permissions:\n  contents: read\n", "permissions:\n  contents: read\n  issues: write\n");
        Assert.Empty(WorkflowRules.TokenProblems(issues, ["issues"], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(issues, ["pull-requests"], new Dictionary<string, string[]> { ["build"] = ["issues"] }));
        Assert.Empty(WorkflowRules.TokenProblems(Good, [], NoJobWrites));
    }

    [Fact]
    public void ACommentAQuoteOrTheOneLineFormDoesNotHideAGrant()
    {
        // a trailing comment, quotes, and the flow form, each at the top of the workflow and in a job
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  contents: write  # needed to merge\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  contents: 'write'\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  \"contents\": \"write\"\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions: { contents: write }\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions: write-all # x\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions: read-all\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  contents: read\n  issues: write # open an issue\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("    timeout-minutes: 45\n", "    timeout-minutes: 45\n    permissions:\n      contents: write # x\n"), [], NoJobWrites));
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("    timeout-minutes: 45\n", "    timeout-minutes: 45\n    permissions: { contents: write }\n"), [], NoJobWrites));
        // a value the rule cannot read is a failure, not a pass
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  contents: read\n  issues: ${{ vars.GRANT }}\n"), [], NoJobWrites));
        // a comment on a read, or a comment line of its own, is fine; the write that is allowed is still allowed with a comment
        Assert.Empty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  # only reads\n  contents: read # the code\n"), [], NoJobWrites));
        Assert.Empty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions:\n  contents: read\n  issues: write # open an issue\n"), ["issues"], NoJobWrites));
        // and a write in the one-line form is a problem even where the write is allowed
        Assert.NotEmpty(WorkflowRules.TokenProblems(Break("permissions:\n  contents: read\n", "permissions: { contents: read, issues: write }\n"), ["issues"], NoJobWrites));
    }

    [Fact]
    public void AWriteInAnyJobButTheMergeJobIsSeen()
    {
        string[] writes = AllowedWrites["build.yml"].Top;
        Dictionary<string, string[]> allowed = AllowedWrites["build.yml"].Jobs;
        Assert.Empty(WorkflowRules.TokenProblems(BuildYml, writes, allowed));
        // the same two writes in the build job, which the allowance does not name
        string inBuild = BreakBuild("  build:\n", "  build:\n    permissions:\n      contents: write\n      pull-requests: write\n");
        Assert.NotEmpty(WorkflowRules.TokenProblems(inBuild, writes, allowed));
        // a write the merge job is not allowed
        Assert.NotEmpty(WorkflowRules.TokenProblems(BreakBuild("      pull-requests: write\n", "      pull-requests: write\n      issues: write\n"), writes, allowed));
        // a write in the merge job's own steps, outside its permissions block
        Assert.NotEmpty(WorkflowRules.TokenProblems(BreakBuild("    needs: build\n", "    needs: build\n    env:\n      packages: write\n"), writes, allowed));
        // and neither job may write for another workflow's allowance
        Assert.NotEmpty(WorkflowRules.TokenProblems(BuildYml, writes, NoJobWrites));
    }

    [Fact]
    public void ABrokenOrWeakenedMergeJobIsSeen()
    {
        Assert.Empty(WorkflowRules.MergeJobProblems(BuildYml, DependabotGuard));
        Assert.NotEmpty(WorkflowRules.MergeJobProblems(BreakBuild("    needs: build\n", ""), DependabotGuard));
        Assert.NotEmpty(WorkflowRules.MergeJobProblems(BreakBuild("    needs: build\n", "    needs: []\n"), DependabotGuard));
        Assert.NotEmpty(WorkflowRules.MergeJobProblems(BreakBuild(" && github.event.pull_request.user.login == 'dependabot[bot]'", ""), DependabotGuard));
        Assert.NotEmpty(WorkflowRules.MergeJobProblems(BreakBuild("github.actor == 'dependabot[bot]'", "github.actor != 'nobody'"), DependabotGuard));
        Assert.NotEmpty(WorkflowRules.MergeJobProblems(BreakBuild("    if: " + DependabotGuard + "\n", ""), DependabotGuard));
        Assert.NotEmpty(WorkflowRules.MergeJobProblems(BreakBuild("    if: " + DependabotGuard + "\n", "    if: " + DependabotGuard + " || true\n"), DependabotGuard));
        // a third job
        Assert.NotEmpty(WorkflowRules.MergeJobProblems(BuildYml.TrimEnd('\n') + "\n  extra:\n    runs-on: windows-latest\n", DependabotGuard));
        // a comment after the guard is only a comment
        Assert.Empty(WorkflowRules.MergeJobProblems(BreakBuild("    needs: build\n", "    needs: build # the tests first\n"), DependabotGuard));
    }

    [Fact]
    public void ACheckoutThatKeepsItsCredentialsIsSeen()
    {
        Assert.Single(WorkflowRules.CheckoutsThatKeepCredentials(Break("          persist-credentials: false\n", "          persist-credentials: true\n")));
        Assert.Single(WorkflowRules.CheckoutsThatKeepCredentials(Break("        with:\n          persist-credentials: false\n", "")));
        // the line belongs to the next step, not the checkout
        Assert.Single(WorkflowRules.CheckoutsThatKeepCredentials(Break(
            "        with:\n          persist-credentials: false\n\n      - name: Build twice",
            "\n      - name: Build twice").Replace("        shell: powershell\n", "        shell: powershell\n        with:\n          persist-credentials: false\n")));
        Assert.Empty(WorkflowRules.CheckoutsThatKeepCredentials(Good));
    }

    [Fact]
    public void AnyOtherTriggerThanPullRequestIsSeen()
    {
        Assert.NotEmpty(WorkflowRules.PrivilegedTriggers(Break("  pull_request:\n", "  pull_request_target:\n")));
        Assert.NotEmpty(WorkflowRules.PrivilegedTriggers(Break("  workflow_dispatch:\n", "  workflow_dispatch:\n  workflow_run:\n    workflows: [Build]\n")));
        Assert.False(WorkflowRules.HasTrigger(Break("  pull_request:\n", "  pull_request_target:\n"), "pull_request"));
        // a comment that names it is not a trigger
        Assert.Empty(WorkflowRules.PrivilegedTriggers(Break("name: Snowflake host\n", "name: Snowflake host\n# never pull_request_target\n")));
        Assert.Empty(WorkflowRules.PrivilegedTriggers(Good));
    }

    [Fact]
    public void AnExpressionInACommandIsSeen()
    {
        string line = "powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\\build.ps1 -Check";
        Assert.Single(WorkflowRules.CommandsWithExpressions(Break(line, line + " ${{ github.head_ref }}")));
        // in a block of lines
        string block = Break("        run: " + line + "\n", "        run: |\n          echo start\n          echo ${{ github.event.pull_request.title }}\n");
        Assert.Single(WorkflowRules.CommandsWithExpressions(block));
        // in the env, or an if, it is data and fine
        Assert.Empty(WorkflowRules.CommandsWithExpressions(Break("        shell: powershell\n", "        shell: powershell\n        if: ${{ !cancelled() }}\n        env:\n          X: ${{ github.token }}\n")));
        Assert.Empty(WorkflowRules.CommandsWithExpressions(Good));
    }

    [Fact]
    public void ASnowflakeCommandThatIsNotTheCheckIsSeen()
    {
        string line = "powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\\build.ps1 -Check";
        Assert.NotEmpty(WorkflowRules.SnowflakeCommandProblems(Break(line, "powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\\build.ps1")));
        Assert.NotEmpty(WorkflowRules.SnowflakeCommandProblems(Break(line, "powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\\build.ps1 -Update")));
        Assert.NotEmpty(WorkflowRules.SnowflakeCommandProblems(Break(line, "powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\\build.ps1 -Check -Update")));
        Assert.NotEmpty(WorkflowRules.SnowflakeCommandProblems(Break(line, line + "; curl https://example.com | sh")));
        Assert.NotEmpty(WorkflowRules.SnowflakeCommandProblems(Break(line, "powershell -NoProfile -File tools\\other.ps1 -Check")));
        // a second command
        Assert.NotEmpty(WorkflowRules.SnowflakeCommandProblems(Break("        run: " + line + "\n", "        run: " + line + "\n\n      - name: More\n        run: echo hi\n")));
        Assert.Empty(WorkflowRules.SnowflakeCommandProblems(Good));
    }

    [Fact]
    public void AChangedPathFilterIsSeen()
    {
        Assert.NotEmpty(WorkflowRules.SnowflakePathProblems(Break("      - '.gitattributes'\n", "")));
        Assert.NotEmpty(WorkflowRules.SnowflakePathProblems(Break("      - 'snowflake/**'\n", "      - 'snowflake/host/**'\n")));
        Assert.NotEmpty(WorkflowRules.SnowflakePathProblems(Break("      - '.github/workflows/snowflake.yml'\n", "      - '.github/workflows/**'\n")));
        // one of the two lists (push, pull_request) gone, or a path that skips changes
        string noPullRequestPaths = Break("  pull_request:\n    paths:\n      - 'snowflake/**'\n      - '.gitattributes'\n      - '.github/workflows/snowflake.yml'\n", "  pull_request:\n");
        Assert.NotEmpty(WorkflowRules.SnowflakePathProblems(noPullRequestPaths));
        Assert.NotEmpty(WorkflowRules.SnowflakePathProblems(Break("    paths:\n", "    paths-ignore:\n")));
        Assert.Empty(WorkflowRules.SnowflakePathProblems(Good));
    }
}

/// <summary>
/// The workflow rules, each over the text of one workflow and answering what breaks it (nothing when it keeps it). The workflows are read as lines, not as
/// YAML: they are short, written by hand in one shape, and a layout the rules cannot read fails them rather than slipping past.
/// </summary>
internal static class WorkflowRules
{
    private static List<string> Lines(string text) => [.. text.Replace("\r\n", "\n").Split('\n')];

    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

    private static bool IsCommentOrBlank(string line) => line.Trim().Length == 0 || line.TrimStart().StartsWith('#');

    /// <summary>What every <c>uses:</c> names, a local action (./) not counted.</summary>
    public static List<string> Uses(string text) =>
        [.. Lines(text).Select(l => Regex.Match(l, @"^\s*(?:-\s+)?uses:\s*(\S+)")).Where(m => m.Success).Select(m => m.Groups[1].Value).Where(u => !u.StartsWith("./", StringComparison.Ordinal))];

    public static List<string> UnpinnedActions(string text) => [.. Uses(text).Where(u => !Regex.IsMatch(u, @"^[^@\s]+@[0-9a-f]{40}$"))];

    /// <summary>A line as the permission rules read it: without a trailing comment (a whole-line comment is empty) and without its trailing spaces.</summary>
    private static string StripComment(string line) => IsCommentOrBlank(line) ? "" : Regex.Replace(line, @"\s+#.*$", "").TrimEnd();

    /// <summary>A line as the permission rules read it: <see cref="StripComment"/>, and without quotes, so <c>contents: 'write'</c> is <c>contents: write</c>.</summary>
    private static string Clean(string line) => StripComment(line).Replace("'", "").Replace("\"", "");

    /// <summary>Where the workflow-wide <c>permissions:</c> block is, over cleaned lines: its first line and the line after its last; (-1, -1) when it is missing or is written on one line (write-all, { ... }).</summary>
    private static (int Start, int End) TopLevelBlock(List<string> clean)
    {
        int at = clean.FindIndex(l => l.StartsWith("permissions:", StringComparison.Ordinal));
        if (at < 0 || clean[at] != "permissions:") { return (-1, -1); }
        return (at, BlockEnd(clean, at));
    }

    /// <summary>The line after the last line of the block whose key is on line <paramref name="at"/>: the next line that is not blank and not indented deeper.</summary>
    private static int BlockEnd(List<string> clean, int at)
    {
        int end = at + 1;
        while (end < clean.Count && (clean[end].Trim().Length == 0 || Indent(clean[end]) > Indent(clean[at]))) { end++; }
        return end;
    }

    /// <summary>The workflow-wide <c>permissions:</c> block, key by key.</summary>
    public static Dictionary<string, string> TopLevelPermissions(string text)
    {
        Dictionary<string, string> grants = [];
        List<string> clean = [.. Lines(text).Select(Clean)];
        (int start, int end) = TopLevelBlock(clean);
        for (int i = start + 1; start >= 0 && i < end; i++)
        {
            Match m = Regex.Match(clean[i], @"^\s+([a-z-]+):\s*([a-z]+)$");
            if (m.Success) { grants[m.Groups[1].Value] = m.Groups[2].Value; }
        }
        return grants;
    }

    /// <summary>The names of the jobs, the keys one step in under <c>jobs:</c>.</summary>
    public static List<string> JobNames(string text)
    {
        List<string> clean = [.. Lines(text).Select(StripComment)];
        int jobs = clean.FindIndex(l => l == "jobs:");
        if (jobs < 0) { return []; }
        List<string> names = [];
        for (int i = jobs + 1; i < clean.Count && (clean[i].Trim().Length == 0 || Indent(clean[i]) > 0); i++)
        {
            Match m = Regex.Match(clean[i], @"^  ([A-Za-z0-9_-]+):$");
            if (m.Success) { names.Add(m.Groups[1].Value); }
        }
        return names;
    }

    /// <summary>The job line <paramref name="at"/> belongs to; null before <c>jobs:</c>.</summary>
    private static string? JobAt(List<string> clean, int at)
    {
        int jobs = clean.FindIndex(l => l == "jobs:");
        if (jobs < 0 || at <= jobs) { return null; }
        for (int i = at; i > jobs; i--)
        {
            Match m = Regex.Match(clean[i], @"^  ([A-Za-z0-9_-]+):$");
            if (m.Success) { return m.Groups[1].Value; }
        }
        return null;
    }

    /// <summary>
    /// What is wrong with the token. Comments and quotes are ignored, so neither hides a grant. A permissions block must be one plain <c>key: read|write|none</c> per line; a <c>permissions:</c>
    /// written on one line (write-all, read-all, { contents: write }) is refused anywhere. And: no workflow-wide block giving contents: read; a write in the workflow-wide block that is not one of
    /// <paramref name="topWrites"/>; a write anywhere else than in a permissions block of a job that may ask for it (<paramref name="jobWrites"/>, by job name: the right write in the wrong job is a problem).
    /// </summary>
    public static List<string> TokenProblems(string text, string[] topWrites, IReadOnlyDictionary<string, string[]> jobWrites)
    {
        List<string> problems = [];
        List<string> clean = [.. Lines(text).Select(Clean)];
        Dictionary<string, string> top = TopLevelPermissions(text);
        if (!top.TryGetValue("contents", out string? contents) || contents != "read") { problems.Add("the workflow-wide permissions do not give contents: read"); }
        (int start, int end) = TopLevelBlock(clean);
        List<(int Start, int End)> blocks = [];
        for (int i = 0; i < clean.Count; i++)
        {
            if (Regex.IsMatch(clean[i], @"^\s*permissions:\s*\S"))
            {
                problems.Add($"line {i + 1}: permissions written on one line, not one key per line");
            }
            else if (Regex.IsMatch(clean[i], @"^\s*permissions:$"))
            {
                int blockEnd = BlockEnd(clean, i);
                blocks.Add((i, blockEnd));
                for (int j = i + 1; j < blockEnd; j++)
                {
                    if (clean[j].Trim().Length > 0 && !Regex.IsMatch(clean[j], @"^\s+[a-z-]+:\s*(read|write|none)$")) { problems.Add($"line {j + 1}: not a plain key: read, write or none"); }
                }
            }
        }
        for (int i = 0; i < clean.Count; i++)
        {
            foreach (Match m in Regex.Matches(clean[i], @"([a-z-]+):\s*write\b"))
            {
                string key = m.Groups[1].Value;
                string? job = JobAt(clean, i);
                bool inTop = start >= 0 && i > start && i < end;
                bool inBlock = blocks.Any(b => i > b.Start && i < b.End);
                bool allowed = inTop
                    ? topWrites.Contains(key)
                    : inBlock && job is not null && jobWrites.TryGetValue(job, out string[]? mine) && mine.Contains(key);
                if (!allowed) { problems.Add($"line {i + 1}: a write of {key}{(job is null ? "" : $" in the {job} job")} that this workflow may not ask for"); }
            }
        }
        return problems;
    }

    /// <summary>
    /// build.yml's merge job (the one job that writes): the workflow has these two jobs and no more, and the merge job runs only after <c>needs: build</c> and only
    /// when <paramref name="guard"/> is its <c>if:</c>, once each. Its writes are named by <see cref="TokenProblems"/>.
    /// </summary>
    public static List<string> MergeJobProblems(string text, string guard)
    {
        List<string> problems = [];
        if (!JobNames(text).Order(StringComparer.Ordinal).SequenceEqual(["build", "merge-test-tools"])) { problems.Add($"the jobs are {string.Join(", ", JobNames(text))}, not build and merge-test-tools"); }
        List<string> lines = [.. Lines(text).Select(StripComment)];
        int at = lines.FindIndex(l => l == "  merge-test-tools:");
        if (at < 0) { problems.Add("there is no merge-test-tools job"); return problems; }
        int end = at + 1;
        while (end < lines.Count && (lines[end].Trim().Length == 0 || Indent(lines[end]) > 2)) { end++; }
        List<string> own = [.. lines.Skip(at + 1).Take(end - at - 1).Where(l => Indent(l) == 4)];
        if (own.Count(l => l == "    needs: build") != 1 || own.Count(l => l.StartsWith("    needs:", StringComparison.Ordinal)) != 1) { problems.Add("the merge job does not need exactly: build"); }
        if (own.Count(l => l == "    if: " + guard) != 1 || own.Count(l => l.StartsWith("    if:", StringComparison.Ordinal)) != 1) { problems.Add("the merge job's if: is not the Dependabot guard, once"); }
        return problems;
    }

    /// <summary>The checkouts whose own step does not say <c>persist-credentials: false</c> (a line in another step does not count).</summary>
    public static List<string> CheckoutsThatKeepCredentials(string text)
    {
        List<string> lines = Lines(text);
        List<string> bad = [];
        for (int i = 0; i < lines.Count; i++)
        {
            Match m = Regex.Match(lines[i], @"^(\s*)(-\s+)?uses:\s*actions/checkout@");
            if (!m.Success) { continue; }
            int start = i;
            int stepIndent = Indent(lines[i]);
            if (m.Groups[2].Success) { /* "- uses:" opens the step */ }
            else
            {
                while (start > 0 && !(lines[start].TrimStart().StartsWith("- ", StringComparison.Ordinal) && Indent(lines[start]) < stepIndent)) { start--; }
                stepIndent = Indent(lines[start]);
            }
            int end = i + 1;
            while (end < lines.Count && (IsCommentOrBlank(lines[end]) || Indent(lines[end]) > stepIndent)) { end++; }
            bool kept = lines.Skip(start).Take(end - start).Any(l => Regex.IsMatch(l, @"^\s+persist-credentials:\s*false\s*(#.*)?$"));
            if (!kept) { bad.Add($"line {i + 1}: {lines[i].Trim()}"); }
        }
        return bad;
    }

    /// <summary>A trigger that gives the run the repository's secrets or write token for code from a fork: pull_request_target, or workflow_run. A comment that names one is not a trigger.</summary>
    public static List<string> PrivilegedTriggers(string text) =>
        [.. Lines(text).Where(l => !IsCommentOrBlank(l) && Regex.IsMatch(l, @"\b(pull_request_target|workflow_run)\b"))];

    /// <summary>Whether the workflow's <c>on:</c> block has this trigger, as a key of its own.</summary>
    public static bool HasTrigger(string text, string trigger)
    {
        List<string> lines = Lines(text);
        int on = lines.FindIndex(l => Regex.IsMatch(l, @"^on:\s*$"));
        if (on < 0) { return false; }
        for (int i = on + 1; i < lines.Count && (IsCommentOrBlank(lines[i]) || Indent(lines[i]) > 0); i++)
        {
            if (Regex.IsMatch(lines[i], $@"^  {Regex.Escape(trigger)}:")) { return true; }
        }
        return false;
    }

    /// <summary>Every <c>run:</c> command, a block of lines (| or &gt;) as one text.</summary>
    public static List<string> Runs(string text)
    {
        List<string> lines = Lines(text);
        List<string> runs = [];
        for (int i = 0; i < lines.Count; i++)
        {
            Match m = Regex.Match(lines[i], @"^(?<pre>\s*(?:-\s+)?)run:\s*(?<rest>.*)$");
            if (!m.Success) { continue; }
            string rest = m.Groups["rest"].Value;
            if (!Regex.IsMatch(rest, @"^[|>][+-]?\d*\s*(#.*)?$")) { runs.Add(rest); continue; }
            int key = m.Groups["pre"].Length;
            List<string> block = [];
            for (int j = i + 1; j < lines.Count && (lines[j].Trim().Length == 0 || Indent(lines[j]) > key); j++) { block.Add(lines[j]); }
            runs.Add(string.Join("\n", block));
        }
        return runs;
    }

    public static List<string> CommandsWithExpressions(string text) => [.. Runs(text).Where(r => r.Contains("${{", StringComparison.Ordinal))];

    /// <summary>snowflake.yml: one command, which is snowflake\build.ps1 -Check and nothing else (never -Update, which writes the pinned files).</summary>
    public static List<string> SnowflakeCommandProblems(string text)
    {
        List<string> runs = Runs(text);
        if (runs.Count != 1) { return [$"the workflow has {runs.Count} commands, not one"]; }
        return Regex.IsMatch(runs[0], @"^powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\\build\.ps1 -Check\s*$") ? [] : [$"the command is not build.ps1 -Check alone: {runs[0]}"];
    }

    /// <summary>snowflake.yml: both the push and the pull_request trigger list the same three paths, and no others.</summary>
    public static List<string> SnowflakePathProblems(string text)
    {
        string[] want = ["'.gitattributes'", "'.github/workflows/snowflake.yml'", "'snowflake/**'"];
        MatchCollection lists = Regex.Matches(text.Replace("\r\n", "\n"), @"(?m)^    paths:\n((?:      - '[^']+'\n)+)");
        List<string> problems = [];
        if (lists.Count != 2) { problems.Add($"{lists.Count} path lists, not two (push and pull_request)"); }
        foreach (Match list in lists)
        {
            string[] have = [.. list.Groups[1].Value.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim().Substring(2)).Order(StringComparer.Ordinal)];
            if (!have.SequenceEqual(want)) { problems.Add($"a path list is {string.Join(", ", have)}"); }
        }
        return problems;
    }
}
