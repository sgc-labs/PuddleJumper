# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Invoke-VirusTotal.ps1 - the release's antivirus check on VirusTotal (issue #3): each file is looked up by its SHA-256, uploaded only if VirusTotal does
# not have it, waited for until its analysis is "completed", and every engine that flags it is listed. With -Comment, each file's page gets one comment
# saying what the file is and where it comes from (not again if it already has that comment). With -Rescan, a file VirusTotal already has is scanned again
# (its Reanalyse), so the verdicts are today's: use it for a release, and after an antivirus company has answered a false-positive report. The free
# API's rescans can wait in VirusTotal's queue for hours: one still waiting after -WaitMinutes shows the file's last scan, and the Scanned column says when.
# Only release files: an upload is shared with the security companies, so test builds stay off VirusTotal.
# VirusTotal does not remove detections: each company is asked itself (contacts: https://docs.virustotal.com/docs/contributors).
# The API key is read from the user environment variable VT_API_KEY and is never printed, written anywhere or put on a program's command line (curl.exe
# gets it through its standard input). Set it once, in PowerShell 7:
#   [Environment]::SetEnvironmentVariable('VT_API_KEY', (Read-Host 'VirusTotal API key' -MaskInput), 'User')
# The free Public API allows 4 requests a minute and 500 a day, so every request waits until 15.5 s after the last one; uploads go through curl.exe
# (in Windows since Windows 10 1803), and files over 32 MB through the upload URL VirusTotal gives for them. An upload is shared with the security companies.
# Usage: .\tools\Invoke-VirusTotal.ps1 -Path <files and folders> [-Version 0.9.0] [-Comment] [-Rescan] [-Out report.md] [-WaitMinutes 40]
# Exit code: 0 nothing is flagged, 2 at least one engine flags a file, 1 it could not finish.
param(
    [Parameter(Mandatory)][string[]]$Path,
    [string]$Version,
    [switch]$Comment,
    [switch]$Rescan,
    [string]$Out,
    [int]$WaitMinutes = 40
)
$ErrorActionPreference = 'Stop'
$api = 'https://www.virustotal.com/api/v3'
$repoUrl = 'https://github.com/sgc-labs/PuddleJumper'
$key = [Environment]::GetEnvironmentVariable('VT_API_KEY', 'User')
if (-not $key) { Write-Host 'VT_API_KEY is not set for this Windows user: see the top of this script.' -ForegroundColor Red; exit 1 }
if ($Comment -and -not $Version) { Write-Host '-Comment needs -Version, which the comment names.' -ForegroundColor Red; exit 1 }

# what each program is, for the comment
$roles = @{
    'PuddleJumper.App.exe'             = 'the app'
    'PuddleJumper.Elevated.exe'        = 'the launcher that starts its administrator helper'
    'PuddleJumper.Elevated.Helper.exe' = 'its administrator helper'
    'sgc-snowflake.exe'                = "its proxy program, built on the Tor Project's Snowflake code"
    'PuddleJumper.Setup.exe'           = 'its setup window'
}

$script:last = [DateTime]::MinValue
function Wait-Turn {
    $wait = 15.5 - ([DateTime]::UtcNow - $script:last).TotalSeconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]($wait * 1000)) }
    $script:last = [DateTime]::UtcNow
}

# One request. Returns the parsed answer, or $null for 404 (VirusTotal does not have it). Anything else stops the script, naming the status, never the key.
function Invoke-Vt([string]$Method, [string]$Uri, [string]$Body) {
    Wait-Turn
    try {
        if ($Body) { return Invoke-RestMethod -Method $Method -Uri $Uri -Headers @{ 'x-apikey' = $key } -ContentType 'application/json' -Body $Body -TimeoutSec 120 }
        return Invoke-RestMethod -Method $Method -Uri $Uri -Headers @{ 'x-apikey' = $key } -TimeoutSec 120
    } catch {
        $code = 0
        if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
        if ($code -eq 404) { return $null }
        throw "VirusTotal answered $code to $Method $(($Uri -split '\?')[0])"
    }
}

function Send-File([IO.FileInfo]$File) {
    $url = "$api/files"
    if ($File.Length -gt 32MB) { $url = (Invoke-Vt GET "$api/files/upload_url").data }
    Wait-Turn
    # The key goes to curl through its standard input (-H @- reads the header from there), never on its command line, which any program on this PC can read (#227).
    # No quotes inside file=@...: Windows PowerShell 5.1 drops them, and curl takes the spaces as they are.
    $answer = "x-apikey: $key" | & curl.exe -sS --max-time 3600 -H '@-' -F "file=@$($File.FullName)" $url 2>&1 | Out-String
    try { $parsed = $answer | ConvertFrom-Json } catch { $parsed = $null }
    if (-not $parsed -or -not $parsed.data.id) { throw "VirusTotal did not take $($File.Name): $($answer.Substring(0, [Math]::Min(200, $answer.Length)))" }
    return $parsed.data.id
}

