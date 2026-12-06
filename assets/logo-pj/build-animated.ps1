# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Builds lockup-animated.svg and lockup-light-animated.svg from lockup.svg and lockup-light.svg: the
# same pictures, with Puddle Jumper's motion (issue #37) in CSS, for the README. The faint stars
# become gently falling snow; every 12 s the craft glides off towards the top-right, past the tile's
# rim, and after a short pause the next slides out of the ring (its surface brightening as it comes
# through) and hovers at its resting place, with one slow, slight bob. With reduced motion asked for,
# it is the still lockup. Reads and writes in its own folder. Run after build-lockups.ps1.
# A renderer that reads the CSS but runs no animation draws the still lockup, to within the
# anti-aliasing of the clips: every base rule is the settled picture (the craft at rest, the extra
# flakes and the surface's glow at opacity 0, the snow's colour the still's), and only a running
# animation moves, reveals or recolours anything. The first frame of a running animation is the
# still too: each flake starts where the still has its star and the craft's cycle starts at rest.
# Every class, keyframe and id is prefixed pj- so that the lockup can be inlined in one page with
# Chappa'ai's and MALP's.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$inv = [Globalization.CultureInfo]::InvariantCulture
function F([double]$v) { $v.ToString('0.###', $inv) }

# Everything below is in the mark's own 256 grid: the lockup draws the mark inside a scaled group, and
# the snow, the glow, the craft's wrappers, their clips and the snow's mask go inside that group.
# Snow: x, y, radius, still fill-opacity, fill-opacity while snowing, fall period (s), sway (units
# either side), sway cycle (s). mark.svg's five stars first, then five flakes that only show while
# snowing. A flake falls from y 6 to 250, both outside the tile's inside edge (18 to 238), so it wraps
# out of sight; every flake has its own period (15 to 25 s, bigger ones faster) and sway.
$flakes = @(
    @(54, 60, 2.6, .75, .85, 15.0, 5.0, 13.0), @(122, 34, 1.6, .45, .7, 21.0, 4.0, 11.0), @(36, 214, 1.4, .35, .65, 23.5, 4.5, 14.0),
    @(222, 128, 1.4, .35, .65, 22.5, 4.0, 12.0), @(140, 222, 2.0, .55, .8, 18.0, 5.5, 15.0),
    @(80, 150, 1.5, .7, .7, 24.5, 4.5, 12.5), @(100, 92, 1.8, .75, .75, 19.5, 5.0, 16.0), @(166, 40, 1.4, .65, .65, 25.0, 4.0, 13.5),
    @(192, 186, 2.0, .8, .8, 17.0, 6.0, 14.5), @(206, 70, 1.6, .7, .7, 20.0, 4.5, 11.5))
$top = 6; $bottom = 250; $warm = 4
$css = New-Object System.Text.StringBuilder
$dots = New-Object System.Text.StringBuilder
for ($i = 0; $i -lt $flakes.Count; $i++) {
    $f = $flakes[$i]; $T = $f[5]; $v = ($bottom - $top) / $T; $half = $f[7] / 2
    [void]$css.Append("@keyframes pj-fa$i{from{transform:translate(0,$(F ($top - $f[1]))px)}to{transform:translate(0,$(F ($bottom - $f[1]))px)}}`n")
    [void]$css.Append("@keyframes pj-sw$i{from{transform:translate($(F (-$f[6]))px,0)}to{transform:translate($(F $f[6])px,0)}}`n")
    # the still stars ease from the still's grey to the snow's brightness; the extra flakes fade in
    if ($i -lt 5) { [void]$css.Append("@keyframes pj-o$i{to{fill-opacity:$(F $f[4])}}`n") }
    [void]$css.Append(".pj-f$i{animation:pj-fa$i $(F $T)s linear $(F (-($f[1] - $top) / $v))s infinite}`n")
    # mid-swing at t 0 (so where the still has it), every other flake swinging the other way first
    $sw = if ($i % 2) { -3 * $half / 2 } else { -$half / 2 }
    $o = if ($i -lt 5) { "pj-o$i" } else { 'pj-in' }
    [void]$css.Append(".pj-w$i{animation:pj-sw$i $(F $half)s ease-in-out $(F $sw)s infinite alternate,$o $(F $warm)s ease-in-out 0s forwards}`n")
    $cls = if ($i -ge 5) { "pj-w pj-w$i pj-x" } else { "pj-w pj-w$i" }
    [void]$dots.Append("<g class=`"pj-f pj-f$i`"><circle class=`"$cls`" cx=`"$($f[0])`" cy=`"$($f[1])`" r=`"$($f[2])`" fill-opacity=`"$($f[3])`"/></g>")
}

