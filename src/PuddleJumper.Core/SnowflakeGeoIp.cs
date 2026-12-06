// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The two lists that tell a Snowflake proxy which country an address is in (tor's <c>geoip</c> and <c>geoip6</c>), as they are
/// installed in the proxy's folder. Without them the proxy works the same and counts every visitor's country as "??".
/// </summary>
/// <param name="V4">The IPv4 list: lines of <c>low,high,CC</c>, the addresses as whole numbers.</param>
/// <param name="V6">The IPv6 list: lines of <c>low,high,CC</c>, the addresses as IPv6 text.</param>
/// <param name="From">Where they came from, for the record only (<see cref="FromRelay"/>, <see cref="FromInstalled"/>): never shown to the person.</param>
public sealed record GeoIpFiles(byte[] V4, byte[] V6, string From)
{
    /// <summary>The lists of a tor relay on this PC.</summary>
    public const string FromRelay = "relay";

    /// <summary>The lists that came with the app, checked against the hashes this version pins.</summary>
    public const string FromInstalled = "installed";

    /// <summary>When the older of the two lists was made (from its header), or null when either header does not say.</summary>
    public DateTime? Generated
    {
        get
        {
            DateTime? a = GeoIpLists.GeneratedOn(V4), b = GeoIpLists.GeneratedOn(V6);
            return a is { } x && b is { } y ? (x < y ? x : y) : null;
        }
    }
}

/// <summary>
/// The only pair of lists a build may install from its own files: the SHA-256 of each, as 64 lowercase hex digits. A list that is not
/// exactly the pinned one is never used, whatever is in it (the same rule as the pinned program).
/// </summary>
public sealed partial class GeoIpPin
{
    /// <summary>Pins these two hashes.</summary>
    /// <exception cref="ArgumentException">Either is not 64 lowercase hex digits.</exception>
    public GeoIpPin(string v4Sha256, string v6Sha256)
    {
        if (!IsSha(v4Sha256) || !IsSha(v6Sha256)) { throw new ArgumentException("A SHA-256 is 64 lowercase hex digits."); }
        V4Sha256 = v4Sha256;
        V6Sha256 = v6Sha256;
    }

    /// <summary>The IPv4 list's SHA-256.</summary>
    public string V4Sha256 { get; }

    /// <summary>The IPv6 list's SHA-256.</summary>
    public string V6Sha256 { get; }

    /// <summary>True when both lists are exactly the pinned ones.</summary>
    public bool Matches(GeoIpFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return SnowflakeLayout.IsPinned(files.V4, V4Sha256) && SnowflakeLayout.IsPinned(files.V6, V6Sha256);
    }

    private static bool IsSha(string? text) => text is not null && Sha().IsMatch(text);

