// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.RegularExpressions;

namespace GeoIpExtract;

/// <summary>
/// What a country list's own header must say before it is shipped: that it is the IPFire Project's data, under CC BY-SA 4.0, as Tor's
/// <c>geoip-db-tool</c> writes it (the header of the lists in Tor Expert Bundle releases, read from the files themselves). Anything
/// else, and any line that talks of redistribution, rights or commercial use, is refused: the owner decides what to do with a licence
/// nobody here has read.
/// </summary>
public static partial class GeoIpLicence
{
    /// <summary>The most of a list that is looked at for its header.</summary>
    private const int HeaderBytes = 8192;

    /// <summary>The words that, anywhere in a header line, mean it must be read by a person before the list is shipped.</summary>
    private static readonly string[] Forbidden =
    [
        "redistribut", "all rights reserved", "non-commercial", "noncommercial", "non commercial", "proprietary", "confidential",
        "do not copy", "not be copied", "internal use", "by-nc", "by-nd", "no derivatives", "noderivatives", "maxmind", "db-ip", "ip2location",
    ];

    /// <summary>The comment lines at the start of a list, each without its leading <c>#</c> and spaces; the first line that is not a comment ends them.</summary>
    public static IReadOnlyList<string> Header(ReadOnlySpan<byte> list)
    {
        ReadOnlySpan<byte> rest = list.Length > HeaderBytes ? list[..HeaderBytes] : list;
        List<string> lines = [];
        while (rest.Length > 0 && rest[0] == (byte)'#')
        {
            int end = rest.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? [] : rest[(end + 1)..];
            lines.Add(Encoding.ASCII.GetString(line).TrimEnd('\r').TrimStart('#').Trim());
        }
        return lines;
    }

    /// <summary>Why this list may not be shipped (a plain phrase), or null when its header says what is expected and nothing that forbids redistribution.</summary>
    /// <param name="list">The whole list.</param>
    public static string? Problem(ReadOnlySpan<byte> list)
    {
        IReadOnlyList<string> header = Header(list);
        if (header.Count == 0) { return "has no header, so its licence is not stated"; }
        foreach (string line in header)
        {
            string lower = line.ToLowerInvariant();
            foreach (string word in Forbidden)
            {
                if (lower.Contains(word, StringComparison.Ordinal)) { return $"has a header line that must be read by a person before it is shipped (\"{line}\")"; }
            }
        }
        if (!header.Any(l => Converted().IsMatch(l))) { return "does not say it was converted from the IPFire Location database"; }
        List<string> vendors = [.. header.Where(l => l.StartsWith("Vendor:", StringComparison.Ordinal))];
        if (vendors.Count == 0 || vendors.Any(v => !Vendor().IsMatch(v))) { return "does not name the IPFire Project as its vendor"; }
        List<string> licences = [.. header.Where(l => l.StartsWith("License:", StringComparison.Ordinal))];
        if (licences.Count == 0 || licences.Any(v => !Licence().IsMatch(v))) { return "does not say it is under CC BY-SA 4.0"; }
        if (!header.Any(l => Source().IsMatch(l))) { return "does not say it was obtained from location.ipfire.org"; }
        if (!header.Any(l => Terms().IsMatch(l))) { return "does not point to the full licence terms (creativecommons.org/licenses/by-sa/4.0/)"; }
        return null;
    }

    [GeneratedRegex(@"^This file has been converted from the IPFire Location database\z", RegexOptions.CultureInvariant)]
    private static partial Regex Converted();

    [GeneratedRegex(@"^Vendor:\s+IPFire Project\z", RegexOptions.CultureInvariant)]
    private static partial Regex Vendor();

    [GeneratedRegex(@"^License:\s+CC BY-SA 4\.0\z", RegexOptions.CultureInvariant)]
    private static partial Regex Licence();

    [GeneratedRegex(@"^This database has been obtained from https://location\.ipfire\.org/\z", RegexOptions.CultureInvariant)]
    private static partial Regex Source();

    [GeneratedRegex(@"^Find the full license terms at https://creativecommons\.org/licenses/by-sa/4\.0/\z", RegexOptions.CultureInvariant)]
    private static partial Regex Terms();
}
