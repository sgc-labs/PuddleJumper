# Puddle Jumper design language

How Puddle Jumper applies the family's [design system](https://github.com/sgc-labs/sgc-shared/blob/main/DESIGN_SYSTEM.md), window by window. It gives the rules and the reasons that the code cannot show.

The words and numbers themselves are in the code, and tests hold them:

| What | Where |
|---|---|
| Colours | `BrandLight.xaml`, `BrandDark.xaml`, `BrandHighContrast.xaml` in sgc-shared's `src/Sgc.Shell/Design` |
| Sizes, spacing, type | `BrandMetrics.xaml` and `BrandStyles.xaml`, same folder |
| The main window's words | `SnowflakeSummary.cs`, `SnowflakeServiceControl.cs` |
| The answers in About, the questions | `Wording.cs`, `ConfirmWords.cs` |
| The setup window's words | `SetupWording.cs` |
| How many words each window shows | `WordBudgetTests.cs`, `PjSetupWordingTests.cs`, `RealAboutProgressTests.cs` |
| Pictures of every window | `docs/design/*.png`, drawn from the real windows |

## 1. The two ideas

- **Brand.** A calm band sits at the top of About, as light as the picture's sky in light mode and dark in dark mode. Each window has one large statement, and everything else is quiet.
- **Words.** A window shows few words. Anything that explains is behind a closed "Learn more" or an info glyph. What a person agrees to is never hidden: before the first Start sharing, the main window says who will connect and what they can see.

## 2. Brand character

Calm, capable and kind: a well made piece of infrastructure, not a toy and not a security product.

| Is | Is not |
|---|---|
| Quiet, with one clear thing to look at | Busy, with every state shouting |
| A title bar in the colour of what is under it | Neon, gradients everywhere, glass |
| Plain words a beginner knows | Jargon, "the proxy", "the service", "the host" |
| Honest: what is shared is one click away | Consent hidden behind friendliness |
| One slow breath while it works | Spinners, pulsing, anything that asks for attention |

1. **The title bar.** The app's mark and the window's name on the left, the window's buttons on the right (section 12).
2. **The emblem.** A disc with a shape in it, so the state is a shape as well as a colour. While it works a thin blue ring surrounds it. The ring is one colour: a ring split in blue and orange reads as another well-known pair of rings.
3. **The page.** Pale grey or near black, with cards.
4. **A banner,** only for About: the title bar's colour carried on down behind the large mark, with a few faint stars. It is the one place for decoration.

The shared library holds no app's mark. Each app passes its own to the title bar (`WindowBar.Give`) and to About's banner (`BrandHeader.Mark`).

## 3. Colour

Every colour is a token (`Brand.<Name>`), looked up as a dynamic resource. Light, dark and high contrast hold the same keys, so one swap changes every window. `BrandTheme.Follow` swaps the set at the top level of the application's resources. A swap inside `Brand.xaml` does not reach windows that are already open.

- `TextDisabled` is only for things that are off, and is never the only sign that they are.
- `AccentText` and `DangerText` are darker or lighter than the fills `Accent` and `Problem`: text needs 4.5 to 1, a fill 3 to 1.
- `Good`, `Paused`, `Warning` and `Problem` are never the only signal. Each has its own shape (circle, ring, triangle, diamond) and a word.
- The blue to orange gradient is used for the line under the band and the progress bar, and nowhere else.

**High contrast** uses only Windows' system colours, and a test fails if a colour of our own gets in. The tints, stars and shadows go. The four states differ by shape and word. Every card and control has an edge, quiet buttons included. The logo is the one-colour mark. A change from one high contrast theme to another while the app is open is followed too: `BrandTheme.Follow` compares the six Windows colours it uses, and looks again a second after Windows' last report, because the first can come before WPF has the new colours.

## 4. Contrast

Every pairing the design uses is in `BrandContrast.Pairings`, checked by `BrandTokenTests` (WCAG 2.2). The table is worked out from the token files, and `ContrastTableTests` fails when a row differs.

