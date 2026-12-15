// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;

namespace PuddleJumper.Core;

/// <summary>
/// A version of Puddle Jumper as its release tags write it (issue #111): three numbers and, for a pre-release, a label (0.9.2, 0.8.0-beta). Only this shape is
/// accepted, each number at most four digits and the label short, so nothing read from the internet can be more than a version. Ordered as Semantic
/// Versioning 2.0.0 orders versions (its section 11): a pre-release comes before the release with the same numbers.
/// </summary>
public sealed class ReleaseVersion : IComparable<ReleaseVersion>, IEquatable<ReleaseVersion>
{
    // every shape here ends at \z, not $, which would also let a final line break through
    private static readonly Regex Shape = new(
        "^(0|[1-9][0-9]{0,3})[.](0|[1-9][0-9]{0,3})[.](0|[1-9][0-9]{0,3})(?:-([0-9A-Za-z-]+(?:[.][0-9A-Za-z-]+)*))?\\z",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>The longest label (the part after the dash) that is accepted.</summary>
    internal const int MostLabel = 32;

    private readonly string[] _label;

    private ReleaseVersion(int major, int minor, int patch, string[] label)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        _label = label;
        Text = string.Create(CultureInfo.InvariantCulture, $"{major}.{minor}.{patch}") + (label.Length == 0 ? string.Empty : "-" + string.Join('.', label));
    }

    /// <summary>The first number.</summary>
    public int Major { get; }

    /// <summary>The second number.</summary>
    public int Minor { get; }

    /// <summary>The third number.</summary>
    public int Patch { get; }

    /// <summary>True for a pre-release (a label such as beta).</summary>
    public bool IsPreRelease => _label.Length > 0;

    /// <summary>The version as it is shown: 0.9.2, or 0.8.0-beta.</summary>
    public string Text { get; }

    /// <summary>Reads <paramref name="text"/> as a version; false, with null, for anything that is not exactly the shape above.</summary>
    public static bool TryParse(string? text, out ReleaseVersion? version)
    {
        version = null;
        if (string.IsNullOrEmpty(text) || text.Length > 14 + 1 + MostLabel) { return false; }
        Match m;
        try { m = Shape.Match(text); }
        catch (RegexMatchTimeoutException) { return false; }
        if (!m.Success) { return false; }
        string[] label = m.Groups[4].Success ? m.Groups[4].Value.Split('.') : [];
        if (m.Groups[4].Success && m.Groups[4].Value.Length > MostLabel) { return false; }
        foreach (string part in label)
        {
            if (part.Length > 1 && part[0] == '0' && part.All(char.IsAsciiDigit)) { return false; }   // no leading zeros in a number (section 9)
        }
        version = new ReleaseVersion(Number(m.Groups[1].Value), Number(m.Groups[2].Value), Number(m.Groups[3].Value), label);
        return true;
    }

    private static int Number(string digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>Semantic Versioning's order (section 11): numbers first; then a pre-release before a release; then label part by part.</summary>
    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) { return 1; }
        int c = Major.CompareTo(other.Major);
        if (c == 0) { c = Minor.CompareTo(other.Minor); }
        if (c == 0) { c = Patch.CompareTo(other.Patch); }
        if (c != 0) { return c; }
        if (_label.Length == 0 && other._label.Length == 0) { return 0; }
        if (_label.Length == 0) { return 1; }          // a release comes after its own pre-releases
        if (other._label.Length == 0) { return -1; }
        for (int i = 0; i < Math.Min(_label.Length, other._label.Length); i++)
        {
            c = ComparePart(_label[i], other._label[i]);
            if (c != 0) { return c; }
        }
        return _label.Length.CompareTo(other._label.Length);   // more parts, with all before equal, is the later one
    }

    private static int ComparePart(string a, string b)
    {
        bool an = a.All(char.IsAsciiDigit), bn = b.All(char.IsAsciiDigit);
        if (an && bn) { return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b); }   // numbers, without leading zeros, by size
        if (an != bn) { return an ? -1 : 1; }   // a number comes before a word
        return Math.Sign(string.CompareOrdinal(a, b));   // words in ASCII order
    }

    /// <summary>True when <paramref name="other"/> is the same version.</summary>
    public bool Equals(ReleaseVersion? other) => other is not null && CompareTo(other) == 0;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ReleaseVersion other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text);

    /// <inheritdoc />
    public override string ToString() => Text;

    /// <summary>True when <paramref name="a"/> comes after <paramref name="b"/>.</summary>
    public static bool operator >(ReleaseVersion a, ReleaseVersion b) => a is not null && a.CompareTo(b) > 0;

    /// <summary>True when <paramref name="a"/> comes before <paramref name="b"/>.</summary>
    public static bool operator <(ReleaseVersion a, ReleaseVersion b) => b is not null && b.CompareTo(a) > 0;

    /// <summary>True when <paramref name="a"/> is the same version as <paramref name="b"/> or comes after it.</summary>
    public static bool operator >=(ReleaseVersion a, ReleaseVersion b) => !(a < b);

    /// <summary>True when <paramref name="a"/> is the same version as <paramref name="b"/> or comes before it.</summary>
    public static bool operator <=(ReleaseVersion a, ReleaseVersion b) => !(a > b);

    /// <summary>True when the two are the same version.</summary>
    public static bool operator ==(ReleaseVersion? a, ReleaseVersion? b) => a is null ? b is null : a.Equals(b);

    /// <summary>True when the two are not the same version.</summary>
    public static bool operator !=(ReleaseVersion? a, ReleaseVersion? b) => !(a == b);
}

