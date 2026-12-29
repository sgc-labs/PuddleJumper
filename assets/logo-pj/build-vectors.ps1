# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Writes mark.svg (the 256 app icon), mark-48.svg (heavier details) and mark-mono.svg (currentColor) from one geometry.
# README.md says what to keep when changing it. Units are 256 to a side, on the family's tile (16..240, rx 52). The ring is
# centred at (80,154) and turned 45 degrees; the craft is 84 units out from it along the path, drawn nose toward +x.
param([string]$Dir = $PSScriptRoot)
$inv = [Globalization.CultureInfo]::InvariantCulture
function F([double]$v) { $v.ToString('0.##', $inv) }
$C = @{ blue = '#338CED'; orange = '#E76624'; tile = '#1E2227'; rim = '#2B3037'; light = '#F2F4F6'; muted = '#A3A9AF'; slate = '#6B737C'; glass = '#24405E' }

$cx = 80; $cy = 154; $rx = 50; $ry = 20; $t = 84
$k = [math]::Sqrt(0.5)
$px = $cx + $t * $k; $py = $cy - $t * $k
# the craft, in its own frame: nose toward +x, the top-left wing at -y, the bottom-right wing at +y
$hull  = 'M56 0 Q42 -11 26 -12 L-42 -12 L-44 -10 L-44 10 L-42 12 L26 12 Q42 11 56 0 Z'
$wings = 'M6 -10 L-16 -36 L-28 -36 L-28 -10 Z M6 10 L-16 36 L-28 36 L-28 10 Z'
function Lead([double]$w) { "M6 -10 L-16 -36 L$(F (-16 - $w)) -36 L$(F (6 - $w)) -10 Z M6 10 L-16 36 L$(F (-16 - $w)) 36 L$(F (6 - $w)) 10 Z" }
$canopy = 'M36 0 Q34 -6.5 23 -6.5 Q12 -6.5 10 0 Q12 6.5 23 6.5 Q34 6.5 36 0 Z'
$nozzle = 'M-44 -8 L-38 -8 L-38 8 L-44 8 Z'
$glow   = 'M-44 -6 L-49 -5 Q-52 0 -49 5 L-44 6 Z'
$tile  = "  <rect x=`"16`" y=`"16`" width=`"224`" height=`"224`" rx=`"52`" fill=`"$($C.tile)`"/>`n  <rect x=`"17`" y=`"17`" width=`"222`" height=`"222`" rx=`"51`" fill=`"none`" stroke=`"$($C.rim)`" stroke-width=`"2`"/>`n"
$stars = "  <g fill=`"$($C.muted)`"><circle cx=`"54`" cy=`"60`" r=`"2.6`" fill-opacity=`".75`"/><circle cx=`"122`" cy=`"34`" r=`"1.6`" fill-opacity=`".45`"/><circle cx=`"36`" cy=`"214`" r=`"1.4`" fill-opacity=`".35`"/><circle cx=`"222`" cy=`"128`" r=`"1.4`" fill-opacity=`".35`"/><circle cx=`"140`" cy=`"222`" r=`"2`" fill-opacity=`".55`"/></g>`n"
$rot = "rotate(45 $cx $cy)"
# clip regions either side of the ring's plane, the line through the centre along the long axis (y = x + 74)
$farClip  = "M$($cx-120) $($cy-120) L$($cx+120) $($cy+120) L$($cx+260) $($cy-260) Z"

