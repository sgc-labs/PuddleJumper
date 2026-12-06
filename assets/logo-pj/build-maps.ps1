# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Writes every hand-hinted pixel map in src\ and turns each into a crisp SVG (pixelmap-to-svg.ps1).
#   tray dark   B/P/O the ring's wall (blue, the mid mauve, orange), U its surface (translucent blue), W the craft
#               (#F2F4F6), L its slate leading edges (#6B737C), C its dark canopy (#24405E), E its engine glow
#               (#E76624, the ring's orange; its own letter so the checks below can tell craft from ring) -> mark-N.svg
#   tray light  same pixels, W -> D (#2B3037) and C -> B (blue: #24405E would vanish on the dark body) -> mark-N-light.svg
#   tray mono   ring and craft -> # (currentColor), drawn by hand below ($mono); the surface is left out -> mark-mono-N.svg
#   .ico entry  on a dark tile K, U -> N (the surface laid over the tile), corners cut, faint stars -> mark-N-tile.svg (16, 20, 24), mark-32.svg
#
# The drawings below are drawn by hand, pixel by pixel; they are not downscales of mark.svg.
#   ring   a ring seen at an angle: a slanted oval whose long axis runs top-left to bottom-right, as mark.svg's, with both
#          ends rounded alike. Its wall is blue on the left, mauve where it turns (top and bottom), orange on the right, as
#          the large ring's gradient runs left to right; inside it, the surface. Below 32 it is a little rounder than
#          mark.svg's (2.2 : 1 would leave a one-pixel slot inside), and its right side is held back from the health dot's corner.
#   craft  mark.svg's small winged craft heading for the top-right, drawn stubbier than the large one and
#          mirror-symmetric about its line of travel (the diagonal), so that it reads as a craft and never as an animal
#          in profile: a short nose; a dark canopy, a two pixel slit on the diagonal just behind the nose and ahead of the
#          wing roots, with light on every side of it; a slim body; two wings at mid-body that run straight left and
#          straight down (the large craft's 45 degree sweep, on the diagonal), each a slate leading edge (the left wing's
#          top row, the lower wing's right column) with light behind it at the root, their tips well ahead of the glow;
#          and a tail that runs on behind the wings to one orange pixel of engine glow. At 16 the canopy is one pixel, so
#          that nose and canopy stand two light pixels clear of both wings; the tail ends on the diagonal as a one pixel
#          wide stub (its last light pixel, on the left wing's side, is the one break in the mirror); and the lower wing
#          stops level with the glow, so nothing hangs below the craft. Every pixel of the craft touches
#          another along an edge (Test-Joins below). At least four pixels of empty space lie between the craft and the
#          ring (Test-Gap below prints them).
# Every pixel the health dot's cut-out would touch is left empty at 16, 20 and 24 (Test-Cut below proves it).
param([string]$Dir = $PSScriptRoot)
. (Join-Path $Dir 'gen-lib.ps1')
$src = Join-Path $Dir 'src'; New-Item -ItemType Directory -Force $src | Out-Null
$conv = Join-Path $Dir 'pixelmap-to-svg.ps1'

