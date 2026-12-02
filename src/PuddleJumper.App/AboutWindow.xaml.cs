// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;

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

    /// <summary>Builds the window.</summary>
    public AboutWindow() : this(Process.Start, AppContext.BaseDirectory) { }

    /// <summary>Builds the window; <paramref name="start"/> opens a file or address (<see cref="Process.Start(ProcessStartInfo)"/> outside the tests) and <paramref name="programDir"/> is where LICENSE would be.</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir)
    {
        InitializeComponent();
        _start = start;
        _programDir = programDir;
        AVersion.Text = "Version " + VersionOf(typeof(AboutWindow).Assembly);
        AShare.Text = ShareText;
        ALegal.Text = LegalText;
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
            AProblem.Text = "It could not be opened here. You can find it at " + online;
            AProblem.Visibility = Visibility.Visible;
        }
    }

    internal void OnLicence(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "LICENSE", LicenceOnline), LicenceOnline);

    internal void OnSource(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(SourceOnline) { UseShellExecute = true }, SourceOnline);

    internal void OnNotices(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "THIRD-PARTY-NOTICES.md", NoticesOnline), NoticesOnline);
}
