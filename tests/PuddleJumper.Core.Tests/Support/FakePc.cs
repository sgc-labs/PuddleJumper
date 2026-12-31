// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// A PC that is not one: a service manager, event log sources, a proxy folder and a proxy that answers, all in memory, each
/// recording what was asked of it, so an operation is tested without touching the real service list, registry or ProgramData.
/// </summary>
internal sealed partial class FakePc : IServiceManager, IEventSources, IProxyFiles, IProxyRuntime, ISnowflakeExeSource, IProxyConf, IProxyStatus, IPcInventory, ISpeedLimits
{
    public const string ServiceSid = "S-1-5-80-479894517-3654858346-22865776-1590330958-3035178595";   // SgcSnowflake's, as Windows names it (sc showsid SgcSnowflake)
    public const string UserSid = "S-1-5-21-1000000000-2000000000-3000000000-1001";
    public const string Original = "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)";

    public static readonly byte[] ExeBytes = Encoding.ASCII.GetBytes("pretend this is the proxy");

    /// <summary>What a removal is given: nothing.</summary>
    public static Dictionary<string, System.Text.Json.JsonElement> NoArguments => [];

    public static string ExeSha => SnowflakeLayout.Sha256(ExeBytes);

    /// <summary>Everything asked of the PC, in order, as short words.</summary>
    public ActionLog Log { get; } = [];

    // ---- the service manager
    public string? ServiceState { get; set; }

    public string Sddl { get; set; } = Original;

    /// <summary>Windows says the service's rules were set and does not keep them.</summary>
    public bool SdSetNotKept { get; set; }

    /// <summary>The service's rules are set once, and from then on Windows neither shows nor changes them.</summary>
    public bool RulesLockOnceSet { get; set; }

    private bool _rulesLocked;

    /// <summary>When set, the service's rules become these once they have been shown this many times (someone else changes them in between).</summary>
    public (int Shows, string Sddl)? SddlAfterShows { get; set; }

    public string? ImagePath { get; set; }

    public string StartType { get; set; } = "demand";

    /// <summary>An sc.exe command (its first word) that fails when asked; null for none.</summary>
    public string? FailCommand { get; set; }

    /// <summary>When set, deleting the service ends with this sc.exe exit code and the service stays as it was (1072: marked for deletion).</summary>
    public int? DeleteExitCode { get; set; }

    /// <summary>When above 0, a stopping service is asked about this many times before it has stopped (it shows STOP_PENDING until then).</summary>
    public int StopTakesQueries { get; set; }

    /// <summary>A start that is cut short after Windows has already started the service (the run was stopped while sc.exe ran): it throws this.</summary>
    public Exception? StartThrowsAfterStarting { get; set; }

    private int _stopQueriesLeft;

    /// <summary>The service is stopping, as if a stop had been sent from elsewhere, and has stopped after <paramref name="queries"/> questions.</summary>
    public void StoppingElsewhere(int queries) => Settling("STOP_PENDING", queries, "STOPPED");

    private string _settlesTo = "STOPPED";

    /// <summary>The service is in <paramref name="pending"/>, as if it were changed from elsewhere, and is <paramref name="end"/> after <paramref name="queries"/> questions (never, with 0).</summary>
    public void Settling(string pending, int queries, string end) => (ServiceState, _stopQueriesLeft, _settlesTo) = (pending, queries, end);

    // ---- event log sources
    public EventSourceKind Source { get; set; }

    // ---- the folder
    public string? FolderRoot { get; set; }

    public Dictionary<string, byte[]>? Folder { get; set; }

    public string? FolderOwnerSid { get; set; }

    public string? Parent { get; set; }

    public bool ThrowOnCreateFolder { get; set; }

    public bool FailRemoveFolder { get; set; }

    /// <summary>Another program holds the file of the totals, in the data folder, so the folder cannot go whole.</summary>
    public bool TotalsFileHeld { get; set; }

    /// <summary>For each time the folder was to be deleted, whether what is kept of it was saved beside it by then.</summary>
    public List<bool> SavedAtEachRemoval { get; } = [];

    /// <summary>The folder above the proxy's (ProgramData\SGC Labs) is there; a setup that finds it missing makes it (see <see cref="Create(string, string, string, IReadOnlyDictionary{string, byte[]})"/>).</summary>
    public bool ParentFolderExists { get; set; } = true;

