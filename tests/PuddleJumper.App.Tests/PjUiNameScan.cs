// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Finds the words a document uses to name something a person presses or ticks, in the ways the Puddle Jumper documents really do it, and says which are not a real name.
/// It is built for few false alarms: a phrase is checked only where the document's own convention marks it as a name (see <see cref="Scan"/>), and what the app says in
/// a sentence (a status, a note) is not a name.
/// </summary>
internal static class UiNameScan
{
    /// <summary>One name a document gives that the program does not have.</summary>
    /// <param name="File">The document.</param>
    /// <param name="Line">Its line, from 1.</param>
    /// <param name="Name">The name as the document writes it.</param>
    /// <param name="Why">The convention that marked it as a name.</param>
    /// <param name="Button">True when the convention says it is something a person presses or ticks, so only a button, switch or menu entry would do.</param>
    internal sealed record Hit(string File, int Line, string Name, string Why, bool Button = false)
    {
        public override string ToString() => Button
            ? $"{File}:{Line}: \"{Name}\" ({Why}) is not the name of any button, switch or menu entry in the app"
            : $"{File}:{Line}: \"{Name}\" ({Why}) is not the name of any button, switch, menu entry, title or heading in the app";
    }

    /// <summary>What a scan found.</summary>
    /// <param name="Hits">The names that are not real.</param>
    /// <param name="Looked">The names that were looked up (real or not), so that a scan that checks nothing is noticed.</param>
    internal sealed record Result(IReadOnlyList<Hit> Hits, IReadOnlyList<string> Looked)
    {
        /// <summary>How many names were looked up.</summary>
        internal int Checked => Looked.Count;
    }

    /// <summary>The names the app has are short (a handful of words); a marked phrase of more words is a sentence, not a name, and is neither looked up nor reported.</summary>
    private const int MostWordsInAName = 10;

    private const RegexOptions Plain = RegexOptions.CultureInvariant;

    /// <summary>Said after an unquoted name, where the sentence goes on: "press Set up and then ..." names Set up, "press Save a support report" does not.</summary>
    private static readonly HashSet<string> Connectors = new(StringComparer.Ordinal)
    {
        "then", "or", "and", "in", "to", "on", "beside", "while", "when", "if", "at", "from", "for", "once", "so", "again", "first", "as", "with", "before", "after", "until", "which", "but",
    };

    /// <summary>Keys a person presses, which are not buttons of the app.</summary>
    private static readonly HashSet<string> Keys = new(StringComparer.Ordinal) { "Enter", "Esc", "Escape", "Tab", "Space", "Backspace", "Ctrl", "Alt", "Shift" };

    /// <summary>The pages of Windows' own Settings, which a path such as "Settings > Apps" goes through: not this app's.</summary>
    private static readonly HashSet<string> WindowsSettingsPages = new(StringComparer.Ordinal) { "Apps", "Accessibility", "System", "Network & internet", "Time & language", "Personalisation", "Personalization" };

    private static readonly Regex Token = new(@"\*\*(?<b>[^*]+)\*\*|""(?<q>[^""]+)""", Plain);

    /// <summary>What comes just before a name that marks it as one: "press", "choose", "tick", "one button,", "a switch", "the tray menu also has".</summary>
    private static readonly Regex Before = new(
        @"(?i:(?:press(?:ing|ed|es)?|choos(?:e|es|ing)|tick(?:s|ing|ed)?|click(?:s|ing|ed)?|buttons?|switch|entry|menu (?:also )?has|offers?)),?:?\s+(?:(?i:then|the|on|called|named|one|a)\s+)*$", Plain);

    /// <summary>What comes just after a name that says it is a thing a person presses: "button", "is also a button", "switch". Such a name is held to the buttons.</summary>
    private static readonly Regex AfterControlWord = new(
        @"^[,)]?\s*(?:(?:is|are|also|a|an|one|and|action|its|own)\s+){0,4}?(?:buttons?|switch)\b", Plain);

