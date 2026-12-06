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

# Fraction of pixel (x,y) inside the health badge's white disc (r 4.4 at (12, 12) on the 16 grid, as TrayIconPainter draws it), by 8 x 8 supersampling.
function Get-CutCover([int]$n, [int]$x, [int]$y) {
    $s = $n / 16.0; $cx = 12.0 * $s; $cy = 12.0 * $s; $r = 4.4 * $s; $hit = 0
    for ($i = 0; $i -lt 8; $i++) { for ($j = 0; $j -lt 8; $j++) {
        $px = $x + ($i + 0.5) / 8; $py = $y + ($j + 0.5) / 8
        if ((($px - $cx) * ($px - $cx) + ($py - $cy) * ($py - $cy)) -lt $r * $r) { $hit++ } } }
    $hit / 64.0
}
# Distance from the badge's disc to the nearest point of pixel (x,y), in pixels (negative: inside it).
function Get-CutGap([int]$n, [int]$x, [int]$y) {
    $s = $n / 16.0; $cx = 12.0 * $s; $cy = 12.0 * $s
    $nx = [math]::Max([double]$x, [math]::Min($cx, [double]($x + 1))); $ny = [math]::Max([double]$y, [math]::Min($cy, [double]($y + 1)))
    [math]::Sqrt(($nx - $cx) * ($nx - $cx) + ($ny - $cy) * ($ny - $cy)) - 4.4 * $s
}
# Lists every mark pixel the badge's disc touches (tray drawings), and the nearest pixel overall, of the ring
# (B, U) and of the craft (W, D, L, C, E).
function Test-Cut($g, [string]$name) {
    $n = $g.Count; $hits = @(); $near = @{}
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) { $c = [string]$g[$y][$x]; if ($c -ne '.') {
        $cv = Get-CutCover $n $x $y; if ($cv -gt 0) { $hits += "($x,$y) $c $([math]::Round($cv*100))%" }
        $d = Get-CutGap $n $x $y
        $part = if ('W', 'D', 'L', 'C', 'E' -ccontains $c) { 'craft' } else { 'ring' }
        foreach ($k in 'all', $part) { if (-not $near[$k] -or $d -lt $near[$k][0]) { $near[$k] = @($d, "($x,$y) $c") } } } } }
    "{0}: cleared {1}; nearest {2}, {3:0.00} px outside (ring {4} {5:0.00}; craft {6} {7:0.00})" -f $name, $(if ($hits) { $hits -join ', ' } else { 'none' }),
        $near.all[1], $near.all[0], $near.ring[1], $near.ring[0], $near.craft[1], $near.craft[0]
}