function Get-Flags($Results) {
    @($Results.PSObject.Properties | Where-Object { $_.Value.category -eq 'malicious' -or $_.Value.category -eq 'suspicious' } | ForEach-Object { "$($_.Name): $($_.Value.result)" })
}

try {
    $files = @(foreach ($p in $Path) {
        $item = Get-Item -LiteralPath $p
        if ($item.PSIsContainer) { Get-ChildItem -LiteralPath $item.FullName -File } else { $item }
    })
    if ($files.Count -eq 0) { throw 'No files given.' }
    Write-Host "$($files.Count) file(s); about $([Math]::Ceiling($files.Count * 3 * 15.5 / 60)) minutes at the free API's 4 requests a minute, plus the analyses."

    $work = foreach ($f in $files) {
        $sha = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $known = Invoke-Vt GET "$api/files/$sha"
        $analysis = $null
        if ($known -and @($known.data.attributes.last_analysis_results.PSObject.Properties).Count -gt 0) {
            if ($Rescan) { $analysis = (Invoke-Vt POST "$api/files/$sha/analyse").data.id; Write-Host "$($f.Name): VirusTotal has it; scanning again" }
            else { Write-Host "$($f.Name): VirusTotal has it" }
        }
        else { $analysis = Send-File $f; Write-Host "$($f.Name): uploaded ($([Math]::Round($f.Length / 1MB, 1)) MB)" }
        [pscustomobject]@{ File = $f; Sha = $sha; Analysis = $analysis; Known = [bool]$known }
    }

    # An upload must finish: there is no earlier scan to show. A rescan may not (the free API's reanalyses can wait in the queue for hours):
    # then the file's last finished scan is shown, with its date.
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    foreach ($w in @($work | Where-Object Analysis)) {
        do {
            $a = Invoke-Vt GET "$api/analyses/$($w.Analysis)"
            $status = $a.data.attributes.status
            if ($status -ne 'completed' -and (Get-Date) -gt $deadline) {
                if (-not $w.Known) { throw "The analysis of $($w.File.Name) was still '$status' after $WaitMinutes minutes." }
                Write-Host "$($w.File.Name): the new scan is still '$status'; its last scan is shown" -ForegroundColor Yellow
                break
            }
        } while ($status -ne 'completed')
        if ($status -eq 'completed') { Write-Host "$($w.File.Name): analysed" }
    }

    $flagged = $false
    $rows = foreach ($w in $work) {
        $attr = (Invoke-Vt GET "$api/files/$($w.Sha)").data.attributes
        $flags = Get-Flags $attr.last_analysis_results
        if ($flags.Count -gt 0) { $flagged = $true }
        $engines = @($attr.last_analysis_results.PSObject.Properties).Count
        $by = ''
        if ($flags.Count -gt 0) { $by = $flags -join '; ' }
        $scanned = [DateTimeOffset]::FromUnixTimeSeconds([long]$attr.last_analysis_date).UtcDateTime.ToString('d MMM yyyy HH:mm') + ' UTC'
        "| ``$($w.File.Name)`` | $($flags.Count) of $engines | $by | $scanned | [report](https://www.virustotal.com/gui/file/$($w.Sha)) |"
        if ($Comment) {
            $part = 'The installer of'
            if ($w.File.Name -notlike 'PuddleJumperSetup-*.exe') { $role = $roles[$w.File.Name]; if (-not $role) { $role = 'a program' }; $part = "$($w.File.Name): $role, part of" }
            $text = "$part Puddle Jumper $Version, a free, open-source Windows app from SGC Labs that runs a Tor Snowflake proxy to help people get past internet censorship. Source code and releases: $repoUrl . Each release lists the SHA-256 of every file in SHA256SUMS.txt."
            if ($text.Contains('#')) { throw 'A comment may not hold #: VirusTotal makes each #word a tag.' }
            $had = Invoke-Vt GET "$api/files/$($w.Sha)/comments?limit=40"
            if (@($had.data | Where-Object { $_.attributes.text -eq $text }).Count -gt 0) { Write-Host "$($w.File.Name): already has the comment" }
            else {
                $body = @{ data = @{ type = 'comment'; attributes = @{ text = $text } } } | ConvertTo-Json -Depth 4
                $null = Invoke-Vt POST "$api/files/$($w.Sha)/comments" $body
                Write-Host "$($w.File.Name): comment posted"
            }
        }
    }
    $report = @("VirusTotal, $((Get-Date).ToString('d MMM yyyy'))", '', '| File | Flagged | By | Scanned | |', '|---|---|---|---|---|') + $rows
    $report | ForEach-Object { Write-Host $_ }
    if ($Out) { [IO.File]::WriteAllText([IO.Path]::GetFullPath($Out), (($report -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false)) }
    if ($flagged) { exit 2 }
    exit 0
} catch {
    Write-Host "Not finished: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