    /// <summary>Something else lives in the folder above the proxy's, so it is never removed.</summary>
    public bool ParentHoldsOtherThings { get; set; }

    public int Pid { get; set; } = 4321;

    /// <summary>The SHA-256 of the settings file the proxy last took (what its status page shows).</summary>
    public string TookSha { get; private set; } = string.Empty;

    public long TookCapKB { get; private set; }

    /// <summary>The speed limit of the settings the proxy last took.</summary>
    public int TookRateMbit { get; private set; }

    /// <summary>A program that says nothing of a speed limit on its page, as one from before the limit was its own.</summary>
    public bool SaysNoRate { get; set; }

    /// <summary>How long the program takes to show a new speed limit.</summary>
    public TimeSpan RateShowsAfter { get; set; }

    /// <summary>A proxy that ignores a request to read its settings again.</summary>
    public bool IgnoreReload { get; set; }

    /// <summary>A proxy whose process is replaced when asked to read its settings again.</summary>
    public bool RestartOnReload { get; set; }

    public bool ConfWriteFails { get; set; }

    /// <summary>The settings file cannot be written whole again.</summary>
    public bool ConfRestoreFails { get; set; }

    /// <summary>A source whose making is cut short: it is marked, then the write fails.</summary>
    public bool SourceCreateFails { get; set; }

    public string? FolderUnsafe { get; set; }

    // ---- the proxy
    public HashSet<int> Listening { get; } = [];

    public List<(int From, int To)> Reserved { get; } = [];

    public string Answer { get; set; } = string.Empty;

    public bool ExeUnreadable { get; set; }

    /// <summary>What real sc.exe prints for a service that is not there (its words; the number is what the checks read).</summary>
    private const string NoSuchService = "The specified service does not exist as an installed service.\r\n\r\n";

    private const string OpenFailed = "[SC] OpenService FAILED 1060:\r\n\r\n" + NoSuchService;

    /// <summary>With <see cref="DeleteExitCode"/>: what sc.exe prints instead of its own failure text (an empty string for one that was ended early).</summary>
    public string? DeleteOutput { get; set; }

    /// <summary>When set, Windows refuses to say anything about the service, with this error (5: access denied).</summary>
    public int? QueryRefused { get; set; }

    /// <summary>What Windows says of its firewall's service, or null for none; a test stops it.</summary>
    public ServiceStatus? FirewallService { get; set; } = new(4, 900);

    /// <summary>Windows' error number when it does not tell of the firewall's service.</summary>
    public int? FirewallQueryRefused { get; set; }

    public ServiceStatus? Status(string name)
    {
        if (name == "MpsSvc") { return FirewallQueryRefused is { } error ? throw new Win32Exception(error) : FirewallService; }
        Log.Add("service status");
        if (QueryRefused is { } refused) { throw new Win32Exception(refused); }
        if (_unseen != 0 && --_unseen == 0) { ServiceState = _becomes; }
        if (_stopQueriesLeft != 0 && ServiceState is { } s && s.EndsWith("_PENDING", StringComparison.Ordinal) && --_stopQueriesLeft == 0) { ServiceState = _settlesTo; }   // a change that was sent finishes after the set number of questions
        if (_pauseQueriesLeft != 0 && ServiceState == "RUNNING" && --_pauseQueriesLeft == 0) { ServiceState = "PAUSED"; }   // a program that read the stop file shows as paused a moment after its start
        return ServiceState is null ? null : new ServiceStatus(Code(ServiceState), ServiceState is "STOPPED" ? 0 : Pid) { InSystemProcess = InSystemProcess };
    }

    /// <summary>The service has an identity of its own. Set-up gives it one after making it; a service Windows puts back has none.</summary>
    public bool HasIdentity { get; set; } = true;

    public ServiceConfig? Config(string name)
    {
        Log.Add("service config");
        if (QueryRefused is { } refused) { throw new Win32Exception(refused); }
        return ServiceState is null ? null : new ServiceConfig(ImagePath ?? string.Empty, StartCode(), StartType == "delayed-auto")
        {
            HasIdentity = HasIdentity,
            OwnProcess = !SharesProcess,
        };
    }