| Drawn | On | Used for | Light | Dark | Needs |
|---|---|---|---|---|---|
| `Text` #14181D / #F2F4F6 | `Window` #F3F5F8 / #14171B | body text on the window | 16.32 | 16.31 | 4.5 |
| `Text` #14181D / #F2F4F6 | `Card` #FFFFFF / #1D2127 | body text on a card | 17.82 | 14.66 | 4.5 |
| `Text` #14181D / #F2F4F6 | `Well` #E9EDF2 / #0F1215 | text in a sunken area | 15.16 | 17.04 | 4.5 |
| `TextSecondary` #3D4753 / #B8C0CA | `Window` #F3F5F8 / #14171B | notes and units on the window | 8.64 | 9.79 | 4.5 |
| `TextSecondary` #3D4753 / #B8C0CA | `Card` #FFFFFF / #1D2127 | notes and units on a card | 9.44 | 8.80 | 4.5 |
| `TextSecondary` #3D4753 / #B8C0CA | `Well` #E9EDF2 / #0F1215 | notes in a sunken area | 8.03 | 10.23 | 4.5 |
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
| `HeaderText` #14181D / #F2F4F6 | `Header` #E1E9F3 / #1E2227 | the name in the brand header, and its links | 14.56 | 14.50 | 4.5 |
| `HeaderMuted` #5B6675 / #A3A9AF | `Header` #E1E9F3 / #1E2227 | the edged header button's edge and the line under the version, on the band | 4.76 | 6.74 | 4.5 |
| `HeaderText` #14181D / #F2F4F6 | `HeaderHover` #D1D8E2 / #2B3037 | a header link, hovered | 12.42 | 12.05 | 4.5 |
| `HeaderText` #14181D / #F2F4F6 | `HeaderPressed` #C4CCD5 / #383E47 | a header link, pressed | 10.99 | 9.78 | 4.5 |
| `HeaderMuted` #5B6675 / #A3A9AF | `HeaderHover` #D1D8E2 / #2B3037 | the edged header button, hovered | 4.06 | 5.60 | 3 |
| `HeaderMuted` #5B6675 / #A3A9AF | `HeaderPressed` #C4CCD5 / #383E47 | the edged header button, pressed | 3.59 | 4.54 | 3 |
| `TitleBarText` #14181D / #F2F4F6 | `TitleBar` #F3F5F8 / #1E2227 | the window's name and the buttons' signs in the title bar | 16.32 | 14.50 | 4.5 |
| `TitleBarText` #14181D / #F2F4F6 | `TitleBarSky` #E1E9F3 / #1E2227 | the same over the picture and About's band | 14.56 | 14.50 | 4.5 |
| `TitleBarMuted` #5B6675 / #A3A9AF | `TitleBar` #F3F5F8 / #1E2227 | the window's name while another window is in use | 5.34 | 6.74 | 4.5 |
| `TitleBarMuted` #5B6675 / #A3A9AF | `TitleBarSky` #E1E9F3 / #1E2227 | the same over the picture | 4.76 | 6.74 | 4.5 |
| `TitleBarInactive` #5B6675 / #8B9299 | `TitleBar` #F3F5F8 / #1E2227 | a title bar button while another window is in use | 5.34 | 5.08 | 4.5 |
| `TitleBarInactive` #5B6675 / #8B9299 | `TitleBarSky` #E1E9F3 / #1E2227 | the same over the picture | 4.76 | 5.08 | 4.5 |
| `OnTitleBarButton` #14181D / #F2F4F6 | `TitleBarButtonHover` #E2E4E7 / #2B3037 | a title bar button and its keyboard ring, hovered | 13.99 | 12.05 | 4.5 |
| `OnTitleBarButton` #14181D / #F2F4F6 | `TitleBarButtonHover` #D1D9E2 / #2B3037 | the same over the picture, hovered | 12.51 | 12.05 | 4.5 |
| `OnTitleBarButton` #14181D / #F2F4F6 | `TitleBarButtonPressed` #D4D6D9 / #383E47 | a title bar button and its keyboard ring, pressed or with its menu open | 12.24 | 9.78 | 4.5 |
| `OnTitleBarButton` #14181D / #F2F4F6 | `TitleBarButtonPressed` #C4CBD5 / #383E47 | the same over the picture, pressed or with its menu open | 10.91 | 9.78 | 4.5 |
| `OnTitleBarClose` #FFFFFF / #F2F4F6 | `HeaderCloseHover` #C42B1C / #C42B1C | Close in the title bar, hovered | 5.66 | 5.13 | 4.5 |
| `OnTitleBarClose` #FFFFFF / #F2F4F6 | `HeaderClosePressed` #B42A1D / #B42A1D | Close in the title bar, pressed | 6.38 | 5.79 | 4.5 |
| `AccentText` #165CB8 / #6AADF5 | `Well` #E9EDF2 / #0F1215 | quiet buttons, Learn more and the info glyph, hovered | 5.48 | 7.97 | 4.5 |
| `DangerText` #B42828 / #FF8D8D | `Well` #E9EDF2 / #0F1215 | removal buttons, hovered | 5.45 | 8.45 | 4.5 |
| `Text` #14181D / #F2F4F6 | `Pressed` #D9DFE6 / #2D333B | secondary button label, pressed | 13.28 | 11.56 | 4.5 |
| `AccentText` #165CB8 / #6AADF5 | `Pressed` #D9DFE6 / #2D333B | quiet button label, pressed | 4.80 | 5.40 | 4.5 |
| `DangerText` #B42828 / #FF8D8D | `Pressed` #D9DFE6 / #2D333B | removal button label, pressed | 4.78 | 5.73 | 4.5 |
| `Accent` #1B66C9 / #4C9AF2 | `Window` #F3F5F8 / #14171B | primary button, switch and the progress bar's fill on the window | 5.07 | 6.17 | 3 |
| `Accent` #1B66C9 / #4C9AF2 | `Card` #FFFFFF / #1D2127 | primary button, switch and the progress bar's fill on a card | 5.54 | 5.55 | 3 |
| `AccentHover` #1757AE / #6AADF5 | `Window` #F3F5F8 / #14171B | primary button on the window, hovered | 6.39 | 7.63 | 3 |
| `AccentHover` #1757AE / #6AADF5 | `Card` #FFFFFF / #1D2127 | primary button on a card, hovered | 6.97 | 6.86 | 3 |
| `AccentPressed` #124790 / #3C86DB | `Window` #F3F5F8 / #14171B | primary button on the window, pressed | 8.25 | 4.82 | 3 |
| `AccentPressed` #124790 / #3C86DB | `Card` #FFFFFF / #1D2127 | primary button on a card, pressed | 9.01 | 4.33 | 3 |
| `BorderControl` #7A8594 / #7C8591 | `Window` #F3F5F8 / #14171B | edge of a control on the window | 3.43 | 4.81 | 3 |
| `BorderControl` #7A8594 / #7C8591 | `Card` #FFFFFF / #1D2127 | edge of a control on a card, and the ring on a menu's marked row | 3.74 | 4.33 | 3 |
| `BorderControl` #7A8594 / #7C8591 | `Well` #E9EDF2 / #0F1215 | edge of a control in a sunken area, and the ring on a menu's marked row | 3.18 | 5.03 | 3 |
| `Focus` #1B66C9 / #79B6FF | `Window` #F3F5F8 / #14171B | keyboard focus ring on the window | 5.07 | 8.52 | 3 |
| `Focus` #1B66C9 / #79B6FF | `Card` #FFFFFF / #1D2127 | keyboard focus ring on a card | 5.54 | 7.66 | 3 |
| `FocusOnHeader` #1B66C9 / #79B6FF | `Header` #E1E9F3 / #1E2227 | keyboard focus ring on the band (About) | 4.52 | 7.57 | 3 |
| `FocusOnTitleBar` #1B66C9 / #79B6FF | `TitleBar` #F3F5F8 / #1E2227 | keyboard focus ring in the title bar | 5.07 | 7.57 | 3 |
| `FocusOnTitleBar` #1B66C9 / #79B6FF | `TitleBarSky` #E1E9F3 / #1E2227 | the same over the picture | 4.52 | 7.57 | 3 |
| `Good` #1C7C45 / #3DBB78 | `Window` #F3F5F8 / #14171B | working shape on the window | 4.78 | 7.34 | 3 |
| `Good` #1C7C45 / #3DBB78 | `Card` #FFFFFF / #1D2127 | working shape on a card | 5.23 | 6.60 | 3 |
| `Paused` #5B6675 / #9AA5B4 | `Window` #F3F5F8 / #14171B | not helping shape on the window | 5.34 | 7.20 | 3 |
| `Paused` #5B6675 / #9AA5B4 | `Card` #FFFFFF / #1D2127 | not helping shape on a card | 5.83 | 6.48 | 3 |
| `Warning` #9A5B00 / #E8A93A | `Window` #F3F5F8 / #14171B | warning shape on the window | 4.97 | 8.70 | 3 |
| `Warning` #9A5B00 / #E8A93A | `Card` #FFFFFF / #1D2127 | warning shape on a card | 5.43 | 7.83 | 3 |
| `Problem` #C23030 / #FF7B7B | `Window` #F3F5F8 / #14171B | not working shape on the window | 5.11 | 7.17 | 3 |
| `Problem` #C23030 / #FF7B7B | `Card` #FFFFFF / #1D2127 | not working shape on a card | 5.59 | 6.44 | 3 |
| `GoodOnHeader` #1C7C45 / #3DBB78 | `Header` #E1E9F3 / #1E2227 | working shape on the band (an app's About) | 4.27 | 6.53 | 3 |
| `PausedOnHeader` #5B6675 / #9AA5B4 | `Header` #E1E9F3 / #1E2227 | not helping shape on the band (an app's About) | 4.76 | 6.41 | 3 |
| `WarningOnHeader` #9A5B00 / #E8A93A | `Header` #E1E9F3 / #1E2227 | warning shape on the band (an app's About) | 4.43 | 7.74 | 3 |
| `ProblemOnHeader` #C23030 / #FF7B7B | `Header` #E1E9F3 / #1E2227 | not working shape on the band (an app's About) | 4.56 | 6.37 | 3 |
| `KnobOn` #FFFFFF / #0A1220 | `Accent` #1B66C9 / #4C9AF2 | switch knob when on | 5.54 | 6.44 | 3 |
| `KnobOn` #FFFFFF / #0A1220 | `TextDisabled` #7C8591 / #79818B | switch knob when on and greyed out, on its grey track | 3.74 | 4.75 | 3 |
| `KnobOff` #5A6472 / #C5CCD5 | `Well` #E9EDF2 / #0F1215 | switch knob when off, in a sunken area | 5.10 | 11.61 | 3 |
| `KnobOff` #5A6472 / #C5CCD5 | `Card` #FFFFFF / #1D2127 | switch knob when off, on a card | 6.00 | 9.99 | 3 |
| `Blue` #338CED / #338CED | `Window` #F3F5F8 / #14171B | the working emblem's ring on the window | 3.14 | 5.23 | 3 |
| `PictureRingDark` #7A8594 / #7C8591 | `PictureSky` #E1E9F3 / #0A0D12 | the picture's dark ring on its sky (the lit one is a gradient in dark: RingPictureTests measures it as drawn) | 3.06 | 5.21 | 3 |
| `PictureRingDark` #7A8594 / #7C8591 | `Window` #F3F5F8 / #14171B | the picture's dark ring on the near ground | 3.43 | 4.81 | 3 |
| `ChartUse` #1F5FBF / #3D8BFF | `Card` #FFFFFF / #1D2127 | the history charts' bars on a card | 6.09 | 4.88 | 3 |
| `ChartUse` #1F5FBF / #3D8BFF | `Window` #F3F5F8 / #14171B | the history charts' bars on the window | 5.58 | 5.42 | 3 |
| `ChartLimit` #9A7000 / #F2C230 | `Card` #FFFFFF / #1D2127 | the history chart's allowance line on a card | 4.48 | 9.65 | 3 |
| `ChartLimit` #9A7000 / #F2C230 | `Window` #F3F5F8 / #14171B | the history chart's allowance line on the window | 4.10 | 10.73 | 3 |
| `ChartSecond` #C2500F / #E76624 | `Card` #FFFFFF / #1D2127 | the live graph's upload line on a card | 4.72 | 4.87 | 3 |
| `ChartSecond` #C2500F / #E76624 | `Window` #F3F5F8 / #14171B | the live graph's upload line on the window | 4.32 | 5.41 | 3 |

