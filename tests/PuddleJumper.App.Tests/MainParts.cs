// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace PuddleJumper.App.Tests;

/// <summary>What the main window's parts say, for the tests.</summary>
internal static class MainParts
{
    /// <summary>The words of the notice in the strip, with plain spaces; empty while it says nothing.</summary>
    internal static string Notice(this MainWindow w) => w.AStrip.Line.Visibility == Visibility.Visible ? w.AStrip.Line.Text.Text.Replace('\u00A0', ' ') : string.Empty;

    /// <summary>Whether the strip shows the note after an update.</summary>
    internal static bool ShowsUpdated(this MainWindow w) => w.Notice().StartsWith("Updated to ", StringComparison.Ordinal);

    /// <summary>Whether the strip says something about this PC's firewall.</summary>
    internal static bool ShowsFirewall(this MainWindow w) => w.Notice() == Core.PcNotices.FirewallOffText;

    /// <summary>Whether the strip offers a new version, or shows a step of its update.</summary>
    internal static bool ShowsVersion(this MainWindow w) => w.Notice().Length > 0 && !w.ShowsUpdated() && !w.ShowsFirewall();
}

/// <summary>Reads a text block as a person does.</summary>
internal static class TextBlocks
{
    /// <summary>Every word a text block shows. Its own <see cref="TextBlock.Text"/> is empty where the words were given as runs, as a figure with its unit beside it is.</summary>
    internal static string AllText(this TextBlock text) => text.Text.Length > 0 ? text.Text : Of(text.Inlines).Replace("\u200B", string.Empty, StringComparison.Ordinal);

    private static string Of(InlineCollection inlines) => string.Concat(inlines.Select(i => i switch { Run run => run.Text, Span span => Of(span.Inlines), _ => string.Empty }));
}
