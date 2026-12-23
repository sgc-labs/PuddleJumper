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

namespace PuddleJumper.App.Tests;

public sealed partial class TextScaleLayoutTests
{
    private static void CheckDialogs(string where, double scale, BrandMode theme, double workWidth, double workHeight)
    {
        foreach (ConfirmCopy copy in ConfirmCopies.All)
        {
            Sgc.Shell.ConfirmWindow question = new(PuddleJumper.App.MainWindow.AppName, copy);
            question.AMore.IsExpanded = true;   // the longest it ever is: everything is open
            CheckNothingClipped(question, where + "Question " + copy.Question + " open", scale, theme, workWidth, workHeight);
            question.Close();
        }

        Sgc.Shell.ConfirmWindow closed = new(PuddleJumper.App.MainWindow.AppName, PuddleJumper.App.ConfirmWords.RemoveApp());
        CheckNothingClipped(closed, where + "Question", scale, theme, workWidth, workHeight);
        closed.Close();

        Sgc.Shell.ConfirmWindow notice = Sgc.Shell.ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, PuddleJumper.App.RefusalFixes.CouldNotOpen);
        CheckNothingClipped(notice, where + "Notice", scale, theme, workWidth, workHeight);
        notice.Close();

        ProgressWindow progress = new();
        progress.End(new ElevatedResult(false, "It could not finish, so nothing was changed. Try again in a minute.", Undone: true));
        progress.AMore.IsExpanded = true;   // the longest it is: the whole reason is open
        CheckNothingClipped(progress, where + "Progress", scale, theme, workWidth, workHeight);
        progress.Close();

        // the progress window in its other stages
        ProgressWindow working = new("Puddle Jumper");
        working.Step(new ElevatedProgress(3, 6, "Setting the speed limit and the rest of what it needs"));
        CheckNothingClipped(working, where + "Progress, working", scale, theme, workWidth, workHeight);
        working.Close();

        ProgressWindow done = new("Puddle Jumper");
        done.End(new ElevatedResult(true, null, Undone: false));
        CheckNothingClipped(done, where + "Progress, done", scale, theme, workWidth, workHeight);
        done.Close();

        ProgressWindow fixable = new("Puddle Jumper");
        fixable.End(new ElevatedResult(false, ElevatedLauncher.NotProtected, Undone: true), new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, "C:\\x\\y.exe"), _ => { });
        fixable.AMore.IsExpanded = true;
        CheckNothingClipped(fixable, where + "Progress, with a fix", scale, theme, workWidth, workHeight);
        fixable.Close();
    }
}