# The craft: d is its distance along the path (towards the top-right, 45 degrees) from where the
# still mark has it, 84 units out from the ring's centre. At d -142 its nose (56 ahead of its centre)
# is behind the ring's plane, so the still's clip hides all of it. At d 158 its engine glow (52 behind) and
# wing tips are past the inside of the tile's rim, which clips them (the last of it is under the rim by d 153), so
# it needs no fade at either end. The 12 s cycle, in its own time c (the page's time t is c - 3, so
# t 0 is at rest, as the still): c 0-0.5 hidden, 0.5-2.0 sliding out (easing to a stop), 2.0-10.0
# at rest (one slow bob of 0.6 units up and back from 4.0 to 8.0, under half a pixel at 640 wide),
# 10.0-11.8 gliding off (easing in), then hidden to c 12.5 (0.5 into the next cycle). In page time:
# at rest from t 0 to 7, gone by 8.8, out again from 9.5 and at rest from 11. The surface brightens
# from c 0.35, most at 0.8 as the craft crosses it (0.5 to about 0.9), and is back by 2.3: one soft
# rise and fall in 12 s.
$k = [Math]::Sqrt(0.5); $phase = -3
function At([double]$d) { "translate($(F ($d * $k))px,$(F (-$d * $k))px)" }
$P = { param($s) F ($s / 12 * 100) }
$styles = @"
<style>
@keyframes pj-in{from{opacity:0}to{opacity:1}}
@keyframes pj-wh{to{fill:#E6EAEE}}
$($css.ToString())@keyframes pj-cr{0%,$(& $P 0.5)%{transform:$(At -142);animation-timing-function:cubic-bezier(.2,.7,.3,1)}$(& $P 2)%,$(& $P 10)%{transform:none;animation-timing-function:cubic-bezier(.45,0,.8,.7)}$(& $P 11.8)%,100%{transform:$(At 158)}}
@keyframes pj-bob{0%,$(& $P 4)%{transform:none}$(& $P 6)%{transform:translate(0,-.6px)}$(& $P 8)%,100%{transform:none}}
@keyframes pj-gl{0%,$(& $P 0.35)%{opacity:0}$(& $P 0.8)%{opacity:.3}$(& $P 2.3)%,100%{opacity:0}}
.pj-x,.pj-glow{opacity:0}
.pj-sky{animation:pj-wh $(F $warm)s ease-in-out 0s forwards}
.pj-cr{animation:pj-cr 12s linear $(F $phase)s infinite}
.pj-bob{animation:pj-bob 12s ease-in-out $(F $phase)s infinite}
.pj-glow{animation:pj-gl 12s ease-in-out $(F $phase)s infinite}
@media (prefers-reduced-motion:reduce){.pj-sky,.pj-f,.pj-w,.pj-cr,.pj-bob,.pj-glow{animation:none}.pj-x,.pj-glow{display:none}.pj-sky,.pj-hull{clip-path:none;mask:none}}
</style>
"@ -replace "`r`n", "`n"

foreach ($name in 'lockup', 'lockup-light') {
    $src = [IO.File]::ReadAllText((Join-Path $here "$name.svg")) -replace "`r`n", "`n"
    $pre = [regex]::Match($src, '<ellipse id="(\w+)-ring"').Groups[1].Value
    $starsOld = [regex]::Match($src, '  <g fill="#A3A9AF"><circle[^\n]*</g>\n')
    $surface = '  <ellipse cx="80" cy="154" rx="44.5" ry="14.5" transform="rotate(45 80 154)" fill="#338CED" fill-opacity=".28"/>' + "`n"
    $craftOpen = "  <g clip-path=`"url(#$pre-pj-far)`">`n    <g transform=`"translate(139.4 94.6) rotate(-45)`">`n"
    $craftClose = "    </g>`n  </g>`n</g>`n"
    if (-not $pre -or -not $starsOld.Success -or -not $src.Contains($surface) -or -not $src.Contains($craftOpen) -or ([regex]::Matches($src, [regex]::Escape($craftClose))).Count -ne 1) { throw "$name.svg is not laid out as build-lockups.ps1 writes it" }
    # the inside of the tile's rim: the snow and the departing craft pass under the rim, never over the
    # background; and the ring's surface: the snow passes behind it, not through it (the mask's hole is
    # a little larger than the surface, under the ring's stroke, so no flake's edge shows at its rim)
    $out = $src.Replace($starsOld.Value, "  <clipPath id=`"$pre-pj-in`"><rect x=`"18`" y=`"18`" width=`"220`" height=`"220`" rx=`"50`"/></clipPath>`n" +
        "  <mask id=`"$pre-pj-hz`" maskUnits=`"userSpaceOnUse`" x=`"0`" y=`"0`" width=`"256`" height=`"256`"><rect width=`"256`" height=`"256`" fill=`"#fff`"/><ellipse cx=`"80`" cy=`"154`" rx=`"46`" ry=`"16`" transform=`"rotate(45 80 154)`"/></mask>`n" +
        "  <g class=`"pj-sky`" fill=`"#A3A9AF`" clip-path=`"url(#$pre-pj-in)`" mask=`"url(#$pre-pj-hz)`">$($dots.ToString())</g>`n")
    $out = $out.Replace($surface, $surface + $surface.Replace('<ellipse ', '<ellipse class="pj-glow" ').Replace('fill="#338CED" fill-opacity=".28"', 'fill="#8CC2FA"'))
    # the ring's plane stays fixed while the craft moves inside it
    $out = $out.Replace($craftOpen, "  <g class=`"pj-hull`" clip-path=`"url(#$pre-pj-in)`"><g clip-path=`"url(#$pre-pj-far)`"><g class=`"pj-cr`"><g class=`"pj-bob`">`n    <g transform=`"translate(139.4 94.6) rotate(-45)`">`n")
    $out = $out.Replace($craftClose, "    </g>`n  </g></g></g></g>`n</g>`n")
    $out = $out -replace '(<svg [^>]*>\n)', ('$1' + $styles + "`n")
    $out = $out -replace '<!-- Puddle Jumper lockup, for (\w+) backgrounds\.', '<!-- Puddle Jumper lockup, for $1 backgrounds, with its motion (build-animated.ps1); still when reduced motion is asked for.'
    [IO.File]::WriteAllText((Join-Path $here "$name-animated.svg"), $out, (New-Object Text.UTF8Encoding $false))
    "$name-animated.svg"
}