    public Task<ScResult> RunAsync(IReadOnlyList<string> args, CancellationToken cancel)
    {
        string cmd = args[0];
        Log.Add("sc " + cmd);
        if (cmd == FailCommand) { return Task.FromResult(new ScResult(5, "Access is denied.")); }
        if (_rulesLocked && cmd is ("sdshow" or "sdset")) { return Task.FromResult(new ScResult(5, "Access is denied.")); }
        switch (cmd)
        {
            case "create":
                if (ServiceState is not null) { return Task.FromResult(new ScResult(1073, "exists")); }
                ServiceState = "STOPPED";
                ImagePath = args[3];
                StartType = args[Array.IndexOf([.. args], "start=") + 1];
                HasIdentity = false;
                return Task.FromResult(new ScResult(0, "[SC] CreateService SUCCESS"));
            case "sidtype":
                HasIdentity = args[2] == "unrestricted";
                return Task.FromResult(new ScResult(0, "[SC] ChangeServiceConfig2 SUCCESS"));
            case "sdshow":
                string shown = Sddl;
                if (SddlAfterShows is { } swap)
                {
                    if (swap.Shows <= 1) { Sddl = swap.Sddl; SddlAfterShows = null; }
                    else { SddlAfterShows = (swap.Shows - 1, swap.Sddl); }
                }
                return Task.FromResult(new ScResult(0, "\r\n" + shown + "\r\n"));
            case "sdset":
                if (!SdSetNotKept) { Sddl = args[2]; }
                _rulesLocked = RulesLockOnceSet;
                return Task.FromResult(new ScResult(0, "[SC] SetServiceObjectSecurity SUCCESS"));
            case "start":
                if (ServiceState is not (null or "STOPPED")) { return Task.FromResult(new ScResult(1056, "An instance of the service is already running.")); }   // as Windows: only a stopped service starts, so a start sent while it is still stopping is lost
                if (StartType == "disabled") { return Task.FromResult(new ScResult(1058, "The service cannot be started, either because it is disabled or because it has no enabled devices associated with it.")); }
                ServiceState = StateOnStart();
                _runsFrom = SnowflakeLayout.ExeName;
                if (RefusesItsSettings()) { ServiceState = "STOPPED"; }
                TakeConf();
                if (StartThrowsAfterStarting is { } thrown) { throw thrown; }
                return Task.FromResult(new ScResult(0, "started"));
            case "control":
                Asking?.Invoke();
                if (ServiceState is not ("RUNNING" or "PAUSED")) { return Task.FromResult(new ScResult(1062, "The service has not been started.")); }
                if (!IgnoreReload) { TakeConf(); }
                if (StartsAgainOnReload is { } queries)
                {
                    StartsAgainOnReload = null;
                    Pid++;
                    Settling("START_PENDING", queries, "RUNNING");
                }
                if (RestartOnReload) { Pid++; }
                return Task.FromResult(new ScResult(0, "ok"));
            case "pause":
                if (ServiceState != "RUNNING") { return Task.FromResult(new ScResult(1062, "The service is not running.")); }
                if (!PauseNeverShows) { ServiceState = "PAUSED"; }
                return Task.FromResult(new ScResult(0, "paused"));
            case "stop":
                if (NoAnswer is { } wait)
                {
                    wait();
                    if (SaysStopped) { ServiceState = "STOPPED"; }
                    return Task.FromResult(new ScResult(-1, "sc.exe did not finish in time."));
                }
                if (_markedWhileRunning)
                {
                    ServiceState = null;   // marked for deletion: it goes as it stops
                    return Task.FromResult(new ScResult(0, "stopped"));
                }
                if (ServiceState == "START_PENDING") { return Task.FromResult(new ScResult(1061, "The service cannot accept control messages.")); }
                if (IgnoresStop)
                {
                    Settling("STOP_PENDING", 0, "STOPPED");
                    return Task.FromResult(new ScResult(0, "stopping"));
                }
                ServiceState = StopTakesQueries > 0 ? "STOP_PENDING" : "STOPPED";
                (_stopQueriesLeft, _settlesTo) = (StopTakesQueries, "STOPPED");
                if (StopTakesQueries == 0) { _runsFrom = SnowflakeLayout.ExeName; }
                if (Stopped is { } then) { Stopped = null; then(); }
                return Task.FromResult(new ScResult(0, "stopped"));
            case "delete":
                if (ServiceState is null) { return Task.FromResult(new ScResult(1060, OpenFailed)); }
                if (DeleteExitCode is { } code) { return Task.FromResult(new ScResult(code, DeleteOutput ?? $"[SC] DeleteService FAILED {code}:\r\n\r\n{(code == 1072 ? "The specified service has been marked for deletion." : "Access is denied.")}\r\n\r\n")); }
                _markedWhileRunning = StartedBeforeItsDeletion;
                ServiceState = _markedWhileRunning ? "RUNNING" : null;
                ServiceRecord = null;   // Windows deletes the service's key, and the record and rules on it, with the service
                Sddl = Original;
                return Task.FromResult(new ScResult(0, "[SC] DeleteService SUCCESS"));
            case "config":
                StartType = args[3];
                if (FailsAfterSwitchingOff && args[3] == "disabled") { return Task.FromResult(new ScResult(-1, string.Empty)); }
                if (FailsAfterStartingWithWindows && args[3] == "delayed-auto") { return Task.FromResult(new ScResult(5, "Access is denied.")); }
                return Task.FromResult(new ScResult(0, "ok"));
            default:
                return Task.FromResult(new ScResult(0, "ok"));
        }
    }

