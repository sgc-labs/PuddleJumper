// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>How the window and the tray each tell the person about a press.</summary>
public interface IPressOwner
{
    void Show(ProxyView view);

    /// <summary>"Starting up" was taken back: what was on show before the press fits again.</summary>
    void ShowBefore();

    void Say(ControlResult result, ControlAction action);

    /// <summary>Windows took a start.</summary>
    /// <param name="first">This account had not started sharing before.</param>
    void Started(bool first);
}

/// <summary>What a press needs from the PC.</summary>
/// <param name="Request">Asks Windows to start or stop sharing.</param>
/// <param name="LookAtProgram">Looks whether the sharing program is there, and tells the status.</param>
/// <param name="Look">Asks the sharing program, and tells the status.</param>
/// <param name="Settle">How long sharing takes to change what it says of itself.</param>
public sealed record PressParts(
    Func<DateTimeOffset> Now,
    Func<ControlAction, CancellationToken, Task<ControlResult>> Request,
    Func<Task> LookAtProgram,
    Func<Task> Look,
    Func<TimeSpan> Settle);

/// <summary>
/// Start sharing and Stop sharing, one press at a time. The window has one of these and the tray another, on the same status: their
/// presses may overlap, and <see cref="ProxyStatus"/> counts them.
/// </summary>
/// <param name="closed">Cancelled when the owner goes away.</param>
public sealed class SharingPresses(ProxyStatus status, IPressOwner owner, PressParts parts, CancellationToken closed)
{
    private bool _starting;

    /// <summary>The whole press, up to the look that follows it. When it throws, call <see cref="End"/>.</summary>
    public async Task PressAsync(ControlAction action)
    {
        if (action == ControlAction.Start) { Starting(); }
        ControlResult result = await parts.Request(action, closed);
        await TakeAsync(result, action);
        owner.Say(result, action);
        await Task.Delay(parts.Settle(), closed);
        await parts.Look();
    }

    /// <summary>
    /// Says "Starting up" at once: Windows' answer and the wait after it take a few seconds. Then <see cref="TakeAsync"/>, or
    /// <see cref="End"/> when there is no answer.
    /// </summary>
    public void Starting()
    {
        _starting = true;
        owner.Show(status.NoteStartPressed(parts.Now()));
    }

    /// <summary>Tells the status what a request came to.</summary>
    public async Task TakeAsync(ControlResult result, ControlAction action)
    {
        if (action == ControlAction.Start && result is ControlResult.Done or ControlResult.Changing)   // Changing: taken, and slow
        {
            _starting = false;
            bool first = !status.HasStarted();
            status.NoteStartAccepted(parts.Now());
            owner.Started(first);
            return;
        }
        End();
        switch (result)
        {
            case ControlResult.Done: status.NoteStopDone(parts.Now()); break;   // a service that does not answer then says "Stopped"
            case ControlResult.NotInstalled: status.NoteNotInstalled(); break;
            case ControlResult.SwitchedOff: status.NoteSwitchedOff(); break;
            case ControlResult.ProgramMissing:
                await parts.LookAtProgram();   // Start sharing then puts it back
                if (status.HasNothingToStart)
                {
                    status.NoteStopped(true);
                    ShowIfSilent();
                }
                break;
            case ControlResult.ProgramBlocked:
                _ = status.NoteProgramBlocked(true);
                ShowIfSilent();
                break;
            case ControlResult.DidNotStart:
                if (status.NoteDidNotStart(parts.Now()) is { } view) { owner.Show(view); }   // until the next press
                break;
            default: break;
        }
    }

    /// <summary>At once: the sharing program will never answer a start that did not happen.</summary>
    private void ShowIfSilent()
    {
        if (status.Current is { Reading: null }) { owner.Show(status.Show(null, parts.Now())); }
    }

    /// <summary>Takes "Starting up" back if it is still said, or the window and the tray would go on saying it.</summary>
    public void End()
    {
        if (!_starting) { return; }
        _starting = false;
        status.NoteStartNotAccepted();
        owner.ShowBefore();
    }
}