/// <summary>
/// The one request Puddle Jumper makes to the internet (issue #111): the repository's list of releases, GitHub's Atom feed, read to find the newest version.
/// The feed lists pre-releases (every 0.9.x is one), which GitHub's "latest release" leaves out, and is not under the API's limit on requests. It sends a
/// plain User-Agent and nothing else: no cookies, no sign-in, nothing that tells one PC from another. It follows at most three redirects and only to
/// github.com, takes at most 1 MB and 20 seconds, and reads nothing but versions of the expected shape. Nothing is downloaded or installed; the app only
/// says a newer version is out and opens a fixed page. See docs/decisions.md (15 Dec 2026).
/// </summary>
public static class ReleaseFeed
{
    /// <summary>The one address asked.</summary>
    public const string Address = "https://github.com/sgc-labs/PuddleJumper/releases.atom";

    /// <summary>What every release tag of the app starts with.</summary>
    public const string TagPrefix = "puddle-jumper-v";

    /// <summary>The only host a request or a redirect may go to.</summary>
    internal const string Host = "github.com";

    /// <summary>What the request names itself: the program's name and nothing more.</summary>
    internal const string UserAgent = "PuddleJumper";

    /// <summary>The most the feed may be.</summary>
    internal const int MostBytes = 1 << 20;

    /// <summary>The most redirects followed.</summary>
    internal const int MostRedirects = 3;

    /// <summary>The most entries read.</summary>
    internal const int MostEntries = 200;

    /// <summary>The longest the whole request, redirects and body, may take.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private const string Atom = "http://www.w3.org/2005/Atom";

