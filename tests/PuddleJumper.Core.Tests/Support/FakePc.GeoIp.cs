// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>The country lists in the fake proxy's folder, and a source of lists.</summary>
internal sealed partial class FakePc : IProxyLists, IGeoIpSource
{
    /// <summary>The nth write of a list (counting from 1) fails, after the ones before it were made; 0 for none.</summary>
    public int FailListWriteNumber { get; set; }

    public int ListWrites { get; private set; }

    /// <summary>The lists a source gives; null for none.</summary>
    public GeoIpFiles? Offered { get; set; }

    /// <summary>A source that has something it cannot use: it throws this.</summary>
    public Exception? SourceThrows { get; set; }

    public int Fetches { get; private set; }

    /// <summary>Done while the lists are fetched: what the person may do in the meantime.</summary>
    public Action? WhileFetching { get; set; }

    public byte[]? Read(string root, string name) => Folder is not null && FolderRoot == root && Folder.TryGetValue(name, out byte[]? bytes) ? bytes : null;

    public byte[]? ReadHead(string root, string name, int count) => Read(root, name) is { } all ? all[..Math.Min(count, all.Length)] : null;

    public void Write(string root, string name, byte[] bytes)
    {
        ListWrites++;
        Log.Add("list write " + name);
        if (ListWrites == FailListWriteNumber) { throw new IOException("disk full"); }
        Folder![name] = bytes;
    }

    public void Delete(string root, string name)
    {
        Log.Add("list delete " + name);
        _ = Folder?.Remove(name);
    }

    public Task<GeoIpFiles?> FetchAsync(CancellationToken cancel)
    {
        Fetches++;
        Log.Add("lists fetch");
        WhileFetching?.Invoke();
        return SourceThrows is { } e ? throw e : Task.FromResult(Offered);
    }

    /// <summary>The conf as the proxy reads it now.</summary>
    public SnowflakeSettings Settings()
    {
        Assert.True(SnowflakeConf.TryParse(Encoding.ASCII.GetString(Folder![SnowflakeLayout.ConfName]), out SnowflakeSettings? s, out string why), why);
        return s!;
    }
}
