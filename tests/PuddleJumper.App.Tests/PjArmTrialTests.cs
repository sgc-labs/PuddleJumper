// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the trial on Windows on Arm judges by itself (<c>tools\ArmTrial.psm1</c>, #115). Most of it is that nothing but a seen success is a pass: a step that
/// did not run, a machine whose network is closed, and a record of another kind each say so. And that the script does nothing on a PC that is not GitHub's.
/// </summary>
public sealed class PjArmTrialTests : IDisposable
{
    private const string Program = @"C:\ProgramData\SGC Labs\Snowflake\sgc-snowflake.exe";

    private static readonly string[] One = ["x"];
    private static readonly string[] FourOnly = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16"];
    private static readonly string[] SixOnly = ["fc00::/7", "fe80::/10"];

    private readonly string _temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "pj-test-arm-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static (int Exit, string Said) PowerShell(string script, Dictionary<string, string?> environment, params string[] arguments)
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script }.Concat(arguments)) { start.ArgumentList.Add(a); }
        _ = start.Environment.Remove("PSModulePath");
        foreach ((string name, string? value) in environment)
        {
            if (value is null) { _ = start.Environment.Remove(name); } else { start.Environment[name] = value; }
        }
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string said = process.StandardOutput.ReadToEnd();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)));
        return (process.ExitCode, said + error.Result);
    }

    /// <summary>Runs commands with the module in and <paramref name="input"/> as <c>$in</c>: the lines they give.</summary>
    private string[] Judge(string command, object input)
    {
        string data = Path.Combine(_temp, "in.json"), script = Path.Combine(_temp, "judge.ps1");
        File.WriteAllText(data, JsonSerializer.Serialize(input));
        string module = Repo.File("tools/ArmTrial.psm1").Replace("'", "''", StringComparison.Ordinal);
        string start = $"$ErrorActionPreference = 'Stop'\r\nImport-Module '{module}' -Force\r\n";
        string read = $"$in = Get-Content -LiteralPath '{data}' -Raw | ConvertFrom-Json\r\n";
        File.WriteAllText(script, start + read + $"{command}\r\n");
        (int exit, string said) = PowerShell(script, []);
        Assert.True(exit == 0, said);
        return [.. said.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];
    }

    // ---- the version and the published file ----

    [Fact]
    public void OnlyThreeNumbersAreAVersion()
    {
        object sharing = new { started = new { said = "x" }, withInstall = One };
        string[] bad = ["0.9.1", "0.9", "0.9.2.0", "v0.9.2", "0.9.2-beta", "0.9.2\n", " 0.9.2", "0.9.2;whoami", "../0.9.2", "0.09.2", ""];
        string[] said = Judge("foreach ($v in $in.versions) { [bool](Get-ArmVersionProblem $v $in.config) }", new { versions = bad.Append("0.9.2").Append("1.0.0"), config = new { sharing } });
        Assert.Equal([.. bad.Select(_ => "True"), "False", "False"], said);
        Assert.Contains("older Puddle Jumper", Assert.Single(Judge("Get-ArmVersionProblem '0.9.2' $in", new { sharing = new { withInstall = One } })), StringComparison.Ordinal);
    }

    [Fact]
    public void AFileIsTheReleasesOnlyByOneExactLine()
    {
        string a = new('A', 64), b = new('B', 64);
        const string Name = "PuddleJumperSetup-0.9.2.exe";
        string[] lists = [$"{a}  {Name}\r\n{b}  other.exe\r\n", $"{a}  x{Name}\n", $"{a}  {Name}.txt\n", $"{a}  {Name}\n{b}  {Name}\n", $"{a} {Name}\n", $"{a[..63]}  {Name}\n", ""];
        Assert.Equal([$"[{a}]", "[]", "[]", "[]", "[]", "[]", "[]"], Judge($"foreach ($l in $in.lists) {{ \"[$(Get-ListedHash $l '{Name}')]\" }}", new { lists }));
    }

    [Fact]
    public void AProgramsProcessorIsReadFromItsHeader()
    {
        static byte[] Exe(ushort machine)
        {
            byte[] b = new byte[256];
            b[0] = (byte)'M'; b[1] = (byte)'Z'; b[0x3C] = 0x80; b[0x80] = (byte)'P'; b[0x81] = (byte)'E';
            BitConverter.GetBytes(machine).CopyTo(b, 0x84);
            return b;
        }
        string[] files = [.. new[] { Exe(0x8664), Exe(0xAA64), Exe(0x14C), Exe(0x1234), [1, 2, 3], new byte[256] }.Select(Convert.ToBase64String)];
        Assert.Equal(["x64", "Arm64", "x86", "unknown", "unknown", "unknown"], Judge("foreach ($f in $in.files) { Get-ProgramMachine ([Convert]::FromBase64String($f)) }", new { files }));
    }

    [Fact]
    public void AnotherWindowsOrProcessorIsNotThisTrial() => Assert.Equal(["0", "1", "1", "1"], Judge("foreach ($m in $in.machines) { @(Get-ArmMachineProblem $m).Count }", new
    {
        machines = new[] { new { architecture = 12, productType = 1, build = 26200 }, new { architecture = 9, productType = 1, build = 26200 }, new { architecture = 12, productType = 3, build = 26100 }, new { architecture = 12, productType = 1, build = 19045 } },
    }));

    // ---- the broker: reached, blocked by the machine's network, or broken ----

    private const string Page = "# HELP sgc_snowflake_broker_ok x\nsgc_snowflake_broker_ok 1\nsgc_snowflake_broker_last_ok_seconds 1.7979e+09\nsgc_snowflake_bridge_ok 1\nsgc_snowflake_clients 0\nsgc_snowflake_state{state=\"paused_user\"} 0\nsgc_snowflake_state{state=\"running\"} 1\nsgc_snowflake_nat_type{type=\"moderate\"} 1\n";

    [Fact]
    public void TheStatusPageIsReadAsTheHostWritesIt() =>
        Assert.Equal(["1 1797900000 1 running moderate", "[] [] []"], Judge("$p = Read-SharingPage $in.page; \"$($p.broker) $($p.brokerLast) $($p.bridge) $($p.state) $($p.nat)\"; $p = Read-SharingPage 'forbidden'; \"[$($p.broker)] [$($p.state)] [$($p.nat)]\"", new { page = Page }));

    [Fact]
    public void BlockedIsNotBrokenAndNeitherIsAPass()
    {
        object Case(object? page, bool broker, bool relay) => new { page, since = 1000, broker, relay };
        object cases = new[]
        {
            Case(new { broker = 1, brokerLast = 1000, bridge = 1, state = "running" }, false, false),   // reached: what else can is of no interest
            Case(new { broker = 1, brokerLast = 999, bridge = 1, state = "running" }, true, true),      // reached before it was let out
            Case(new { broker = 0, brokerLast = 0, bridge = 1, state = "running" }, true, true),        // others get there, it does not
            Case(new { broker = 0, brokerLast = 0, bridge = 1, state = "running" }, false, true),       // nobody gets there
            Case(new { broker = -1, brokerLast = 0, bridge = 0, state = "starting" }, true, false),     // it checks the Snowflake server before it polls
            Case(null, false, false),                                                                    // no page: the program, whatever the network
        };
        Assert.Equal(["pass", "fail", "fail", "not tried", "not tried", "fail"], Judge("foreach ($c in $in.cases) { (Get-BrokerResult $c.page $c.since $c.broker $c.relay).result }", new { cases }));
    }

    // ---- the service, a setting, Stop sharing ----

    private static Dictionary<string, object> Service() => new()
    {
        ["found"] = true, ["account"] = @"NT AUTHORITY\LocalService", ["state"] = "Running", ["startMode"] = "Auto", ["delayed"] = true, ["running"] = Program, ["machine"] = "x64", ["rules"] = new[] { Rule() },
    };

    private static Dictionary<string, object> Rule() => new()
    {
        ["enabled"] = true, ["direction"] = "Outbound", ["action"] = "Block", ["program"] = Program,
        ["addresses"] = new[] { "LocalSubnet", "10.0.0.0/255.0.0.0", "172.16.0.0/255.240.0.0", "192.168.0.0/255.255.0.0", "169.254.0.0/255.255.0.0", "fc00::/7", "fe80::/10" },
    };

    private static Dictionary<string, object> With(Dictionary<string, object> of, string name, object value) => new(of) { [name] = value };

    [Fact]
    public void EachThingOfTheServiceIsLookedAt()
    {
        Dictionary<string, object> noSix = With(Rule(), "addresses", FourOnly);
        Dictionary<string, object> noFour = With(Rule(), "addresses", SixOnly);
        object[] cases =
        [
            Service(), With(Service(), "found", false), With(Service(), "account", "LocalSystem"), With(Service(), "state", "Paused"), With(Service(), "startMode", "Manual"), With(Service(), "delayed", false),
            With(Service(), "running", @"C:\other.exe"), With(Service(), "machine", "Arm64"), With(Service(), "rules", Array.Empty<object>()), With(Service(), "rules", new[] { Rule(), Rule() }),
            With(Service(), "rules", new[] { With(Rule(), "enabled", false) }), With(Service(), "rules", new[] { With(Rule(), "action", "Allow") }), With(Service(), "rules", new[] { With(Rule(), "program", "Any") }),
            With(Service(), "rules", new[] { noSix }), With(Service(), "rules", new[] { noFour }),
        ];
        Assert.Equal(["0", "1", "1", "1", "1", "1", "1", "1", "1", "1", "1", "1", "1", "2", "4"], Judge($"foreach ($c in $in.cases) {{ @(Get-ArmServiceProblem $c '{Program}').Count }}", new { cases }));
    }

    [Fact]
    public void ASettingIsSavedOnlyWhenTheFileSaysSo()
    {
        static object Case(string before, string after, params string[] pressed) => new { before, after, pressed };
        object cases = new[]
        {
            Case("CapGB=0\r\nEnabled=1\r\n", "CapGB=100\r\nEnabled=1\r\n", "ASettings 'Settings'", "ASave 'Save'"), Case("Enabled=1\n", "CapGB=100\n", "ASave 'Save'"), Case("CapGB=0\n", "CapGB=0\n", "ASave 'Save'"),
            Case("CapGB=0\n", "CapGB=100\n", "ASettings 'Settings'"), Case("CapGB=5\n", "CapGB=100\n", "ASave 'Save'"), Case("", "CapGB=100\n", "ASave 'Save'"), Case("CapGB=0\n", "", "ASave 'Save'"),
        };
        Assert.Equal(["pass", "pass", "fail", "fail", "not tried", "fail", "fail"], Judge("foreach ($c in $in.cases) { (Get-SettingsResult $c.before $c.after @($c.pressed)).result }", new { cases }));
    }

    [Fact]
    public void AStopIsTheAppsWordWindowsWordAndTheKeptFile()
    {
        static object Case(string[] pressed, string status, string service, bool file, string error = "") => new { run = new { pressed, status, error }, service, file };
        string[] stop = ["AAction 'Stop sharing'"];
        object cases = new[]
        {
            Case(stop, "Stopped. Stays off", "Paused", true), Case([], "Stopped", "Paused", true), Case(["AAction 'Start sharing'"], "Stopped", "Paused", true),
            Case(stop, "Sharing. Waiting", "Paused", true), Case(stop, "Stopped", "Running", true), Case(stop, "Stopped", "Paused", false), Case(stop, "Stopped", "Paused", true, "not blocked"),
        };
        Assert.Equal(["0", "1", "1", "1", "1", "1", "1"], Judge("foreach ($c in $in.cases) { @(Get-StopProblem $c.run $c.service $c.file).Count }", new { cases }));
    }

    [Fact]
    public void OnlyAWindowAfterOneStartIsAPass()
    {
        static object Case(bool shown, int processes, bool? second) => new { shown, seconds = 120, processes, shownBySecondStart = second };
        string[] said = Judge("foreach ($c in $in.cases) { $r = Get-OpenResult $c; \"$($r.result) $($r.why)\" }", new { cases = new[] { Case(true, 1, null), Case(false, 1, true), Case(false, 1, false), Case(false, 0, true) } });
        Assert.Equal(["pass", "fail the app ran and showed no window in 120 s; a second start showed it", "fail the app ran and showed no window in 120 s; a second start did not show it either", "fail the app ended without showing its window; a second start showed it"], said);
    }

    [Fact]
    public void TheTrayFixIsProvedOnlyWhileWindowsRefusesIcons()
    {
        static object Case(bool before, bool after, bool shown) => new { before, after, look = new { shown, seconds = 120, processes = 1, shownBySecondStart = false } };
        object cases = new[] { Case(true, true, true), Case(true, true, false), Case(true, false, false), Case(true, false, true), Case(false, false, true) };
        Assert.Equal(["pass", "fail", "fail", "not tried", "not tried"], Judge("foreach ($c in $in.cases) { (Get-NoTrayResult $c.before $c.after $c.look 'x').result }", new { cases }));
        Assert.Contains("(in front: 'explorer')", Assert.Single(Judge("(Get-NoTrayResult $false $false $null \"in front: 'explorer'\").why", new { })), StringComparison.Ordinal);
    }

    [Fact]
    public void TheComparisonIsForAnX64PcAndNeverLetsTheSharingProgramOut()
    {
        Assert.Equal(["0", "1", "1", "0"], Judge("foreach ($a in 9, 12) { $f = [pscustomobject]@{ architecture = $a; productType = 3; build = 26100 }; @(Get-ArmMachineProblem $f -Compare).Count; $f.productType = 1; @(Get-ArmMachineProblem $f).Count }", new { }));
        Assert.Equal(["no-tray", "broker"], Judge("$c = @((Get-ArmTrialPlan -Compare).Keys); (Get-ArmTrialPlan).Keys | Where-Object { $c -cnotcontains $_ }", new { }));
    }

    // ---- the verdict ----

    [Fact]
    public void OnlyEveryStepPassedIsAGoodEnd()
    {
        const string Command = "$plan = Get-ArmTrialPlan; foreach ($c in $in.cases) { $r = @($plan.Keys | Where-Object { $_ -ne $c.without } | ForEach-Object { [pscustomobject]@{ step = $_; result = $(if ($_ -eq $c.step) { $c.result } else { 'pass' }); why = ''; seconds = 1 } }); if ($c.twice) { $r += $r[0] }; $v = Get-ArmVerdict $plan $r; \"$($v.verdict) $($v.exitCode) $($v.steps.Count -eq $plan.Count)\" }; $v = Get-ArmVerdict $plan @(); \"$($v.verdict) $($v.exitCode)\"";
        static object Case(string step = "", string result = "", string without = "", bool twice = false) => new { step, result, without, twice };
        Assert.Equal(["works 0 True", "does not 1 True", "not known 3 True", "not known 3 True", "does not 1 True", "does not 1 True", "works 0 True", "does not 1 True", "not known 3"],
            Judge(Command, new { cases = new[] { Case(), Case("stop", "fail"), Case("broker", "not tried"), Case(without: "remove"), Case("stop", "Pass"), Case(twice: true), Case("no-tray", "not tried"), Case("no-tray", "fail") } }));
    }

    [Fact]
    public void TheSummaryNeverCallsAnUntriedStepAPass()
    {
        const string Command = "$plan = Get-ArmTrialPlan; $r = @($plan.Keys | ForEach-Object { [pscustomobject]@{ step = $_; result = $(if ($_ -eq 'broker') { 'not tried' } else { 'pass' }); why = 'a|b <img>'; seconds = 1 } }); Format-ArmSummary (Get-ArmVerdict $plan $r) '0.9.2' 'Windows' @('a note')";
        string[] lines = Judge(Command, new { });
        Assert.StartsWith("## Not known: nothing failed", lines[0], StringComparison.Ordinal);
        Assert.Contains("1 of 15 steps could not be tried", lines[0], StringComparison.Ordinal);
        Assert.Contains("could not be tried", Assert.Single(lines, l => l.Contains("broker", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.DoesNotContain(lines, l => l.Contains("<img", StringComparison.Ordinal) || l.Contains("a|b", StringComparison.Ordinal));   // what an app or a server said cannot make markup
    }

    [Fact]
    public void TheSummarySaysWhenTheTrayFixIsNotProved()
    {
        const string Command = "$plan = Get-ArmTrialPlan -Compare:$in.compare; $r = @($plan.Keys | ForEach-Object { [pscustomobject]@{ step = $_; result = $(if ($_ -eq 'no-tray') { $in.tray } else { 'pass' }); why = ''; seconds = 1 } }); Format-ArmSummary (Get-ArmVerdict $plan $r) '0.9.3' 'Windows' @()";
        string[] untried = Judge(Command, new { compare = false, tray = "not tried" });
        Assert.Equal("## Puddle Jumper 0.9.3 passed every step but one, which could not be tried, on Windows", untried[0]);
        _ = Assert.Single(untried, l => l.Contains("The tray fix is not proved on Arm", StringComparison.Ordinal));
        foreach (bool compare in new[] { false, true })
        {
            string[] passed = Judge(Command, new { compare, tray = "pass" });
            Assert.Equal("## Puddle Jumper 0.9.3 passed every step on Windows", passed[0]);
            Assert.DoesNotContain(passed, l => l.Contains("not proved", StringComparison.Ordinal));
        }
    }

    // ---- the script ----

    [Fact]
    public void ItDoesNothingOnAPcThatIsNotGitHubs()
    {
        foreach (Dictionary<string, string?> pc in new Dictionary<string, string?>[] { new() { ["GITHUB_ACTIONS"] = null, ["RUNNER_ENVIRONMENT"] = null }, new() { ["GITHUB_ACTIONS"] = "true", ["RUNNER_ENVIRONMENT"] = "self-hosted" } })
        {
            string to = Path.Combine(_temp, "out");
            (int exit, string said) = PowerShell(Repo.File("tools/Test-ArmTrial.ps1"), pc, "-Version", "0.9.2", "-Out", to);
            Assert.Equal(2, exit);
            Assert.Contains("only on a machine GitHub made", said, StringComparison.Ordinal);
            Assert.False(Directory.Exists(to));
        }
    }
}
