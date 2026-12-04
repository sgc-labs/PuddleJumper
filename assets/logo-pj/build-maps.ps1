# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Writes every hand-hinted pixel map in src\ and turns each into a crisp SVG (pixelmap-to-svg.ps1).
#   tray dark   B/P/O the gate's ring (blue, the mid mauve, orange), U its surface (translucent blue), W the craft
#               (#F2F4F6), L its slate underside (#6B737C)                                         -> mark-N.svg
#   tray light  same pixels, W -> D (#2B3037)                                                       -> mark-N-light.svg
#   tray mono   ring and craft -> # (currentColor); the surface is left out, so the gate is a ring; at 24 the
#               underside's first diagonal next to the body is cleared (see Get-Mono)                -> mark-mono-N.svg
#   .ico entry  on a dark tile K, U -> N (the surface laid over the tile), corners cut, faint stars -> mark-N-tile.svg (16, 20, 24), mark-32.svg
#
# The drawings below are drawn by hand, pixel by pixel; they are not downscales of mark.svg.
#   gate   a ring seen at an angle: a slanted oval whose long axis runs top-left to bottom-right, as mark.svg's, with both
#          ends rounded alike. Its wall is blue on the left, mauve where it turns (top and bottom), orange on the right, as
#          the large ring's gradient runs left to right; inside it, the surface. Below 32 it is a little rounder than
#          mark.svg's (2.2 : 1 would leave a one-pixel slot inside), and its right side is held back from the health dot's corner.
#   craft  a light block heading for the top-right, about twice as long as it is wide: a stepped diagonal with a 2 px
#          (16, 20) or 3 px (24) slate underside along its lower-right side, a square tail and a raked nose (the front
#          slopes back toward the top, so the underside reaches furthest forward), so its two ends differ. The slate band
#          across the hull is left out below 32, as MALP leaves out its collar. At least two pixels of empty space lie
#          between the craft and the gate (three at 16, 20 and 32, four at 24).
# Every pixel the health dot's cut-out would touch is left empty at 16, 20 and 24 (Test-Cut below proves it).
param([string]$Dir = $PSScriptRoot)
. (Join-Path $Dir 'gen-lib.ps1')
$src = Join-Path $Dir 'src'; New-Item -ItemType Directory -Force $src | Out-Null
$conv = Join-Path $Dir 'pixelmap-to-svg.ps1'

# ---- tray drawings (no tile, edge to edge) ----
$tray = @{
16 = Read-Map @'
|..........WW....|
|.........WWWWLL.|
|........WWWWLL..|
|.......WWWWLL...|
|......WWWWLL....|
|.......WWLL.....|
|........LL......|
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
|...........WWW......|
|..........WWWWWLL...|
|.........WWWWWLL....|
|........WWWWWLL.....|
|.......WWWWWLL......|
|........WWWLL.......|
|.........WLL........|
|....................|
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
|...............WWW......|
|..............WWWWWLL...|
|.............WWWWWLLL...|
|............WWWWWLLL....|
|...........WWWWWLLL.....|
|..........WWWWWLLL......|
|.........WWWWWLLL.......|
|..........WWWLLL........|
|...........WLLL.........|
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
# near the gate or the craft.
$tileArt = @{
  16 = @{ dx = 0; dy = 0; lo = 0; hi = 15; cut = @(1);    stars = @() }
  20 = @{ dx = 1; dy = 0; lo = 1; hi = 18; cut = @(2, 1); stars = @(, @(4, 5, 'L')) }
  24 = @{ dx = 1; dy = 0; lo = 1; hi = 22; cut = @(2, 1); stars = @(@(5, 5, 'S'), @(10, 2, 'L'), @(21, 13, 'L')) }
}
# The mono form: everything one colour and the surface left out. Where the underside is 3 px wide (24), its first
# diagonal next to the body is cleared, the pixel form of mark-mono.svg's cut-out, and leaves a 2 px underside strip.
# At 16 and 20 the underside is only 2 px: cut there, the craft reads at real size as two or three parallel strokes
# rather than one object (both ways of cutting were tried), so it stays whole and its raked nose and square tail
# give it a front and a back.
function Get-Mono($g) {
    $n = $g.Count; $m = Swap $g @{ B = '#'; P = '#'; O = '#'; W = '#'; L = '#'; U = '.' }
    $wide = $false; foreach ($r in $g) { if ((-join $r) -match 'LLL') { $wide = $true } }
    if ($wide) { for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) { if ($g[$y][$x] -ceq 'L') {
        if (($x -gt 0 -and $g[$y][$x-1] -ceq 'W') -or ($y -gt 0 -and $g[$y-1][$x] -ceq 'W')) { $m[$y][$x] = '.' } } } } }
    , $m
}