    [GeneratedRegex("^[0-9a-f]{64}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sha();
}

/// <summary>
/// Where the country lists come from: the one place a real source is plugged in. A source returns lists only when it has checked
/// where they came from (a pinned hash, an administrators-only folder, or a signature); <see cref="GeoIpLists.Problem(GeoIpFiles)"/>
/// then checks that they are lists the proxy can read. It returns null when it has none to give, and throws (an
/// <see cref="IOException"/> or <see cref="InvalidOperationException"/>) when it had some and they are not right.
/// </summary>
public interface IGeoIpSource
{
    /// <summary>The lists, or null when this source has none.</summary>
    Task<GeoIpFiles?> FetchAsync(CancellationToken cancel);
}

/// <summary>
/// What a country list must look like, as strictly as the proxy reads it. The proxy's reading library
/// (gitlab.torproject.org/tpo/anti-censorship/geoip, as pinned in the host's go.sum) takes every line that does not start with
/// <c>#</c> as <c>low,high,CC</c>, indexes the first character of every line (so a blank line is not skipped, it panics) and looks
/// addresses up by binary search (so the lines must be in order). A list that breaks any of this would be refused or would crash the
/// proxy, so it is refused here, before it is written anywhere.
/// </summary>
public static class GeoIpLists
{
    /// <summary>The file names beside the proxy's settings: the host's <c>GeoIP</c> and <c>GeoIPv6</c> keys name them.</summary>
    public const string V4Name = "geoip", V6Name = "geoip6";

    /// <summary>A list is at least 100 KB (the real ones are about 10 MB and 16 MB) and at most 64 MB.</summary>
    public const int LeastBytes = 100 * 1024, MostBytes = 64 * 1024 * 1024;

    /// <summary>A list has at least this many ranges.</summary>
    public const int LeastRanges = 1000;

    /// <summary>The longest a line may be: an IPv6 range is at most 82 characters, a comment may be longer.</summary>
    public const int MostLineBytes = 100, MostCommentBytes = 1000;

    /// <summary>How far into a list its header is looked for.</summary>
    public const int HeaderBytes = 8192;

    /// <summary>After this long a list is reported as old (country lists are remade about monthly).</summary>
    public static readonly TimeSpan OldAfter = TimeSpan.FromDays(180);

    private const string GeneratedPrefix = "# Generated: ";
    private const string GeneratedFormat = "ddd, dd MMM yyyy HH:mm:ss 'GMT'";

    /// <summary>Why this pair is not usable, or null. Each list must pass <see cref="Problem(ReadOnlySpan{byte}, bool)"/>.</summary>
    public static string? Problem(GeoIpFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return Problem(files.V4, v6: false) is { } four ? "the IPv4 list " + four
            : Problem(files.V6, v6: true) is { } six ? "the IPv6 list " + six
            : null;
    }

    /// <summary>Why these bytes are not a list the proxy can read (a plain phrase), or null when every line is fine.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="v6">True for the IPv6 list.</param>
    public static string? Problem(ReadOnlySpan<byte> bytes, bool v6)
    {
        if (bytes.Length < LeastBytes) { return "is too small to be a country list"; }
        if (bytes.Length > MostBytes) { return "is too big to be a country list"; }
        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            if (b == (byte)'\n') { continue; }
            if (b == (byte)'\r')
            {
                if (i + 1 >= bytes.Length || bytes[i + 1] != (byte)'\n') { return "has a line that ends in a lone carriage return"; }
                continue;
            }
            if (b is < 0x20 or > 0x7E) { return "has something other than plain text in it"; }
        }
        UInt128 previousHigh = 0;
        int ranges = 0, lineNumber = 0;
        ReadOnlySpan<byte> rest = bytes;
        while (rest.Length > 0)
        {
            int end = rest.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? [] : rest[(end + 1)..];
            if (line.Length > 0 && line[^1] == (byte)'\r') { line = line[..^1]; }
            lineNumber++;
            if (line.Length == 0) { return $"has a blank line (line {lineNumber}), which Puddle Jumper cannot read"; }
            if (line[0] == (byte)'#')
            {
                if (line.Length > MostCommentBytes) { return $"has a comment that is too long (line {lineNumber})"; }
                continue;
            }
            if (line.Length > MostLineBytes) { return $"has a line that is too long (line {lineNumber})"; }
            if (!TryParseRange(line, v6, out UInt128 low, out UInt128 high)) { return $"has a line that is not a range and a country (line {lineNumber})"; }
            if (low > high) { return $"has a range that ends before it starts (line {lineNumber})"; }
            if (ranges > 0 && low <= previousHigh) { return $"is not in order, or has ranges that overlap (line {lineNumber})"; }
            previousHigh = high;
            ranges++;
        }
        return ranges < LeastRanges ? "has too few ranges to be a country list" : null;
    }

    /// <summary>Why the start of a list (its first bytes, enough to hold its header and its first range) is not one, or null. For looking at a list without reading all of it.</summary>
    public static string? HeadProblem(ReadOnlySpan<byte> head, bool v6)
    {
        ReadOnlySpan<byte> rest = head;
        while (rest.Length > 0)
        {
            int end = rest.IndexOf((byte)'\n');
            if (end < 0) { return "does not start with a range and a country"; }   // a first range cut off by the end of the head cannot be judged
            ReadOnlySpan<byte> line = rest[..end];
            rest = rest[(end + 1)..];
            if (line.Length > 0 && line[^1] == (byte)'\r') { line = line[..^1]; }
            if (line.Length == 0) { return "has a blank line before its first range"; }
            if (line[0] == (byte)'#') { continue; }
            return line.Length <= MostLineBytes && TryParseRange(line, v6, out _, out _) ? null : "does not start with a range and a country";
        }
        return "has no ranges at its start";
    }

    /// <summary>When a list was made, from its <c># Generated:</c> header line (as tor's lists from the IPFire database have), or null when it has none or it is not a date.</summary>
    public static DateTime? GeneratedOn(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> rest = bytes.Length > HeaderBytes ? bytes[..HeaderBytes] : bytes;
        while (rest.Length > 0 && rest[0] == (byte)'#')
        {
            int end = rest.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? [] : rest[(end + 1)..];
            if (line.Length > 0 && line[^1] == (byte)'\r') { line = line[..^1]; }
            if (line.Length > MostCommentBytes) { return null; }
            string text = System.Text.Encoding.ASCII.GetString(line);
            if (text.StartsWith(GeneratedPrefix, StringComparison.Ordinal))
            {
                return DateTimeOffset.TryParseExact(text[GeneratedPrefix.Length..], GeneratedFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset when)
                    ? when.UtcDateTime
                    : null;
            }
        }
        return null;
    }

    private static bool TryParseRange(ReadOnlySpan<byte> line, bool v6, out UInt128 low, out UInt128 high)
    {
        low = high = 0;
        int first = line.IndexOf((byte)',');
        if (first <= 0) { return false; }
        ReadOnlySpan<byte> afterFirst = line[(first + 1)..];
        int second = afterFirst.IndexOf((byte)',');
        if (second <= 0) { return false; }
        ReadOnlySpan<byte> country = afterFirst[(second + 1)..];
        if (country.Length != 2 || !IsCountryByte(country[0]) || !IsCountryByte(country[1])) { return false; }
        ReadOnlySpan<byte> a = line[..first], b = afterFirst[..second];
        return v6 ? TryAddress6(a, out low) && TryAddress6(b, out high) : TryNumber4(a, out low) && TryNumber4(b, out high);
    }

    private static bool IsCountryByte(byte b) => b is (>= (byte)'A' and <= (byte)'Z') or (byte)'?';

    /// <summary>A whole number of at most 10 digits that fits 32 bits, with no sign, space or leading zero (the proxy reads it with ParseUint).</summary>
    private static bool TryNumber4(ReadOnlySpan<byte> text, out UInt128 value)
    {
        value = 0;
        if (text.Length is 0 or > 10 || (text.Length > 1 && text[0] == (byte)'0')) { return false; }
        long n = 0;
        foreach (byte b in text)
        {
            if (b is < (byte)'0' or > (byte)'9') { return false; }
            n = (n * 10) + (b - '0');
        }
        if (n > uint.MaxValue) { return false; }
        value = (UInt128)n;
        return true;
    }

    /// <summary>IPv6 text of hex digits and colons only (no dotted ending, no zone), as an address.</summary>
    private static bool TryAddress6(ReadOnlySpan<byte> text, out UInt128 value)
    {
        value = 0;
        if (text.Length is < 2 or > 39) { return false; }
        Span<char> chars = stackalloc char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            byte b = text[i];
            if (!(b == (byte)':' || (b is >= (byte)'0' and <= (byte)'9') || (b is >= (byte)'a' and <= (byte)'f') || (b is >= (byte)'A' and <= (byte)'F'))) { return false; }
            chars[i] = (char)b;
        }
        if (!IPAddress.TryParse(chars, out IPAddress? address) || address.AddressFamily != AddressFamily.InterNetworkV6) { return false; }
        Span<byte> octets = stackalloc byte[16];
        if (!address.TryWriteBytes(octets, out int written) || written != 16) { return false; }
        value = BinaryPrimitives.ReadUInt128BigEndian(octets);
        return true;
    }
}