Every other line the styles draw is in `BrandContrast.UncheckedLines` with the reason it needs no 3 to 1. The one that matters is `Border`, the edge of cards, tiles and dividers: it is decoration, since a card also differs by its surface. No button, switch or box a person uses is outlined in it.

## 5. Type

Segoe UI Variable where Windows has it, Segoe UI otherwise. Every text style follows Windows' Text size setting through `TextScale`, and the layout grows with it.

Neighbours differ by one size step at most. Sentence case everywhere: no all capitals, no italics. A window has at most one `Hero` and three sizes.

## 6. Spacing, radius and elevation

A 4 point grid (`Brand.Space.1` to `.7`). Windows have a 28 px side gutter, card rows 20 px. The smallest control is 36 px high. Three levels of elevation: the page, a card or tile, a menu or tooltip.

## 7. Motion

The family's rules are in DESIGN_SYSTEM section 9. There are two loops: the picture in About, and the breath, a slow swell of the halo while sharing works.

- The breath stops when Windows' animation effects are off, over Remote Desktop, without hardware drawing, while the window is hidden or minimised, and while the PC is locked. A window only covered by another keeps breathing: WPF does not say when that happens.
- It runs at 20 frames a second, which is enough for a five second cycle.
- A screen reader is told when the state changes, not when only a number in it does.

