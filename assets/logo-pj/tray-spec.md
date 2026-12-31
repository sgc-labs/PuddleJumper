# Puddle Jumper's tray mark

The mark without its tile or stars: the slanted ring in the bottom left, and the craft out of it toward the top right. The app draws it from the pixel maps in `src\` (`src\PuddleJumper.App\TrayIconImage.cs`), and the shared library's `TrayIconPainter` adds the health badge. The `.ico` is not used for the tray.

## Colours

| Part, and its letter in the maps | Dark taskbar | Light taskbar | Contrast on `#202020` / `#F3F3F3` |
|---|---|---|---|
| Ring `B` | `#338CED` | same | 4.7 / 3.1 |
| Surface `U` | the blue at 28% | same | 1.5 / 1.4: a tint, not a shape |
| Craft `W`, `D` | `#F2F4F6` | `#2B3037` | 14.8 / 12.0 |
| Leading edges `L` | `#6B737C` | same | 3.4 / 4.3 |
| Canopy `C`, `B` | `#24405E` | `#338CED` | on the craft: 9.7 / 3.9 |
| Engine glow `E` | `#E76624` | same | 4.9 / 2.99 |

- On a light taskbar the dark craft carries recognition: the blue is close to the 3 to 1 that a shape needs. The glow is just under it, and is one pixel that nobody has to read alone.
- The canopy turns blue there because the dark glass would be 1.25 to 1 on the dark craft.
- A craft drawn for one taskbar vanishes on the other (1.2 and 1.0 to 1). Windows says which it is in `SystemUsesLightTheme`; without that value the dark one is used.
- **High contrast** uses the `map-mono-*` maps, where `#` is Windows' own text colour.

## Sizes

- 16, 20, 24 and 32 px have a map each. Any other size takes the largest map that divides it evenly, or else the nearest. At a whole multiple each map pixel becomes a square; between (28 at 175%, 36 at 225%) each pixel takes the share of each map pixel it covers, so the ring stays round (sgc-labs/sgc-shared#16).
- The craft is mirror-symmetric about the diagonal, and its nose ends in an edge two pixels across; at 32 it ends in one pixel.
- Two clear pixels lie between ring and craft at 16, three at 20, four at 24 and six at 32. In one colour it is three, five, seven and nine, because no colour tells the two apart.

## The badge

A white disc, and on it a shape for the state: a circle, a ring, a triangle or a diamond (DESIGN_SYSTEM.md, section 8). While the app is still checking there is no state to show, and no badge.

The disc covers no pixel of the mark at any size. `TheBadgeNeverTouchesAPixelOfTheMarkAtAnySize` checks this on the maps the app carries, and `build-maps.ps1` when they are made. The tightest place is the lower wing's tip at 16 px, 0.07 px away.
