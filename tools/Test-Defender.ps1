# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
The release's Microsoft Defender check (issue #3): Defender's security intelligence is updated, then each file or folder given is scanned with a
custom scan that changes nothing, and any detection stops the release.

.DESCRIPTION
tools\Get-ReleaseSums.ps1 runs it on the setup program and on everything taken out of it, before it writes SHA256SUMS.txt; it can also be run by
itself, on the files of a draft release downloaded into a test virtual machine. Nothing leaves the PC except what Defender itself sends (its update,
and its own cloud lookups and samples under the PC's settings). Nothing is uploaded anywhere by this script.

What it does, from Microsoft's page "Configure and manage Microsoft Defender Antivirus with the mpcmdrun.exe command-line tool" (Microsoft Learn):
1. Finds MpCmdRun.exe: the newest version folder under ProgramData\Microsoft\Windows Defender\Platform (the page: "The latest version of MpCmdRun
   is always in" that folder), else Program Files\Windows Defender.
2. Checks that Defender is this PC's antivirus and set as on a home PC that was left as Windows set it up (Get-MpComputerStatus, Get-MpPreference):
   its service and antivirus on, running mode Normal (the active mode; Passive, EDR Block Mode or any other word means another antivirus is in
   charge, and a scan would not say what a person with Defender sees), real-time protection on, cloud-delivered protection on (MAPSReporting 2),
   samples sent automatically (SubmitSamplesConsent 1 or 3) and block at first sight not turned off. Anything else stops the check, saying which.
   Tamper protection is recorded, not refused: it stops Defender's settings being changed, and this script changes none (on a test PC a custom scan
   and an update ran with tamper protection on). If Defender is off or replaced, Get-MpComputerStatus itself fails,
   and that stops the check too.
3. MpCmdRun -SignatureUpdate. Any exit code but 0 stops the check.
4. For each path: MpCmdRun -Scan -ScanType 3 -File <path> -DisableRemediation. Custom scan; -DisableRemediation means file exclusions are ignored,
   archive files are scanned, no action is taken, and detections are written in the command's output and not in Windows Security or the event log.
   The page gives the return codes: 0 "No malware found" or "Malware found and successfully remediated"; 2 "Malware found and not remediated",
   "user action required", or "Scanning errors". So the exit code alone proves nothing, and the output is read:
   - clean: exit code 0 and the line "Scanning <that path> found no threats." for the very path given, and no threat named;
   - a detection: any line "Scanning <path> found <N> threats" with N above 0, or any "Threat : <name>" line, whatever the exit code;
   - anything else (an error, a scan of another path, output in words this script does not know): the check could not be made.
   In a folder, Defender passes over a file it cannot open and still says "found no threats" (seen on 22 Dec 2026, platform 4.18.26110.10, with a file
   another program held). So every file is opened by this script first and held open for reading until the scans are done and the files are hashed: no other program can then lock,
   change or take one away. A file that could not be opened, a folder with no file in it, or a file that came during the scan makes a clean answer
   "could not be made"; a detection stays a detection.
   The page does not show the output of a detection; the two forms above are read where they appear, and everything Defender said is kept in the
   record either way, so a detection in words not foreseen still stops the release (as "could not be made") and is not lost.
Microsoft's page says to run MpCmdRun from an elevated prompt. On the development PC (Windows 11, platform 4.18.26110.5) the update and
custom scans of files the user can read worked from a normal prompt, so this script asks for nothing; where either fails, the check stops.

The record (-Out) says the result, when, on which Windows, Defender's platform, engine and security intelligence versions, the settings above, each
file scanned with its SHA-256, the threat names, and Defender's own output, with each path given shown by its label (-Label, else its file name).

Exit code: 0 Defender found nothing; 1 Defender found something; 2 the check could not be made. Only 0 lets a release go on.

.EXAMPLE
.\tools\Test-Defender.ps1 -Path dist\PuddleJumper\draft-check -Out dist\PuddleJumper\draft-check-defender.txt
#>
param(
    [Parameter(Mandatory)][string[]]$Path,
    [string[]]$Label = @(),
    [Parameter(Mandatory)][string]$Out,
    # for the tests only (tests\PuddleJumper.App.Tests\PjDefenderScanTests.cs): a stand-in for MpCmdRun.exe, and what Get-MpComputerStatus and
    # Get-MpPreference would say. A release never passes these.
    [string]$MpCmdRun,
    [object]$Status,
    [object]$Preference
)
$ErrorActionPreference = 'Stop'

$record = New-Object System.Collections.Generic.List[string]
$targets = @()      # each path given, in full, with its label
$verdict = 'NOT CHECKED'
$code = 2

# a path given is shown in the record and on screen by its label, never as the full path (which would hold this PC's user name and temporary folder)
function Hide([string]$text) {
    foreach ($t in ($targets | Sort-Object { $_.Full.Length } -Descending)) {
        $text = [regex]::Replace($text, [regex]::Escape($t.Full), $t.Label.Replace('$', '$$'), [Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }
    return $text
}

function Same-Path([string]$a, [string]$b) {
    return [string]::Equals($a.Trim().TrimEnd('\'), $b.Trim().TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)
}

function Find-MpCmdRun {
    $best = $null
    $bestVersion = $null
    $platform = Join-Path $env:ProgramData 'Microsoft\Windows Defender\Platform'
    if (Test-Path -LiteralPath $platform) {
        foreach ($d in @(Get-ChildItem -LiteralPath $platform -Directory -ErrorAction SilentlyContinue)) {
            $v = $null
            if (-not [Version]::TryParse(($d.Name -replace '-.*$', ''), [ref]$v)) { continue }   # 4.18.26110.5-0; not CurrentVersion or Temp
            $exe = Join-Path $d.FullName 'MpCmdRun.exe'
            if ((Test-Path -LiteralPath $exe) -and ($null -eq $bestVersion -or $v -gt $bestVersion)) { $best = $exe; $bestVersion = $v }
        }
    }
    if ($best) { return $best }
    $exe = Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe'
    if (Test-Path -LiteralPath $exe) { return $exe }
    return $null
}

# runs MpCmdRun; its exit code and every line it wrote (Windows PowerShell 5.1 would stop on a line written to the error stream under 'Stop')
function Invoke-Mp([string]$exe, [string[]]$arguments) {
    $ErrorActionPreference = 'Continue'
    $lines = @(& $exe @arguments 2>&1 | ForEach-Object { [string]$_ })
    return @{ Code = $LASTEXITCODE; Lines = $lines }
}

# why Defender cannot stand for a home PC's Defender here; nothing means it can
function Get-Refusal($s, $p) {
    $why = @()
    if ($s.AMServiceEnabled -ne $true) { $why += "Defender's service is not running (AMServiceEnabled is not True): another antivirus may be in charge" }
    if ($s.AntivirusEnabled -ne $true) { $why += 'Defender antivirus is off (AntivirusEnabled is not True)' }
    if (-not [string]$s.AMRunningMode) { $why += "Defender's platform here ($($s.AMProductVersion)) is too old to say whether it is this PC's antivirus: update Windows and Defender, then run this again" }
    elseif ([string]$s.AMRunningMode -cne 'Normal') { $why += "Defender is not this PC's antivirus: its running mode is '$($s.AMRunningMode)', not Normal (another antivirus in charge makes it passive or turns it off)" }
    if ($s.RealTimeProtectionEnabled -ne $true) { $why += 'real-time protection is off' }
    if ("$($p.MAPSReporting)" -ne '2') { $why += "cloud-delivered protection is off (MAPSReporting is '$($p.MAPSReporting)', not 2)" }
    if (@('1', '3') -notcontains "$($p.SubmitSamplesConsent)") { $why += "samples are not sent automatically (SubmitSamplesConsent is '$($p.SubmitSamplesConsent)', not 1 or 3), which turns block at first sight off" }
    if ($p.DisableBlockAtFirstSeen -ne $false) { $why += "block at first sight is turned off (DisableBlockAtFirstSeen is '$($p.DisableBlockAtFirstSeen)', not False)" }
    return $why
}

# what one scan's output says: Clean, Detected (with the threat names it gives) or Error
function Read-Scan([string]$target, [string[]]$lines, [int]$exitCode) {
    $threats = @()
    $found = 0
    $clean = $false
    foreach ($l in $lines) {
        if ($l -match '^\s*Threat\s*:\s*(.+?)\s*$') { $threats += $Matches[1] }
        elseif ($l -match '^\s*Scanning (.+) found (\d+) threats?\b') { if ([int]$Matches[2] -gt $found) { $found = [int]$Matches[2] } }
        elseif ($l -match '^\s*Scanning (.+) found no threats\.?\s*$') { if (Same-Path $Matches[1] $target) { $clean = $true } }
    }
    if ($threats.Count -gt 0 -or $found -gt 0) { return @{ Result = 'Detected'; Threats = $threats; Found = $found } }
    if ($exitCode -eq 0 -and $clean) { return @{ Result = 'Clean'; Threats = @(); Found = 0 } }
    return @{ Result = 'Error'; Threats = @(); Found = 0 }
}

function Add-Settings($s, $p) {
    $when = $s.AntivirusSignatureLastUpdated
    if ($when -is [DateTime]) { $when = $when.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ') }
    $record.Add("Defender: platform $($s.AMProductVersion), engine $($s.AMEngineVersion), security intelligence $($s.AntivirusSignatureVersion) (updated $when)")
    $record.Add("Settings: running mode $($s.AMRunningMode); real-time protection $($s.RealTimeProtectionEnabled); cloud-delivered protection (MAPSReporting) $($p.MAPSReporting); samples (SubmitSamplesConsent) $($p.SubmitSamplesConsent); potentially unwanted apps (PUAProtection) $($p.PUAProtection); block at first sight turned off (DisableBlockAtFirstSeen) $($p.DisableBlockAtFirstSeen); tamper protection $($s.IsTamperProtected)")
}

# opens every file of a path for reading, so that no other program can lock, change or remove it: the open files, and those that could not be opened
function Open-Files([string]$path) {
    $files = @(if (Test-Path -LiteralPath $path -PathType Leaf) { $path } else { [IO.Directory]::GetFiles($path, '*', [IO.SearchOption]::AllDirectories) })
    $held = @()
    $shut = @()
    foreach ($f in $files) {
        try { $held += [IO.File]::Open($f, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read) }
        catch { $shut += $f }
    }
    return @{ Files = $files; Held = $held; Shut = $shut }
}

# why a clean answer for this path does not stand; nothing means it does
function Get-Gap([string]$path, $open) {
    if ($open.Files.Count -eq 0) { return 'there is no file in it' }
    if ($open.Shut.Count -gt 0) { return "$($open.Shut.Count) could not be opened, so Defender may have passed over it: $($open.Shut[0])" }
    if (Test-Path -LiteralPath $path -PathType Container) {
        $new = @([IO.Directory]::GetFiles($path, '*', [IO.SearchOption]::AllDirectories) | Where-Object { $open.Files -notcontains $_ })
        if ($new.Count -gt 0) { return "a file came while it was scanned: $($new[0])" }
    }
    return $null
}

# a detected file is blocked by real-time protection, so the record says so where its hash would be
function Read-Hash([string]$file) {
    try { return (Get-FileHash -LiteralPath $file -Algorithm SHA256 -ErrorAction Stop).Hash }
    catch { return 'SHA-256 not read (Defender may be blocking the file)' }
}

function Write-Record {
    $record.Insert(1, "Result: $verdict")
    $dir = Split-Path -Parent ([IO.Path]::GetFullPath($Out))
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
    [IO.File]::WriteAllText([IO.Path]::GetFullPath($Out), (($record -join "`r`n") + "`r`n"), (New-Object Text.UTF8Encoding $false))
}

$record.Add('Microsoft Defender check of the release files (sgc-labs/PuddleJumper#3, tools\Test-Defender.ps1)')
$record.Add('Time: ' + [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'))
try {
    if ($Label.Count -gt 0 -and $Label.Count -ne $Path.Count) { throw "-Label gives $($Label.Count) names for $($Path.Count) paths." }
    for ($i = 0; $i -lt $Path.Count; $i++) {
        if (-not (Test-Path -LiteralPath $Path[$i])) { throw "There is no file or folder $($Path[$i])." }
        $full = (Resolve-Path -LiteralPath $Path[$i]).Path
        $name = if ($Label.Count -gt 0) { $Label[$i] } else { Split-Path -Leaf $full }
        $targets += [pscustomobject]@{ Full = $full; Label = $name; Open = $null }
    }
    try {
        $os = Get-CimInstance Win32_OperatingSystem
        $record.Add("Windows: $($os.Caption) $($os.Version)")
    } catch { $record.Add('Windows: not read') }

    $exe = if ($MpCmdRun) { $MpCmdRun } else { Find-MpCmdRun }
    if (-not $exe -or -not (Test-Path -LiteralPath $exe)) { throw 'MpCmdRun.exe is not on this PC (neither in ProgramData\Microsoft\Windows Defender\Platform nor in Program Files\Windows Defender): Microsoft Defender is not here to check with.' }
    $live = -not $Status
    try {
        if (-not $Status) { $Status = Get-MpComputerStatus }
        if (-not $Preference) { $Preference = Get-MpPreference }
    } catch { throw "Microsoft Defender did not answer ($($_.Exception.Message.Trim())): it is off, or another antivirus is in charge." }
    $why = @(Get-Refusal $Status $Preference)
    if ($why.Count -gt 0) {
        Add-Settings $Status $Preference
        throw ("Defender here is not as on a home PC that uses it, so its verdict would not stand for theirs: " + ($why -join '; ') + '.')
    }

    $update = Invoke-Mp $exe @('-SignatureUpdate')
    if ($update.Code -ne 0) {
        $record.Add("Update: MpCmdRun -SignatureUpdate ended with exit code $($update.Code)")
        $record.Add('Defender said:')
        foreach ($l in $update.Lines) { $record.Add('  ' + (Hide $l)) }
        throw "Defender's security intelligence could not be updated (MpCmdRun -SignatureUpdate, exit code $($update.Code)): a scan with old definitions proves nothing."
    }
    $record.Add('Update: MpCmdRun -SignatureUpdate ended with exit code 0')
    if ($live) { $Status = Get-MpComputerStatus }   # the versions after the update
    Add-Settings $Status $Preference
    $record.Add('Scan: MpCmdRun -Scan -ScanType 3 -File <each path> -DisableRemediation')

    $results = @()
    foreach ($t in $targets) { $t.Open = Open-Files $t.Full }   # all of them until the end, so the hashes below are of what was scanned
    foreach ($t in $targets) {
        Write-Host "Defender is scanning $($t.Label)..."
        $scan = Invoke-Mp $exe @('-Scan', '-ScanType', '3', '-File', $t.Full, '-DisableRemediation')
        $gap = Get-Gap $t.Full $t.Open
        $read = Read-Scan $t.Full $scan.Lines $scan.Code
        $read.Why = "Defender's output was not a clean result (exit code $($scan.Code))"
        if ($read.Result -eq 'Clean' -and $gap) { $read = @{ Result = 'Error'; Threats = @(); Found = 0; Why = $gap } }
        $results += [pscustomobject]@{ Target = $t; Code = $scan.Code; Lines = $scan.Lines; Read = $read }
    }

    $detected = @($results | Where-Object { $_.Read.Result -eq 'Detected' })
    $failed = @($results | Where-Object { $_.Read.Result -eq 'Error' })
    if ($detected.Count -gt 0) { $verdict = 'DETECTED'; $code = 1 }
    elseif ($failed.Count -gt 0) { $verdict = 'NOT CHECKED'; $code = 2 }
    else { $verdict = 'PASS'; $code = 0 }

    $record.Add('')
    $record.Add('Scanned:')
    foreach ($r in $results) {
        $what = switch ($r.Read.Result) {
            'Clean' { 'no threats' }
            'Detected' { if ($r.Read.Threats.Count -gt 0) { 'DETECTED: ' + (($r.Read.Threats | Select-Object -Unique) -join ', ') } else { "DETECTED: $($r.Read.Found) (no name in Defender's output; see below)" } }
            default { 'NOT CHECKED: ' + (Hide $r.Read.Why) + '; see below' }
        }
        $record.Add("- $($r.Target.Label): $what")
    }
    foreach ($r in $failed) { $record.Add("Why: $($r.Target.Label): " + (Hide $r.Read.Why)) }
    $record.Add('')
    $record.Add('Files scanned, with their SHA-256:')
    foreach ($t in $targets) {
        if (Test-Path -LiteralPath $t.Full -PathType Leaf) {
            $record.Add("$(Read-Hash $t.Full)  $($t.Label)")
        } else {
            foreach ($f in @(Get-ChildItem -LiteralPath $t.Full -Recurse -File | Sort-Object FullName)) {
                $record.Add("$(Read-Hash $f.FullName)  $(Hide $f.FullName)")
            }
        }
    }
    $record.Add('')
    foreach ($r in $results) {
        $record.Add("Defender said, scanning $($r.Target.Label) (exit code $($r.Code)):")
        foreach ($l in $r.Lines) { if ($l.Trim()) { $record.Add('  ' + (Hide $l)) } }
    }

    foreach ($r in $results) {
        $colour = if ($r.Read.Result -eq 'Clean') { 'Green' } else { 'Red' }
        Write-Host ("$($r.Target.Label): " + $(if ($r.Read.Result -eq 'Clean') { 'no threats' } elseif ($r.Read.Result -eq 'Detected') { 'DETECTED ' + (($r.Read.Threats | Select-Object -Unique) -join ', ') } else { 'not checked: see the record' })) -ForegroundColor $colour
    }
} catch {
    $verdict = 'NOT CHECKED'
    $code = 2
    $record.Add('Why: ' + (Hide $_.Exception.Message))
    Write-Host (Hide $_.Exception.Message) -ForegroundColor Red
} finally {
    foreach ($t in $targets) { if ($t.Open) { foreach ($h in $t.Open.Held) { $h.Dispose() } } }
}
Write-Record
switch ($code) {
    0 { Write-Host "Microsoft Defender found nothing. Record: $Out" -ForegroundColor Green }
    1 { Write-Host "Microsoft Defender found something: the release stops. Record: $Out" -ForegroundColor Red }
    default { Write-Host "The Microsoft Defender check could not be made: the release stops. Record: $Out" -ForegroundColor Red }
}
exit $code
