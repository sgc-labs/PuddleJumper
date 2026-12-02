// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;

namespace Midway.Core.Tests;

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
