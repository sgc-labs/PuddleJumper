// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core;

/// <summary>One option of a torrc: its name without the "+" or "/" tor allows before it, and its value ("" for none).</summary>
public readonly record struct TorrcLine(string Option, string Value)
{
    /// <summary>True when this line sets <paramref name="option"/>. Tor does not look at the case of a name.</summary>
    public bool Is(string option) => string.Equals(Option, option, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Reads the lines of a torrc by the rules of tor's own reader (parse_config_line_from_str_verbose in tor's src/lib/encoding/confline.c and
/// unescape_string in cstring.c; the manual's "THE CONFIGURATION FILE FORMAT"). An unquoted value ends at the line's end or at a "#"; a
/// backslash at the end of a line carries it on to the next. A quoted value ends at its closing quote and may hold "#" and C-style escapes.
/// </summary>
public static class Torrc
{
    private const char Quote = '"', Escape = '\\', Comment = '#', LineEnd = '\n';

    /// <summary>The lines of <paramref name="text"/> in order.</summary>
    /// <param name="whole">False when a quoted value is not one tor takes. Tor refuses such a file; the lines before it are still
    /// given.</param>
    public static IReadOnlyList<TorrcLine> Read(string text, out bool whole)
    {
        ArgumentNullException.ThrowIfNull(text);
        string all = text.Replace("\r", string.Empty, StringComparison.Ordinal);   // as tor does on Windows
        List<TorrcLine> lines = [];
        int at = 0;
        while (true)
        {
            while (at < all.Length && (IsSpace(all[at]) || all[at] == Comment))
            {
                if (all[at] == Comment) { SkipLine(all, ref at); }
                else { at++; }
            }
            if (at >= all.Length)
            {
                whole = true;
                return lines;
            }
            int start = at;
            while (at < all.Length && !IsSpace(all[at]) && all[at] != Comment && !CarriesOn(all, at)) { at++; }
            string option = all[start..at];
            while (at < all.Length && all[at] is ' ' or '\t') { at++; }
            string? value = at < all.Length && all[at] == Quote ? Quoted(all, ref at) : Plain(all, ref at);
            if (value is null)
            {
                whole = false;
                return lines;
            }
            int end = value.IndexOf('\0', StringComparison.Ordinal);   // a text ends there in tor
            if (end >= 0) { value = value[..end]; }
            bool cleared = option[..Math.Min(1, option.Length)] == "/";   // "/Option" takes away the lines before it
            if (cleared || option.StartsWith('+')) { option = option[1..]; }
            lines.Add(new TorrcLine(option, cleared ? string.Empty : value));
        }
    }

    private static string Plain(string all, ref int at)
    {
        int start = at;
        bool carriedOn = false;
        while (at < all.Length && all[at] != LineEnd && (all[at] != Comment || carriedOn))
        {
            if (CarriesOn(all, at))
            {
                carriedOn = true;
                at += 2;
            }
            else if (all[at] == Comment)   // in a value carried on, a comment is passed over with the end of its line
            {
                SkipLine(all, ref at);
                if (at < all.Length) { at++; }
            }
            else { at++; }
        }
        int end = at;
        while (end > start && IsSpace(all[end - 1])) { end--; }
        return carriedOn ? Joined(all[start..end]) : all[start..end];
    }

    /// <summary>
    /// A value carried on, in one piece. Its end was trimmed first, as tor does, so a backslash before nothing but space stays in it.
    /// </summary>
    private static string Joined(string value)
    {
        StringBuilder joined = new();
        int at = 0;
        while (at < value.Length)
        {
            if (CarriesOn(value, at)) { at += 2; }
            else if (value[at] == Comment)
            {
                SkipLine(value, ref at);
                if (at < value.Length) { at++; }
            }
            else { _ = joined.Append(value[at++]); }
        }
        return joined.ToString();
    }

    /// <summary>
    /// A quoted value, or null for one tor refuses: not closed on its line, an escape it does not know, or something after it that is not a
    /// comment.
    /// </summary>
    private static string? Quoted(string all, ref int at)
    {
        using MemoryStream value = new();   // an escape gives one byte, and tor's texts are UTF-8
        int i = at + 1, plain = i;
        while (true)
        {
            if (i >= all.Length || all[i] == LineEnd) { return null; }
            if (all[i] is not (Quote or Escape))
            {
                i++;
                continue;
            }
            value.Write(Encoding.UTF8.GetBytes(all[plain..i]));
            if (all[i] == Quote) { break; }
            if (Unescape(all, ref i) is not { } one) { return null; }
            value.WriteByte(one);
            plain = i;
        }
        i++;
        while (i < all.Length && all[i] is ' ' or '\t') { i++; }
        if (i < all.Length && all[i] is not (LineEnd or Comment)) { return null; }
        at = i;
        return Encoding.UTF8.GetString(value.ToArray());
    }

    /// <summary>The byte an escape stands for, moving <paramref name="i"/> past it; null for one tor does not know.</summary>
    private static byte? Unescape(string all, ref int i)
    {
        char kind = i + 1 < all.Length ? all[i + 1] : LineEnd;
        i += 2;
        switch (kind)
        {
            case 'n': return (byte)'\n';
            case 'r': return (byte)'\r';
            case 't': return (byte)'\t';
            case Quote or Escape or '\'': return (byte)kind;
            case 'x' or 'X':
                if (i + 2 > all.Length || !char.IsAsciiHexDigit(all[i]) || !char.IsAsciiHexDigit(all[i + 1])) { return null; }
                i += 2;
                return Convert.ToByte(all[(i - 2)..i], 16);
            case >= '0' and <= '7':
                int number = kind - '0';
                for (int more = 0; more < 2 && i < all.Length && all[i] is >= '0' and <= '7'; more++) { number = (number * 8) + all[i++] - '0'; }
                return number <= 255 ? (byte)number : null;
            default: return null;
        }
    }

    private static void SkipLine(string all, ref int at)
    {
        while (at < all.Length && all[at] != LineEnd) { at++; }
    }

    private static bool CarriesOn(string all, int at) => all[at] == Escape && at + 1 < all.Length && all[at + 1] == LineEnd;

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f';
}
