// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class TextScaleLayoutTests
{
    private static void CheckConnections(string where, double scale, BrandMode theme, double workWidth, double workHeight)
    {
        PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
        CheckNothingClipped(w, where + "Connections", scale, theme, workWidth, workHeight);
        w.Close();

        PjConnections open = ConnectionsScenes.With(ConnectionsScenes.Full);
        open.APast.IsExpanded = true;
        CheckNothingClipped(open, where + "Connections, past months open", scale, theme, workWidth, workHeight);
        open.Close();
    }
}
