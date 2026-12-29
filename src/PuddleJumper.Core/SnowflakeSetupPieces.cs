// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>Who may do what in a Snowflake proxy's folder, as security descriptor text.</summary>
public static partial class SnowflakeLayoutRights
{
    private const string ReadRights = "0x1200a9", ChangeRights = "0x1301bf";

    /// <summary>
    /// Administrators and SYSTEM have full control; the service and the one account named can only read. Nothing is inherited from above.
    /// With <paramref name="userSid"/> null nobody else is named, and no other group ever is.
    /// </summary>
    public static string RootSddl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;{ReadRights};;;{serviceSid}){Reader("OICI", userSid)}";
    }

    /// <summary>The one person's account that a folder's permissions name, or null when they name none or several.</summary>
    public static string? ReaderIn(byte[] descriptor)
    {
        RawAcl? rules = new RawSecurityDescriptor(descriptor, 0).DiscretionaryAcl;
        List<string> people = [.. (rules?.Cast<GenericAce>() ?? []).OfType<CommonAce>().Where(a => a.AceType == AceType.AccessAllowed).Select(a => a.SecurityIdentifier.Value)
            .Where(AppPeerRule.HasUserSidShape).Distinct(StringComparer.Ordinal)];
        return people is [string one] ? one : null;
    }

    private static string Reader(string flags, string? userSid) => userSid is null ? string.Empty : $"(A;{flags};{ReadRights};;;{ServiceSddl.Trustee(userSid)})";

    /// <summary>
    /// What a file has from the folder (<see cref="RootSddl"/>), for one that was there before the folder's permissions were changed.
    /// </summary>
    public static string RootFileDacl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"D:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;{ReadRights};;;{serviceSid}){Reader("ID", userSid)}";
    }

    /// <summary>
    /// The service writes its totals and log here, and the one account named may read them for the support record. No other account may
    /// read it: a reader can hold a file open so the service cannot read its totals or write its log. The folder's owner may only read its
    /// permissions. The service may set permissions on the files inside, not on the folder, so that it can give each new crash record its
    /// own; Windows refuses that when new files inherit the owner's limit and the service has no such right from the folder.
    /// </summary>
    public static string DataSddl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;{ChangeRights};;;{serviceSid})(A;OIIO;WD;;;{serviceSid}){Reader("OICI", userSid)}(A;OICI;RC;;;OW)";
    }

    /// <summary>
    /// What a file has from the folder (<see cref="DataSddl"/>), for one that was there before the folder's permissions were changed.
    /// </summary>
    public static string DataFileDacl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"D:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;{ChangeRights};;;{serviceSid})(A;ID;WD;;;{serviceSid}){Reader("ID", userSid)}(A;ID;RC;;;OW)";
    }

    /// <summary>
    /// For the key with <see cref="SharedNumbers"/>. Every account can read it; the service can also set values in it, but not delete it,
    /// change its rights or make keys. Nothing is inherited from the service's key.
    /// </summary>
    public static string NumbersKeySddl(string serviceSid)
    {
        RequireServiceSid(serviceSid);
        return $"O:BAD:P(A;;KA;;;BA)(A;;KA;;;SY)(A;;KR;;;BU)(A;;0x2;;;{serviceSid})";   // 0x2: KEY_SET_VALUE
    }

    private static void RequireServiceSid(string serviceSid)
    {
        ArgumentNullException.ThrowIfNull(serviceSid);
        if (!ServiceSid().IsMatch(serviceSid)) { throw new ArgumentException($"Not a service SID: '{serviceSid}'.", nameof(serviceSid)); }
    }

    [GeneratedRegex(@"^S-1-5-80(-[0-9]+){5}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceSid();
}

/// <summary>The port of a new proxy's status page, on 127.0.0.1 only.</summary>
public static class SnowflakePorts
{
    /// <summary>Above the well-known ports and below Windows' outgoing range (49152 and up).</summary>
    public const int Lowest = 10000, Highest = 40000;

    /// <summary>What tor's usual setups use: a proxy never takes one that a relay or a browser expects.</summary>
    public static readonly IReadOnlyList<int> TorPorts = [9001, 9030, 9040, 9050, 9051, 9150, 9151];

    /// <summary>Tries random ports first, then every port once from a random start.</summary>
    /// <param name="taken">Ports in use, or set to be used by a tor relay or another proxy.</param>
    /// <param name="excluded">Port ranges Windows reserves (Hyper-V, WinNAT), inclusive.</param>
    /// <param name="random">Gives a number below its argument. By default from a cryptographic source.</param>
    /// <exception cref="InvalidOperationException">No port in the range is free.</exception>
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
