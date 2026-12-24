# Puddle Jumper's mark: Out of the Ring

Puddle Jumper runs a Snowflake proxy: a small, short-lived hop that carries people on censored networks through to Tor. The mark is that trip seen from outside. A ring lies at an angle in the bottom left of a dark tile, its surface flat and still, and a small winged craft has just come out of it, heading for the top right.

The name nods to a small ship from a science-fiction series. The craft is not that ship, and nothing of the series' artwork, glyphs or props is used: this one is seen from above, with a pointed nose, a canopy, two short swept wings and an engine glow.

## What to keep when changing it

- **The bottom right corner stays empty.** The tray's health badge sits there and covers no pixel of the mark.
- **It never looks like its sisters,** at 16 px either. Chappa'ai's mark is two round rings and a span, MALP's a solid wedge, a zigzag and a square probe. The three share the tile, the rim, the stars, the palette and the diagonal.
- **The ring is one flat blue,** in every form. One colour holds better at tray size than a wall that changes along its length. The surface is the same blue at 28%, with no ripples, so it does not read as water.
- **Orange is only the engine glow.** The craft is the brightest thing in the mark.
- **Nothing joins ring and craft.** A trail between them would read like Chappa'ai's span.
- **The craft never covers the ring's near half.** It is clipped to the far side of the ring's plane, so this holds if it is ever moved back. The near arc is not drawn a second time over it: that would double the alpha of its smooth edges.
- **32 px and below are drawn by hand,** pixel by pixel, not scaled down. The craft is blunter there, so that it keeps the outline of a craft and not of a thin arrow; at 16 it is slimmer with longer wings, because the stout one read as a pin. 48 is the vector drawing with a heavier ring. 40, and 64 and up, use `mark.svg`.
- **In one colour** (high contrast) the surface and the glow are left out, the ring is thinner and set further back, and the canopy is cut out.

| Part | Colour |
|---|---|
| Ring | `#338CED` |
| Surface | the same at 28%, which is `#24405E` on the tile |
| Craft | `#F2F4F6` |
| Leading edges, nozzle | `#6B737C` |
| Canopy | `#24405E` |
| Engine glow | `#E76624` |
| Tile, its rim, stars | `#1E2227`, `#2B3037`, `#A3A9AF` |

The tray's own colours and rules are in [`tray-spec.md`](tray-spec.md).

## Files

| File | What it is |
|---|---|
| `mark.svg`, `mark-48.svg`, `mark-32.svg` | the app icon |
| `mark-16.svg`, `-20`, `-24` | the tray marks for a dark taskbar, with no tile. `-light` is for a light taskbar, `-tile` for the `.ico` |
| `mark-mono.svg`, `mark-mono-16.svg`, `-20`, `-24` | one colour, for high contrast |
| `src\map-*.txt` | the pixel maps. The app carries these |
| `lockup*.svg` | the mark with the name, on dark and `-light`. `-text` has live text, `-animated` moves (still when reduced motion is asked for) |
| `png\`, `PuddleJumper.ico` | the icon at each size |
| `preview.png`, `preview.html` | everything on one page. The page also loads the sister apps' marks, which are not in this repository |
| `installer\` | pictures for the pages of the first MSI. Nothing uses them since the setup window replaced those pages |

## Rebuild order

1. `build-vectors.ps1`: `mark.svg`, `mark-48.svg` and `mark-mono.svg`.
2. `build-maps.ps1`: the maps and every pixel SVG. It prints the checks: the badge covers nothing, the gap between ring and craft, and that each pixel of the craft touches another along an edge.
3. `build-lockups.ps1`, then `build-animated.ps1`.
4. `render-pngs.ps1`: the PNGs, with headless Edge.
5. `PuddleJumper.ico` from the PNGs, with 16, 20, 24, 32, 40, 48, 64, 128 and 256. The script that packs it is not in this repository; any tool that keeps each picture as it is will do.
6. `shot.ps1 preview.html preview.png 1272 3600`, with absolute paths.

Headless Edge keeps a profile in `.edge\`. Delete it afterwards.
