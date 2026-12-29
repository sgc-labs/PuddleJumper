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
        GeoIpFiles files = new(four, six);
        return pin.Matches(files) ? Task.FromResult<GeoIpFiles?>(files) : throw new InvalidOperationException("The installed country lists are not the ones this version was built with.");
    }
}
