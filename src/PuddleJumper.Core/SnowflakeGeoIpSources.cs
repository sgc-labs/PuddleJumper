// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>The country lists in the proxy's folder, so setup and the update can be tested without touching ProgramData.</summary>
public interface IProxyLists
{
    /// <summary>The whole file (at most 64 MB), or null when there is none.</summary>
    byte[]? Read(string root, string name);

    /// <summary>The first bytes of the file (at most <paramref name="count"/>), or null when there is none.</summary>
    byte[]? ReadHead(string root, string name, int count);

    /// <summary>Makes the file with the folder's permissions, or replaces the whole content of the one that is there.</summary>
    void Write(string root, string name, byte[] bytes);

    /// <summary>Deletes the file; nothing happens when there is none.</summary>
    void Delete(string root, string name);
}

/// <summary>Files read from where only administrators can change them, for the sources of country lists.</summary>
public interface IGeoIpFileReader
{
    /// <summary>The file's bytes (at most 64 MB), or null when there is no such file.</summary>
    /// <exception cref="UnsafePathException">The file, or a folder above it, can be changed by others, or is a link.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    byte[]? Read(string path);
}

/// <summary>
/// Reads the lists shipped with the app (<c>snowflake\geoip</c> and <c>geoip6</c>), but only if they match the pair this build pins.
/// With no pin it returns nothing, so an unapproved pair is never installed.
/// </summary>
public sealed class PinnedGeoIpSource(IGeoIpFileReader reader, string v4Path, string v6Path, GeoIpPin? pin) : IGeoIpSource
{
    /// <inheritdoc />
    public Task<GeoIpFiles?> FetchAsync(CancellationToken cancel)
    {
        if (pin is null) { return Task.FromResult<GeoIpFiles?>(null); }
        byte[]? four = reader.Read(v4Path), six = reader.Read(v6Path);
        if (four is null && six is null) { return Task.FromResult<GeoIpFiles?>(null); }   // this build does not carry them
        if (four is null || six is null) { throw new InvalidOperationException("Only one of the two country lists is installed."); }
        GeoIpFiles files = new(four, six, GeoIpFiles.FromInstalled);
        return pin.Matches(files) ? Task.FromResult<GeoIpFiles?>(files) : throw new InvalidOperationException("The installed country lists are not the ones this version was built with.");
    }
}

/// <summary>
/// Reads the lists of a tor relay on this PC: the files its torrc names, or those beside its tor.exe.
/// Files are read only from places that only administrators can change, and only if the proxy can parse them.
/// </summary>
public sealed partial class RelayGeoIpSource(IPcInventory inventory, IGeoIpFileReader reader) : IGeoIpSource
{
    /// <inheritdoc />
    public Task<GeoIpFiles?> FetchAsync(CancellationToken cancel)
    {
        foreach (TorService tor in inventory.TorServices())
        {
            cancel.ThrowIfCancellationRequested();
            byte[]? four = FirstList(tor, GeoIpLists.V4Name, "GeoIPFile", v6: false), six = FirstList(tor, GeoIpLists.V6Name, "GeoIPv6File", v6: true);
            if (four is not null && six is not null) { return Task.FromResult<GeoIpFiles?>(new GeoIpFiles(four, six, GeoIpFiles.FromRelay)); }
        }
        return Task.FromResult<GeoIpFiles?>(null);
    }

    /// <summary>
    /// Lists where to look for one of a relay's list files, best first. If the torrc names the file, only that path is returned.
    /// Otherwise it tries beside tor.exe, in a data folder beside it, and in the data folder one level up (the Tor Expert Bundle layout).
    /// </summary>
    public static IReadOnlyList<string> Candidates(TorService tor, string name, string option)
    {
        ArgumentNullException.ThrowIfNull(tor);
        if (NamedPath(tor, option) is { } named) { return [named]; }
        if (!Path.IsPathFullyQualified(tor.Exe)) { return []; }
        string folder = Path.GetDirectoryName(tor.Exe)!;
        List<string> found = [Path.Combine(folder, name), Path.Combine(folder, "data", name)];
        if (Path.GetDirectoryName(folder) is { } above) { found.Add(Path.Combine(above, "data", name)); }
        return found;
    }

    private static string? NamedPath(TorService tor, string option)
    {
        if (tor.Text is null || tor.Torrc.Length == 0 || !Path.IsPathFullyQualified(tor.Torrc)) { return null; }
        string? value = null;
        foreach (string raw in tor.Text.Split('\n'))
        {
            Match m = Option().Match(Comment().Replace(raw.TrimEnd('\r'), string.Empty));
            if (m.Success && string.Equals(m.Groups[1].Value, option, StringComparison.OrdinalIgnoreCase)) { value = m.Groups[2].Value; }   // the last one counts, as in tor
        }
        if (value is null) { return null; }
        if (value.Length > 1 && value[0] == '"' && value[^1] == '"') { value = value[1..^1].Replace(@"\\", @"\", StringComparison.Ordinal); }
        if (value.Length == 0) { return null; }
        string full = Path.IsPathRooted(value) ? value : Path.Combine(Path.GetDirectoryName(tor.Torrc)!, value);
        return Path.IsPathFullyQualified(full) ? full : null;
    }

    private byte[]? FirstList(TorService tor, string name, string option, bool v6)
    {
        foreach (string path in Candidates(tor, name, option))
        {
            try
            {
                byte[]? bytes = reader.Read(path);
                if (bytes is not null && GeoIpLists.Problem(bytes, v6) is null) { return bytes; }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // not usable (a link, or others can change it, or cannot be read): the next place
            }
        }
        return null;
    }

    [GeneratedRegex(@"^\s*([A-Za-z0-9]+)\s+(.+?)\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Option();

    [GeneratedRegex(@"(^|\s)#.*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Comment();
}

/// <summary>Returns the lists from the first source that has a usable pair. A source with nothing, or with bad files, is skipped.</summary>
public sealed class FirstGeoIpSource(params IGeoIpSource[] sources) : IGeoIpSource
{
    /// <inheritdoc />
    public async Task<GeoIpFiles?> FetchAsync(CancellationToken cancel)
    {
        foreach (IGeoIpSource source in sources)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                GeoIpFiles? files = await source.FetchAsync(cancel).ConfigureAwait(false);
                if (files is not null && GeoIpLists.Problem(files) is null) { return files; }
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                // the next source (a relay's lists when this PC's services cannot all be read, too)
            }
        }
        return null;
    }
}
