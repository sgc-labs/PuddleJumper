// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>How a Snowflake proxy is laid out, and how Chappa'ai recognises its own and the one exe it will install (issue #38).</summary>
public sealed class SnowflakeLayoutTests
{
    private const string Sha = "7c491aaa82aa19a15074ea84f3450413e0eb511079e28cbc17b8463080e57883";

    [Fact]
    public void TheImagePathIsTheExeAndTheConfBothInTheFolderBothQuoted()
    {
        Assert.Equal("\"C:\\ProgramData\\SGC Labs\\Snowflake\\sgc-snowflake.exe\" -config \"C:\\ProgramData\\SGC Labs\\Snowflake\\snowflake.conf\"", SnowflakeLayout.ImagePath(@"C:\ProgramData\SGC Labs\Snowflake"));
    }

    [Fact]
    public void TheSpaceInTheFoldersNameStaysInsideTheQuotesSoTheProgramIsFoundAgain()
    {
        Assert.Contains(" ", SnowflakeProxy.RootPath, StringComparison.Ordinal);   // ProgramData\SGC Labs\Snowflake (sgc-labs/Chappaai#318): every path to it must be quoted
        foreach (string root in new[] { @"C:\ProgramData\SGC Labs\Snowflake", SnowflakeProxy.RootPath })
        {
            // the PC's list of proxies reads a service's command line this way (SnowflakeWindows): the whole path, not the part before the space
            Assert.Equal(Path.Combine(root, SnowflakeLayout.ExeName), TorOnPc.SplitImagePath(SnowflakeLayout.ImagePath(root)).Exe);
        }
    }

    [Fact]
    public void TheMarkerNamesTheServiceTheKindTheAppTheTimeAndTheHash()
    {
        string m = SnowflakeLayout.Marker("SgcSnowflake", new DateTime(2026, 12, 3, 9, 5, 0, DateTimeKind.Utc), Sha);
        Assert.Equal($"service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\nset up=2026-12-03 09:05 UTC by Puddle Jumper\r\nhost-sha256-at-setup={Sha}\r\n", m);
        Assert.True(SnowflakeLayout.MarkerIsFor(m, "SgcSnowflake"));
        Assert.True(SnowflakeLayout.MarkerProvesPuddleJumper(m, "SgcSnowflake"));
        Assert.False(SnowflakeLayout.MarkerProvesPuddleJumper(m, "SgcSnowflakeTest"));   // another service's marker proves nothing about this one
    }

