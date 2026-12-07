// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The installer's refusal of a Windows 10 missing its updates (issue #92), where the app would close at start: the registry search and launch condition PjPack adds
/// after vpk. What they are, that the words are plain, that they are added exactly once and only to an MSI they fit, that a release without them or with them changed
/// fails the pack, and that on a copy of the real MSI Windows Installer itself reads this PC's values and its own condition engine passes and refuses what it should.
/// </summary>
public sealed class PjWindowsUpdatesCheckTests : IDisposable
{
    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder, as the other classes have

    public PjWindowsUpdatesCheckTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string[][] All(IMsiTables msi, string table, params string[] columns) => [.. msi.Rows(table, columns)];

    private static string[][] Sequence(IMsiTables msi, string table) => All(msi, table, "Action", "Condition", "Sequence");

    private const string Key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    [Fact]
    public void ItReadsTheBuildAndTheUpdateNumberFromTheRegistryAsTheyAre()
    {
        Assert.Equal("PJ_WINDOWS_BUILD", WindowsUpdatesCheck.BuildProperty);   // public (capitals), so the install itself searches again and takes its own answer
        Assert.Equal("PJ_WINDOWS_UBR", WindowsUpdatesCheck.UpdateProperty);
        Assert.Equal(Key, WindowsUpdatesCheck.RegistryKey);
        Assert.Equal(2, WindowsUpdatesCheck.Root);   // HKEY_LOCAL_MACHINE
        Assert.Equal(18, WindowsUpdatesCheck.Type);   // the value as it is, from the 64-bit registry
        Assert.Equal((19041, 19045), (WindowsUpdatesCheck.FirstBuild, WindowsUpdatesCheck.LastBuild));   // Windows 10 2004 to 22H2, one ntdll.dll and one numbering of updates
        Assert.Equal(5007, WindowsUpdatesCheck.FirstFixedUpdate);   // ntdll.dll 10.0.19041.5007, the first with the fix (dotnet/runtime#110920)
        Assert.Equal(50, WindowsUpdatesCheck.Sequence);
        Assert.Equal("Installed OR NOT (PJ_WINDOWS_BUILD >= 19041 AND PJ_WINDOWS_BUILD <= 19045 AND PJ_WINDOWS_UBR >= \"#1000\" AND PJ_WINDOWS_UBR < \"#5007\")", WindowsUpdatesCheck.Condition);
    }