    /// <summary>What comes just after a name that says where it is: "in Settings", "shows in the tray menu". The place may hold a heading or a label as well, so such a name is held to every name.</summary>
    private static readonly Regex AfterPlace = new(
        @"^[,)]?\s*(?:(?:(?:shows?|appears?|is|are|sits?|only|also|stays?|goes?)\s+){0,3}(?:in|on|from)\s+(?:the\s+)?(?:tray menu|tray|\*{0,2}Settings\*{0,2}|About|window|main window|footer)\b|(?:(?:shows?|appears?|is|are)\s+)(?:there|here)\b)", Plain);

    /// <summary>One bold or quoted text in a sentence, and what marked it as a name (<see cref="Why"/> is null when nothing did).</summary>
    private sealed record Marked(Match M, string Raw, string Key, bool Bold, string? Why, bool Button);

    /// <summary>What joins a second name to a first one that was marked: "press Settings, then Remove ...", "A or B", "A, B and C".</summary>
    private static readonly Regex Joins = new(@"^\s*(?:\([^)]*\))?\s*(?:,\s*(?:or|and|then)?|or|and|then)\s*(?:press\s+)?$", Plain | RegexOptions.IgnoreCase);

    /// <summary>An unquoted name after a verb of pressing: "press Set up", "choose More info", "Buttons: Cancel".</summary>
    private static readonly Regex Unquoted = new(@"(?i:\b(?:press(?:ing|ed|es)?|choos(?:e|es|ing)|tick(?:s|ing)?|click(?:s|ing)?|buttons?:))\s+(?:(?i:then|the)\s+)*(?=[A-Z])", Plain);

    private static readonly Regex ChainedName = new(@"^(?i:(?:or|and|then)\s+(?:press\s+)?)(?=[A-Z])", Plain);

    private static readonly Regex Path = new(@"(?<windows>Windows' )?\bSettings(?<rest>(?: > [A-Za-z][^>,.;:()\n]*)+)", Plain);

    private static readonly Regex ButtonsAre = new(@"\b[Tt]he buttons are(?: named as in the app)?:?\s+(?<list>[^\n]+?)\.(?:\s|$)", Plain);

    private static readonly Regex Sketch = new(@"\[ (?<n>[A-Za-z][^\]\[]*?) \]", Plain);

    private static readonly Regex Sentences = new(@"(?<=[.!?])\s+(?=[A-Z*""])", Plain);

    private static readonly Regex NewBlock = new(@"^\s*(?:$|[-*+]\s|\d+\.\s|#|>|\||```)", Plain);

    private static readonly Regex TableRule = new(@"^\|\s*:?-{3,}", Plain);

    /// <summary>A name in the form it is compared in: no quotes or bold marks, no trailing full stop, comma or ellipsis, one space between words, a straight apostrophe.</summary>
    internal static string Key(string name)
    {
        string s = name.Replace('\u2019', '\'').Replace("...", "\u2026", StringComparison.Ordinal).Trim().Trim('*', '"', '`', '\u201C', '\u201D', '(').Trim();
        while (s.Length > 0 && (s[^1] is '\u2026' or '.' or ':' or ',' or ';' or ')' || char.IsWhiteSpace(s[^1]))) { s = s[..^1]; }
        return Regex.Replace(s, @"\s+", " ", Plain);
    }

