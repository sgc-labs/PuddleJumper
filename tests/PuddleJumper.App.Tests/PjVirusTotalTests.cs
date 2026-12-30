// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The VirusTotal script hands its API key to curl.exe through curl's standard input, never on curl's command line, which any program on the PC can read (#227).
/// The script talks to VirusTotal itself, so it is run by hand at a release. Here a copy of it runs with VirusTotal's answers, curl.exe and the waits stood in for, and
/// a made-up key: nothing leaves the PC, and any request a test did not expect ends the run.
/// </summary>
public sealed class PjVirusTotalTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("pj-virustotal-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); }
        catch (IOException) { /* a temporary folder left behind is only a folder */ }
        catch (UnauthorizedAccessException) { /* the same */ }
    }

    private const string Key = "a-made-up-key";

    private const string KeyLine = "$key = [Environment]::GetEnvironmentVariable('VT_API_KEY', 'User')";

    private const string First = "PuddleJumperSetup-9.9.9.exe", Second = "PuddleJumper.App.exe";

    private const string StandIns = """
        $answers = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'answers.json') -Raw | ConvertFrom-Json
        $given = @{}
        [Console]::InputEncoding = [Text.Encoding]::UTF8   # a UTF-8 console, where Windows PowerShell puts a byte order mark before what it pipes
        function Note($Text) { Add-Content -LiteralPath (Join-Path $PSScriptRoot 'calls.txt') -Value $Text }
        function Start-Sleep { }
        function curl.exe {
            if (-not (@($input) | & "$env:SystemRoot\System32\findstr.exe" /b /c:x-apikey)) { Note 'THE KEY CAME WITH A MARK' }
            $name = @($args | Where-Object { "$_" -like 'file=@*' })[0] -replace '^.*[\\/]', ''
            Note "UPLOAD $name"
            '{"data":{"id":"new-' + $name + '"}}'
        }
        function Invoke-RestMethod($Method, $Uri, $Headers, $ContentType, $Body, $TimeoutSec) {
            $call = "$Method $Uri"
            Note $call
            $mine = @($answers | Where-Object { $call -match $_.Call })
            if ($mine.Count -eq 0) { throw "No answer was made up for $call" }
            $n = [int]$given[$mine[0].Call]
            $given[$mine[0].Call] = $n + 1
            $answer = $mine[[Math]::Min($n, $mine.Count - 1)]
            if ($null -eq $answer.Body) { throw (New-Object Exception 'not found' | Add-Member -PassThru -NotePropertyName Response -NotePropertyValue ([pscustomobject]@{ StatusCode = 404 })) }
            return $answer.Body
        }
        $paths = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'paths.txt'))
        & (Join-Path $PSScriptRoot 'script.ps1') -Path $paths -Version 9.9.9 @args
        $code = $LASTEXITCODE
        if ([Console]::InputEncoding.GetPreamble().Length -ne 3) { Note 'THE CONSOLE WAS LEFT CHANGED' }
        exit $code
        """;

    private static string Sha(string file) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(file)));   // each made-up file holds its own name

    private const long Earlier = 1_781_000_000, Now = 1_782_000_000;   // 9 and 21 June 2026, at different times of day

    /// <summary>What the engines said: the categories given, for Engine0 on, then 40 more that found nothing.</summary>
    private static Dictionary<string, Dictionary<string, string?>> Results(params string[] categories) => Few([.. categories, .. Enumerable.Repeat("undetected", 40)]);

    /// <summary>The same with no others.</summary>
    private static Dictionary<string, Dictionary<string, string?>> Few(params string[] categories) =>
        categories.Select((c, i) => (c, i)).ToDictionary(e => "Engine" + e.i, e => new Dictionary<string, string?> { ["category"] = e.c, ["result"] = e.c == "malicious" ? "Bad.Thing" : null });

    /// <summary>A file's own page, or null for a file VirusTotal does not have. Answers to one call are given in order, the last again and again.</summary>
    private static (string, object?) Page(long? date, object? results, string file = First) =>
        ($"^GET .*/files/{Sha(file)}$", results is null ? null : new { data = new { attributes = new { last_analysis_date = date, last_analysis_results = results } } });

    private static (string, object?) Unknown(string file = First) => Page(null, null, file);

    /// <summary>VirusTotal takes the file for a new scan.</summary>
    private static (string, object?) Asked(string file = First) => ($"^POST .*/files/{Sha(file)}/analyse$", new { data = new { id = "new-" + file } });

    private static (string, object?) Scan(string status, long? date, object results, string file = First) =>
        ($"^GET .*/analyses/new-{file}$", new { data = new { attributes = new { status, date, results } } });

    private (int Code, string Out, string[] Calls) Run(IEnumerable<(string Call, object? Body)> answers, params string[] arguments) => RunOn([First], answers, arguments);

    private (int Code, string Out, string[] Calls) RunOn(string[] files, IEnumerable<(string Call, object? Body)> answers, params string[] arguments)
    {
        foreach (string file in files) { File.WriteAllText(Path.Join(_temp, file), file); }
        return RunPaths([.. files.Select(f => Path.Join(_temp, f))], answers, arguments);
    }

    private (int Code, string Out, string[] Calls) RunPaths(string[] paths, IEnumerable<(string Call, object? Body)> answers, params string[] arguments) => RunWith(Key, paths, answers, arguments);

    private (int Code, string Out, string[] Calls) RunWith(string key, string[] paths, IEnumerable<(string Call, object? Body)> answers, params string[] arguments)
    {
        string script = File.ReadAllText(Repo.File("tools/Invoke-VirusTotal.ps1"));
        Assert.Single(Regex.Matches(script, Regex.Escape(KeyLine)));
        File.WriteAllText(Path.Join(_temp, "script.ps1"), script.Replace(KeyLine, $"$key = '{key}'", StringComparison.Ordinal));
        File.WriteAllText(Path.Join(_temp, "run.ps1"), StandIns);
        File.WriteAllLines(Path.Join(_temp, "paths.txt"), paths);
        File.WriteAllText(Path.Join(_temp, "answers.json"), JsonSerializer.Serialize(answers.Select(a => new { a.Call, a.Body })));
        string calls = Path.Join(_temp, "calls.txt");
        File.Delete(calls);
        ProcessStartInfo start = new(Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
        foreach (string a in (string[])["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Join(_temp, "run.ps1"), .. arguments]) { start.ArgumentList.Add(a); }
        _ = start.Environment.Remove("PSModulePath");   // one inherited from PowerShell 7 hides Get-FileHash from Windows PowerShell
        using Process process = Process.Start(start)!;
        StringBuilder said = new();
        process.OutputDataReceived += (_, e) => { lock (said) { _ = said.Append(e.Data).Append('\n'); } };
        process.ErrorDataReceived += (_, e) => { lock (said) { _ = said.Append(e.Data).Append('\n'); } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)), "the script did not finish");
        process.WaitForExit();
        string text;
        lock (said) { text = said.ToString(); }
        Assert.DoesNotContain(Key, text, StringComparison.Ordinal);
        return (process.ExitCode, text, File.Exists(calls) ? File.ReadAllLines(calls) : []);
    }

    /// <summary>The table's line for a file, up to when it was scanned.</summary>
    private static string Row(string said, string file = First) => Assert.Single(said.Split('\n'), l => l.StartsWith($"| `{file}` |", StringComparison.Ordinal));

    private static string At(long date) => DateTimeOffset.FromUnixTimeSeconds(date).UtcDateTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC";

    [Fact]
    public void AFinishedScanIsReportedByTheEnginesThatFinished()
    {
        (int code, string said, string[] calls) = Run([Page(Earlier, Results("undetected", "harmless", "timeout", "confirmed-timeout", "failure", "type-unsupported"))]);
        Assert.True(code == 0, said);
        Assert.Contains("| 0 of 42 |", Row(said), StringComparison.Ordinal);
        Assert.Equal(2, calls.Length);   // its page, at the start and again at the end

        (code, said, _) = Run([Page(Earlier, Results("undetected", "malicious", "failure"))]);
        Assert.True(code == 2, said);
        Assert.Contains("| 1 of 42 | Engine1: Bad.Thing |", Row(said), StringComparison.Ordinal);
    }

    /// <summary>PowerShell hands back an answer with an empty name as text. It counts all the same; one that is no answer stops the run.</summary>
    [Fact]
    public void AnAnswerWithAnEmptyNameIsRead()
    {
        (string call, object? body) = Page(Earlier, Results("undetected", "malicious"));
        string text = JsonSerializer.Serialize(body);
        string page = text[..^1] + """, "" : {"":1, "says":"{\"\":2,\"\":3}"}}""";

        (int code, string said, _) = Run([(call, page)]);
        Assert.True(code == 2, said);
        Assert.Contains("| 1 of 42 | Engine1: Bad.Thing |", Row(said), StringComparison.Ordinal);

        foreach (string unreadable in (string[])["<html>busy</html>", text[..^1], "[]", "7"])
        {
            (code, said, string[] calls) = Run([(call, unreadable)]);
            Assert.True(code == 1, said);
            Assert.Contains("could not be read", said, StringComparison.Ordinal);
            Assert.Single(calls);   // and nothing is uploaded
        }
    }

    /// <summary>VirusTotal can know of a file and hold no finished scan of it. It is uploaded, and nothing is reported until a scan of it has ended.</summary>
    [Theory]
    [InlineData("nothing")]
    [InlineData("no date")]
    [InlineData("no answers")]
    [InlineData("part of a scan")]
    [InlineData("not known")]
    public void AFileWithNoFinishedScanIsNeverCalledClean(string page)
    {
        (string, object?) known = page switch
        {
            "nothing" => Page(null, Few()),
            "no date" => Page(null, Results()),
            "no answers" => Page(Earlier, Few("timeout", "failure", "type-unsupported")),
            "part of a scan" => Page(Earlier, Few([.. Enumerable.Repeat("undetected", 39)])),
            _ => Unknown(),
        };
        foreach (string status in new[] { "queued", "in-progress" })
        {
            (int code, string said, string[] calls) = Run([known, Scan(status, Now, status == "queued" ? Few() : Results())], "-Comment", "-WaitMinutes", "0");
            Assert.True(code == 1, said);
            Assert.Contains("Not finished", said, StringComparison.Ordinal);
            Assert.Contains("| not finished |", Row(said), StringComparison.Ordinal);
            Assert.Contains("UPLOAD " + First, calls);
            Assert.DoesNotContain(calls, c => c.Contains("/comments", StringComparison.Ordinal));
        }
        (int done, string answer, _) = Run([known, Scan("queued", null, Few()), Scan("completed", Now, Results())]);
        Assert.True(done == 0, answer);
        Assert.Contains("| 0 of 40 |", Row(answer), StringComparison.Ordinal);
    }

    /// <summary>A file's page does not say whether the scan on it has ended, so one from the last two days may be a part (the PC's clock can be hours out): the file is scanned again, and only that scan's end counts.</summary>
    [Theory]
    [InlineData(false, -50)]
    [InlineData(true, -50)]
    [InlineData(false, -47 * 60)]
    [InlineData(false, 9 * 60)]
    public void AScanFromTheLastTwoDaysIsNotTakenAsFinished(bool rescan, int minutes)
    {
        long justNow = DateTimeOffset.UtcNow.AddMinutes(minutes).ToUnixTimeSeconds();
        string[] more = rescan ? ["-Rescan"] : [];
        (int code, string said, string[] calls) = Run([Page(justNow, Results()), Asked(), Scan("in-progress", justNow, Results())], ["-Comment", "-WaitMinutes", "0", .. more]);
        Assert.True(code == 1, said);
        Assert.Contains("| not finished |", Row(said), StringComparison.Ordinal);
        Assert.DoesNotContain(calls, c => c.Contains("/comments", StringComparison.Ordinal));
        (code, said, _) = Run([Page(justNow, Results("malicious")), Page(Now, Results()), Asked(), Scan("completed", Now, Results("timeout"))], more);
        Assert.True(code == 2, said);   // what the part flagged still counts
        (code, said, calls) = Run([Page(justNow, Results()), Asked(), Scan("completed", Now, Results())], more);
        Assert.True(code == 0, said);
        Assert.Contains(At(Now), Row(said), StringComparison.Ordinal);
        Assert.DoesNotContain("UPLOAD " + First, calls);
        // an older one is the file's last scan
        (code, said, calls) = Run([Page(DateTimeOffset.UtcNow.AddHours(-49).ToUnixTimeSeconds(), Results())]);
        Assert.True(code == 0, said);
        Assert.Equal(2, calls.Length);
    }

    /// <summary>A scan that ended with too few answers is not a scan, even beside an earlier one that found nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScanThatEndedWithTooFewAnswersIsNotFinished(bool rescan)
    {
        (string, object?) page = rescan ? Page(Earlier, Results()) : Unknown();
        foreach ((string, object?) ended in new[] { Scan("completed", Now, Few()), Scan("completed", Now, Few([.. Enumerable.Repeat("undetected", 39), "failure", "timeout"])), Scan("completed", null, Results()) })
        {
            (int code, string said, _) = Run([page, Asked(), ended], rescan ? ["-Rescan"] : []);
            Assert.True(code == 1, said);
            Assert.Contains("fewer than 40 engines", said, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ARescanIsReportedByItsOwnAnswers()
    {
        (int code, string said, _) = Run([Page(Earlier, Results()), Asked(), Scan("completed", Now, Results("suspicious"))], "-Rescan");
        Assert.True(code == 2, said);
        Assert.Contains("| 1 of 41 |", Row(said), StringComparison.Ordinal);
        Assert.Contains(At(Now), Row(said), StringComparison.Ordinal);
        (code, said, _) = Run([Page(Earlier, Results()), Asked(), Scan("completed", Now, Results())], "-Rescan");
        Assert.True(code == 0, said);
        Assert.Contains(At(Now), Row(said), StringComparison.Ordinal);
    }

    /// <summary>A rescan still waiting leaves the last finished scan on show, with its own date.</summary>
    [Fact]
    public void ARescanThatWaitsShowsTheLastFinishedScan()
    {
        (int code, string said, _) = Run([Page(Earlier, Results()), Page(Now, Few("undetected")), Asked(), Scan("in-progress", Now, Few("undetected"))], "-Rescan", "-WaitMinutes", "0");
        Assert.True(code == 0, said);
        Assert.Contains("its last scan is shown", said, StringComparison.Ordinal);
        Assert.Contains("| 0 of 40 |", Row(said), StringComparison.Ordinal);
        Assert.Contains(At(Earlier), Row(said), StringComparison.Ordinal);
    }

    /// <summary>A detection counts wherever it is seen, so no scan that is late, partial or missing an engine's answer hides one.</summary>
    [Fact]
    public void ADetectionSeenAnywhereCounts()
    {
        (string, object?) clean = Page(Earlier, Results()), waiting = Scan("in-progress", Now, Few("undetected"));
        foreach (((string, object?)[] answers, string noted) in new ((string, object?)[], string)[]
        {
            ([clean, Asked(), Scan("in-progress", Now, Few("malicious"))], "(new scan, not finished)"),
            ([clean, Page(Now, Results("malicious")), Asked(), waiting], "(on its page)"),
            ([clean, Page(Now, Results("malicious")), Asked(), Scan("completed", Now, Results())], "(on its page)"),
            ([Page(Earlier, Results("malicious")), clean, Asked(), waiting], "Bad.Thing |"),
            ([Page(Earlier, Results("malicious")), clean, Asked(), Scan("completed", Now, Results("timeout"))], "(its last scan, no answer in this one)"),
        })
        {
            (int code, string said, _) = Run(answers, "-Rescan", "-WaitMinutes", "0");
            Assert.True(code == 2, noted + ": " + said);
            Assert.Contains("| Engine0: Bad.Thing", Row(said), StringComparison.Ordinal);
            Assert.Contains(noted, Row(said), StringComparison.Ordinal);
        }
        // also with no rescan asked for: the page is read again once every file has been waited for
        (int late, string last, _) = Run([clean, Page(Now, Results("malicious"))]);
        Assert.True(late == 2, last);
        // and in the table when the new scan came to nothing
        (int failed, string table, _) = Run([Page(Earlier, Results("malicious")), clean, Asked(), Scan("completed", Now, Few())], "-Rescan");
        Assert.True(failed == 1, table);
        Assert.Contains("| not finished | Engine0: Bad.Thing (its last scan", Row(table), StringComparison.Ordinal);
        // the engine looked again and no longer flags it: its new answer stands
        (int now, string answer, _) = Run([Page(Earlier, Results("malicious")), clean, Asked(), Scan("completed", Now, Results("undetected"))], "-Rescan");
        Assert.True(now == 0, answer);
    }

    /// <summary>Each file is judged by its own scan. One that ends while another is waited for is asked about again, and a detection is in the table also when another file is not finished.</summary>
    [Fact]
    public void EachFileIsJudgedByItsOwnScan()
    {
        string[] both = [First, Second];
        (string, object?)[] pages = [Page(Earlier, Results()), Page(Earlier, Results(), Second), Asked(), Asked(Second)];
        (int code, string said, _) = RunOn(both, [.. pages, Scan("queued", null, Few()), Scan("completed", Now, Results("malicious")), Scan("completed", Now, Results(), Second)], "-Rescan", "-WaitMinutes", "0");
        Assert.True(code == 2, said);
        Assert.Contains("| 1 of 41 |", Row(said), StringComparison.Ordinal);
        Assert.Contains("| 0 of 40 |", Row(said, Second), StringComparison.Ordinal);

        (code, said, string[] calls) = RunOn(both, [Page(Earlier, Results("malicious")), Unknown(Second), Scan("queued", null, Few(), Second)], "-Comment", "-WaitMinutes", "0");
        Assert.True(code == 1, said);
        Assert.Contains("| 1 of 41 | Engine0: Bad.Thing |", Row(said), StringComparison.Ordinal);
        Assert.Contains("| not finished |", Row(said, Second), StringComparison.Ordinal);
        Assert.Contains("UPLOAD " + Second, calls);
        Assert.DoesNotContain("UPLOAD " + First, calls);
        Assert.DoesNotContain(calls, c => c.Contains("/comments", StringComparison.Ordinal));
    }

    /// <summary>The report is of this run or not there: a run that does not finish leaves none from before.</summary>
    [Fact]
    public void AnUnfinishedRunLeavesNoEarlierReport()
    {
        const string Before = "VirusTotal, 1 Dec 2026\n\nfrom an earlier run";
        string report = Path.Join(_temp, "vt.md");
        File.WriteAllText(report, Before);
        File.SetAttributes(report, FileAttributes.ReadOnly);
        Assert.Equal(1, Run([Unknown(), Scan("queued", null, Few())], "-Out", report, "-WaitMinutes", "0").Code);
        Assert.False(File.Exists(report));
        Assert.Equal(0, Run([Page(Earlier, Results())], "-Out", report).Code);
        Assert.Contains("| 0 of 40 |", File.ReadAllText(report), StringComparison.Ordinal);
        Assert.Equal(1, Run([Page(Earlier, Results())], "-Out", Path.Join(_temp, First)).Code);
        Assert.Equal(First, File.ReadAllText(Path.Join(_temp, First)));
        // a folder is not a file to write, and a report among the files to check would be sent off with them
        string folder = Directory.CreateDirectory(Path.Join(_temp, "a folder")).FullName;
        Assert.Equal(1, Run([Page(Earlier, Results())], "-Out", folder).Code);
        Assert.True(Directory.Exists(folder));
        File.WriteAllText(Path.Join(folder, Second), Second);
        (int code, _, string[] calls) = RunPaths([folder], [Page(Earlier, Results(), Second)], "-Out", Path.Join(folder, "vt.md"));
        Assert.Equal((1, 0), (code, calls.Length));
        File.WriteAllText(Path.Join(folder, "vt.md"), Before);   // a file the person gave is theirs, an earlier report too
        Assert.Equal(1, RunPaths([folder], [], "-Out", Path.Join(folder, "vt.md")).Code);
        Assert.Equal(Before, File.ReadAllText(Path.Join(folder, "vt.md")));
        // and none is left by a run refused at the start
        Assert.Equal(1, RunPaths([_temp], [], "-Out", Path.Combine(Path.GetDirectoryName(_temp)!, "not-written.md")).Code);
        foreach ((string path, string[] more) in new (string, string[])[]
        {
            (Directory.CreateDirectory(Path.Join(_temp, "empty")).FullName, []), (Path.Join(_temp, "mistyped.exe"), []), (Path.Join(_temp, First), ["-Comment"]),
        })
        {
            File.WriteAllText(report, Before);
            Assert.Equal(1, RunPaths([path], [], ["-Out", report, .. more]).Code);
            Assert.False(File.Exists(report));
        }
        File.WriteAllText(report, Before);
        (code, string said, _) = RunWith(string.Empty, [Path.Join(_temp, First)], [], "-Out", report);
        Assert.Equal(1, code);
        Assert.Contains("VT_API_KEY", said, StringComparison.Ordinal);
        Assert.False(File.Exists(report));
    }

    /// <summary>The place to write is emptied first, so nothing there but this script's own report may go, whatever name it is given by.</summary>
    [Fact]
    public void OnlyAnEarlierReportIsEverDeleted()
    {
        string folder = Directory.CreateDirectory(Path.Join(_temp, "release")).FullName, link = Path.Join(_temp, "link");
        string program = Path.Join(folder, First), page = Path.Join(_temp, "README.md");
        File.WriteAllText(program, First);
        File.WriteAllText(page, "# VirusTotal, 1 Dec 2026");
        using (Process mk = Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "/c", "mklink", "/J", link, folder }, RedirectStandardOutput = true })!)
        {
            mk.WaitForExit();
            Assert.Equal(0, mk.ExitCode);
        }
        try
        {
            foreach ((string path, string place) in new[] { (program, Path.Join(link, First)), (link, program), (folder, Path.Join(link, First)), (program, page) })
            {
                (int code, _, string[] calls) = RunPaths([path], [Page(Earlier, Results())], "-Out", place);
                Assert.Equal((1, 0), (code, calls.Length));
            }
            Assert.Equal((First, "# VirusTotal, 1 Dec 2026"), (File.ReadAllText(program), File.ReadAllText(page)));
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void ARescanVirusTotalDidNotTakeIsNotFinished()
    {
        foreach (object? answer in new object?[] { null, new { data = new { } } })
        {
            (int code, string said, _) = Run([Page(Earlier, Results()), (Asked().Item1, answer)], "-Rescan");
            Assert.True(code == 1, said);
            Assert.Contains("did not take", said, StringComparison.Ordinal);
        }
    }

    /// <summary>Only a file that is new to VirusTotal may be missing there. The same answer about one it has stops the run, and no comment is said to be posted.</summary>
    [Theory]
    [InlineData("page")]
    [InlineData("comments")]
    [InlineData("comment")]
    public void AnAnswerThatIsMissingLaterStopsTheRun(string missing)
    {
        string comments = $"/files/{Sha(First)}/comments";
        (string, object?)[] pages = missing == "page" ? [Page(Earlier, Results()), Page(null, null)] : [Page(Earlier, Results())];
        (string, object?) list = ("^GET .*" + comments, missing == "comments" ? null : new { data = Array.Empty<object>() });
        (int code, string said, _) = Run([.. pages, list, ("^POST .*" + comments, missing == "comment" ? null : new { })], "-Comment");
        Assert.True(code == 1, said);
        Assert.Contains("Not finished: VirusTotal answered 404", said, StringComparison.Ordinal);
        Assert.DoesNotContain("comment posted", said, StringComparison.Ordinal);
    }

    /// <summary>Every file of a folder is checked, a hidden one too, or none is.</summary>
    [Fact]
    public void AFolderIsCheckedWholeOrRefused()
    {
        string folder = Path.Join(_temp, "release"), hidden = Path.Join(folder, Second);
        Directory.CreateDirectory(folder);
        Assert.Equal(1, RunPaths([folder], []).Code);
        File.WriteAllText(hidden, Second);
        File.SetAttributes(hidden, FileAttributes.Hidden);
        (int code, string said, _) = RunPaths([folder], [Page(Earlier, Results("malicious"), Second)]);
        Assert.True(code == 2, said);
        Directory.CreateDirectory(Path.Join(folder, "more"));
        (code, said, string[] calls) = RunPaths([folder], [Page(Earlier, Results(), Second)]);
        Assert.True(code == 1, said);
        Assert.Empty(calls);
        File.SetAttributes(hidden, FileAttributes.Normal);
    }

    [Fact]
    public void AnUploadFromAUtf8ConsoleGivesTheKeyWithoutAMark()
    {
        (int code, string said, string[] calls) = Run([Unknown(), Page(Now, Results()), Scan("completed", Now, Results())]);
        Assert.True(code == 0, said);
        Assert.Contains("UPLOAD " + First, calls);
        Assert.DoesNotContain(calls, c => c.StartsWith("THE ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 1)]
    public void AnAnalysisThatIsNotThereYetIsAskedForAgain(int missing, int expected)
    {
        (string call, object? done) = Scan("completed", Now, Results());
        (int code, string said, _) = Run([Unknown(), Page(Now, Results()), .. Enumerable.Repeat((call, (object?)null), missing), (call, done)]);
        Assert.True(code == expected, said);
        Assert.Equal(expected == 1, said.Contains("Not finished: VirusTotal answered 404, five times", StringComparison.Ordinal));
    }

    [Fact]
    public void TheKeyReachesCurlOnlyThroughItsStandardInput()
    {
        string[] lines = File.ReadAllText(Repo.File("tools/Invoke-VirusTotal.ps1")).Split('\n');
        string[] curlLines = [.. lines.Where(l => l.Contains("& curl.exe", StringComparison.Ordinal))];
        Assert.NotEmpty(curlLines);
        foreach (string line in curlLines)
        {
            int call = line.IndexOf("& curl.exe", StringComparison.Ordinal);
            string command = line[call..];
            Assert.DoesNotContain("$key", command, StringComparison.Ordinal);
            Assert.DoesNotContain("x-apikey", command, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("-H '@-'", command, StringComparison.Ordinal);
            Assert.Contains("\"x-apikey: $key\" |", line[..call], StringComparison.Ordinal);
        }
    }
}
