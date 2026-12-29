// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The two country lists (tor's <c>geoip</c> and <c>geoip6</c>). Without them the proxy counts every visitor's country as "??".
/// </summary>
/// <param name="V4">Lines of <c>low,high,CC</c>, with addresses as whole numbers.</param>
/// <param name="V6">Lines of <c>low,high,CC</c>, with addresses as IPv6 text.</param>
public sealed record GeoIpFiles(byte[] V4, byte[] V6)
{
    /// <summary>The older of the two lists' dates; null when either header does not say.</summary>
    public DateTime? Generated => GeoIpLists.GeneratedOn(V4, V6);
}

/// <summary>The SHA-256 of the only two lists a build may install from its own files.</summary>
public sealed partial class GeoIpPin
{
    /// <exception cref="ArgumentException">Either is not 64 lowercase hex digits.</exception>
    public GeoIpPin(string v4Sha256, string v6Sha256)
    {
        if (!IsSha(v4Sha256) || !IsSha(v6Sha256)) { throw new ArgumentException("A SHA-256 is 64 lowercase hex digits."); }
        V4Sha256 = v4Sha256;
        V6Sha256 = v6Sha256;
    }

    public string V4Sha256 { get; }

    public string V6Sha256 { get; }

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
/// A source returns lists only after checking their origin (pinned hash, administrators-only folder or signature);
/// <see cref="GeoIpLists.Problem(GeoIpFiles)"/> then checks the proxy can read them.
/// </summary>
public interface IGeoIpSource
{
    /// <summary>Null when this source has none.</summary>
    /// <exception cref="IOException">It has lists that are wrong.</exception>
    /// <exception cref="InvalidOperationException">The same.</exception>
    Task<GeoIpFiles?> FetchAsync(CancellationToken cancel);
}

/// <summary>
/// Checks a country list as strictly as the proxy's geoip library reads it (the version pinned in the host's go.sum): it takes every line
/// not starting with <c>#</c> as <c>low,high,CC</c>, indexes the first character of every line, so a blank one panics, and uses binary
/// search, so lines must be in order. A list that breaks this could crash the proxy.
/// </summary>
public static class GeoIpLists
{
    /// <summary>The host's <c>GeoIP</c> and <c>GeoIPv6</c> keys name them.</summary>
    public const string V4Name = "geoip", V6Name = "geoip6";

    /// <summary>The real ones are about 10 MB and 16 MB.</summary>
    public const int MinBytes = 100 * 1024, MaxBytes = 64 * 1024 * 1024;

    public const int LeastRanges = 1000;

    /// <summary>An IPv6 range is at most 82 characters.</summary>
    public const int MaxLineBytes = 100, MaxCommentBytes = 1000;

    /// <summary>How much of a list's start is read for its date and first range.</summary>
    public const int HeaderBytes = 8192;

    private const string GeneratedPrefix = "# Generated: ";
    private const string GeneratedFormat = "ddd, dd MMM yyyy HH:mm:ss 'GMT'";

    /// <summary>
    /// Whether the proxy counts by country: its settings name both lists, and both files start like one. Reads the first few KB of each.
    /// </summary>
    /// <param name="settings">Null if they could not be read.</param>
    public static bool InUse(IProxyLists lists, string root, SnowflakeSettings? settings)
    {
        ArgumentNullException.ThrowIfNull(lists);
        return settings is { GeoIP: true, GeoIPv6: true }
            && lists.ReadHead(root, V4Name, HeaderBytes) is { } four && HeadProblem(four, v6: false) is null
            && lists.ReadHead(root, V6Name, HeaderBytes) is { } six && HeadProblem(six, v6: true) is null;
    }

    /// <summary>Why this pair is not usable, or null.</summary>
    public static string? Problem(GeoIpFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return Problem(files.V4, v6: false) is { } four ? "the IPv4 list " + four
            : Problem(files.V6, v6: true) is { } six ? "the IPv6 list " + six
            : null;
    }

    /// <summary>Why the proxy cannot read this list, or null.</summary>
    public static string? Problem(ReadOnlySpan<byte> bytes, bool v6)
    {
        if (bytes.Length < MinBytes) { return "is too small to be a country list"; }
        if (bytes.Length > MaxBytes) { return "is too big to be a country list"; }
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
            ReadOnlySpan<byte> line = NextLine(ref rest, out _);
            lineNumber++;
            if (line.Length == 0) { return $"has a blank line (line {lineNumber}), which Puddle Jumper cannot read"; }
            if (line[0] == (byte)'#')
            {
                if (line.Length > MaxCommentBytes) { return $"has a comment that is too long (line {lineNumber})"; }
                continue;
            }
            if (line.Length > MaxLineBytes) { return $"has a line that is too long (line {lineNumber})"; }
            if (!TryParseRange(line, v6, out UInt128 low, out UInt128 high)) { return $"has a line that is not a range and a country (line {lineNumber})"; }
            if (low > high) { return $"has a range that ends before it starts (line {lineNumber})"; }
            if (ranges > 0 && low <= previousHigh) { return $"is not in order, or has ranges that overlap (line {lineNumber})"; }
            previousHigh = high;
            ranges++;
        }
        return ranges < LeastRanges ? "has too few ranges to be a country list" : null;
    }

    /// <summary>As <c>Problem</c>, for the first bytes of a list only: its header and first range.</summary>
    public static string? HeadProblem(ReadOnlySpan<byte> head, bool v6)
    {
        ReadOnlySpan<byte> rest = head;
        while (rest.Length > 0)
        {
            ReadOnlySpan<byte> line = NextLine(ref rest, out bool ended);
            // a first range cut off by the end of the head cannot be judged
            if (!ended) { return "does not start with a range and a country"; }
            if (line.Length == 0) { return "has a blank line before its first range"; }
            if (line[0] == (byte)'#') { continue; }
            return line.Length <= MaxLineBytes && TryParseRange(line, v6, out _, out _) ? null : "does not start with a range and a country";
        }
        return "has no ranges at its start";
    }

    /// <summary>From the <c># Generated:</c> header line; null when there is none or it is not a date.</summary>
    public static DateTime? GeneratedOn(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> rest = bytes.Length > HeaderBytes ? bytes[..HeaderBytes] : bytes;
        while (rest.Length > 0 && rest[0] == (byte)'#')
        {
            ReadOnlySpan<byte> line = NextLine(ref rest, out _);
            if (line.Length > MaxCommentBytes) { return null; }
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

    /// <summary>The older of the two lists' dates; null when either header does not say.</summary>
    public static DateTime? GeneratedOn(ReadOnlySpan<byte> v4, ReadOnlySpan<byte> v6)
    {
        DateTime? four = GeneratedOn(v4), six = GeneratedOn(v6);
        return four is null || six is null ? null : four < six ? four : six;
    }

    /// <summary>Takes the first line off <paramref name="rest"/>, without its line end; <paramref name="ended"/> is false when it had none.</summary>
    private static ReadOnlySpan<byte> NextLine(ref ReadOnlySpan<byte> rest, out bool ended)
    {
        int end = rest.IndexOf((byte)'\n');
        ended = end >= 0;
        ReadOnlySpan<byte> line = ended ? rest[..end] : rest;
        rest = ended ? rest[(end + 1)..] : [];
        return line.Length > 0 && line[^1] == (byte)'\r' ? line[..^1] : line;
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

    /// <summary>At most 32 bits, with no sign, space or leading zero: the proxy reads it with ParseUint.</summary>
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

    /// <summary>Hex digits and colons only: no dotted ending, no zone.</summary>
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
