// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

public sealed partial class AccessibleNamesTests
{
    /// <summary>Every question the app asks (each <see cref="ConfirmCopy"/>), with both ways the buttons can be worded where the code has two.</summary>
    private static IEnumerable<(string Name, ConfirmCopy Copy)> Questions()
    {
        yield return ("remove the app", ConfirmWords.RemoveApp());
        yield return ("remove the app, helping nobody", ConfirmWords.RemoveApp(helping: false));
        yield return ("delete logs, keep", ConfirmWords.DeleteLogs("Keep the logs"));
        yield return ("delete logs, turning logs off", ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, savesOthers: true));
        yield return ("delete logs, save with logs turned off", ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true));
        yield return ("open the new version", ConfirmWords.OpenNewVersion);
        yield return ("close without saving", ConfirmWords.CloseUnsaved);
        yield return ("update the list of countries", ConfirmWords.UpdateCountries("Update the list of countries"));
        yield return ("add the list of countries", ConfirmWords.UpdateCountries("Add the list of countries"));
        yield return ("save the change", ConfirmWords.SaveDisconnects("Lowering how many people can use it at once moves anyone using it now to another volunteer's computer. It is saved when you press Save.", "Do not save"));
    }

    private static IEnumerable<(string Name, Func<Window> Make)> DialogWindows()
    {
        yield return ("progress, working", () => new ProgressWindow("Puddle Jumper"));
        yield return ("progress, done", () =>
        {
            ProgressWindow w = new("Puddle Jumper");
            w.End(new ElevatedResult(true, null, Undone: false));
            return w;
        });
        yield return ("progress, did not finish", () =>
        {
            ProgressWindow w = new("Puddle Jumper");
            w.End(new ElevatedResult(false, "It could not finish, so nothing was changed.", Undone: true));
            return w;
        });
        foreach ((string name, ConfirmCopy copy) in Questions()) { yield return ("confirm: " + name, () => new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, copy)); }
        yield return ("confirm: a notice", () => ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, "Nothing was changed."));
    }
}