    [Fact]
    public void TheWordsArePlainForABeginnerAndSayWhatToDo()
    {
        string words = WindowsUpdatesCheck.Message;
        Assert.StartsWith("Puddle Jumper needs the latest Windows updates.", words, StringComparison.Ordinal);
        Assert.Contains("Settings", words, StringComparison.Ordinal);
        Assert.Contains("Update & Security", words, StringComparison.Ordinal);   // Windows 10's own name for the page (only Windows 10 ever sees this)
        Assert.Contains("Windows Update", words, StringComparison.Ordinal);
        Assert.Contains("Restart the PC", words, StringComparison.Ordinal);
        Assert.EndsWith("run this installer again.", words, StringComparison.Ordinal);
        foreach (string jargon in new[] { "ntdll", "CET", ".NET", "runtime", "version", "MSI", "service", "DLL", "shadow", "build", "registry" })
        {
            Assert.DoesNotContain(jargon, words, StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotContain('[', words);   // Windows Installer formats the words: a bracket or a brace would be read as a property or taken out
        Assert.DoesNotContain('{', words);
    }

    [Fact]
    public void ItIsAddedToAnMsiVpkMadeInOneTransaction()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        Assert.NotEmpty(WindowsUpdatesCheck.Problems(msi));   // vpk's own MSI has no check
        string[][] ui = Sequence(msi, "InstallUISequence");
        Assert.True(WindowsUpdatesCheck.Apply(msi));
        Assert.Equal(1, msi.Commits);
        Assert.Empty(WindowsUpdatesCheck.Problems(msi));
        Assert.Equal(["Signature", "RegLocator", "AppSearch"], msi.Created.Keys);
        Assert.Empty(All(msi, "Signature", "Signature"));   // there for AppSearch to look in, with no file searched for
        Assert.Contains("PRIMARY KEY `Signature_`", msi.Created["RegLocator"], StringComparison.Ordinal);
        Assert.Equal([["PjWindowsBuild", "2", Key, "CurrentBuildNumber", "18"], ["PjWindowsUbr", "2", Key, "UBR", "18"]], All(msi, "RegLocator", "Signature_", "Root", "Key", "Name", "Type"));
        Assert.Equal([["PJ_WINDOWS_BUILD", "PjWindowsBuild"], ["PJ_WINDOWS_UBR", "PjWindowsUbr"]], All(msi, "AppSearch", "Property", "Signature_"));
        Assert.Equal(2, All(msi, "LaunchCondition", "Condition").Length);   // vpk's own (no downgrade) stays
        Assert.Contains(All(msi, "LaunchCondition", "Condition", "Description"), r => r[0] == WindowsUpdatesCheck.Condition && r[1] == WindowsUpdatesCheck.Message);
        Assert.Contains(Sequence(msi, "InstallExecuteSequence"), r => r[0] == "AppSearch" && r[2] == "50");   // a silent install checks too
        Assert.Equal(ui, Sequence(msi, "InstallUISequence"));   // the pages' sequence already searched, at 50
        Assert.Equal(16, All(msi, "_Validation", "Table").Count(r => r[0] is "Signature" or "RegLocator" or "AppSearch"));
        Assert.Contains(All(msi, "_Validation", "Table", "Column", "MinValue", "MaxValue"), r => r[0] == "RegLocator" && r[1] == "Type" && r[2] == "0" && r[3] == "18");
    }

    [Fact]
    public void AddingItAgainChangesNothingAndCommitsNothing()
    {
        FakeMsi msi = FakeMsi.Real();
        Assert.Empty(WindowsUpdatesCheck.Problems(msi));
        string[][] before = All(msi, "_Validation", "Table", "Column");
        Assert.False(WindowsUpdatesCheck.Apply(msi));
        Assert.Equal(0, msi.Commits);
        Assert.Equal(before, All(msi, "_Validation", "Table", "Column"));
    }

    [Fact]
    public void AnMsiWithNoValidationTableGetsTheCheckWithoutOne()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt().WithoutTable("_Validation");
        Assert.True(WindowsUpdatesCheck.Apply(msi));
        Assert.Empty(All(msi, "_Validation", "Table"));
        Assert.Empty(WindowsUpdatesCheck.Problems(msi));
    }

    [Fact]
    public void AnMsiItDoesNotFitIsRefusedWithNothingChanged()
    {
        FakeMsi[] refused =
        [
            FakeMsi.AsVpkMakesIt().Add("Property", ("Property", "PJ_WINDOWS_UBR"), ("Value", "#9999")),   // would stand for Windows' own value
            FakeMsi.AsVpkMakesIt().Add("CustomAction", ("Action", "SetIt"), ("Type", "51"), ("Source", "PJ_WINDOWS_BUILD"), ("Target", "1")),
            FakeMsi.AsVpkMakesIt().Without("InstallExecuteSequence", "Action", "LaunchConditions"),   // nothing would stop a silent install
            FakeMsi.AsVpkMakesIt().Set("InstallUISequence", "Action", "AppSearch", "Sequence", "150"),   // after LaunchConditions: nothing found yet, every install let through
            FakeMsi.AsVpkMakesIt().Add("InstallExecuteSequence", ("Action", "SomethingElse"), ("Condition", ""), ("Sequence", "50")),   // no room
            FakeMsi.AsVpkMakesIt().Add("RegLocator", ("Signature_", "PjWindowsUbr"), ("Root", "2"), ("Key", "SOFTWARE\\Other"), ("Name", "UBR"), ("Type", "18")),
            FakeMsi.AsVpkMakesIt().Add("AppSearch", ("Property", "PJ_WINDOWS_UBR"), ("Signature_", "Other")),
            FakeMsi.AsVpkMakesIt().Add("Signature", ("Signature", "PjWindowsUbr"), ("FileName", "x.dll")),   // the value would be taken for a file's path
            FakeMsi.AsVpkMakesIt().Add("LaunchCondition", ("Condition", WindowsUpdatesCheck.Condition), ("Description", "Other words.")),
            FakeMsi.AsVpkMakesIt().Add("_Validation", ("Table", "RegLocator"), ("Column", "Type"), ("Nullable", "N"), ("Description", "Other.")),
        ];
        foreach (FakeMsi msi in refused)
        {
            int conditions = All(msi, "LaunchCondition", "Condition").Length;
            _ = Assert.Throws<InvalidOperationException>(() => WindowsUpdatesCheck.Apply(msi));
            Assert.Equal(0, msi.Commits);
            Assert.Empty(msi.Created);
            Assert.Equal(conditions, All(msi, "LaunchCondition", "Condition").Length);
            Assert.NotEmpty(WindowsUpdatesCheck.Problems(msi));
        }
    }