    /// <summary>
    /// Looks for names in a document, by the conventions the Puddle Jumper documents use: bold or quoted text beside a word that says it is a control
    /// (<c>press **X**</c>, <c>one button, **X**</c>, <c>"X" in the tray menu</c>, <c>**X** in Settings</c>, <c>**X** is also a button</c>), bold text that is a real name
    /// with words added or taken away, a name after "press" or "choose" with no marks, <c>Settings &gt; X</c> paths, the cells of a table column called Button, Buttons or Action,
    /// <c>The buttons are X, Y and Z</c>, and <c>[ X ]</c> in a sketch. Text in `code marks` is not looked at, nor is a sentence about the Chappa'ai app (Midway before sgc-labs/Chappaai#318) that does not say Puddle Jumper.
    /// A name must start with a capital letter (what the app says in a sentence, or a lower-case word in quotes, is not a name).
    /// </summary>
    /// <param name="file">The document's name, for the report.</param>
    /// <param name="text">The document.</param>
    /// <param name="names">The real names, each in the form <see cref="Key"/> gives: buttons, headings, titles.</param>
    /// <param name="onlySentencesNamingTheApp">True for a document about something else as well (the repository's front page is Chappa'ai's): only the sentences that say "Puddle Jumper" are looked at.</param>
    /// <param name="buttonNames">The names of what is pressed or ticked, a part of <paramref name="names"/>. A name the document marks as pressed (after "press", "choose", "tick", before "button" or
    /// "switch", in a column of buttons, as "The buttons are", in a sketch) is held to these, so a heading is not taken for a button. Without them, every name is held to <paramref name="names"/>.</param>
    internal static Result Scan(string file, string text, IReadOnlySet<string> names, bool onlySentencesNamingTheApp = false, IReadOnlySet<string>? buttonNames = null)
    {
        List<Hit> hits = [];
        List<string> looked = [];
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        IReadOnlySet<string> pressed = buttonNames ?? names;
        bool IsReal(string key) => names.Contains(key) || PjUiNames.WindowsOwned.Contains(key);
        bool IsPressed(string key) => pressed.Contains(key) || PjUiNames.WindowsOwned.Contains(key);

        // the line a name is on: the first of the block's lines that has it (a paragraph is wrapped), else the block's first
        int LineOf(int first, int last, string name)
        {
            string probe = name.Length > 12 ? name[..12] : name;
            for (int n = first; n <= last; n++)
            {
                if (lines[n - 1].Replace("...", "\u2026", StringComparison.Ordinal).Contains(probe, StringComparison.Ordinal)) { return n; }
            }
            return first;
        }

        void Check(int first, int last, string raw, string why, bool button)
        {
            string key = Key(raw);
            if (key.Length == 0 || !char.IsUpper(key[0]) || key.Split(' ').Length > MostWordsInAName) { return; }
            looked.Add(key);
            Func<string, bool> real = button ? IsPressed : IsReal;
            if (real(key)) { return; }
            // "Start sharing, Pause sharing and Continue sharing" in one set of marks: each is a name
            string[] parts = Regex.Split(key, @",\s+(?:and\s+|or\s+)?|\s+and\s+|\s+or\s+", Plain);
            if (parts.Length > 1 && parts.All(p => real(Key(p)))) { return; }
            hits.Add(new Hit(file, LineOf(first, last, key), key, why, button));
        }

        bool fenced = false;
        List<int>? buttonColumns = null;
        string[] header = [];
        int i = 0;
        while (i < lines.Length)
        {
            int number = i + 1;
            string line = lines[i];
            string trimmed = line.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; i++; continue; }
            if (fenced)
            {
                foreach (Match m in Sketch.Matches(line)) { Check(number, number, m.Groups["n"].Value, "a button drawn as [ ... ] in a sketch", true); }
                i++;
                continue;
            }

            if (trimmed.StartsWith('|'))
            {
                string[] cells = trimmed.Trim('|').Split('|', StringSplitOptions.TrimEntries);
                if (TableRule.IsMatch(trimmed))
                {
                    // the row above was the header: the column called Button, Buttons or Action holds names
                    buttonColumns = [.. header.Select((h, c) => (h, c)).Where(x => x.h is "Button" or "Buttons" or "Action" or "Actions").Select(x => x.c)];
                }
                else if (buttonColumns is { Count: > 0 })
                {
                    foreach (int c in buttonColumns.Where(c => c < cells.Length))
                    {
                        string cell = Regex.Replace(cells[c].Replace("...", "\u2026", StringComparison.Ordinal), @"\([^)]*\)", string.Empty, Plain).Replace("**", string.Empty, StringComparison.Ordinal).Trim();
                        if (cell.Length == 0 || cell is "none" or "-" or "\u2013") { continue; }
                        foreach (string part in Regex.Split(cell, @",\s+|\s+and\s+|\s+/\s+", Plain)) { Check(number, number, part, "a cell in a column of buttons", true); }
                    }
                }
                if (!TableRule.IsMatch(trimmed) && buttonColumns is null) { header = cells; }
                Block(number, number, line);
                i++;
                continue;
            }
            buttonColumns = null;
            header = [];
            if (trimmed.Length == 0) { i++; continue; }

            // a paragraph or a list item, which a long one wraps over several lines
            int end = i;
            string block = line;
            while (end + 1 < lines.Length && !NewBlock.IsMatch(lines[end + 1])) { end++; block += " " + lines[end].Trim(); }
            Block(number, end + 1, block);
            i = end + 1;
        }
        return new Result([.. hits.DistinctBy(h => (h.Line, h.Name))], looked);

