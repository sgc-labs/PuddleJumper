// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PuddleJumper.App.Tests.Design;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The setup notice: the consent in three short lines that are always on show, and every fact the old notice held one click away behind
/// "Exactly what is shared". Nothing a person must know before agreeing is left out, and nothing is shown that the code does not do.
/// </summary>
public sealed class PjSetupNoticeTests
{
    /// <summary>The parts of the account a person acts on or must know before agreeing.</summary>
    private static readonly string[] Acted =
    [
        "This PC's internet address. The people you help can see it", "Tor Project's servers", "Google", "BlackBerry",
        "passes through this PC, encrypted, and goes only to the Tor Project's server", "cannot read it",
        "10 people at once, no monthly limit, no speed limit, and paused while this PC is on battery or a limited-data connection", "change all five in Settings",
        "starts sharing by itself a short while after Windows starts", "whether or not its window is open",
        "press Pause sharing", "press Remove sharing", "Remove Puddle Jumper to take the app off this PC as well",
        "Sites they visit do not see your address.", "Tor is a network, run by volunteers,",   // what sites see, and what Tor is
    ];

    /// <summary>The button a disclosure opens with (it is in the expander's template, so it is found in the drawn tree).</summary>
    private static ToggleButton Header(DependencyObject root) => Find(root) ?? throw new InvalidOperationException("no header");