    private static readonly Regex LinkShape = new(
        "^https://github[.]com/(?i:sgc-labs/PuddleJumper)/releases/tag/" + TagPrefix + "(?<v>[^/?#]+)\\z",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));

    private static readonly Regex IdShape = new(
        "^tag:github[.]com,2008:Repository/[0-9]{1,15}/" + TagPrefix + "(?<v>[^/?#]+)\\z",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,                              // followed by hand, and only to github.com
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,     // nothing asked for but the page itself
        Credentials = null,
        PreAuthenticate = false,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        PooledConnectionLifetime = TimeSpan.FromMinutes(1),
    }, disposeHandler: true)
    {
        Timeout = Limit,
        MaxResponseContentBufferSize = MostBytes,   // a second guard: the body is read as a stream below, never buffered whole by the client
    };

    /// <summary>The newest version the feed lists, or null when it cannot be read or lists none (offline, an error, an odd answer).</summary>
    /// <remarks>Asked on a thread of its own: the first request looks up this PC's proxy settings before it waits for anything, and that can take seconds, with the window that asked standing still.</remarks>
    /// <param name="cancel">Ends the request; a cancel asked for is thrown.</param>
    public static Task<ReleaseVersion?> NewestAsync(CancellationToken cancel = default) => Task.Run(() => NewestAsync(Http, Limit, cancel), cancel);

    /// <summary>The rule of <see cref="NewestAsync(CancellationToken)"/>, with what sends the requests and the time limit given (for the tests).</summary>
    internal static async Task<ReleaseVersion?> NewestAsync(HttpMessageInvoker http, TimeSpan limit, CancellationToken cancel)
    {
        string? text = await FetchAsync(http, limit, cancel).ConfigureAwait(false);
        return text is null ? null : await Task.Run(() => Newest(text), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>The feed's text, or null. Only github.com is asked, by https, at most <see cref="MostRedirects"/> redirects deep, within the limits above.</summary>
    internal static async Task<string?> FetchAsync(HttpMessageInvoker http, TimeSpan limit, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(http);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(limit);   // the client's own timeout ends at the headers; this one covers every redirect and the body too
        try
        {
            Uri at = new(Address);
            for (int hop = 0; hop <= MostRedirects; hop++)
            {
                using HttpRequestMessage request = new(HttpMethod.Get, at);
                request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                // an HttpClient would otherwise read the whole body before it returns (its SendAsync waits for the content); the headers are enough here,
                // and the body is read below, at most MostBytes of it
                using HttpResponseMessage response = await (http is HttpClient client
                    ? client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                    : http.SendAsync(request, timeout.Token)).ConfigureAwait(false);
                if (IsRedirect(response.StatusCode))
                {
                    if (Allowed(at, response.Headers.Location) is not { } next) { return null; }
                    at = next;
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK) { return null; }
                if (response.Content.Headers.ContentLength > MostBytes) { return null; }
                using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                using MemoryStream page = new();
                byte[] buffer = new byte[16384];
                int read;
                while ((read = await body.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
                {
                    if (page.Length + read > MostBytes) { return null; }
                    page.Write(buffer, 0, read);
                }
                return System.Text.Encoding.UTF8.GetString(page.GetBuffer(), 0, (int)page.Length);
            }
            return null;   // too many redirects
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or InvalidOperationException or UriFormatException or NotSupportedException)
        {
            cancel.ThrowIfCancellationRequested();   // a cancel the caller asked for is theirs to see
            return null;
        }
    }

    private static bool IsRedirect(HttpStatusCode code) => code is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
        or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    /// <summary>Where a redirect leads, when it is https on github.com's usual port; null for anywhere else.</summary>
    internal static Uri? Allowed(Uri from, Uri? location)
    {
        if (location is null) { return null; }
        Uri to = location.IsAbsoluteUri ? location : new Uri(from, location);
        return to.Scheme == Uri.UriSchemeHttps && string.Equals(to.Host, Host, StringComparison.OrdinalIgnoreCase) && to.IsDefaultPort
            && string.IsNullOrEmpty(to.UserInfo) ? to : null;
    }

    /// <summary>
    /// The newest version an Atom feed of the repository's releases lists, or null. An entry counts only when its link (the release's page) or its id (GitHub's
    /// tag: name) names this repository and a tag of the form puddle-jumper-v and a version; when both are there they must agree. No document type, no
    /// entities, no outside files; at most <see cref="MostEntries"/> entries.
    /// </summary>
    public static ReleaseVersion? Newest(string? feed)
    {
        if (string.IsNullOrEmpty(feed) || feed.Length > MostBytes) { return null; }
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MostBytes,
            MaxCharactersFromEntities = 1024,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };
        try
        {
            using StringReader text = new(feed);
            using XmlReader xml = XmlReader.Create(text, settings);
            if (xml.MoveToContent() != XmlNodeType.Element || xml.LocalName != "feed" || xml.NamespaceURI != Atom) { return null; }
            ReleaseVersion? newest = null;
            int entries = 0;
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.Depth != 1 || xml.LocalName != "entry" || xml.NamespaceURI != Atom) { continue; }
                if (++entries > MostEntries) { break; }
                if (ReadEntry(xml) is { } found && (newest is null || found > newest)) { newest = found; }
            }
            return newest;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The version one entry names, or null; leaves the reader at the entry's end.</summary>
    private static ReleaseVersion? ReadEntry(XmlReader xml)
    {
        string? id = null, link = null;
        bool otherLink = false;
        if (xml.IsEmptyElement) { return null; }
        int depth = xml.Depth;
        xml.Read();
        while (!xml.EOF && xml.Depth > depth)
        {
            if (xml.NodeType != XmlNodeType.Element) { xml.Read(); continue; }
            if (xml.NamespaceURI == Atom && xml.LocalName == "id")
            {
                if (id is not null) { return null; }   // two ids: not the shape expected
                id = xml.ReadElementContentAsString().Trim();   // leaves the reader on what follows
                continue;
            }
            if (xml.NamespaceURI == Atom && xml.LocalName == "link" && (xml.GetAttribute("rel") ?? "alternate") == "alternate")
            {
                if (link is null) { link = xml.GetAttribute("href") ?? string.Empty; } else { otherLink = true; }
            }
            xml.Skip();
        }
        if (otherLink) { return null; }   // two pages for one entry: not the shape expected
        ReleaseVersion? fromLink = Version(LinkShape, link), fromId = Version(IdShape, id);
        if (link is not null && fromLink is null) { return null; }   // a page that is not one of this repository's releases
        if (id is not null && fromId is null && fromLink is null) { return null; }
        if (fromLink is not null && fromId is not null && fromLink != fromId) { return null; }
        return fromLink ?? fromId;
    }

    private static ReleaseVersion? Version(Regex shape, string? text)
    {
        if (text is null || text.Length > 200) { return null; }
        Match m;
        try { m = shape.Match(text); }
        catch (RegexMatchTimeoutException) { return null; }
        return m.Success && ReleaseVersion.TryParse(m.Groups["v"].Value, out ReleaseVersion? v) ? v : null;
    }
}