    [Fact]
    public void ACheckThatIsNotExactlyThisOneFailsTheRelease()
    {
        Assert.Empty(WindowsUpdatesCheck.Problems(FakeMsi.Real()));
        FakeMsi[] changed =
        [
            FakeMsi.Real().Set("RegLocator", "Signature_", "PjWindowsUbr", "Type", "2"),   // the 32-bit registry
            FakeMsi.Real().Set("RegLocator", "Signature_", "PjWindowsUbr", "Name", "ReleaseId"),
            FakeMsi.Real().Set("RegLocator", "Signature_", "PjWindowsBuild", "Root", "1"),
            FakeMsi.Real().Without("AppSearch", "Property", "PJ_WINDOWS_BUILD"),
            FakeMsi.Real().Without("LaunchCondition", "Condition", WindowsUpdatesCheck.Condition),
            FakeMsi.Real().Without("InstallExecuteSequence", "Action", "AppSearch"),   // a silent install would not check
            FakeMsi.Real().Without("InstallUISequence", "Action", "AppSearch"),
            FakeMsi.Real().Without("_Validation", "Table", "RegLocator"),
            FakeMsi.Real().Add("Property", ("Property", "PJ_WINDOWS_UBR"), ("Value", "#9999")),
            FakeMsi.Real().Add("Signature", ("Signature", "PjWindowsBuild"), ("FileName", "x.dll")),
        ];
        foreach (FakeMsi msi in changed) { Assert.NotEmpty(WindowsUpdatesCheck.Problems(msi)); }
        Assert.Contains(WindowsUpdatesCheck.Problems(changed[0]), p => p.Contains("#92", StringComparison.Ordinal));   // says why it matters
    }

    [Fact]
    public void PjPackAddsItAndTheInspectorFailsAReleaseWithoutIt()
    {
        string inspector = File.ReadAllText(Repo.File("tools/PjPack/ReleaseInspector.cs"));
        Assert.Contains("WindowsUpdatesCheck.Problems(msi)", inspector, StringComparison.Ordinal);
        string program = File.ReadAllText(Repo.File("tools/PjPack/Program.cs"));
        Assert.Contains("WindowsUpdatesCheck.PatchFile(msi", program, StringComparison.Ordinal);
    }

    // ---- the real Windows Installer, on a copy