# ---- tray drawings (no tile, edge to edge) ----
$tray = @{
16 = Read-Map @'
|.............WW.|
|............WCW.|
|.........LLWWW..|
|..........WWW...|
|.........WWWL...|
|.........E..L...|
|................|
|................|
|.BBP............|
|BUUPO...........|
|BUUUOO..........|
|BBUUUO..........|
|.BUUUUO.........|
|.BBUUUO.........|
|..BPUUO.........|
|...POO..........|
'@
20 = Read-Map @'
|....................|
|...............WW...|
|.........LLLLLWCW...|
|...........WWWCW....|
|............WWWL....|
|...........WWWWL....|
|..........WWW.WL....|
|..........EW...L....|
|...............L....|
|.BBB................|
|BUUPP...............|
|BUUUPO..............|
|BBUUUPO.............|
|.BUUUUOO............|
|.BBUUUUO............|
|..BUUUUOO...........|
|..BBUUUOO...........|
|....PUUOO...........|
|.....POO............|
|....................|
'@
24 = Read-Map @'
|........................|
|...................WW...|
|..................WCW...|
|............LLLLWWCW....|
|.............WWWWWW.....|
|..............WWWWW.....|
|..............WWWWL.....|
|.............WWWWWL.....|
|.............EW..WL.....|
|..................L.....|
|........................|
|.BBBB...................|
|BUUUBP..................|
|BUUUUPO.................|
|BBUUUUOO................|
|.BUUUUUOO...............|
|.BUUUUUUOO..............|
|.BBUUUUUUO..............|
|..BBUUUUUO..............|
|...BBUUUUOO.............|
|....BPUUUUO.............|
|.....POUUUO.............|
|......OOOO..............|
|........................|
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
# The mono form, drawn by hand: the ring and the craft in one colour, the surface left out. It is the tray drawing's
# outline with the changes Compare-Mono below lists: where the ring's wall steps only corner to corner, one pixel is
# added so the ring is one piece joined along its edges (at 20 and 24 a pixel of the surface; at 16 a pixel just outside
# the wall, which keeps its inside a clean slot); and at 16 the light pixel behind the lower wing's root is cut, so one
# pixel of empty space runs between that wing and the body. The canopy is filled, not cut: the
# outline (short nose, wings, tail) carries the craft, and a small hole in the body would read as a porthole.
$mono = @{
16 = Read-Map @'
|.............##.|
|............###.|
|.........#####..|
|..........###...|
|.........##.#...|
|.........#..#...|
|................|
|................|
|####............|
|#..##...........|
|#...##..........|
|##...##.........|
|.#....#.........|
|.##...#.........|
|..##..#.........|
|...####.........|
'@
20 = Read-Map @'
|....................|
|...............##...|
|.........########...|
|...........#####....|
|............####....|
|...........#####....|
|..........###.##....|
|..........##...#....|
|...............#....|
|.###................|
|##.##...............|
|#...##..............|
|##...##.............|
|.#....##............|
|.##....#............|
|..#....##...........|
|..###..##...........|
|....##.##...........|
|.....###............|
|....................|
'@
24 = Read-Map @'
|........................|
|...................##...|
|..................###...|
|............########....|
|.............######.....|
|..............#####.....|
|..............#####.....|
|.............######.....|
|.............##..##.....|
|..................#.....|
|........................|
|.####...................|
|##..##..................|
|#....##.................|
|##....##................|
|.#.....##...............|
|.#......##..............|
|.##......#..............|
|..##.....#..............|
|...##....##.............|
|....##....#.............|
|.....##..##.............|
|......####..............|
|........................|
'@
}

foreach ($n in 16, 20, 24) {
    $g = $tray[$n]
    Save $g (Join-Path $src "map-$n.txt")
    Save (Swap $g @{ W = 'D'; C = 'B' }) (Join-Path $src "map-$n-light.txt")
    Save $mono[$n] (Join-Path $src "map-mono-$n.txt")
    $t = $tileArt[$n]; $tg = Swap (Move-Onto $g 'K' $t.dx $t.dy $t.lo $t.hi) @{ U = 'N' }
    Cut $tg $t.cut; foreach ($s in $t.stars) { $tg[$s[1]][$s[0]] = [char]$s[2] }
    Save $tg (Join-Path $src "map-$n-tile.txt")
    Test-Cut $g "map-$n"
    Test-Gap $g "map-$n"
    Test-Joins $g "map-$n"
    Test-Joins $mono[$n] "map-mono-$n"
    Compare-Mono $g $mono[$n] "map-mono-$n"
    & $conv (Join-Path $src "map-$n.txt") (Join-Path $Dir "mark-$n.svg") "$n px tray mark for a dark taskbar: a slanted ring, blue going to orange, with its translucent surface, and a small winged craft (light, dark canopy, slate leading edges, orange engine glow) well out of it, heading for the top-right. Bottom-right kept for the health dot. Not for the .ico (mark-$n-tile.svg)."
    & $conv (Join-Path $src "map-$n-light.txt") (Join-Path $Dir "mark-$n-light.svg") "$n px tray mark for a light taskbar: same pixels, the craft #2B3037 with a blue canopy."
    & $conv (Join-Path $src "map-mono-$n.txt") (Join-Path $Dir "mark-mono-$n.svg") "$n px single colour (currentColor) for high contrast: the ring and the craft of mark-$n.svg in one colour; the surface is left out."
    & $conv (Join-Path $src "map-$n-tile.txt") (Join-Path $Dir "mark-$n-tile.svg") "$n px .ico entry on a #1E2227 tile, so it reads on light and dark surfaces alike."
}

# ---- 32 px .ico entry, drawn by hand on the rounded tile (2..30, radius 6.5) with a #2B3037 rim, as MALP's 32 ----
# The ring is mark.svg's (long axis top-left to bottom-right, about 2.2 : 1). The craft keeps mark.svg's parts: a
# pointed nose, a four pixel canopy set back from it, swept wings running straight left and straight down with slate
# leading edges, a square tail and a two pixel engine glow, with three clear pixels between it and the ring. Four
# faint stars, each at least two pixels from the rim, the ring and the craft.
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
|..DKBBNNNPPKKKKKKKKKKWLKKKKKKD..|
|..DKBBNNNPPPKKKKKKKKKKKKKKLKKD..|
|..DKBBNNNNNPPKKKKKKKKKKKKKKKKD..|
|..DKKBBNNNNNPOKKKKKKKKKKKKKKKD..|
|..DKKBBNNNNNNOOKKKKKKKKKKKKKKD..|
|..DKKKBBNNNNNOOKKKKKKKKKKKKKKD..|
|..DKKKKBBNNNNNOOKKKKKKKKKKKKKD..|
|..DKKKKKBPNNNNOOKKKKKKKKKKKKKD..|
|..DKKKKKKPPPNNNOKKKKKKKKKKKKKD..|
|..DKKKKKKKPPPOOOKKKKKKKKKKKKKD..|
|..DKKKKKKKKKPOOKKKKKKKKKKKKKKD..|
|...DKKKKKKKKKKKKKKSKKKKKKKKKD...|
|...DKKKKKKKKKKKKKKKKKKKKKKKKD...|
|....DDKKKKKKKKKKKKKKKKKKKKDD....|
|......DDDDDDDDDDDDDDDDDDDD......|
|................................|
|................................|
'@
Save $g32 (Join-Path $src 'map-32-tile.txt')
Test-Gap (Swap $g32 @{ D = 'K'; S = 'K' }) 'map-32-tile'
& $conv (Join-Path $src 'map-32-tile.txt') (Join-Path $Dir 'mark-32.svg') '32 px .ico entry, drawn by hand: rounded tile with a #2B3037 rim, the slanted ring (blue, mauve, orange) with its surface laid over the tile, and the small winged craft (light, dark canopy, slate leading edges, orange engine glow), heading for the top-right; four faint stars.'
