# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Builds the lockups from mark.svg: outlined wordmark (lockup*.svg, for distribution) and a live-text source
# (lockup*-text.svg). The tile's left edge is Chappa'ai's (48.38 in 640 x 200, translate 35.38), so the family's lockups
# share a left edge when stacked.
#   wordmark  'Puddle Jumper' in Segoe UI Semibold 96 px, letter-spacing -1.5 (Chappa'ai's and MALP's settings), set on two
#             lines, 'Puddle' over 'Jumper', left edges on the same ink. On one line the name is 627 px wide at 96 px,
#             and would have to shrink to 50 px to keep the family's margins; on two lines each word is narrower
#             than the first lockup's wordmark (285 and 314 against 327), so the letters keep the family's size and the right margin stays
#             at least Chappa'ai's 48.38. The two lines are 84 px apart (baseline to baseline) and the ink block is centred
#             on the tile, so it runs the tile's height.
#   colour    #F2F4F6 on dark, #1E2227 on light, as Chappa'ai's and MALP's. No tagline: the name says what it is.
#   -Lines 1  sets the name on one line instead, at the largest size that keeps the left edge and Chappa'ai's margins (for
#             comparison only; the shipped lockups are two lines).
param([string]$Dir = $PSScriptRoot, [string]$OutDir = $PSScriptRoot, [int]$Lines = 2)
Add-Type -AssemblyName System.Drawing
$inv = [Globalization.CultureInfo]::InvariantCulture
function F([double]$v) { $v.ToString('0.##', $inv) }
$bmp = [System.Drawing.Bitmap]::new(10, 10); $g = [System.Drawing.Graphics]::FromImage($bmp)
$fmt = [System.Drawing.StringFormat]::GenericTypographic
$adv = [System.Drawing.StringFormat]::new($fmt); $adv.FormatFlags = $adv.FormatFlags -bor [System.Drawing.StringFormatFlags]::MeasureTrailingSpaces   # so a space has its advance

# Outlines one line of text, letter by letter (so letter-spacing applies), at origin (0, top of the em box).
function Get-Outline([string]$family, [double]$em, [string]$text, [double]$track) {
    $fam = [System.Drawing.FontFamily]::new($family); $style = [System.Drawing.FontStyle]::Regular
    $font = [System.Drawing.Font]::new($fam, $em, $style, [System.Drawing.GraphicsUnit]::Pixel)
    $gp = [System.Drawing.Drawing2D.GraphicsPath]::new(); $x = 0.0
    foreach ($ch in $text.ToCharArray()) {
        if ($ch -ne ' ') { $gp.AddString([string]$ch, $fam, [int]$style, $em, [System.Drawing.PointF]::new($x, 0), $fmt) }
        $x += $g.MeasureString([string]$ch, $font, [System.Drawing.PointF]::new(0, 0), $adv).Width + $track
    }
    @{ path = $gp; bounds = $gp.GetBounds(); ascent = $fam.GetCellAscent($style) / $fam.GetEmHeight($style) * $em }
}
function To-D($o, [double]$tx, [double]$ty) {
    $pts = $o.path.PathPoints; $typ = $o.path.PathTypes; $sb = [System.Text.StringBuilder]::new()
    for ($i = 0; $i -lt $pts.Count; $i++) {
        $t = $typ[$i] -band 7; $px = F ($pts[$i].X + $tx); $py = F ($pts[$i].Y + $ty)
        if ($t -eq 0) { [void]$sb.Append("M$px $py") }
        elseif ($t -eq 1) { [void]$sb.Append("L$px $py") }
        else { [void]$sb.Append("C$px $py " + (F ($pts[$i+1].X + $tx)) + ' ' + (F ($pts[$i+1].Y + $ty)) + ' ' + (F ($pts[$i+2].X + $tx)) + ' ' + (F ($pts[$i+2].Y + $ty))); $i += 2 }
        if ($typ[$i] -band 0x80) { [void]$sb.Append('Z') }
    }
    $sb.ToString()
}

