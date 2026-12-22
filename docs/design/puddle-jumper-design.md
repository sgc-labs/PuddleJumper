# Puddle Jumper design language

Status: built, drawn in the gallery and applied to every window of Puddle Jumper.

The words and numbers here are not a second copy of anything. The colours and pairings in sections 3 and 4 are generated from `src/Sgc.Shell/Design/BrandLight.xaml`, `BrandDark.xaml` and `BrandContrast.cs`, the copy in section 11 is what the mock-ups in `tests/PuddleJumper.App.Tests/Design/` show, and the word budgets in section 10 are enforced by `WordBudgetTests`. If one of them changes, a test fails until this document says the same.

## 1. What was wrong, and what this is

The windows were stock Fluent with no brand colour, a plain header, and a paragraph of explanation under every control. They read as generic and wordy. The design language below fixes both with one idea each:

- **Brand.** A calm, dark brand band sits at the top of every window. The logo's own blue and orange appear once, as a thin line under the band, and nowhere else. The "working" emblem's ring is blue alone. Each window has one large statement, and everything else is quiet.
- **Words.** Every window has a hard budget of words on show. Anything that explains goes behind a closed "Learn more" or an info glyph. The setup notice keeps its consent and its honesty. It shows four short lines with every fact a person might refuse over, and the full account is one click away.

The built-in Fluent theme is only the base the controls are drawn on. Every control that matters is restyled, so nothing here depends on it.

## 2. Brand character

Calm, capable and kind. The app helps strangers get online, quietly, in the background. It should feel like a well made piece of infrastructure, not a toy and not a security product.

| Is | Is not |
|---|---|
| Quiet, with one clear thing to look at | Busy, with every state shouting |
| Dark band, light page (or dark page): a ring seen from outside | Neon, gradient everywhere, glass |
| Plain words a beginner knows | Jargon, "the proxy", "the service", "the host" |
| Honest: what is shared is one click away, always | Hiding the consent behind friendliness |
| One slow breath while it works | Spinners, pulsing, anything that asks for attention |

Signature elements, used the same way in every window:

1. **The band.** The brand surface (`#1E2227` in light and dark). The app's mark and name sit on the left, and the app's own links on the right. A 3 px line along its bottom edge runs from the logo's blue (`#338CED`) to its orange (`#E76624`).
2. **The emblem.** A disc with a shape in it, so the state is a shape as well as a colour. When it is working, a thin ring in the logo's blue surrounds it. The ring is one colour, never blue to orange, because a split ring reads as another well-known pair of rings. It is the only large graphic in a window.
3. **The page.** A pale cool grey (light) or near black (dark), with white or slightly raised cards. The band and the emblem are then the only strong things.
4. **The banner** (About only): the band made large, with the mark, the name, the version and a few faint stars. It is the one place decoration is allowed.

The shared library holds no app's mark: each app passes its own mark to the band (`BrandHeader.Mark`). Chappa'ai and MALP take the same tokens, styles and controls and bring their own mark.

## 3. Colour

All colours are tokens (`Brand.<Name>`), looked up as dynamic resources, so one dictionary swap changes every window. Three dictionaries hold the same keys: `BrandLight.xaml`, `BrandDark.xaml` and `BrandHighContrast.xaml`. `BrandTheme.Follow` puts the current set at the top level of the application's resources. It swaps the set there when Windows' theme or high contrast changes. A swap inside the dictionary loaded from `Brand.xaml` does not reach windows that are already open, so it is not used. A test with a real application and an open window checks dark, high contrast and light.

| Token | Light | Dark | High contrast |
|---|---|---|---|
| `Brand.Window` | #F3F5F8 | #14171B | Window |
| `Brand.Card` | #FFFFFF | #1D2127 | Window |
| `Brand.Well` | #E9EDF2 | #0F1215 | Window |
| `Brand.Header` | #1E2227 | #1E2227 | Window |
| `Brand.HeaderRim` | #2B3037 | #2B3037 | WindowText |
| `Brand.HeaderHover` | #2B3037 | #2B3037 | Window |
| `Brand.Text` | #14181D | #F2F4F6 | WindowText |
| `Brand.TextSecondary` | #4A5461 | #A9B1BB | WindowText |
| `Brand.TextDisabled` | #7C8591 | #79818B | GrayText |
| `Brand.HeaderText` | #F2F4F6 | #F2F4F6 | WindowText |
| `Brand.HeaderMuted` | #A3A9AF | #A3A9AF | WindowText |
| `Brand.AccentText` | #165CB8 | #6AADF5 | HotTrack |
| `Brand.QuietEdge` | #165CB8 | #6AADF5 | WindowText |
| `Brand.DangerText` | #B42828 | #FF8D8D | WindowText |
| `Brand.Accent` | #1B66C9 | #4C9AF2 | Highlight |
| `Brand.AccentHover` | #1757AE | #6AADF5 | Highlight |
| `Brand.AccentPressed` | #124790 | #3C86DB | Highlight |
| `Brand.OnAccent` | #FFFFFF | #0A1220 | HighlightText |
| `Brand.Focus` | #1B66C9 | #79B6FF | Highlight |
| `Brand.FocusOnHeader` | #79B6FF | #79B6FF | Highlight |
| `Brand.Ring` | Transparent | Transparent | WindowText |
| `Brand.Border` | #D9DFE6 | #2D333B | WindowText |
| `Brand.BorderControl` | #7A8594 | #7C8591 | WindowText |
| `Brand.KnobOn` | #FFFFFF | #0A1220 | HighlightText |
| `Brand.KnobOff` | #5A6472 | #C5CCD5 | WindowText |
| `Brand.Good` | #1C7C45 | #3DBB78 | WindowText |
| `Brand.Paused` | #5B6675 | #9AA5B4 | WindowText |
| `Brand.Warning` | #9A5B00 | #E8A93A | WindowText |
| `Brand.Problem` | #C23030 | #FF7B7B | WindowText |
| `Brand.GoodTint` | #381C7C45 | #403DBB78 | Transparent |
| `Brand.PausedTint` | #385B6675 | #409AA5B4 | Transparent |
| `Brand.WarningTint` | #389A5B00 | #40E8A93A | Transparent |
| `Brand.ProblemTint` | #38C23030 | #40FF7B7B | Transparent |
| `Brand.Blue` | #338CED | #338CED | WindowText |
| `Brand.Orange` | #E76624 | #E76624 | WindowText |
| `Brand.Star` | #A3A9AF | #A3A9AF | Transparent |

Notes:

- **Surfaces.** `Window` is the page, `Card` is a raised card on it, `Well` is a sunken area (a disabled number box, a code block), `Header` is the band.
- **Text.** `Text` is for what a person reads, and `TextSecondary` for notes and units. `TextDisabled` is only for things that are off. It is exempt from contrast, as WCAG allows for disabled controls, and is never the only way to tell something is off.
- **Two text accents.** `AccentText` (quiet buttons and Learn more) and `DangerText` (the removal buttons) are separate from the fills `Accent` and `Problem`. Text needs 4.5 to 1 and a fill needs 3 to 1, so the text versions are darker in light and lighter in dark.
- **State.** `Good`, `Paused`, `Warning` and `Problem` are the four states. They are never the only signal: each has its own shape (circle, ring, triangle, diamond) and a word. The `*Tint` tokens are the faint halo behind the emblem and are decoration only.
- **The brand pair.** `Blue` and `Orange` are the logo's colours, and `Hairline` is the gradient between them. The gradient is used only for the line under the band and the progress bar's fill. The ring on the working emblem is `Blue` alone.
- **Stars.** `Star` is the faint dots on the About banner.

### High contrast

In a Windows high contrast theme the brand colours disappear. Every token in `BrandHighContrast.xaml` is a Windows system colour. The file has no colour of its own, and a test fails if it ever gets one. So the window follows whichever theme the person chose:

- surfaces are `Window`, text is `WindowText`, a link-like accent is `HotTrack`, the primary button is `Highlight` with `HighlightText`, disabled things are `GrayText`;
- the band is a window-coloured bar with a `WindowText` line under it, and the hairline is that one line. The tints, the halo, the stars and the shadows are gone;
- the four states are all `WindowText` and differ only by shape and word, which is why the shapes exist;
- borders are `WindowText`, one pixel, so every card and control has an edge. The quiet buttons have no fill: Licence, Delete logs, the removal buttons, and Settings and About on the band. They take their edge from `Brand.Ring`, which is clear in the light and dark sets and `WindowText` here. So they too look like buttons.

Puddle Jumper also follows a change from one high contrast theme to another while it is open, such as high contrast black to white. The answer to "which set" stays high contrast, so a swap would do nothing. The colours stay as Windows had them when the set was loaded. So `BrandTheme.Follow` keeps a snapshot of the six Windows colours the high contrast set takes: window, window text, highlight, highlight text, hot track and grey text. It loads the set again only when one of them differs from the last load. Windows sends a report for many settings, and several times for one change. A report that moves neither the set nor a colour leaves the dictionary alone, and so every open window. The first report can arrive before WPF has updated its own copy of the colours. So the follower looks once more a second after the last report. This is the same wait as `LookWatcher`, the tray icons' watcher. Its timer is stopped and detached when the follower is let go. After a look that reloaded, the follower tells its callback again. Tests hold four things. The open windows' tokens take the new colours, and the stand-in for the application's resources is told no more than the application's is. Colours that arrive after the first look are taken by the later one. A report that moves nothing loads nothing. A follower let go of with a look waiting does nothing and is not kept alive. `BrandTheme.cs` is in the shared library, which Chappa'ai and MALP are built against. Neither calls it today. Puddle Jumper does, and so does the shared progress window, which only Puddle Jumper uses. So nothing changes for Chappa'ai and MALP now, and when they do call it their high contrast follows the same way. In high contrast the logo is the one-colour mark (`assets/logo-pj/mark-mono.svg`). It is drawn by reference to Windows' text colour, so it follows without being drawn again.

The gallery draws high contrast with a stand-in for Windows' "High contrast black" colours, because a test cannot switch on the real theme. These are the `-high-contrast` set of pictures.

## 4. Contrast

Every pairing the design uses is listed in `BrandContrast.Pairings` and checked by `BrandTokenTests` for light and for dark (text 4.5 to 1 or better, shapes a person must see 3 to 1 or better, WCAG 2.2). The table below is worked out from the same token files, and `ContrastTableTests` fails when a row differs from them, so it cannot drift.

| Drawn | On | Used for | Light | Dark | Needs |
|---|---|---|---|---|---|
| `Text` #14181D / #F2F4F6 | `Window` #F3F5F8 / #14171B | body text on the window | 16.32 | 16.31 | 4.5 |
| `Text` #14181D / #F2F4F6 | `Card` #FFFFFF / #1D2127 | body text on a card | 17.82 | 14.66 | 4.5 |
| `Text` #14181D / #F2F4F6 | `Well` #E9EDF2 / #0F1215 | text in a sunken area | 15.16 | 17.04 | 4.5 |
| `TextSecondary` #4A5461 / #A9B1BB | `Window` #F3F5F8 / #14171B | notes and units on the window | 7.04 | 8.30 | 4.5 |
| `TextSecondary` #4A5461 / #A9B1BB | `Card` #FFFFFF / #1D2127 | notes and units on a card | 7.69 | 7.46 | 4.5 |
| `TextSecondary` #4A5461 / #A9B1BB | `Well` #E9EDF2 / #0F1215 | notes in a sunken area | 6.54 | 8.67 | 4.5 |
| `AccentText` #165CB8 / #6AADF5 | `Window` #F3F5F8 / #14171B | quiet buttons and Learn more on the window | 5.90 | 7.63 | 4.5 |
| `AccentText` #165CB8 / #6AADF5 | `Card` #FFFFFF / #1D2127 | quiet buttons and Learn more on a card | 6.45 | 6.86 | 4.5 |
| `QuietEdge` #165CB8 / #6AADF5 | `Window` #F3F5F8 / #14171B | the outline of a quiet button on the window | 5.90 | 7.63 | 3 |
| `QuietEdge` #165CB8 / #6AADF5 | `Card` #FFFFFF / #1D2127 | the outline of a quiet button on a card | 6.45 | 6.86 | 3 |
| `QuietEdge` #165CB8 / #6AADF5 | `Well` #E9EDF2 / #0F1215 | the outline of a quiet button in a sunken area | 5.48 | 7.97 | 3 |
| `DangerText` #B42828 / #FF8D8D | `Window` #F3F5F8 / #14171B | removal buttons on the window | 5.87 | 8.09 | 4.5 |
| `DangerText` #B42828 / #FF8D8D | `Card` #FFFFFF / #1D2127 | removal buttons on a card | 6.41 | 7.27 | 4.5 |
| `OnAccent` #FFFFFF / #0A1220 | `Accent` #1B66C9 / #4C9AF2 | primary button label | 5.54 | 6.44 | 4.5 |
| `OnAccent` #FFFFFF / #0A1220 | `AccentHover` #1757AE / #6AADF5 | primary button label, hovered | 6.97 | 7.95 | 4.5 |
| `OnAccent` #FFFFFF / #0A1220 | `AccentPressed` #124790 / #3C86DB | primary button label, pressed | 9.01 | 5.02 | 4.5 |
| `HeaderText` #F2F4F6 / #F2F4F6 | `Header` #1E2227 / #1E2227 | the name in the brand header, and its links | 14.50 | 14.50 | 4.5 |
| `HeaderMuted` #A3A9AF / #A3A9AF | `Header` #1E2227 / #1E2227 | the edged header button's edge and the line under the version, on the band | 6.74 | 6.74 | 4.5 |
| `HeaderText` #F2F4F6 / #F2F4F6 | `HeaderHover` #2B3037 / #2B3037 | a header link, hovered | 12.05 | 12.05 | 4.5 |
| `HeaderText` #F2F4F6 / #F2F4F6 | `HeaderPressed` #383E47 / #383E47 | a header link, pressed | 9.78 | 9.78 | 4.5 |
| `HeaderMuted` #A3A9AF / #A3A9AF | `HeaderHover` #2B3037 / #2B3037 | the edged header button, hovered | 5.60 | 5.60 | 3 |
| `HeaderMuted` #A3A9AF / #A3A9AF | `HeaderPressed` #383E47 / #383E47 | the edged header button, pressed | 4.54 | 4.54 | 3 |
| `AccentText` #165CB8 / #6AADF5 | `Well` #E9EDF2 / #0F1215 | quiet buttons, Learn more and the info glyph, hovered | 5.48 | 7.97 | 4.5 |
| `DangerText` #B42828 / #FF8D8D | `Well` #E9EDF2 / #0F1215 | removal buttons, hovered | 5.45 | 8.45 | 4.5 |
| `Text` #14181D / #F2F4F6 | `Pressed` #D9DFE6 / #2D333B | secondary button label, pressed | 13.28 | 11.56 | 4.5 |
| `AccentText` #165CB8 / #6AADF5 | `Pressed` #D9DFE6 / #2D333B | quiet button label, pressed | 4.80 | 5.40 | 4.5 |
| `DangerText` #B42828 / #FF8D8D | `Pressed` #D9DFE6 / #2D333B | removal button label, pressed | 4.78 | 5.73 | 4.5 |
| `Accent` #1B66C9 / #4C9AF2 | `Window` #F3F5F8 / #14171B | primary button and switch on the window | 5.07 | 6.17 | 3 |
| `Accent` #1B66C9 / #4C9AF2 | `Card` #FFFFFF / #1D2127 | primary button and switch on a card | 5.54 | 5.55 | 3 |
| `AccentHover` #1757AE / #6AADF5 | `Window` #F3F5F8 / #14171B | primary button on the window, hovered | 6.39 | 7.63 | 3 |
| `AccentHover` #1757AE / #6AADF5 | `Card` #FFFFFF / #1D2127 | primary button on a card, hovered | 6.97 | 6.86 | 3 |
| `AccentPressed` #124790 / #3C86DB | `Window` #F3F5F8 / #14171B | primary button on the window, pressed | 8.25 | 4.82 | 3 |
| `AccentPressed` #124790 / #3C86DB | `Card` #FFFFFF / #1D2127 | primary button on a card, pressed | 9.01 | 4.33 | 3 |
| `BorderControl` #7A8594 / #7C8591 | `Window` #F3F5F8 / #14171B | edge of a control on the window | 3.43 | 4.81 | 3 |
| `BorderControl` #7A8594 / #7C8591 | `Card` #FFFFFF / #1D2127 | edge of a control on a card | 3.74 | 4.33 | 3 |
| `BorderControl` #7A8594 / #7C8591 | `Well` #E9EDF2 / #0F1215 | edge of a control in a sunken area | 3.18 | 5.03 | 3 |
| `Focus` #1B66C9 / #79B6FF | `Window` #F3F5F8 / #14171B | keyboard focus ring on the window | 5.07 | 8.52 | 3 |
| `Focus` #1B66C9 / #79B6FF | `Card` #FFFFFF / #1D2127 | keyboard focus ring on a card | 5.54 | 7.66 | 3 |
| `FocusOnHeader` #79B6FF / #79B6FF | `Header` #1E2227 / #1E2227 | keyboard focus ring on the dark band (Settings and About) | 7.57 | 7.57 | 3 |
| `Good` #1C7C45 / #3DBB78 | `Window` #F3F5F8 / #14171B | working shape on the window | 4.78 | 7.34 | 3 |
| `Good` #1C7C45 / #3DBB78 | `Card` #FFFFFF / #1D2127 | working shape on a card | 5.23 | 6.60 | 3 |
| `Paused` #5B6675 / #9AA5B4 | `Window` #F3F5F8 / #14171B | not helping shape on the window | 5.34 | 7.20 | 3 |
| `Paused` #5B6675 / #9AA5B4 | `Card` #FFFFFF / #1D2127 | not helping shape on a card | 5.83 | 6.48 | 3 |
| `Warning` #9A5B00 / #E8A93A | `Window` #F3F5F8 / #14171B | warning shape on the window | 4.97 | 8.70 | 3 |
| `Warning` #9A5B00 / #E8A93A | `Card` #FFFFFF / #1D2127 | warning shape on a card | 5.43 | 7.83 | 3 |
| `Problem` #C23030 / #FF7B7B | `Window` #F3F5F8 / #14171B | not working shape on the window | 5.11 | 7.17 | 3 |
| `Problem` #C23030 / #FF7B7B | `Card` #FFFFFF / #1D2127 | not working shape on a card | 5.59 | 6.44 | 3 |
| `GoodOnHeader` #3DBB78 / #3DBB78 | `Header` #1E2227 / #1E2227 | working shape on the dark band (an app's About) | 6.53 | 6.53 | 3 |
| `PausedOnHeader` #9AA5B4 / #9AA5B4 | `Header` #1E2227 / #1E2227 | not helping shape on the dark band (an app's About) | 6.41 | 6.41 | 3 |
| `WarningOnHeader` #E8A93A / #E8A93A | `Header` #1E2227 / #1E2227 | warning shape on the dark band (an app's About) | 7.74 | 7.74 | 3 |
| `ProblemOnHeader` #FF7B7B / #FF7B7B | `Header` #1E2227 / #1E2227 | not working shape on the dark band (an app's About) | 6.37 | 6.37 | 3 |
| `KnobOn` #FFFFFF / #0A1220 | `Accent` #1B66C9 / #4C9AF2 | switch knob when on | 5.54 | 6.44 | 3 |
| `KnobOn` #FFFFFF / #0A1220 | `TextDisabled` #7C8591 / #79818B | switch knob when on and greyed out, on its grey track | 3.74 | 4.75 | 3 |
| `KnobOff` #5A6472 / #C5CCD5 | `Well` #E9EDF2 / #0F1215 | switch knob when off, in a sunken area | 5.10 | 11.61 | 3 |
| `KnobOff` #5A6472 / #C5CCD5 | `Card` #FFFFFF / #1D2127 | switch knob when off, on a card | 6.00 | 9.99 | 3 |
| `Blue` #338CED / #338CED | `Header` #1E2227 / #1E2227 | the hairline's blue end on the header | 4.66 | 4.66 | 3 |
| `Orange` #E76624 / #E76624 | `Header` #1E2227 / #1E2227 | the hairline's orange end on the header | 4.82 | 4.82 | 3 |
| `Blue` #338CED / #338CED | `Card` #FFFFFF / #1D2127 | the progress bar's fill, blue end, on its track | 3.43 | 4.71 | 3 |
| `Orange` #E76624 / #E76624 | `Card` #FFFFFF / #1D2127 | the progress bar's fill, orange end, on its track | 3.32 | 4.87 | 3 |
| `Blue` #338CED / #338CED | `Window` #F3F5F8 / #14171B | the progress bar's fill, blue end, on the window | 3.14 | 5.23 | 3 |
| `Orange` #E76624 / #E76624 | `Window` #F3F5F8 / #14171B | the progress bar's fill, orange end, on the window | 3.04 | 5.41 | 3 |
| `ChartUse` #1F5FBF / #3D8BFF | `Card` #FFFFFF / #1D2127 | the history charts' bars on a card | 6.09 | 4.88 | 3 |
| `ChartUse` #1F5FBF / #3D8BFF | `Window` #F3F5F8 / #14171B | the history charts' bars on the window | 5.58 | 5.42 | 3 |
| `ChartLimit` #9A7000 / #F2C230 | `Card` #FFFFFF / #1D2127 | the history chart's allowance line on a card | 4.48 | 9.65 | 3 |
| `ChartLimit` #9A7000 / #F2C230 | `Window` #F3F5F8 / #14171B | the history chart's allowance line on the window | 4.10 | 10.73 | 3 |

