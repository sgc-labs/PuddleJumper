// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// What a Snowflake proxy's folder says about who may do what (from tools\Snowflake-Setup.ps1), as security descriptor text.
/// </summary>
public static partial class SnowflakeLayoutRights
{
    private const string ReadRights = "0x1200a9", ChangeRights = "0x1301bf";

    /// <summary>
    /// Security descriptor for the proxy's folder. Administrators and SYSTEM get full control; the service and the user who set up sharing
    /// (<paramref name="userSid"/>) can only read. It is protected, so nothing is inherited. With no such account (null: a set-up by the
    /// setup program that found no person to name), nobody else is named, and no group ever is.
    /// </summary>
    public static string RootSddl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;{ReadRights};;;{serviceSid}){Reader("OICI", userSid)}";
    }

    /// <summary>
    /// The one person's account that a folder's permissions name (<see cref="RootSddl"/>), or null when they name none or several.
    /// </summary>
    public static string? ReaderIn(byte[] descriptor)
    {
        RawAcl? rules = new RawSecurityDescriptor(descriptor, 0).DiscretionaryAcl;
        List<string> people = [.. (rules?.Cast<GenericAce>() ?? []).OfType<CommonAce>().Where(a => a.AceType == AceType.AccessAllowed).Select(a => a.SecurityIdentifier.Value)
            .Where(AppPeerRule.HasUserSidShape).Distinct(StringComparer.Ordinal)];
        return people is [string one] ? one : null;
    }

    /// <summary>The one person's read rule, or nothing when there is no such person.</summary>
    private static string Reader(string flags, string? userSid) => userSid is null ? string.Empty : $"(A;{flags};{ReadRights};;;{ServiceSddl.Trustee(userSid)})";

    /// <summary>
    /// The permissions a file in the proxy's folder has from it (<see cref="RootSddl"/>), for a file that was there before the folder's
    /// were changed.
    /// </summary>
    public static string RootFileDacl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"D:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;{ReadRights};;;{serviceSid}){Reader("ID", userSid)}";
    }

    /// <summary>
    /// SDDL for the data folder. The service writes its totals and log there, and the user who set up sharing (<paramref name="userSid"/>)
    /// may read them for the support record. The folder's owner may only read its permissions. No other account may read it: a reader can
    /// hold a file open so the service cannot read its totals or write its log. The service may set permissions on the files inside, not on
    /// the folder, so it can give each new crash record its own list. Windows refuses that when new files inherit the owner's limit and the
    /// service has no such right from the folder.
    /// </summary>
    public static string DataSddl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;{ChangeRights};;;{serviceSid})(A;OIIO;WD;;;{serviceSid}){Reader("OICI", userSid)}(A;OICI;RC;;;OW)";
    }

    /// <summary>
    /// The permissions a file in the data folder has from it (<see cref="DataSddl"/>), for a file that was there before the folder's were
    /// changed.
    /// </summary>
    public static string DataFileDacl(string serviceSid, string? userSid)
    {
        RequireServiceSid(serviceSid);
        return $"D:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;{ChangeRights};;;{serviceSid})(A;ID;WD;;;{serviceSid}){Reader("ID", userSid)}(A;ID;RC;;;OW)";
    }

    /// <summary>
    /// SDDL for the key with the numbers every account may see (<see cref="SharedNumbers"/>). Every account can read it; the service can
    /// also set values in it, but not delete it, change its rights or make keys. Nothing is inherited from the service's key.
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

/// <summary>Picks the port a new proxy's status page listens on (127.0.0.1 only).</summary>
public static class SnowflakePorts
{
    /// <summary>The lowest and highest port picked: above the well-known ports and below Windows' outgoing range (49152 and up).</summary>
    public const int Lowest = 10000, Highest = 40000;

    /// <summary>Ports tor's usual setups use: never picked, so a proxy never takes one a relay or a browser expects.</summary>
    public static readonly IReadOnlyList<int> TorPorts = [9001, 9030, 9040, 9050, 9051, 9150, 9151];

    /// <summary>
    /// Picks a port from 10000 to 40000 that nothing listens on and Windows has not reserved: random ones first, then every port once from
    /// a random start.
    /// </summary>
    /// <param name="taken">Ports in use, or set to be used by a tor relay or another proxy.</param>
    /// <param name="excluded">Port ranges Windows reserves (Hyper-V, WinNAT), inclusive.</param>
    /// <param name="random">Returns a number from 0 up to but not including its argument. Defaults to a cryptographic source.</param>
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
