// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>Country lists made up for tests, in the form tor's lists have.</summary>
internal static class GeoIpTestLists
{
    /// <summary>A list of the IPv4 or the IPv6 kind, made on this date (null for a header that says nothing), with this many ranges, each of the given country.</summary>
    public static byte[] Make(bool v6, DateTime? generated = null, int ranges = 6000, string country = "AU", string eol = "\n")
    {
        StringBuilder text = new();
        text.Append("# This file has been converted from the IPFire Location database").Append(eol);
        text.Append("# Location Database Export").Append(eol);
        if (generated is { } made) { text.Append("# Generated: ").Append(made.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", CultureInfo.InvariantCulture)).Append(eol); }
        text.Append("# License:   CC BY-SA 4.0").Append(eol);
        text.Append('#').Append(eol);
        for (int i = 0; i < ranges; i++)
        {
            if (v6)
            {
                text.Append(CultureInfo.InvariantCulture, $"2001:db8:{i:x}::,2001:db8:{i:x}:ffff:ffff:ffff:ffff:ffff,{country}").Append(eol);
            }
            else
            {
                long low = 16_777_216L + (i * 256L);
                text.Append(CultureInfo.InvariantCulture, $"{low},{low + 255},{country}").Append(eol);
            }
        }
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>
    /// A list with the header Tor's geoip-db-tool writes over the IPFire data (read from the real lists of Tor Expert Bundle releases), except that
    /// <paramref name="changeHeader"/> may change it (a line replaced, or removed by returning null) and <paramref name="extraHeader"/> adds lines before the first range.
    /// </summary>
    public static byte[] MakeIpFire(bool v6, DateTime generated, int ranges = 6000, Func<string, string?>? changeHeader = null, string[]? extraHeader = null)
    {
        List<string> header =
        [
            "# This file has been converted from the IPFire Location database",
            "# using Tor's geoip-db-tool, which is available in the",
            "# scripts/maint/geoip/geoip-db-tool directory in the Tor source",
            "# code repository at https://gitlab.torproject.org/tpo/core/tor/ .",
            "#",
            "# For more information on the data, see https://location.ipfire.org/.",
            "#",
            "# Below is the header from the original export:",
            "#",
            "#",
            "# Location Database Export",
            "#",
            "# Generated: " + generated.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", CultureInfo.InvariantCulture),
            "# Vendor:    IPFire Project",
            "# License:   CC BY-SA 4.0",
            "#",
            "# This database has been obtained from https://location.ipfire.org/",
            "#",
            "# Find the full license terms at https://creativecommons.org/licenses/by-sa/4.0/",
            "#",
        ];
        if (changeHeader is not null) { header = [.. header.Select(changeHeader).OfType<string>()]; }
        if (extraHeader is not null) { header.AddRange(extraHeader); }
        StringBuilder text = new();
        foreach (string line in header) { text.Append(line).Append('\n'); }
        byte[] body = Make(v6, null, ranges);
        // reuse Make's ranges: everything after its own (four-line) header
        string made = Encoding.ASCII.GetString(body);
        int firstRange = 0;
        for (int skipped = 0; skipped < FirstRangeLine(null) - 1; skipped++) { firstRange = made.IndexOf('\n', firstRange) + 1; }
        text.Append(made, firstRange, made.Length - firstRange);
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>A pair of lists with the real header, made on this date.</summary>
    public static GeoIpFiles IpFirePair(DateTime generated) => new(MakeIpFire(false, generated), MakeIpFire(true, generated), GeoIpFiles.FromInstalled);

    /// <summary>A pair of lists made on this date.</summary>
    public static GeoIpFiles Pair(DateTime? generated, string from = GeoIpFiles.FromInstalled, string country = "AU") => new(Make(false, generated, country: country), Make(true, generated, country: country), from);

    /// <summary>The list with one line replaced by another (the line counted from 1 in the file).</summary>
    public static byte[] WithLine(byte[] list, int lineNumber, string replacement)
    {
        string[] lines = Encoding.ASCII.GetString(list).Split('\n');
        lines[lineNumber - 1] = replacement;
        return Encoding.ASCII.GetBytes(string.Join('\n', lines));
    }

    /// <summary>The line number (from 1) of the first range in a list made by <see cref="Make"/> (after its header).</summary>
    public static int FirstRangeLine(DateTime? generated) => generated is null ? 5 : 6;
}
