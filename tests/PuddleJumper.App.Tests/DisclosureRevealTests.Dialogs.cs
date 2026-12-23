// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureRevealTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void QuestionLearnMoreShowsItsEnd(int percent, BrandMode theme, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(theme);
        using IDisposable size = TextScale.Force(percent);
        ConfirmCopy longest = ConfirmCopies.All.Where(c => !string.IsNullOrWhiteSpace(c.More)).OrderByDescending(c => c.More.Length).First();
        ConfirmWindow w = new(PuddleJumper.App.MainWindow.AppName, longest);
        OnASmallScreen(w, theme);
        Check($"Question, {percent}% text, {theme}, keyboard on the header {keyboardOnHeader}", w, w.AScroll, w.AMore, w.AMoreText, keyboardOnHeader);
        w.Close();
    });
}
