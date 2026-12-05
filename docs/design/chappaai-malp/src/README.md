# Chappa'ai and MALP layout mock-ups: sources

The pictures in `../png/` are drawn from these files (sgc-labs/Chappaai#162). Nothing here is shipped or run by the apps. Plain Node (26), no packages; Microsoft Edge draws the pages.

## Run

From this folder:

```
node gen.mjs            # writes every sheet as html/<name>.html
node render.mjs         # draws every html/*.html to ../png/<name>.png
node gen.mjs MA-dark    # only the sheets whose name holds the text
node render.mjs MA-dark
```

`render.mjs` starts Edge headless, below normal priority, on loopback only (`--remote-debugging-port=0`, the port read from `DevToolsActivePort`), with a throwaway profile in `.edge-profile/` that it deletes when it is done. It talks to Edge over Node's own WebSocket, sets a device scale of 1, loads each page, waits for the fonts, and captures exactly the sheet. The 100% sheets are drawn first, so each 225% caption can give the screen's size at 100% too. It prints each picture's size in pixels and kilobytes and, for every screen, its size and the words on show, how far a scrolling body runs below the fold, and, loudly, any line of text the fold runs through ("CUT BY THE FOLD", which should never print), and writes the same to `html/render-report.json`.

## Files

| File | What it is |
|---|---|
| `kit.css` | The design language as CSS: the `Brand.*` colour tokens as custom properties per theme (`.theme-dark`, `.theme-light`, `.theme-hc`, the last the "High contrast black" stand-in), the type sizes, and every component's look. `--ts` (1 or 2.25) multiplies every text size, line height and width that holds text; `--grow` (1.625 at 225%) is how much a window grows (`TextScale.GrowthFor`); `--zl` holds the emblem to 1.5 times. |
| `kit.mjs` | The components as functions returning HTML: window frame (Windows 11 title bar, or none for the widget; `widen` adds width at 225% text where a row needs it; `fixed` holds a capped window at the work area's height in every state, the room to spare falling under the last tile), band, band strip, hairline, state shapes, emblem, hero and flat hero, figures with key bars, graph (one shared scale, or mirrored with a labelled zero line, In or Down above it and Out or Up below, with one scale for both halves (Chappa'ai) or one each (MALP); scale labels in a right gutter; "Last minute" under the plot; flat lines at zero drawn just above and below it so both show; words in the plot for the first run, with no scale, no grid and no "Last minute", its room kept), stat tile and small tile, card, buttons (with the shield), footer bar, quality segments (three, one per verdict the app gives) and the allowance or data cap meter (one solid colour, WindowText in high contrast, Warning at 80% or more), context menu (an icon column holding the tick, the shield or the status row's shape, so every item's words start at one x; its status row a header that cannot be pressed: the state's shape, muted words, GrayText in high contrast), hover card, Windows' tooltip and taskbar, Settings rows (switch, number box, text box, drop-down, info glyph, section heading, a closed disclosure; every control in one control column, `--ctlw`, so it starts at one x), the scrolling body of a status window capped at the work area (`scroller`; the page script shows its scroll bar and says so in the caption; `whole` ends the visible body on a whole card, a card that would cross the fold starting below it), and the sheet itself with its captions and an optional note under the title. The page script it adds draws a too-wide figure smaller (as `FigureFit` does), measures each screen for its caption, counts its words and finds any line of text the fold cuts. |
| `chappaai.mjs` | Chappa'ai's copy and sample data (the cap's nearly-reached and reached cells late in December), options M-A, M-B and M-C (twelve screens each: working, smallest, first run, two warnings (an update; not reachable), stopped, paused by the person, paused on a metered network, working with a monthly data cap, waiting to start and nearly reached under the cap, and the cap reached), and the shared sheet (tray, the ten menus, tooltip, two hover cards, Settings). M-B lays its hero flat at 225% text and is the work area's height in every state there; M-C's right column, with the graph, takes the larger share of the width. The relay graph is mirrored, as MALP's. |
| `malp.mjs` | MALP's copy and sample data, options P-A, P-B and P-C (ten screens each: working, smallest, first run, three warnings (Wi-Fi, Ethernet, the provider), no internet, quality checks off, the allowance nearly used and over it), the mirrored graph (down above the zero line, up below, each with its own scale, labelled "60 down" and "12 up"), and the shared sheet. P-B is the work area's height in every state at 225% text, as M-B. At 225% text P-C puts its four figures (Today, Allowance, Down, Up) in one card under the quality card and the graph in its own card after it, and ends the visible body on a whole card. |
| `pair.mjs` | The pair sheet: M-A beside P-A (working, smallest, first run, stopped, warning), M-B beside P-B and M-C beside P-C (working), snapped at the top and the side edge, each window at its own height; the caption says each window's size. Drawn at 100% and 225% text. |
| `gen.mjs` | Writes each module's sheets (Chappa'ai, MALP, the pair) in dark, light and high contrast at 100% and 225% text; a sheet with `scales` is written only at those (none has one now). |
| `render.mjs` | Draws the sheets to PNG with headless Edge (see above). |
| `html/` | The generated pages (open one in a browser to inspect it). |

PNG names: `<app>-<option>-<theme>-<text>.png`, `<app>-shared-<theme>-<text>.png` and `pair-<theme>-<text>.png`, with theme `dark`, `light` or `hc` and text `100` or `225`.