    public EventSourceKind KindOf(string name) => Source;

    public void Create(string name)
    {
        Log.Add("source create");
        Source = EventSourceKind.Own;
        if (SourceCreateFails) { throw new IOException("registry write failed"); }
    }

    /// <summary>Windows switches the service off, and sc.exe is ended before it says so.</summary>
    public bool FailsAfterSwitchingOff { get; set; }

    /// <summary>Somebody starts the service between its stop and its deletion.</summary>
    public bool StartedBeforeItsDeletion { get; set; }

    private bool _markedWhileRunning;

    public Exception? RemoveSourceFault { get; set; }

    public bool RemoveOwn(string name)
    {
        Log.Add("source remove");
        if (RemoveSourceFault is { } fault) { throw fault; }
        if (Source != EventSourceKind.Own) { return false; }
        Source = EventSourceKind.None;
        return true;
    }

    public bool Exists(string root) => FolderRoot == root;

    public string? ParentProblem(string root) => Parent;

    public bool LeftEmpty;

    public bool LeftEmptyByAnother(string root) => LeftEmpty && FolderRoot == root;

    /// <summary>The one person the folder was made readable for; null when for nobody.</summary>
    public string? FolderReaderSid { get; private set; }

    public void Create(string root, string serviceSid, string? userSid, IReadOnlyDictionary<string, byte[]> files)
    {
        Log.Add("folder create");
        (Unfinished, LeftEmpty, Blocked, StopIsAFolder) = (false, false, false, false);   // the one another account made is replaced
        if (ThrowOnCreateFolder) { throw new IOException("disk full"); }
        FolderReaderSid = userSid;
        ParentFolderExists = true;   // made if it was not there
        FolderRoot = root;
        FolderOwnerSid = serviceSid;
        Folder = new Dictionary<string, byte[]>(files, StringComparer.Ordinal);
    }

    public bool ParentExists(string root) => ParentFolderExists;

    /// <summary>Windows makes the change to start with it and then says it failed.</summary>
    public bool FailsAfterStartingWithWindows;

    /// <summary>The problem is in a folder above the one the proxy's goes in.</summary>
    public bool ProblemIsFurtherUp;

    public bool ParentAloneIsUnsafe(string root) => ParentFolderExists && Parent is not null && !ProblemIsFurtherUp;

    public bool RemoveEmptyParent(string root)
    {
        Log.Add("parent remove");
        if (!ParentFolderExists || ParentHoldsOtherThings || FolderRoot is not null) { return false; }
        ParentFolderExists = false;
        return true;
    }

    /// <summary>What <see cref="ProtectFolders"/> was last asked for, or null when it never was.</summary>
    public (string Root, string ServiceSid, string? UserSid)? FoldersProtected { get; set; }

    /// <summary>The folders let every account in, as an earlier version made them.</summary>
    public bool FoldersLetEveryoneIn { get; set; }

    public void ProtectFolders(string root, string serviceSid, string? userSid, Action? changed = null)
    {
        bool others = FoldersLetEveryoneIn || FolderReaderSid != userSid, closing = FolderReaderSid is not null && userSid is null;
        (FoldersProtected, FolderReaderSid, FoldersLetEveryoneIn) = ((root, serviceSid, userSid), userSid, false);
        if (others) { changed?.Invoke(); }
        if (ClosingFoldersFails && closing) { throw new IOException("a file is held"); }
    }

