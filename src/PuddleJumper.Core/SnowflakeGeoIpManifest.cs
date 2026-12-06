// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The list of the pair of country lists that come with the app: <c>assets\geoip\SHA256SUMS</c>, in the form sha256sum writes it
/// (64 lowercase hex digits, two spaces, the file name), with exactly the two lists in it. It is embedded in <c>Sgc.Core</c> at
/// build time when the file is in the repository, and it is what <see cref="SnowflakeOperations.BundledGeoIpPin"/> is read from: no
/// manifest, no pin, and the app's own copies of the lists are never used. The extraction tool (tools\GeoIpExtract) writes it with
/// <see cref="Write"/>, so the one place that knows the form is here.
/// </summary>
public static partial class GeoIpManifest
{
    /// <summary>The manifest's name in the repository folder <c>assets\geoip</c>.</summary>
    public const string FileName = "SHA256SUMS";

    /// <summary>The name the manifest is embedded under in this assembly.</summary>
    public const string ResourceName = "Sgc.geoip.SHA256SUMS";

    private static readonly Lazy<GeoIpPin?> Built = new(() => FromResource(typeof(GeoIpManifest).Assembly));

    /// <summary>The pair this build was made with, or null when it carries none (no manifest was embedded, or it is not one this code accepts).</summary>
    public static GeoIpPin? Bundled => Built.Value;

    /// <summary>The manifest for these two lists, as it is written to the file (LF line ends, a final one).</summary>
    /// <exception cref="ArgumentException">Either is not 64 lowercase hex digits.</exception>
    public static string Write(string v4Sha256, string v6Sha256)
    {
        _ = new GeoIpPin(v4Sha256, v6Sha256);   // the same check as a pin
        return $"{v4Sha256}  {GeoIpLists.V4Name}\n{v6Sha256}  {GeoIpLists.V6Name}\n";
    }

    /// <summary>The pin a manifest's text says, or null when the text is anything else than exactly the two lines (each list once, no other line, no other name).</summary>
    public static GeoIpPin? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 1024) { return null; }
        string? four = null, six = null;
        int lines = 0;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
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

    /// <summary>The pin in the manifest embedded in an assembly, or null when it has none or it is not valid.</summary>
    /// <param name="assembly">The assembly that may carry the manifest.</param>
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
