// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The release's Microsoft Defender check: tools\Test-Defender.ps1 and its place in tools\Get-ReleaseSums.ps1. The script is run in Windows PowerShell
/// against a stand-in for MpCmdRun.exe (a .cmd file that says what a scenario needs and logs how it was called) and stand-ins for what
/// Get-MpComputerStatus and Get-MpPreference say, so these tests never ask this PC's Defender anything. Only a clean result lets a release go on: a
/// detection, any output it does not know, and a Defender that is not this PC's antivirus or not set as on a home PC each stop it, and the record
/// never shows the real paths.
/// </summary>
public sealed class PjDefenderScanTests : IDisposable
{
    private static string Script => Repo.File("tools/Test-Defender.ps1");

    private static string PowerShell => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    private readonly string _temp = Path.Combine(Path.GetTempPath(), "pj-test-defender-" + Guid.NewGuid().ToString("N"));

    private string Setup => Path.Combine(_temp, "PuddleJumperSetup-0.9.0.exe");

    private string Taken => Path.Combine(_temp, "work");

    private string Record => Path.Combine(_temp, "out", "defender.txt");

    private string Log => Path.Combine(_temp, "calls.txt");

    private string Fake => Path.Combine(_temp, "MpCmdRun.cmd");

    private const string Good = "[pscustomobject]@{ AMServiceEnabled = $true; AntivirusEnabled = $true; AMRunningMode = 'Normal'; RealTimeProtectionEnabled = $true; IsTamperProtected = $true; AMProductVersion = '4.18.26110.5'; AMEngineVersion = '1.1.26110.6'; AntivirusSignatureVersion = '1.465.1.0'; AntivirusSignatureLastUpdated = [DateTime]'2026-12-10' }";

    private const string GoodPreference = "[pscustomobject]@{ MAPSReporting = 2; SubmitSamplesConsent = 1; DisableBlockAtFirstSeen = $false }";

