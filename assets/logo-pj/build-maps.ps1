# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Writes every hand-hinted pixel map in src\ and turns each into a crisp SVG (pixelmap-to-svg.ps1).
#   tray dark   B the ring's wall (#338CED), U its surface (translucent blue), W the craft (#F2F4F6), L its slate
#               leading edges (#6B737C), C its dark canopy (#24405E), E its engine glow (#E76624; its own letter so the
#               checks below can tell craft from ring) -> mark-N.svg
#   tray light  same pixels, W -> D (#2B3037) and C -> B (blue: #24405E would vanish on the dark body) -> mark-N-light.svg
#   tray mono   ring and craft -> # (currentColor), drawn by hand below ($mono); the surface is left out -> mark-mono-N.svg
#   .ico entry  on a dark tile K, U -> N (the surface laid over the tile), corners cut, faint stars -> mark-N-tile.svg (16, 20, 24), mark-32.svg
#
# The drawings below are drawn by hand, pixel by pixel; they are not downscales of mark.svg.
#   ring   a ring seen at an angle: a slanted oval whose long axis runs top-left to bottom-right, as mark.svg's, with both
#          ends rounded alike, its wall one blue all round (one colour holds better at tray size); inside it, the
#          surface. Below 32 it is a little rounder than mark.svg's (2.2 : 1 would leave a one-pixel slot inside), and
#          its right side is held back from the health dot's corner.
#   craft  mark.svg's small winged craft heading for the top-right, on the same diagonal, drawn blunter and wider so
#          that at tray size it keeps the outline of a craft rather than of a thin arrow: a rounded nose with its corner
#          pixel left out, so it ends in a short flat edge and never in a single-pixel point; a body five pixels wide
#          across the diagonal from the nose back past the canopy and three wide at the tail; the dark canopy, a slit on
#          the diagonal set into the body behind the nose (two pixels at 20, three at 24); two stubby swept wings
#          behind the canopy, one running left and one running down, each a slate leading edge with light behind it
#          (two by two at 20, three by two at 24), each wing's end standing clear of the tail with a notch behind it,
#          so that it reads as a wing and not as shading on the body; and one orange pixel of engine glow at the tail,
#          on the diagonal. At 16 that stout outline reads as a pin at real size, so the same ship is drawn slimmer: a
#          two-pixel nose, a two-by-two canopy, long wings swept back from behind it and standing clear of the tail, one
#          slate pixel on each leading edge, and the glow in the notch between the wings; it sits three pixels in from
#          the right edge, so the .ico tile's rim stays whole. At 32 (200%) the body is seven wide with a seven pixel
#          canopy, the glow is three pixels, and the nose ends in one. Each is mirror-symmetric about the diagonal. Every pixel
#          of the craft touches another along an edge (Test-Joins below), and Test-Gap below prints the empty space
#          between the craft and the ring. Test-Cut prints every pixel the health badge's disc would cover: none, or a
#          drawing is wrong (the app's test holds the same line).
param([string]$Dir = $PSScriptRoot)
. (Join-Path $Dir 'gen-lib.ps1')
$src = Join-Path $Dir 'src'; New-Item -ItemType Directory -Force $src | Out-Null
$conv = Join-Path $Dir 'pixelmap-to-svg.ps1'