    private static string? RealMsi()
    {
        string dir = Repo.File("dist/PuddleJumper/releases");   // the newest packed MSI, its version in its name (#87)
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "PuddleJumper-*-win.msi").Order(StringComparer.Ordinal).LastOrDefault() : null;
    }

    private sealed class OnARealMsiFactAttribute : FactAttribute
    {
        public OnARealMsiFactAttribute()
        {
            if (RealMsi() is null) { Skip = "no MSI in dist\\PuddleJumper\\releases (tests\\check.ps1 -Pack, or the pack commands in docs\\packaging-puddle-jumper.md, make one)"; }
        }
    }

    [OnARealMsiFact]
    public void OnACopyOfTheRealMsiWindowsInstallerReadsThisPcAndItsConditionEnginePassesAndRefusesAsDesigned()
    {
        string original = RealMsi()!;
        string before = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original)));
        string copy = Path.Combine(_scratch, "real-copy.msi");
        File.Copy(original, copy);
        bool alreadyThere;
        using (WindowsInstallerTables look = new(copy)) { alreadyThere = WindowsUpdatesCheck.Problems(look).Count == 0; }
        Assert.Equal(!alreadyThere, WindowsUpdatesCheck.PatchFile(copy, p => new WindowsInstallerTables(p, write: true), p => new WindowsInstallerTables(p)));
        using (WindowsInstallerTables after = new(copy)) { Assert.Empty(WindowsUpdatesCheck.Problems(after)); }
        Assert.False(WindowsUpdatesCheck.PatchFile(copy, p => new WindowsInstallerTables(p, write: true), p => new WindowsInstallerTables(p)));   // a second run finds it and changes nothing
        Assert.Equal(before, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original))));

        using RegistryKey windows = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(Key)!;
        string build = (string)windows.GetValue("CurrentBuildNumber")!;
        int update = (int)windows.GetValue("UBR")!;
        using Session session = new(copy);
        Assert.Equal(1, session.DoAction("AppSearch"));   // msiDoActionStatusSuccess
        Assert.Equal(build, session["PJ_WINDOWS_BUILD"]);   // Windows Installer's own reading of this PC
        Assert.Equal("#" + update.ToString(CultureInfo.InvariantCulture), session["PJ_WINDOWS_UBR"]);
        Assert.True(session.Passes(WindowsUpdatesCheck.Condition));   // this PC is let through

        // Windows Installer's own condition engine on chosen values (the comparisons of "#6456" are its, not ours)
        foreach ((string b, string u, bool passes, string why) in new[]
        {
            ("19045", "#2965", false, "the build that closed at start"),
            ("19045", "#5006", false, "one below the fix"),
            ("19045", "#5007", true, "the fix"),
            ("19045", "#6456", true, "the build that runs"),
            ("19045", "#9999", true, "the last four-digit number"),
            ("19044", "#4000", false, "21H2 without the fix"),
            ("19041", "#1000", false, "2004 without the fix"),
            ("22631", "#2965", true, "Windows 11"),
            ("26100", "#100", true, "Windows 11"),
            ("17763", "#2000", true, "an older Windows 10 is not known to need it"),
            ("19045", "", true, "no update number"),
            ("", "", true, "nothing read"),
            ("19045", "#10000", false, "the known limit: a fifth digit is compared as text"),
        })
        {
            session["PJ_WINDOWS_BUILD"] = b;
            session["PJ_WINDOWS_UBR"] = u;
            Assert.True(session.Passes(WindowsUpdatesCheck.Condition) == passes, $"{b}.{u} ({why}) should {(passes ? "pass" : "be refused")}");
        }
        session["PJ_WINDOWS_BUILD"] = "19045";
        session["PJ_WINDOWS_UBR"] = "#2965";
        session["Installed"] = "2026/12/07 13:00:00";
        Assert.True(session.Passes(WindowsUpdatesCheck.Condition));   // a repair or removal is never stopped
    }

    /// <summary>
    /// A Windows Installer session on a package opened with no user interface and ignoring what is installed: nothing is installed, changed or rolled back. Actions are
    /// run one at a time, and conditions are evaluated by Windows Installer itself.
    /// </summary>
    private sealed class Session : IDisposable
    {
        private readonly Type _type = Type.GetTypeFromProgID("WindowsInstaller.Installer")!;
        private readonly object _installer;
        private readonly object _session;

        public Session(string msi)
        {
            _installer = Activator.CreateInstance(_type)!;
            _ = _type.InvokeMember("UILevel", BindingFlags.SetProperty, null, _installer, [2], CultureInfo.InvariantCulture);   // msiUILevelNone
            _session = _type.InvokeMember("OpenPackage", BindingFlags.InvokeMethod, null, _installer, [msi, 1], CultureInfo.InvariantCulture)!;   // msiOpenPackageFlagsIgnoreMachineState
        }

        public int DoAction(string action) => Convert.ToInt32(Call("DoAction", BindingFlags.InvokeMethod, action), CultureInfo.InvariantCulture);

        public string this[string property]
        {
            get => (string)Call("Property", BindingFlags.GetProperty, property)!;
            set => _ = Call("Property", BindingFlags.SetProperty, property, value);
        }

        /// <summary>True when Windows Installer evaluates the condition to true (msiEvaluateConditionTrue); false when false; anything else (none, error) fails the test.</summary>
        public bool Passes(string condition)
        {
            int result = Convert.ToInt32(Call("EvaluateCondition", BindingFlags.InvokeMethod, condition), CultureInfo.InvariantCulture);
            Assert.True(result is 0 or 1, $"Windows Installer evaluated the condition to {result} (2 none, 3 error)");
            return result == 1;
        }

        private object? Call(string member, BindingFlags kind, params object[] args) => _session.GetType().InvokeMember(member, kind, null, _session, args, CultureInfo.InvariantCulture);

        public void Dispose()
        {
            _ = Marshal.FinalReleaseComObject(_session);
            _ = Marshal.FinalReleaseComObject(_installer);
        }
    }
}