function Ring([double]$w, [string]$ring, [string]$surface, [string]$id) {
    $s = ''
    if ($surface) { $s += "  <ellipse cx=`"$cx`" cy=`"$cy`" rx=`"$(F ($rx - $w / 2))`" ry=`"$(F ($ry - $w / 2))`" transform=`"$rot`" fill=`"$surface`"/>`n" }
    $s + "  <ellipse id=`"$id`" cx=`"$cx`" cy=`"$cy`" rx=`"$rx`" ry=`"$ry`" transform=`"$rot`" fill=`"none`" stroke=`"$ring`" stroke-width=`"$(F $w)`"/>`n"
}
function Craft([double]$lead, [string]$id) {
    "  <clipPath id=`"$id-far`"><path d=`"$farClip`"/></clipPath>`n" +
    "  <g clip-path=`"url(#$id-far)`">`n    <g transform=`"translate($(F $px) $(F $py)) rotate(-45)`">`n" +
    "      <path d=`"$glow`" fill=`"$($C.orange)`"/>`n" +
    "      <path d=`"$wings`" fill=`"$($C.light)`"/>`n      <path d=`"$(Lead $lead)`" fill=`"$($C.slate)`"/>`n" +
    "      <path d=`"$hull`" fill=`"$($C.light)`"/>`n      <path d=`"$nozzle`" fill=`"$($C.slate)`"/>`n" +
    "      <path d=`"$canopy`" fill=`"$($C.glass)`"/>`n    </g>`n  </g>`n"
}
$head = "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 256 256`" width=`"256`" height=`"256`">`n  <title>Puddle Jumper</title>`n"

$svg = $head + "  <!-- A ring seen at an angle, one blue all round, its surface flat and still; a small winged craft (pointed nose, dark canopy, swept wings with slate leading edges, orange engine glow), well out of it and heading for the top-right. Bottom-right stays clear. -->`n" +
  $tile + $stars + (Ring 11 $C.blue "$($C.blue)`" fill-opacity=`".28" 'ring') + (Craft 7 'pj') + "</svg>`n"
Set-Content (Join-Path $Dir 'mark.svg') $svg -NoNewline

# mark-48.svg: heavier ring (15) and leading edges (10), two stars
$stars48 = "  <g fill=`"$($C.muted)`"><circle cx=`"56`" cy=`"60`" r=`"4`" fill-opacity=`".7`"/><circle cx=`"150`" cy=`"216`" r=`"3.4`" fill-opacity=`".5`"/></g>`n"
$svg = $head + "  <!-- 48 px: mark.svg with ring stroke 15, leading edges 10, two stars. -->`n" +
  $tile + $stars48 + (Ring 15 $C.blue "$($C.blue)`" fill-opacity=`".28" 'ring') + (Craft 10 'pj') + "</svg>`n"
Set-Content (Join-Path $Dir 'mark-48.svg') $svg -NoNewline

# mark-mono.svg: one colour, no tile, no surface. The canopy and a line behind each leading
# edge are cut out, so the craft keeps its parts. The ring is thinner and set 10 units back, for a clearly wider gap.
$mrx = 48; $mry = 13; $mw = 6; $mback = 10
$mcx = $cx - $mback * $k; $mcy = $cy + $mback * $k
$mask = "  <defs>`n    <mask id=`"cuts`" maskUnits=`"userSpaceOnUse`" x=`"0`" y=`"0`" width=`"256`" height=`"256`">`n      <rect width=`"256`" height=`"256`" fill=`"#fff`"/>`n" +
        "      <g transform=`"translate($(F $px) $(F $py)) rotate(-45)`" fill=`"#000`"><path d=`"$canopy`"/><path d=`"M-1 -10 L-23 -36 L-27 -36 L-5 -10 Z M-1 10 L-23 36 L-27 36 L-5 10 Z`"/></g>`n    </mask>`n  </defs>`n"
$svg = $head + "  <!-- Single colour (currentColor) for high contrast: a thin flat ring and the craft, well apart; the canopy and the line behind each leading edge are real cut-outs (mask); no engine glow. -->`n" + $mask +
  "  <g fill=`"currentColor`">`n    <ellipse cx=`"$(F $mcx)`" cy=`"$(F $mcy)`" rx=`"$mrx`" ry=`"$mry`" transform=`"rotate(45 $(F $mcx) $(F $mcy))`" fill=`"none`" stroke=`"currentColor`" stroke-width=`"$mw`"/>`n" +
  "    <g mask=`"url(#cuts)`">`n      <g transform=`"translate($(F $px) $(F $py)) rotate(-45)`"><path d=`"$wings`"/><path d=`"$hull`"/></g>`n    </g>`n  </g>`n</svg>`n"
Set-Content (Join-Path $Dir 'mark-mono.svg') $svg -NoNewline
"mono: the craft's tail is {0:0.0} units beyond the ring's outer edge along the path (mark.svg: {1:0.0} to the hull, {2:0.0} to the glow's tip)" -f (($t + $mback - 44) - ($mry + $mw / 2)), (($t - 44) - ($ry + 5.5)), (($t - 50.5) - ($ry + 5.5))
