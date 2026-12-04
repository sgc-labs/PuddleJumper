# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Writes the vector marks from one geometry: mark.svg (256 app icon), mark-48.svg (heavier strokes for 48 px)
# and mark-mono.svg (currentColor).
#
# Geometry (256 units), on the same tile as Chappa'ai and MALP (16..240, rx 52, 2 unit #2B3037 rim), with faint stars
# that are not mirrored and not where the others' are. The mark runs on the family diagonal, bottom-left to top-right,
# and the bottom-right corner stays clear, as Chappa'ai's and MALP's do.
#   gate   a ring seen at an angle: an ellipse (rx 50, ry 20, stroke 11) centred at (80,154) and turned 45 degrees, so its
#          long axis runs top-left to bottom-right, across the path, and its short axis along it. The ring is a gradient
#          from blue #338CED to orange #E76624; it is set in the ring's own turned frame, from (40,194) to (120,114), so on
#          screen it runs left to right (blue at x 23, orange at x 137): the left end of the ring is blue, the right end
#          orange, and the two arcs pass through the mix. Inside the ring, the surface: a flat ellipse in #338CED at 28%,
#          no ripples.
#   craft  a rounded box with a blunt, raked nose (the front slopes back toward the top, so the underside reaches
#          furthest forward), 100 x 46, centred 84 units out of the gate along the path (to
#          (139.4,94.6)) and turned -45 degrees, so it heads for the top-right. Light #F2F4F6 with a slate #6B737C
#          underside along its lower-right side (the last 15 units of its depth, round the nose) and a slate band 7 wide
#          across the hull, a third of the way from the tail. It is clipped to the far side of the gate's plane (the line
#          through the centre along the ring's long axis), so if it were moved back it would come out of the surface and
#          never cover the ring's near half; at 84 it is well out and the clip changes nothing. The near arc is not drawn
#          a second time: a second copy doubles the alpha of its anti-aliased edges and makes the near half look heavier.
#          No side drive pods, windows or rear ramp.
param([string]$Dir = $PSScriptRoot)
$inv = [Globalization.CultureInfo]::InvariantCulture
function F([double]$v) { $v.ToString('0.##', $inv) }
$C = @{ blue = '#338CED'; orange = '#E76624'; tile = '#1E2227'; rim = '#2B3037'; light = '#F2F4F6'; muted = '#A3A9AF'; slate = '#6B737C' }

$cx = 80; $cy = 154; $rx = 50; $ry = 20; $t = 84
$k = [math]::Sqrt(0.5)
$px = $cx + $t * $k; $py = $cy - $t * $k
$hull  = 'M-46 -11 Q-46 -23 -34 -23 L30 -23 Q42 -23 46 -12 L52 6 Q54 12 54 15 Q54 23 46 23 L-34 23 Q-46 23 -46 11 Z'
$under = 'M-46 8 L53 8 Q54 12 54 15 Q54 23 46 23 L-34 23 Q-46 23 -46 11 Z'
$tile  = "  <rect x=`"16`" y=`"16`" width=`"224`" height=`"224`" rx=`"52`" fill=`"$($C.tile)`"/>`n  <rect x=`"17`" y=`"17`" width=`"222`" height=`"222`" rx=`"51`" fill=`"none`" stroke=`"$($C.rim)`" stroke-width=`"2`"/>`n"
$stars = "  <g fill=`"$($C.muted)`"><circle cx=`"54`" cy=`"60`" r=`"2.6`" fill-opacity=`".75`"/><circle cx=`"122`" cy=`"34`" r=`"1.6`" fill-opacity=`".45`"/><circle cx=`"36`" cy=`"214`" r=`"1.4`" fill-opacity=`".35`"/><circle cx=`"222`" cy=`"128`" r=`"1.4`" fill-opacity=`".35`"/><circle cx=`"140`" cy=`"222`" r=`"2`" fill-opacity=`".55`"/></g>`n"
$rot = "rotate(45 $cx $cy)"
# clip regions either side of the gate's plane, the line through the centre along the long axis (y = x + 74)
$farClip  = "M$($cx-120) $($cy-120) L$($cx+120) $($cy+120) L$($cx+260) $($cy-260) Z"

