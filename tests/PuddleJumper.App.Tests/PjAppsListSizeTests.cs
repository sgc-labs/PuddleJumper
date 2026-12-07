// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The size Windows' list of apps shows for Puddle Jumper (issue #49): the one Registry row PjPack adds to vpk's own record after vpk has made the MSI. What it is, that it
/// is the installed files' size, that it is added exactly once and only to an MSI it fits, that a release without it or with it changed fails the pack, and that on a
/// copy of the real MSI Windows Installer takes it as designed.
/// </summary>
public sealed class PjAppsListSizeTests : IDisposable
{
    private const string Arp = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MSI:PuddleJumper";

    private readonly string _scratch = Path.Combine(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder, as the other classes have

    public PjAppsListSizeTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string[][] RegistryRows(IMsiTables msi) => [.. msi.Rows("Registry", "Registry", "Root", "Key", "Name", "Value", "Component_")];

    private static string[][] SizeRows(IMsiTables msi) => [.. RegistryRows(msi).Where(r => r[2] == Arp && r[3] == "EstimatedSize")];

    [Fact]
    public void TheRowGoesInVpksOwnKeyAndComponentAsEstimatedSize()
    {
        Assert.Equal(Arp, AppsListSize.ArpKey);   // the key the real 0.9.0 MSI's record uses (read 5 Dec 2026)
        Assert.Equal("ArpRegistration", AppsListSize.Component);
        Assert.Equal("EstimatedSize", AppsListSize.ValueName);   // the value Windows reads, in kilobytes
        Assert.Equal(-1, AppsListSize.Root);   // HKLM for a per-machine install, as vpk's own rows
        Assert.Equal("PjEstimatedSize", AppsListSize.RowKey);
    }

    [Fact]
    public void TheSizeIsTheFileTablesSumInKilobytesRoundedUp()
    {
        Assert.Equal(11719, AppsListSize.Kilobytes(FakeMsi.AsVpkMakesIt()));   // 12 files of 1,000,000 bytes: 11,718.75 KB
        Assert.Equal("#11719", AppsListSize.Value(FakeMsi.AsVpkMakesIt()));
        Assert.Equal(1, AppsListSize.Kilobytes(OneFile("1024")));
        Assert.Equal(2, AppsListSize.Kilobytes(OneFile("1025")));
        Assert.Equal(1, AppsListSize.Kilobytes(OneFile("1")));
        Assert.Equal(4_000_000, AppsListSize.Kilobytes(new FakeMsi().Add("File", ("File", "a"), ("FileSize", "2048000000")).Add("File", ("File", "b"), ("FileSize", "2048000000"))));   // past what one whole number of bytes holds
        _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Kilobytes(OneFile("x")));
        _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Kilobytes(OneFile("-5")));
        _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Kilobytes(OneFile(string.Empty)));
        _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Kilobytes(OneFile("0")));   // an MSI that installs nothing has no size to show
        _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Kilobytes(new FakeMsi()));
        _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Kilobytes(new FakeMsi().Add("File", ("File", "a"), ("FileSize", long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture))).Add("File", ("File", "b"), ("FileSize", "1"))));   // too big to count: the error PjPack reports, not an overflow
    }

    [Fact]
    public void AnMsiWhoseSizesCannotBeReadFailsTheCheckWithTheReason()
    {
        FakeMsi oddSize = FakeMsi.Real().Set("File", "FileName", "Update.exe", "FileSize", "big");
        Assert.Contains(AppsListSize.Problems(oddSize), p => p.Contains("not a whole number of bytes", StringComparison.Ordinal));
    }

    [Fact]
    public void TheKeyAndTheValueNameAreMatchedAsWindowsMatchesThemWhateverTheirCase()
    {
        // the registry ignores case, so a size row that differs only in case writes the same value and counts as one
        FakeMsi upper = FakeMsi.AsVpkMakesIt().Add("Registry", ("Registry", "regEstimatedSize"), ("Root", "-1"), ("Key", Arp.ToUpperInvariant()), ("Name", "ESTIMATEDSIZE"), ("Value", "#11719"), ("Component_", "ArpRegistration"));
        _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Apply(upper));   // not PjPack's row: refused rather than written twice
        Assert.NotEmpty(AppsListSize.Problems(upper));
        FakeMsi strayUpper = FakeMsi.AsVpkMakesIt().Add("Registry", ("Registry", "regStray"), ("Root", "-1"), ("Key", Arp.ToUpperInvariant()), ("Name", "Comments"), ("Value", "x"), ("Component_", "cOther"));
        Assert.Contains(AppsListSize.Problems(strayUpper), p => p.Contains("regStray", StringComparison.Ordinal) && p.Contains("cOther", StringComparison.Ordinal));
    }

    private static FakeMsi OneFile(string size) => new FakeMsi().Add("File", ("File", "k1"), ("FileSize", size));

    [Fact]
    public void ItIsAddedToAnMsiVpkMadeAsOneRowInOneTransaction()
    {
        FakeMsi msi = FakeMsi.AsVpkMakesIt();
        Assert.Contains(AppsListSize.Problems(msi), p => p.Contains("writes no EstimatedSize", StringComparison.Ordinal) && p.Contains("no size", StringComparison.Ordinal));   // vpk's own MSI
        int before = RegistryRows(msi).Length;
        Assert.True(AppsListSize.Apply(msi));
        Assert.Equal(1, msi.Commits);
        Assert.Equal(before + 1, RegistryRows(msi).Length);
        Assert.Equal(["PjEstimatedSize", "-1", Arp, "EstimatedSize", "#11719", "ArpRegistration"], SizeRows(msi).Single());
        Assert.Empty(AppsListSize.Problems(msi));
    }

    [Fact]
    public void AddingItAgainChangesNothingAndCommitsNothing()
    {
        FakeMsi msi = FakeMsi.Real();
        string[][] before = RegistryRows(msi);
        Assert.False(AppsListSize.Apply(msi));
        Assert.Equal(0, msi.Commits);
        Assert.Equal(before, RegistryRows(msi));
    }

    [Fact]
    public void AnMsiItDoesNotFitIsRefusedWithNothingChanged()
    {
        FakeMsi noComponent = FakeMsi.AsVpkMakesIt().Without("Component", "Component", "ArpRegistration");
        FakeMsi noRecord = FakeMsi.AsVpkMakesIt();
        foreach (string[] row in RegistryRows(noRecord)) { _ = noRecord.Without("Registry", "Registry", row[0]); }
        FakeMsi recordElsewhere = FakeMsi.AsVpkMakesIt().Set("Registry", "Registry", "regPublisher", "Component_", "cOther");
        FakeMsi vpksOwnSize = FakeMsi.AsVpkMakesIt().Add("Registry", ("Registry", "regEstimatedSize"), ("Root", "-1"), ("Key", Arp), ("Name", "EstimatedSize"), ("Value", "#99"), ("Component_", "ArpRegistration"));
        FakeMsi ourKeyTaken = FakeMsi.AsVpkMakesIt().Add("Registry", ("Registry", "PjEstimatedSize"), ("Root", "-1"), ("Key", @"Software\SGC Labs"), ("Name", "x"), ("Value", "y"), ("Component_", "ArpRegistration"));
        FakeMsi oddSize = FakeMsi.AsVpkMakesIt().Set("File", "FileName", "Update.exe", "FileSize", "big");
        foreach (FakeMsi msi in new[] { noComponent, noRecord, recordElsewhere, vpksOwnSize, ourKeyTaken, oddSize })
        {
            string[][] before = RegistryRows(msi);
            _ = Assert.Throws<InvalidOperationException>(() => AppsListSize.Apply(msi));
            Assert.Equal(0, msi.Commits);
            Assert.Equal(before, RegistryRows(msi));
        }
    }

    [Fact]
    public void ASizeRowThatIsNotExactlyThisOneFailsTheCheck()
    {
        Assert.Empty(AppsListSize.Problems(FakeMsi.Real()));
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Set("Registry", "Registry", "PjEstimatedSize", "Value", "#1")));   // a size that is not the files'
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Set("Registry", "Registry", "PjEstimatedSize", "Value", "11719")));   // text, not a number
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Set("Registry", "Registry", "PjEstimatedSize", "Component_", "cOther")));   // would outlive the record, or go without it
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Set("Registry", "Registry", "PjEstimatedSize", "Root", "2")));   // HKLM always, even for a per-user install
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Set("Registry", "Registry", "PjEstimatedSize", "Registry", "regOther")));
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Add("Registry", ("Registry", "regTwo"), ("Root", "-1"), ("Key", Arp), ("Name", "EstimatedSize"), ("Value", "#11719"), ("Component_", "ArpRegistration"))));
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Add("Component", ("Component", "cMore"), ("Directory_", "dCurrent")).Add("File", ("File", "kMore"), ("Component_", "cMore"), ("FileName", "more.dll"), ("FileSize", "4096"))));   // the size was taken before a file was added
        Assert.NotEmpty(AppsListSize.Problems(FakeMsi.Real().Without("Component", "Component", "ArpRegistration")));
        string[] differs = AppsListSize.Problems(FakeMsi.Real().Set("Registry", "Registry", "PjEstimatedSize", "Value", "#1")).ToArray();
        Assert.Contains(differs, p => p.Contains("#1", StringComparison.Ordinal) && p.Contains("#11719", StringComparison.Ordinal));   // says what it is and what it should be
    }

    // ---- the file: changed on a copy that is checked first (the same step as the removal action's)

    [Fact]
    public void TheFileIsReplacedOnlyByACheckedCopyAndAFileThatHasItIsNotTouched()
    {
        string msi = Path.Combine(_scratch, "replaced.msi");
        File.WriteAllText(msi, "the MSI as vpk made it");
        FakeMsi edited = FakeMsi.AsVpkMakesIt();
        string? opened = null;
        edited.OnCommit = () => File.WriteAllText(opened!, "the MSI with the size");
        Assert.True(AppsListSize.PatchFile(msi, path => { opened = path; return edited; }, _ => edited));
        Assert.Equal("the MSI with the size", File.ReadAllText(msi));
        Assert.EndsWith(".patching", opened, StringComparison.Ordinal);
        Assert.Equal([msi], Directory.GetFiles(_scratch, "replaced*"));

        string already = Path.Combine(_scratch, "already.msi");
        File.WriteAllText(already, "the MSI as vpk made it");
        Assert.False(AppsListSize.PatchFile(already, _ => FakeMsi.Real(), _ => FakeMsi.Real()));
        Assert.Equal("the MSI as vpk made it", File.ReadAllText(already));

        string unchecked1 = Path.Combine(_scratch, "unchecked.msi");
        File.WriteAllText(unchecked1, "the MSI as vpk made it");
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => AppsListSize.PatchFile(unchecked1, _ => FakeMsi.AsVpkMakesIt(), _ => FakeMsi.AsVpkMakesIt()));   // what is read back is not what was written
        Assert.Contains("did not check", e.Message, StringComparison.Ordinal);
        Assert.Equal("the MSI as vpk made it", File.ReadAllText(unchecked1));
        Assert.Equal([unchecked1], Directory.GetFiles(_scratch, "unchecked*"));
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
    public void OnACopyOfTheRealMsiWindowsInstallerTakesTheRowAsANumberInTheRecordsComponentAndTheOriginalIsNeverTouched()
    {
        string original = RealMsi()!;
        string before = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original)));
        string copy = Path.Combine(_scratch, "real-copy.msi");
        File.Copy(original, copy);
        bool alreadyThere;
        long bytes;
        using (WindowsInstallerTables look = new(copy))
        {
            alreadyThere = AppsListSize.Problems(look).Count == 0;
            bytes = look.Rows("File", "FileSize").Sum(r => long.Parse(r[0], System.Globalization.CultureInfo.InvariantCulture));
        }
        Assert.Equal(!alreadyThere, AppsListSize.PatchFile(copy, p => new WindowsInstallerTables(p, write: true), p => new WindowsInstallerTables(p)));
        using (WindowsInstallerTables after = new(copy))
        {
            Assert.Empty(AppsListSize.Problems(after));
            Assert.Equal(["PjEstimatedSize", "-1", Arp, "EstimatedSize", "#" + ((bytes + 1023) / 1024).ToString(System.Globalization.CultureInfo.InvariantCulture), "ArpRegistration"], SizeRows(after).Single());
            Assert.True(bytes > 50_000_000, $"the real MSI's files come to {bytes} bytes; the app with its runtime is well over 50 MB");
            Assert.Contains(RegistryRows(after), r => r[2] == Arp && r[3] == "DisplayName" && r[5] == "ArpRegistration");   // in the same component as vpk's own record
        }
        Assert.False(AppsListSize.PatchFile(copy, p => new WindowsInstallerTables(p, write: true), p => new WindowsInstallerTables(p)));   // a second run finds it and changes nothing
        Assert.Equal(before, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original))));
        Assert.Equal([copy], Directory.GetFiles(_scratch, "real-copy*"));
    }
}