/// <summary>What the proxy's country lists are, for the person to read: whether they are there, how old, and whether a newer pair can be had.</summary>
public enum GeoIpState
{
    /// <summary>The proxy has no lists (its settings do not name them, or the files are not there).</summary>
    NotThere,

    /// <summary>The settings name them and the files are there, but they do not start like a list.</summary>
    Unreadable,

    /// <summary>They are there, and not old (or their age cannot be told).</summary>
    Current,

    /// <summary>They are there, and made more than <see cref="GeoIpLists.OldAfter"/> ago, and no newer pair can be had.</summary>
    Old,

    /// <summary>They are there, and a pair made later can be had.</summary>
    UpdateAvailable,
}

/// <summary>
/// The state of a proxy's country lists, and the sentence that says it. Read from the first few KB of each file (a list is about
/// 26 MB in all), so an app that is not elevated can ask as often as it likes.
/// </summary>
/// <param name="State">What it is.</param>
/// <param name="Generated">When the older list was made, or null when that is not known.</param>
/// <param name="Fixable">True when there is a button to press: lists can be had and these are missing, unreadable or older than them.</param>
public sealed record GeoIpReport(GeoIpState State, DateTime? Generated, bool Fixable)
{
    /// <summary>The plain sentence for the person (no path, no file name, no jargon).</summary>
    public string Sentence => State switch
    {
        GeoIpState.NotThere => "Puddle Jumper has no list of countries, so it cannot tell which countries the people it helps are in. It works the same without one.",
        GeoIpState.Unreadable => "Puddle Jumper's list of countries could not be read, so it cannot tell which countries the people it helps are in. It works the same without one.",
        GeoIpState.UpdateAvailable => $"A newer list of countries is ready{(Generated is { } g ? $" (Puddle Jumper's is from {Date(g)})" : string.Empty)}.",
        GeoIpState.Old => $"Puddle Jumper's list of countries is from {Date(Generated!.Value)}, so it may be out of date.",
        _ => Generated is { } made ? $"Puddle Jumper's list of countries is from {Date(made)}." : "Puddle Jumper has a list of countries.",
    };

    /// <summary>True when the proxy has a list of countries it can read, so it counts the people it helps by country (it carries on the same without one, and counts them all as unknown).</summary>
    public bool CountsOn => State is GeoIpState.Current or GeoIpState.Old or GeoIpState.UpdateAvailable;

    /// <summary>
    /// The short plain answer to "does it count by country", said as a fact and not as a setting (it has no switch: issue #50): the line Settings shows, above
    /// <see cref="Sentence"/>.
    /// </summary>
    public string Headline => CountsOn ? CountingLine : NotCountingLine;

    /// <summary>What Settings says while the proxy counts by country.</summary>
    public const string CountingLine = "Counting which countries people connect from.";

    /// <summary>What Settings says while it does not (no list of countries, or one it cannot read).</summary>
    public const string NotCountingLine = "Not counting which countries people connect from.";

    /// <summary>What the button says, or empty when there is none.</summary>
    public string ButtonText => !Fixable ? string.Empty : State == GeoIpState.UpdateAvailable ? "Update the list of countries" : "Add the list of countries";

    /// <summary>The state of a proxy's lists.</summary>
    /// <param name="settings">What the proxy's settings file says (null when it could not be read).</param>
    /// <param name="v4Head">The first bytes of the IPv4 list, or null when the file is not there.</param>
    /// <param name="v6Head">The first bytes of the IPv6 list, or null when the file is not there.</param>
    /// <param name="available">The lists that can be had now (from a source), or null when none can.</param>
    /// <param name="nowUtc">The time now.</param>
    public static GeoIpReport Of(SnowflakeSettings? settings, byte[]? v4Head, byte[]? v6Head, GeoIpFiles? available, DateTime nowUtc)
    {
        bool canGet = available is not null;
        if (settings is not { GeoIP: true, GeoIPv6: true } || v4Head is null || v6Head is null) { return new GeoIpReport(GeoIpState.NotThere, null, canGet); }
        if (GeoIpLists.HeadProblem(v4Head, v6: false) is not null || GeoIpLists.HeadProblem(v6Head, v6: true) is not null) { return new GeoIpReport(GeoIpState.Unreadable, null, canGet); }
        DateTime? a = GeoIpLists.GeneratedOn(v4Head), b = GeoIpLists.GeneratedOn(v6Head);
        DateTime? made = a is { } x && b is { } y ? (x < y ? x : y) : null;
        if (available?.Generated is { } newer && (made is null || newer > made)) { return new GeoIpReport(GeoIpState.UpdateAvailable, made, Fixable: true); }
        if (made is { } when && nowUtc - when > GeoIpLists.OldAfter) { return new GeoIpReport(GeoIpState.Old, made, Fixable: false); }
        return new GeoIpReport(GeoIpState.Current, made, Fixable: false);
    }

    /// <summary>The state of the lists in this folder, by reading only the start of each file.</summary>
    public static GeoIpReport Read(IProxyLists lists, string root, SnowflakeSettings? settings, GeoIpFiles? available, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(lists);
        byte[]? four = null, six = null;
        if (settings is { GeoIP: true, GeoIPv6: true })
        {
            four = lists.ReadHead(root, GeoIpLists.V4Name, GeoIpLists.HeaderBytes);
            six = lists.ReadHead(root, GeoIpLists.V6Name, GeoIpLists.HeaderBytes);
        }
        return Of(settings, four, six, available, nowUtc);
    }

    private static string Date(DateTime when) => when.ToString("d MMM yyyy", CultureInfo.CurrentCulture);   // the PC's language, as the totals use
}