# The empty space between the ring (B, U, N) and the craft (W, D, L, C, E): the fewest clear pixels on a
# straight or diagonal line between the two, i.e. the smallest Chebyshev distance less one.
function Test-Gap($g, [string]$name) {
    $n = $g.Count; $ring = @(); $craft = @()
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) { $c = [string]$g[$y][$x]
        if ('B', 'U', 'N' -ccontains $c) { $ring += , @($x, $y) } elseif ('W', 'D', 'L', 'C', 'E' -ccontains $c) { $craft += , @($x, $y) } } }
    $best = 99; $pair = ''
    foreach ($a in $ring) { foreach ($b in $craft) { $d = [math]::Max([math]::Abs($a[0] - $b[0]), [math]::Abs($a[1] - $b[1])) - 1
        if ($d -lt $best) { $best = $d; $pair = "ring ($($a[0]),$($a[1])), craft ($($b[0]),$($b[1]))" } } }
    "{0}: {1} clear pixels between ring and craft ({2})" -f $name, $best, $pair
}
# How each part hangs together: the pieces each part makes when pixels count as joined only along an edge (a corner
# alone does not join them), and any pixel with no edge-neighbour in its part. The craft (W, D, L, C, E) and the ring
# (B, U, N) should each be one piece; in a mono map (#) the ring and the craft make two.
function Test-Joins($g, [string]$name) {
    $n = $g.Count; $parts = [ordered]@{ ring = 'BUN'; craft = 'WDLCE'; mono = '#' }; $out = @()
    foreach ($k in $parts.Keys) {
        $set = $parts[$k]; $seen = @{}; $pieces = 0; $lone = @()
        for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) {
            if ($set.IndexOf([string]$g[$y][$x]) -lt 0) { continue }
            $nb = 0; foreach ($d in @(@(1, 0), @(-1, 0), @(0, 1), @(0, -1))) { $xx = $x + $d[0]; $yy = $y + $d[1]
                if ($xx -ge 0 -and $yy -ge 0 -and $xx -lt $n -and $yy -lt $n -and $set.IndexOf([string]$g[$yy][$xx]) -ge 0) { $nb++ } }
            if ($nb -eq 0) { $lone += "($x,$y)" }
            if ($seen["$x,$y"]) { continue }
            $pieces++; $stack = New-Object System.Collections.Stack; $stack.Push(@($x, $y)); $seen["$x,$y"] = $true
            while ($stack.Count) { $p = $stack.Pop()
                foreach ($d in @(@(1, 0), @(-1, 0), @(0, 1), @(0, -1))) { $xx = $p[0] + $d[0]; $yy = $p[1] + $d[1]
                    if ($xx -ge 0 -and $yy -ge 0 -and $xx -lt $n -and $yy -lt $n -and -not $seen["$xx,$yy"] -and $set.IndexOf([string]$g[$yy][$xx]) -ge 0) {
                        $seen["$xx,$yy"] = $true; $stack.Push(@($xx, $yy)) } } } } }
        if ($pieces) { $out += "$k $pieces piece$(if ($pieces -ne 1) { 's' })$(if ($lone) { ', unjoined ' + ($lone -join ' ') })" }
    }
    "{0}: {1}" -f $name, ($out -join '; ')
}
# The empty space between the two pieces of a mono map (the ring, whose piece holds the bottom-left-most pixel, and the
# craft): the fewest clear pixels on a straight or diagonal line between them, as Test-Gap.
function Test-MonoGap($m, [string]$name) {
    $n = $m.Count; $id = @{}; $k = 0
    for ($y = 0; $y -lt $n; $y++) { for ($x = 0; $x -lt $n; $x++) { if ([string]$m[$y][$x] -ne '#' -or $id.ContainsKey("$x,$y")) { continue }
        $k++; $stack = New-Object System.Collections.Stack; $stack.Push(@($x, $y)); $id["$x,$y"] = $k
        while ($stack.Count) { $p = $stack.Pop()
            foreach ($d in @(@(1, 0), @(-1, 0), @(0, 1), @(0, -1))) { $xx = $p[0] + $d[0]; $yy = $p[1] + $d[1]
                if ($xx -ge 0 -and $yy -ge 0 -and $xx -lt $n -and $yy -lt $n -and [string]$m[$yy][$xx] -eq '#' -and -not $id.ContainsKey("$xx,$yy")) {
                    $id["$xx,$yy"] = $k; $stack.Push(@($xx, $yy)) } } } } }
    if ($k -ne 2) { return "{0}: {1} pieces, not 2" -f $name, $k }
    $ringId = 0; $low = 1e9
    foreach ($key in $id.Keys) { $xy = $key -split ','; $v = [int]$xy[0] - [int]$xy[1]; if ($v -lt $low) { $low = $v; $ringId = $id[$key] } }
    $ring = @(); $craft = @()
    foreach ($key in $id.Keys) { $xy = [int[]]($key -split ','); if ($id[$key] -eq $ringId) { $ring += , $xy } else { $craft += , $xy } }
    $best = 99; $pair = ''
    foreach ($a in $ring) { foreach ($b in $craft) { $d = [math]::Max([math]::Abs($a[0] - $b[0]), [math]::Abs($a[1] - $b[1])) - 1
        if ($d -lt $best) { $best = $d; $pair = "ring ($($a[0]),$($a[1])), craft ($($b[0]),$($b[1]))" } } }
    "{0}: {1} clear pixels between ring and craft ({2})" -f $name, $best, $pair
}