$tileW = 182; $gap = 34
$left = 48.38   # Chappa'ai's tile left edge (its translate 35.38 + 16 x 0.8125), so the family's lockups share a left edge
$inkLeft = $left + $tileW + $gap
$room = 640 - 2 * $left - $tileW - $gap   # text width that keeps Chappa'ai's right margin (327.24)
if ($Lines -eq 2) {
    $em = 96.0; $lead = 84
    $words = @('Puddle', 'Jumper') | ForEach-Object { Get-Outline 'Segoe UI Semibold' $em $_ -1.5 }
    # centre the ink block (top of the first line's ascenders to the bottom of the second line's descender) on y 100
    $top0 = $words[0].bounds.Y - $words[0].ascent; $bot0 = $words[1].bounds.Y + $words[1].bounds.Height - $words[1].ascent
    $base1 = [math]::Round(100 - ($top0 + $bot0 + $lead) / 2, 2); $bases = @($base1, ($base1 + $lead))
} else {
    $w96 = (Get-Outline 'Segoe UI Semibold' 96 'Puddle Jumper' -1.5).bounds.Width
    $em = [math]::Floor(96 * $room / $w96 * 10) / 10
    $words = @(Get-Outline 'Segoe UI Semibold' $em 'Puddle Jumper' (-1.5 * $em / 96))
    $b = $words[0].bounds; $bases = @([math]::Round(100 + ($words[0].ascent - $b.Y) - $b.Height / 2, 2))
}
$textW = ($words | ForEach-Object { $_.bounds.Width } | Measure-Object -Maximum).Maximum
$d = ''; $live = @(); $top = 1e9; $bottom = -1e9
for ($i = 0; $i -lt $words.Count; $i++) {
    $o = $words[$i]; $tx = $inkLeft - $o.bounds.X; $ty = $bases[$i] - $o.ascent
    $d += To-D $o $tx $ty
    $live += @{ x = $tx; y = $bases[$i]; text = @('Puddle', 'Jumper', 'Puddle Jumper')[$(if ($Lines -eq 2) { $i } else { 2 })] }
    $top = [math]::Min($top, $o.bounds.Y + $ty); $bottom = [math]::Max($bottom, $o.bounds.Y + $o.bounds.Height + $ty)
}
$groupW = $tileW + $gap + $textW

$mark = Get-Content (Join-Path $Dir 'mark.svg') -Raw
$body = ($mark -replace '(?s)^.*?<svg[^>]*>', '') -replace '</svg>\s*$', ''
$body = $body -replace '\s*<title>[^<]*</title>', ''
$tileX = $left - 16 * 0.8125
$tileY = 100 - 128 * 0.8125

foreach ($v in @(@('lockup', '#F2F4F6', 'dark', 'd'), @('lockup-light', '#1E2227', 'light', 'l'))) {
    # ids made unique per file, in case two lockups are inlined in one page
    $b = $body -replace 'id="(bo|ring|pj-far|pj-near)"', "id=`"$($v[3])-`$1`"" -replace 'url\(#(bo|pj-far|pj-near)\)', "url(#$($v[3])-`$1)" -replace 'href="#ring"', "href=`"#$($v[3])-ring`""
    $head = "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 640 200`" width=`"640`" height=`"200`">`n  <title>Puddle Jumper</title>`n" +
            "  <!-- Puddle Jumper lockup, for $($v[2]) backgrounds. Tile left edge $(F $left) as Chappa'ai's, right margin $(F (640 - $left - $groupW)); wordmark ink from y $(F $top) to $(F $bottom). -->`n" +
            "  <g transform=`"translate($(F $tileX) $(F $tileY)) scale(0.8125)`">$b</g>`n"
    $outlined = $head +
        "  <!-- wordmark 'Puddle Jumper' as outlines (Segoe UI Semibold $(F $em) px, letter-spacing $(F (-1.5 * $em / 96))$(if ($Lines -eq 2) { ', two lines 84 apart' })); live-text source: $($v[0])-text.svg -->`n  <path fill=`"$($v[1])`" d=`"$d`"/>`n</svg>`n"
    $text = $head + "  <!-- live-text source; ship $($v[0]).svg (outlined) -->`n"
    foreach ($l in $live) {
        $text += "  <text x=`"$(F $l.x)`" y=`"$(F $l.y)`" font-family=`"Segoe UI Semibold, Segoe UI, sans-serif`" font-weight=`"600`" font-size=`"$(F $em)`" letter-spacing=`"$(F (-1.5 * $em / 96))`" fill=`"$($v[1])`">$($l.text)</text>`n"
    }
    Set-Content (Join-Path $OutDir "$($v[0]).svg") $outlined -NoNewline
    Set-Content (Join-Path $OutDir "$($v[0])-text.svg") ($text + "</svg>`n") -NoNewline
}
"{0} line(s) at {1} px: group width {2}, margins {3} / {4}; text ink width {5}; ink y {6}..{7}" -f $Lines, (F $em), (F $groupW), (F $left), (F (640 - $left - $groupW)), (F $textW), (F $top), (F $bottom)
$g.Dispose(); $bmp.Dispose()
