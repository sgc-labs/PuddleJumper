// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The part of a GeoIP list update that does not touch the service: find a newer pair, save it, and point the settings at it.
/// Each step can be undone. <see cref="SnowflakeGeoIpUpdate"/> and <see cref="SnowflakeUpdate"/> stop and start the service around it,
/// so one stop covers both.
/// </summary>
internal sealed class GeoIpRefresh(IProxyConf conf, IProxyLists lists, IGeoIpSource source, string root)
{
    private SnowflakeSettings _current = SnowflakeSettings.Default(SnowflakePorts.Lowest);
    private byte[] _oldConf = [];
    private GeoIpFiles? _new;
    private byte[]? _old4, _old6;
    private bool _wrote4, _wrote6, _wroteConf;

    /// <summary>True when a pair is to be written.</summary>
    public bool WriteFiles { get; private set; }

    /// <summary>True when the settings are to be told to use the lists.</summary>
    public bool SetFlags { get; private set; }

    /// <summary>True when there is nothing to save and nothing to tell the settings.</summary>
    public bool NothingToDo => !WriteFiles && !SetFlags;

    /// <summary>Looks for a pair newer than the one in place (or any, if none) and decides what to write.</summary>
    /// <exception cref="ElevatedRefusal">The source has no usable lists.</exception>
    public async Task FindAsync(SnowflakeSettings current, byte[] oldConf, CancellationToken cancel)
    {
        _current = current;
        _oldConf = oldConf;
        GeoIpFiles found = await source.FetchAsync(cancel).ConfigureAwait(false) ?? throw new ElevatedRefusal(ElevatedWhy.ListsMissing);
        if (GeoIpLists.Problem(found) is not null) { throw new ElevatedRefusal(ElevatedWhy.ListsMissing); }
        _old4 = lists.Read(root, GeoIpLists.V4Name);
        _old6 = lists.Read(root, GeoIpLists.V6Name);
        bool inPlace = _old4 is not null && _old6 is not null && GeoIpLists.Problem(_old4, v6: false) is null && GeoIpLists.Problem(_old6, v6: true) is null;
        // A pair in place is replaced only by one known to be newer: never by the same, an older, or one whose age cannot be told.
        WriteFiles = !inPlace || IsNewer(found, _old4!, _old6!);
        SetFlags = !(_current.GeoIP && _current.GeoIPv6);
        _new = WriteFiles ? found : null;
    }

    private static bool IsNewer(GeoIpFiles found, byte[] old4, byte[] old6)
    {
        if (found.V4.AsSpan().SequenceEqual(old4) && found.V6.AsSpan().SequenceEqual(old6)) { return false; }
        if (found.Generated is not { } made) { return false; }
        DateTime? a = GeoIpLists.GeneratedOn(old4), b = GeoIpLists.GeneratedOn(old6);
        DateTime? had = a is { } x && b is { } y ? (x < y ? x : y) : null;
        return had is null || made > had;
    }

    /// <summary>Writes the pair (when one is to be written).</summary>
    public void Save()
    {
        if (!WriteFiles) { return; }
        _wrote4 = true;   // before each call: a write that fails part-way is put back
        lists.Write(root, GeoIpLists.V4Name, _new!.V4);
        _wrote6 = true;
        lists.Write(root, GeoIpLists.V6Name, _new.V6);
    }

    /// <summary>Puts back, newest first and each as it was: what was there, or taken away when there was nothing.</summary>
    public void UndoSave()
    {
        if (_wrote6) { PutBack(GeoIpLists.V6Name, _old6); _wrote6 = false; }
        if (_wrote4) { PutBack(GeoIpLists.V4Name, _old4); _wrote4 = false; }
    }

    private void PutBack(string name, byte[]? was)
    {
        if (was is null) { lists.Delete(root, name); }
        else { lists.Write(root, name, was); }
    }

    /// <summary>Tells the settings to use the lists (when they do not already).</summary>
    public void Flags()
    {
        if (!SetFlags) { return; }
        _wroteConf = true;
        conf.Write(root, Encoding.ASCII.GetBytes(SnowflakeConf.Write(_current with { GeoIP = true, GeoIPv6 = true })));   // ASCII, no byte-order mark: the proxy refuses one
    }

    /// <summary>Puts the settings file back as it was.</summary>
    public void UndoFlags()
    {
        if (_wroteConf) { conf.Write(root, _oldConf); _wroteConf = false; }
    }
}
