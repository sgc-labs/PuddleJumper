// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>What an Application event log source of a given name is.</summary>
public enum EventSourceKind
{
    None,

    /// <summary>A Snowflake setup made it: it carries the setup's own mark (SgcKind=snowflake).</summary>
    Own,

    /// <summary>Another program's, or one that Windows' own eventcreate.exe made: never touched.</summary>
    Other,
}

/// <summary>The sources of the Application event log.</summary>
public interface IEventSources
{
    EventSourceKind KindOf(string name);

    /// <summary>Marks the source as a Snowflake setup's before anything else is written to it.</summary>
    void Create(string name);

    /// <summary>False when it is not there or not ours.</summary>
    bool RemoveOwn(string name);
}

/// <summary>
/// The record, on a service's own registry key, that Puddle Jumper made the service. Chappa'ai makes a service of the same name, so one
/// whose folder is gone is told apart by this alone. Windows deletes it with the service, and only administrators and the system can write
/// it, as they alone can change the service.
/// </summary>
public interface IServiceRecords
{
    /// <exception cref="InvalidOperationException">It could not be written.</exception>
    void Write(string service);

    /// <summary>False when the key does not carry the record, or cannot be read.</summary>
    bool ProvesPuddleJumper(string service);

    /// <summary>True when the record says something else: another app claims the service, whatever its folder says.</summary>
    bool NamesAnother(string service);
}

/// <summary>The proxy's folder on disk.</summary>
public interface IProxyFiles
{
    bool Exists(string root);

    /// <summary>Why the folder the proxy's folder goes in is not safe (or does not exist), or null.</summary>
    string? ParentProblem(string root);

    /// <summary>True for an empty folder that other accounts can change, which <see cref="Create"/> replaces.</summary>
    bool LeftEmptyByAnother(string root);

    /// <summary>
    /// Creates the proxy folder with its permissions set at creation, its data folder and the given files. None of them may already exist.
    /// </summary>
    /// <param name="userSid">The account that runs setup. Besides the service, administrators and the system, only it may read the
    /// folders.</param>
    /// <param name="files">File name to content.</param>
    void Create(string root, string serviceSid, string? userSid, IReadOnlyDictionary<string, byte[]> files);

    /// <summary>
    /// Gives an existing proxy folder, its data folder and the files that inherit from them the permissions <see cref="Create"/> sets. A
    /// file with permissions of its own (the crash records) keeps them.
    /// </summary>
    /// <param name="changed">Called for each one whose permissions were others.</param>
    void ProtectFolders(string root, string serviceSid, string? userSid, Action? changed = null);

    /// <summary>
    /// The one person's account that the folder's permissions name; null when they name none or several. Asked only of a folder of ours.
    /// </summary>
    /// <exception cref="IOException">They could not be read: whom they name is not known.</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    string? ReaderOf(string root);

    /// <summary>Why this folder is not one that may be acted on (not admin-only, a link anywhere in it), or null.</summary>
    string? FolderProblem(string root);

    /// <summary>Null when there is no marker, or it is over 4 KB.</summary>
    /// <exception cref="IOException">Another program holds it just now, or Windows refuses to open it (<see cref="KeptSharing.IsHeld"/>).
    /// Read as none, what a folder of ours keeps would be lost.</exception>
    string? ReadMarker(string root);

    /// <exception cref="ElevatedRefusal">Another program holds it just now: worth another try.</exception>
    sealed string? CheckedMarker(string root)
    {
        try { return ReadMarker(root); }
        catch (IOException e) when (KeptSharing.IsHeld(e)) { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
    }

    /// <summary>As a setup cut short before its marker leaves it. False for a link, and for what cannot be read.</summary>
    bool IsEmpty(string root) => false;

    /// <summary>
    /// True when the folder's making was cut short or its program has never run: the <c>data</c> folder, which is made last, is missing or
    /// holds nothing but the person's stop. There is nothing in it to lose but the settings. Asked only of a folder already found safe.
    /// </summary>
    bool IsUnfinished(string root) => false;

    /// <summary>
    /// Whether the data folder holds something the sharing program does not leave there, where a start or our look at it depends on it.
    /// False for what cannot be told just now.
    /// </summary>
    bool BlocksAStart(string root) => false;

    /// <summary>
    /// Deletes the folder and all in it, links as links, retrying a while: the proxy lets go of its files a moment after it stops. A file
    /// that stays does not keep the others, and fails the call. The marker goes last, so a removal cut short leaves either the marker or an
    /// empty folder.
    /// </summary>
    Task RemoveAsync(string root, CancellationToken cancel);

    /// <summary>Whether the folder the proxy's folder goes in (<c>ProgramData\SGC Labs</c>) exists.</summary>
    bool ParentExists(string root);

    /// <summary>True when others can change that folder and every folder above it is as it should be: deleting it is what helps.</summary>
    bool ParentAloneIsUnsafe(string root);

    /// <summary>
    /// Removes the parent of <paramref name="root"/> when it is empty, so a failed setup or a removal leaves the PC as it was found. Never
    /// a link, or a folder others can change.
    /// </summary>
    bool RemoveEmptyParent(string root);
}

/// <summary>What a setup asks of the PC beyond services and files.</summary>
public interface IProxyRuntime
{
    IReadOnlyCollection<int> ListeningPorts();

    IReadOnlyList<(int From, int To)> ReservedPorts();

    /// <summary>
    /// Waits until the service's own process answers on its status page. Empty when it does, else the last problem in a sentence.
    /// </summary>
    Task<string> WaitUpAsync(string service, int port, TimeSpan limit, CancellationToken cancel);

    /// <summary>
    /// Waits until the service's own process says it holds this speed limit, 0 for none. False when it does not in time: it is not running,
    /// holds another, or is a program from before the limit was its own.
    /// </summary>
    Task<bool> ReportsRateAsync(string service, int port, int mbit, TimeSpan limit, CancellationToken cancel);
}

public interface ISnowflakeExeSource
{
    /// <summary>The program's bytes, read once from a place only administrators can change; throws when it cannot be used.</summary>
    byte[] Read();
}

/// <summary>A speed limit on one program: the most it may send.</summary>
public sealed record SpeedLimit(string ExePath, long BitsPerSecond);

/// <summary>Windows QoS policies made on this PC, by name.</summary>
public interface ISpeedLimits
{
    SpeedLimit? Find(string name);

    /// <summary>Fails when one of this name exists.</summary>
    void Create(string name, string exePath, long bitsPerSecond);

    void SetRate(string name, long bitsPerSecond);

    void Remove(string name);
}

/// <summary>
/// Windows Firewall rules, by name, that stop a program sending anything to the home network
/// (<see cref="SnowflakeProxy.HomeNetworkAddresses"/>).
/// </summary>
public interface IHomeNetworkBlocks
{
    /// <summary>The program the rule is for, empty for a rule for every program; null when there is none.</summary>
    string? Find(string name);

    /// <summary>Fails when one of this name exists.</summary>
    void Create(string name, string exePath);

    /// <summary>Removes every rule of this name.</summary>
    void Remove(string name);
}
