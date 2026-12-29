// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The SHA256SUMS manifest of the two bundled country lists, in sha256sum format. It is embedded at build time when <c>assets\geoip</c> has
/// one. Without it there is no pin and the bundled lists are not used. tools\GeoIpExtract writes it with <see cref="Write"/>, so the format
/// is defined only here.
/// </summary>
public static partial class GeoIpManifest
{
    public const string FileName = "SHA256SUMS";

    public const string ResourceName = "Sgc.geoip.SHA256SUMS";

    private static readonly Lazy<GeoIpPin?> Built = new(() => FromResource(typeof(GeoIpManifest).Assembly));

    /// <summary>Null when this build carries no manifest, or one this code does not accept.</summary>
    public static GeoIpPin? Bundled => Built.Value;

    /// <exception cref="ArgumentException">Either is not 64 lowercase hex digits.</exception>
    public static string Write(string v4Sha256, string v6Sha256)
    {
        _ = new GeoIpPin(v4Sha256, v6Sha256);   // the same check as a pin
        return $"{v4Sha256}  {GeoIpLists.V4Name}\n{v6Sha256}  {GeoIpLists.V6Name}\n";
    }

    /// <summary>Null when the text is anything else than exactly the two lines.</summary>
    public static GeoIpPin? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 1024) { return null; }
        string? four = null, six = null;
        int lines = 0;
        foreach (string line in text.Split('\n').Select(raw => raw.TrimEnd('\r')))
        {
            if (line.Length == 0) { continue; }   // the final line ending, and only blank lines
            lines++;
            Match m = Line().Match(line);
            if (!m.Success) { return null; }
            ref string? slot = ref (m.Groups[2].Value == GeoIpLists.V4Name ? ref four : ref six);
            if (slot is not null) { return null; }   // each list once
            slot = m.Groups[1].Value;
        }
        return lines == 2 && four is not null && six is not null ? new GeoIpPin(four, six) : null;
    }

    /// <summary>Null when the assembly has no manifest, or it is not valid.</summary>
    public static GeoIpPin? FromResource(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        using Stream? stream = assembly.GetManifestResourceStream(ResourceName);
        if (stream is null || stream.Length > 1024) { return null; }
        using StreamReader reader = new(stream, System.Text.Encoding.ASCII);
        return Parse(reader.ReadToEnd());
    }

    [GeneratedRegex(@"^([0-9a-f]{64})  (geoip6?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();
}
