// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// snowflake\build.ps1 itself (issue #39), moved here from Chappaai's tests with the Snowflake host build (WorkflowSecurityTests has the workflow's rules). The file is plain
/// text Windows PowerShell can read, and every way the script is told to stop before it does anything stops: from a copy in a temporary folder with no SHA256SUMS or licence file,
/// each case ends before anything is downloaded, unpacked or built, and the zip it is pointed at does not exist, so a check that stopped working would fail on that and not download.
/// </summary>
public sealed class SnowflakeBuildScriptTests : IDisposable
{
    private static string Script => Path.Combine(RepoRoot.Path, "snowflake", "build.ps1");

    private static string PowerShell => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    private static bool Elevated
    {
        get
        {
            using WindowsIdentity id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    private readonly string _temp = Path.Combine(Path.GetTempPath(), "pj-test-sfbuild-" + Guid.NewGuid().ToString("N"));

    private string Copy => Path.Combine(_temp, "snowflake", "build.ps1");

    public SnowflakeBuildScriptTests()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(Copy)!);
        File.Copy(Script, Copy);
    }

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); }
        catch (IOException) { /* a temporary folder left behind is only a folder */ }
        catch (UnauthorizedAccessException) { /* the same */ }
    }

    /// <summary>Runs Windows PowerShell with these arguments and the environment variable GITHUB_ACTIONS set to <paramref name="ci"/> (removed when null); the exit code and all it said, on one line.</summary>
    private static (int Code, string Out) RunPowerShell(string? ci, IEnumerable<string> arguments, string? fileEnvironment = null)
    {
        ProcessStartInfo start = new(PowerShell)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string a in arguments) { start.ArgumentList.Add(a); }
        if (ci is null) { _ = start.Environment.Remove("GITHUB_ACTIONS"); } else { start.Environment["GITHUB_ACTIONS"] = ci; }
        if (fileEnvironment is not null) { start.Environment["PJ_TEST_FILE"] = fileEnvironment; }
        using Process process = Process.Start(start)!;
        StringBuilder said = new();
        process.OutputDataReceived += (_, e) => { lock (said) { _ = said.Append(e.Data).Append(' '); } };
        process.ErrorDataReceived += (_, e) => { lock (said) { _ = said.Append(e.Data).Append(' '); } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)), "Windows PowerShell did not finish");
        process.WaitForExit();   // the output events are done once this returns
        lock (said) { return (process.ExitCode, Regex.Replace(said.ToString(), @"\s+", " ")); }
    }

    /// <summary>Runs the copy of build.ps1 as a person or the build machine would, pointed at a zip that does not exist.</summary>
    private (int Code, string Out) RunCopy(string? ci, params string[] buildArguments) =>
        RunPowerShell(ci, ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Copy, "-GoZip", Path.Combine(_temp, "none.zip"), .. buildArguments]);

    private bool Wrote => File.Exists(Path.Combine(_temp, "snowflake", "SHA256SUMS")) || Directory.Exists(Path.Combine(_temp, ".build"));

    [Fact]
    public void TheScriptIsAsciiWithWindowsLineEndingsAndNoByteOrderMark()
    {
        byte[] bytes = File.ReadAllBytes(Script);
        Assert.DoesNotContain(bytes, b => b > 127);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "a byte order mark");
        string text = Encoding.ASCII.GetString(bytes);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""), StringComparison.Ordinal);   // every line ends CR LF
    }

    [Fact]
    public void WindowsPowerShellParsesTheScriptWithNoErrors()
    {
        (int code, string said) = RunPowerShell(null,
            ["-NoProfile", "-Command", "$e = $null; [void][System.Management.Automation.Language.Parser]::ParseFile($env:PJ_TEST_FILE, [ref]$null, [ref]$e); 'errors=' + @($e).Count"],
            Script);
        Assert.Equal(0, code);
        Assert.Contains("errors=0", said, StringComparison.Ordinal);
    }

    [Fact]
    public void OnGitHubAMissingSumsFileFailsTheBuildAndNothingIsWrittenOrDownloaded()
    {
        (int code, string said) = RunCopy("true");
        Assert.NotEqual(0, code);
        Assert.Contains("SHA256SUMS is missing", said, StringComparison.Ordinal);
        Assert.DoesNotContain("administrator", said, StringComparison.Ordinal);   // on the build machine being elevated is expected, and no reason to stop
        Assert.False(Wrote, "something was written");
    }

    [Fact]
    public void CheckAloneFailsWhenSumsAreMissingAndAnElevatedPersonIsRefusedFirst()
    {
        (int code, string said) = RunCopy(null, "-Check");
        Assert.NotEqual(0, code);
        Assert.Contains(Elevated ? "not as administrator" : "SHA256SUMS is missing", said, StringComparison.Ordinal);
        Assert.False(Wrote, "something was written");
    }

    [Fact]
    public void CheckAndUpdateTogetherAreRefused()
    {
        (int code, string said) = RunCopy(null, "-Check", "-Update");
        Assert.NotEqual(0, code);
        Assert.Contains("use one or the other", said, StringComparison.Ordinal);
        Assert.False(Wrote, "something was written");
    }

    [Fact]
    public void OnGitHubAMissingLicenceFileFailsTheBuildToo()
    {
        File.WriteAllText(Path.Combine(_temp, "snowflake", "SHA256SUMS"), "0  x\n");
        (int code, string said) = RunCopy("true");
        Assert.NotEqual(0, code);
        Assert.Contains("LICENSE-snowflake.txt is missing", said, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_temp, ".build")), "something was unpacked");
    }
}
