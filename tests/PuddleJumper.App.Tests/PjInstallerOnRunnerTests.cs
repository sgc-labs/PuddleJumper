// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the installer test on GitHub's machine judges by itself (<c>tools\InstallerOnRunner.psm1</c>, #310): what an install leaves of sharing, that a repair
/// leaves sharing alone, and that nobody was contacted. The rest is judged by the shared library, which tests it. And that neither script does anything on a PC
/// that is not a machine GitHub made for the run.
/// </summary>
public sealed class PjInstallerOnRunnerTests : IDisposable
{
    private readonly string _temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "pj-test-runner-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static readonly string[] Tracked = ["ls-files", "--cached"];

    private static readonly string[] Quietly = ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass"];

    private (int Exit, string Said) PowerShell(Dictionary<string, string?> environment, params string[] arguments)
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = _temp };
        foreach (string a in Quietly.Concat(arguments)) { start.ArgumentList.Add(a); }
        _ = start.Environment.Remove("PSModulePath");
        foreach ((string name, string? value) in environment)
        {
            if (value is null) { _ = start.Environment.Remove(name); } else { start.Environment[name] = value; }
        }
        using Process process = Process.Start(start)!;
        System.Text.StringBuilder said = new();
        process.OutputDataReceived += (_, e) => { lock (said) { _ = said.AppendLine(e.Data); } };
        process.ErrorDataReceived += (_, e) => { lock (said) { _ = said.AppendLine(e.Data); } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)));
        process.WaitForExit();
        lock (said) { return (process.ExitCode, said.ToString()); }
    }

    /// <summary>Runs commands with the module in and <paramref name="input"/> as <c>$in</c>: the lines they give.</summary>
    private string[] Judge(string command, object input)
    {
        string data = Path.Combine(_temp, "in.json"), script = Path.Combine(_temp, "judge.ps1");
        File.WriteAllText(data, JsonSerializer.Serialize(input));
        string module = Repo.File("tools/InstallerOnRunner.psm1").Replace("'", "''", StringComparison.Ordinal);
        string start = $"$ErrorActionPreference = 'Stop'\r\nImport-Module '{module}' -Force\r\n";
        string read = $"$in = Get-Content -LiteralPath '{data}' -Raw | ConvertFrom-Json\r\n";
        File.WriteAllText(script, start + read + $"{command}\r\nexit 0\r\n");
        (int exit, string said) = PowerShell([], "-File", script);
        Assert.True(exit == 0, said);
        return [.. said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];
    }

    private static Dictionary<string, object> Ready() => new()
    {
        ["serviceName"] = "SgcSnowflake", ["service"] = true, ["status"] = "Paused", ["startType"] = "Automatic", ["delayed"] = true, ["processId"] = 4321, ["running"] = 1, ["program"] = @"C:\ProgramData\SGC Labs\Snowflake\sgc-snowflake.exe",
        ["folderPath"] = @"C:\ProgramData\SGC Labs\Snowflake", ["folder"] = true, ["stopFile"] = true, ["stopFileLength"] = 0, ["stopFileWritten"] = "2026-12-22T00:00:00Z",
        ["homeRule"] = true, ["speedLimit"] = false,
    };

    private static Dictionary<string, object> With(string name, object value) { Dictionary<string, object> facts = Ready(); facts[name] = value; return facts; }

    [Fact]
    public void SharingThatIsReadyAndStoppedIsRight() => Assert.Empty(Judge("Get-SharingLeftProblem 'ready' $in", Ready()));

    [Theory]
    [InlineData("service", false, "there is no service")]
    [InlineData("running", 0, "the one program that is blocked and watched")]   // a service that runs another file is neither
    [InlineData("status", "Running", "Running, not Paused")]   // sharing nobody asked for
    [InlineData("status", "Stopped", "Stopped, not Paused")]
    [InlineData("startType", "Manual", "does not start with Windows")]
    [InlineData("delayed", false, "does not start with Windows a little later")]
    [InlineData("stopFile", false, "sharing would start by itself")]
    [InlineData("stopFileLength", 20, "as if a person had pressed Stop")]
    [InlineData("homeRule", false, "home network is missing")]
    [InlineData("speedLimit", true, "a speed limit nobody asked for")]
    public void EachThingAnInstallMustLeaveIsLookedAt(string name, object value, string said) =>
        Assert.Contains(Judge("Get-SharingLeftProblem 'ready' $in", With(name, value)), l => l.Contains(said, StringComparison.Ordinal));

    [Fact]
    public void WhereInstallingSetsNothingUpNothingMayBeThere()
    {
        Dictionary<string, object> nothing = Ready();
        foreach (string name in new[] { "service", "folder", "homeRule" }) { nothing[name] = false; }
        Assert.Empty(Judge("Get-SharingLeftProblem 'none' $in", nothing));
        foreach (string name in new[] { "service", "folder", "homeRule" })
        {
            Dictionary<string, object> one = new(nothing) { [name] = true };
            Assert.Single(Judge("Get-SharingLeftProblem 'none' $in", one));
        }
        Assert.Contains("not none or ready", Assert.Single(Judge("Get-SharingLeftProblem 'Ready' $in", nothing)), StringComparison.Ordinal);   // a word it does not know passes nothing
    }

    private const string Good = "end Worked exit=0", Bad = "end Failed exit=0";

    /// <summary>
    /// The helper's log by what was there before the step: a first install keeps none, a repair does not touch it, and any other run must have ended well.
    /// The hash stands for the log's content and is empty where there is no log.
    /// </summary>
    [Theory]
    [InlineData("install", false, "", "", "", "")]
    [InlineData("upgrade", false, "", "", "", "")]                                          // an update from an app whose sharing was never set up
    [InlineData("install", false, "", "AA", Good, "no settings of sharing before the step (it ends: end Worked")]   // a log that ends well is still one too many
    [InlineData("upgrade", false, "", "AA", Bad, "no settings of sharing before the step (it ends: end Failed")]
    [InlineData("install", false, "", "AA", "", "no settings of sharing before the step")]   // a log without a run in it
    [InlineData("repair", false, "", "", "", "")]
    [InlineData("repair", true, "AA", "AA", Bad, "")]                                       // the repair wrote none of it
    [InlineData("repair", false, "", "AA", Good, "was not there and is now")]
    [InlineData("repair", true, "AA", "BB", Good, "does not hold what it held")]
    [InlineData("repair", true, "AA", "", "", "was there and is gone")]
    [InlineData("install", true, "", "AA", Good, "")]
    [InlineData("upgrade", true, "AA", "BB", Good, "")]
    [InlineData("upgrade", true, "AA", "BB", Bad, "does not end well: end Failed")]
    [InlineData("upgrade", true, "", "", "", "no run of getting sharing ready")]
    [InlineData("uninstall", true, "AA", "AA", Good, "not a step")]                         // a word it does not know passes nothing
    public void TheHelpersLogIsJudgedByWhatWasThereBefore(string category, bool settings, string before, string after, string end, string said)
    {
        string[] problems = Judge("Get-HelperLogProblem $in.category $in.before $in.after", new { category, before = new { settings, supportLogHash = before }, after = new { supportLogHash = after, supportLogEnd = end } });
        if (said.Length == 0) { Assert.Empty(problems); } else { Assert.Contains(said, Assert.Single(problems), StringComparison.Ordinal); }
    }

    /// <summary>Settings or a log that were not read pass nothing.</summary>
    [Fact]
    public void AHelpersLogThatWasNotReadIsAFailure()
    {
        const string Command = "Get-HelperLogProblem 'install' $in.before $in.after";
        object read = new { settings = false, supportLogHash = "" };
        Assert.Empty(Judge(Command, new { before = read, after = read }));
        Assert.Single(Judge(Command, new { before = (object?)null, after = read }));
        Assert.Single(Judge(Command, new { before = new { supportLogHash = "" }, after = read }));
        Assert.Single(Judge(Command, new { before = new { settings = false }, after = read }));
        Assert.Single(Judge(Command, new { before = read, after = new { settings = false } }));
    }

    [Fact]
    public void ARepairLeavesTheServiceAndItsStopAlone()
    {
        const string Command = "Get-RepairProblem $in.before $in.after";
        Assert.Empty(Judge(Command, new { before = Ready(), after = Ready() }));
        Assert.Single(Judge(Command, new { before = Ready(), after = With("processId", 99) }));
        Assert.Single(Judge(Command, new { before = Ready(), after = With("stopFileWritten", "2026-12-22T00:09:00Z") }));
        Assert.Empty(Judge(Command, new { before = With("service", false), after = With("service", false) }));   // nothing set up: nothing to compare
    }

    [Theory]
    [InlineData(true, "", "", 0)]
    [InlineData(false, "", "", 2)]                                   // empty records that were not shown to work prove nothing: one each
    [InlineData(true, "127.0.0.1", "", 0)]                           // the app's own look at the program, on this PC
    [InlineData(true, "::1", "", 0)]
    [InlineData(true, "192.0.2.7", "", 1)]
    [InlineData(true, "2001:db8::7", "", 1)]                         // IPv6 counts the same
    [InlineData(true, "", "snowflake-broker.torproject.net", 1)]
    public void AnyoneTheSharingProgramTriedToReachIsAFailure(bool canary, string address, string name, int problems)
    {
        object[] connections = address.Length == 0 ? [] : [new { id = 5157, address, port = "443" }];
        string[] names = name.Length == 0 ? [] : [name];
        Assert.Equal(problems, Judge("Get-ContactProblem ([bool]$in.canary) ([bool]$in.canary) @($in.connections) @($in.names)", new { canary, connections, names }).Length);
    }

    /// <summary>Each record needs its own proof: connections by a blocked program made to try, names by one looked up on purpose.</summary>
    [Theory]
    [InlineData(false, true, "blocked program")]
    [InlineData(true, false, "looked up on purpose")]
    public void EachRecordNeedsItsOwnProof(bool canary, bool nameCanary, string said) =>
        Assert.Contains(said, Assert.Single(Judge("Get-ContactProblem ([bool]$in.canary) ([bool]$in.nameCanary) @() @()", new { canary, nameCanary })), StringComparison.Ordinal);

    /// <summary>What sharing is after a step is read before the guest script's look, which ends the app's programs, and that look leaves the sharing program alone.</summary>
    [Fact]
    public void TheTestDoesNotStopTheSharingItLooksAt()
    {
        string script = File.ReadAllText(Repo.File("tools/Test-InstallerOnRunner.ps1"));
        int facts = script.IndexOf("$facts = Get-SharingFacts", StringComparison.Ordinal), look = script.IndexOf("Invoke-Guest 'state' $step.Id", StringComparison.Ordinal);
        Assert.True(facts > 0 && look > facts);
        string pattern = System.Text.RegularExpressions.Regex.Match(script, "processPathPattern = '([^']+)'").Groups[1].Value;
        using JsonDocument lifecycle = JsonDocument.Parse(File.ReadAllText(Repo.File("docs/audit/lifecycle.json")));
        Assert.DoesNotMatch(pattern, lifecycle.RootElement.GetProperty("sharing").GetProperty("block").GetString()!);
        Assert.Matches(pattern, lifecycle.RootElement.GetProperty("app").GetProperty("program").GetString()!);
    }

    /// <summary>What was there is read just before each step, and the helper's log is judged after the step and again after the wait.</summary>
    [Fact]
    public void WhatWasThereIsReadBeforeTheStepIsTaken()
    {
        string script = File.ReadAllText(Repo.File("tools/Test-InstallerOnRunner.ps1"));
        int before = script.IndexOf("$start = Get-SharingFacts", StringComparison.Ordinal), step = script.IndexOf("Invoke-Guest $step.Action $step.Id", StringComparison.Ordinal), facts = script.IndexOf("$facts = Get-SharingFacts", StringComparison.Ordinal);
        Assert.True(before > 0 && step > before && facts > step);
        Assert.Equal(3, script.Split("Get-HelperLogProblem $step.Category $start $facts").Length);
        Assert.Contains("$logged = $expect -ceq 'ready' -and $step.Expect -in 'installed', 'upgraded' ", script, StringComparison.Ordinal);
        Assert.Contains("if ($logged) { $why += @(Get-HelperLogProblem ", script, StringComparison.Ordinal);
    }

    /// <summary>The release before this one leaves sharing as this one does; its helper's log is its own and is not judged. After every other step nothing runs.</summary>
    [Fact]
    public void TheReleaseBeforeIsHeldToWhatAnInstallLeaves()
    {
        string script = File.ReadAllText(Repo.File("tools/Test-InstallerOnRunner.ps1")).ReplaceLineEndings("\n");
        Assert.Contains("if ($step.Expect -in 'installed', 'previous', 'upgraded') { $why += @(Get-SharingLeftProblem $expect $facts) }\n        elseif ($facts.running) {", script, StringComparison.Ordinal);
        string[] judged = Judge("Get-RunnerPlan | Where-Object { $_.Expect -in 'installed', 'previous', 'upgraded' } | ForEach-Object { $_.Name }", new { });
        Assert.Equal(["install-quiet", "repair-quiet", "previous-install", "upgrade-quiet"], judged);
    }

    /// <summary>"No log" and "no settings" mean something only where the app keeps them.</summary>
    [Fact]
    public void TheLogAndTheSettingsAreLookedForWhereTheAppKeepsThem()
    {
        using JsonDocument lifecycle = JsonDocument.Parse(File.ReadAllText(Repo.File("docs/audit/lifecycle.json")));
        JsonElement sharing = lifecycle.RootElement.GetProperty("sharing");
        string app = lifecycle.RootElement.GetProperty("app").GetProperty("program").GetString()!, program = sharing.GetProperty("block").GetString()!;
        Assert.Equal(Sgc.Core.SupportLogStore.PathFor(Path.GetDirectoryName(app)!), sharing.GetProperty("supportLog").GetString());
        Assert.Equal(PuddleJumper.Core.SnowflakeProxy.ConfPath, Path.Combine(Path.GetDirectoryName(program)!, "snowflake.conf"), ignoreCase: true);
    }

    [Fact]
    public void TheStepsAreInstallRepairRemoveUpdateRemoveEachFromAKnownStart()
    {
        string[] plan = Judge("Get-RunnerPlan | ForEach-Object { \"$($_.Action) $($_.Expect) $($_.Damage)\" }", new { });
        Assert.Equal(["state clean False", "quiet-install installed False", "quiet-repair installed True", "quiet-remove clean False", "previous-install previous False", "quiet-install upgraded False", "quiet-remove clean False"], plan);
    }

    [Theory]
    [InlineData("tools/Test-InstallerOnRunner.ps1", null, null)]
    [InlineData("tools/Test-InstallerOnRunner.ps1", "true", "self-hosted")]   // someone's own PC, lent to GitHub
    [InlineData("tools/Test-InstallerOnRunner.ps1", "false", "github-hosted")]
    [InlineData("tools/Build-RunnerTrial.ps1", null, null)]
    [InlineData("tools/Build-RunnerTrial.ps1", "true", "self-hosted")]
    public void NeitherScriptDoesAnythingOnAnotherPc(string script, string? actions, string? environment)
    {
        string made = Path.Combine(_temp, "out");
        string[] arguments = script.Contains("Test-", StringComparison.Ordinal) ? ["-File", Repo.File(script), "-Trial", _temp, "-Out", made] : ["-File", Repo.File(script), "-Out", made];
        (int exit, string said) = PowerShell(new() { ["GITHUB_ACTIONS"] = actions, ["RUNNER_ENVIRONMENT"] = environment }, arguments);
        Assert.Equal(2, exit);
        Assert.Contains("only on a machine GitHub made for the run", said.ReplaceLineEndings(" "), StringComparison.Ordinal);
        Assert.False(Directory.Exists(made));
    }

    /// <summary>What the workflow runs is in the repository, not only on this PC: tools\\ is ignored but for the files .gitignore names.</summary>
    [Fact]
    public void EveryScriptTheWorkflowRunsOrWatchesIsInTheRepository()
    {
        ProcessStartInfo start = new("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = Repo.Root };
        foreach (string a in Tracked) { start.ArgumentList.Add(a); }
        using Process git = Process.Start(start)!;
        HashSet<string> files = [.. git.StandardOutput.ReadToEnd().Split('\n').Select(l => l.Trim())];
        Assert.True(git.WaitForExit(TimeSpan.FromMinutes(1)) && files.Count > 100);
        string workflow = File.ReadAllText(Repo.File(".github/workflows/installer.yml"));
        string[] named = [.. System.Text.RegularExpressions.Regex.Matches(workflow, @"(?:-File |^\s+- ')((?:tools|docs|src)[\\/][\w\\/.-]+\.\w+)(?=['\s])", System.Text.RegularExpressions.RegexOptions.Multiline).Select(m => m.Groups[1].Value.Replace('\\', '/')).Distinct()];
        Assert.True(named.Length >= 5, string.Join(", ", named));
        Assert.All(named, f => Assert.Contains(f, files));
    }

    /// <summary>The block comes before anything is installed, and a run whose block is not confirmed ends: nothing may share from GitHub's machines.</summary>
    [Fact]
    public void NothingIsInstalledBeforeTheSharingProgramIsBlockedAndTheBlockConfirmed()
    {
        string script = File.ReadAllText(Repo.File("tools/Test-InstallerOnRunner.ps1"));
        int on = script.IndexOf("Set-NetFirewallProfile -All -Enabled True", StringComparison.Ordinal), rule = script.IndexOf("New-NetFirewallRule", StringComparison.Ordinal),
            guard = script.IndexOf("Invoke-Guest 'sharing-guard'", StringComparison.Ordinal), stop = script.IndexOf("if ($guard.ok -ne $true", StringComparison.Ordinal),
            steps = script.IndexOf("foreach ($step in @(Get-RunnerPlan))", StringComparison.Ordinal);
        Assert.True(on > 0 && rule > on && guard > rule && stop > guard && steps > stop, "firewall on, rule, guard, stop, then the steps");
        foreach (string word in new[] { "set-up-sharing", "start-app", "open-app", "Start-Service", "Resume-Service", "prove-sharing" })
        {
            Assert.DoesNotContain(word, script, StringComparison.OrdinalIgnoreCase);   // nothing here opens the app or starts sharing
        }
    }
}