# ---- tray drawings (no tile, edge to edge) ----
$tray = @{
16 = Read-Map @'
|..........WW....|
|.........WWWW...|
|........WCCWW...|
|.......WWCCW....|
|.....LWWWWW.....|
|...WWWWWWW......|
|......EWW.......|
|.......WL.......|
|.......W........|
|.BB....W........|
|BUBB............|
|BUUBB...........|
|BBUUB...........|
|.BUUUB..........|
|.BBUUB..........|
|..BBB...........|
'@
20 = Read-Map @'
|....................|
|..............WW....|
|.............WWWW...|
|............WWCWW...|
|.........LLWWCWW....|
|.........WWWWWW.....|
|..........WWWW......|
|.........WWWWL......|
|.........EW.WL......|
|....................|
|BUUBB...............|
|BUUUBB..............|
|BBUUUBB.............|
|.BUUUUBB............|
|.BBUUUUB............|
|..BUUUUBB...........|
|..BBUUUBB...........|
|....BUUBB...........|
|.....BBB............|
|....................|
'@
24 = Read-Map @'
|........................|
|..................WW....|
|.................WWWW...|
|................WWCWW...|
|...............WWCWW....|
|...........LLLWWCWW.....|
|...........WWWWWWW......|
|.............WWWW.......|
|............WWWWL.......|
|............EW.WL.......|
|...............WL.......|
|........................|
|BUUUBB..................|
|BUUUUBB.................|
|BBUUUUBB................|
|.BUUUUUBB...............|
|.BUUUUUUBB..............|
|.BBUUUUUUB..............|
|..BBUUUUUB..............|
|...BBUUUUBB.............|
|....BBUUUUB.............|
|.....BBUUUB.............|
|......BBBB..............|
|........................|
'@
32 = Read-Map @'
|................................|
|................................|
|........................WWW.....|
|......................WWWWW.....|
|.....................WWWWWW.....|
|....................WWCCWW......|
|..............LLLLWWWCCCWW......|
|..............WWWWWWWCCWW.......|
|................WWWWWWWW........|
|.................WWWWWW.........|
|................WWWWWWW.........|
|...............WWWWWWWL.........|
|...............EWWW.WWL.........|
|...............EEW...WL.........|
|.....................WL.........|
|................................|
|................................|
|.BBBB...........................|
|BBBBBBB.........................|
|BBUUUBBB........................|
|BBUUUUBBB.......................|
|BBUUUUUBBB......................|
|.BBUUUUUBBB.....................|
|.BBBUUUUUBBB....................|
|..BBBUUUUUBBB...................|
|...BBBUUUUUBB...................|
|....BBBUUUUUBB..................|
|.....BBBUUUUBB..................|
|......BBBUUUBB..................|
|.......BBBBBBB..................|
|.........BBBB...................|
|................................|
'@
}
# ---- .ico drawings (on the tile) ----
# 16 is the tray drawing on a full-bleed tile with the corner pixels cut (no room for a margin). 20 and 24 keep a 1 px
# margin with rounded corners: the drawing moves one pixel right, and nothing reaches the margin. Stars are single
# faint pixels where the large mark has its stars, as many as Chappa'ai's and MALP's (none, one, three), and none of them
# near the ring or the craft.
$tileArt = @{
  16 = @{ dx = 0; dy = 0; lo = 0; hi = 15; cut = @(1);    stars = @() }
  20 = @{ dx = 1; dy = 0; lo = 1; hi = 18; cut = @(2, 1); stars = @(, @(4, 5, 'L')) }
  24 = @{ dx = 1; dy = 0; lo = 1; hi = 22; cut = @(2, 1); stars = @(@(5, 5, 'S'), @(10, 2, 'L'), @(21, 13, 'L')) }
}
# The mono form, drawn by hand: the ring and the craft in one colour, the surface left out. The craft is its tray
# drawing's outline with the glow left out, so nothing trails behind it, and the canopy cut out, so the body reads as a
# craft with a canopy rather than as a plain solid shape. At 16 each wing is a pixel shorter, so the gap stays three,
# and only the canopy's two pixels on the diagonal are cut out, so the nose stays joined to the body. The ring is its
# own drawing, not the tray ring's outline: a thin flat oval (a one-pixel wall stepping edge to edge, a one- or
# two-pixel slot inside), smaller than the tray ring
# and set further into the bottom-left corner, so a clearly wider gap lies between ring and craft than in the tray
# drawing. Test-Joins below checks that each is one piece joined along its edges.
$mono = @{
16 = Read-Map @'
|..........##....|
|.........####...|
|........##.##...|
|.......##.##....|
|.....######.....|
|....######......|
|.......##.......|
|.......##.......|
|.......#........|
|................|
|###.............|
|#.##............|
|#..##...........|
|##..##..........|
|.##..#..........|
|..####..........|
'@
20 = Read-Map @'
|....................|
|..............##....|
|.............####...|
|............##.##...|
|.........####.##....|
|.........######.....|
|..........####......|
|.........#####......|
|..........#.##......|
|....................|
|....................|
|....................|
|###.................|
|#.##................|
|#..##...............|
|##..##..............|
|.##..##.............|
|..##..#.............|
|...####.............|
|....................|
'@
24 = Read-Map @'
|........................|
|..................##....|
|.................####...|
|................##.##...|
|...............##.##....|
|...........#####.##.....|
|...........#######......|
|.............####.......|
|............#####.......|
|.............#.##.......|
|...............##.......|
|........................|
|........................|
|........................|
|###.....................|
|#.##....................|
|#..##...................|
|##..##..................|
|.##..##.................|
|..##..##................|
|...##..#................|
|....##.#................|
|.....###................|
|........................|
'@
32 = Read-Map @'
|................................|
|................................|
|........................###.....|
|......................#####.....|
|.....................######.....|
|....................##..##......|
|..............#######...##......|
|..............#######..##.......|
|................########........|
|.................######.........|
|................#######.........|
|...............########.........|
|................###.###.........|
|.................#...##.........|
|.....................##.........|
|................................|
|................................|
|................................|
|................................|
|####............................|
|#..##...........................|
|#...##..........................|
|##...##.........................|
|.##...##........................|
|..##...##.......................|
|...##...##......................|
|....##...##.....................|
|.....##...#.....................|
|......##..#.....................|
|.......####.....................|
|................................|
|................................|
'@
}

