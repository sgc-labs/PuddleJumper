// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text;
using GeoIpExtract;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The offline check of a Tor Expert Bundle before its lists are taken out (issue #185, tools\GeoIpExtract with --verify). Every key, signature,
/// checksum list and bundle here is made up in the test with <c>tests\PgpTestSigner.cs</c> (the code the PowerShell tests of the same check use);
/// nothing is downloaded and no other program (GnuPG) is run. The made-up key's fingerprint is passed in place of the real pinned one, except in
/// the tests that check the real one refuses a made-up key.
/// </summary>
public sealed class GeoIpVerifyTests
{
    private const string SumsFileName = "sha256sums-signed-build.txt";
    private const string Name = "tor-expert-bundle-windows-x86_64-15.0.3.tar.gz";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // one primary (certifies), one signing subkey, one stranger: RSA key making is slow, so once for the class
    private static readonly Lazy<(PgpTestKey Primary, PgpTestKey Sub, PgpTestKey Stranger)> Keys = new(() =>
    {
        uint t0 = (uint)(Now.ToUnixTimeSeconds() - (400 * 86400));
        return (PgpTestSigner.NewKey(2048, t0), PgpTestSigner.NewKey(2048, t0 + 10), PgpTestSigner.NewKey(2048, t0));
    });

    private static string Pin => Convert.ToHexString(Keys.Value.Primary.Fpr);

    private static byte[] Cat(params byte[][] parts) => [.. parts.SelectMany(p => p)];

    /// <summary>The public key block of the made-up Tor Browser Developers key: primary, user id, certification, signing subkey, binding with its back-signature.</summary>
    private static string KeyBlock()
    {
        (PgpTestKey p, PgpTestKey s, _) = Keys.Value;
        uint t0 = p.Created;
        const string uid = "Test signing key";
        byte[] bind = PgpTestSigner.BindData(p, s);
        byte[] back = PgpTestSigner.SigBody(s, 0x19, 10, Cat(PgpTestSigner.Time(t0 + 20), PgpTestSigner.IssuerFpr(s)), null, bind);
        byte[] packets = Cat(
            PgpTestSigner.Packet(6, p.Body),
            PgpTestSigner.Packet(13, Encoding.UTF8.GetBytes(uid)),
            PgpTestSigner.Packet(2, PgpTestSigner.SigBody(p, 0x13, 10, Cat(PgpTestSigner.Time(t0 + 1), PgpTestSigner.Flags(1), PgpTestSigner.IssuerFpr(p)), null, PgpTestSigner.UidData(p, uid))),
            PgpTestSigner.Packet(14, s.Body),
            PgpTestSigner.Packet(2, PgpTestSigner.SigBody(p, 0x18, 10, Cat(PgpTestSigner.Time(t0 + 20), PgpTestSigner.Flags(2), PgpTestSigner.IssuerFpr(p)), PgpTestSigner.Sub(32, back, false), bind)));
        return PgpTestSigner.Armor("PUBLIC KEY BLOCK", packets);
    }

    private static string Sign(PgpTestKey by, byte[] data, TimeSpan age)
    {
        uint when = (uint)(Now - age).ToUnixTimeSeconds();
        byte[] body = PgpTestSigner.SigBody(by, 0, 10, Cat(PgpTestSigner.Time(when), PgpTestSigner.IssuerFpr(by)), null, data);
        return PgpTestSigner.Armor("SIGNATURE", PgpTestSigner.Packet(2, body));
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>What a download folder holds, and how each part of it can be made wrong.</summary>
    private sealed class Release
    {
        public byte[] Bundle { get; init; } = GeoIpExtractTests.Real();

        public string FileName { get; init; } = Name;

        public Func<byte[], string>? SumsText { get; init; }

        public PgpTestKey? SumsSignedBy { get; init; }

        public PgpTestKey? BundleSignedBy { get; init; }

        public TimeSpan SumsAge { get; init; } = TimeSpan.FromHours(2);

        public TimeSpan BundleAge { get; init; } = TimeSpan.FromHours(1);

        /// <summary>Written after signing, so the signature no longer matches.</summary>
        public Func<byte[], byte[]>? TamperSums { get; init; }

        public Func<byte[], byte[]>? TamperBundle { get; init; }

        public string Write(TestFolder folder, string subfolder = "dl")
        {
            PgpTestKey signer = Keys.Value.Sub;
            byte[] sums = Encoding.ASCII.GetBytes(SumsText?.Invoke(Bundle) ?? $"{Sha(Bundle)}  {FileName}\n{new string('a', 64)}  tor-expert-bundle-windows-i686-15.0.3.tar.gz\n");
            string sumsSig = Sign(SumsSignedBy ?? signer, sums, SumsAge);
            string bundleSig = Sign(BundleSignedBy ?? signer, Bundle, BundleAge);
            File.WriteAllBytes(folder.Combine(subfolder, FileName), TamperBundle?.Invoke(Bundle) ?? Bundle);
            File.WriteAllText(folder.Combine(subfolder, FileName + ".asc"), bundleSig);
            File.WriteAllBytes(folder.Combine(subfolder, SumsFileName), TamperSums?.Invoke(sums) ?? sums);
            File.WriteAllText(folder.Combine(subfolder, SumsFileName + ".asc"), sumsSig);
            File.WriteAllText(folder.Combine("key.asc"), KeyBlock());
            return folder.Combine(subfolder, FileName);
        }
    }

    private static TestFolder Folder()
    {
        TestFolder folder = new();
        _ = Directory.CreateDirectory(folder.Combine("dl"));
        return folder;
    }

    private static VerifyOutcome Verify(TestFolder folder, string bundle, string? outFolder = null, string? pin = null) =>
        TorBundleVerifier.Verify(bundle, bundle + ".asc", folder.Combine("dl", SumsFileName), folder.Combine("dl", SumsFileName + ".asc"), folder.Combine("key.asc"), outFolder, Now, pin ?? Pin);

    private static void AssertRefused(VerifyOutcome outcome, string expected)
    {
        Assert.False(outcome.Ok, outcome.Message);
        Assert.Contains(expected, outcome.Message, StringComparison.Ordinal);
        Assert.EndsWith("Nothing was written.", outcome.Message, StringComparison.Ordinal);
        Assert.Equal(string.Empty, outcome.Sha256);
    }

    // ---- the good case

    [Fact]
    public void ABundleWithGoodSignaturesAndAListThatNamesItIsVerifiedAndGivesTheSignedHash()
    {
        using TestFolder folder = Folder();
        Release release = new();
        VerifyOutcome outcome = Verify(folder, release.Write(folder));
        Assert.True(outcome.Ok, outcome.Message);
        Assert.Equal(Sha(release.Bundle), outcome.Sha256);
        Assert.Contains("signed by the Tor Browser Developers key", outcome.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCommandVerifiesThenWritesTheFourFilesAndNothingElse()
    {
        using TestFolder folder = Folder();
        string bundle = new Release().Write(folder);
        (int code, string said) = RunCommand(bundle, "--verify", "--key", folder.Combine("key.asc"), "--out", folder.Combine("out"));
        Assert.Equal(0, code);
        Assert.Contains("Verified:", said, StringComparison.Ordinal);
        Assert.Equal(["NOTICE.txt", "SHA256SUMS", "geoip", "geoip6"], Written(folder));
    }

    // ---- each refusal: made-up keys and bundles, and the command writes nothing

    [Fact]
    public void ABundleChangedAfterItWasSignedIsRefused()
    {
        using TestFolder folder = Folder();
        string bundle = new Release { TamperBundle = b => [.. b, 0] }.Write(folder);
        AssertRefused(Verify(folder, bundle), "The bundle's signature is not good");
        AssertCommandRefused(folder, bundle, "The bundle's signature is not good");
    }

    [Fact]
    public void AChecksumListChangedAfterItWasSignedIsRefused()
    {
        using TestFolder folder = Folder();
        string bundle = new Release { TamperSums = s => [.. s, (byte)'\n'] }.Write(folder);
        AssertRefused(Verify(folder, bundle), "The checksum list's signature is not good");
        AssertCommandRefused(folder, bundle, "The checksum list's signature is not good");
    }

    [Fact]
    public void ASignatureByAKeyThatIsNotTheDevelopersSubkeyIsRefused()
    {
        using TestFolder folder = Folder();
        string bundle = new Release { BundleSignedBy = Keys.Value.Stranger }.Write(folder);
        AssertRefused(Verify(folder, bundle), "not made by a current signing key");
        string listWrong = new Release { SumsSignedBy = Keys.Value.Stranger }.Write(folder);
        AssertRefused(Verify(folder, listWrong), "not made by a current signing key");
    }

    [Fact]
    public void AKeyFileThatIsNotThePinnedKeyIsRefusedBeforeAnySignatureCounts()
    {
        using TestFolder folder = Folder();
        string bundle = new Release().Write(folder);
        // the real pin against the made-up key whose signatures are otherwise perfect
        AssertRefused(Verify(folder, bundle, pin: TorBundleVerifier.PinnedFingerprint), "is not the Tor Browser Developers key (EF6E286DDA85EA2A4BA7DE684E2C6E8793298290)");
        File.WriteAllText(folder.Combine("key.asc"), "not a key at all");
        AssertRefused(Verify(folder, bundle), "is not the Tor Browser Developers key");
    }

    [Fact]
    public void AValidlySignedBundleThatTheSignedListDoesNotNameIsRefused()
    {
        using TestFolder folder = Folder();
        // a list that is validly signed but belongs to another release: it names a different version's file
        string bundle = new Release { SumsText = b => $"{Sha(b)}  tor-expert-bundle-windows-x86_64-15.0.2.tar.gz\n" }.Write(folder);
        AssertRefused(Verify(folder, bundle), "does not name tor-expert-bundle-windows-x86_64-15.0.3.tar.gz");
        AssertCommandRefused(folder, bundle, "does not name");
    }

    [Fact]
    public void AValidlySignedBundleWhoseHashTheListGivesDifferentlyIsRefused()
    {
        using TestFolder folder = Folder();
        // the list names the file, but with the hash of another file (a mirror serving a different bundle for the same name)
        string bundle = new Release { SumsText = _ => $"{new string('b', 64)}  {Name}\n" }.Write(folder);
        AssertRefused(Verify(folder, bundle), "is not the file the release's signed checksum list names");
        AssertCommandRefused(folder, bundle, "is not the file the release's signed checksum list names");
    }

    [Fact]
    public void AListThatNamesTheFileTwiceIsRefused()
    {
        using TestFolder folder = Folder();
        string bundle = new Release { SumsText = b => $"{Sha(b)}  {Name}\n{Sha(b)} *{Name}\n" }.Write(folder);
        AssertRefused(Verify(folder, bundle), "more than once");
    }

    [Fact]
    public void ALineForAnotherFileWithTheSameHashIsNotMistakenForTheBundlesLine()
    {
        using TestFolder folder = Folder();
        string bundle = new Release { SumsText = b => $"{Sha(b)}  x{Name}\n{Sha(b)}  {Name}x\n" }.Write(folder);
        AssertRefused(Verify(folder, bundle), "does not name");
    }

    [Fact]
    public void AReleaseSignedOver90DaysAgoIsRefusedAndOneInsideTheLimitIsNot()
    {
        using TestFolder folder = Folder();
        string old = new Release { BundleAge = TimeSpan.FromDays(100), SumsAge = TimeSpan.FromDays(100) }.Write(folder);
        AssertRefused(Verify(folder, old), "over 90 days ago");
        AssertCommandRefused(folder, old, "over 90 days ago");
        string recent = new Release { BundleAge = TimeSpan.FromDays(80), SumsAge = TimeSpan.FromDays(80) }.Write(folder);
        Assert.True(Verify(folder, recent).Ok);
        // either signature being old is enough (a fresh bundle signature cannot make an old list current)
        string oldList = new Release { SumsAge = TimeSpan.FromDays(100) }.Write(folder);
        AssertRefused(Verify(folder, oldList), "over 90 days ago");
    }

    [Fact]
    public void AReleaseOlderThanTheOneAlreadyInTheFolderIsRefusedUnlessAskedForOnPurpose()
    {
        using TestFolder folder = Folder();
        string bundle = new Release().Write(folder);
        _ = Directory.CreateDirectory(folder.Combine("out"));
        File.WriteAllText(folder.Combine("out", "NOTICE.txt"), GeoIpNotice.Entry("16.0.3", new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc)) + "\n");
        AssertRefused(Verify(folder, bundle, folder.Combine("out")), "from Tor Expert Bundle 16.0.3, newer than 15.0.3");
        Assert.True(Verify(folder, bundle, outFolder: null).Ok);
        // versions compare as numbers, not as text: 15.0.10 is newer than 15.0.3 although "15.0.10" sorts before "15.0.3"
        File.WriteAllText(folder.Combine("out", "NOTICE.txt"), GeoIpNotice.Entry("15.0.10", new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc)) + "\n");
        AssertRefused(Verify(folder, bundle, folder.Combine("out")), "newer than 15.0.3");
        // an older one in the folder is no reason to refuse
        File.WriteAllText(folder.Combine("out", "NOTICE.txt"), GeoIpNotice.Entry("15.0.2", new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc)) + "\n");
        Assert.True(Verify(folder, bundle, folder.Combine("out")).Ok);
        (int code, string said) = RunCommand(bundle, "--verify", "--key", folder.Combine("key.asc"), "--out", folder.Combine("out"), "--allow-older");
        Assert.Equal(0, code);
        Assert.DoesNotContain("newer than", said, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingOrEmptyFileOrAPathThatIsNotFullIsRefusedWithAReason()
    {
        using TestFolder folder = Folder();
        string bundle = new Release().Write(folder);
        File.Delete(bundle + ".asc");
        AssertRefused(Verify(folder, bundle), "There is no bundle's signature at");
        File.WriteAllBytes(bundle + ".asc", []);
        AssertRefused(Verify(folder, bundle), "bundle's signature is empty or larger");
        _ = new Release().Write(folder);
        File.Delete(folder.Combine("dl", SumsFileName));
        AssertRefused(Verify(folder, bundle), "There is no checksum list at");
        AssertRefused(Verify(folder, Path.Combine("relative", Name)), "must be a full path");
        AssertRefused(Verify(folder, folder.Combine("dl", "notes.txt")), "is not named like a Tor Expert Bundle");
    }

    [Fact]
    public void AVerifiedBundleWhoseListsAreNotAcceptableIsStillRefusedAndNothingIsWritten()
    {
        using TestFolder folder = Folder();
        byte[] junk = GeoIpExtractTests.Tgz(GeoIpExtractTests.File_("data/geoip", [1, 2, 3]), GeoIpExtractTests.File_("data/geoip6", [4, 5, 6]));
        string bundle = new Release { Bundle = junk }.Write(folder);
        Assert.True(Verify(folder, bundle).Ok);
        AssertCommandRefused(folder, bundle, "data/geoip");
    }

    // ---- the command line

    [Fact]
    public void TheCommandWantsExactlyOneOfVerifyAndSha256AndTheKeyOnlyWithVerify()
    {
        using TestFolder folder = Folder();
        string bundle = new Release().Write(folder);
        Assert.Equal(1, RunCommand(bundle).Code);
        Assert.Equal(1, RunCommand(bundle, "--verify", "--sha256", Sha(File.ReadAllBytes(bundle))).Code);
        Assert.Equal(1, RunCommand(bundle, "--sha256", Sha(File.ReadAllBytes(bundle)), "--key", folder.Combine("key.asc")).Code);
        Assert.Equal(1, RunCommand(bundle, "--verify", "--what").Code);
        Assert.Equal(1, RunCommand(bundle, "--verify").Code);   // no repository, so no default key or output folder
        Assert.Empty(Written(folder));
    }

    [Fact]
    public void TheOlderWayWithAHashFromSomeoneElsesCheckStillWorks()
    {
        using TestFolder folder = Folder();
        string bundle = new Release().Write(folder);
        (int code, _) = RunCommand(bundle, "--sha256", Sha(File.ReadAllBytes(bundle)), "--out", folder.Combine("out"));
        Assert.Equal(0, code);
        Assert.Equal(["NOTICE.txt", "SHA256SUMS", "geoip", "geoip6"], Written(folder));
    }

    [Fact]
    public void ChappaaiOwnCopyOfTheKeyIsThePinnedKeyAndHasSigningSubkeys()
    {
        string? repo = FindRepository();
        Assert.NotNull(repo);
        // the copy of the key is in tools\ (the one repository that holds everything, which also installs it for the PowerShell app) or in the shared library's tools\ (the library holds it)
        string own = Path.Combine(repo, "tools", "tor-browser-developers.asc"), library = Path.Combine(repo, "lib", "sgc-shared", "tools", "tor-browser-developers.asc");
        string copy = File.ReadAllText(File.Exists(own) ? own : library);
        Assert.Matches("[0-9A-F]{40}", SgcPgp.SigningKeyFingerprints(copy, TorBundleVerifier.PinnedFingerprint));
        // the pin in the tool is the one the PowerShell download tool names (a script of Chappa'ai's, which is not in this repository once the apps are split)
        string scriptFile = Path.Combine(repo, "tools", "ChappaaiTorDownload.ps1");
        if (File.Exists(scriptFile))
        {
            Assert.Contains($"$script:TorPinned = '{TorBundleVerifier.PinnedFingerprint}'", File.ReadAllText(scriptFile), StringComparison.Ordinal);
        }
    }

    private static string? FindRepository()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (d.EnumerateFiles("*.sln").Any()) { return d.FullName; }
        }
        return null;
    }

    // ---- helpers

    private static (int Code, string Said) RunCommand(string bundle, params string[] more)
    {
        using StringWriter output = new(), error = new();
        int code = Program.Run([bundle, .. more], output, error, Now, repository: null, Pin);
        return (code, output.ToString() + error.ToString());
    }

    private static string[] Written(TestFolder folder) => Directory.Exists(folder.Combine("out")) ? [.. Directory.GetFiles(folder.Combine("out")).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)] : [];

    private static void AssertCommandRefused(TestFolder folder, string bundle, string expected)
    {
        (int code, string said) = RunCommand(bundle, "--verify", "--key", folder.Combine("key.asc"), "--out", folder.Combine("out"));
        Assert.Equal(2, code);
        Assert.Contains(expected, said, StringComparison.Ordinal);
        Assert.Contains("Nothing was written.", said, StringComparison.Ordinal);
        Assert.Empty(Written(folder));
    }
}
