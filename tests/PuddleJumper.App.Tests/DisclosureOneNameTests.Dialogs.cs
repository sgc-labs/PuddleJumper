// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureOneNameTests
{
    [Fact]
    public void LearnMoreInAQuestionIsOneButton() => Sta.Run(() =>
    {
        ConfirmCopy withMore = ConfirmCopies.All.First(c => !string.IsNullOrWhiteSpace(c.More));
        ConfirmWindow w = new(PuddleJumper.App.MainWindow.AppName, withMore);
        ShowAndOpenAndClose(w, w.AMore, "Learn more");
    });
}