foreach ($n in 16, 20, 24, 32) {
    $g = $tray[$n]
    Save $g (Join-Path $src "map-$n.txt")
    Save (Swap $g @{ W = 'D'; C = 'B' }) (Join-Path $src "map-$n-light.txt")
    Save $mono[$n] (Join-Path $src "map-mono-$n.txt")
    if ($n -eq 32) { Test-Cut $g 'map-32'; Test-Gap $g 'map-32'; Test-Joins $g 'map-32'; Test-Joins $mono[32] 'map-mono-32'; Test-MonoGap $mono[32] 'map-mono-32'; continue }   # its .ico entry is drawn below
    $t = $tileArt[$n]; $tg = Swap (Move-Onto $g 'K' $t.dx $t.dy $t.lo $t.hi) @{ U = 'N' }
    Cut $tg $t.cut; foreach ($s in $t.stars) { $tg[$s[1]][$s[0]] = [char]$s[2] }
    Save $tg (Join-Path $src "map-$n-tile.txt")
    Test-Cut $g "map-$n"
    Test-Gap $g "map-$n"
    Test-Joins $g "map-$n"
    Test-Joins $mono[$n] "map-mono-$n"
    Test-MonoGap $mono[$n] "map-mono-$n"
    & $conv (Join-Path $src "map-$n.txt") (Join-Path $Dir "mark-$n.svg") "$n px tray mark for a dark taskbar: a slanted blue ring with its translucent surface, and a small winged craft (light, dark canopy, slate leading edges, orange engine glow) out of it, heading for the top-right. Bottom-right kept for the health dot. Not for the .ico (mark-$n-tile.svg)."
    & $conv (Join-Path $src "map-$n-light.txt") (Join-Path $Dir "mark-$n-light.svg") "$n px tray mark for a light taskbar: same pixels, the craft #2B3037 with a blue canopy."
    & $conv (Join-Path $src "map-mono-$n.txt") (Join-Path $Dir "mark-mono-$n.svg") "$n px single colour (currentColor) for high contrast: a thin flat ring and the craft of mark-$n.svg in one colour (canopy cut out, no glow); the surface is left out."
    & $conv (Join-Path $src "map-$n-tile.txt") (Join-Path $Dir "mark-$n-tile.svg") "$n px .ico entry on a #1E2227 tile, so it reads on light and dark surfaces alike."
}

# ---- 32 px .ico entry, drawn by hand on the rounded tile (2..30, radius 6.5) with a #2B3037 rim, as MALP's 32 ----
# The ring is mark.svg's (long axis top-left to bottom-right, about 2.2 : 1), one blue all round. The craft keeps
# mark.svg's parts: a pointed nose, a four pixel canopy set back from it, swept wings running straight left and straight
# down with slate leading edges, a square tail and a two pixel engine glow, with three clear pixels between it and the
# ring. Four faint stars, each at least two pixels from the rim, the ring and the craft.
$g32 = Read-Map @'
|................................|
|................................|
|......DDDDDDDDDDDDDDDDDDDD......|
|....DDKKKKKKKKKKKKKKKKKKKKDD....|
|...DKKKKKKKKKKKKKKKKKKKKKKKKD...|
|...DKKKKKKKLKKKKKKKKKKKKKWKKD...|
|..DKKKKKKKKKKKKKKKKKKKKWWWKKKD..|
|..DKKKKKSKKKKKKKKKKKKKWCCWKKKD..|
|..DKKKKKKKKKKKKKKKKKKWCCWKKKKD..|
|..DKKKKKKKKKKKKLLLLLWWWWKKKKKD..|
|..DKKKKKKKKKKKKWWWWWWWWKKKKKKD..|
|..DKKKKKKKKKKKKKWWWWWWLKKKKKKD..|
|..DKKKKKKKKKKKKKKWWWWWLKKKKKKD..|
|..DKKKKKKKKKKKKKWWWWWWLKKKKKKD..|
|..DKKBBBBKKKKKKKEEKKWWLKKKKKKD..|
|..DKBBNNNBBKKKKKKKKKKWLKKKKKKD..|
|..DKBBNNNBBBKKKKKKKKKKKKKKLKKD..|
|..DKBBNNNNNBBKKKKKKKKKKKKKKKKD..|
|..DKKBBNNNNNBBKKKKKKKKKKKKKKKD..|
|..DKKBBNNNNNNBBKKKKKKKKKKKKKKD..|
|..DKKKBBNNNNNBBKKKKKKKKKKKKKKD..|
|..DKKKKBBNNNNNBBKKKKKKKKKKKKKD..|
|..DKKKKKBBNNNNBBKKKKKKKKKKKKKD..|
|..DKKKKKKBBBNNNBKKKKKKKKKKKKKD..|
|..DKKKKKKKBBBBBBKKKKKKKKKKKKKD..|
|..DKKKKKKKKKBBBKKKKKKKKKKKKKKD..|
|...DKKKKKKKKKKKKKKSKKKKKKKKKD...|
|...DKKKKKKKKKKKKKKKKKKKKKKKKD...|
|....DDKKKKKKKKKKKKKKKKKKKKDD....|
|......DDDDDDDDDDDDDDDDDDDD......|
|................................|
|................................|
'@
Save $g32 (Join-Path $src 'map-32-tile.txt')
Test-Gap (Swap $g32 @{ D = 'K'; S = 'K' }) 'map-32-tile'
& $conv (Join-Path $src 'map-32-tile.txt') (Join-Path $Dir 'mark-32.svg') '32 px .ico entry, drawn by hand: rounded tile with a #2B3037 rim, the slanted blue ring with its surface laid over the tile, and the small winged craft (light, dark canopy, slate leading edges, orange engine glow), heading for the top-right; four faint stars.'
