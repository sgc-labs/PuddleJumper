// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;

namespace GeoIpExtract;

/// <summary>
/// The attribution that goes with the lists: a line for THIRD-PARTY-NOTICES.md, which a test keeps equal to the one in docs\geoip-lists.md,
/// and the NOTICE.txt shipped beside them.
/// </summary>
public static class GeoIpNotice
{
    /// <summary>The line for THIRD-PARTY-NOTICES.md, with <c>{version}</c> and <c>{date}</c> to fill in. It always starts with <see cref="EntryStart"/>.</summary>
    public const string EntryTemplate = "**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle {version}, converted by the Tor Project from the IPFire Location database, made {date}. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.";

    /// <summary>What every filled-in entry starts with: how a test finds it in NOTICE.txt and in THIRD-PARTY-NOTICES.md.</summary>
    public const string EntryStart = "**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle ";

    /// <summary>The entry for this release of the bundle, with the date the lists were made.</summary>
    public static string Entry(string version, DateTime made) =>
        EntryTemplate.Replace("{version}", version, StringComparison.Ordinal).Replace("{date}", made.ToString("d MMM yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>The whole NOTICE.txt (LF line ends): what the files are and their licence in plain words, the entry, and where they came from.</summary>
    /// <param name="made">When the lists were made, from their headers.</param>
    public static string Notice(string bundleName, string bundleSha256, string version, DateTime made, string v4Sha256, string v6Sha256, int v4Bytes, int v6Bytes)
    {
        StringBuilder text = new();
        text.Append("The two files beside this one, geoip and geoip6, are Tor's lists of which country each internet address is in. The proxy looks\n");
        text.Append("each visitor's address up in them to count visitors by country. They are the Tor Project's lists, made from the IPFire Project's\n");
        text.Append("Location database, which is licensed under CC BY-SA 4.0 (https://creativecommons.org/licenses/by-sa/4.0/). They are shipped\n");
        text.Append("unchanged, as separate data files, with their own headers. Nothing in them was edited.\n\n");
        text.Append("For THIRD-PARTY-NOTICES.md (the line below, exactly as it is):\n\n");
        text.Append(Entry(version, made)).Append("\n\n");
        text.Append("Where they came from (written by tools\\GeoIpExtract; do not edit by hand):\n");
        text.Append(CultureInfo.InvariantCulture, $"  bundle   {bundleName}\n");
        text.Append(CultureInfo.InvariantCulture, $"           SHA-256 {bundleSha256} (the file was checked against this before the lists were taken out)\n");
        text.Append(CultureInfo.InvariantCulture, $"  geoip    data/geoip   {v4Bytes} bytes, SHA-256 {v4Sha256}\n");
        text.Append(CultureInfo.InvariantCulture, $"  geoip6   data/geoip6  {v6Bytes} bytes, SHA-256 {v6Sha256}\n");
        return text.ToString();
    }
}
