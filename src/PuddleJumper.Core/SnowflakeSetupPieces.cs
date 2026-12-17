// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>What a Snowflake proxy's folder says about who may do what (from tools\Snowflake-Setup.ps1), as security descriptor text.</summary>
public static partial class SnowflakeLayoutRights
{
    private const string ReadRights = "0x1200a9", ChangeRights = "0x1301bf";

    /// <summary>
    /// The proxy's folder: Administrators and SYSTEM full control; the service and the person who set sharing up (<paramref name="userSid"/>) read only.
    /// Protected (nothing inherited). No other account may read it.
    /// </summary>
    public static string RootSddl(string serviceSid, string userSid)
    {
        RequireServiceSid(serviceSid);
        return $"O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;{ReadRights};;;{serviceSid})(A;OICI;{ReadRights};;;{ServiceSddl.Trustee(userSid)})";
    }

    /// <summary>The permissions a file in the proxy's folder has from it (<see cref="RootSddl"/>), for a file that was there before the folder's were changed.</summary>
    public static string RootFileDacl(string serviceSid, string userSid)
    {
        RequireServiceSid(serviceSid);
        return $"D:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;{ReadRights};;;{serviceSid})(A;ID;{ReadRights};;;{ServiceSddl.Trustee(userSid)})";
    }

    /// <summary>
    /// Its data folder: the service writes its totals and log there, the person who set sharing up (<paramref name="userSid"/>) may read them for the support
    /// record, and the folder's owner may only read its permissions. No other account may read it: whoever may read a file may also hold it open so that no
    /// one else can, which would stop the service reading its totals or writing its log. The service may also set the permissions of the files there, not of
    /// the folder: it gives its crash records a list of their own as it makes them, and Windows refuses that (issue #193) when the owner's limit above is
    /// inherited by new files and the maker has no such right from the folder.
    /// </summary>
    public static string DataSddl(string serviceSid, string userSid)
    {
        RequireServiceSid(serviceSid);
        return $"O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;{ChangeRights};;;{serviceSid})(A;OIIO;WD;;;{serviceSid})(A;OICI;{ReadRights};;;{ServiceSddl.Trustee(userSid)})(A;OICI;RC;;;OW)";
    }

    /// <summary>The permissions a file in the data folder has from it (<see cref="DataSddl"/>), for a file that was there before the folder's were changed.</summary>
    public static string DataFileDacl(string serviceSid, string userSid)
    {
        RequireServiceSid(serviceSid);
        return $"D:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;{ChangeRights};;;{serviceSid})(A;ID;WD;;;{serviceSid})(A;ID;{ReadRights};;;{ServiceSddl.Trustee(userSid)})(A;ID;RC;;;OW)";
    }

    private static void RequireServiceSid(string serviceSid)
    {
        ArgumentNullException.ThrowIfNull(serviceSid);
        if (!ServiceSid().IsMatch(serviceSid)) { throw new ArgumentException($"Not a service SID: '{serviceSid}'.", nameof(serviceSid)); }
    }

    [GeneratedRegex(@"^S-1-5-80(-[0-9]+){5}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceSid();
}

/// <summary>Picks the port a new proxy's status page listens on (127.0.0.1 only).</summary>
public static class SnowflakePorts
{
    /// <summary>The lowest and highest port picked: above the well-known ports and below Windows' outgoing range (49152 and up).</summary>
    public const int Lowest = 10000, Highest = 40000;

    /// <summary>Ports tor's usual setups use: never picked, so a proxy never takes one a relay or a browser expects.</summary>
    public static readonly IReadOnlyList<int> TorPorts = [9001, 9030, 9040, 9050, 9051, 9150, 9151];

    /// <summary>A port nothing listens on and Windows has not reserved. Random tries first, then every port once from a random start, so a crowded range still finds the last free one.</summary>
    /// <param name="taken">Ports in use, or that a tor relay or another proxy is set to use.</param>
    /// <param name="excluded">Port ranges Windows keeps for itself (Hyper-V, WinNAT), each inclusive.</param>
    /// <param name="random">A random whole number from 0 up to but not including its argument; the default is cryptographic.</param>
    /// <exception cref="InvalidOperationException">No port from 10000 to 40000 is free.</exception>
    public static int Pick(IEnumerable<int> taken, IEnumerable<(int From, int To)> excluded, Func<int, int>? random = null)
    {
        ArgumentNullException.ThrowIfNull(taken);
        ArgumentNullException.ThrowIfNull(excluded);
        random ??= RandomNumberGenerator.GetInt32;
        HashSet<int> used = [.. taken, .. TorPorts];
        (int From, int To)[] reserved = [.. excluded];
        bool Free(int p) => !used.Contains(p) && !reserved.Any(r => p >= r.From && p <= r.To);
        int span = Highest - Lowest + 1;
        for (int i = 0; i < 64; i++)
        {
            int p = Lowest + random(span);
            if (Free(p)) { return p; }
        }
        int start = random(span);
        for (int i = 0; i < span; i++)
        {
            int p = Lowest + ((start + i) % span);
            if (Free(p)) { return p; }
        }
        throw new InvalidOperationException($"No free port was found from {Lowest} to {Highest}.");
    }
}
