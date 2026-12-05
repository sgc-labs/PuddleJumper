// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What the app shows about country counts, from seams only: the proxy's folder, the source of a pair, the settings. A build with no pair is "off" and never an error.</summary>
public sealed class GeoIpCheckTests
{
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
    private static readonly SnowflakeSettings Named = new(10, 12000, 0, 1, false, true, GeoIP: true, GeoIPv6: true);
    private static readonly SnowflakeSettings Unnamed = new(10, 12000, 0, 1, false, true);
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";

    private sealed class Folder : IProxyLists
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public Exception? Throws { get; set; }

        public int HeadReads { get; private set; }

        public byte[]? Read(string root, string name) => throw new InvalidOperationException("the app reads only the start of a list");

        public byte[]? ReadHead(string root, string name, int count)
        {
            HeadReads++;
            if (Throws is { } e) { throw e; }
            return Files.TryGetValue(name, out byte[]? all) ? all[..Math.Min(count, all.Length)] : null;
        }

        public void Write(string root, string name, byte[] bytes) => throw new InvalidOperationException("the app never writes a list");

        public void Delete(string root, string name) => throw new InvalidOperationException("the app never deletes a list");

        public Folder With(GeoIpFiles pair)
        {
            Files[GeoIpLists.V4Name] = pair.V4;
            Files[GeoIpLists.V6Name] = pair.V6;
            return this;
        }
    }

    private sealed class Offer(GeoIpFiles? files, Exception? throws = null) : IGeoIpSource
    {
        public int Fetches { get; private set; }

        public Task<GeoIpFiles?> FetchAsync(CancellationToken cancel)
        {
            Fetches++;
            return throws is { } e ? throw e : Task.FromResult(files);
        }
    }

    private static Task<GeoIpReport?> Check(SnowflakeSettings? settings, Folder folder, IGeoIpSource source) =>
        GeoIpCheck.ReadAsync(settings, folder, source, Root, Now, CancellationToken.None);

    [Fact]
    public async Task ABuildThatCarriesNoPairSaysCountsAreOffWithNoButtonAndNoError()
    {
        // the real source with no pin: nothing is read, nothing can be had
        PinnedGeoIpSource source = new(new ThrowingReader(), @"C:\App\snowflake\geoip", @"C:\App\snowflake\geoip6", pin: null);
        GeoIpReport? report = await Check(Named with { GeoIP = false, GeoIPv6 = false }, new Folder(), source);
        Assert.NotNull(report);
        Assert.Equal(GeoIpState.NotThere, report.State);
        Assert.False(report.CountsOn);
        Assert.Equal(GeoIpReport.NotCountingLine, report.Headline);
        Assert.False(report.Fixable);
        Assert.Equal(string.Empty, report.ButtonText);
        Assert.Contains("works the same without one", report.Sentence, StringComparison.Ordinal);
    }

    private sealed class ThrowingReader : IGeoIpFileReader
    {
        public byte[]? Read(string path) => throw new InvalidOperationException("a build with no pin must not even read the files");
    }

    [Fact]
    public async Task AProxyWithNoListsAndAPairToGiveHasTheAddButton()
    {
        GeoIpReport? report = await Check(Unnamed, new Folder(), new Offer(GeoIpTestLists.IpFirePair(Made)));
        Assert.Equal(GeoIpState.NotThere, report!.State);
        Assert.True(report.Fixable);
        Assert.Equal("Add the list of countries", report.ButtonText);
        Assert.Equal(GeoIpReport.NotCountingLine, report.Headline);
    }

    [Fact]
    public async Task AProxyWithCurrentListsSaysCountsAreOnAndHasNoButtonWhenTheOfferIsNoNewer()
    {
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(Made);
        GeoIpReport? report = await Check(Named, new Folder().With(pair), new Offer(pair));
        Assert.Equal(GeoIpState.Current, report!.State);
        Assert.True(report.CountsOn);
        Assert.Equal(GeoIpReport.CountingLine, report.Headline);
        Assert.False(report.Fixable);
        Assert.Equal("Puddle Jumper's list of countries is from 13 Nov 2026.", report.Sentence);
    }

    [Fact]
    public async Task ANewerPairOffersTheUpdateButtonAndCountsStayOn()
    {
        GeoIpReport? report = await Check(Named, new Folder().With(GeoIpTestLists.IpFirePair(Made)), new Offer(GeoIpTestLists.IpFirePair(Made.AddDays(30))));
        Assert.Equal(GeoIpState.UpdateAvailable, report!.State);
        Assert.True(report.CountsOn);
        Assert.Equal("Update the list of countries", report.ButtonText);
    }

    [Fact]
    public async Task AnOfferThatIsNotAListTheProxyCanReadIsNotOfferedAtAll()
    {
        GeoIpFiles bad = new(GeoIpTestLists.Make(false, Made.AddDays(30), ranges: 10), GeoIpTestLists.Make(true, Made.AddDays(30)), GeoIpFiles.FromInstalled);   // too few ranges
        GeoIpReport? report = await Check(Named, new Folder().With(GeoIpTestLists.IpFirePair(Made)), new Offer(bad));
        Assert.Equal(GeoIpState.Current, report!.State);
        Assert.False(report.Fixable);
    }

    [Theory]
    [InlineData(typeof(UnsafePathException))]                       // an install others can change (a development build): never used
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(InvalidOperationException))]                // lists that are not the pinned ones
    [InlineData(typeof(System.Security.SecurityException))]
    public async Task ASourceThatCannotBeReadIsNothingToOfferAndNotAnError(Type problem)
    {
        Exception throws = (Exception)Activator.CreateInstance(problem, "no")!;
        GeoIpReport? report = await Check(Unnamed, new Folder(), new Offer(null, throws));
        Assert.Equal(GeoIpState.NotThere, report!.State);
        Assert.False(report.Fixable);
    }

    [Fact]
    public async Task AnUnexpectedFailureOfTheSourceIsNotHiddenAsNothingToOffer()
    {
        _ = await Assert.ThrowsAsync<DivideByZeroException>(() => Check(Unnamed, new Folder(), new Offer(null, new DivideByZeroException())));
    }

    [Fact]
    public async Task ACancelledCheckStopsInsteadOfPretendingNothingCanBeHad()
    {
        using CancellationTokenSource cancel = new();
        await cancel.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GeoIpCheck.ReadAsync(Unnamed, new Folder(), new CancelledSource(), Root, Now, cancel.Token));
    }

    private sealed class CancelledSource : IGeoIpSource
    {
        public Task<GeoIpFiles?> FetchAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            return Task.FromResult<GeoIpFiles?>(null);
        }
    }

    [Fact]
    public async Task AFolderThatCannotBeReadMeansTheStateIsNotKnownAndNothingIsOffered()
    {
        Folder folder = new() { Throws = new IOException("access denied") };
        Assert.Null(await Check(Named, folder, new Offer(GeoIpTestLists.IpFirePair(Made))));
        Assert.True(folder.HeadReads >= 1);   // it did try
    }

    [Fact]
    public async Task SettingsThatCouldNotBeReadGiveNoReportAndAskNobody()
    {
        Offer offer = new(GeoIpTestLists.IpFirePair(Made));
        Folder folder = new();
        Assert.Null(await Check(null, folder, offer));
        Assert.Equal(0, offer.Fetches);
        Assert.Equal(0, folder.HeadReads);
    }

    [Fact]
    public async Task OnlyTheStartOfEachListIsReadForTheReport()
    {
        // Folder.Read throws: a report that read a whole 26 MB pair on the window's behalf would fail here
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(Made);
        Assert.NotNull(await Check(Named, new Folder().With(pair), new Offer(pair)));
    }
}