        void Block(int first, int last, string block)
        {
            string work = Regex.Replace(block, "`[^`]*`", m => new string(' ', m.Length), Plain).Replace("...", "\u2026", StringComparison.Ordinal);
            IEnumerable<string> segments = onlySentencesNamingTheApp ? Sentences.Split(work) : [work];
            foreach (string segment in segments)
            {
                if (onlySentencesNamingTheApp && !segment.Contains("Puddle Jumper", StringComparison.Ordinal)) { continue; }
                // the Chappa'ai app (Midway before sgc-labs/Chappaai#318) has names of its own
                if ((segment.Contains("Chappa'ai", StringComparison.Ordinal) || segment.Contains("Midway", StringComparison.Ordinal)) && !segment.Contains("Puddle Jumper", StringComparison.Ordinal)) { continue; }
                Segment(segment, (raw, why, button) => Check(first, last, raw, why, button), IsReal, IsPressed, names);
            }
        }
    }

    private static void Segment(string seg, Action<string, string, bool> check, Func<string, bool> real, Func<string, bool> pressed, IReadOnlySet<string> names)
    {
        // marked text: bold, or in straight quotes (when they pair up)
        bool quotesPair = seg.Count(c => c == '"') % 2 == 0;
        List<Marked> marked = [];
        foreach (Match m in Token.Matches(seg))
        {
            bool bold = m.Groups["b"].Success;
            string raw = bold ? m.Groups["b"].Value : m.Groups["q"].Value;
            string key = Key(raw);
            if (!bold && !quotesPair || key.Length == 0 || !char.IsUpper(key[0]) || key.Contains(" > ", StringComparison.Ordinal) || key.Split(' ').Length > MostWordsInAName)
            {
                marked.Add(new Marked(m, raw, string.Empty, bold, null, false));
                continue;
            }
            string? why = null;
            bool button = false;
            if (Before.IsMatch(seg[..m.Index])) { why = "named after press, choose, tick or button"; button = true; }
            else if (AfterControlWord.IsMatch(seg[(m.Index + m.Length)..])) { why = "named as a button or a switch"; button = true; }
            else if (AfterPlace.IsMatch(seg[(m.Index + m.Length)..])) { why = "named as in Settings, About, the window or the tray menu"; }
            else if (bold && !real(key) && !EndsAsASentence(raw) && NearMiss(key, names) is { } near) { why = $"a real name with words added or taken away (the app says \"{near}\")"; }
            marked.Add(new Marked(m, raw, key, bold, why, button));
        }
        // a list of controls: "A, B and C in the tray menu" marks A and B as well as C, and "press A or B" marks B; a name in the list is held to what the one that marked it is held to
        for (int k = marked.Count - 1; k >= 1; k--)
        {
            Marked earlier = marked[k - 1];
            Marked later = marked[k];
            if (earlier.Key.Length == 0 || later.Key.Length == 0 || !Joins.IsMatch(seg[(earlier.M.Index + earlier.M.Length)..later.M.Index])) { continue; }
            if (earlier.Why is null && later.Why is not null) { marked[k - 1] = earlier with { Why = "named in a list of controls", Button = later.Button }; }
        }
        for (int k = 1; k < marked.Count; k++)
        {
            Marked earlier = marked[k - 1];
            Marked later = marked[k];
            if (earlier.Why is not null && later.Why is null && later.Key.Length > 0 && Joins.IsMatch(seg[(earlier.M.Index + earlier.M.Length)..later.M.Index])) { marked[k] = later with { Why = "named in a list of controls", Button = earlier.Button }; }
        }
        foreach (Marked x in marked.Where(x => x.Why is not null)) { check(x.Raw, x.Why!, x.Button); }

        // an unmarked name after "press", "choose" or "tick": the longest real name there is, and where the sentence then goes on is the test
        string plain = seg.Replace("**", string.Empty, StringComparison.Ordinal);
        foreach (Match m in Unquoted.Matches(plain))
        {
            string rest = plain[(m.Index + m.Length)..];
            bool hard = true;   // the first name must be real; a name that follows "then" or "or" is looked at only when it is
            while (true)
            {
                string[] words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0 || Keys.Contains(Key(words[0]))) { break; }
                int accepted = 0;
                for (int n = Math.Min(MostWordsInAName, words.Length); n >= 1 && accepted == 0; n--)
                {
                    string last = words[n - 1];
                    bool ends = n == words.Length || ",.;:)?!".Contains(last[^1], StringComparison.Ordinal) || words[n].StartsWith('(') || Connectors.Contains(words[n]);
                    if (ends && pressed(Key(string.Join(' ', words.Take(n))))) { accepted = n; }
                }
                if (accepted == 0)
                {
                    if (hard)
                    {
                        // what the document gave as a name: up to the first mark of punctuation, or, from the fourth word, the first word that carries the sentence on ("in About")
                        int stop = Array.FindIndex(words, w => ",.;:)".Contains(w[^1], StringComparison.Ordinal));
                        int carry = words.Length > 3 ? Array.FindIndex(words, 3, w => Connectors.Contains(w)) : -1;
                        int length = Math.Min(6, stop < 0 ? words.Length : stop + 1);
                        if (carry >= 0) { length = Math.Min(length, carry); }
                        check(string.Join(' ', words.Take(length)), "named after press, choose or tick", true);
                    }
                    break;
                }
                check(string.Join(' ', words.Take(accepted)), "named after press, choose or tick", true);
                string remainder = string.Join(' ', words.Skip(accepted));
                Match next = ChainedName.Match(remainder);
                if (!next.Success) { break; }
                rest = remainder[next.Length..];
                hard = false;
            }
        }

        // Settings > Privacy > Keep logs: every step after the first is a name (Windows' own Settings is not ours)
        foreach (Match m in Path.Matches(plain))
        {
            string[] steps = m.Groups["rest"].Value.Split(" > ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (m.Groups["windows"].Success || steps.Length > 0 && WindowsSettingsPages.Any(p => steps[0] == p || steps[0].StartsWith(p + " ", StringComparison.Ordinal))) { continue; }   // "Settings > Apps and features": the path runs on into the sentence
            foreach (string step in steps) { check(step, "a step of a path that starts at Settings", false); }
        }

        // The buttons are A, B and C.
        foreach (Match m in ButtonsAre.Matches(seg))
        {
            foreach (string item in Regex.Split(m.Groups["list"].Value, @",\s+(?:and\s+)?|\s+and\s+", Plain)) { check(item, "listed after \"The buttons are\"", true); }
        }
    }

    /// <summary>A bold sentence ("Updated while it was open.") is not a name.</summary>
    private static bool EndsAsASentence(string raw)
    {
        string t = raw.TrimEnd();
        return t.EndsWith('.') && !t.EndsWith("...", StringComparison.Ordinal) || t.EndsWith(':') || t.EndsWith('?');
    }

    /// <summary>The real name (of two words or more, and not the app's own name) that a bold phrase begins with or is the beginning of.</summary>
    private static string? NearMiss(string key, IEnumerable<string> names)
    {
        string[] words = key.Split(' ');
        foreach (string name in names)
        {
            string[] other = name.Split(' ');
            if (other.Length < 2 || name == "Puddle Jumper") { continue; }
            bool extended = words.Length > other.Length && words.Take(other.Length).SequenceEqual(other);
            bool cut = words.Length >= 2 && words.Length < other.Length && other.Take(words.Length).SequenceEqual(words);
            if (extended || cut) { return name; }
        }
        return null;
    }
}