foreach ($n in 16, 20, 24) {
    $g = $tray[$n]
    Save $g (Join-Path $src "map-$n.txt")
    Save (Swap $g @{ W = 'D' }) (Join-Path $src "map-$n-light.txt")
    Save (Get-Mono $g) (Join-Path $src "map-mono-$n.txt")
    $t = $tileArt[$n]; $tg = Swap (Move-Onto $g 'K' $t.dx $t.dy $t.lo $t.hi) @{ U = 'N' }
    Cut $tg $t.cut; foreach ($s in $t.stars) { $tg[$s[1]][$s[0]] = [char]$s[2] }
    Save $tg (Join-Path $src "map-$n-tile.txt")
    Test-Cut $g "map-$n"
    & $conv (Join-Path $src "map-$n.txt") (Join-Path $Dir "mark-$n.svg") "$n px tray mark for a dark taskbar: a slanted ring, blue going to orange, with its translucent surface, and a light craft with a slate underside well out of it, heading for the top-right. Bottom-right kept for the health dot. Not for the .ico (mark-$n-tile.svg)."
    & $conv (Join-Path $src "map-$n-light.txt") (Join-Path $Dir "mark-$n-light.svg") "$n px tray mark for a light taskbar: same pixels, the craft #2B3037."
    & $conv (Join-Path $src "map-mono-$n.txt") (Join-Path $Dir "mark-mono-$n.svg") "$n px single colour (currentColor) for high contrast: the ring and the craft of mark-$n.svg in one colour; the surface is left out$(if ($n -eq 24) { ', and a clear diagonal keeps the underside apart from the body' })."
    & $conv (Join-Path $src "map-$n-tile.txt") (Join-Path $Dir "mark-$n-tile.svg") "$n px .ico entry on a #1E2227 tile, so it reads on light and dark surfaces alike."
}

# ---- 32 px .ico entry, drawn by hand on the rounded tile (2..30, radius 6.5) with a #2B3037 rim, as MALP's 32 ----
# The ring is mark.svg's (long axis top-left to bottom-right, about 2.2 : 1). The craft keeps mark.svg's proportions
# (about 12 x 6.4 px), sits on the gate's path with three clear pixels between them, and has its square tail, raked
# nose and slate band, a 1 px diagonal from the top edge to the underside, a little over a third of the way from the
# tail. Four faint stars, each at least two pixels from the rim, the gate and the craft.
$g32 = Read-Map @'
|................................|
|................................|
|......DDDDDDDDDDDDDDDDDDDD......|
|....DDKKKKKKKKKKKKKKKKKKKKDD....|
|...DKKKKKKKKKKKKKKKKKKKKKKKKD...|
|...DKKKKKKKLKKKKKKKKWWWKKKKKD...|
|..DKKKKKKKKKKKKKKKKWWWWWWKKKKD..|
|..DKKKKKSKKKKKKKKKWWWWWWLLLKKD..|
|..DKKKKKKKKKKKKKKLWWWWWLLLKKKD..|
|..DKKKKKKKKKKKKKWWLWWWLLLKKKKD..|
|..DKKKKKKKKKKKKWWWWLWLLLKKKKKD..|
|..DKKKKKKKKKKKWWWWWWLLLKKKKKKD..|
|..DKKKKKKKKKKKKWWWWLLLKKKKKKKD..|
|..DKKKKKKKKKKKKKWWLLLKKKKKKKKD..|
|..DKKBBBBKKKKKKKKKKKKKKKKKKKKD..|
|..DKBBNNNPPKKKKKKKKKKKKKKKKKKD..|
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
& $conv (Join-Path $src 'map-32-tile.txt') (Join-Path $Dir 'mark-32.svg') '32 px .ico entry, drawn by hand: rounded tile with a #2B3037 rim, the slanted ring (blue, mauve, orange) with its surface laid over the tile, and the light craft with its slate underside and band, heading for the top-right; four faint stars.'