function Gate([double]$w, [string]$ring, [string]$surface, [string]$id) {
    $s = ''
    if ($surface) { $s += "  <ellipse cx=`"$cx`" cy=`"$cy`" rx=`"$(F ($rx - $w / 2))`" ry=`"$(F ($ry - $w / 2))`" transform=`"$rot`" fill=`"$surface`"/>`n" }
    $s + "  <ellipse id=`"$id`" cx=`"$cx`" cy=`"$cy`" rx=`"$rx`" ry=`"$ry`" transform=`"$rot`" fill=`"none`" stroke=`"$ring`" stroke-width=`"$(F $w)`"/>`n"
}
function Craft([double]$band, [string]$body, [string]$slateC, [string]$id) {
    $h = $band / 2; $bx = -8.5 - $h
    "  <clipPath id=`"$id-far`"><path d=`"$farClip`"/></clipPath>`n" +
    "  <g clip-path=`"url(#$id-far)`">`n    <g transform=`"translate($(F $px) $(F $py)) rotate(-45)`">`n" +
    "      <path d=`"$hull`" fill=`"$body`"/>`n      <path d=`"$under`" fill=`"$slateC`"/>`n" +
    "      <rect x=`"$(F $bx)`" y=`"-23`" width=`"$(F $band)`" height=`"31`" fill=`"$slateC`"/>`n    </g>`n  </g>`n"
}
$grad = "  <defs>`n    <!-- in the ring's turned frame: on screen it runs left (blue, x 23) to right (orange, x 137) -->`n" +
        "    <linearGradient id=`"bo`" gradientUnits=`"userSpaceOnUse`" x1=`"40`" y1=`"194`" x2=`"120`" y2=`"114`"><stop offset=`"0`" stop-color=`"$($C.blue)`"/><stop offset=`"1`" stop-color=`"$($C.orange)`"/></linearGradient>`n  </defs>`n"
$head = "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 256 256`" width=`"256`" height=`"256`">`n  <title>Puddle Jumper</title>`n"

$svg = $head + "  <!-- Out of the gate: a gate seen at an angle, its ring warming from blue to orange, its surface flat and still; a light craft with a slate underside, well out of it and heading for the top-right. Bottom-right stays clear. -->`n" +
  $tile + $stars + $grad + (Gate 11 'url(#bo)' "$($C.blue)`" fill-opacity=`".28" 'ring') + (Craft 7 $C.light $C.slate 'pj') + "</svg>`n"
Set-Content (Join-Path $Dir 'mark.svg') $svg -NoNewline

# mark-48.svg: heavier ring (15) and band (9), two stars
$stars48 = "  <g fill=`"$($C.muted)`"><circle cx=`"56`" cy=`"60`" r=`"4`" fill-opacity=`".7`"/><circle cx=`"150`" cy=`"216`" r=`"3.4`" fill-opacity=`".5`"/></g>`n"
$svg = $head + "  <!-- 48 px: mark.svg with ring stroke 15, band 9, two stars. -->`n" +
  $tile + $stars48 + $grad + (Gate 15 'url(#bo)' "$($C.blue)`" fill-opacity=`".28" 'ring') + (Craft 9 $C.light $C.slate 'pj') + "</svg>`n"
Set-Content (Join-Path $Dir 'mark-48.svg') $svg -NoNewline

# mark-mono.svg: one colour, no tile, no surface. The band and the line between the light top and the underside are real
# cut-outs (a mask, 5 units), so the craft keeps its parts; the gate is its ring.
$mask = "  <defs>`n    <mask id=`"cuts`" maskUnits=`"userSpaceOnUse`" x=`"0`" y=`"0`" width=`"256`" height=`"256`">`n      <rect width=`"256`" height=`"256`" fill=`"#fff`"/>`n" +
        "      <g transform=`"translate($(F $px) $(F $py)) rotate(-45)`" fill=`"#000`"><rect x=`"-12`" y=`"-30`" width=`"7`" height=`"38`"/><rect x=`"-50`" y=`"5.5`" width=`"110`" height=`"5`"/></g>`n    </mask>`n  </defs>`n"
$svg = $head + "  <!-- Single colour (currentColor) for high contrast: the ring and the craft; the band and the underside's edge are real cut-outs (mask). -->`n" + $mask +
  "  <g fill=`"currentColor`">`n" + ((((Gate 11 'currentColor' '' 'ring').TrimEnd("`n") -replace '(?m)^', '  ') -replace ' id="ring"', '') + "`n") +
  "    <g mask=`"url(#cuts)`">`n      <g transform=`"translate($(F $px) $(F $py)) rotate(-45)`"><path d=`"$hull`"/></g>`n    </g>`n  </g>`n</svg>`n"
Set-Content (Join-Path $Dir 'mark-mono.svg') ($svg -replace "`n  `$", "`n") -NoNewline

# how close the ring's outer edge comes to the health dot's cut-out (r 70.4 at (195.2,195.2) on this grid): each point of
# the ellipse moved out 5.5 (half the stroke) along its normal, then turned 45 degrees about the centre
$best = 1e9
for ($i = 0; $i -lt 3600; $i++) { $a = $i / 3600 * 2 * [math]::PI
    $nx = [math]::Cos($a) / $rx; $ny = [math]::Sin($a) / $ry; $nl = [math]::Sqrt($nx * $nx + $ny * $ny)
    $ex = $rx * [math]::Cos($a) + 5.5 * $nx / $nl; $ey = $ry * [math]::Sin($a) + 5.5 * $ny / $nl
    $x = $cx + $ex * $k - $ey * $k; $y = $cy + $ex * $k + $ey * $k
    $d = [math]::Sqrt(($x - 195.2) * ($x - 195.2) + ($y - 195.2) * ($y - 195.2)) - 70.4; if ($d -lt $best) { $best = $d } }
"ring's outer edge: {0:0.00} units outside the dot's cut-out" -f $best