    /// <summary>One file keeps its permissions when folders that somebody could read are closed to everybody.</summary>
    public bool ClosingFoldersFails { get; set; }

    /// <summary>Windows gives an error when the folder's permissions are asked for.</summary>
    public bool FolderRulesNotRead { get; set; }

    public string? ReaderOf(string root) => FolderRulesNotRead ? throw new IOException("read failed") : Folder is not null && FolderRoot == root ? FolderReaderSid : null;

    public string? FolderProblem(string root) => FolderUnsafe;

    /// <summary>The marker file is there but cannot be trusted (over 4 KB, or others can write it), so it reads as none, as the real one does.</summary>
    public bool MarkerUnreadable { get; set; }

    public bool IsEmpty(string root) => Folder is not null && FolderRoot == root && Folder.Count == 0;

    public string? ReadMarker(string root) =>
        HeldFile == "marker" ? throw Held() : !MarkerUnreadable && Folder is not null && FolderRoot == root && Folder.TryGetValue(SnowflakeLayout.MarkerName, out byte[]? m) ? Encoding.ASCII.GetString(m) : null;

    public Task RemoveAsync(string root, CancellationToken cancel)
    {
        Log.Add("folder remove");
        SavedAtEachRemoval.Add(SavedBeside is not null);
        if (FailRemoveFolder) { throw new IOException("in use"); }
        if (TotalsFileHeld && FolderRoot == root)
        {
            // as the real one: the file that is held stays, and the marker with it, and everything else goes
            foreach (string file in Folder!.Keys.Where(k => k != SnowflakeLayout.MarkerName).ToList()) { _ = Folder.Remove(file); }
            StopContent = null;
            throw Held();
        }
        if (FolderRoot == root) { FolderRoot = null; Folder = null; StopContent = null; Totals = []; }   // the stop file is in its data folder and goes with it
        return Task.CompletedTask;
    }

    // ---- speed limits
    public Dictionary<string, SpeedLimit> Limits { get; } = [];

    public Exception? FindLimitFault { get; set; }

    public SpeedLimit? Find(string name) => FindLimitFault is { } fault ? throw fault : Limits.GetValueOrDefault(name);

    public bool FailRemoveLimit { get; set; }

    /// <summary>What taking a limit away throws when <see cref="FailRemoveLimit"/> is set.</summary>
    public Exception RemoveLimitFault { get; set; } = new InvalidOperationException("denied");

    /// <summary>Taking a limit away works but is reported as failed, and making it again fails too.</summary>
    public bool LimitIsLost { get; set; }

    public void Create(string name, string exePath, long bitsPerSecond)
    {
        Log.Add("limit-create");
        if (LimitIsLost) { throw new InvalidOperationException("cannot create"); }
        if (!Limits.TryAdd(name, new SpeedLimit(exePath, bitsPerSecond))) { throw new InvalidOperationException("exists"); }
    }

    public void SetRate(string name, long bitsPerSecond)
    {
        Log.Add("limit-set");
        Limits[name] = Limits[name] with { BitsPerSecond = bitsPerSecond };
    }

    public void Remove(string name)
    {
        Log.Add("limit-remove");
        if (FailRemoveLimit) { throw RemoveLimitFault; }
        _ = Limits.Remove(name);
        if (LimitIsLost) { throw new InvalidOperationException("lost"); }
    }

    // ---- what else is on the PC
    public List<TorService> Tors { get; } = [];

    public List<string> OtherProxies { get; } = [];

    public List<int> OtherProxyPorts { get; } = [];

    /// <summary>This PC's services cannot all be read: every look at them throws this (unless <see cref="InventoryThrowsOnly"/> names one look).</summary>
    public Exception? InventoryThrows { get; set; }

    /// <summary>When set, only this look throws <see cref="InventoryThrows"/> ("tor", "proxies" or "ports"), so a test can tell the three apart.</summary>
    public string? InventoryThrowsOnly { get; set; }

    public IReadOnlyList<TorService> TorServices() => Throws("tor") is { } e ? throw e : Tors;

    public IReadOnlyList<string> SnowflakeServices() => Throws("proxies") is { } e ? throw e : OtherProxies;

    public IReadOnlyList<int> SnowflakePorts() => Throws("ports") is { } e ? throw e : OtherProxyPorts;

    private Exception? Throws(string look) => InventoryThrowsOnly is null || InventoryThrowsOnly == look ? InventoryThrows : null;

