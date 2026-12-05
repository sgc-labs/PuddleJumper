// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The logs the fake proxy and helper keep, and their deletion (issue sgc-labs/Chappaai#202).</summary>
internal sealed partial class FakePc : IKeptLogs
{
    /// <summary>The proxy's log files are deleted when asked unless this is set; then deleting them fails with an <see cref="IOException"/>.</summary>
    public bool ProxyLogsStuck { get; set; }

    /// <summary>The support log cannot be deleted (a helper has it open).</summary>
    public bool SupportLogStuck { get; set; }

    public Task DeleteProxyLogsAsync(string root, CancellationToken cancel)
    {
        Log.Add("logs delete proxy");
        return ProxyLogsStuck ? Task.FromException(new IOException("in use")) : Task.CompletedTask;
    }

    public void DeleteSupportLog()
    {
        Log.Add("logs delete support");
        if (SupportLogStuck) { throw new IOException("in use"); }
    }
}
