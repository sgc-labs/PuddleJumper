// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowLookTests
{
    private static PjMain Shown()
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        return w;
    }

    /// <summary>A part of the window's state line.</summary>
    private static FrameworkElement Part(PjMain w, string name)
    {
        _ = w.AHero.ApplyTemplate();
        StatusHero statement = (StatusHero)w.AHero.Statement!;
        _ = statement.ApplyTemplate();
        return (FrameworkElement)(w.AHero.Template.FindName(name, w.AHero) ?? statement.Template.FindName(name, statement) ?? throw new InvalidOperationException(name + " is not in the state line"));
    }

    // ---- the state: shapes, and the words that say the same ----

    [Fact]
    public void TheRingIsLitOnlyWhileSharingWorksAndTheCraftIsThereOnlyWithPeople() => Sta.Run(() =>
    {
        PjMain w = Shown();
        (SnowflakeReading Reading, RingState Picture)[] cases =
        [
            (Running, RingState.On),
            (Running with { ClientsNow = 0 }, RingState.Lit),
            (Running with { ClientsNow = 0, NatType = "moderate" }, RingState.Lit),   // a network that limits who can connect is no fault
            (Running with { BrokerOk = false }, RingState.On),                         // a server did not answer, and people are being helped all the same
            (Running with { ClientsNow = 0, BrokerOk = false }, RingState.Off),
            (Running with { State = ProxyState.PausedByUser }, RingState.Off),
            (Running with { State = ProxyState.PausedOnBattery }, RingState.Off),
            (Running with { State = ProxyState.Error }, RingState.Off),
            (Running with { State = ProxyState.Starting, ClientsNow = 0 }, RingState.Filling),
        ];
        foreach ((SnowflakeReading reading, RingState picture) in cases)
        {
            w.Apply(reading, DateTimeOffset.Now);
            Assert.True(picture == w.APicture.State, $"{w.AHero.Headline}: the picture is {w.APicture.State}");
        }
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal(RingState.Off, w.APicture.State);
        w.Close();
    });

    /// <summary>The ring fills from the press on, before sharing answers, and nobody knows how long that takes.</summary>
    [Fact]
    public void TheRingFillsFromThePressOnStart() => Sta.Run(() =>
    {
        PjMain w = Design.RealMainPicturesTests.Built(Design.MainMockState.StartingUp);
        Assert.Equal((RingState.Filling, null), (w.APicture.State, w.APicture.Fill));
        w.Close();
    });

    /// <summary>The signature moment (DESIGN_SYSTEM.md section 9.3, sgc-labs/sgc-shared#51): it waits for the first people after sharing was off, and never plays for a state the window opened on.</summary>
    [Fact]
    public void TheSignatureWaitsForTheFirstPeopleAfterSharingWasOff() => Sta.Run(() =>
    {
        PjMain w = Shown();
        Looks.ShowOutOfSight(w);
        Assert.False(w.APicture.Signature, "the state it opens on is not played");
        w.Apply(Running with { ClientsNow = 0 }, DateTimeOffset.Now);
        w.Apply(Running, DateTimeOffset.Now);
        Assert.False(w.APicture.Signature, "people who come and go are not the first");
        w.Apply(Running with { ClientsNow = 0, BrokerOk = false }, DateTimeOffset.Now);
        Assert.False(w.APicture.Signature, "a warning is not sharing that is off: it was on all along");
        w.Apply(Running with { State = ProxyState.PausedByUser, ClientsNow = 0 }, DateTimeOffset.Now);
        w.Apply(Running with { ClientsNow = 0 }, DateTimeOffset.Now);
        Assert.Equal((RingState.Lit, true), (w.APicture.State, w.APicture.Signature));   // on again, and nobody has come yet
        w.Apply(Running, DateTimeOffset.Now);
        Assert.Equal((RingState.On, false), (w.APicture.State, w.APicture.Signature));   // played, once
        w.Close();
    });
}
