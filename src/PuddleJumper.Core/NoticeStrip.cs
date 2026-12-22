// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>What pressing a notice's button does.</summary>
public enum NoticeAction
{
    /// <summary>No button: there is nothing this account can do there.</summary>
    None,

    /// <summary>Opens Windows Security's firewall page, to turn the firewall on.</summary>
    FirewallSettings,

    /// <summary>Opens the same page, to change a rule.</summary>
    FirewallRules,

    /// <summary>Opens the network page of Windows' Settings.</summary>
    NetworkSettings,

    /// <summary>Opens Windows Security, to allow the sharing program again.</summary>
    WindowsSecurity,

    /// <summary>Opens the download page in the browser.</summary>
    DownloadPage,

    /// <summary>Puts the notice of a new version away.</summary>
    Later,

    /// <summary>Opens About at what this version added, and puts the notice after an update away.</summary>
    WhatsNew,

    /// <summary>Puts the notice after an update away.</summary>
    Hide,

    /// <summary>The first press of the update that is under way: the library's update model says what it does at each step.</summary>
    UpdateFirst,

    /// <summary>The second press of that update.</summary>
    UpdateSecond,
}

/// <summary>A notice's button.</summary>
/// <param name="Label">Its words.</param>
/// <param name="About">What it is about, for a screen reader, which can meet the button without its sentence; empty where the label says it.</param>
/// <param name="Help">What the press does, where the label does not say it; empty otherwise.</param>
/// <param name="Does">What the press does.</param>
public sealed record NoticeButton(string Label, string About, string Help, NoticeAction Does);

/// <summary>What the window itself says when sharing is stopped or hindered by something the person, or whoever looks after the PC, can put right.</summary>
/// <param name="Headline">What is wrong.</param>
/// <param name="Sentence">What it means, or what to do.</param>
/// <param name="Button">Opens the place to put it right; null where this account cannot, or where the place is not known. Learn more then says who can.</param>
public sealed record StateFix(string Headline, string Sentence, NoticeButton? Button);

/// <summary>What the main window's one line for notices says: a sentence and at most two buttons.</summary>
/// <param name="Text">The sentence.</param>
/// <param name="First">What the notice asks for, or null.</param>
/// <param name="Second">The way out, or null.</param>
public sealed record StripNotice(string Text, NoticeButton? First = null, NoticeButton? Second = null)
{
    /// <summary>What a screen reader is told: the sentence without what changes all the time in it.</summary>
    public string News { get; init; } = Text;

    /// <summary>How much of a download is done, from 0 to 1; null when nothing is downloading.</summary>
    public double? Progress { get; init; }

    /// <summary>Whether it waits while the state needs a fix. An update the person started never does.</summary>
    public bool CanWait { get; init; }
}

/// <summary>What the main window has to say beside its ordinary state: at most one fix and at most one notice.</summary>
/// <param name="Fix">What is wrong with sharing itself and can be put right, or null.</param>
/// <param name="Notice">The one notice on show, or null.</param>
/// <param name="Waiting">The sentence about a new version that is not on show, for Learn more; empty when none waits.</param>
public readonly record struct WindowNotices(StateFix? Fix, StripNotice? Notice, string Waiting);

/// <summary>
/// The words and buttons of the fixes and the notices, and which one is shown when more than one is true. The main window of 0.9.x draws a new version in a card with
/// buttons of its own; it takes the card's sentence, the note after an update, and the buttons for Windows' pages, from here.
/// </summary>
public static class NoticeStrip
{
    /// <summary>What a screen reader says after the button while a rule blocks sharing.</summary>
    public const string RulesHelp = "Opens Windows Security. The rule is in Advanced settings.";

    /// <summary>The button while this PC is offline.</summary>
    public const string OpenNetworkLabel = "Open network settings";

    /// <summary>The button while an antivirus stops the sharing program.</summary>
    public const string OpenSecurityLabel = "Open Windows Security";

    /// <summary>The button for a page of Windows', or null for <see cref="NoticeAction.None"/> and for what is not such a page.</summary>
    public static NoticeButton? PcButton(NoticeAction action) => action switch
    {
        NoticeAction.FirewallSettings => new(ElevatedFix.FirewallSettings.ButtonText, string.Empty, ElevatedFix.FirewallSettings.HelpText, action),
        NoticeAction.FirewallRules => new(ElevatedFix.FirewallSettings.ButtonText, string.Empty, RulesHelp, action),
        NoticeAction.NetworkSettings => new(OpenNetworkLabel, string.Empty, string.Empty, action),
        NoticeAction.WindowsSecurity => new(OpenSecurityLabel, string.Empty, string.Empty, action),
        _ => null,
    };

    /// <summary>A newer version is out.</summary>
    public static StripNotice NewVersion(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        string about = "version " + version.Text;
        return new("Puddle Jumper " + version.Text + " is out.", new("Download page", about, "Opens the download page in your browser.", NoticeAction.DownloadPage), new("Later", about, string.Empty, NoticeAction.Later)) { CanWait = true };
    }

    /// <summary>The first start after an update to this version.</summary>
    /// <param name="version">This version.</param>
    /// <param name="added">Whether it added something to read about; without that there is only Hide.</param>
    public static StripNotice Updated(ReleaseVersion version, bool added)
    {
        ArgumentNullException.ThrowIfNull(version);
        string about = "version " + version.Text;
        return new("Updated to " + version.Text + ".", added ? new("What's new", about, string.Empty, NoticeAction.WhatsNew) : null, new("Hide", about, string.Empty, NoticeAction.Hide)) { CanWait = true };
    }

    /// <summary>
    /// What to say. The fix is the state's own. The notice is the first that is true of: an update the person started; Windows Firewall off, with a button to turn it on;
    /// a new version; the note after an update; and Windows Firewall off with nothing to press, which can be true for good, where another maker's firewall is used on
    /// purpose, and would keep the others away. All but the first wait while the state is not known yet or something is wrong with sharing itself.
    /// </summary>
    /// <param name="summary">The state as the window shows it, with what is known of the PC in it (<see cref="PcNotices.Apply"/>).</param>
    /// <param name="update">What there is to say of a new version or of its download, or null: also for a version that Later put away. The person started it when it cannot wait.</param>
    /// <param name="updated">The note of the first start after an update (<see cref="Updated"/>), until the person puts it away; null otherwise.</param>
    public static WindowNotices Pick(SnowflakeSummary summary, StripNotice? update, StripNotice? updated)
    {
        ArgumentNullException.ThrowIfNull(summary);
        StateFix? fix = summary.Fix is { } page ? new(summary.Headline, summary.Line, PcButton(page)) : null;
        StripNotice? firewall = summary.Notice is { } pc ? new(pc.Text, PcButton(pc.Action)) { CanWait = true } : null;
        StripNotice? shown =
            update is { CanWait: false } ? update
            : fix is not null || summary.IsLooking || summary.Level == SummaryLevel.Problem ? null
            : firewall is { First: not null } ? firewall
            : update ?? updated ?? firewall;
        return new(fix, shown, update is null || shown == update ? string.Empty : update.Text);
    }
}
