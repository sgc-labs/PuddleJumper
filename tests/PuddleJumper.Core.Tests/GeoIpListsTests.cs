// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>What a country list must look like for the proxy to read it, and what is read from its header.</summary>
public sealed class GeoIpListsTests
{
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);

    private static int First => GeoIpTestLists.FirstRangeLine(Made);

    [Theory]
    [InlineData(false, "\n")]
    [InlineData(true, "\n")]
    [InlineData(false, "\r\n")]
    [InlineData(true, "\r\n")]
    public void AListInTheFormTorsListsHaveIsFine(bool v6, string eol)
    {
        Assert.Null(GeoIpLists.Problem(GeoIpTestLists.Make(v6, Made, eol: eol), v6));
    }

    [Fact]
    public void AListWithNoClosingNewlineAndWithNoHeaderIsFine()
    {
        byte[] v4 = GeoIpTestLists.Make(false);
        byte[] noHeader = Encoding.ASCII.GetBytes(string.Join('\n', Encoding.ASCII.GetString(v4).Split('\n').Skip(4)).TrimEnd('\n'));
        Assert.Null(GeoIpLists.Problem(noHeader, v6: false));
    }

    [Fact]
    public void ABlankLineIsRefused()
    {
        // the library indexes the first character of every line, so a blank line is not "skipped" as its own comment says
        byte[] v4 = GeoIpTestLists.WithLine(GeoIpTestLists.Make(false, Made), First + 10, string.Empty);
        Assert.Contains("blank line", GeoIpLists.Problem(v4, v6: false), StringComparison.Ordinal);
        byte[] endsTwice = [.. GeoIpTestLists.Make(false, Made), (byte)'\n'];
        Assert.Contains("blank line", GeoIpLists.Problem(endsTwice, v6: false), StringComparison.Ordinal);
    }

    [Fact]
    public void AListThatIsTooSmallOrTooBigIsRefused()
    {
        Assert.Contains("too small", GeoIpLists.Problem(GeoIpTestLists.Make(false, Made, ranges: 1000).AsSpan(0, 20_000), v6: false), StringComparison.Ordinal);
        Assert.Contains("too small", GeoIpLists.Problem([], v6: false), StringComparison.Ordinal);
        Assert.Contains("too big", GeoIpLists.Problem(new byte[GeoIpLists.MaxBytes + 1], v6: false), StringComparison.Ordinal);
    }

    [Fact]
    public void TooFewRangesAreRefusedInABigList()
    {
        byte[] padded = Encoding.ASCII.GetBytes("# " + new string('x', 900) + "\n");
        byte[] comments = [.. Enumerable.Range(0, 120).SelectMany(_ => padded)];
        byte[] few = [.. comments, .. Encoding.ASCII.GetBytes("16777216,16777471,AU\n")];
        Assert.True(few.Length > GeoIpLists.MinBytes);
        Assert.Contains("too few ranges", GeoIpLists.Problem(few, v6: false), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("16777216,16777471")]                   // no country
    [InlineData("16777216,16777471,AU,x")]              // a fourth field
    [InlineData("16777216;16777471;AU")]
    [InlineData("16777216,16777471,au")]                // lower case
    [InlineData("16777216,16777471,A")]
    [InlineData("16777216,16777471,AUS")]
    [InlineData("16777216,16777471,A1")]
    [InlineData("0x1000000,16777471,AU")]
    [InlineData("-5,16777471,AU")]
    [InlineData("+5,16777471,AU")]
    [InlineData("016777216,16777471,AU")]               // a leading zero
    [InlineData("16777216 ,16777471,AU")]               // a space
    [InlineData("4294967296,4294967297,AU")]            // past 32 bits
    [InlineData("99999999999,99999999999,AU")]
    [InlineData("192.0.2.0,192.0.2.255,AU")]               // dotted: the proxy reads whole numbers only
    [InlineData(",16777471,AU")]
    [InlineData("16777216,,AU")]
    public void ALineThatIsNotTwoWholeNumbersAndACountryIsRefused(string line)
    {
        byte[] v4 = GeoIpTestLists.WithLine(GeoIpTestLists.Make(false, Made), First + 7, line);
        Assert.Contains("not a range and a country", GeoIpLists.Problem(v4, v6: false), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2001:db8::,2001:db8::ffff")]                       // no country
    [InlineData("2001:db8::,2001:db8::ffff,AU,x")]
    [InlineData("zzzz::,2001:db8::ffff,AU")]
    [InlineData("2001:db8::1%eth0,2001:db8::ffff,AU")]             // a zone
    [InlineData("::ffff:192.0.2.4,::ffff:192.0.2.5,AU")]               // an IPv4 ending
    [InlineData("[2001:db8::],[2001:db8::ffff],AU")]
    [InlineData("2001:db8:0:0:0:0:0:0:0,2001:db8::ffff,AU")]        // too many groups
    [InlineData("12345::,12345::1,AU")]
    [InlineData("192.0.2.4,192.0.2.5,AU")]
    [InlineData(",2001:db8::ffff,AU")]
    public void AMalformedIPv6LineIsRefused(string line)
    {
        byte[] v6 = GeoIpTestLists.WithLine(GeoIpTestLists.Make(true, Made), First + 7, line);
        Assert.Contains("not a range and a country", GeoIpLists.Problem(v6, v6: true), StringComparison.Ordinal);
    }

    [Fact]
    public void AnIPv6ListIsNotAnIPv4ListAndTheOtherWayRound()
    {
        Assert.NotNull(GeoIpLists.Problem(GeoIpTestLists.Make(true, Made), v6: false));
        Assert.NotNull(GeoIpLists.Problem(GeoIpTestLists.Make(false, Made), v6: true));
    }

    [Fact]
    public void AQuestionMarkCountryIsFine()
    {
        byte[] v4 = GeoIpTestLists.WithLine(GeoIpTestLists.Make(false, Made), First + 3, "16777984,16778239,??");
        Assert.Null(GeoIpLists.Problem(v4, v6: false));
    }

    [Fact]
    public void RangesOutOfOrderOverlappingOrBackwardsAreRefused()
    {
        // line First+1 is 16777472,16777727
        byte[] list = GeoIpTestLists.Make(false, Made);
        Assert.Contains("order", GeoIpLists.Problem(GeoIpTestLists.WithLine(list, First + 1, "16000000,16000255,AU"), v6: false), StringComparison.Ordinal);       // before the one above it
        Assert.Contains("order", GeoIpLists.Problem(GeoIpTestLists.WithLine(list, First + 1, "16777400,16777727,AU"), v6: false), StringComparison.Ordinal);       // starts inside the one above
        Assert.Contains("order", GeoIpLists.Problem(GeoIpTestLists.WithLine(list, First + 1, "16777216,16777727,AU"), v6: false), StringComparison.Ordinal);       // the same start
        Assert.Contains("ends before it starts", GeoIpLists.Problem(GeoIpTestLists.WithLine(list, First + 1, "16777727,16777472,AU"), v6: false), StringComparison.Ordinal);
        Assert.Null(GeoIpLists.Problem(GeoIpTestLists.WithLine(list, First + 1, "16777472,16777472,AU"), v6: false));   // a range of one address is fine
        byte[] six = GeoIpTestLists.Make(true, Made);
        Assert.Contains("order", GeoIpLists.Problem(GeoIpTestLists.WithLine(six, First + 1, "2001:db8:0::5,2001:db8:1:ffff:ffff:ffff:ffff:ffff,AU"), v6: true), StringComparison.Ordinal);
        Assert.Contains("ends before it starts", GeoIpLists.Problem(GeoIpTestLists.WithLine(six, First + 1, "2001:db8:1:ffff:ffff:ffff:ffff:ffff,2001:db8:1::,AU"), v6: true), StringComparison.Ordinal);
    }

    [Fact]
    public void IPv6AddressesAreComparedAsNumbers()
    {
        // the fifth range (line First+4) is 2001:db8:4:: and the sixth 2001:db8:5::
        byte[] six = GeoIpTestLists.Make(true, Made);
        byte[] spelledOut = GeoIpTestLists.WithLine(six, First + 4, "2001:0DB8:0004:0000:0000:0000:0000:0000,2001:0db8:4:ffff:ffff:FFFF:ffff:ffff,AU");
        Assert.Null(GeoIpLists.Problem(spelledOut, v6: true));   // the same numbers in other spellings
        // "2001:db8:10::" sorts before "2001:db8:5::" as text but is after it as a number, so it is out of order here
        byte[] byText = GeoIpTestLists.WithLine(six, First + 4, "2001:db8:10::,2001:db8:10:ffff:ffff:ffff:ffff:ffff,AU");
        Assert.Contains("order", GeoIpLists.Problem(byText, v6: true), StringComparison.Ordinal);
    }

    [Fact]
    public void ACharacterThatIsNotPlainTextIsRefused()
    {
        byte[] list = GeoIpTestLists.Make(false, Made);
        foreach (byte bad in new byte[] { 0x00, 0x09, 0x1B, 0x7F, 0xC3, 0xFF })
        {
            byte[] changed = (byte[])list.Clone();
            changed[200] = bad;   // inside a range line or the header
            Assert.Contains("plain text", GeoIpLists.Problem(changed, v6: false), StringComparison.Ordinal);
        }
        byte[] lone = GeoIpTestLists.WithLine(list, First + 2, "16777728,16777983,AU\r");   // a carriage return that is not part of a CRLF ending, followed by LF
        Assert.Null(GeoIpLists.Problem(lone, v6: false));   // it is a CRLF ending
        byte[] loneInside = GeoIpTestLists.WithLine(list, First + 2, "16777728,16777983\r,AU");
        Assert.Contains("carriage return", GeoIpLists.Problem(loneInside, v6: false), StringComparison.Ordinal);
    }

    [Fact]
    public void ALineThatIsTooLongIsRefused()
    {
        byte[] list = GeoIpTestLists.Make(false, Made);
        Assert.Contains("too long", GeoIpLists.Problem(GeoIpTestLists.WithLine(list, First + 1, "16777472,16777727,AU" + new string(' ', 200)), v6: false), StringComparison.Ordinal);
        Assert.Contains("comment that is too long", GeoIpLists.Problem(GeoIpTestLists.WithLine(list, 1, "# " + new string('x', 1100)), v6: false), StringComparison.Ordinal);
        Assert.Null(GeoIpLists.Problem(GeoIpTestLists.WithLine(list, 1, "# " + new string('x', 900)), v6: false));
    }

    [Fact]
    public void TheDateAListWasMadeIsReadFromItsHeader()
    {
        Assert.Equal(Made, GeoIpLists.GeneratedOn(GeoIpTestLists.Make(false, Made)));
        Assert.Equal(Made, GeoIpLists.GeneratedOn(GeoIpTestLists.Make(true, Made, eol: "\r\n")));
        Assert.Equal(DateTimeKind.Utc, GeoIpLists.GeneratedOn(GeoIpTestLists.Make(false, Made))!.Value.Kind);
    }

    [Theory]
    [InlineData("# Generated: Fri, 13 Nov 2026 04:47:08 UTC")]      // not GMT
    [InlineData("# Generated: 2026-11-13")]
    [InlineData("# Generated: Mon, 13 Nov 2026 04:47:08 GMT")]      // 13 Nov 2026 was a Friday
    [InlineData("# Generated: Fri, 31 Nov 2026 04:47:08 GMT")]      // no such day
    [InlineData("# generated: Fri, 13 Nov 2026 04:47:08 GMT")]      // case
    [InlineData("#Generated: Fri, 13 Nov 2026 04:47:08 GMT")]
    [InlineData("# Generated: ")]
    public void AHeaderThatDoesNotSayWhenInThatFormGivesNoDate(string line)
    {
        byte[] list = GeoIpTestLists.WithLine(GeoIpTestLists.Make(false, Made), 3, line);
        Assert.Null(GeoIpLists.GeneratedOn(list));
        Assert.Null(GeoIpLists.Problem(list, v6: false));   // an undated list is still a list
    }

    [Fact]
    public void NoHeaderAtTheTopMeansNoDate()
    {
        Assert.Null(GeoIpLists.GeneratedOn(GeoIpTestLists.Make(false)));
        Assert.Null(GeoIpLists.GeneratedOn([]));
        byte[] late = Encoding.ASCII.GetBytes("16777216,16777471,AU\n# Generated: Fri, 13 Nov 2026 04:47:08 GMT\n");
        Assert.Null(GeoIpLists.GeneratedOn(late));   // after the first range it is not a header
    }

    [Fact]
    public void APairIsDatedByItsOlderListOrUndatedIfEitherIs()
    {
        DateTime older = Made.AddDays(-10);
        GeoIpFiles files = new(GeoIpTestLists.Make(false, Made), GeoIpTestLists.Make(true, older));
        Assert.Equal(older, files.Generated);
        Assert.Null(new GeoIpFiles(GeoIpTestLists.Make(false, Made), GeoIpTestLists.Make(true)).Generated);
    }

    [Fact]
    public void ABadIPv4OrIPv6ListRefusesThePairAndIsNamed()
    {
        Assert.Null(GeoIpLists.Problem(GeoIpTestLists.Pair(Made)));
        GeoIpFiles badFour = new([1, 2, 3], GeoIpTestLists.Make(true, Made));
        GeoIpFiles badSix = new(GeoIpTestLists.Make(false, Made), [1, 2, 3]);
        Assert.StartsWith("the IPv4 list", GeoIpLists.Problem(badFour), StringComparison.Ordinal);
        Assert.StartsWith("the IPv6 list", GeoIpLists.Problem(badSix), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStartOfAListIsJudgedWithoutReadingAllOfIt()
    {
        byte[] list = GeoIpTestLists.Make(false, Made);
        Assert.Null(GeoIpLists.HeadProblem(list.AsSpan(0, 2000), v6: false));
        Assert.Null(GeoIpLists.HeadProblem(GeoIpTestLists.Make(true, Made).AsSpan(0, 2000), v6: true));
        Assert.NotNull(GeoIpLists.HeadProblem(GeoIpTestLists.Make(true, Made).AsSpan(0, 2000), v6: false));   // an IPv6 start is not an IPv4 one
        Assert.NotNull(GeoIpLists.HeadProblem(Encoding.ASCII.GetBytes("hello\nworld\n"), v6: false));
        Assert.NotNull(GeoIpLists.HeadProblem([], v6: false));
        Assert.NotNull(GeoIpLists.HeadProblem(Encoding.ASCII.GetBytes("# only comments\n# and more\n"), v6: false));
        Assert.NotNull(GeoIpLists.HeadProblem(Encoding.ASCII.GetBytes("# a\n\n16777216,16777471,AU\n"), v6: false));   // a blank line before the first range
        Assert.NotNull(GeoIpLists.HeadProblem(list.AsSpan(0, 160), v6: false));   // the head ends inside the header: no range to judge
    }

    /// <summary>The app asks once a minute, so it reads the start of each file and never a whole one.</summary>
    [Fact]
    public async Task ListsAreInUseOnlyWhenNamedThereAndReadable()
    {
        const string root = @"C:\ProgramData\SGC Labs\Snowflake";
        FakePc pc = new() { Offered = GeoIpTestLists.Pair(Made) };
        Assert.True((await Proxy.RunAsync(Proxy.SetUp(pc, geoIp: pc), Proxy.SetUpArgs())).Done);
        SnowflakeSettings named = pc.Settings();
        Assert.True(GeoIpLists.InUse(new HeadsOnly(pc), root, named));
        Assert.False(GeoIpLists.InUse(pc, root, null));   // a settings file that could not be read
        Assert.False(GeoIpLists.InUse(pc, root, named with { GeoIP = false }));   // the proxy needs both
        Assert.False(GeoIpLists.InUse(pc, root, named with { GeoIPv6 = false }));
        foreach (string list in new[] { GeoIpLists.V4Name, GeoIpLists.V6Name })
        {
            byte[] good = pc.Folder![list];
            pc.Folder[list] = Encoding.ASCII.GetBytes("<html>not a list</html>\n");
            Assert.False(GeoIpLists.InUse(pc, root, named));
            pc.Folder[list] = [];
            Assert.False(GeoIpLists.InUse(pc, root, named));
            pc.Folder.Remove(list);
            Assert.False(GeoIpLists.InUse(pc, root, named));
            pc.Folder[list] = good;
        }
    }

    private sealed class HeadsOnly(IProxyLists lists) : IProxyLists
    {
        public byte[]? Read(string root, string name) => throw new InvalidOperationException("only the start of a list is read");

        public byte[]? ReadHead(string root, string name, int count) => count == GeoIpLists.HeaderBytes ? lists.ReadHead(root, name, count) : throw new InvalidOperationException("more than the start");

        public void Write(string root, string name, byte[] bytes) => throw new InvalidOperationException("never written");

        public void Delete(string root, string name) => throw new InvalidOperationException("never deleted");
    }

    [Fact]
    public void APinMustBeTwoSha256sAndMatchesOnlyThatExactPair()
    {
        GeoIpFiles files = GeoIpTestLists.Pair(Made);
        GeoIpPin pin = new(SnowflakeLayout.Sha256(files.V4), SnowflakeLayout.Sha256(files.V6));
        Assert.True(pin.Matches(files));
        Assert.False(pin.Matches(files with { V4 = GeoIpTestLists.Make(false, Made, country: "NZ") }));
        Assert.False(pin.Matches(files with { V6 = GeoIpTestLists.Make(true, Made, country: "NZ") }));
        Assert.False(pin.Matches(new GeoIpFiles(files.V6, files.V4)));   // swapped
        foreach (string bad in new[] { "", "abc", new string('A', 64), new string('g', 64), new string('a', 63), new string('a', 65) })
        {
            _ = Assert.Throws<ArgumentException>(() => new GeoIpPin(bad, new string('a', 64)));
            _ = Assert.Throws<ArgumentException>(() => new GeoIpPin(new string('a', 64), bad));
        }
        _ = Assert.Throws<ArgumentException>(() => new GeoIpPin(null!, new string('a', 64)));
    }
}