    public PjDefenderScanTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(Taken, "msi"));
        File.WriteAllText(Setup, "not a real setup program");
        File.WriteAllText(Path.Combine(Taken, "msi", "PuddleJumper.App.exe"), "not a real program");
    }

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); }
        catch (IOException) { /* a temporary folder left behind is only a folder */ }
        catch (UnauthorizedAccessException) { /* the same */ }
    }

    /// <summary>
    /// Writes the stand-in for MpCmdRun.exe: for -SignatureUpdate it says one line and ends with <paramref name="updateCode"/>; for a scan it says
    /// <paramref name="scanLines"/>, with {FILE} as the path it was given, and ends with <paramref name="scanCode"/>. Every call is logged.
    /// </summary>
    private void WriteFake(int scanCode, string[] scanLines, int updateCode = 0)
    {
        static string Escape(string line) => Regex.Replace(line, "[<>|&^()]", m => "^" + m.Value);
        StringBuilder cmd = new();
        _ = cmd.Append("@echo off\r\n");
        _ = cmd.Append("echo %*>>\"").Append(Log).Append("\"\r\n");
        _ = cmd.Append("if \"%~1\"==\"-SignatureUpdate\" goto update\r\n");
        _ = cmd.Append("echo Scan starting...\r\necho Scan finished.\r\n");
        foreach (string line in scanLines)
        {
            _ = cmd.Append(line.Length == 0 ? "echo.\r\n" : "echo " + Escape(line).Replace("{FILE}", "%~5", StringComparison.Ordinal) + "\r\n");
        }
        _ = cmd.Append("exit /b ").Append(scanCode).Append("\r\n");
        _ = cmd.Append(":update\r\necho Signature update finished.\r\nexit /b ").Append(updateCode).Append("\r\n");
        File.WriteAllText(Fake, cmd.ToString(), Encoding.ASCII);
    }

    /// <summary>Runs the script on the setup program and the folder taken out of it, as Get-ReleaseSums.ps1 does; the exit code and all it said, on one line.</summary>
    private (int Code, string Said) Run(string status = Good, string preference = GoodPreference, string? mpCmdRun = null)
    {
        static string Quote(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
        string command = "& " + Quote(Script) + " -Path " + Quote(Setup) + "," + Quote(Taken) + " -Label 'PuddleJumperSetup-0.9.0.exe','taken out of the setup program' -Out " + Quote(Record)
            + " -MpCmdRun " + Quote(mpCmdRun ?? Fake) + " -Status (" + status + ") -Preference (" + preference + "); exit $LASTEXITCODE";
        ProcessStartInfo start = new(PowerShell)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", command }) { start.ArgumentList.Add(a); }
        // Windows PowerShell builds its own module path when none is given. One inherited from PowerShell 7 (as on the CI runner, whose test
        // steps run in pwsh) points it at 7's modules, and Get-FileHash, a script function in 5.1's own Utility module, is then not found.
        _ = start.Environment.Remove("PSModulePath");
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

    private string[] Calls => File.Exists(Log) ? File.ReadAllLines(Log) : [];

    private string RecordText => File.ReadAllText(Record);

    private static readonly string[] Clean = ["Scanning {FILE} found no threats."];

    // the form Defender's command line gives a detection in, with -DisableRemediation (the threat block after the summary line)
    private static readonly string[] Eicar =
    [
        "Scanning {FILE} found 1 threats.",
        "",
        "<===========================LIST OF DETECTED THREATS==========================>",
        "----------------------------- Threat information ------------------------------",
        "Threat               : Virus:DOS/EICAR_Test_File",
        "Resources            : 1 total",
        "    file             : {FILE}",
        "-------------------------------------------------------------------------------",
    ];

    [Fact]
    public void WindowsPowerShellParsesTheScriptWithNoErrors()
    {
        ProcessStartInfo start = new(PowerShell) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (string a in new[] { "-NoProfile", "-Command", "$e = $null; [void][System.Management.Automation.Language.Parser]::ParseFile($env:PJ_TEST_FILE, [ref]$null, [ref]$e); 'errors=' + @($e).Count" }) { start.ArgumentList.Add(a); }
        start.Environment["PJ_TEST_FILE"] = Script;
        _ = start.Environment.Remove("PSModulePath");   // as in Run: Windows PowerShell's own module path, never PowerShell 7's
        using Process process = Process.Start(start)!;
        string said = process.StandardOutput.ReadToEnd();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)), "Windows PowerShell did not finish");
        Assert.Contains("errors=0", said, StringComparison.Ordinal);
        Assert.DoesNotContain(File.ReadAllBytes(Script), b => b > 127);   // Windows PowerShell reads a file without a byte order mark as the PC's code page
    }

    [Fact]
    public void ACleanScanOfEveryPathPassesAndSaysSo()
    {
        WriteFake(0, Clean);
        (int code, string said) = Run();
        Assert.True(code == 0, said);
        Assert.Contains("Result: PASS", RecordText, StringComparison.Ordinal);
        Assert.Contains("- PuddleJumperSetup-0.9.0.exe: no threats", RecordText, StringComparison.Ordinal);
        Assert.Contains("- taken out of the setup program: no threats", RecordText, StringComparison.Ordinal);
        // the update first, then one custom scan of each path, changing nothing
        string[] calls = Calls;
        Assert.Equal(3, calls.Length);
        Assert.Equal("-SignatureUpdate", calls[0].Trim());
        Assert.Contains("-Scan -ScanType 3 -File " + Setup + " -DisableRemediation", calls[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("-Scan -ScanType 3 -File " + Taken + " -DisableRemediation", calls[2], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheRecordHashesEachFileButHidesRealPaths()
    {
        WriteFake(0, Clean);
        Assert.Equal(0, Run().Code);
        string record = RecordText;
        Assert.DoesNotContain(_temp, record, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\'), record, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"[0-9A-F]{64}  PuddleJumperSetup-0\.9\.0\.exe", record);
        Assert.Matches(@"[0-9A-F]{64}  taken out of the setup program\\msi\\PuddleJumper\.App\.exe", record);
        Assert.Contains("Scanning PuddleJumperSetup-0.9.0.exe found no threats.", record, StringComparison.Ordinal);   // Defender's own words, the path shown by its label
        Assert.Contains("security intelligence 1.465.1.0", record, StringComparison.Ordinal);
        Assert.Contains("tamper protection True", record, StringComparison.Ordinal);
    }

    /// <summary>In a folder, Defender passes over a file it cannot open and still says it found nothing: that is not a clean scan.</summary>
    [Fact]
    public void AFileAnotherProgramHoldsMakesACleanAnswerNoAnswer()
    {
        WriteFake(0, Clean);
        using FileStream held = new(Path.Combine(Taken, "msi", "PuddleJumper.App.exe"), FileMode.Open, FileAccess.Read, FileShare.None);
        (int code, _) = Run();
        Assert.Equal(2, code);
        Assert.Contains("Result: NOT CHECKED", RecordText, StringComparison.Ordinal);
        Assert.Contains(@"Why: taken out of the setup program: 1 could not be opened, so Defender may have passed over it: taken out of the setup program\msi\PuddleJumper.App.exe", RecordText, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderWithNoFileInItIsNotClean()
    {
        File.Delete(Path.Combine(Taken, "msi", "PuddleJumper.App.exe"));
        WriteFake(0, Clean);
        Assert.Equal(2, Run().Code);
        Assert.Contains("there is no file in it", RecordText, StringComparison.Ordinal);
    }

    /// <summary>While Defender scans, no other program can change, take away or lock a file, and one that comes is noticed. The stand-in tries.</summary>
    [Fact]
    public void FilesAreHeldWhileTheyAreScanned()
    {
        string program = Path.Combine(Taken, "msi", "PuddleJumper.App.exe");
        WriteFake(0, Clean);
        string fake = File.ReadAllText(Fake);
        string tries = "del /f /q \"" + program + "\" 2>nul\r\n(echo changed>\"" + program + "\") 2>nul\r\n";
        File.WriteAllText(Fake, fake.Replace("echo Scan starting...", tries + "echo Scan starting...", StringComparison.Ordinal), Encoding.ASCII);
        (int code, string said) = Run();
        Assert.True(code == 0, said);
        Assert.Equal("not a real program", File.ReadAllText(program));
        File.WriteAllText(program, "not a real program");   // let go again once the scan is over

        File.WriteAllText(Fake, fake.Replace("echo Scan starting...", "echo new>\"" + Path.Combine(Taken, "came.exe") + "\"\r\necho Scan starting...", StringComparison.Ordinal), Encoding.ASCII);
        Assert.Equal(2, Run().Code);
        Assert.Contains("a file came while it was scanned: taken out of the setup program\\came.exe", RecordText, StringComparison.Ordinal);
    }

    [Fact]
    public void ADetectionStopsTheReleaseAndNamesTheThreat()
    {
        WriteFake(2, Eicar);   // "Malware found and not remediated"
        (int code, string said) = Run();
        Assert.Equal(1, code);
        Assert.Contains("Virus:DOS/EICAR_Test_File", said, StringComparison.Ordinal);
        Assert.Contains("Result: DETECTED", RecordText, StringComparison.Ordinal);
        Assert.Contains("DETECTED: Virus:DOS/EICAR_Test_File", RecordText, StringComparison.Ordinal);
    }

    [Fact]
    public void ADetectionCountsWhateverTheExitCodeSays()
    {
        WriteFake(0, ["Scanning {FILE} found 1 threats."]);
        Assert.Equal(1, Run().Code);
        WriteFake(0, Clean.Concat(["Threat               : Trojan:Win32/Example"]).ToArray());
        Assert.Equal(1, Run().Code);
    }

    [Fact]
    public void AScanErrorIsNotAPass()
    {
        WriteFake(2, ["CmdTool: Failed with hr = 0x80508023. Check C:\\Users\\x\\AppData\\Local\\Temp\\MpCmdRun.log for more information"]);
        (int code, _) = Run();
        Assert.Equal(2, code);
        Assert.Contains("Result: NOT CHECKED", RecordText, StringComparison.Ordinal);
    }

    [Fact]
    public void OutputItDoesNotKnowIsNotAPass()
    {
        WriteFake(0, ["Something else entirely."]);
        Assert.Equal(2, Run().Code);
        WriteFake(2, Clean);   // the clean words with an exit code that is not 0
        Assert.Equal(2, Run().Code);
    }

    [Fact]
    public void ACleanLineForAnotherPathIsNotAPass()
    {
        WriteFake(0, ["Scanning C:\\Somewhere\\else found no threats."]);
        Assert.Equal(2, Run().Code);
    }

    [Theory]
    [InlineData("AMRunningMode = 'Normal'", "AMRunningMode = 'Passive Mode'", "running mode")]
    [InlineData("AMRunningMode = 'Normal'", "AMRunningMode = 'EDR Block Mode'", "running mode")]
    [InlineData("AntivirusEnabled = $true", "AntivirusEnabled = $false", "antivirus is off")]
    [InlineData("AMServiceEnabled = $true", "AMServiceEnabled = $false", "service is not running")]
    [InlineData("RealTimeProtectionEnabled = $true", "RealTimeProtectionEnabled = $false", "real-time protection is off")]
    public void ADefenderNotInChargeStopsBeforeAnyScan(string from, string to, string why)
    {
        WriteFake(0, Clean);
        (int code, string said) = Run(status: Good.Replace(from, to, StringComparison.Ordinal));
        Assert.Equal(2, code);
        Assert.Contains(why, said, StringComparison.Ordinal);
        Assert.Empty(Calls);
        Assert.Contains("Result: NOT CHECKED", RecordText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MAPSReporting = 2", "MAPSReporting = 0", "cloud-delivered protection is off")]
    [InlineData("SubmitSamplesConsent = 1", "SubmitSamplesConsent = 2", "samples are not sent automatically")]
    [InlineData("DisableBlockAtFirstSeen = $false", "DisableBlockAtFirstSeen = $true", "block at first sight is turned off")]
    public void SettingsUnlikeAHomePcStopTheReleaseBeforeAnyScan(string from, string to, string why)
    {
        WriteFake(0, Clean);
        (int code, string said) = Run(preference: GoodPreference.Replace(from, to, StringComparison.Ordinal));
        Assert.Equal(2, code);
        Assert.Contains(why, said, StringComparison.Ordinal);
        Assert.Empty(Calls);
    }

    [Fact]
    public void ADefenderTooOldToGiveARunningModeIsSaidToBeTooOld()
    {
        WriteFake(0, Clean);
        (int code, string said) = Run(status: Good.Replace("AMRunningMode = 'Normal'; ", string.Empty, StringComparison.Ordinal));
        Assert.Equal(2, code);
        Assert.Contains("is too old to say", said, StringComparison.Ordinal);
        Assert.DoesNotContain("not this PC's antivirus: its running mode", said, StringComparison.Ordinal);
        Assert.Empty(Calls);
    }

    [Fact]
    public void AFileThatCannotBeReadIsSaidSoWhereItsHashWouldBe()
    {
        WriteFake(2, Eicar);
        using FileStream held = new(Setup, FileMode.Open, FileAccess.Read, FileShare.None);   // as real-time protection holds a detected file
        (int code, string said) = Run();
        Assert.Equal(1, code);
        Assert.Contains("SHA-256 not read (Defender may be blocking the file)  PuddleJumperSetup-0.9.0.exe", RecordText, StringComparison.Ordinal);
        Assert.DoesNotContain("Get-FileHash", said, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedUpdateStopsTheReleaseBeforeAnyScan()
    {
        WriteFake(0, Clean, updateCode: 2);
        (int code, string said) = Run();
        Assert.Equal(2, code);
        Assert.Contains("could not be updated", said, StringComparison.Ordinal);
        Assert.Single(Calls);
    }

    [Fact]
    public void NoMpCmdRunStopsTheRelease()
    {
        (int code, string said) = Run(mpCmdRun: Path.Combine(_temp, "none", "MpCmdRun.exe"));
        Assert.Equal(2, code);
        Assert.Contains("MpCmdRun.exe is not on this PC", said, StringComparison.Ordinal);
        Assert.True(File.Exists(Record), "a record is written when the check cannot be made, too");
    }

    /// <summary>Get-ReleaseSums.ps1 runs the check on the setup program and all taken out of it before it writes SHA256SUMS.txt, and stops when it does not pass.</summary>
    [Fact]
    public void ReleaseSumsCheckBeforeWritingAndStopUnlessAPass()
    {
        string script = File.ReadAllText(Repo.File("tools/Get-ReleaseSums.ps1"));
        int check = script.IndexOf("& (Join-Path $PSScriptRoot 'Test-Defender.ps1') -Path $setupPath, $work", StringComparison.Ordinal);
        int stop = script.IndexOf("if ($defender -ne 0) { throw", StringComparison.Ordinal);
        int write = script.IndexOf("[IO.File]::WriteAllText($target", StringComparison.Ordinal);
        Assert.True(check > 0 && stop > check && write > stop, "the Defender check, then the stop, then SHA256SUMS.txt");
        Assert.Contains("$defender = $LASTEXITCODE", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleasePageSaysWhatTheCheckDoes()
    {
        string page = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        Assert.Contains("tools\\Test-Defender.ps1", page, StringComparison.Ordinal);
        Assert.Contains("-Scan -ScanType 3 -File", page, StringComparison.Ordinal);
        Assert.Contains("-DisableRemediation", page, StringComparison.Ordinal);
        Assert.Contains("-defender.txt", page, StringComparison.Ordinal);
    }
}