## 8. Icons

The library's own, drawn as vectors (DESIGN_SYSTEM.md section 7), so they never depend on a font: the info glyph, the disclosure's chevron and the state shapes. No icon stands alone: its control has a name.

## 9. Components

All are in sgc-shared's `src/Sgc.Shell/Design`, and drawn in the `components-*.png` pictures. What a style does not say for itself:

- **Status hero.** A screen reader hears "headline. line", and the level in words as its status.
- **Stat tile.** A figure too wide for its tile is drawn smaller, down to half its size, then cut on one line. While it is cut, the tile takes the keyboard and shows the whole figure in a tooltip.
- **Primary button.** One in a window, and the safe choice.
- **Quiet danger button.** Danger text and an edge in the same colour, so it is told apart by a shape too.
- **Disclosure.** To a screen reader and to Tab it is one button with one name.
- **Info glyph.** It expands and collapses, it is not an on and off switch. Open is shown by a solid "i", not by colour alone.
- **Shield.** A button whose press always ends in Windows' permission question wears the Windows shield. The shield is drawn and not spoken, so the button's hint says "Windows asks for your permission."

## 10. Word budget

`WordBudgetTests` counts the words on show in each real window, in each state, and the words behind Learn more. The recorded number is the true one, so a sentence added or cut fails the test. A number goes up only on purpose.

1. One statement in a window, then at most one short line. A line says what to do or what happens next, never why, and aims for eight words.
2. What a person must know before agreeing is never shortened away and never behind Learn more: who is moved, what is deleted, what else is saved, a warning about Tor.
3. No sentence under a control. Its label is its meaning. If a person might wonder, the answer is behind its info glyph.
4. A hint for a screen reader is there only for what the label leaves out. It never repeats the label.
5. The exception to rule 3 is a fact a person needs to use a control well. It is on show in a short line while it applies, and in the control's hint.
6. What a press comes to takes the place of the state's line for ten seconds, in eight words or fewer.
7. While nobody has shared yet (Ready to start), the main window says who will connect and that they can see this PC's internet address. Every other fact a person might refuse over is behind Learn more: who else sees the address, that what people send is encrypted, that they cannot reach the person's files, that sharing carries on after a restart, that there is no data limit unless one is set, and that Puddle Jumper opens at sign-in unless that is off in Settings. Until the account has started sharing, Start sharing is only in the window and not in the tray menu, as it may ask about Tor first (`StartsInWindow`).

## 11. The windows

Puddle Jumper is the thing that shares. Nothing says "the proxy" to a person.

### 11.1 Main window