    public IReadOnlyCollection<int> ListeningPorts() => Listening;

    public IReadOnlyList<(int From, int To)> ReservedPorts() => Reserved;

    public Task<string> WaitUpAsync(string service, int port, TimeSpan limit, CancellationToken cancel)
    {
        Log.Add("wait up");
        if (WaitedFor is { } then) { WaitedFor = null; then(); }
        return Task.FromResult(BrokenProgram is not null && ProgramInUse is { } running && running.AsSpan().SequenceEqual(BrokenProgram) ? "it did not answer" : Answer);
    }

    public Task<bool> ReportsRateAsync(string service, int port, int mbit, TimeSpan limit, CancellationToken cancel)
    {
        Log.Add("rate asked");
        Assert.InRange(limit, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));   // a run never waits for ever
        return Task.FromResult(!SaysNoRate && RateShowsAfter <= limit && ServiceState is "RUNNING" or "PAUSED" && TookRateMbit == mbit);
    }

    public byte[] Read() => ExeUnreadable ? throw new IOException("missing") : ExeBytes;

    public byte[] Read(string root) => HeldFile == "settings" ? throw Held() : Folder is not null && Folder.TryGetValue(SnowflakeLayout.ConfName, out byte[]? bytes) ? bytes : throw new FileNotFoundException("no conf");

    public void Write(string root, byte[] bytes)
    {
        Log.Add("conf write");
        ConfWriting?.Invoke();
        if (ConfWriteFails) { throw new IOException("locked"); }
        Folder![SnowflakeLayout.ConfName] = bytes;
        if (ConfWriteFailsAfter) { ConfWriteFailsAfter = false; throw new IOException("not the file that was written"); }
    }

    /// <summary>The next settings write puts the file in place and then fails at its last look.</summary>
    public bool ConfWriteFailsAfter { get; set; }

    public void Restore(string root, byte[] bytes)
    {
        Log.Add("conf restore");
        if (ConfRestoreFails) { throw new IOException("locked"); }
        Folder![SnowflakeLayout.ConfName] = bytes;
    }

    /// <summary>The process ids the proxy's status page was asked for, to see it is the service's own.</summary>
    public List<int> StatusAskedForPids { get; } = [];

    public Task<SnowflakeReading?> ReadAsync(int port, int processId, CancellationToken cancel)
    {
        Log.Add("status read");
        StatusAskedForPids.Add(processId);
        return Task.FromResult<SnowflakeReading?>(ServiceState is "RUNNING" or "PAUSED" && processId == Pid && !NoPage ? new SnowflakeReading { State = ServiceState == "PAUSED" ? ProxyState.PausedByUser : ProxyState.Running, SettingsSha256 = TookSha, CapKB = TookCapKB, RateMbit = SaysNoRate ? null : TookRateMbit } : null);
    }

    /// <summary>A program from before the speed limit was its own does not start with settings that have the line.</summary>
    private bool RefusesItsSettings() =>
        ProgramInUse is { } program && !program.AsSpan().SequenceEqual(ExeBytes) && Folder is not null && Folder.TryGetValue(SnowflakeLayout.ConfName, out byte[]? conf)
        && Encoding.ASCII.GetString(conf).Contains("RateMbit", StringComparison.Ordinal);

    /// <summary>The proxy reads its settings file: what its status page then shows.</summary>
    private void TakeConf()
    {
        if (Folder is null || !Folder.TryGetValue(SnowflakeLayout.ConfName, out byte[]? bytes)) { return; }
        TookSha = SnowflakeLayout.Sha256(bytes);
        if (SnowflakeConf.TryParse(Encoding.ASCII.GetString(bytes), out SnowflakeSettings? s, out _)) { (TookCapKB, TookRateMbit) = ((long)s!.CapGB * 1_000_000, s.RateMbit); }
    }

    private int StartCode() => StartType switch { "delayed-auto" or "auto" => 2, "disabled" => 4, _ => 3 };

    private static int Code(string state) => state switch
    {
        "STOPPED" => 1,
        "START_PENDING" => 2,
        "STOP_PENDING" => 3,
        "RUNNING" => 4,
        "CONTINUE_PENDING" => 5,
        "PAUSE_PENDING" => 6,
        "PAUSED" => 7,
        _ => throw new ArgumentException($"Not a state Windows has: {state}", nameof(state)),
    };
}
