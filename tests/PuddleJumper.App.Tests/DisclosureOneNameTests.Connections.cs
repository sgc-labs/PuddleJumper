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
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureOneNameTests
{
    [Fact]
    public void PastMonthsInConnectionsIsOneButton() => Sta.Run(() =>
    {
        PjConnections w = ConnectionsScenes.With(Running with { PastMonths = [ConnectionsScenes.November] });
        w.APastCopy.IsTabStop = false;   // what it opens has a button of its own, which is a stop of its own: the header is what is asked about here
        ShowAndOpenAndClose(w, w.APast, "Past months");
    });
}