The brand blue and orange are not text colours and are not asked to be. Under the band they form a line that carries no information a word does not also carry. They have more than 3 to 1 on the band. In the progress bar they do carry information: how far the work has gone. So the fill sits on a `Card`-coloured track, where it has at least 3.32 to 1. The track's end is drawn in `BorderControl`, 3.43 to 1 on the window. The track used to be on the sunken `Well`. There the fill had only 2.82 to 2.92 in the light set, and the track's old `Border` edge had 1.23 on the window. `BrandTokenTests` reads those edges from the drawn pixels in light, dark and high contrast.

Every edge or line the styles draw is either in the table or listed in `BrandContrast.UncheckedLines`, with the reason it needs no 3 to 1. A test reads the styles and fails for one that is neither. The test names the surfaces each checked edge is drawn on and asks for each of those rows. A known edge put on a new surface has to be added to the test by hand. The one that matters is `Border` (#D9DFE6 light, #2D333B dark). In light it has 1.23 to 1 on the window and 1.34 on a card; in dark, 1.41 and 1.27. It is the edge of the cards, the stat tiles, the footer bar, the dividers, the menu separators and the hero's disc. These are decoration: a card also differs by its surface and shadow, and its words tell what it holds. It is also the edge of disabled buttons and number boxes, which WCAG exempts. No button, switch or box a person uses is outlined in it. The one thing outlined in it that takes the keyboard is a stat tile whose figure is cut. It takes the keyboard only so that its tooltip can show the whole figure. Pressing it does nothing. While it has the keyboard, the focus ring marks it (`Focus`, in the table on the window and on a card). High contrast has no table here: its colours are Windows' own, and the shared tests check the same pairs on Windows' four contrast themes.

## 5. Type

Segoe UI Variable Text where Windows has it (Windows 11), Segoe UI otherwise. The token is `Brand.Font.Text`, with `Brand.Font.Display` for large sizes. Sizes are given at Windows' 100 percent text size. Every text style hands its size, line height and widths to `TextScale`. So all of them follow Windows' Text size setting, and the layout grows with them.

| Style (`Brand.Style.Text.*`) | Size / line | Weight | Used for |
|---|---|---|---|
| `Hero` | 28 / 34 (Display face) | Semibold | the one headline of a window |
| `Numeric` | 32 / 36 (Display face) | Semibold, tabular figures | the figure in a tile |
| `Title` | 20 / 26 | Semibold | a dialog's question, "Settings" |
| `Subtitle` | 16 / 22 | Semibold | the step in the progress window |
| `Body` | 14 / 20 | Regular | everything a person reads first |
| `Secondary` | 13 / 18 | Regular | notes behind a disclosure, units |
| `Caption` | 12 / 16 | Regular | "Updated 10:42", legal text |
| `Section` | 13 / 18 | Semibold | the small heading above a group |
| `Label` | the control's own | Regular | text inside a button: wraps and is centred |

Rules: one size step between neighbours at most; sentence case everywhere; no all capitals; no italics; a window has at most one `Hero` and the page never has more than three sizes on it.

## 6. Spacing, radius and elevation

**Spacing** is a 4 point grid: `Brand.Space.1` to `.7` are 4, 8, 12, 16, 24, 32 and 48. Windows have a 28 px side gutter (`Brand.Gutter`); a card's rows have 20 px; the footer bar is 16 px high on each side of its buttons. The smallest control is 36 px high (`Brand.Size.Control`).

**Radius.** `Small` 6 (a tooltip), `Control` 8 (a button, a text box), `Card` 12 (a card, a tile, a menu), `Pill` 999 (a switch). Nothing else.

**Elevation** has three levels and no more:

| Level | What | How |
|---|---|---|
| 0 | the page | none |
| 1 | a card or tile | a 1 px `Border` line, and a shadow of blur 18, depth 3, opacity `Brand.ShadowOpacity` (0.10 light, 0.35 dark, 0 in high contrast) |
| 2 | a menu, a tooltip | the same colour and opacity of shadow: a menu's is level 1's, a tooltip's smaller (blur 12, depth 2); with a `BorderControl` line |

Dialogs are not elevated: they are windows, and Windows draws their shadow.

## 7. Motion

Motion follows the family's rules (`lib/sgc-shared/DESIGN_SYSTEM.md` section 9): short Fluent transitions for controls, the hero, Learn more and the dialogs; one signature moment, the ring locking in when sharing connects while the window is open; and two loops, the breath and the mark in About. This section is about the breath. While the state is Good, the halo behind the emblem eases between its resting size and 6 percent larger, and between full strength and 55 percent, over 2.6 seconds each way (`BrandMotion.Breathe`, a sine ease).

Rules for the breath:

- It stops, and the emblem is still, when Windows' animation effects are off, over Remote Desktop and without hardware drawing (`MotionPreference.PrefersStill`). It follows that setting while the window is open.
- It stops while the window is not shown or is minimised. WPF still counts a minimised window as shown, so the breath watches the window's state too. It stops while the PC is locked or the session is disconnected (`SystemEvents.SessionSwitch`). That is one answer for the whole app. It is followed from the first breath, and Windows is asked then whether the PC is locked and whether the session is disconnected. So a state that turns Good, or a window that opens, while the PC is locked stays still until it is unlocked. Being connected again is not being unlocked, but Windows is asked again then whether it is still locked. At an unlock, Windows is asked whether a screen is connected. So a report that never came does not keep the breath still for good. It also stops when the state is not Good. A paused, warned or failed emblem never moves. A window that is only covered by another keeps breathing. WPF does not say when that happens, and finding out would cost more than the breath does.
- Asking again does not start it again. It changes only when whether it should breathe changes. So a window going from normal to maximised does not make the halo jump back to its resting size. When it stops, the clocks that drive it are taken out of WPF's timing tree, so none is left ticking.
- It is drawn at 20 frames a second (`BrandMotion.FramesPerSecond`), not WPF's 60. The breath takes five seconds a cycle, so more frames would add no change anyone can see.
- No state change is animated: the shape and colour change at once. The hero is a polite live region, so a screen reader is told when what it says changes. It is not told when only a number in it changes, such as "Helping 3 people" becoming "Helping 4 people" with a reading. It is not told while the hero is off the screen.
- No transitions on buttons beyond colour; no slides, no fades of whole windows.

## 8. Icons

Segoe Fluent Icons where Windows has it, Segoe MDL2 Assets otherwise (`Brand.Font.Icon`). Icons are used for three things only: the info glyph (U+E946), the disclosure chevron and the title bar's own buttons (Windows draws them). Every icon has an accessible name on its control; none stands alone. The four state shapes are drawn as vector shapes, not font glyphs, so they never depend on a font. The app's mark is the app's own picture and is drawn once, in the band.

## 9. Components

All in `src/Sgc.Shell/Design/`, shown in the `components-*.png` pictures.

| Component | Style or class | Notes |
|---|---|---|
| Window | `Brand.Style.Window` | page colour, text colour, font |
| Brand band | `BrandHeader`, `Brand.Style.Header` | mark, name, links; 3 px hairline |
| Banner | `Brand.Style.Banner` | the band, large, with stars (About) |
| Status hero | `StatusHero`, `Brand.Style.Hero` | emblem, headline, one line; polite live region; the name a screen reader hears is "headline. line", the item status is the level in words |
| Stat tile | `StatTile`, `Brand.Style.Stat` | label, number, one small detail; read as "5 connections today, 350 KB data used". A figure too wide for its tile is drawn smaller (`FigureFit`), down to half its size; beyond that it is cut short with an ellipsis on one line, never wrapped, and the whole figure stays in the name a screen reader says; while it is cut the tile also shows the whole figure in a tooltip, and the keyboard can reach the tile (a tab stop only then, or while a person who was on it when the figure stopped being cut has not left it, so their place is not taken) so the tooltip shows for it too; a tooltip or Focusable the app sets itself is the app's and is left alone |
| Card | `Brand.Style.Card` | elevation 1 |
| Primary button | `Brand.Style.Button.Primary` | one per window, the safe choice; accent fill |
| Secondary button | `Brand.Style.Button.Secondary` | an outline |
| Quiet button | `Brand.Style.Button.Quiet` | text only, accent text |
| Quiet danger button | `Brand.Style.Button.QuietDanger` | danger text and a 1 px outline in the same colour (Windows' text colour in high contrast), so it is told apart by a shape, not by colour alone; the removal buttons |
| Header button | `Brand.Style.Button.Header` | a link on the band |
| Switch | `Brand.Style.Switch` | a check box drawn as a switch; 36 px high |
| Number box | `Brand.Style.TextBox` | right aligned numbers, 8 px radius, visible edge |
| Progress bar | `Brand.Style.ProgressBar` | filled with the hairline, on a `Card`-coloured track with a `BorderControl` edge (both 3 to 1, section 4) |
| Disclosure | `Brand.Style.Disclosure`, on a `Disclosure` (an expander) | an expander with a quiet "Learn more" header, closed by default; to a screen reader and to Tab it is the header alone, one button with one name |
| Info glyph | `Brand.Style.InfoGlyph` | a toggle with a 44 px touch target (it and the circle grow with the text size) around a 32 px circle; its keyboard ring is round and close around the circle (`Brand.Style.FocusVisual.Round`); it opens a note beside its control |
| Footer bar | `Brand.Style.FooterBar`, `Brand.Style.Divider` | where the buttons live, always in view |
| Menu | `Brand.Style.ContextMenu`, `.MenuItem`, `.MenuSeparator` | the tray menu |

Every control keeps the repository's accessibility rules. Each has an accessible name and help text. The focus ring is visible (`Brand.Focus`, 2 px, 3 to 1 on every surface). Content scrolls and the buttons stay in view. Button rows sit in a wrapping panel. Errors go in a read-only text box with a live setting.

## 10. Word budget

A hard limit on the words a person can read in a window as it opens: text that is on screen, not collapsed, counting words and not symbols. Everything that explains is behind a closed "Learn more" or an info glyph, and is counted separately. `WordBudgetTests` counts the mock-ups and the real windows, in each state that changes what is on show, and fails if one goes over.

The main window's rows are counted on the real window, with real readings and in a 12-hour clock. With real readings the period has a start date, so a tile says "Connections this month", three words. In a 12-hour clock the time says "AM" or "PM", a word that "Updated 10:42" has not; a 24-hour clock is one word fewer. The other rows are counted on their mock-ups. The real windows are held to the same budgets by their own tests.

| Window | Budget | Now | Behind a disclosure |
|---|---|---|---|
| Main, checking | 10 | 9 | none |
| Main, not answering yet | 21 | 21 | none |
| Main, not sharing yet | 18 | 16 | Learn more (25 words) |
| Main, not sharing yet, standard account | 18 | 14 | Learn more (28 words) |
| Main, ready | 35 | 35 | Learn more (104 words) |
| Main, ready, stricter network | 37 | 37 | Learn more (127 words) |
| Main, ready, with past months' totals (closed, as it opens) | 37 | 37 | Learn more (as Main, ready) |
| Main, helping | 33 | 33 | Learn more (104 words) |
| Main, helping, stricter network | 37 | 37 | Learn more (127 words) |
| Main, paused | 35 | 35 | Learn more (34 words) |
| Main, warning | 37 | 37 | Learn more (32 words) |
| Main, warning, with people | 36 | 36 | Learn more (14 words) |
| Main, warning, stricter network | 37 | 37 | Learn more (63 words) |
| Main, warning, retry time and stricter network | 37 | 37 | Learn more (71 words) |
| Main, warning, nobody can reach it | 38 | 38 | Learn more (55 words) |
| Main, problem | 39 | 39 | Learn more (19 words) |
| Main, Snowflake missing | 21 | 21 | Learn more (29 words) |
| Main, Snowflake missing and its copy too | 20 | 20 | Learn more (27 words) |
| Main, Snowflake blocked by an antivirus | 27 | 27 (25 until the line said whose file it is, #279) | Learn more (29 words) |
| Main, part of sharing left behind | 28 | 28 | Learn more (31 words) |
| Settings, usual | 64 | 64 (61 on a PC with no battery, which has no Pause on battery; 83 for the installed copy, which has a second removal button and Open Puddle Jumper when I sign in to Windows with its line) | an info glyph beside each of seven settings (about 220 words, the speed and logs notes being the longest) |
| Settings, standard account (sgc-labs/PuddleJumper#206) | 76 | 76 (92 for the installed copy): the usual words, the two lines under the title (the second says how to get an administrator, #212), and no Remove section | the same |
| Settings, speed could not be read | 74 | 74 | the same |
| Settings, spread switched on | 80 | 80 | the same |
| Settings, speed limit on | 70 | 70 | the same |
| Settings, list of countries missing (the button shows) | 71 | 71 | the same |
| Settings, countries could not be checked | 67 | 67 | the same |
| Settings, list of countries old | 73 | 73 | the same |
| Settings, all of it at once (installed copy, spread, speed limit, list old) | 114 | 114 | the same |
| Settings, all of it at once, speed could not be read | 112 | 112 | the same |
| Settings, part of sharing left behind | 27 | 27 (46 for the installed copy): the line under the title, Remove, and the person's own choices; no limits, logs or countries | the glyphs that are left (101 words) |
| Setup notice | 122 | 122 (107 on a PC with no battery, which has no travel line; 117 and 102 until the line about Google's and BlackBerry's servers said they help find this address, #279; 118 and 103 until the heading said Start sharing, #277; 113 and 98 until the line about Pause said a restart ends it, #252) | "Exactly what is shared" (the full account; at least 120 words, held by `WordBudgetTests`) |
| About | 57 | 57 (55 until #266 added What's new; 58 until the saved file was called a log file; 63 until #198 shortened the line under Save a log file) | "Is it safe for me?" (seven short answers, #89), "What's new" (what the running version added, and a link to all changes, #266) and "Legal, and what is shared" (about 170 words, including what Snowflake is and that sites see a Tor address, #171) |
| Remove sharing question | 34 | 34 | Learn more (23 words); the other questions have their own budgets, below |
| Progress: working | 8 | 4 | none |
| Progress: done | 7 | 4 to 7 | none |
| Progress: failed | 27 | 8 to 27 | a reason of more than 13 words is shown as a short line of at most 13 words that says whether anything was changed and what to do next, and the whole of it is behind Learn more (up to about 35 words); one reason is shown whole however long (below) |
| Tray menu and note | 48 | 48 | none (a menu) |
| Installer readme page | 90 | 78 | none (a plain text page) |

Settings is counted in the real window, by state. The usual state was held to the 60 the design asked for until #111 added "Check for new versions" (four words, in every state), which took it to 63 (64 now, in the table above); the switch is a choice a person must be able to see and turn off, so it is on show and not hidden to keep the number. A line that says something a person must know to agree to what the control does is on show only while it applies, and is short (about 16 words at most): that the speed could not be read, that a spread limit stops sharing for the rest of the day, that the speed limit is a guide, why Delete logs is greyed out, and why country counts are off or old. Each is then counted in the state it belongs to, with its own budget a little over what was measured, and the worst of them together is held to its true count (114 in the installed copy, whose sign-in switch has a line on show, #89). The budgets are a guide against wordiness, not a hard limit. The states cannot hide a fact: the longer sentence for each is still behind its glyph. The strip above the footer for an update while the window was open, and the card for sharing to update (first in the choices), are not counted: they appear only when there is something to fix, and each carries its one button.
The questions each have a budget of their own, counted in the real window (the question, its line, "Learn more" and the two buttons), because a question that must say what it does cannot all be as short as the removal question. The number is the true one, held by `WordBudgetTests` (`EachQuestionKeepsItsShownAndBehindWordBudgets`), and no question meets its budget by leaving a consequence out: who is moved to another volunteer's computer, what is deleted, what else is saved and a warning about Tor are on the line, not behind "Learn more".

| Question | On show | Behind Learn more |
|---|---|---|
| Remove sharing | 34 | 23 |
| Remove Puddle Jumper, the app's own package | 38 | 39 |
| Remove Puddle Jumper, Windows' list of installed apps | 48 | 44 |
| Delete the logs (the button) | 29 | 13 |
| Delete the logs (while turning logs off) | 38 | 13 |
| Delete the logs (the button, with other changes saved with it) | 39 | 13 |
| Update the list of countries, or add it | 39 | 23 |
| Update Snowflake | 35 | 23 |
| Replace Snowflake (puts back the version that comes with Puddle Jumper) | 35 | 38 |
| Put back Snowflake (its program is gone) | 32 | 23 |
| Remove what is left of sharing | 22 | 23 |
| Remove sharing started under another Windows account | 34 | 31 |
| Remove sharing, Remove Puddle Jumper (package, then installed apps) and another account's sharing, while sharing is paused, stopped or not started (nobody to move, so the line says only what is deleted) | 25, 31, 41 and 25 | as each one above |
| Finish updating Snowflake (an update was cut short) | 30 | 17 |
| Open the new version (Puddle Jumper was updated while Settings was open) | 26 | none |
| Close Settings without saving | 16 | none |
| Lowered number of people at once (a higher one asks nothing, #51) | 39 | none (the warning is shown whole) |
| Tor is set up here as a bridge (what a bridge is goes behind Learn more; 67 on show until #277) | 42 | 14 |
| Tor is set up here and its settings could not be read or fully checked (shown whole; 85 until #277) | 68 | none |
| This PC's services could not be looked at, so whether Tor is here is not known (shown whole; does not say Tor is here; 92 until #277) | 63 | none |
| Asked again after the helper, which can see more, found Tor whose settings could not be checked (shown whole; a bridge it finds is asked about with the bridge question above, sgc-labs/PuddleJumper#2; 88 until #277) | 73 | none |

Every main-window state that shows the two tiles was raised by two words. Each tile's label now names what it counts and the time ("Connections today"). Its line says what the data is ("350 KB data used"). So a number is never on show without its unit, and never reads as people connected now. The warning with people already had the room. They rose by up to two more words when each tile said "data used" in place of "shared". The problem state's budget was raised on purpose from 30 to 35, and has been 37 since the tile change. Its footer now has the button DESIGN_SYSTEM section 12 asks every problem for: Save a log file. These five words name the same button as About's. Learn more no longer has to send the person to About, so it went from 21 words to 19. Three of the main window's budgets were moved to fit, not met. Ready (30 to 31), ready with a stricter network (32 to 33) and problem (29 to 30) were each raised by one word to the number measured. "Updated 10:42 AM" is one word more than the time without "AM", which the budgets were first set with. Nothing was shortened to make them fit, and no consequence was taken off the screen. The budgets are still the true numbers, with no headroom in a 12-hour clock. A language that writes its AM and PM marker as two words would be one over. The four tested (en-US, en-AU, de-DE and ja-JP) do not. The two warning states with a stricter network have a "Learn more" of 63 and 70 words; the second includes the retry time. They are held to 65, and to 70 with the retry time, where the design first said about 25. It is closed, and it carries consequences: what the stricter router means, when it tries again and what to check. These are kept rather than cut.

The "Learn more" of the four main-window states where sharing works (ready and helping, on any network) was raised on purpose. It went from 45 to 104 words, or 66 to 127 with a stricter network, to the numbers measured. The added sentence says what a person sees in Resource Monitor or their firewall's log. The program's own page cannot say this for them. It is hedged with "many" because the library also checks addresses a person offers, which can be private. The text says the sharing program does not save a list, and a crash record can hold an address until sharing next starts. A beginner who finds an unfamiliar list of addresses needs this more than the window needs to be short. It is closed, and nothing on show changed (31, 33, 26 and 33 words). The sentence is the one string `SnowflakeSummary.AddressesMore`, used by the window, the mock-up and the tests. It was kept out of About's "Legal, and what is shared" and out of the setup notice. A person looks for it in the window while sharing runs. The setup notice is the consent screen, which keeps what a person might refuse over.

The failed progress window's budget was raised on purpose from 20 to 24. Its line on show used to be "Nothing was changed." or "It may be only part done." alone. What to do next was only behind Learn more: press the same button again, try again, or install Puddle Jumper again from the download page. The line now carries the next step, which the 13 words allow; a line that asks for the SGC Labs folder to be checked may use 15. The window offers only Close, so the next step names the button that started the run: "Press the same button to try again." It was raised again, to 27, when the headline was made to name the job: a headline of up to seven words, the line, Learn more, Close and a four-word fix button. `RealAboutProgressTests` crosses every reason with every fix button. When another program answered Windows' permission step, the line keeps that cause on show ("Windows' permission step went wrong. Press the same button to try again."), so an unusual security event never looks like an ordinary refusal. `RealAboutProgressTests` and `ElevatedProgressModelTests` hold every real reason to this budget.

Both end budgets were raised again on purpose (#253), done from 4 to 7 and failed from 24 to 27, when the statement was made to name the job in place of "Done" and "It did not finish" (11.4). The longest statements are "The list of countries is updated" (6 words) and "The list of countries was not updated" (7), three more than "It did not finish". `RealAboutProgressTests` holds every job's statements to both budgets.

For comparison, the windows today carry a sentence under almost every control and a paragraph or two of explanation on the setup notice, the main window and Settings.

Rules that make the budget hold:

1. One statement per window (the hero or the question), then at most one short line. A line aims for eight words, as a guide and not a limit, and says what to do or what happens next, never why. Four kinds of line go well past it. Each is a line that tells a person what they must know and cannot be told in about eight words. The first is the setup notice and the questions. What a person must know before agreeing is never shortened away. So their lines are as long as the facts need, and their budgets above are the true numbers. The second is the one line on About that says what the file Save a log file makes, what it holds and that nothing is sent. It is 23 words. The About budget is 63. That includes the five words of "Check for a newer version" and the five of the closed "Is it safe for me?". That disclosure is on show because a beginner must be able to find the answers before they share. The line is not shortened because a person deciding whether to press the button must know that it sends nothing. The third is the fact lines in Settings. They are on show only while they apply and are about 16 words at most (rule 8). The fourth is the line of a progress window whose run did not finish. It says whether anything was changed and what to do next in at most 13 words. Or it shows whole the one reason that is never shortened (19 words). Section 10's table and the paragraph after it say this. Every one of them is still counted in the real window by `WordBudgetTests`, and the budgets are the true numbers.
2. No sentence under a control, with one exception (rule 8). A control's meaning is its label. What it does in detail is its help text for a screen reader. If a person might wonder, it is also the note behind its info glyph.
3. Never explain a button that is named after what it does.
4. The reason, the history and the detail go behind "Learn more". It is closed and is a real disclosure: keyboard, screen reader and high contrast all work.
5. What a button press comes to ("Nothing was changed.", "Sharing is not running right now.") takes the place of the state's line for ten seconds. So it is a line too, and each note is held to eight words. The window then holds the state's budget with the note's words in place of the line's. `WordBudgetTests` counts every note in every state.
6. The setup notice is the one place that may not hide its substance. It keeps everything a person might refuse over in short lines that are always on show. They say who connects and what they can see. They say that the Tor Project's servers and servers run by Google and BlackBerry that help find this address learn it too, and that you do not see what they send. They say there is no data or speed limit unless one is set in Settings, that it starts with Windows, and that it can be paused or removed. A PC with a battery gets one more line: remove sharing before going to work, school or abroad. The exact wording, with how many people at once, is one click away, and under it the last line says that Windows asks for permission next. Its budget is not met by leaving a consequence out.
7. A person who uses a screen reader hears the consent before a button can be pressed. A question carries its question and line as the window's description (`ConfirmCopy.Spoken`). The setup notice carries its question and every line on show as the name of the heading the keyboard starts on (`SetupNotice.Spoken`). The consent is meant to be one announcement, not several at once. Several cut each other short, and the keyboard's own announcement with them. This is arranged fully only for the setup notice. There the keyboard starts on the heading, and the heading's name is the heading and the lines on show. Nothing else is announced as the window opens. So the keyboard's own announcement of where it landed is the whole consent. The consent is in the notice's automation tree once. The window has no description repeating it. The lines on show are left out of the tree (their panel gives a reader no children). So a reader that walks the window does not read them again. Pointing at them (a reader's mouse or touch reading) finds the heading, whose name holds them. In a question the keyboard starts on a button, the safe one. So the keyboard's own announcement of that button ("Keep it, button, Changes nothing") still comes with the one live announcement of the question. The question's name is the question and its line. A live region is read by its name, so the line has to be in it. A reader that then walks the window reads the line once more. The Tor warnings of 60 to 80 words can still be cut short, and that is not claimed otherwise. `PjSetupNoticeTests` and `ConfirmWindowTests` read the names, descriptions and heading from the automation tree. They count the live announcements raised (one each). What a screen reader then says, and in what order, has not been run in a reader.
8. A fact that a person needs to use a control well is never only behind a glyph. It is on show in a short line for as long as it applies (the exception to rule 2). It is also in the help text. A glyph is for the reason, not for the consequence.

## 11. The windows

Sketches are 56 columns wide and not to scale. `[ x ]` is a button, `( o )` the emblem, `v` a disclosure chevron, `(i)` an info glyph. Every visible string is quoted. Strings not quoted are in the pictures only as symbols.

Vocabulary, for every string: Puddle Jumper is the thing that shares, and nothing says "the proxy" to a person. The buttons are Start sharing, Pause sharing, Settings, "Remove Puddle Jumper…" and "Remove sharing…".

### 11.1 Main window

```
+----------------------------------------------------+
| [mark] Puddle Jumper                Settings  About | <- band (dark), links at the end
+====================================================+ <- 3 px blue-to-orange line
|                      ( o )                          | <- emblem: shape and colour = state
|                 Helping 3 people                    | <- hero headline, 28/34, one line
|            Waiting for someone to connect.          | <- one line, 15/22, only when it helps
|  +-------------------+  +-------------------------+ |
|  | Connections today |  | Connections this month | | <- two tiles: what is counted, then the number
|  | 5                 |  | 41                      | |
|  | 350 KB data used  |  | 4.6 MB data used        | |
|  +-------------------+  +-------------------------+ |
|   Learn more v                                      | <- closed
+----------------------------------------------------+
| Updated 10:42 AM                  [ Pause sharing ] | <- footer bar: time, and the one action
+----------------------------------------------------+
```

Always on screen: the band (name, Settings, About; before sharing first starts only About), the hero, and the footer with the one button the state offers. A state with no button and no time to show (not sharing yet in a standard account, and sharing that belongs to another account in one) has no footer at all, rather than an empty bar. While an antivirus has blocked the sharing program, a second button, Check again, sits beside Open Windows Security: it forgets the block, looks at sharing again (a program the antivirus took away is then said to be missing) and leaves Start sharing to try once more. The hero's line names the file to allow, `sgc-snowflake.exe`, and says it is Puddle Jumper's sharing program, so it is not taken for something else on the PC. The two figures show once sharing has first started. The window has no other buttons, no paragraph, no table, with one exception: while a newer sharing program waits (an update is ready, or one was cut short), a card in the scrolling part, under the headline and above the two figures (`AUpdate` in `MainWindow.xaml`), says "A newer Snowflake, the sharing program, is ready." (or, for an update that was cut short, "Sharing cannot start.", short enough for the card to fit whole at the window's smallest with the biggest text; Settings says the whole sentence, #97) with the one button "Update Snowflake…"; the button's help text says what it does in each case. "Newer" is said only for a program an earlier version of the app came with (`SnowflakeOperations.EarlierExeSha256`); any other program that is not the one this version comes with (a newer version's, after an older Puddle Jumper was put over a newer one, or a changed file) gets "Snowflake is a different version." and the button "Replace Snowflake…", whose question ("Replace Snowflake?") says the version that comes back may be older, and afterwards the window says "Snowflake is the version Puddle Jumper came with." rather than "Sharing is up to date." (#97). It is inside the part that scrolls, not above the footer, because at the window's smallest size (400 by 400 at 100% text) a card above the footer left the part that scrolls about one line tall (PuddleJumper#21); inside it takes no room from the headline, and under the headline (not above it) the headline starts in view as the window opens (at the smallest size and 100% text only the top of it is, and the rest is scrolled to), so the card is reached by scrolling or Tab, and a screen reader is told when it appears. The button asks the question Settings asks, runs the same update, looks again afterwards and goes only once the program in use is the new one; the hero's line then says "Sharing is up to date." for ten seconds. The window looks each time it comes on screen and after Settings closes. The line is said to a screen reader as it appears and when its words change, not again at each look that finds the same; the keyboard is not taken from where it is. A look that was already under way when an update finished is waited for, and then the window looks again, so the answer is never one read before the update. `MainWindowSmallestSizeTests` holds the window at its smallest, with and without the card, at 100%, 150% and 225% text in light and dark.

A second card of the same kind sits under the first (`ARelease`). It says a newer Puddle Jumper is out: "Puddle Jumper 0.9.2 is out." Its button, "Open the download page", opens the fixed download page in the browser, and a quiet Later beside it puts the card away while the app runs. While the card is there, Open the download page is the window's one main button and the footer's action gives way to the secondary look, unless a Snowflake update's button is there too: that one leads, because it changes sharing on this PC and is done first. After Later the footer's action leads again. That is the same page and words as "Needs an update" and the refused-permission fix. The card appears only once the timed check or About's button has found a version newer than this one. It is said to a screen reader as it appears, without taking the keyboard, and stays while the app runs. The app downloads and installs nothing. Like the Snowflake card, it is not counted in the state budgets: it is there only when there is something to do, and carries its one button.

After an update to a version that added something, the footer says "Updated to 0.9.2." in the place of "Checked 10:42 AM" (`AChanged`), with two links. "What's new" (help text "Opens About, at what this version added.") opens About with What's new open and the keyboard on its header. "Hide" (named "Hide, for what's new" for a screen reader; help text "Puts this note away for good.") only puts the note away; both do so for good. At the size the window opens at nothing scrolls because of it, whatever the state (`MainWindowDesignedSizeTests`); in a much narrower window the button goes under it. A state with a problem keeps the whole footer, and the note waits, as it does while the window is still checking. It is said to a screen reader once, without taking the keyboard. The version is remembered once the note has been on screen (`VersionSeen`, decisions 22 Dec 2026).

The timed check (`ReleaseWatch`) runs first at a random time 5 minutes to 6 hours after each start of the app. Then it runs every 20 to 28 hours while the app runs, each time at a random moment. Nothing is kept between runs, so each start brings its own first check. It does not run if "Check for new versions" is off in Settings, which is read again before each check. It is one request, for the repository's releases feed (`ReleaseFeed.Address`, https://github.com/sgc-labs/PuddleJumper/releases.atom). It sends a plain User-Agent, no cookies and nothing that identifies the PC or the person. Redirects are followed only to github.com by https, at most 3. The request is limited to 1 MB and 20 seconds. Every version read from it must have a release's shape, and the page opened is never taken from it. Offline, an error or an odd answer shows nothing, and the next check is tried as usual. Why the feed and not GitHub's "latest release" is in `docs/decisions.md` (15 Dec 2026).

The hero's emblem: circle (Good), ring (Paused), triangle (Warning), diamond (Problem); the tint and halo follow the state; only Good breathes.

#### States and their exact copy

The headline is at most five words. The line is at most eight, except the metered pause's, which is longer on the maintainer's decision. The button is the one the status offers. "Learn more" is closed in every state.

| State | Shape | Headline | Line | Button | Behind Learn more |
|---|---|---|---|---|---|
| Not sharing yet | ring | Not sharing yet | Help people get past internet censorship. | Start sharing | Puddle Jumper lets people whose internet is censored connect through this PC. You are shown what it shares before anything starts. |
| Not sharing yet, in a standard account (sgc-labs/PuddleJumper#201) | ring | Not sharing yet | An administrator has to start sharing. | none | Puddle Jumper lets people whose internet is censored connect through this PC. Ask the person who looks after this PC, or sign in with an administrator account. (Only a standard account: one whose Windows token is not split and not elevated. An administrator, elevated or not, is offered Start sharing, and so is an account Windows would not read, and every account while Windows' Administrator protection is on, where Start sharing says itself why it cannot run. Start sharing there could only refuse, so there is no button, no Settings and no tray entry for it.) |
| Checking (no answer yet) | ring | Checking… | It will be a moment. | none | none (while there is no answer it lasts for the first three minutes after Puddle Jumper started, however many times it has asked: sharing is set to start a short while after Windows does, which is a minute or two, and Puddle Jumper can start at sign-in. It is counted from the clock, not from a number of misses, because the tray asks every 30 seconds and the window every 5. After three minutes with no answer it says "Not running", at once if Start was pressed, nothing is set up, or Windows says the service is there and stopped (the window asks Windows whenever nothing answers, so a person who opens it by hand with sharing stopped sees "Not running" and Start sharing at the first look). "Stopped" is what Windows reports now, not a promise that nothing is coming: a service set to start after Windows does reads as stopped until its delay is over, so in these first minutes that "Not running" has a Learn more that says sharing may start by itself in a minute or two and that Start sharing starts it now, and it is replaced by "Checking…" (or, for an open window after 15 seconds, "Sharing is not ready yet") at the next poll once Windows says the service is starting: the window asks Windows at every poll while it shows "Not running" for a stopped service in these first minutes, and every 30 seconds after them. A screen reader hears the status "Checking", not the words for a ring) |
| Not answering yet (an open window, 15 seconds on) | ring | Sharing is not ready yet | Wait a minute, or press Start sharing. | Start sharing | none (shown only by an open window, 15 seconds after Puddle Jumper started, when Windows has not said the service is stopped: it is true whether sharing is still starting or is stuck, and the person is not left with nothing to press. It is the window's alone: the tray keeps "Checking" and offers nothing until the three minutes are up. A screen reader hears the status "Not helping right now", which is true) |
| Starting | ring | Starting up | This can take a few minutes. | Pause sharing | It can take a few minutes to find out whether it can help anyone. (Start sharing shows "Starting up", with no button, from the press itself, in the window and the tray, not once Windows has answered the press: sc.exe and the wait after it take a few seconds, and Windows is starting the service all that time. If Windows does not take it, what was shown before comes back, with what Windows said on the line.) |
| Ready | circle | Ready to share | Waiting for someone to connect. | Pause sharing | Your network does not limit who can connect. (Before the network has been tested, or after a test that failed: "Puddle Jumper does not know yet what your network allows.") In all four rows that say a network sentence (Ready and Helping, on an open or a stricter network), a VPN sentence follows it, in a paragraph of its own as each subject here is (sgc-labs/PuddleJumper#213): "If this PC uses a VPN, pause sharing while the VPN is connected, as the Tor Project asks. A pause lasts until you press Start sharing or this PC restarts." It is the README's advice in short, and what the code backs: the app does not look for a VPN, so it says this to everyone, and says "our guess" for the reason, which is not the Tor Project's. It is not in the warning, paused or problem rows. After the VPN sentence, in the same four rows, comes what a person sees in Resource Monitor or their firewall's log (sgc-labs/PuddleJumper#8): "Resource Monitor or your firewall's log may show addresses you do not recognise. Many will be the people being helped and the servers that help people find you or pass their traffic on, which is normal for sharing like this. The sharing program does not browse or open your files. Puddle Jumper does not show who they are and does not save a list of them." It is `SnowflakeSummary.AddressesMore`, and the README and the release notes say it in their own words. |
| Helping | circle | Helping 3 people (1 person) | Sharing is working. | Pause sharing | Your network does not limit who can connect. The VPN sentence follows, then the Resource Monitor sentence. |
| Paused by you | ring | Paused | A restart of this PC ends the pause. | Start sharing | Anyone who was being helped was moved to another volunteer's computer. After you press Start sharing, it can take a few minutes to start again. If this PC restarts, sharing starts again by itself. |
| Paused on battery | ring | Paused on battery | It continues when this PC is plugged in. | none | none |
| Paused on a metered connection (#23) | ring | Paused | This is a limited-data connection. Sharing will continue when it is not. | none | Windows says the connection in use has limited data, such as a phone's hotspot. To share on it anyway, switch off Pause on a limited-data connection in Settings. |
| Paused on a metered connection, in a standard account | ring | Paused | This is a limited-data connection. Sharing will continue when it is not. | none | Windows says the connection in use has limited data, such as a phone's hotspot. To share on it anyway, an administrator has to switch off Pause on a limited-data connection. Ask the person who looks after this PC, or sign in with an administrator account. |
| Paused, data limit used | ring | Paused for now | The data limit is used up. | none | It continues at midnight, or when the next month starts. |
| Switched off | ring | Switched off | Start sharing to share again. | Start sharing | Windows asks for your permission first. |
| Snowflake is missing (#81) | diamond | Snowflake is missing | Put it back to share again. | Put back Snowflake… | An antivirus may have removed it. Put back Snowflake brings it back. If it is removed again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history). (Said when the program is not at its name and Puddle Jumper's own copy is the right one. The window and the tray look at the program file for this. The button looks again, then asks as Update Snowflake does. The program put back stays even if sharing does not answer.) |
| Snowflake is missing, and its copy too (#192) | diamond | Snowflake is missing | Its spare copy is gone too. Install again. | the install-again button | An antivirus may have removed Snowflake and Puddle Jumper's spare copy of it. Allow it in your antivirus first (Windows Security: Virus & threat protection, Protection history). Then install again and press Put back Snowflake. |
| Blocked by your antivirus (#82) | diamond | Blocked by your antivirus | Allow sgc-snowflake.exe, Puddle Jumper's sharing program, in your antivirus. | Open Windows Security, and beside it Check again | This is most likely a false alarm. Allow it in Windows Security: Virus & threat protection, Protection history. If you use another antivirus, allow it there. Then start sharing again. (Said when Windows answers a Start with "virus infected". A missing program comes first.) |
| Part of sharing left behind | diamond | Sharing is still in Windows | Its program is gone. Remove it, then start sharing again. | Remove what is left… | Windows still lists sharing, but its program, settings and totals are gone. Starting sharing for the first time, or removing it, may have stopped part way. Remove what is left, then press Start sharing. Nothing else is deleted. (Said when Windows has the service, stopped, and sharing's folder is not there. The button asks first, then removes the service through the helper, as Remove sharing in Settings does, and the window then says Not sharing yet. Settings opens in this state with only its Remove section and the person's own choices; the limits, logs and countries are not shown. In a standard account the line is "An administrator has to remove it." and there is no button.) |
| Did not stay on | diamond | Did not stay on | Start it again. | Start sharing | If this keeps happening, open About and press Save a log file. (After Start was accepted it says "Starting up" for 30 seconds, and for up to 3 minutes while Windows says, after the press, that the service is starting or running, because a service that was already starting can take longer to answer; Windows saying it is stopped, or three minutes with no answer, ends it, at the next time Windows is asked (the window asks every 30 seconds then). While it waits no button is offered. The tray asks Windows only whether sharing is there at all, not whether it is stopped or starting (it also looks whether the program is there, sgc-labs/PuddleJumper#81), but it shares what an open window learned, so with the window open it has the same patience; with no window open it is 30 seconds.) |
| Running, and not answering | triangle | Cannot check sharing | It may still be on. | Pause sharing | If this keeps happening, open About and press Save a log file. (Only while Windows says the service is running and its page does not answer. When Windows says it is paused instead, the window says "Paused", as it does when the page says so, with Start sharing. A service that Windows says is still starting or stopping is said to be neither: after Start, one still only starting at the three minutes is "Did not stay on".) |
| Starting soon (#159) | ring | Starting soon | Windows will start sharing soon. | Start sharing now | Windows starts sharing a minute or two after this PC starts. Start sharing now does not wait. (Shown instead of "Not running" when Windows says the service is stopped, the service is set to start a short while after Windows does, and Windows started less than 5 minutes ago: nothing is wrong. Read from Windows' own service settings and the time since this PC started, by the window, when it learns that the service is stopped; once those 5 minutes are over, a stopped service is "Not running".) |
| Not running | diamond | Not running | Start it to share again. | Start sharing | If this keeps happening, open About and press Save a log file. (In the first three minutes after Puddle Jumper started, when Windows says the service is stopped and nothing was pressed, and it is not "Starting soon": "If Windows has only just started, sharing may start by itself in a few minutes. Start sharing starts it now.") |
| Warning, with people | triangle | Helping 3 people | New people cannot connect just now. | Pause sharing | A Tor Project server did not answer as expected. This usually clears by itself. (No advice to check this PC's internet connection: people are connected, so it is online. On a stricter network the stricter network's note follows.) |
| Warning, none | triangle | Server not answering | New people cannot connect just now. | Pause sharing | A Tor Project server did not answer as expected. This usually clears by itself. If this lasts an hour, your network, your internet provider, a firewall or an antivirus may be blocking it. |
| Warning, nobody can reach it (#85) | triangle | Connections are failing | People cannot reach this PC just now. | Pause sharing | The last 6 people the Tor Project sent to this PC could not connect to it. A firewall, an antivirus or a VPN on this PC, or the network itself, may be blocking the connections sharing needs. Work, school and public networks often do. Puddle Jumper keeps trying, and the warning goes once someone connects. (No stricter-router sentence: it says nothing is wrong.) |
| Ready, stricter network | circle | Ready to share | Your network limits who you can help. | Pause sharing | Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing. The VPN sentence follows, then the Resource Monitor sentence. |
| Helping, stricter network | circle | Helping 3 people | Your network limits who you can help. | Pause sharing | The same note, then the VPN sentence, then the Resource Monitor sentence. |
| Error | diamond | Something went wrong | It tries again every 5 minutes. | Save a log file (opens About and saves the record there, #119) | If this keeps happening, press Save a log file, then give the file to whoever is helping you. |
| Unknown state | diamond | Needs an update | Update Puddle Jumper to check on sharing. | Open the download page (opens the page Puddle Jumper is downloaded from in the browser, the same page and words as the refused-permission fix) | This version does not know what Puddle Jumper reported. |

"People cannot reach this PC just now" is said when three things hold. The sharing program reports that the last 6 people the Tor Project matched with it, in a row, could not open their connection to it (`sgc_snowflake_unopened_in_a_row`). This is the library's "Timed out waiting for client to open data channel". The Tor Project's servers answer. And nobody is connected. In the test virtual machine with outbound UDP blocked, every match failed (4 of 4). The window said "Ready to share" for as long as it ran, which was not true. A stricter home router alone sees some fail too (2 of 6 on one evening with UDP open), so a short run is not enough. At the pace seen there, 6 in a row is about 9 minutes of matches on a blocked network, and rare on one that works. The count is per run of the sharing program and goes back to none when someone connects. So the warning goes at once then. A server that did not answer is said first, as it explains the failures too. A sharing program from before this does not report the count, and the window then never shows this warning. Its Learn more names what may be blocking it and does not say how to unblock it. The app cannot tell which it is, and on a work or school network it is not the person's to change.

The "Something went wrong" state has no button to try at once. That is a choice, not a limit. The host reports this state only when a run could not start and no run exists now (`snowflake/host/host.go`, `state()`: `h.cur == nil && h.lastErr != nil`). So nobody is connected in it, and a restart disconnects no one. The host waits five minutes after such a run (`errorRetry`, kept in `notBefore`). Only the process starting again clears that wait. Its Pause and Continue messages do not touch it. A new process starts with `notBefore` at zero, so it tries at once. The person's account already holds the rights to stop and start the service (`ServiceSddl.StartStopPauseRights`, granted in `SnowflakeSetup`). So a "Try now" would need no permission prompt and no change to the host. It is not built because the app has no stop yet. `SnowflakeServiceControl` offers Start, Pause and Continue only. A restart is a stop, then a wait until Windows says the service has stopped, then a start. The wait is needed because `sc stop` returns while the service is still stopping, and a service that is still stopping cannot be started. Each step has its own refusals and wording, in a part of the app that has taken many issues to get right. If it is built, it re-reads the state just before acting and acts only if it is still "Something went wrong". It offers the button only to the account that holds the rights. To any other it says "Use the Windows account that set up sharing." Until then the line says what is true: it tries again every 5 minutes. Save a log file is the one thing to press. It is the state's footer button, which opens About and saves the record there. This is because DESIGN_SYSTEM section 12 gives every problem a button that fixes it or says what to do.

Figures. The tile labels are "Connections today" and "Connections this month". Counting from the start of the period (the day of the month the data limit starts on) is "this month", with no date: "since 1 Dec" did not say it was the start of the month. A screen reader says the date too ("44 connections this month, from 1 Dec"). A PC set up on the 5th says "Connections since 5 Dec", the day the proxy's totals were first made. When the proxy does not say, as the 0.8.0 beta's does not, it is "this month". The label says what the number counts and the time it covers. So the number is never on show without its unit, since at a large text size the line under it can be scrolled out of view. It reads as a count over that time, never as people connected now. Above all, it must not read that way beside a headline that says nobody can connect just now. It says connections, not people: one person can make several, and the proxy counts connections. Each tile shows the number large and, under it, "350 KB data used". That is the data this PC sent and received, with the unit Windows people know. The number counts the connections open now as well as those that finished. So a tile never shows fewer than the headline's "Helping N people". The proxy counts a connection only when it ends, so a first person still connected used to read as "0 connections" beside "Helping 1 person". When a connection ends, the headline drops it at once. The proxy adds it to its totals at its next report, at most 10 seconds later, so for those seconds the tiles are one lower. The tile is read as "5 connections today, 350 KB data used". Its help text says "Connections open now and those that finished, and the data this PC sent and received." The footer's "Updated 10:42 AM" is the time of the reading, to the minute, in the clock Windows is set to. On a 24-hour clock it is "10:42". It never shows seconds.

A button press can end in a note, such as "Nothing was changed.", "Sharing is not running right now.", "Use the Windows account that first started sharing." or "Settings did not open. Try again." The note takes the place of the state's line for ten seconds, in the same place and size. It is announced like any change of the statement. Each is eight words or fewer, and `WordBudgetTests` counts them all in every state. The one longer note is a refused start, "Sharing is switched off in Windows. Remove sharing in Settings, then start sharing again.": it says in full what to do, as clear beats short there, and wraps to a second line. When a run of the helper (the first Start sharing, Start sharing after sharing was switched off, Update Snowflake) did not finish, the line is the progress window's short line for the run when it fits the line's eight words. Those that name the next step are longer, so then the line says only what is true of the PC: "Nothing was changed." or "It may be only part done." A reason that is itself a line is said as it is. The whole reason the run came back with, in its own plain words, is put first behind Learn more. So it is still in the main window once the progress window is closed. Both stay while the progress window is open and for a minute after it closes, so they can be read again. Every note goes at once when the state it was about changes (its level or its button). So the reason for a failed Start sharing is never left over "Helping 3 people" once the person has fixed it. A note announced twice in a row with the same words is announced both times, as when a second try fails for the same reason. When a note runs out, only the state's own line comes back, and a screen reader is not read the whole statement again. While nothing is known yet ("Checking…") a screen reader hears the status "Checking", not the words for a ring. When something unexpected stops a press, the line says "Nothing was changed." only if the helper was never asked to do anything. Otherwise it says "It may be only part done.", because what the helper did is then not known. The progress window says the same for a run that threw after the helper was asked, with "Press the same button to try again." after it. Settings also shows the progress window's short line, in the strip above its footer, when Save, Remove, Update Snowflake or the country list did not finish. A refusal of Windows' permission prompt is said in its own words.

At the biggest text size the emblem grows with the text, but never past one and a half times its size (156 px). So on a small screen the figures start in view, and the window scrolls only for what is below them.

Moved behind Learn more from the main window as it is today: the sentence under the headline that explains the state, the second paragraph of what to do, and the two-line totals text. Moved out of the window entirely: the sharing program's version. "Proxy version 1" meant nothing to a person and sat under the wrong name. About shows the app's own version.

**A standard account is offered nothing Windows would only refuse it**. It is the same account as in the row above. An administrator, elevated or not, sees everything as written. Where a button needs an administrator there is none, and the line says who can do it:

| State | Line | Under Learn more |
|---|---|---|
| Switched off | An administrator can start sharing. | Ask the person who looks after this PC, or sign in with an administrator account. |
| Snowflake is gone, a copy is here | An administrator has to put it back. | An antivirus may have removed it. If it is removed again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history). Then, on its own: "Ask the person who looks after this PC, or sign in with an administrator account." |
| Snowflake and its copy are gone | unchanged, with Get the update: installing needs no button of ours | it ends "After installing, an administrator has to put Snowflake back.", and then, on its own, the same "Ask the person ..." sentence |
| An update is ready, cut short, or Snowflake was changed | An administrator has to update (repair, replace) Snowflake (the program that does the sharing). | the card has no button |

Start, Pause and Continue are another matter. Setup gives Windows' right to them to the account that set sharing up. Windows is asked whether this account holds it (`SnowflakeServiceControl.MayControl`), but only when one of those buttons would be offered. If Windows cannot answer, the button stays. Without the right there is no button, and no line or Learn more asks for one. Where the line named the press, it says "Use the Windows account that first started sharing." While sharing is not ready yet it says "Wait a minute." The tray menu follows the window, so it offers none of these either.

### 11.2 Settings

```
+----------------------------------------------------+
| Puddle Jumper settings                      - [] x  |  <- title bar in the band colour
+----------------------------------------------------+
|  Settings                                           |  <- Title 20/26
|  Limits                                             |  <- Section
|  +------------------------------------------------+ |
|  | [on ] Limit people at once        [ 10 ] people (i)|
|  |------------------------------------------------| |
|  | [on ] Limit data each month       [ 50 ] GB     (i)|
|  |        Count months from day        [  1 ]           |
|  |        [off] Spread it across the month      (i)|
|  |------------------------------------------------| |
|  | [off] Limit speed                 [ 20 ] Mbps (i)|
|  |------------------------------------------------| |
|  | [on ] Pause on battery                           | |  <- only when Windows reports a battery
|  +------------------------------------------------+ |
|  Windows                                            |  <- only in the installed copy (#68)
|  | [on ] Open Puddle Jumper when I sign in to Windows          |  <- the first start turns it on unless turned off (#158)
|  | Sharing carries on as it is. |  <- on show either way (#89, #210)
|  Privacy                                            |
|  | [on ] Keep logs                               (i)|
|  |       Delete logs…                               |
|  |       Turn Keep logs off to delete them.         |  <- only while logs are kept
|  |------------------------------------------------| |
|  | [on ] Check for new versions                  (i)|  <- #111, on unless turned off
|  Countries                                          |
|  | Counting which countries people connect from. (i)|
|  Remove                                             |
|  Remove sharing…                   |  <- quiet danger buttons
|  Remove Puddle Jumper…                              |
+----------------------------------------------------+
|                               [ Close ]  [ Save ]   |  <- footer bar, always in view
+----------------------------------------------------+
```

The content scrolls; the footer does not. The number boxes line up in one column on the right of every row. Units are a fixed width, and the info glyphs are the last column. Every explanation is behind its glyph, which opens a note under its row. The note is a read-only line of text; pressing the glyph again closes it. The sub-rows are the month's start day, Spread it across the month, the notes and Delete logs. They are indented by a spacer made the way the switch is made: a 44-wide part that grows with the text, then a 12 gap that does not. So the words of a sub-row start where the words of the switch above start. `TextScaleLayoutTests` measures this at 100%, 125%, 150%, 200% and 225%. The two removal buttons sit one above the other at every width, each as wide as the wider. The month's start day box is on the number boxes' column. Each number box keeps a 12 px gap (`Brand.Space.3`) after the words of its label. The window opens 512 wide, so at 100% text every label beside a box is on one line. When the choices scroll, the scroll bar sits in their right margin (16 px left between the cards and the bar) rather than taking its width from them, so the choices are as wide whether or not they scroll. At bigger text a label may wrap. `TextScaleLayoutTests` measures the gap at 100% and 225%, and the one line at 100% at the height of a small screen, where the choices scroll, and of a tall one, where they do not.

The glyph is a toggle that a screen reader says is expanded or collapsed (it has the expand and collapse pattern, not the toggle one), and open is shown by a shape and not by colour alone: a closed glyph is an "i" in a ring, an open one the same "i" drawn solid (`&#xF167;`), and high contrast also draws a ring round the open one (and round the one under the pointer). The tests press it with the keyboard.

Every box is named by its visible label first, so a screen reader and a voice command say what is on screen: "Limit people at once, how many", "Limit data each month, in gigabytes, sent and received together", "Count months from day" (labelled by the text beside it) and "Limit speed, in megabits a second".

A name is a label, not a sentence. Nothing a person operates has an accessible name that ends in a full stop, a question mark, an exclamation mark or an ellipsis, so a name is the words alone. Three buttons show "…" to say a question follows: Delete logs, Remove sharing, and Remove Puddle Jumper. They keep it on the screen and are named without it. The 0.9.8 test in the virtual machine recorded a listing of the Settings window through UI Automation (a dump and a tab walk). It gave those names with a trailing ".", and nothing was heard with a screen reader. The character at the end of the button's label is "…". So the "." in the listing is probably that character as the tool showed it, but this was not checked by its character code. A pass with Narrator or NVDA is still to be made, to hear whether the old names sounded wrong and the new ones do not. The re-run of the listing should print the last character's code. A line of text, such as a status or a dialog's question and its line, is read as written and keeps its punctuation. A dialog's question is a heading, and it keeps its question mark. The line that says what went wrong or what was done, in Settings and About, is the read-only text box the rules ask for. So it can be selected and copied from. But it is a `StatusText`: it reports itself to a screen reader as text, with a live setting and its words as its name, not as a field to type in. Its class name is `StatusText`, not `TextBox`, which a script that finds the box by class has to know. A plain read-only text box is an Edit to a reader; tests read the control type through the automation peer. The trade-off: the peer has no Value or Text pattern. So a screen-reader user cannot review the line by character or hear what is selected in it. The box is still a tab stop and Ctrl+C copies the selection, but a reader announces no selection. About's line holds the address a person may want to copy. If the Narrator and NVDA pass shows that copying cannot be done by ear, the Text pattern can be given back. That makes it an Edit to a reader again. `AccessibleNamesTests` walks every window in every state it has, and every question, through the automation peers. It fails for any name that is not a line of text and ends like a sentence.

Exact copy on show: Settings (title); Limits; Limit people at once, people; Limit data each month, GB, Count months from day, Spread it across the month; Limit speed, Mbps; Pause on battery (only on a PC with a battery, see below); Windows; Open Puddle Jumper when I sign in to Windows (only in the installed copy; Save writes it without Windows' permission question, #95; a first start that worked turns it on for the person who pressed it, and Settings turns it off, #158), and under it Sharing carries on as it is. (on show either way, rule 8: the switch only opens the app in the tray and leaves sharing as it is, #89, #210); Privacy; Keep logs; Delete logs…, and under it Turn Keep logs off to delete them. (only while logs are kept); Check for new versions (#111: on unless the person turns it off; off is kept as the person's own registry value `CheckForNewVersions` = 0 under `HKEY_CURRENT_USER\Software\SGC Labs\Puddle Jumper`, written by Save with no permission question, and on takes the value away again); Countries; Counting which countries people connect from. (or Not counting which countries people connect from., Checking the list of countries…, or Could not check the list of countries.: a fact, not a setting, so no On or Off, #50); Remove; Remove sharing…; Remove Puddle Jumper…; Close; Save.

The footer says Close, not Cancel: a person who opened Settings to look, or to press a removal button, has nothing to cancel. Close leaves without saving, and its help says so. When Save would change something, closing with Close, Esc, the title bar's X or Alt+F4 first asks "Close without saving?". Under it, the question says that what was changed in Settings is not saved. It offers the buttons "Close without saving" and "Go back". Go back leaves the window as it was, changes and all. The question follows what Save would do, not what is typed. Some edits save nothing and ask nothing: a change typed back to what it was, a limit switched on, edited and off again, or the same number written another way (`010` for `10`). A number typed in wrong still asks, because Save would refuse it. The window closing itself, after a save or a removal or with the app, asks nothing. `SettingsCloseTests` holds each of these.

"Count months from day" is drawn in the disabled colour whenever its box cannot be used, for every account.

Lines on show only while they apply (rule 6 in section 10), each in the row it is about:

| Line | When |
|---|---|
| Could not read the speed limit. Close and reopen Settings. | the speed could not be read; the speed switch is greyed out beside it |
| Not available on Windows Home. | on Windows Home (#93): the speed switch is off and greyed out beside it, and Save never asks for a limit |
| Treat this limit as a guide. | the speed limit is on |
| That is {share}. When that much is used, it stops until midnight. (or, with no amount yet: After 1/30 of the monthly amount is used, it stops until midnight.) | Spread it across the month is on with a monthly amount; said again to a screen reader when it appears |
| There is no list of countries on this PC. | there is no list and no button to add one |
| The list of countries could not be read. | the list is damaged |
| The list of countries may be out of date. | the list is old |
| Add (or Update) the list of countries… | a button, when the list is missing or can be updated; its help text and the note behind the glyph say that sharing stops for a moment, and anyone being helped moves to another volunteer's computer, and that Windows asks first |
| Turn Keep logs off to delete them. | Keep logs is on: Delete logs, above it, is greyed out |

Behind the glyphs (all closed):

| Glyph | Note |
|---|---|
| Limit people at once | The most people who can use it at the same time. A change stops sharing for at least 3 minutes: a lower limit at once, moving anyone using it now to another volunteer's computer, and a higher one once nobody is connected. |
| Limit data each month | Counts data sent and received while sharing. |
| Spread it across the month | Each day gets 1/30 of the monthly amount. Unused data does not carry over. |
| Limit speed | Only Puddle Jumper is limited, not the rest of your internet. |
| Keep logs | What the logs are, what still works with them off and what is lost, and that Delete logs works once they are off (the whole `LogsNoteText`). |
| Check for new versions | A while after it starts, then about once a day while it runs, Puddle Jumper asks GitHub for its list of releases. GitHub sees your internet address, as any website does. Nothing is downloaded or installed. (`ReleasesNoteText`) |
| Country counts (hidden for now, #249: the card, its button and its confirm stay in the code and the tests, and Settings shows none of it) | Whether counts are on and why, the date of the list, that the main window shows the countries once there are some, and what the button does, including that sharing stops for a moment. |

The same sentences stay on the controls as help text, for a screen reader. The removal buttons' help text keeps "Asks you to confirm … Windows asks for your permission first". Problems such as a number out of range or a failed save appear in the existing read-only error box above the footer, with a live setting, not in a dialog. A permission that was not given says "Windows did not get your permission, so nothing was changed." It is said when the helper did not start, which is also what happens when Windows refused. It goes at the next press. It also goes at the first edit of any box or switch made at least three seconds after it was said (`SettingsWindow.PermissionSentenceHold`). The line is announced when it is said, and a line gone before a screen reader fetches it is heard as nothing. An edit inside those three seconds does not leave it up for good. It goes when the three seconds are over, if it is still what is shown. A one-shot timer does this, and it is stopped when anything else is said or the window closes. The line goes because it is about the form as it was when Windows was asked. An edit does not clear any other line.

Delete logs asks first and says what is deleted and that the totals are not. When other things in the window were changed, the question also says "Your other changes in this window are saved with it", because they are. Turning Keep logs off is not "another change": it is why the button is there, so a person who has only done that is not told so. A test presses the button after turning logs off in a window that started with them on.

**A standard account** has two lines under the title: "Only an administrator can change or remove sharing." and "Ask the person who looks after this PC, or sign in with an administrator account." The limits, Pause on battery and Keep logs show what is set and cannot be changed. The switches, the boxes and their names are drawn in the disabled colours; the units beside the boxes keep their grey. The note behind Keep logs ends before its sentence about Delete logs. Delete logs, the button for the list of countries and the whole Remove section are not there. The card for Snowflake to update says "An administrator has to update (repair, replace) Snowflake (the program that does the sharing)." with no button. Open Puddle Jumper when I sign in to Windows and Check for new versions are the person's own. So they are changed and saved as anyone's are, and Save never asks Windows for anything. The keyboard starts on the first of those two.

**Pause on battery is shown only when Windows reports a battery**. `GetSystemPowerStatus` says "no system battery" for a desktop PC. The choice is then hidden, with its divider, so a desktop is not asked about something that cannot happen. Any other answer shows it, and so does every failure or "unknown" answer; nothing is hidden on a guess. A UPS that Windows reports as a battery counts as one, and pausing on it is right. Hiding it never changes what is saved. The setting stays as it is: a drive moved to a laptop still pauses on battery, and saving from a desktop leaves it alone. It is read each time the window opens, so a PC that gains or loses a battery follows. On a PC with no battery, the setup notice's account of what it starts with leaves out "paused while this PC runs on battery" and says "change all three". Otherwise it reads as before (`Wording.DefaultsFor`). The release notes say the choice is shown only on a PC that has a battery. The tests run both with a battery and without one.

The facts a person needs to know about a setting are also in its control's help text, so the one control the keyboard lands on says them: the speed limit is a guide (on the switch and the box, and said when it is switched on), that the speed could not be read, or that the limit is not available on Windows Home (on the greyed switch, #93), and why country counts are off or old (on the "i" of that row, and said when it appears after a later look). The first look at the country lists, made as the window opens, is filled in silently: "Checking the list of countries…" and then the line that says whether it counts, or that it could not check, and the reason, are read with the window, not announced as if they had changed; a look made after the list is added or updated is announced, the state and any reason that appears with it. Each test says the sentence is in the help text.

The notice "Updated while it was open" is the first thing in the window, above the choices and in no scrolling part, so it is seen before anything is touched. One strip sits above the footer, outside the scrolling choices, for the sentence of a problem or a note. It takes at most two fifths of the window's tallest height (`StripsShare`) and scrolls inside it when taller. So at the biggest text on a small screen the choices keep at least 200 device-independent pixels. A test holds this on three screen sizes at 100% to 225%. Before this, three strips on show left the choices 17. A wrong number is said as it is typed, directly under its own box, after the problem mark, and the box gets the error edge (`InputError`, a 2 px line in the danger colour, in Windows' text colour in high contrast). The person is told what to type rather than blamed. Save is off until the number is mended; a press that gets through anyway is refused and the keyboard goes to the box to mend. All four read the same way: "Type a number from 1 to 200, or turn the limit off.", "Type an amount from 1 to 999999 GB, or turn the limit off.", "Type a day from 1 to 28 for the month to start on." and "Type a speed from 1 to 10000 megabits a second, or turn the limit off." A problem that no one box causes is said in the strip above the footer. Saying one scrolls the strip back to their top, so the newest message is never below the visible part. A test holds it inside the strips view at 150% and 225% on three screen sizes. Update Snowflake, which was the third strip, is now a card at the top of the choices (below):

- **Updated while it was open.** When an update replaces Puddle Jumper while Settings is open, the window says "Puddle Jumper was updated while it was open. Open the new version to make changes." It shows one button, "Open the new version". It is the first thing in the window, above the choices. The text is announced and the keyboard goes to the button. The exception is when the check finished by itself while the person was typing in a box. They are not pulled out of it: the notice is announced and Tab gets to the button. The check runs when the window opens and again before each change (Save, Remove, Remove Puddle Jumper, the list of countries, Update Snowflake). It runs off the window's thread, and "not sure" is never "replaced". The main window does the same before Set up and before Start sharing when sharing was switched off. Start sharing otherwise, and Pause, are not stopped: they do not use the helper of this copy, and pausing is a safety action.
- **Update Snowflake.** The sharing program in use may not be the one that comes with this version, because an update is ready or was cut short. The window then says so and shows one button, "Update Snowflake…". It sits in a card first in the choices, under the title, so it is in sight as the window opens and far from the Remove buttons at the end. It used to be in the strips above the footer, right under the Remove buttons. The main window says it too, in its scrolling part under the headline (11.1). There it has a quiet Later beside the button for an update that is ready, which puts the note away while Puddle Jumper runs; a repair or a replacement never has it, since sharing needs it. Nothing is shown when the program is up to date, not set up, or could not be told. The question first says that sharing stops while it updates. It says that anyone Puddle Jumper is helping moves to another volunteer's computer after a short pause. The handover test showed this. With the real Snowflake client and bridge code and this program, a person's session carried on with nothing lost and nothing out of order. The pause was about 9 to 13 seconds, whether this PC came back or another volunteer took over. `tests/snowflake-handover` runs it again. The question also says that if sharing is paused, it runs for up to 30 seconds before it is paused again. The service is stopped to replace the program and started again, and a pause is only kept in memory. So it runs until it has answered and is paused again, at most the 30 second start limit. Then the question says that settings and totals are kept and that Windows asks next. The button runs the helper's `snowflake-update` operation with the account (`userSid`) and nothing else, then looks again. The card goes only when the program in use is the new one. The window then says "Sharing is up to date." in the note line above the footer. A progress window says it too, but that is gone once closed. Nothing is said when the look finds it is still not the new one.

### 11.3 Setup notice

```
+----------------------------------------------------+
| [mark] Puddle Jumper                                |  <- band, no links
+====================================================+
|  Start sharing?                               |  <- Title
|  People whose internet is censored will connect      |
|  through this PC.                                   |
|  They can see this PC's internet address, and so can |
|  the Tor Project's servers and servers run by       |
|  Google and BlackBerry that help find this address. |
|  What they send passes through encrypted, and       |
|  Puddle Jumper cannot read it.                      |
|  There is no data or speed limit unless you set one |
|  in Settings. It starts with Windows. Pause it any  |
|  time; a restart ends the pause. Remove it in       |
|  Settings.                                          |
|  Exactly what is shared v                           |  <- closed
|                                                     |
|  Windows will ask for your permission next.         |  <- last, above the buttons
+----------------------------------------------------+
|                    [ Cancel ]  [ Start sharing ]    |
+----------------------------------------------------+
```

On show are four lines, 107 words with the band and the buttons. A PC with a battery gets five lines and 122 words. Lines 2 to 4 are `SetupNotice.Lines` in `Wording.cs`, and line 5 is `SetupNotice.Next`; the window and the mock-up both read them there. Line 5 stands on its own under "Exactly what is shared", 16 pixels below it and just above the buttons, so the last thing read before a button is what comes after **Start sharing**:

1. Start sharing?
2. People whose internet is censored will connect through this PC. Nobody who connects can reach your files through Puddle Jumper.
3. They can see this PC's internet address, and so can the Tor Project's servers and servers run by Google and BlackBerry that help find this address. What they send passes through encrypted, and Puddle Jumper cannot read it.
4. There is no data or speed limit unless you set one in Settings. It starts with Windows. Pause it any time; a restart ends the pause. Remove it in Settings.
5. Windows will ask for your permission next.

Windows Home cannot apply a speed limit. So on Windows Home, line 4 says "no data limit" (`SetupNotice.LineLimitsHome`), and the choices it starts with leave the speed limit out.

On a PC with a battery, one more line stands after line 4 (`SetupNotice.LineTravels`): "Going to work, school or a country that blocks Tor? Remove sharing in Settings first." It says remove, not pause, because a pause ends when Windows restarts. About's "Is it safe for me?" and the README keep the fuller advice.

Behind "Exactly what is shared" is every fact of the earlier notice, so nothing is lost. It is closed. It starts by answering its own heading with three short lines. Each is led in bold by what is shared: "Some of your internet connection.", "This PC's internet address." and "Nothing else." Then it says who gets it (`SetupNotice.Shared`). The last line, "None of your files, and nothing about you or what you do on this PC.", is only as strong as the code. So is "Nobody who connects can reach your files through Puddle Jumper." on line 2. The evidence is in `docs\proxy-host-facts.md`, under "What the people who connect can reach". The proxy passes the people's data to the Tor Project's Snowflake server alone. It reads none of the person's files. It tells the Tor Project's server that gives out work only about itself. A screen reader gets each of the three lines whole, as its name. Next come what Puddle Jumper is, the choices it starts with, and that it starts with Windows. What comes next is line 5 above, on show under it, so it is not said again here. The six are the strings of `SetupNotice.Paragraphs` in `Wording.cs`. The window and the mock-up read them from there, and a test holds every fact in them. The words in `Wording.cs` are the verified ones, for example that Puddle Jumper is not made by the Tor Project, and that removing it is "Remove Puddle Jumper…". This document does not repeat them.

Buttons: Cancel (help text "Does not start sharing. Nothing is changed.") and Start sharing (help text "Starts sharing. Windows asks for your permission next."). The window's title is "Before you start sharing in Puddle Jumper" (`SetupNotice.WindowTitle`, #15), so a screen reader saying the window's name as it opens says what it is, not only whose (the window is not in the taskbar); the band shows "Puddle Jumper" on Windows 11 and leaves its own name out before it (and keeps the mark and links), because there Windows' title bar shows the title and the name would be said twice, and the title bar's text is drawn in the bar's own colour, except in high contrast and before Windows 11, where Windows draws the title bar and shows the title. The heading that has the keyboard is named with the question and all the lines on show, line 5 last, and that is the one place a screen reader is given them (the window has no description repeating them, and the lines on show are left out of the automation tree; pointing at them, as a reader's mouse or touch reading does, finds the heading, so they are read there too), so a screen reader that speaks a focused heading's name should say them as the keyboard lands, before any button, rather than at every button, and a reader that walks the window meets them once; nothing else is announced as the window opens, so nothing should compete with it. That the name is set, that nothing else is announced, and that each line is in the tree once (at 100%, 150% and 225% text and in high contrast) is tested; that it is spoken has not been run in a screen reader. **Neither button is the window's default, and the keyboard starts on the question, not on Start sharing**: an Enter pressed (or held) before anything is read agrees to nothing, which a consent must not allow. Tab goes on through "Exactly what is shared" to Cancel and then Start sharing, and Enter on a button does what its label says (both accept Enter), as Space and a click do; Esc cancels. A person who sees nothing happen when they press Enter on the question is told why: after the first Enter pressed there, on the question or on the scrolling text when the keyboard has been put there (not one that repeats, since the Enter that opened the window may still be held down, and not one on a button), a line straight under the heading says "Nothing was started. Press Tab to reach Start sharing." (`SetupNotice.EnterHint`, shown once, and taken away when the keyboard moves on to the disclosure or a button, since "Press Tab" is then out of date; an Enter back on the question says it again). It is its own element with a polite live setting, announced once when it appears, and it is not part of the heading's name, so the consent is still said once and never again; the key is not handled, so Enter still agrees to nothing. The line is not on show when the window opens, so the words of the notice are as counted; what a screen reader says for it has not been run. The tests press Enter on opening and check nothing is agreed, then Tab to Start sharing, press Enter and check it is. The consent is not reduced: line 3 says the address is visible, to whom, and that the data is not seen; line 4 says that nothing caps data or speed unless the person sets a limit in Settings, the start with Windows and that it can be paused or removed; line 5 says Windows asks next; and the disclosure carries the whole account, including how many people at once (#157: a number on show read as a maximum the app imposes; the "10" there is the default people limit and is read from it, not typed). A test holds "no data or speed limit" against what the setup really sends (no monthly cap, no speed value). The band's mark is for the eye only (it has no automation peer), so a screen reader does not read its long description at the top of a question about consent.

### 11.4 Setup progress

```
+----------------------------------------------------+
| Puddle Jumper                              - [] x   |
+----------------------------------------------------+
|  Setting the speed limit                            |  <- the step, 16/22, a live region
|  [=========-------------------------------------]   |  <- hairline progress
+----------------------------------------------------+
```

Working: the step as the helper reports it, in one sentence, and the bar. There are no buttons, since there is nothing the keyboard could do. Done: the Good emblem, a statement that names what is done, and Close. Failed: the Problem emblem, a statement that names what was not done, the reason, and Close. Each job has its own pair (`RefusalFixes`): "Sharing has started" or "Sharing did not start" (the first start and every later one), "Settings are saved" or "Settings were not saved", "The logs are deleted" or "The logs were not deleted" (when deleting them is all a save does), "Sharing is removed" or "Sharing was not removed", "Snowflake is updated" or "Snowflake was not updated", and "The list of countries is updated" or "The list of countries was not updated". When the helper offers a fix, a button for it, such as Open the download page, is the main button. A reason of 13 words or fewer is shown whole, such as "The changes were undone. Press the same button to try again." or "It could not be finished. Press the same button again to finish it." The helper's refusals run up to about 35 words. A longer reason is shown as one short true line of at most 13 words, with the whole reason behind a closed Learn more. The line starts with "Nothing was changed." or "It may be only part done." Which of the two is read from the run: whether it undid what it had done. The line goes on with what to do next. Examples are "Nothing was changed. Its spare copy is gone too. Install again." beside Open the download page, or "It may be only part done. Press the same button to try again." The window offers only Close, so the line names the button that started the run. A line that asks someone to check the SGC Labs folder may run to 15 words. The advice to save a log file if it happens again stays behind Learn more. A reason the app does not know gets the first sentence alone. When another program answered Windows' permission step, the line keeps the cause on show: "Windows' permission step went wrong. Press the same button to try again." A screen reader is told the whole reason either way. The loop in `RealAboutProgressTests` holds every real reason and every real step sentence to the window's word budget. The end of a run is always announced. Once the statement is on screen, it is read with its status, "Finished" or "Not finished", then the line under it. The status says what ended, not whether something is working. The halo then stands still, since nothing goes on any more. The title bar text is "Puddle Jumper" while it works. Then it is the app's name and the statement, such as "Puddle Jumper: Sharing has started" or "Puddle Jumper: Settings were not saved". Where the app holds the family's look, the window uses it. Where it does not (Chappa'ai and MALP until they take it), the window dresses itself in the same look in the colours Windows asks for.

The whole reason after the progress window is closed. There is no Details button. After a run that did not finish, a person presses the same button again or gives someone the log file. Pressing again gives the reason again if it still fails. The reasons that call for the record say so and name the button (`ElevatedRunner.TroubleshootingAdvice`, held by `PjAboutSupportReportTests`). So the whole reason stays behind Learn more for a minute after the progress window is closed (`MainWindow.KeepFailureFor`). After that, the way back to what happened is About, Save a log file. The record holds what the helper did, which step failed and why a check refused, in the closed list's words. The reason's own sentence is not copied into the record. The record is made only from that list, so it can never hold a folder, an account or a computer's name. A sentence from the helper's pipe is checked only to be plain text. `MainWindowStatusTests` holds the pieces together on the real window.

### 11.5 About

```
+----------------------------------------------------+
|   .       *          [mark]        .      *         |  <- banner: stars, mark, name, version
|                   Puddle Jumper                     |
|                    Version 0.9.0                    |
|           [ Check for a newer version ]             |  <- on the band, under the version (#111)
+====================================================+
|   Lets people whose internet is censored            |
|   connect through this PC.                          |
|        Is it safe for me? v                         |  <- closed (#89), above the links to the developers
|        What's new v                                 |  <- closed (#266); not there when nothing was added
|        Licence   Source code   Other software       |  <- quiet buttons
|        [ Save a log file ]        |
|   Saves a text file about sharing on this PC, for   |
|   someone helping you. Nothing is sent.             |
|                                                     |
|        Legal, and what is shared v                  |  <- closed
+----------------------------------------------------+
|                                        [ Close ]    |
+----------------------------------------------------+
```

Exact copy on show: Puddle Jumper; Version 0.9.0; "Lets people whose internet is censored connect through this PC."; Licence; Source code; Other software; Check for a newer version; Save a log file; "Saves a text file about sharing on this PC, for someone helping you. Nothing is sent."; Is it safe for me?; What's new; Legal, and what is shared; Close. The save line is 16 words, as rule 1 in section 10 counts it. The button has a short name and the detail in its help text, so a screen reader and a voice command have the label that is on the button.

"Check for a newer version" (help text "Asks GitHub if a newer version is out. Nothing is downloaded.") makes the same one request as the timed check. It does so even when the timed check is off in Settings, since the person asked. It stands right under the version, on the band, as the edged header button. While it asks, a line under it reads Checking…, with a ring beside it; a disc goes with the line that says this is the newest version and a triangle with "Could not check. Try again later." A screen reader is told the line (not the shape), and the keyboard stays where it was. When this is the newest version, the line says so. Offline, after an error or after an odd answer, it says "Could not check. Try again later." Once a newer version is known, from this check or the timed one, a button that names it takes its place, as in "Get newer version 0.9.2". Its help text is "Opens the page Puddle Jumper is downloaded from, in your browser." It opens the fixed page, as the main window's card does, and has no line under it. If the keyboard was on the check, it moves to this button. A newer version the check finds also shows the main window's card, and the tray's notification when the window is closed.

Behind "Is it safe for me?" (closed) are a beginner's seven questions before they share. Each is a line led in bold by its question and answered in a sentence or three. They cover whether they use Tor themselves and whether they can see what passes through. They cover how much data it uses and the limits Settings has. They cover who can see their internet address, and what their internet provider sees. They cover which networks to share on: their own, never work, school or public, and not while a VPN is connected. They cover whether it is legal where they live, and what to do before taking the PC to work, school or abroad. The words are `SafetyAnswers.All` in `Wording.cs`, with the source of each fact beside them. The README's "Questions before you share" has them word for word, and `PjSafetyAnswersTests` holds the two together. Puddle Jumper gives no legal advice. Under the question about the law, the quiet button "Open the legal FAQ" opens the Tor Project's copy of the EFF's Legal FAQ for Tor Relay Operators. Its help text is "Opens the Tor Project's legal FAQ for Tor relay operators in your browser." The answer says that page is about the law in the United States and is not legal advice. A screen reader gets each line whole, question and answer, as its name. About is the place for them because it is the one window a person can open both before Set up, from the main window's band, and any time after.

Behind "Legal, and what is shared" is first the copyright and no-warranty line. Then comes the "People you help can see this PC's internet address…" account, the same two sentences as the setup notice's disclosure. Then what Snowflake is: "Snowflake is technology from the Tor Project that lets people reach the internet through volunteers' computers. Puddle Jumper uses it, but is not made by or endorsed by the Tor Project." About and the setup notice are the only windows that name Snowflake, and `PjVocabularyTests` holds that. Last comes "Puddle Jumper is not affiliated with the Tor Project. Tor is a trademark of The Tor Project, Inc." Opening it never pushes Close off the screen. The window scrolls. A window that grows after it opens is moved up so its footer stays within the work area (the Place of `ScreenFollower`, section 11.9). Each button is named by its label: "Licence", "Source code", "Other software", "Save a log file". So a screen reader and a voice command have the words that are on the button. What a button does is its help text. For the first three, that is what each opens, such as "Opens the licence, GNU GPL version 3 or later." for Licence. For the save button, it is that nothing is sent. What the file holds is said once it is saved, because help texts say what, not why. The save box opens in Documents.

### 11.6 Confirm dialogs

```
+----------------------------------------------------+
| Puddle Jumper                              - [] x   |
+----------------------------------------------------+
|  Remove sharing from this PC?                       |  <- Title
|  Anyone using it is moved to another volunteer's    |
|  computer, and the sharing program and its          |
|  settings, logs and totals are deleted.             |
|  Learn more v                                       |  <- closed
+----------------------------------------------------+
|                    [ Remove sharing ] [ Keep it ]   |  <- the safe one is the main button
+----------------------------------------------------+
```

The safe choice is the primary button and holds the keyboard. Enter and Escape both press it. The two buttons say what they do, never Yes and No. The question and its line are the window's description. One polite live announcement is raised as it opens, and the question's name holds its line. The keyboard's own announcement of the button it starts on comes with it (see rule 7). The buttons carry only a short help text of their own: "Goes ahead." on the one that does it, "Changes nothing." on the other, unless the copy says something else. So the question is not read again at each button. Every confirmation in `ConfirmCopies.All` goes through the size, fit and look checks. That includes the new ones: Update Snowflake, Open the new version, and Delete logs with other changes saved with it. Each keeps its own word budget in section 10, has nothing clipped at 225% on three screens, and is drawn in light and dark.

| Dialog | Question | Line | Learn more | Buttons |
|---|---|---|---|---|
| Remove sharing | Remove sharing from this PC? | Puddle Jumper stays. Anyone using sharing moves to another volunteer's computer, and the sharing program and its settings, logs and totals are deleted. (When sharing is paused, stopped or not started: Puddle Jumper stays. The sharing program and its settings, logs and totals are deleted.) | You can start sharing again later. Sharing that another app started is left as it is. Windows asks for your permission next. | Remove sharing, Keep it |
| Remove Puddle Jumper | Remove Puddle Jumper from this PC? | Sharing is removed first, then Puddle Jumper. Anyone using it is moved to another volunteer's computer, and its program, settings, logs and totals are deleted. (When sharing is paused, stopped or not started: Sharing is removed first, then Puddle Jumper. The sharing program and its settings, logs and totals are deleted.) | Windows asks for your permission for each step. Sharing that another app started is left as it is. | Remove Puddle Jumper, Keep it |
| Delete logs | Delete the logs? | The sharing log, its crash log and the log of changes are deleted for good. The totals are not. (When other changes are waiting: Your other changes in this window are saved with it. When Save was pressed with logs turned off: Turning logs off is saved either way.) | Logs help work out what went wrong. Windows asks for your permission first. | Delete logs, Keep the logs (or Keep what is there) |
| Update the country lists | Update the list of countries? | Sharing stops for a moment, and anyone being helped moves to another volunteer's computer. If sharing was paused, it runs for up to 30 seconds first, then pauses again. | It adds or updates the list Puddle Jumper uses to count the people it helps by country. Windows asks for your permission next. | Update, Not now |

The first row is in the mock-up and is word-for-word from the existing strings. The others keep the facts of the existing confirmations: what happens, and that Windows asks. They say more than before where a person needs it. Delete logs went from about 10 words on show to about 30. So each has a word budget of its own in section 10. The application phase checked each against the existing wording.

As applied (#24), in `ConfirmCopy` (the real window and the mock-up read the same words, and tests hold every consequence): Settings and the main window hand the dialog a `ConfirmCopy`, so the words a test holds are the words on screen, button labels included, and nothing is recognised from a long sentence (#20); each question is shown as question, line, Learn more and two buttons. Where checking against the code changed a row: Remove sharing's Learn more also says that Puddle Jumper stays on this PC, and its line says "the sharing program" so that it is not read as Puddle Jumper itself being deleted (#12; the helper's note of what it did is in `support\support.log` in the helper's own folder, and the removal does not take it away: it removes the service, its record, its speed limit and its folder under ProgramData); Remove Puddle Jumper has two forms, because what happens second differs (the app's own package: "Then Puddle Jumper closes and Windows removes it"; otherwise Windows' list of installed apps opens and the person presses Uninstall, which the line says), and both say on the line that anyone using it is moved to another volunteer's computer and name what is deleted: its program, settings, logs and totals (what the removal takes away, `SnowflakeRemove`), with no "not yours", which made people ask why their files were in question (#12); Delete logs says on its line that the logs are deleted for good, that the totals are not and that the other settings being changed are saved too (Delete logs saves everything that was edited; Windows asks with the save, which is behind Learn more), and its "keep" button is the caller's ("Keep what is there" when turning logs off, because the save still goes ahead, and its help text says so; the other "keep" saves nothing). Asked from Save with logs turned off (`ConfirmCopy.DeleteLogs(..., turnsOff: true)`), both answers go on to save, so its line also says "Turning logs off is saved either way."; the button's question does not say it, since answering "Keep the logs" there saves nothing; the country lists question is "Update the list of countries?" or "Add the list of countries?" as the Settings button says, and its line keeps the consequence the old sentence had (sharing stops for a moment, and anyone it is helping moves to another volunteer's computer after a short pause, as for Update Snowflake: #125), since that must not sit behind Learn more; the warning shown before saving a lower number of people at once (a higher one, or no limit, disconnects nobody and asks nothing, #51), and the Tor warning before Set up, are shown whole on the line. Every question that removes sharing says behind Learn more that sharing another app set up is left as it is: the removal goes ahead only when the folder's marker names Puddle Jumper, or there is no folder or an empty one, and otherwise changes nothing and says "Puddle Jumper did not recognise the sharing on this PC, so nothing was changed." (`SnowflakeRemove`, #222). A notice (one button) has no question and is shown whole. Each button and the window carry the question and its line as their description for a screen reader (`ConfirmCopy.Spoken`), and the button that keeps things as they are says so ("Changes nothing.", or for the logs "Keeps the logs. Your other changes are still saved.").

### 11.7 Tray menu, tooltip and notifications

```
+------------------------------+
|  Open Puddle Jumper          |
|  Pause sharing               |  <- the one the status offers: Start sharing, Pause sharing,
|  Settings                    |     or Pause sharing (no Settings while checking); one verb turns sharing on
|  About Puddle Jumper         |
|  ---------------------------- |
|  Close Puddle Jumper (sharing stays on) |  <- while sharing is on or starting; otherwise one Close Puddle Jumper
|  Pause sharing and close Puddle Jumper  |  <- only then: pauses sharing, then ends the app
+------------------------------+
```

Tooltip: "Puddle Jumper - " and the hero's headline ("Puddle Jumper - Helping 3 people"). A pause you made also says its line, because a restart ends a pause and the window may be closed: "Puddle Jumper - Paused. A restart of this PC ends the pause". Before the first reading is in, it says "Puddle Jumper - Checking". That is the window's "Checking…" without its ellipsis. No state's tooltip ends in a full stop or an ellipsis, so every one reads the same way to a screen reader. `TrayModelTests` checks every state. At that point the icon shows the mark alone, with no health badge, since a ring would say paused. There is nothing to press, not even Settings, which the window does not show yet either. It never says not running about something it has not asked yet. For the first three minutes after Puddle Jumper started, no answer is still "Checking". Sharing starts a short while after Windows does, and the tray can start at sign-in. The tray asks every 30 seconds, so it counts the clock, not the misses. After that it says "Not running". When nothing answers, the tray also asks Windows whether sharing is there at all. It asks at its first ask, then at most every 30 seconds (the window's pace) while Windows does not answer. It stops once Windows has answered. Once Windows has said sharing is there, stopped or not, the tray does not ask again until sharing has answered and stopped answering again. So a service that stays stopped does not cost a process every 30 seconds for as long as the tray runs. When Windows says sharing is not there (it was removed and the app kept), the tray says "Puddle Jumper - Not set up yet" at once. It does not wait three minutes with a Start that cannot work. A service that is there and stopped does not end the tray's three minutes. That is how a service set to start a little after Windows looks at sign-in. The tray has no Start during that time, since nobody is looking at it. A person who opens Puddle Jumper by hand in those minutes is not left waiting. The window asks Windows whether the service is there and stopped. If so, it says "Not running" with Start sharing at once. Its Learn more says sharing may still start by itself, because a service set to start after Windows does reads as stopped until its delay is over. Otherwise the window says "Sharing is not ready yet" with Start sharing after 15 seconds. That second case is the window's alone: the tray keeps "Checking". A stopped service ends the grace for the tray too, since the two share what is known, so the tray then says "Not running" at its next ask. Start sharing, when sharing was switched off, is done by the window, which Windows' permission question and the progress window belong over. So the tray shows the window first. The menu is the app's own: a WPF menu in the card surface, 12 px radius, elevation 2. It follows Windows' light, dark and high contrast looks while the app runs, the open menu included (`ShellTrayIcon.RefreshLook`). `PjAppLookTests` switches the look in a process of its own and reads the held menu's colours. An open menu is never swapped for a new one when the state changes under it. The newest entries go in when it closes, or at the next right-click if the app was never told the menu closed. A menu that is open when the look changes is restyled where it stands, not closed or swapped. Windows draws the tooltip and notifications, so only their words are ours. The tooltip is also what a screen reader says for the tray icon. Windows builds that name from the tooltip the icon was added with and the current one. "Puddle Jumper - Checking. Puddle Jumper - Sharing, with a warning" was heard in a VM. So the icon is added with no tooltip and given its words straight after (`ShellTrayIcon`). This was seen in Windows' accessibility tree with a bare icon. Added with "first" and changed to "second", it was named "first second". Added with none and given "second", it was named "second" with a space before it. Only the order is tested (`TrayShellTests`). The test holds that the icon is added with no tooltip and given the latest held words straight after the add. The add itself is swapped for a stand-in, so no icon goes into the real tray. What Windows then names the icon was seen in that trial and is not tested.

Each notification is one sentence (DESIGN_SYSTEM section 8). Windows draws them. A notification that a button press also leaves in the window is eight words or fewer. None has a title or an icon of its own. Windows already puts the app's name and mark at the top of a notification, and a title repeated the name:

| When | Text |
|---|---|
| Closed to the tray | Still here, by the clock or under the arrow beside it: right-click it to close, and sharing carries on. |
| Not the account that first started sharing | Use the Windows account that first started sharing. |
| Sharing not on this PC | Sharing has not been started on this PC. |
| Not running | Sharing is not running right now. |
| A pause refused | Sharing was not paused. Try again shortly. |
| Start sharing after a pause refused | Sharing did not start. Try again shortly. |
| A start refused (switched off in Windows) | Sharing is switched off in Windows. Remove sharing in Settings, then start sharing again. |
| Anything else | Windows did not take that, so try again. |
| A newer version is found while the window is closed (#111) | Puddle Jumper 0.9.2 is out: open Puddle Jumper to get it. |

### 11.8 Installer text pages

None since 0.9.0. The MSI (`installer/Package.wxs`) has no pages of its own. The setup program carries it and shows the family's setup window instead (11.10), as DESIGN_SYSTEM §10 asks. The stock Windows Installer pages of the 0.8.0 beta, their three text files and their pictures are gone with Velopack.

### 11.10 Setup window

From 0.9.0 the download is one setup `.exe` (`installer\Bundle.wxs`, around the MSI of `installer\Package.wxs`). Its window is the family's setup window, sgc-shared's `Sgc.Setup`. It shows Puddle Jumper's name, its band mark and its words (`src\PuddleJumper.Setup\SetupWording.cs`). The mark is the same `PuddleJumperMark` the app's band draws. It replaces the stock pages of 11.8. Each screen has one statement and a line that aims for eight words. Install shows the three facts a person needs before installing: what it is for, the sentence about files that Set up gives, and that nothing is shared until Set up is pressed in the app. Learn more holds the rest. It says that Puddle Jumper is not made by the Tor Project, and that removing it removes the sharing it set up. It also says that the licence need not be accepted (GPL-3.0 section 9) and is in About. There is no licence page. Over the 0.8.0 beta the run is an update. The MSI replaces the beta in the same install, through an Upgrade row for the beta's upgrade code (`docs/decisions.md`, 10 Dec 2026). So the window shows the update page and its words.

In a standard account, setup's first page says that nothing is shared until an administrator starts sharing. The Installed page's line is "An administrator has to start sharing." in place of "Open it to start sharing." Setup decides this from its own Windows token (`SetupWording.FactsFor`). A setup run elevated as an account other than the signed-in one ("Run as administrator" in a standard account) says the same. Its "Open Puddle Jumper" starts the app as the signed-in person (`SignedInAccount`).

A first install also has a small **Options** link at the end of the page, above the buttons. It is closed until it is pressed. Nothing else about the choices is on the page. It holds three tick boxes and a **Privacy policy** link to `PRIVACY.md`. **Check for new versions** is ticked, with one line: "Asks GitHub daily; it sees your internet address." **Open Puddle Jumper when I sign in to Windows** is ticked. **Add a desktop shortcut** is not ticked. The first two are the app's own choices, the same as **Check for new versions** and **Open Puddle Jumper when I sign in to Windows** in Settings (11.2). So a choice kept from an earlier install shows as it was. If starting at sign-in is turned off here, it stays off: setting sharing up does not turn it on. An update or a repair has no **Options** and keeps every choice. Setup saves a choice only after the job succeeded, and only in that person's own part of the registry. A setup that runs with administrator rights, or under another account, never writes it itself. It starts the installed app as the signed-in person to save it. When a choice cannot be saved, the last page says where to set it. The shortcut is the MSI's (`installer\Package.wxs`). An update or a repair keeps it, and removing the app removes it. A silent install reads and saves nothing. Where setup cannot tell who is signed in, **Options** is not shown.

`PjSetupWordingTests` counts every screen on the real window and holds the words to the app's own where both say the same thing (`SharingNotice.NoFiles`, the Tor Project sentence of `SharingNotice.What`, and the Windows updates sentence the release notes quote).

| Setup screen | Budget | Behind a disclosure |
|---|---|---|
| Checking | 6 | none |
| Install (the headline, then the three facts; who it is installed for is in Learn more) | 43 (32 of them the three facts, never cut) | Learn more (63 words); Options (three tick boxes and a link) |
| Update | 15 | Learn more (14 words) |
| Repair (already installed) | 19 | Learn more (7 words: that Puddle Jumper closes while it is repaired) |
| Remove (what happens to sharing, and to anyone using it, is on show) | 25 | Learn more (7 words) |
| Installing, updating | 10 | none |
| Removing | 12 | none |
| Repairing | 11 | none |
| Installed | 20 | none |
| Updated | 22 | none |
| Repaired | 20 | none |
| Removed | 14 | none |
| Not installed | 23 | Learn more (12 words) |
| Not removed (says sharing may be off: never that nothing changed) | 19 | Learn more (12 words) |
| Not updated | 24 | Learn more (12 words) |
| Not repaired | 21 | Learn more (12 words) |
| Cancelled | 8 | none |
| Removal stopped (says sharing may be off: never that nothing changed) | 17 | none |
| A newer one is installed | 12 | none |
| Windows needs its updates (its button opens Windows Update) | 19 | Learn more (18 words) |
| Windows older than Windows 10 1607 (from 0.9.1 Windows' own message, from the setup engine; no setup window) | none | none |
| The setup could not open its window (Windows' own message, before the window; its OK is Windows') | 11 | none |
| .NET Framework 4.8 is missing (Windows' own message, before the window; it says 4.8 is a free part of Windows; its Yes and No, No first, are Windows') | 18 | none |

### 11.9 Windows on the screen

One rule decides how a window sits on a screen, and it is written once, in `ScreenFollower` (`Sgc.Shell`). The text size (`TextScale.Grows`, which every window with the family style has) and `ScrollAccess.FitToScreen` both go through it, so they cannot disagree. The usable area is that of the screen the window is on, from the moment it has a handle (before the first draw), not the main screen's. Whenever that area may have changed (the window is shown, is moved to another screen, its DPI changes, the display settings or the taskbar change, the text size changes, its content grows after it opens, the person lets go of a drag, it is loaded), in this order:

1. **Size.** A window that grows with the text works out its width, height and minimum height from the size it was designed at. At 100% it is that size, whatever screen it has passed over. The size is held to 92% of the area. Nothing else sets a window's size.
2. **Limit.** The maximum height and width are the area's, both ways: a bigger screen raises them again. They are never below the window's own minimums and never above a maximum its own code gave it. A raise is made before the size is asked for, and a cut after it. So the size is never cut by the old limit and taken for the design.
3. **Place.** A visible window that is partly outside the area is moved up or left. It moves just far enough that all of it, and the buttons at its foot, are in view. A window that is not on the area at its top left is left alone (it is kept out of sight).

Where Size and Limit disagree, the window is the smaller of the two. Place never changes a size. While the person drags or sizes a window, and while it is minimised, nothing is resized or moved. A window changing size under the hand that holds it is the worst of both. What changed meanwhile is applied when they let go, or when the window is shown again. Letting go runs the Size only if the text size or the area changed. After a resize of their own it runs only the Limit and the Place. So a size they chose, up to the whole screen, is never taken back to the 92% held for the text size. A DPI change is applied once more when Windows' own DPI message is done. WPF sets the rectangle Windows suggests in that message, and the size from the rule must come last. That rectangle is not taken for a size the person chose, so the Size after it works from the design while the window keeps that size. A size the person chose before the DPI change is taken as theirs as the change begins, before the rectangle replaces it. That is a resize they let go of, which the Size has not seen yet. A size they make after the rectangle, still dragging the edge, is theirs too. So moving a window they resized to a screen at another scale never takes their size back. A change of the display settings that leaves the area as it was changes nothing. Windows' own end-of-move message says when a drag ends. If that message is ever missed, the next fit asks Windows whether a move is still going on. It reads Windows' own record of the move, which a keyboard move also has, with no mouse button down. When no move is going on, it lets go then, so a window never stops following its screen. The window's state and the focus are not used for this. Dragging a maximised window out of its maximum changes its state inside the move, and another window can take the focus mid-drag. The listeners for Windows' settings and the window's own messages are taken on when the window has a handle. They are let go when it is closed. `Chappa'ai`'s About window is held the same way, with its text in a scroll area under its title and Close.

A scroll area is a keyboard stop. It shows its scroll bar only when more than one device-independent unit is out of view (`ScrollAccess.ScrollTolerance`). The tolerance adds a thousandth of a unit for floating-point sums, since exactly one unit is not something to scroll to. Layout rounding can leave a fraction of a pixel that is not worth either. A viewer whose XAML says Hidden or Visible keeps what it was given. Only one that was Auto is managed. A "Learn more" that opens near the foot of a scrolling window is scrolled into view once. The position is worked out from where it stands (`ScrollAccess.ScrollOpenedIntoView`). `BringIntoView` is not used, because its second request, for the focused header, undid the first. When the whole of it fits, header and text, all of it is shown. When only the text fits, the last line of the text goes at the foot of the viewer. The exception is when that would hide more than half of what is above the text, meaning the header and the space under it. The header holds the keyboard, and a focus mostly out of sight is lost. In that case the header's top is at the viewer's top, and the end of the text may be below the fold, to be scrolled to. When the text is taller than the window, the header is at the top with the first line of the text under it, and the rest is reached by scrolling. When the text cannot be told from the rest of the expander, the header's top is put at the top. After a click or a key, the keyboard is on the header, the control that was pressed, and stays there. So Enter or Space closes it again, and a screen reader goes on from there into what opened. When a screen reader or code opens it, the keyboard stays where it was. The exception is when the scroll would take that mostly out of sight in the same scroll area. Then the keyboard is put on the header, where the new text begins, because a focus mostly out of sight is lost. A keyboard on the window's own buttons, outside the scroll area, or still at least half in sight is left where it is.

## 12. The title bar

`BrandTitleBar.Apply(window, mode, hideTitle)` colours a window's own title bar with the brand surface so it and the band read as one (Windows 11, build 22000 and later). Windows 10 from version 2004 cannot take those colours and gets Windows' own dark title bar instead, in light and dark mode alike, since the band is dark in both (sgc-labs/sgc-shared#40); in high contrast the title bar is Windows' own. It sets only colours: the buttons, the keyboard handling (Alt+Space) and the screen reader behaviour are Windows'. With `hideTitle: true`, for windows whose band already says the name and shows the mark, Windows is asked not to draw the caption's text or small icon (#104: the icon sat right above the band's larger mark), on every Windows and in high contrast too, so the name and the mark are said once, by the band (sgc-labs/sgc-shared#48). The window keeps its `Title` and icon for the taskbar, Alt+Tab, the system menu and screen readers. The band always draws the name (`BrandHeader.ShowName` is true unless a window sets it).

Hide is used for the main window, the setup notice and About, which have the band or the banner. It is not used for Settings, the confirm dialogs and the progress window. They have no band, so the title bar shows its title. Windows with it follow high contrast when it is switched on or off while they are open. The progress window and About re-apply it. Each window is coloured when it is shown, in the set Windows asks for then, not the one it was made in. `BrandWindow.ColourTitleBar` gives `BrandTitleBar.Apply` a function for the set, read when the window gets its handle. The progress window colours it in `OnSourceInitialized`. So if high contrast is switched between making a window and showing it, the title bar shows the new set. The progress window also follows Windows' light, dark and high contrast sets in its body when the app has not got the family's look (Chappa'ai, MALP). It lets go of Windows' settings when it closes (`BrandTheme.FollowWhile`).

## 13. The gallery and the tests

Never shipped; in `tests/PuddleJumper.App.Tests/Design/` and `tests/Sgc.Shell.Tests/Design/`.

- `DesignGalleryTests` draws every component (`components`). It draws the real main window in fifteen states (`main-states`): not sharing yet, not sharing yet in a standard account, sharing that belongs to another account, starting soon, ready, limited, helping, paused, warning, problem, needs an update, the sharing program missing, missing with its copy gone too, blocked, and part of sharing left behind. It also draws the real Settings with its notes closed and open (`settings`), and the real tray menu for each thing a state offers (`tray`). Each is drawn in light, dark and high contrast, as `docs/design/<name>-<set>.png`. No picture is drawn from a mock-up. The mock-ups stay only as the tests' record of what each window says. Set `PJ_DESIGN_OUT` to a folder to write the PNGs. Each is written at 100% and drawn again at 150% (`-150`, for the audit); `docs/design/` keeps the 100% ones. Without it the tests only check that everything draws.
- `RealAboutProgressTests.TheRealDialogsSheetDrawsEveryOtherWindow` writes the kept `dialogs-*.png`. It has eight cells, each the real setup notice, About, removal question and progress window, put in the gallery's window frame. They use made-up data only.
- `BrandTokenTests`: every pairing in `BrandContrast.Pairings` meets its ratio in light and in dark. The three sets hold the same keys, and every token a style uses is in every set. High contrast holds only system colours and follows whatever colours Windows gives. The styles contain no colour of their own. Every style resolves and builds its control in all three sets. The text styles follow Windows' text size, and the sets swap.
- `BrandControlTests`: what a screen reader is told by the hero and the tile; the halo breathes only while Good and only while Windows allows motion; the title bar never throws.
- `DisclosureTests`: Learn more is an expander that a screen reader is told is expanded or collapsed (ExpandCollapse, not a toggle). Enter and Space on it open and close it, and never press a window's default button. The tree a reader walks holds one element of its name, the header button, and Tab stops on it once. The expander around it is not a control, not a stop and has no name of its own.
- `DisclosureRevealTests` (Sgc.Shell.Tests and PuddleJumper.App.Tests) run in a real laid-out window, with the keyboard on the header. They run at 100% and 225% text, in light and dark, in the main window, About, a question, the setup notice and the progress window. An opened Learn more shows what the rule above asks for (`Looks.OpenedNotInView`). That is header and text when they fit; else the last line with most of the header, or the header at the top; else the header at the top and the first line of the text wholly in view. Both sides of the half-of-the-header rule are tested on a rig. The keyboard is put on the header with `Looks.FocusWithoutActivating`, which never asks Windows for the foreground. A desktop in use may refuse it, and a window nobody can see must not take someone's keys. Where the window is already the active one, the keyboard is really on the header. Elsewhere only the window's own choice of what has the keyboard is set. So a test also counts the requests to bring something into view, and there must be none. `DisclosureStyleUseTests` reads the XAML in `src` and fails for any element that names `Brand.Style.Disclosure` and is not a `Disclosure`. `DisclosureOneNameTests`: the same windows have one element of that name and one tab stop.
- `WordBudgetTests`: the budgets in section 10, counted on the mock-ups and on the real main window in every state. The real window is counted with a start date for the period, a 12-hour clock, a stricter network, a warning, and every note a button press can leave.
- `RealMainPicturesTests`: in every state the real main window says what the mock-up says, so the pictures of the mock-ups are true. It draws in all three sets and at 225% on a small screen. With `PJ_DESIGN_OUT` it writes the real window's own pictures as `real-main-*.png`.
- The existing `DependencyRuleTests`, `AssetOwnershipRules` and `WindowLookTests` stay green. The shared library names no app's asset. The new files are in a subfolder that the colour scan of the windows does not read, since the colours are tokens by design.

The pictures in `docs/design/`:

| Picture | Shows |
|---|---|
| `main-states-light.png`, `-dark.png`, `-high-contrast.png` | the real main window in the states `DesignGalleryTests` lists above, Snowflake missing (with and without its copy) and blocked by an antivirus among them |
| `settings-light.png`, `-dark.png`, `-high-contrast.png` | the real Settings, notes closed and open |
| `dialogs-light.png`, `-dark.png`, `-high-contrast.png` | the real windows: setup notice (closed and open), About (closed and open), the removal question, progress (working, done, failed); regenerated from the built windows, no longer mock-ups |
| `tray-light.png`, `-dark.png`, `-high-contrast.png` | the real tray menu: before sharing first starts, and with Start sharing, Pause sharing and, while sharing is on, the two closes (the tooltip and the note are Windows' own and are not drawn) |
| `components-light.png`, `-dark.png`, `-high-contrast.png` | every component and the palette |

## 14. Applying it (issue #24)

Per window, this is what the application phase changes. A large change is its own commit and issue. Every change keeps the window's accessibility (names, help text, live regions, focus order) and its tests. It updates the tests that assert the old words.

**All windows.** Merge `Brand.xaml` in `App.xaml`, call `BrandTheme.Follow` once at start, set `Style="{StaticResource Brand.Style.Window}"`, call `BrandTitleBar.Apply`. Replace every "the proxy" with the vocabulary in section 11. Replace hard-coded colours, sizes and thicknesses with tokens.

- **MainWindow.** Band with the app's mark, name, Settings and About. `StatusHero` fed by `SnowflakeSummary` (headline, one line, level). Two `StatTile`s replace the totals text. The footer bar holds "Updated" and the one action. Everything else goes into one `Brand.Style.Disclosure` named Learn more: `NextStep` beyond one line, and the explanation. Shorten the summary's headlines to the table in 11.1. The tray tooltip shares them, so the tray follows.
- **SettingsWindow.** Cards per group; switches for the ticks; number boxes in one column with fixed-width units. An info glyph beside each setting holds the sentence now under it. The two removal buttons are quiet danger, in a Remove section. The footer with Close and Save is always in view. Errors stay in the read-only live box. As applied: the budget is counted by state in the real window, and the facts a person needs are on show while they apply. The boxes are named by their labels, and the two strips above the footer are in (see 11.2).
- **SetupNoticeWindow.** Band, the four lines, and "Exactly what is shared" holding what is shared first, then the existing paragraphs. Footer with Cancel and Start sharing. `Wording.cs` keeps the long strings. Add the short ones, and test that the disclosure still holds every fact the old notice did: address visible, data not seen, who sees the address, the defaults, starts with Windows, how to stop and remove.
- **ProgressWindow (shared).** Hero for the end states, the step in `Subtitle`, the hairline bar. The helper's step texts keep their words (reworded for "the proxy").
- **AboutWindow.** Banner with the mark, name and version; one sentence; Licence, Source code and Other software as quiet buttons; Save a log file secondary; the legal text behind a disclosure.
- **ConfirmWindow.** Question, one line, Learn more, and two buttons, with the safe one primary and holding Enter and Escape. While a question is up, the window it was asked in is switched off for a screen reader or a voice control too. Windows disables it for the mouse and keyboard only. So nothing under the question can be pressed, and Settings does not close under its own question. Both come back as they were when it is answered (`ModalOwner`).
- **Tray.** The menu uses `Brand.Style.ContextMenu`; tooltip and notification texts as in 11.7 (`SnowflakeServiceControl.Sentence`, `PjShell.ClosedToTrayNote`).
- **Installer.** The family's setup window in place of the stock pages (11.8, 11.10).
- **Chappa'ai and MALP.** Take the same files from the shared library, pass their own mark to the band, and write their own copy to the same budgets.

Before the application phase starts: run the gallery with `PJ_DESIGN_OUT` to see the target, and check each new string against the code that produces the old one (some states in 11.1 are new combinations of states the code already reports).

## 15. Decisions

- The Fluent theme is a base, not a rule. Controls that matter are restyled. The library depends on nothing new: no package, no download, no font that Windows does not have. Segoe UI Variable and Segoe Fluent Icons fall back to Segoe UI and Segoe MDL2 Assets.
- No dark-only or light-only look. The band is the same dark surface in both, and the page follows Windows.
- The state is never colour alone, in any set.
- Motion is quiet and follows DESIGN_SYSTEM §9. The only loops are the breath while sharing works and the picture in About. Nothing moves when Windows or the machine asks for stillness.
- The brand is used once (a line and a ring) so that it stays a signature.
- Not done here, and not proposed: QR codes, a speed test, and anything that adds a feature. Every string above is a shortening of a string the app already has.
