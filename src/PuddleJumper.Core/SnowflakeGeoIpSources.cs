// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.Core;

/// <summary>The country lists in the proxy's folder.</summary>
public interface IProxyLists
{
    /// <summary>At most 64 MB; null when there is none.</summary>
    byte[]? Read(string root, string name);

    /// <summary>Null when there is none.</summary>
    byte[]? ReadHead(string root, string name, int count);

    /// <summary>With the folder's permissions.</summary>
    void Write(string root, string name, byte[] bytes);

    /// <summary>Nothing happens when there is none.</summary>
    void Delete(string root, string name);
}

/// <summary>Reads only what administrators alone can change.</summary>
public interface IGeoIpFileReader
{
    /// <summary>At most 64 MB; null when there is no such file.</summary>
    /// <exception cref="UnsafePathException">The file, or a folder above it, can be changed by others, or is a link.</exception>
    byte[]? Read(string path);
}

/// <summary>The lists that came with the app, only if they match the pair this build pins. With no pin it returns nothing.</summary>
public sealed class PinnedGeoIpSource(IGeoIpFileReader reader, string v4Path, string v6Path, GeoIpPin? pin) : IGeoIpSource
{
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
/// The lists of a tor relay on this PC: the files its torrc names, or those beside its tor.exe. Only from places that only administrators
/// can change, and only if the proxy can parse them.
/// </summary>
public sealed class RelayGeoIpSource(IPcInventory inventory, IGeoIpFileReader reader) : IGeoIpSource
{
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
    /// Where to look for one of a relay's lists, best first. If the torrc names the file, only that path, and nothing when others than
    /// administrators can change that torrc. Otherwise beside tor.exe, in a data folder beside it, and in the data folder one level up (the
    /// Tor Expert Bundle layout).
    /// </summary>
    public static IReadOnlyList<string> Candidates(TorService tor, string name, string option)
    {
        ArgumentNullException.ThrowIfNull(tor);
        if (NamedPath(tor, option) is { } named) { return tor.AdminOnlyTorrc ? [named] : []; }
        if (!Path.IsPathFullyQualified(tor.Exe)) { return []; }
        string folder = Path.GetDirectoryName(tor.Exe)!;
        List<string> found = [Path.Join(folder, name), Path.Join(folder, "data", name)];
        if (Path.GetDirectoryName(folder) is { } above) { found.Add(Path.Join(above, "data", name)); }
        return found;
    }

    private static string? NamedPath(TorService tor, string option)
    {
        if (tor.Text is null || tor.Torrc.Length == 0 || !Path.IsPathFullyQualified(tor.Torrc)) { return null; }
        // the last one counts, as in tor
        string value = Torrc.Read(tor.Text, out _).LastOrDefault(l => l.Is(option)).Value ?? string.Empty;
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
                // a link, or others can change it, or it cannot be read: the next place
            }
        }
        return null;
    }
}

/// <summary>From the first source that has a usable pair. One with nothing, or with bad files, is skipped.</summary>
public sealed class FirstGeoIpSource(params IGeoIpSource[] sources) : IGeoIpSource
{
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
                // the next source, also when this PC's services cannot all be read for a relay's lists
            }
        }
        return null;
    }
}
