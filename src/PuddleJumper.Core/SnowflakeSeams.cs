// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>What an Application event log source of a given name is.</summary>
public enum EventSourceKind
{
    /// <summary>There is none.</summary>
    None,

    /// <summary>One a Snowflake setup made: it carries Chappa'ai's own mark.</summary>
    Own,

    /// <summary>Another program's, or one Windows' own eventcreate.exe made: never touched.</summary>
    Other,
}

/// <summary>The Application event log sources, so the setup can be tested without touching the registry.</summary>
public interface IEventSources
{
    /// <summary>What the source of this name is.</summary>
    EventSourceKind KindOf(string name);

    /// <summary>Makes the source, marked as a Snowflake setup's, before anything else is written to it.</summary>
    void Create(string name);

    /// <summary>Removes the source only when it is <see cref="EventSourceKind.Own"/>; false when it is not there or not ours.</summary>
    bool RemoveOwn(string name);
}

/// <summary>The proxy's folder on disk, so the setup can be tested without touching ProgramData.</summary>
public interface IProxyFiles
{
    /// <summary>True when anything exists at this path.</summary>
    bool Exists(string root);

    /// <summary>Why the folder the proxy's folder goes in is not safe (or does not exist), or null.</summary>
    string? ParentProblem(string root);

    /// <summary>True when the proxy's folder is there but is an empty one that other accounts can change, which <see cref="Create"/> replaces.</summary>
    bool LeftEmptyByAnother(string root);

    /// <summary>Makes the proxy's folder with its permissions set at creation, its data folder, and these files (name to content), none of them an existing one.</summary>
    /// <param name="root">The folder to make.</param>
    /// <param name="serviceSid">The service's own identity.</param>
    /// <param name="userSid">The account that sets sharing up, the only one besides the service, administrators and the system that may read the folders.</param>
    /// <param name="files">Name to content.</param>
    void Create(string root, string serviceSid, string userSid, IReadOnlyDictionary<string, byte[]> files);

    /// <summary>
    /// Gives the folder of a proxy set up earlier and its data folder, and the files in them that take their permissions from them, the permissions
    /// <see cref="Create"/> gives them now. A file with permissions of its own (the crash records) keeps them.
    /// </summary>
    void ProtectFolders(string root, string serviceSid, string userSid);

    /// <summary>Why this folder is not one that may be acted on (not admin-only, a link anywhere in it), or null.</summary>
    string? FolderProblem(string root);

    /// <summary>The marker's text, or null when there is none (or it is over 4 KB).</summary>
    string? ReadMarker(string root);

    /// <summary>
    /// True when the folder holds nothing but what a setup puts in it other than the marker (the program, the settings file, the country lists and the data
    /// folder, none of them a link), so a setup or a removal cut short, which can leave it with no marker, can be finished by a removal. A marker file that is
    /// there counts against it: this is asked only when no marker could be read, and one that is there but unreadable never makes a folder ours. False by default.
    /// </summary>
    bool HoldsOnlyOurFiles(string root) => false;

    /// <summary>Deletes the folder and all in it, links as links, retrying a while: the proxy lets go of its files a moment after it stops.</summary>
    Task RemoveAsync(string root, CancellationToken cancel);

    /// <summary>True when the folder the proxy's folder goes in (<c>ProgramData\SGC Labs</c>) exists now.</summary>
    bool ParentExists(string root);

    /// <summary>True when that folder is there, others can change it, and every folder above it is as it should be: deleting it is what helps.</summary>
    bool ParentAloneIsUnsafe(string root);

    /// <summary>
    /// Removes the folder the proxy's folder goes in when it is empty (so a setup that made it, and failed, or a removal, leaves the PC as it
    /// was found), and only then: never anything inside it, never a link, never a folder others can change. True when it was removed.
    /// </summary>
    bool RemoveEmptyParent(string root);
}

/// <summary>What a setup asks of the PC beyond services and files.</summary>
public interface IProxyRuntime
{
    /// <summary>Every TCP port something listens on now.</summary>
    IReadOnlyCollection<int> ListeningPorts();

    /// <summary>The port ranges Windows keeps for itself.</summary>
    IReadOnlyList<(int From, int To)> ReservedPorts();

    /// <summary>Waits until the service's own process answers on its status page; the empty string when it does, otherwise the last problem in a plain sentence.</summary>
    Task<string> WaitUpAsync(string service, int port, TimeSpan limit, CancellationToken cancel);
}

/// <summary>Where the proxy's program comes from.</summary>
public interface ISnowflakeExeSource
{
    /// <summary>The program's bytes, read once from a place only administrators can change; throws when it cannot be used.</summary>
    byte[] Read();
}

/// <summary>A speed limit on a program: the program it is for, and the most it may send, in bits a second.</summary>
/// <param name="ExePath">The program the limit applies to.</param>
/// <param name="BitsPerSecond">The most it may send.</param>
public sealed record SpeedLimit(string ExePath, long BitsPerSecond);

/// <summary>The PC's speed limits (Windows QoS policies made on this PC), by name.</summary>
public interface ISpeedLimits
{
    /// <summary>The limit of this name made on this PC, or null when there is none.</summary>
    SpeedLimit? Find(string name);

    /// <summary>Makes a limit; fails when one of this name exists.</summary>
    void Create(string name, string exePath, long bitsPerSecond);

    /// <summary>Changes the most a limit allows.</summary>
    void SetRate(string name, long bitsPerSecond);

    /// <summary>Removes the limit of this name made on this PC.</summary>
    void Remove(string name);
}

/// <summary>
/// The PC's home network blocks: Windows Firewall rules, made on this PC, that stop one program sending anything to the home network
/// (<see cref="SnowflakeProxy.HomeNetworkAddresses"/>), by name.
/// </summary>
public interface IHomeNetworkBlocks
{
    /// <summary>The program the rule of this name is for (empty for a rule for every program), or null when there is none.</summary>
    string? Find(string name);

    /// <summary>Makes a rule of this name for this program; fails when one of this name exists.</summary>
    void Create(string name, string exePath);

    /// <summary>Removes every rule of this name.</summary>
    void Remove(string name);
}
