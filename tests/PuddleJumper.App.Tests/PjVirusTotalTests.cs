// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The VirusTotal script hands its API key to curl.exe through curl's standard input, never on curl's command line, which any program on the PC can read (#227).
/// The script talks to VirusTotal itself, so it is run by hand at a release; this test keeps the key off every curl.exe command line in it.
/// </summary>
public sealed class PjVirusTotalTests
{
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
