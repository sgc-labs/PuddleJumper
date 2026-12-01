# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Shared helpers for build-maps.ps1 (dot-sourced). A drawing is a char[][] grid; see build-maps.ps1 for the letters.
function New-Canvas([int]$n, [char]$c = '.') { $g = New-Object 'char[][]' $n; for ($y = 0; $y -lt $n; $y++) { $g[$y] = ([string]$c * $n).ToCharArray() }; , $g }
function Copy-Grid($g) { $n = $g.Count; $o = New-Object 'char[][]' $n; for ($y = 0; $y -lt $n; $y++) { $o[$y] = [char[]]$g[$y].Clone() }; , $o }
# A hand-drawn map from a here-string: one '|...|' row per line.
function Read-Map([string]$text) {
    $rows = @($text -split "`r?`n" | Where-Object { $_ -match '^\s*\|' } | ForEach-Object { ($_.Trim()).Trim('|') })
    $n = $rows.Count; foreach ($r in $rows) { if ($r.Length -ne $n) { throw "row length $($r.Length) != $n : '$r'" } }
    $g = New-Object 'char[][]' $n; for ($y = 0; $y -lt $n; $y++) { $g[$y] = $rows[$y].ToCharArray() }; , $g
}
# Lays drawing $g onto a background of $bg, moved by (dx, dy); pixels that would leave the square, or land outside the
# rows/columns lo..hi, are dropped (the .ico margin).
function Move-Onto($g, [char]$bg, [int]$dx, [int]$dy, [int]$lo, [int]$hi) {
    $n = $g.Count; $o = New-Canvas $n $bg
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) { if ($g[$y][$x] -ne '.') {
        $xx = $x + $dx; $yy = $y + $dy
        if ($xx -ge $lo -and $xx -le $hi -and $yy -ge $lo -and $yy -le $hi) { $o[$yy][$xx] = $g[$y][$x] } } } }
    , $o
}
function Swap($g, [hashtable]$map) { $n = $g.Count; $o = Copy-Grid $g; for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) {
    $c = [string]$g[$y][$x]; if ($map.ContainsKey($c)) { $o[$y][$x] = [char]$map[$c] } } }; , $o }
function Cut($g, [int[]]$cut) { $n = $g.Count; for ($i = 0; $i -lt $cut.Count; $i++) { for ($j = 0; $j -lt $cut[$i]; $j++) {
    $g[$i][$j] = '.'; $g[$i][$n-1-$j] = '.'; $g[$n-1-$i][$j] = '.'; $g[$n-1-$i][$n-1-$j] = '.' } } }
function Save($g, [string]$path) { Set-Content -Path $path -Value ($g | ForEach-Object { '|' + (-join $_) + '|' }) }

# Fraction of pixel (x,y) inside the health dot's clear disc (r 4.4 at (12.2,12.2) on the 16 grid), by 8 x 8 supersampling.
function Get-CutCover([int]$n, [int]$x, [int]$y) {
    $s = $n / 16.0; $cx = 12.2 * $s; $cy = 12.2 * $s; $r = 4.4 * $s; $hit = 0
    for ($i = 0; $i -lt 8; $i++) { for ($j = 0; $j -lt 8; $j++) {
        $px = $x + ($i + 0.5) / 8; $py = $y + ($j + 0.5) / 8
        if ((($px - $cx) * ($px - $cx) + ($py - $cy) * ($py - $cy)) -lt $r * $r) { $hit++ } } }
    $hit / 64.0
}
# Distance from the dot's clear disc to the nearest point of pixel (x,y), in pixels (negative: inside it).
function Get-CutGap([int]$n, [int]$x, [int]$y) {
    $s = $n / 16.0; $cx = 12.2 * $s; $cy = 12.2 * $s
    $nx = [math]::Max([double]$x, [math]::Min($cx, [double]($x + 1))); $ny = [math]::Max([double]$y, [math]::Min($cy, [double]($y + 1)))
    [math]::Sqrt(($nx - $cx) * ($nx - $cx) + ($ny - $cy) * ($ny - $cy)) - 4.4 * $s
}
# Lists every mark pixel the dot's clear disc touches (tray drawings), and the nearest pixel overall, of the gate
# (B, P, O, U) and of the craft (W, L).
function Test-Cut($g, [string]$name) {
    $n = $g.Count; $hits = @(); $near = @{}
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) { $c = [string]$g[$y][$x]; if ($c -ne '.') {
        $cv = Get-CutCover $n $x $y; if ($cv -gt 0) { $hits += "($x,$y) $c $([math]::Round($cv*100))%" }
        $d = Get-CutGap $n $x $y
        $part = if ('W', 'D', 'L' -ccontains $c) { 'craft' } else { 'gate' }
        foreach ($k in 'all', $part) { if (-not $near[$k] -or $d -lt $near[$k][0]) { $near[$k] = @($d, "($x,$y) $c") } } } } }
    "{0}: cleared {1}; nearest {2}, {3:0.00} px outside (gate {4} {5:0.00}; craft {6} {7:0.00})" -f $name, $(if ($hits) { $hits -join ', ' } else { 'none' }),
        $near.all[1], $near.all[0], $near.gate[1], $near.gate[0], $near.craft[1], $near.craft[0]
}