    [Theory]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\nset up=2026-12-03 09:05 UTC by Midway\r\nhost-sha256-at-setup=" + Sha + "\r\n")]   // what both apps wrote before the line was: whose it is cannot be told (sgc-labs/Chappaai#229)
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=Midway\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\nset up=2026-12-04 09:05 UTC by Chappa'ai\r\n")]   // sgc-labs/Chappaai#318: the same app under its new name
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=Chappaai\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=Midway\r\n")]   // two names prove nothing, in either order and in any case
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\nAPP=Midway\r\napp=PuddleJumper\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=puddlejumper\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper2\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\nxapp=PuddleJumper\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper \r\n")]
    public void AMarkerThatDoesNotNamePuddleJumperAndNobodyElseIsThisServicesButProvesNothingAboutWhoSetItUp(string text)
    {
        Assert.True(SnowflakeLayout.MarkerIsFor(text, "SgcSnowflake"));   // the button, which asks, still knows it
        Assert.False(SnowflakeLayout.MarkerProvesPuddleJumper(text, "SgcSnowflake"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("app=PuddleJumper\r\n")]
    [InlineData("service=Other\r\nkind=snowflake\r\napp=PuddleJumper\r\n")]
    [InlineData("service=SgcSnowflake\r\nkind=tor\r\napp=PuddleJumper\r\n")]
    public void ALineNamingPuddleJumperInAMarkerThatIsNotThisServicesProvesNothing(string? text) =>
        Assert.False(SnowflakeLayout.MarkerProvesPuddleJumper(text, "SgcSnowflake"));

    [WithChappaaiScriptFact]
    public void TheMarkerChappaaiScriptWritesIsThisServicesButNeverProvesPuddleJumper()
    {
        string script = Path.Combine(RepoRoot.Path, "tools", "Snowflake-Setup.ps1");
        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(script), "'sgc-setup\\.txt'\\) \\(\\[Text\\.Encoding\\]::ASCII\\.GetBytes\\(\"(service=\\$Service.*)\"\\)\\)");
        Assert.True(m.Success);
        string written = m.Groups[1].Value.Replace("$Service", "SgcSnowflake", StringComparison.Ordinal).Replace("`r`n", "\r\n", StringComparison.Ordinal);
        Assert.True(SnowflakeLayout.MarkerIsFor(written, "SgcSnowflake"));
        Assert.Contains("\r\napp=Chappaai\r\n", written, StringComparison.Ordinal);   // sgc-labs/Chappaai#318: the name it writes now
        Assert.False(SnowflakeLayout.MarkerProvesPuddleJumper(written, "SgcSnowflake"));
    }

    [Theory]
    [InlineData("service=Other\r\nkind=snowflake\r\n")]                  // another service's folder
    [InlineData("service=SgcSnowflake\r\nkind=relay\r\n")]            // not a Snowflake proxy
    [InlineData("service=SgcSnowflake\r\n")]
    [InlineData("kind=snowflake\r\n")]
    [InlineData("service=SgcSnowflake2\r\nkind=snowflake\r\n")]       // a service with the same start
    [InlineData("xservice=SgcSnowflake\r\nkind=snowflake\r\n")]
    [InlineData("")]
    [InlineData(null)]
    public void AMarkerThatIsNotExactlyThisServicesIsNotAccepted(string? text)
    {
        Assert.False(SnowflakeLayout.MarkerIsFor(text, "SgcSnowflake"));
    }

    [Fact]
    public void AMarkerOverFourKilobytesIsNotAccepted()
    {
        Assert.False(SnowflakeLayout.MarkerIsFor("service=SgcSnowflake\nkind=snowflake\n" + new string('x', SnowflakeLayout.MostMarkerBytes), "SgcSnowflake"));
    }

    [Fact]
    public void OnlyBytesThatHashToThePinnedValueAreThePinnedExe()
    {
        byte[] exe = Encoding.ASCII.GetBytes("not really an exe");
        string sha = SnowflakeLayout.Sha256(exe);
        Assert.Equal(64, sha.Length);
        Assert.Equal(sha, sha.ToLowerInvariant());
        Assert.True(SnowflakeLayout.IsPinned(exe, sha));
        Assert.False(SnowflakeLayout.IsPinned([.. exe, 0], sha));          // one byte more
        Assert.False(SnowflakeLayout.IsPinned(exe, Sha));
        Assert.Throws<ArgumentException>(() => SnowflakeLayout.IsPinned(exe, sha.ToUpperInvariant()));   // the pin is written one way only
        Assert.Throws<ArgumentException>(() => SnowflakeLayout.IsPinned(exe, "abc"));
    }

    [Fact]
    public void TheEmptyFileHasTheKnownSha()
    {
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", SnowflakeLayout.Sha256([]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1x")]
    [InlineData("a b")]
    [InlineData("SgcSnowflake\n")]
    public void ANameThatIsNotAServiceNameIsRefused(string service)
    {
        Assert.Throws<ArgumentException>(() => SnowflakeLayout.Marker(service, DateTime.UtcNow, Sha));
        Assert.Throws<ArgumentException>(() => SnowflakeLayout.MarkerIsFor("x", service));
    }

    // Chappa'ai's script is not in the checkout once the apps are split: the test then shows as skipped, never as a pass that checked nothing.
    private sealed class WithChappaaiScriptFactAttribute : FactAttribute
    {
        public WithChappaaiScriptFactAttribute()
        {
            if (!File.Exists(Path.Combine(RepoRoot.Path, "tools", "Snowflake-Setup.ps1"))) { Skip = @"Chappa'ai's tools\Snowflake-Setup.ps1 is not in this checkout (the apps are split)"; }
        }
    }
}
