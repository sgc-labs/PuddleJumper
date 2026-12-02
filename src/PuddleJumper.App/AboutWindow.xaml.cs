// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using Midway.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The About window (issue #172): the version, a plain line on what sharing means, the notice GPL-3.0 asks for (copyright, no
/// warranty, the right to pass it on) with the licence, the source and the notices for the software it carries.
/// </summary>
public partial class AboutWindow : Window
{
    /// <summary>The notice GPL-3.0 section 0 asks for: copyright, no warranty, the right to pass it on.</summary>
    internal const string LegalText = "Copyright (C) 2026 SGC Labs contributors. This program comes with ABSOLUTELY NO WARRANTY. " +
        "This is free software, and you are welcome to redistribute it under the terms of the GNU General Public License, version 3 or later.";

    /// <summary>What sharing means for the person who installs it (the same as the README says).</summary>
    internal const string ShareText = "People you help can see this PC's network address, as with any Snowflake proxy.";

    /// <summary>The GNU copy of the licence, opened when LICENSE is not beside the program.</summary>
    internal const string LicenceOnline = "https://www.gnu.org/licenses/gpl-3.0.html";

    /// <summary>Where this program's source is.</summary>
    internal const string SourceOnline = "https://github.com/sgc-labs/Midway";

    /// <summary>The notices for other software, opened when the file is not beside the program.</summary>
    internal const string NoticesOnline = SourceOnline + "/blob/main/THIRD-PARTY-NOTICES.md";

    private readonly Func<ProcessStartInfo, Process?> _start;
    private readonly string _programDir;
    private readonly Func<bool> _prefersStill;
    private readonly PropertyChangedEventHandler _motionChanged;
    private readonly EventHandler _tierChanged;
    private bool _watching;

    /// <summary>Builds the window.</summary>
    public AboutWindow() : this(Process.Start, AppContext.BaseDirectory) { }

    /// <summary>Builds the window; <paramref name="start"/> opens a file or address (<see cref="Process.Start(ProcessStartInfo)"/> outside the tests) and <paramref name="programDir"/> is where LICENSE would be.</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir) : this(start, programDir, PuddleJumperMark.PrefersStill) { }

    /// <summary>Builds the window, asking <paramref name="prefersStill"/> whether the mark should be still (<see cref="PuddleJumperMark.PrefersStill"/> outside the tests).</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir, Func<bool> prefersStill)
    {
        InitializeComponent();
        _start = start;
        _programDir = programDir;
        _prefersStill = prefersStill;
        _motionChanged = OnSystemParameterChanged;
        _tierChanged = (_, _) => RefreshMotion();
        IsVisibleChanged += (_, _) => UpdateMotion();
        AVersion.Text = "Version " + VersionOf(typeof(AboutWindow).Assembly);
        AShare.Text = ShareText;
        ALegal.Text = LegalText;
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "About Puddle Jumper, scrolling text");
        SetMark();
    }

    /// <summary>The mark now shown, moving or still.</summary>
    internal PuddleJumperMark? Mark { get; private set; }

    /// <summary>True while the window listens for Windows' animation settings changing: from shown until closed.</summary>
    internal bool IsWatchingMotionSettings => _watching;

    /// <summary>
    /// Redraws the mark if Windows' animation settings now ask for the other kind, moving or still. Left alone otherwise, so a
    /// moving mark does not start its cycle again.
    /// </summary>
    internal void RefreshMotion()
    {
        if (!_watching || Mark is null) { return; }
        if (_prefersStill() != Mark.IsStill) { SetMark(); }
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Windows' animation effects switched, or hardware drawing lost or regained, while it is open: moving or still at once
        SystemParameters.StaticPropertyChanged += _motionChanged;
        RenderCapability.TierChanged += _tierChanged;
        _watching = true;
    }

    /// <inheritdoc />
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        UpdateMotion();
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        if (_watching)
        {
            SystemParameters.StaticPropertyChanged -= _motionChanged;
            RenderCapability.TierChanged -= _tierChanged;
            _watching = false;
        }
        Mark?.Stop();                                 // nothing keeps animating once it is closed
        Mark = null;
        AMark.Child = null;
        base.OnClosed(e);
    }

    /// <summary>(Re)draws the mark, moving or still; it moves only while the window shows.</summary>
    private void SetMark()
    {
        Mark?.Stop();
        Mark = PuddleJumperMark.Create(_prefersStill());
        AMark.Child = Mark.Root;
        UpdateMotion();
    }

    private void UpdateMotion() => Mark?.SetShown(IsVisible && WindowState != WindowState.Minimized);

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!MotionPreference.IsMotionSetting(e)) { return; }
        if (!Dispatcher.CheckAccess()) { _ = Dispatcher.InvokeAsync(RefreshMotion); return; }
        RefreshMotion();
    }

    /// <summary>The version to show: the informational version without its build metadata ('0.9.0', not '0.9.0+abc123').</summary>
    internal static string VersionOf(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3) ?? "?";
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    /// <summary>How to open <paramref name="file"/> if it is beside the program (Notepad, for a file with no extension), else <paramref name="online"/> in the browser.</summary>
    internal static ProcessStartInfo StartFor(string programDir, string file, string online)
    {
        string path = Path.Combine(programDir, file);
        if (!File.Exists(path)) { return new ProcessStartInfo(online) { UseShellExecute = true }; }
        ProcessStartInfo notepad = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "notepad.exe")) { UseShellExecute = false };
        notepad.ArgumentList.Add(path);
        return notepad;
    }

    private void Open(ProcessStartInfo info, string online)
    {
        try
        {
            using Process? _ = _start(info);
            AProblem.Visibility = Visibility.Collapsed;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            AProblem.Visibility = Visibility.Visible;   // shown before it is said: a hidden line is not in what a screen reader sees
            LiveRegion.Say(AProblem, "It could not be opened here. You can find it at " + online, always: true);   // again, if it happens again
        }
    }

    internal void OnLicence(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "LICENSE", LicenceOnline), LicenceOnline);

    internal void OnSource(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(SourceOnline) { UseShellExecute = true }, SourceOnline);

    internal void OnNotices(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "THIRD-PARTY-NOTICES.md", NoticesOnline), NoticesOnline);
}