    private static ToggleButton? Find(DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is ToggleButton button) { return button; }
            if (Find(child) is { } inner) { return inner; }
        }
        return null;
    }

    private static string Disclosure(SetupNoticeWindow w) => string.Join("\n", Shown(w));

    /// <summary>The account's lines as they are drawn: a line with a bold part is made of runs and has no Text of its own.</summary>
    internal static IEnumerable<string> Shown(SetupNoticeWindow w) => w.AParagraphs.Children.OfType<TextBlock>().Select(t => string.Concat(t.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)));

    private static string OnShow(SetupNoticeWindow w) => string.Join("\n", w.ALines.Children.OfType<TextBlock>().Select(t => t.Text)).Replace('\u00A0', ' ');   // a no-break space keeps a line's last two words together; read as a space

    [Fact]
    public void ShowsTheQuestionAndLinesWithDetailsClosed() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Assert.Equal("Start sharing?", w.AHeading.Text);
        Assert.Equal(AutomationHeadingLevel.Level2, AutomationProperties.GetHeadingLevel(w.AHeading));   // the band's name above it is the page's heading, so the question is the next one down
        Assert.Equal(4, w.ALines.Children.Count);   // three, and on a PC with a battery (as here) the travel line
        Assert.Equal(SetupNotice.Lines, w.ALines.Children.OfType<TextBlock>().Select(t => t.Text));
        Assert.Equal("Exactly what is shared", w.AExact.Header);
        Assert.Equal("Exactly what is shared", AutomationProperties.GetName(w.AExact));
        Assert.False(w.AExact.IsExpanded);                              // closed until the person asks
        Assert.Equal(Visibility.Visible, w.AExact.Visibility);          // and there, a real disclosure: keyboard, screen reader and high contrast work
        Assert.Equal(SetupNotice.Paragraphs, Shown(w));
        Assert.Equal("Puddle Jumper", w.AHeader.Title);
        Assert.NotNull(w.AHeader.Mark);
        w.Close();
    });

    [Fact]
    public void DetailsOpenWithWhatIsSharedInBold() => Sta.Run(() =>
    {
        // the first thing under "Exactly what is shared" says what is shared, not what Puddle Jumper is
        SetupNoticeWindow w = new();
        TextBlock[] lines = [.. w.AParagraphs.Children.OfType<TextBlock>()];
        Assert.Equal(["Some of your internet connection.", "This PC's internet address.", "Nothing else."], SetupNotice.Shared.Select(item => item.Lead));
        for (int i = 0; i < SetupNotice.Shared.Count; i++)
        {
            System.Windows.Documents.Run[] runs = [.. lines[i].Inlines.OfType<System.Windows.Documents.Run>()];
            Assert.Equal(SetupNotice.Shared[i].Lead, runs[0].Text);
            Assert.Equal(FontWeights.SemiBold, runs[0].FontWeight);                   // what is shared, in bold
            Assert.NotEqual(FontWeights.SemiBold, runs[1].FontWeight);                // who gets it, plain
            Assert.Equal(SetupNotice.Shared[i].Text, System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(lines[i]).GetName());   // a screen reader hears the whole line
        }
        Assert.Equal(SharingNotice.What, Shown(w).ElementAt(3));                      // then what Puddle Jumper is
        w.Close();
    });

    [Fact]
    public void DetailsKeepEveryFactOfTheOldNotice() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        string all = Disclosure(w);
        // the facts come from SharingNotice (the one source About and the README use) and from the notice's own words
        Assert.Contains(SharingNotice.What, all, StringComparison.Ordinal);       // what it is, that Tor's technology does it, that the Tor Project does not make it
        // what is shared comes first, from the side of what is shared: SharingNotice.Address and SharingNotice.Data's facts, each in Acted below
        Assert.Equal(SetupNotice.Shared.Select(item => item.Text), Shown(w).Take(3));
        Assert.Contains(SetupNotice.Defaults, all, StringComparison.Ordinal);     // the four choices it starts with, and that Settings changes them
        Assert.Contains(SetupNotice.StartsWithWindows, all, StringComparison.Ordinal);   // that it starts by itself, and how to stop it and remove it
        Assert.DoesNotContain(SetupNotice.Next, all, StringComparison.Ordinal);   // that Windows asks next is the notice's own last line, under the account: not said again in it
        // and the parts of those facts a person acts on
        foreach (string part in Acted)
        {
            Assert.Contains(part, all, StringComparison.Ordinal);
        }
        Assert.Equal(SetupNotice.Next, w.ANext.Text);                            // it is there once, where it is seen
        Assert.DoesNotContain(SetupNotice.Next, SetupNotice.Lines);
        Assert.Equal(6, w.AParagraphs.Children.Count);                            // the three lines of what is shared, then the three paragraphs: nothing dropped, nothing merged
        w.Close();
    });

    [Fact]
    public void ShownLinesHoldEveryFactWorthRefusing() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        string shown = OnShow(w);
        Assert.Contains("censored", shown, StringComparison.Ordinal);                                // who connects
        Assert.Contains("through this PC", shown, StringComparison.Ordinal);
        Assert.Contains("can see this PC's internet address", shown, StringComparison.Ordinal);       // what they see
        Assert.Contains("Tor Project's servers", shown, StringComparison.Ordinal);                   // and who else learns it
        Assert.Contains("Google", shown, StringComparison.Ordinal);
        Assert.Contains("BlackBerry", shown, StringComparison.Ordinal);
        Assert.Contains("What they send passes through", shown, StringComparison.Ordinal);           // that it passes through
        Assert.Contains("Puddle Jumper cannot read it", shown, StringComparison.Ordinal);   // and that the person cannot read it: it is encrypted to the server
        Assert.Contains("There is no data or speed limit unless you set one in Settings.", shown, StringComparison.Ordinal);   // that nothing caps data or speed until the person sets a limit
        Assert.DoesNotContain($"{SetupNotice.People} people", shown, StringComparison.Ordinal);   // how many at once is behind "Exactly what is shared", where it is not read as a maximum
        Assert.Contains("It starts with Windows.", shown, StringComparison.Ordinal);
        Assert.Contains("Pause it any time; a restart ends the pause. Remove it in Settings.", shown, StringComparison.Ordinal);
        Assert.Equal("Windows will ask for your permission next.", w.ANext.Text);   // what comes after Set up, last, under the account
        Assert.Contains($"{SetupNotice.People} people at once", SetupNotice.Defaults, StringComparison.Ordinal);   // the same number the setup sends, said in both places
        Dictionary<string, System.Text.Json.JsonElement> sent = MainWindow.SetupArguments("S-1-5-21-1-2-3-1001");
        Assert.Equal(SetupNotice.People, sent["capacity"].GetInt32());
        Assert.Equal(0, sent["capGB"].GetInt32());                                                    // "no data limit" is what the setup really sends: no monthly cap
        Assert.DoesNotContain(sent.Keys, key => key.Contains("rate", StringComparison.OrdinalIgnoreCase) || key.Contains("speed", StringComparison.OrdinalIgnoreCase));   // and no speed limit
        // each of the lines is a short form of a sentence in the account, so none says anything the account does not
        Assert.Contains("internet address", SharingNotice.Address, StringComparison.Ordinal);
        Assert.Contains("Puddle Jumper cannot read it.", SharingNotice.Data, StringComparison.Ordinal);
        Assert.Contains("starts sharing by itself", SetupNotice.StartsWithWindows, StringComparison.Ordinal);
        Assert.Contains("Pause sharing", SetupNotice.StartsWithWindows, StringComparison.Ordinal);
        Assert.Contains("press Remove sharing, or Remove Puddle Jumper to take the app off this PC as well.", SetupNotice.StartsWithWindows, StringComparison.Ordinal);
        foreach (string text in new[] { shown, Disclosure(w) })
        {
            Assert.DoesNotContain("proxy", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("service", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Stargate", text, StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotContain("Snowflake", shown, StringComparison.Ordinal);                       // named only in the account behind the disclosure
        w.Close();
    });

    [Fact]
    public void EnterBeforeReadingAgreesToNothing() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Assert.False(w.ASetUp.IsDefault || w.ASetUp.IsCancel);                    // Enter anywhere in the window does not press Start sharing
        Assert.True(w.ACancel.IsCancel && !w.ACancel.IsDefault);
        Assert.Same(w.TryFindResource("Brand.Style.Button.Primary"), w.ASetUp.Style);   // it still looks like the main button
        Assert.Same(w.TryFindResource("Brand.Style.Button.Secondary"), w.ACancel.Style);
        Assert.Equal("Does not start sharing. Nothing is changed.", AutomationProperties.GetHelpText(w.ACancel));
        Looks.ShowOutOfSight(w);
        Assert.Same(w.AHeading, Looks.Focused(w));                                // the keyboard starts on the question
        // Enter, pressed once or held (it repeats), does nothing while the keyboard is there: the person who pressed Set up in the main window and is still holding Enter has agreed to nothing
        for (int i = 0; i < 5; i++) { Assert.False(Looks.Press(w, System.Windows.Input.Key.Enter)); }
        Assert.False(w.Chosen);
        Assert.True(w.IsVisible);
        w.Close();

        SetupNoticeWindow escaped = new();
        Assert.True(Looks.DialogEndedByKey(escaped, Looks.Esc));
        Assert.False(escaped.Chosen);                                             // Esc is Cancel: nothing is set up
        SetupNoticeWindow entered = new();
        Assert.False(Looks.DialogEndedByKey(entered, Looks.Enter));               // Enter, typed into the window as it opens, ends nothing
        Assert.False(entered.Chosen);
    });

    // ---- an Enter that does nothing says why

    [Fact]
    public void FirstEnterOnQuestionHintsToPressTab() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        Assert.Equal(Visibility.Collapsed, w.AHint.Visibility);                   // nothing is said until Enter was pressed
        string spokenBefore = AutomationProperties.GetName(w.AHeading);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            Assert.False(Looks.Press(w, System.Windows.Input.Key.Enter));         // still agrees to nothing, and the key is not taken
            Assert.Equal(Visibility.Visible, w.AHint.Visibility);
            Assert.Equal("Nothing was started. Press Tab to reach Start sharing.", w.AHint.Text);
            Assert.Equal(SetupNotice.EnterHint, w.AHint.Text);
            Assert.Equal([w.AHint], said);                                        // announced, by itself, and not the heading with the consent
            Assert.False(Looks.Press(w, System.Windows.Input.Key.Enter));
            Assert.False(Looks.Press(w, System.Windows.Input.Key.Enter));
            Assert.Equal([w.AHint], said);                                        // not again for the next Enters
        }
        Assert.False(w.Chosen);
        Assert.True(w.IsVisible);
        Assert.Equal(spokenBefore, AutomationProperties.GetName(w.AHeading));     // the consent is said as it was, once: the hint is not in it
        Assert.Equal(SetupNotice.Spoken, spokenBefore);
        Assert.DoesNotContain(SetupNotice.EnterHint, SetupNotice.Spoken, StringComparison.Ordinal);
        Assert.Equal(Visibility.Visible, w.ALines.Visibility);                    // the lines of the consent are still there
        StackPanel column = (StackPanel)w.AHeading.Parent;
        Assert.True(column.Children.IndexOf(w.AHint) == column.Children.IndexOf(w.AHeading) + 1, "the hint is straight under the heading");
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AHint));
        Assert.True(SetupNotice.EnterHint.Split(' ').Length <= 13, "a short line");
        w.Close();
    });

    [Fact]
    public void HeldEnterOrEnterOnAButtonGivesNoHint() => Sta.Run(() =>
    {
        SetupNoticeWindow held = new();
        Looks.ShowOutOfSight(held);
        System.Windows.Input.KeyEventArgs repeat = new(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(held)!, Environment.TickCount, System.Windows.Input.Key.Enter)
        {
            RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
        };
        System.Reflection.FieldInfo? repeating = typeof(System.Windows.Input.KeyEventArgs).GetField("_isRepeat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(repeating);   // the way to make a key that repeats, which WPF gives no public way to make
        repeating.SetValue(repeat, true);
        Assert.True(repeat.IsRepeat);
        held.AHeading.RaiseEvent(repeat);
        Assert.Equal(Visibility.Collapsed, held.AHint.Visibility);                // the person pressed nothing here: nothing is explained
        held.Close();

        SetupNoticeWindow onButton = new();
        Looks.ShowOutOfSight(onButton);
        for (int i = 0; i < 6 && !ReferenceEquals(Looks.Focused(onButton), onButton.ACancel); i++) { _ = Looks.Tab(onButton); }
        Assert.True(Looks.Press(onButton, System.Windows.Input.Key.Enter));       // Cancel took it
        Assert.Equal(Visibility.Collapsed, onButton.AHint.Visibility);            // Enter on a button does what the button says: nothing to explain
        onButton.Close();
    });

    [Fact]
    public void HintHidesOnSetUpAndReturnsOnEnter() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        _ = Looks.Press(w, System.Windows.Input.Key.Enter);
        Assert.Equal(Visibility.Visible, w.AHint.Visibility);
        for (int i = 0; i < 6 && !ReferenceEquals(Looks.Focused(w), w.ASetUp); i++) { _ = Looks.Tab(w); }
        Assert.Same(w.ASetUp, Looks.Focused(w));
        Assert.Equal(Visibility.Collapsed, w.AHint.Visibility);                   // "Press Tab to reach Set up" is out of date once the keyboard is on Set up
        w.AHeading.Focus();
        Assert.Same(w.AHeading, Looks.Focused(w));
        _ = Looks.Press(w, System.Windows.Input.Key.Enter);
        Assert.Equal(Visibility.Visible, w.AHint.Visibility);                     // a person who comes back to the question and presses Enter is told again
        w.Close();
    });

    [Fact]
    public void EnterOnScrollingTextShowsTheHint() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        w.AScroll.Focusable = true;   // it is reachable only when the text is longer than the window: made so here, whatever the screen
        _ = w.AScroll.Focus();
        Assert.Same(w.AScroll, Looks.Focused(w));
        Assert.Equal(Visibility.Collapsed, w.AHint.Visibility);
        Assert.False(Looks.Press(w, System.Windows.Input.Key.Enter));
        Assert.Equal(Visibility.Visible, w.AHint.Visibility);                     // before, nothing was said here: the same blank the hint is for
        Assert.False(w.Chosen);
        w.AHeading.Focus();
        Assert.Equal(Visibility.Visible, w.AHint.Visibility);                     // the question is where it was said: it stays
        w.Close();
    });

    [Fact]
    public void EnterOnSetUpAfterTabSetsUp() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        for (int i = 0; i < 6 && !ReferenceEquals(Looks.Focused(w), w.ASetUp); i++) { _ = Looks.Tab(w); }
        Assert.Same(w.ASetUp, Looks.Focused(w));                                  // Tab gets there: the question, the disclosure, Cancel, Set up
        Assert.False(w.Chosen);
        Assert.True(Looks.Press(w, System.Windows.Input.Key.Enter));              // the button took the key itself
        Assert.True(w.Chosen);
    });

    [Fact]
    public void EnterOnCancelIsCancelAndSetsUpNothing() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        for (int i = 0; i < 6 && !ReferenceEquals(Looks.Focused(w), w.ACancel); i++) { _ = Looks.Tab(w); }
        Assert.Same(w.ACancel, Looks.Focused(w));
        Assert.True(Looks.Press(w, System.Windows.Input.Key.Enter));
        Assert.False(w.Chosen);
        w.Close();
    });

    [Fact]
    public void DisclosureOpensForKeyboardAndScreenReader() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        ToggleButton header = Header(w.AExact);
        Assert.True(header.Focusable && header.IsTabStop);
        Assert.False(w.AExact.IsExpanded);
        ((System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(header)).Toggle();   // what a screen reader's press does
        Assert.True(w.AExact.IsExpanded);
        w.Close();
    });

    [Theory]
    [InlineData(System.Windows.Input.Key.Enter)]
    [InlineData(System.Windows.Input.Key.Space)]
    public void EnterOrSpaceOnDisclosureNeverSetsUp(System.Windows.Input.Key key) => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        Assert.False(w.ASetUp.IsDefault);                                          // Enter is not Set up, wherever the keyboard is, until Tab has put it on that button
        ToggleButton header = Header(w.AExact);
        _ = header.Focus();
        Assert.Same(header, Looks.Focused(w));
        Assert.True(Looks.Press(w, key));                                          // the header took the key
        Assert.True(w.AExact.IsExpanded);
        Assert.False(w.Chosen);
        Assert.True(w.IsVisible);
        // With no default button an Enter the header left alone would do nothing, so the rest is asked with Set up made the default, as it once was:
        // Enter on the header must still only close the disclosure, not agree (Windows' permission prompt would then be the only guard left).
        w.ASetUp.IsDefault = true;
        Assert.True(Looks.Press(w, key));
        Assert.False(w.AExact.IsExpanded);
        Assert.False(w.Chosen);
        Assert.True(w.IsVisible);
        w.Close();
    });

    [Fact]
    public void ItWearsTheFamilysLookInEverySet() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Assert.NotNull(w.TryFindResource("Brand.Style.Window"));
        Assert.Same(w.TryFindResource("Brand.Style.Window"), w.Style);
        Assert.Same(w.TryFindResource("Brand.Style.Text.Title"), w.AHeading.Style);
        foreach (TextBlock line in w.ALines.Children.OfType<TextBlock>()) { Assert.Same(w.TryFindResource("Brand.Style.Text.Body"), line.Style); }
        foreach (TextBlock note in w.AParagraphs.Children.OfType<TextBlock>()) { Assert.Same(w.TryFindResource("Brand.Style.Text.Secondary"), note.Style); }
        w.Close();
    });

    private static string HelpOf(UIElement element) => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(element).GetHelpText();

    /// <summary>
    /// The consent is heard before Set up can be pressed, once: the keyboard starts on the heading and the heading's name holds the question and every line (so the announcement of where the keyboard is
    /// says all of it), nothing else is announced as the window opens to compete with it, and the buttons say only what they do, short, instead of repeating the consent at each.
    /// </summary>
    [Fact]
    public void TheConsentIsHeardFromTheHeadingAsItOpensAndTheButtonsSayOnlyWhatTheyDo() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            Looks.ShowOutOfSight(w);
            _ = Sta.Until(() => said.Count > 0, TimeSpan.FromMilliseconds(500));   // give any announcement queued as the window opens the time to come
        }
        Assert.Same(w.AHeading, Looks.Focused(w));
        // ONE announcement, which is the keyboard's own: four lines announced as well (they were: four at once, each cut short by the next and by the heading's) would drown it
        Assert.Empty(said);
        List<TextBlock> lines = w.ALines.Children.OfType<TextBlock>().ToList();
        Assert.All(lines, line => Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(line)));
        string focusName = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHeading).GetName();
        Assert.Equal(SetupNotice.Spoken, focusName);   // what is said when the keyboard lands: the question, then every line, whole
        Assert.StartsWith(SetupNotice.Heading, focusName, StringComparison.Ordinal);       // the question first
        foreach (string line in OnShow(w).Split('\n')) { Assert.Contains(line, focusName, StringComparison.Ordinal); }   // then every line a person sees
        Assert.Contains("no data or speed limit", focusName, StringComparison.Ordinal);
        Assert.Contains("Google and BlackBerry", focusName, StringComparison.Ordinal);
        Assert.Contains("Windows will ask for your permission next.", focusName, StringComparison.Ordinal);
        Assert.DoesNotContain("described above", focusName, StringComparison.Ordinal);   // a reader cannot find "above"
        // the buttons are short: 86 words said at each one was read again every time the keyboard moved between them
        Assert.Equal(SetupNotice.SetUpHelp, HelpOf(w.ASetUp));
        Assert.Equal(SetupNotice.CancelHelp, HelpOf(w.ACancel));
        Assert.True(HelpOf(w.ASetUp).Split(' ').Length <= 12 && HelpOf(w.ACancel).Split(' ').Length <= 12);
        Assert.Contains("Windows asks for your permission", HelpOf(w.ASetUp), StringComparison.Ordinal);   // what pressing it leads to
        w.Close();
    });

    /// <summary>Every name and help text a screen reader can reach from the window, walking the tree it is given (the window's own included).</summary>
    private static List<string> TreeWords(System.Windows.Automation.Peers.AutomationPeer peer)
    {
        List<string> words = [peer.GetName(), peer.GetHelpText()];
        foreach (System.Windows.Automation.Peers.AutomationPeer child in peer.GetChildren() ?? []) { words.AddRange(TreeWords(child)); }
        return words;
    }

    /// <summary>
    /// The 0.9.8 build's tree held the consent three times (the window's description, an announcement and the text itself), and the window was called only "Puddle Jumper". A screen reader
    /// is given it once, as the name of the heading where the keyboard starts: the window has no description repeating it, and the lines on show are not in the tree a second time. The title says
    /// what the window is: that it comes before anything is set up. Checked in a laid-out window at 100%, 150% and 225% text and in high contrast, where the tree is built the same way.
    /// </summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(150, false)]
    [InlineData(225, false)]
    [InlineData(100, true)]
    public void ReaderTreeHoldsConsentOnceAndTitleNamesWindow(int textScale, bool highContrast) => Sta.Run(() =>
    {
        using IDisposable scale = TextScale.Force(textScale);
        using IDisposable? contrast = highContrast ? Sgc.Shell.Design.BrandTheme.Force(Sgc.Shell.Design.BrandMode.HighContrast) : null;
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        System.Windows.Automation.Peers.AutomationPeer window = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w);
        Assert.Equal(SetupNotice.WindowTitle, window.GetName());                   // what a reader says as the window opens
        Assert.Equal("Before you start sharing in Puddle Jumper", w.Title);
        Assert.Contains("Puddle Jumper", w.Title, StringComparison.Ordinal);      // still whose window it is
        Assert.Equal(string.Empty, window.GetHelpText());                           // no description repeating the consent
        Assert.Equal("Puddle Jumper", w.AHeader.Title);                            // the band, which the eye sees, keeps the name
        List<string> words = TreeWords(window);
        foreach (string line in SetupNotice.Lines.Append(SetupNotice.Next))
        {
            Assert.Equal(1, words.Count(text => text.Contains(line.Replace('\u00A0', ' '), StringComparison.Ordinal)));   // once: in the heading's name
        }
        Assert.Equal(1, words.Count(text => text.Contains(SetupNotice.Heading, StringComparison.Ordinal)));
        Assert.Contains(SetupNotice.Spoken, words);
        Assert.Equal(SetupNotice.Lines.Count, w.ALines.Children.Count);             // and the eye still sees every line
        Assert.All(w.ALines.Children.OfType<TextBlock>(), line => Assert.True(line.ActualHeight > 0));
        w.Close();
    });

    /// <summary>
    /// Issue #15, the other half: the lines on show are left out of the tree a reader walks, but a reader's mouse or touch reading asks what is under a point, and an unnamed group there
    /// would say nothing. Asking the window what is at the middle of each line finds the heading, whose name is the question and every line. Laid out at 100%, 150% and 225% text and in high contrast.
    /// </summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(150, false)]
    [InlineData(225, false)]
    [InlineData(100, true)]
    public void PointingAtTheLinesFindsTheHeadingWhoseNameSaysThem(int textScale, bool highContrast) => Sta.Run(() =>
    {
        using IDisposable scale = TextScale.Force(textScale);
        using IDisposable? contrast = highContrast ? Sgc.Shell.Design.BrandTheme.Force(Sgc.Shell.Design.BrandMode.HighContrast) : null;
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        System.Windows.Automation.Peers.AutomationPeer window = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w);
        System.Windows.Automation.Peers.AutomationPeer heading = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHeading);
        Rect view = new(w.AScroll.PointToScreen(new Point(0, 0)), w.AScroll.PointToScreen(new Point(w.AScroll.ViewportWidth, w.AScroll.ViewportHeight)));
        int pointed = 0;
        foreach (TextBlock line in w.ALines.Children.OfType<TextBlock>())
        {
            Point middle = line.PointToScreen(new Point(line.ActualWidth / 2, line.ActualHeight / 2));
            if (!view.Contains(middle)) { continue; }   // scrolled out of view at large text: nothing is under that point
            Assert.Same(heading, window.GetPeerFromPoint(middle));
            pointed++;
        }
        Assert.True(pointed > 0, "no line was in view to point at");
        w.AScroll.ScrollToEnd();
        Looks.Settle(w);
        Assert.Same(heading, window.GetPeerFromPoint(w.ANext.PointToScreen(new Point(w.ANext.ActualWidth / 2, w.ANext.ActualHeight / 2))));   // the last line, under the account, too
        Assert.Same(heading, window.GetPeerFromPoint(w.AHeading.PointToScreen(new Point(w.AHeading.ActualWidth / 2, w.AHeading.ActualHeight / 2))));   // and the heading itself
        Assert.Equal(SetupNotice.Spoken, heading.GetName());
        w.Close();
    });

    /// <summary>
    /// sgc-labs/sgc-shared#84: on a 1920 by 1080 screen at 100% with "Exactly what is shared" open, the window grows until it holds all the text or fills the screen's work area.
    /// It never stops short of the screen with text still hidden; the account is a hair taller than that screen, so the last pixel or two scrolls.
    /// </summary>
    [Fact]
    public void WithTheAccountOpenOnAFullHdScreenTheWindowGrowsToHoldIt() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1920, 1040));   // a 1080 screen less the taskbar
        using IDisposable scale = TextScale.Force(100);
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        double closed = w.ActualHeight;
        w.AExact.IsExpanded = true;
        Looks.Settle(w);
        Assert.True(w.ActualHeight > closed, $"the window stayed {closed} high with the account open");
        Assert.True(w.ActualHeight <= 1040, $"{w.ActualHeight} is taller than the screen");
        Assert.True(w.AScroll.ScrollableHeight < 1 || w.ActualHeight >= 1040 - 0.5, $"the window is {w.ActualHeight} high, short of the screen, and {w.AScroll.ScrollableHeight} of the text is still hidden");
        w.Close();
    });

    [Fact]
    public void DefaultsCountOnlyTheChoicesThisPcHas()
    {
        Assert.Contains("no monthly limit, and paused while this PC is on battery or a limited-data connection. You can change all four in Settings.", SetupNotice.DefaultsFor(battery: true, home: true), StringComparison.Ordinal);
        Assert.Contains("people at once, no monthly limit, and paused while this PC is on a limited-data connection. You can change all three in Settings.", SetupNotice.DefaultsFor(battery: false, home: true), StringComparison.Ordinal);
        Assert.DoesNotContain("speed", SetupNotice.DefaultsFor(battery: true, home: true), StringComparison.Ordinal);

        // before Windows 10 version 2004 the sharing program cannot tell, so no pause for it is said and it is not counted
        Assert.Contains("no speed limit, and paused while this PC is on battery. You can change all four in Settings.", SetupNotice.DefaultsFor(battery: true, metered: false), StringComparison.Ordinal);
        Assert.Contains("people at once, no monthly limit and no speed limit. You can change all three in Settings.", SetupNotice.DefaultsFor(battery: false, metered: false), StringComparison.Ordinal);
        Assert.Contains("no monthly limit, and paused while this PC is on battery. You can change all three in Settings.", SetupNotice.DefaultsFor(battery: true, home: true, metered: false), StringComparison.Ordinal);
        Assert.Contains("people at once and no monthly limit. You can change both in Settings.", SetupNotice.DefaultsFor(battery: false, home: true, metered: false), StringComparison.Ordinal);

        // and the notice's own paragraphs say the same, so no pause is promised that this Windows cannot make
        Assert.Contains(SetupNotice.DefaultsFor(battery: true, metered: false), SetupNotice.ParagraphsFor(true, metered: false));
        Assert.DoesNotContain(SetupNotice.ParagraphsFor(true, metered: false), p => p.Contains("limited-data", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, "no monthly limit, and paused while this PC is on battery or a limited-data connection. You can change all four in Settings.")]
    [InlineData(false, "people at once, no monthly limit, and paused while this PC is on a limited-data connection. You can change all three in Settings.")]
    public void TheNoticeOnWindowsHomeSpeaksOfNoSpeedLimit(bool battery, string ending) => Sta.Run(() =>
    {
        Func<bool>? before = RealPc.TestHomeEdition;
        RealPc.TestHomeEdition = () => true;
        try
        {
            using (BatteryPresence.Force(battery))
            {
                SetupNoticeWindow w = new();
                Assert.Contains(ending, Disclosure(w), StringComparison.Ordinal);
                Assert.Contains(SetupNotice.LineLimitsHome.Replace('\u00A0', ' '), OnShow(w), StringComparison.Ordinal);
                string heard = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHeading).GetName();
                Assert.DoesNotContain("speed", OnShow(w) + Disclosure(w) + heard, StringComparison.OrdinalIgnoreCase);
                w.Close();
            }
        }
        finally
        {
            RealPc.TestHomeEdition = before;
        }
    });

    // ---- the account leaves out the battery on a PC that has none

    [Fact]
    public void TheAccountSaysPausedOnBatteryOnlyOnAPcThatHasABatteryAndSaysTheNumberOfChoicesItLeavesYou() => Sta.Run(() =>
    {
        using (BatteryPresence.Force(true))
        {
            SetupNoticeWindow with = new();
            Assert.Contains("and paused while this PC is on battery or a limited-data connection. You can change all five in Settings.", Disclosure(with), StringComparison.Ordinal);
            // a PC with a battery may be carried to work, school or abroad, so it is told to remove sharing first, on show and before what comes next
            Assert.Equal([SetupNotice.LineWho, SetupNotice.LineSees, SetupNotice.LineLimits, SetupNotice.LineTravels], with.ALines.Children.OfType<TextBlock>().Select(t => t.Text));
            Assert.Contains(SetupNotice.LineTravels, System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(with.AHeading).GetName(), StringComparison.Ordinal);
            with.Close();
        }
        using (BatteryPresence.Force(false))
        {
            SetupNoticeWindow without = new();
            string account = Disclosure(without);
            Assert.DoesNotContain("battery", account, StringComparison.OrdinalIgnoreCase);                // nothing about a battery on a PC with none
            Assert.Contains($"{SetupNotice.People} people at once, no monthly limit, no speed limit, and paused while this PC is on a limited-data connection. You can change all four in Settings.", account, StringComparison.Ordinal);
            Assert.Equal(6, without.AParagraphs.Children.Count);                                         // the same six, one of them shorter
            Assert.DoesNotContain("battery", OnShow(without), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(SetupNotice.LineTravels, OnShow(without), StringComparison.Ordinal);   // no travel line on a PC with no battery
            Assert.Equal(3, without.ALines.Children.Count);
            Assert.DoesNotContain("battery", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(without.AHeading).GetName(), StringComparison.OrdinalIgnoreCase);   // nor in what a reader is told
            without.Close();
        }
        // the four choices it names are the four that Settings shows on a PC with no battery: people, data, speed and the metered connection
        using (BatteryPresence.Force(false))
        {
            SettingsWindow settings = new(new PuddleJumper.Core.SnowflakeSettings(10, 12345, 0, 1, true, true), 0);
            Assert.False(settings.BatteryShown);
            settings.Close();
        }
    });

    [Fact]
    public void TheBandsMarkIsHiddenFromScreenReaders() => Sta.Run(() =>
    {
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        UIElement mark = (UIElement)w.AHeader.Mark!;
        Assert.Null(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(mark));   // no peer: the long sentence about a ring and a spaceship is not read at the top of a question about consent
        Assert.DoesNotContain(DrawnTree.Below(mark).OfType<UIElement>(), e => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(e) is not null);   // nor anything inside it
        Assert.Equal("Puddle Jumper", w.AHeader.Title);
        w.Close();
    });

    [Fact]
    public void TheHeadingAndTheDisclosureHeaderFollowTheTextSize() => Sta.Run(() =>
    {
        (double heading, double header, double line) Sizes()
        {
            SetupNoticeWindow w = new();
            Looks.ShowOutOfSight(w);
            (double, double, double) sizes = (w.AHeading.FontSize, Header(w.AExact).FontSize, w.ALines.Children.OfType<TextBlock>().First().FontSize);
            w.Close();
            return sizes;
        }
        (double h100, double d100, double l100) = Sizes();
        using (TextScale.Force(225))
        {
            (double h225, double d225, double l225) = Sizes();
            Assert.Equal(h100 * 2.25, h225, 0.02);
            Assert.Equal(d100 * 2.25, d225, 0.02);
            Assert.Equal(l100 * 2.25, l225, 0.02);
        }
    });

    /// <summary>
    /// "Windows will ask for your permission next." is the last thing read before a button: under "Exactly what is shared", closed or open, and above the buttons,
    /// in the family's body text with a 16 pixel gap above it. Laid out at 100% and 225% text.
    /// </summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(100, true)]
    [InlineData(225, false)]
    public void WhatComesNextIsTheLastLineAboveTheButtons(int textScale, bool open) => Sta.Run(() =>
    {
        using IDisposable scale = TextScale.Force(textScale);
        SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        w.AExact.IsExpanded = open;
        Looks.Settle(w);
        Assert.Equal(SetupNotice.Next, w.ANext.Text);
        Assert.Same(w.TryFindResource("Brand.Style.Text.Body"), w.ANext.Style);
        Assert.Equal(16, w.ASaidNext.Margin.Top);
        Panel body = (Panel)w.ASaidNext.Parent;
        Assert.Same(body, w.AExact.Parent);
        Assert.Equal(body.Children.Count - 1, body.Children.IndexOf(w.ASaidNext));   // the last thing in the text
        Assert.True(body.Children.IndexOf(w.AExact) < body.Children.IndexOf(w.ASaidNext));
        double exactBottom = w.AExact.TranslatePoint(new Point(0, w.AExact.ActualHeight), w).Y;
        double nextTop = w.ANext.TranslatePoint(new Point(0, 0), w).Y;
        double buttonsTop = w.ASetUp.TranslatePoint(new Point(0, 0), w).Y;
        Assert.True(nextTop >= exactBottom, "the line is drawn under the account");
        Assert.True(w.AScroll.TranslatePoint(new Point(0, w.AScroll.ActualHeight), w).Y <= buttonsTop + 0.5, "the text, and so the line, ends above the buttons");
        Assert.True(w.ANext.ActualHeight > 0);
        w.Close();
    });
}