420 by 376, and it cannot be resized: it grows with Windows' text size and on nothing else. From the top: the family's title bar; a strip while there is a notice; the picture; the statement, of a headline of at most five words and one line, with **Learn more** after the line; the button; and the bar, with today's figure, **Settings** and **About**. That is also the order the keyboard and a screen reader go.

**The picture** says what the statement says, in shapes, so a screen reader does not meet it. The ring is lit while sharing works, and the craft comes through it while people are being helped. In every other state the ring is dark. The first people after sharing was off are the app's one signature moment (DESIGN_SYSTEM.md section 9.3). What the window opens on is there at once.

**Nothing moves.** A notice, and the text Learn more opens in place, take their room from the picture. The button and the bar stay where they are in every state, and with no button its room is kept (`MainWindowDesignedSizeTests`). At large text the picture gives way before a word does, and the statement scrolls last (`MainWindowTextSizeTests`).

The words of each state are in `SnowflakeSummary`. This is when each is said, where that is not plain:

| State | Said when | Button |
|---|---|---|
| Ready to start | this account has never started or stopped sharing | Start sharing |
| Not sharing yet | the same, on a standard account where something must be put in place first | none |
| Switched on, or Stopped, on another account | sharing's folder is closed to this account, so only what Windows says of the service is known, and the connections and data the service writes down once an hour. Sharing may have paused itself, so it is drawn as paused, never green, and the line says "It may be paused." With the hourly numbers Learn more says "Numbers up to 14:00.", and the line says "The server was not answering at 14:00." where the Tor Project's servers had not answered at that hour; there are none before the first are written, or when they are over two hours old. Settings is there, with the shield, only for an administrator while no account sees them, and Learn more says what it shows |
| Checking… | nothing has answered, for the first three minutes after Puddle Jumper started. It is counted on the clock, not in misses: the tray asks every 30 seconds and the window every 5 | none |
| Sharing is not ready yet | an open window has had no answer for 15 seconds. The tray stays at Checking | Start sharing |
| Starting up | from the press itself, for 30 seconds, and up to three minutes while Windows says it is starting. Stop sharing is there once sharing itself says it is starting | none |
| Starting soon | the service is stopped, starts a while after Windows does, and Windows started less than five minutes ago | Start sharing |
| Not running | Windows says the service is there and stopped. In the first three minutes Learn more says sharing may start by itself | Start sharing |
| Did not stay on | a start was accepted, and then Windows says it stopped, or nothing answers for three minutes | Start sharing |
| Cannot check sharing | Windows says the service runs, and its status page does not answer | Stop sharing |
| Sharing did not start | a start was refused and nothing says why. It gives way to the next state that is known | Start sharing |
| Stopped, with no line | it cannot be told whether the stop lasts through a restart | Start sharing |
| Stopped until this PC restarts | an earlier sharing program is still in use, which keeps no stop | Start sharing |
| Settings were reset | the settings were damaged, so the data limit could not be read back. The tray offers no Start sharing. Every account is told, and any administrator may open Settings and save. A limit may be gone, so sharing starts only once the settings are saved | Open Settings |
| The data count was lost | a data limit was set, and how much of it is used is not known any more: the file with the totals was damaged, or a newer version wrote it. The tray offers no Start sharing: it opens the window, where Learn more says that this month can go over the limit | Start sharing |
| Data count not saved | a data limit is set, and the totals could not be saved for five minutes. Sharing goes on by itself once they can be | Stop sharing |
| Switched off | the service is disabled in Windows, or sharing's settings say it is off | Start sharing |
| Snowflake is missing | the program is not at its name. Start sharing puts it back from Puddle Jumper's copy, or, with no copy, the person installs again | Start sharing, or Open the download page |
| Blocked by your antivirus | Windows answered a start with "virus infected". A missing program comes first | Check again and Open Windows Security. Once Windows Security was opened the line says where to look in the antivirus, whoever makes it, and Check again is the main one |
| Connections are failing | the last 6 people in a row could not connect, the Tor Project's servers answer, and nobody is connected | Stop sharing |
| This PC is offline | sharing is on, a Tor Project server does not answer, nobody is connected, and Windows has no way out over IPv4 and none over IPv6. A web filter alone never makes it say so, and it is never said where a proxy is set. It comes before a rule | Stop sharing, and Open network settings |
| Blocked by Windows Firewall | nobody is connected, and a rule made on this PC stops the kind of traffic that is failing, for the sharing program or for every program, on every network this PC is on. Learn more names the rule. An account that cannot change it gets no link, and Learn more says who can | Stop sharing, and Open firewall settings |
| No new connections | people are connected, and a Tor Project server did not answer or its name is blocked. The line says how many are being helped | Stop sharing |
| Data limit reached | the month's limit or the day's share of it is used. The line says when sharing goes on, and Learn more which of the two it was. In a month still to come (the PC's date was or is wrong) it says to raise the limit | Stop sharing |
| Something went wrong | a run could not start. Nobody is connected in it | Stop sharing |
| Cannot check sharing, with a newer version to get | this version does not know the state it was told, so it may still be on | Open the download page |

**Connections are failing.** With outbound UDP blocked, every match failed (4 of 4 in a test machine) while the window said that sharing was ready. A stricter home router alone sees some fail (2 of 6 one evening). Six in a row is about 9 minutes on a blocked network, and rare on one that works. The app cannot tell what blocks the connections, so it names what may, and not how to unblock it.

**Something went wrong has no "Try now".** The sharing program waits five minutes after such a run, and only a new process clears the wait. That needs the service stopped and started, which the people signed in may not do, so a button would need Windows' permission. Stop sharing is offered, as the only way to switch it off.

**A stricter router is a note, not a warning.** The ring stays lit. The note is left out of the warnings, since it says that nothing needs changing.

**While sharing works,** Learn more says `Stop sharing while a VPN is connected. Press Start sharing afterwards.` The app does not look for a VPN, so it says this to everyone. Then: "Your firewall may show addresses you do not know. Many are people you are helping." "Many", not "all": the servers sharing uses are among them.

**Windows Firewall is off.** is a notice beside the state, not a state: sharing is as well as it was, but the rule that keeps people off the home network does nothing. It is said while sharing is on and the firewall is off for every network this PC is on. An administrator gets Open firewall settings, and another account is told who can turn it on. Where another maker's firewall is on, or Windows does not say, there is no button and nobody is asked for anything. It waits while something is wrong with sharing itself.

**The figures.** Today's connections are in the bar, and pressing them opens Connections, which has the data and the month as well, and the time it was looked at. A figure says what it counts and for how long, so a number is never without its unit and never reads as people connected now. It counts connections, not people: one person can make several. Those open now are counted too, so a figure never shows fewer than "Helping 3 people now". When one ends, it can be one lower for up to 10 seconds. "This month" starts on the day the data limit does. A PC set up later says "since 5 Dec".

**A standard account** is offered nothing that Windows would only refuse. Where a button needs an administrator there is none, and the line says so. The installer gives everyone signed in the right to start and stop sharing. Windows is asked whether this account has it (`MayControl`), and if it cannot answer the button stays.

**After a press.** A note goes when the state it was about changes. When a run of the helper did not finish, its whole reason is behind Learn more for a minute after the progress window closes. The line says "Nothing was changed." only when that is certain, and "It may be only part done." otherwise.

**One notice at a time** is in the strip, the first that is true (`NoticeRules.Pick`): an update the person started; Windows Firewall off, with a button to turn it on; a newer version; what an update brought; Windows Firewall off with nothing to press. All but the first wait while the state is not known yet or something is wrong with sharing. Learn more says then that a newer version is out.

**A newer version** is one line with links, there only when the check found one. The button under the statement stays the main one. The links are **Update**, then **Install** if the window was not in front when the download ended, or **Try again**. **Later** is beside it, and **Cancel** while it downloads. A copy that cannot update itself gets **Download page**. The states and words are in the library's `UpdateNotice`. The check runs at a random time 5 minutes to 6 hours after each start, then every 20 to 28 hours. It reads GitHub's releases feed and, when a newer version is out, that release's details, with nothing that identifies the PC. The page it opens is fixed and never read from the feed. A check that fails shows nothing. Why the feed: `docs/decisions.md`, 15 Dec 2026.

**After an update** the strip says "Updated to 0.9.2.", with two links. **What's new**, there only when the version added something, opens About with its What's new open and the keyboard on its header. **Hide** only puts the note away. Both do so for good. Where a link or a button is gone after its press, the keyboard goes to the main button, or to the statement while there is none. A key held down presses one button, once (`BrandWindow.Prepare`). It waits while something is wrong with sharing, while Windows Firewall is off and this account can turn it on, and while the window is still checking, and is said to a screen reader once. What tells an update from a new install: `docs/decisions.md`, 22 Dec 2026.

### 11.2 Settings

Cards of switches and number boxes, then Window, Privacy and Remove. One size, 512 by 662, less on a small screen. The buttons **Close** and **Save** are in a footer that is always in view. The number boxes line up in one column, and the info glyphs in the last. `TextScaleLayoutTests` measures this at 100% to 225%.

- **Names.** A box is named by its visible label first ("Limit speed, in megabits a second"), so a voice command says what is on screen. A name is a label: it never ends in a full stop or an ellipsis. A button that shows "…" is named without it. `AccessibleNamesTests` checks every window.
- **What went wrong** is in a box that can be selected and copied but reports itself as text (`StatusText`). The cost: a screen reader cannot go through it by character. If a pass with Narrator or NVDA shows that copying cannot be done by ear, it can be made a field again. That pass has not been made.
- **A wrong number** is said under its own box as it is typed. It says what to type, and does not blame. Every wrong box is marked at once. Save is off until all are mended.
- **It says Close and not Cancel:** a person who opened Settings to look has nothing to cancel. With changes that Save would write, it asks first. A change typed back to what it was asks nothing.
- **Delete logs** works once Keep logs is off. It saves the window's other changes too, and says so. Turning logs off is not "another change".
- **Pause on battery** is shown only when Windows reports a battery. An unknown answer shows it. Hiding it never changes what is saved.
- **A limited-data connection** is Windows' "metered". Windows often does not mark a phone's hotspot, so the switch's note says to set that, and nothing promises a pause there. When Windows cannot tell, a line says so.
- **The person's own choices** are the theme, Keep on top of other windows, Open Puddle Jumper when I sign in to Windows and Check for new versions. They need no permission. One that Windows refuses is named, and the ones saved before it are put back.
- **A standard account** sees what is set for sharing and cannot change it. The person's own choices stay theirs to change.
- **Countries** is a fact and not a setting, so it has no switch. The card is hidden for now (PuddleJumper#249).
- **A notice at the top** keeps 12 between itself and the choices wherever they are scrolled, so a card is never cut off right against it. The heading starts 24 below it.
- **After a settings reset** the notice says to check the data limit and press Save. The keyboard starts at that limit. Save is on though nothing was changed, sends every setting, and is what ends the wait.
- **The speed limit** can take a moment to read. The window opens without it, with its row greyed, and fills it in.
- **Updated while it was open.** A notice at the top, with one button. It is looked for as the window opens and before each change. "Not sure" is never "replaced". Start sharing and Stop sharing are not held back: they do not use this copy's helper, and stopping is a safety action.
- **A permission that was not given** is said in the strip above the footer. It goes at the next edit, but never sooner than three seconds, so a screen reader can fetch it.

Nothing here updates Snowflake: installing a newer Puddle Jumper does. How long a person being helped waits when sharing stops for that was measured with the real client: 9 to 13 seconds, with nothing lost (`tests/snowflake-handover`).

### 11.3 Connections

The numbers besides today's, out of the main window's way. 420 wide, as tall as what it holds up to 662, then the page scrolls. From the top: the tiles for today and the month, and that one person can connect more than once; the countries while they are counted; the last 30 days as bars; and **Past months** with **Copy past months**.

- **The days** are the library's `DayChart`: connections and data in two rows, never two scales on one. Today is an outline, as it is still counting, and counts who is connected now, as its figure does. A connection counts on the day it ends. A day the sharing program has no entry for says "nothing counted", never why.
- **Countries** are counted for as long as the sharing program runs, which a stop does not end, so the sentence says "Recent connections" and no more of when.
- **Another account** sees the two tiles, and the footer says they are updated every hour. It gets no days, no past months and no word about them. With sharing on and no numbers written down the window says "Numbers are not shown on this Windows account."
- Each look the main window makes brings it up to date while it is open. When sharing stops answering it says "No numbers to show just now." and keeps nothing old on show. Its footer says when the numbers were looked at.
- Close, Enter and Esc close it. Its place is remembered like About's.

### 11.4 Progress

Working: the step in one sentence and a bar, with no buttons. Done or failed: a statement that names the job ("Settings are saved", "Settings were not saved"), the reason, and Close.

A reason of 13 words or fewer is shown whole, such as "The changes were undone. Press the same button to try again." A longer one is a short line that says whether anything was changed and what to do next, with the whole reason behind Learn more. When the helper offers a fix, its button is the main one. When another program answered Windows' permission step, the line keeps that cause on show, so a security event never looks like an ordinary refusal.

There is no Details button. The log file (About, Save a log file) holds what the helper did and which check refused, in words from a closed list, so it can never hold a folder, an account or a computer's name.

### 11.5 About

The banner, one sentence, then two groups. The first is what opens and closes: **Is it safe for me?**, **What's new** and **Licence and legal**. The second is getting help, a pair of buttons with one line under them that says that nothing is sent by itself and that reports are public. What a press came to stands in that line's place and is scrolled into view. The buttons are **Check for a newer version**, **Save a log file**, **Report a problem** and **Close**. Closed, all of it fits a 1366x768 screen with no scroll bar (`AboutDesignedSizeTests`). With something open there is one, and the banner's colour goes on behind it to the window's edge.

- **Is it safe for me?** has the seven questions a beginner asks before sharing. The README has the same answers, word for word. It is in About because that is the one window a person can open both before the first start and after.
- **Links and buttons.** Every way out of a part that opens is a link (`Brand.Style.Button.Link`): the FAQ, all changes, the licence, the source, other software.
- **No legal advice.** The answer about the law points to the Tor Project's copy of the EFF's FAQ and says what it covers.
- **What's new** has the first four lines the changelog lists as added in the running version, and **All changes**, a link to the whole changelog. It is not there when nothing was added.
- **Licence and legal** has the links **Licence**, **Source code** and **Other software**, then the copyright and no-warranty line, that Puddle Jumper uses Snowflake and is not made or endorsed by the Tor Project, and the trademark line. Here, and where its program is missing or blocked, are the only places the app names Snowflake, apart from the changelog's own lines (`PjVocabularyTests`).
- **Check for a newer version** asks even when the timed check is off, since the person asked. When it finds one, **Update to** and the version takes its place as the window's one blue button, and Close is a plain one. Enter closes unless the keyboard is on another button. A press starts the update, About stays open and says each step under the button, with **Cancel** while it downloads. An update that turns out to be no longer needed ends in the check's own answer. A copy that cannot update itself has **Get newer version** in its place, which opens the download page. When it could not check it says so and offers that page. When the app was updated while it was open, it says so with **Open the new version**, then the blue one. A page that does not open is answered with its address.

### 11.6 Questions

A question, one line saying what happens, Learn more where there is more, and two buttons that say what they do, never Yes and No. Where something is lost, the safe one is the main button. Escape always presses the one that keeps things as they are.

- A question is heard once as it opens, with its line. The keyboard starts on a button, and the buttons do not repeat the question.
- What is deleted and who is moved is on the line, true of the moment: Remove Puddle Jumper says that people move only while it is helping.
- Asked from Save with logs turned off, both answers save the rest, and the line and the keep button's hint say so.
- Only a lower number of people at once is asked about. A higher one disconnects nobody.
- The warnings about Tor are shown whole.
- While a question is up, the window under it is switched off for a screen reader and voice control too (`ModalOwner`): Windows does that only for the mouse and keyboard.

### 11.7 Tray menu, tooltip and notifications

The menu begins with the state, as text. Then come **Open Puddle Jumper**, the one action the status offers, **Connections** once there is something to count, **Settings**, **About Puddle Jumper** and **Close Puddle Jumper**. While sharing is on, the close says that sharing stays on.

- The icon's words are "Puddle Jumper - " and the headline, and no more: one state. While nothing is known they say "Checking", and the icon has no badge, since a ring would say paused.
- While the pointer rests on the icon a card shows the state and today's connections and data, with the hour they go up to on another account. It stands in the place of Windows' own note, takes no keyboard and holds nothing to press. The window says the same, so the keyboard does not open it.
- **Start sharing** wears Windows' shield where Windows asks for permission, as the window's button does.
- Enter and Space on the icon open the window, on Windows 10 too.
- While nothing answers, the tray asks Windows about the service every 30 seconds at most. Once Windows says it is stopped it asks no more, except where this account may not see the numbers.
- A start that has something to put right shows the window first: Windows' question belongs over it.
- An open menu is never swapped for a new one. It is restyled where it stands when Windows' look changes.
- The icon is added with no tooltip and given its words straight after. Windows builds the name a screen reader says from both, so one added with words was heard with the old words and the new.
- **Stop sharing** is followed by one notification, "Stopped until this PC restarts.", only while an earlier sharing program is in use.
- A notification has no title: Windows already shows the app's name.

### 11.8 Installer text pages

None since 0.9.0: the setup window (11.10) replaced them.

### 11.9 Windows on the screen

One rule, in `ScreenFollower`, decides how a window sits on its screen. It uses the usable area of the screen the window is on, in this order:

1. **Size.** Worked out from the size the window was designed at and the text size, and held to 92% of the area.
2. **Limit.** The largest size is the area, and never below the window's own smallest.
3. **Place.** A window partly outside the area is moved just far enough that all of it is in view.

Nothing is resized or moved while the person drags the window or while it is minimised. A size the person chose is kept, also when the window goes to a screen at another scale.

A scroll area is a keyboard stop only when there is something to scroll to. A Learn more that opens near the foot is scrolled into view once, and its header stays in sight while it has the keyboard.

### 11.10 Setup window

The family's setup window, sgc-shared's `Sgc.Setup`, with Puddle Jumper's name, mark, craft and words. `PjSetupWordingTests` counts every page.

- **Install** shows what a person needs before installing: what it is for, that the people who connect see this PC's address and cannot reach its files, and that nothing is shared until Start sharing is pressed.
- **Nothing is there to accept.** The GPL need not be accepted to use the app (section 9). A link opens the licence and one the privacy policy.
- **What is said of sharing** is looked at again as a page opens: people can start and stop it while setup is open. The last page says when sharing is not ready or did not start, and what to press. After a removal it names any sharing files still on the PC, and the window stays open to be read, also when the app started the removal.
- **A page says that nothing was changed** only when no job began. Any other says what is still on the PC, or what may be gone.
- **Options** is a small closed link on a first install: Check for new versions and Open Puddle Jumper when I sign in to Windows, both ticked, and Add a desktop shortcut, not ticked. An update or a repair keeps every choice.
- **A choice is saved** only after the install worked, and only for the person signed in. A setup that runs as another account starts the installed app as that person to save it. Where it cannot tell who is signed in, Options is not shown. A silent install reads and saves nothing.

## 12. The title bar

`WindowBar.Give` gives every window the family's title bar, the same on Windows 10 and 11: the app's mark, the window's name, then the buttons. It has the colour of what is under it, and Windows' own colours in high contrast (`DESIGN_SYSTEM.md`, section 5).

## 13. The gallery and the tests

`DesignGalleryTests` and `RealAboutProgressTests` draw the real windows in light, dark and high contrast into `docs/design/`, with made-up data. Set `PJ_DESIGN_OUT` to a folder to write the pictures: 100%, and 150% beside it for the audit. Without it the tests only check that everything draws. The drawn stand-ins in `tests/PuddleJumper.App.Tests/Design` are the tests' own and are never shipped or published.

## 14. Decisions

- Windows' Fluent theme is the base. Every control that matters is restyled. No package, download or font is added.
- Light and dark both follow Windows, the band too.
- The sharing program's version is not in the main window: it meant nothing to a person. About shows the app's own.
- Not proposed: QR codes, a speed test.
