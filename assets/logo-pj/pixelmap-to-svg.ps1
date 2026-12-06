# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Turns a character pixel map into a crisp SVG: one <rect> per horizontal run, every edge on a whole pixel.
# U is the ring's surface on a transparent tray: the large mark's translucent blue (#338CED at 28%), so it sits on any
# taskbar. N is the same surface already laid over the tile (#24405E), for the .ico entries. C is the craft's canopy
# (the same #24405E, but its own letter so the checks can tell craft from ring) and E its engine glow (#E76624, the only
# orange in the mark). A letter not listed here is an error.
param([string]$MapFile, [string]$OutFile, [string]$Comment = '')
$pal = @{ 'B'='#338CED'; 'U'='#338CED" fill-opacity=".28'; 'N'='#24405E'; 'W'='#F2F4F6'; 'D'='#2B3037'
          'K'='#1E2227'; 'S'='#A3A9AF'; 'L'='#6B737C'; 'C'='#24405E'; 'E'='#E76624'; '#'='currentColor' }
$rows = @(Get-Content $MapFile | Where-Object { $_ -match '^\s*\|' } | ForEach-Object { ($_ -replace '^\s*\|','') -replace '\|\s*$','' })
$n = $rows.Count
foreach ($r in $rows) { if ($r.Length -ne $n) { throw "row length $($r.Length) != $n : '$r'" } }
$groups = [ordered]@{}
for ($y = 0; $y -lt $n; $y++) {
    $x = 0
    while ($x -lt $n) {
        $c = [string]$rows[$y][$x]
        if ($c -eq '.') { $x++; continue }
        if (-not $pal.ContainsKey($c)) { throw "unknown pixel '$c' at ($x,$y) in $MapFile" }
        $x0 = $x; while ($x -lt $n -and [string]$rows[$y][$x] -ceq $c) { $x++ }
        if (-not $groups.Contains($c)) { $groups[$c] = New-Object System.Collections.Generic.List[string] }
        $groups[$c].Add("<rect x=`"$x0`" y=`"$y`" width=`"$($x - $x0)`" height=`"1`"/>")
    }
}
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 $n $n`" width=`"$n`" height=`"$n`" shape-rendering=`"crispEdges`">")
if ($Comment) { [void]$sb.AppendLine("  <!-- $Comment -->") }
[void]$sb.AppendLine("  <!-- pixel map:")
foreach ($r in $rows) { [void]$sb.AppendLine("       $r") }
[void]$sb.AppendLine("  -->")
foreach ($k in $groups.Keys) {
    [void]$sb.AppendLine("  <g fill=`"$($pal[$k])`">")
    foreach ($e in $groups[$k]) { [void]$sb.AppendLine("    $e") }
    [void]$sb.AppendLine("  </g>")
}
[void]$sb.AppendLine("</svg>")
[IO.File]::WriteAllText($OutFile, $sb.ToString())
