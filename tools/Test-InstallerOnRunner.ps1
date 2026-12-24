# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
The installer test on GitHub's Windows machine (#310, .github\workflows\installer.yml): the setup program's silent install, repair, update and removal,
each judged by what is then on the PC. It runs nowhere else: it installs and removes Puddle Jumper, and turns the firewall and Windows' records on.

.DESCRIPTION
The steps are taken by the shared library's guest script, the one the installer test of a release runs in the test machines
(lib\sgc-shared\tools\lifecycle\Lifecycle-Guest.ps1), and judged by its rules (SgcLifecycle.psm1, with docs\audit\lifecycle.json):
  a clean PC; install; repair, with the app's program deleted first; remove; install the published release before this one; update it; remove.
InstallerOnRunner.psm1 adds what an install leaves of sharing, as docs\audit\installer-on-runner.json says it must, and that nobody was contacted.

Nothing is shared from GitHub's machines. Nothing here presses Start sharing. Before the first step a firewall rule blocks the sharing program from every
address, the guest script confirms that rule, and the run stops if it does not or if the firewall is not on. Windows' own record of connections then shows
whether the program tried to reach anyone. A copy of curl.exe, blocked the same way and made to try, and a name looked up show that the record works.

What it does not show: Windows' permission prompt (off on these machines), Windows 10 or 11 (this is Windows Server), the setup window, a standard account,
real sharing, or Microsoft Defender's word (off too, so the setup program is a trial: PjPack trial). It writes no lifecycle record.

Exit code: 0 every step passed, 1 one did not, 2 the test could not be made.
#>
param(
    # the folder tools\Build-RunnerTrial.ps1 made: the trial, and version.txt
    [Parameter(Mandatory)][string]$Trial,
    # where the states, logs and the verdict go
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') {
    Write-Host 'This runs only on a machine GitHub made for the run: it installs and removes Puddle Jumper and changes the firewall.' -ForegroundColor Red
    exit 2
}
function Stop-Test([string]$Why) { Write-Host "The installer test could not be made: $Why" -ForegroundColor Red; exit 2 }
trap {
    # what was seen until then is kept
    if ($vmDir -and (Test-Path -LiteralPath $vmDir)) { Get-ChildItem -LiteralPath $vmDir -File -ErrorAction SilentlyContinue | Copy-Item -Destination $Out -ErrorAction SilentlyContinue }
    Stop-Test "$($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"
}

$root = Split-Path -Parent $PSScriptRoot
$library = Join-Path $root 'lib\sgc-shared\tools'
$guest = Join-Path $library 'lifecycle\Lifecycle-Guest.ps1'
Import-Module (Join-Path $library 'SgcLifecycle.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'InstallerOnRunner.psm1') -Force
. (Join-Path $library 'lifecycle\Get-PreviousRelease.ps1')
$ps51 = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
$utf8 = New-Object Text.UTF8Encoding $false

$setups = @(Get-ChildItem -LiteralPath $Trial -Filter '*-trial.exe' -File -ErrorAction SilentlyContinue)
if ($setups.Count -ne 1) { Stop-Test "$Trial holds $($setups.Count) trials, not one" }
$setupPath = $setups[0].FullName
$version = [IO.File]::ReadAllText((Join-Path $setups[0].DirectoryName 'version.txt')).Trim()
$config = Get-Content -LiteralPath (Join-Path $root 'docs\audit\lifecycle.json') -Raw | ConvertFrom-Json
$mine = Get-Content -LiteralPath (Join-Path $root 'docs\audit\installer-on-runner.json') -Raw | ConvertFrom-Json
$expect = [string]$mine.sharingAfterInstall
# the app is never opened here, so it keeps no window places for a removal to leave
foreach ($p in 'windowsFile', 'openBefore', 'otherSession') { if ($config.app.PSObject.Properties.Name -contains $p) { $config.app.PSObject.Properties.Remove($p) } }
if ([Version]$version -le [Version][string]$config.previous.version) { Stop-Test "the trial is $version, not newer than the published $($config.previous.version), so its update would not be one" }
$service = [string]@($config.sharing.services)[0]
$sharingProgram = [Environment]::ExpandEnvironmentVariables([string]$config.sharing.block)
$sharingFolder = Split-Path -Parent $sharingProgram

# --- the run's folder, as the guest script reads it ----------------------------------------------------------------------------
$run = Join-Path $env:RUNNER_TEMP 'pj-installer'
New-Item -ItemType Directory -Force -Path $run, $Out | Out-Null
$vmDir = Join-Path $run 'out'
Copy-Item -LiteralPath $setupPath -Destination (Join-Path $run 'setup.exe')
$before = Get-PreviousRelease $config.previous (Join-Path $run 'previous') {
    param($url, $to)
    $ProgressPreference = 'SilentlyContinue'
    foreach ($try in 1..3) { try { Invoke-WebRequest -Uri $url -OutFile $to -UseBasicParsing; return } catch { if ($try -eq 3) { throw }; Start-Sleep -Seconds 20 } }
}
# The guest script ends the app's programs at each look, so that the next step starts without them. The sharing program is left alone, or the test itself would
# stop the sharing an install got ready: Get-SharingFacts looks at it here.
$guestConfig = $config | ConvertTo-Json -Depth 12 | ConvertFrom-Json
$guestConfig.owns.processPathPattern = 'PuddleJumper'
if ($sharingProgram -match $guestConfig.owns.processPathPattern) { Stop-Test "the guest script would end $sharingProgram" }
[IO.File]::WriteAllText((Join-Path $run 'config.json'), ($guestConfig | ConvertTo-Json -Depth 12), $utf8)
[IO.File]::WriteAllText((Join-Path $run 'files.json'), (@{ installer = 'setup.exe'; previous = $before.Substring($run.Length).TrimStart('\') } | ConvertTo-Json), $utf8)
$about = [pscustomobject]@{ expectedVersion = $version; installer = [pscustomobject]@{ name = 'setup.exe'; sha256 = (Get-LifecycleSha256 $setupPath) }; previous = [pscustomobject]@{ name = [IO.Path]::GetFileName($before); sha256 = (Get-LifecycleSha256 $before) } }

function Invoke-Guest([string]$Action, [string]$Step) {
    $said = @(& $ps51 -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $guest -Action $Action -Run $run -Step $Step -Allowed $env:COMPUTERNAME 2>&1 | ForEach-Object { [string]$_ })
    if ($LASTEXITCODE -ne 0) { throw "the guest script's $Action ended with $LASTEXITCODE`: $((@($said | Select-Object -First 4)) -join ' ')" }
}

# --- what kind of PC this is --------------------------------------------------------------------------------------------------
$os = Get-CimInstance Win32_OperatingSystem
Write-Host "Testing Puddle Jumper $version (setup program SHA-256 $($about.installer.sha256)) on $($os.Caption) $($os.Version); sharing after an install: $expect."
$uac = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
$rollback = (Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer' -ErrorAction SilentlyContinue).DisableRollback
Write-Host "User Account Control: EnableLUA $($uac.EnableLUA), ConsentPromptBehaviorAdmin $($uac.ConsentPromptBehaviorAdmin). Windows Installer's DisableRollback: $(if ($null -eq $rollback) { 'not set' } else { $rollback })."
foreach ($f in 'C:\', $env:ProgramFiles, $env:ProgramData) { Write-Host ((@(& icacls.exe $f) | Where-Object { $_.Trim() -and $_ -notmatch '^Successfully' }) -join "`n") }

# --- nobody is reached from here -----------------------------------------------------------------------------------------------
$canary = Join-Path $run 'canary\curl.exe'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $canary) | Out-Null
Copy-Item -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'curl.exe') -Destination $canary
Set-NetFirewallProfile -All -Enabled True
if (@(Get-NetFirewallProfile -PolicyStore ActiveStore | Where-Object { [string]$_.Enabled -ne 'True' }).Count) { Stop-Test 'the firewall is not on, so it would not hold the block on the sharing program' }
foreach ($r in @(@('RunnerTest-Block', $sharingProgram), @('RunnerTest-Canary', $canary))) {
    New-NetFirewallRule -Name $r[0] -DisplayName $r[0] -Direction Outbound -Action Block -Program $r[1] -Profile Any -Enabled True | Out-Null
}
Invoke-Guest 'sharing-guard' 'guard'
$guard = Get-Content -LiteralPath (Join-Path $vmDir 'guard.guard.json') -Raw | ConvertFrom-Json
if ($guard.ok -ne $true -or [string]$guard.program -ne $sharingProgram) { Stop-Test "the firewall does not block $sharingProgram ($($guard.error))" }
Write-Host "Blocked from every address before anything is installed: $sharingProgram."

# Windows' record of connections, by its number since its name follows Windows' language, and of names looked up
& auditpol.exe /set '/subcategory:{0CCE9226-69AE-11D9-BED3-505054503030}' /success:enable /failure:enable | Out-Null
if ($LASTEXITCODE -ne 0) { Stop-Test 'Windows would not record connections (auditpol)' }
& wevtutil.exe sl Security /ms:1073741824
if ($LASTEXITCODE -ne 0) { Stop-Test "Windows would not make its record of connections larger (wevtutil, $LASTEXITCODE)" }
& wevtutil.exe sl Microsoft-Windows-DNS-Client/Operational /e:true /ms:268435456
if ($LASTEXITCODE -ne 0) { Stop-Test "Windows would not record the names looked up (wevtutil, $LASTEXITCODE)" }
$from = Get-Date

# The events since $Since of these programs, by the end of each path (the record names the disk its own way)
function Get-Connections([datetime]$Since, [string[]]$Programs) {
    $all = @(Get-WinEvent -FilterHashtable @{ LogName = 'Security'; Id = 5156, 5157; StartTime = $Since } -ErrorAction SilentlyContinue)
    foreach ($e in $all) {
        $d = @{}; foreach ($x in ([xml]$e.ToXml()).Event.EventData.Data) { $d[$x.Name] = [string]$x.'#text' }
        $program = @($Programs | Where-Object { $d.Application -and $d.Application.EndsWith($_.Substring(2), [StringComparison]::OrdinalIgnoreCase) })   # without C:
        if (-not $program.Count) { continue }
        $outbound = $d.Direction -eq '%%14593'
        [pscustomobject]@{ program = $program[0]; id = $e.Id; time = $e.TimeCreated.ToString('o'); address = $(if ($outbound) { $d.DestAddress } else { $d.SourceAddress }); port = $(if ($outbound) { $d.DestPort } else { $d.SourcePort }) }
    }
}
$null = & $canary '--silent' '--max-time' '5' 'https://1.1.1.1/' 2>&1
if ($LASTEXITCODE -eq 0) { Stop-Test 'a program blocked by the same kind of rule reached the internet, so the rule holds nothing' }
$blocked = $false
foreach ($i in 1..15) { if (@(Get-Connections $from $canary | Where-Object { $_.id -eq 5157 }).Count) { $blocked = $true; break }; Start-Sleep -Seconds 2 }
if (-not $blocked) { Stop-Test 'Windows did not record that it blocked a program that was made to try, so nothing shows that the block holds' }
Write-Host 'A blocked copy of curl.exe could not reach the internet, and Windows recorded that it was blocked.'
# a name anyone may look up, which nothing else here does: the same proof for the record of names
$canaryName = 'example.com'
try { $null = [Net.Dns]::GetHostAddresses($canaryName) } catch { Write-Host "$canaryName was not found: $($_.Exception.Message)" }

# --- the steps -----------------------------------------------------------------------------------------------------------------
function Get-SharingFacts {
    $s = Get-Service -Name $service -ErrorAction SilentlyContinue
    $w = if ($s) { Get-CimInstance Win32_Service -Filter "Name='$service'" }
    $stop = Get-Item -LiteralPath (Join-Path $sharingFolder 'data\stopped') -ErrorAction SilentlyContinue
    $log = [string]$config.sharing.supportLog
    $last = ''; $hash = ''
    if (Test-Path -LiteralPath $log) {
        $sha = [Security.Cryptography.SHA256]::Create()
        $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($log)))
        # the newest run of getting sharing ready, and how it ended
        $lines = @(Get-Content -LiteralPath $log)
        for ($i = $lines.Count - 1; $i -ge 0 -and -not $last; $i--) {
            if ($lines[$i] -match '^run .*\bSnowflakeInstall\b') { $last = [string](@($lines[$i..($lines.Count - 1)] | Where-Object { $_ -match '^(end|refused)\b' }) | Select-Object -First 1) }
        }
    }
    [pscustomobject]@{
        serviceName = $service; program = $sharingProgram; service = [bool]$s; status = $(if ($s) { [string]$s.Status } else { '' }); startType = $(if ($s) { [string]$s.StartType } else { '' })
        delayed = $(if ($w) { [bool]$w.DelayedAutoStart } else { $false }); processId = $(if ($w) { [int]$w.ProcessId } else { 0 })
        folderPath = $sharingFolder; folder = [bool](Test-Path -LiteralPath $sharingFolder)
        stopFile = [bool]$stop; stopFileLength = $(if ($stop) { [long]$stop.Length } else { -1 }); stopFileWritten = $(if ($stop) { $stop.LastWriteTimeUtc.ToString('o') } else { '' })
        homeRule = [bool]@(Get-NetFirewallRule -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'SgcLabs-SgcSnowflake-HomeNetwork' -or $_.DisplayName -eq 'SgcLabs-SgcSnowflake-HomeNetwork' }).Count
        running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $(try { [string]$_.Path } catch { '' }) -eq $sharingProgram }).Count
        speedLimit = [bool]@(Get-NetQosPolicy -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'SgcLabs-SgcSnowflake*' }).Count
        settings = [bool](Test-Path -LiteralPath (Join-Path $sharingFolder 'snowflake.conf')); supportLogHash = $hash; supportLogEnd = $last
    }
}
$results = New-Object System.Collections.Generic.List[object]
$facts = $null
foreach ($step in @(Get-RunnerPlan)) {
    Write-Host "--- $($step.Id)"
    $why = @()
    try {
        $was = $facts
        $start = Get-SharingFacts   # for the helper's log
        if ($step.Damage) { Invoke-Guest 'damage' $step.Id }
        if ($step.Action -ne 'state') { Invoke-Guest $step.Action $step.Id }
        $facts = Get-SharingFacts   # before the guest script's look, which ends the app's programs
        Invoke-Guest 'state' $step.Id
        [IO.File]::WriteAllText((Join-Path $vmDir "$($step.Id).sharing.json"), ($facts | ConvertTo-Json), $utf8)
        $judged = Get-LifecycleStepResult $step $about $config $vmDir $env:COMPUTERNAME
        if ($judged.result -ne 'pass') { $why += [string]$judged.why }
        $logged = $expect -ceq 'ready' -and $step.Expect -in 'installed', 'upgraded'   # a step that leaves sharing ready: the helper's log is judged too
        # the release before this one too: since 0.9.2 an install gets sharing ready
        if ($step.Expect -in 'installed', 'previous', 'upgraded') { $why += @(Get-SharingLeftProblem $expect $facts) }
        elseif ($facts.running) { $why += "$sharingProgram is running" }
        if ($logged) { $why += @(Get-HelperLogProblem $step.Category $start $facts) }
        if ($step.Category -eq 'repair') { $why += @(Get-RepairProblem $was $facts) }
        # an install that gets sharing ready is watched for a while: a program that starts by itself does so within minutes
        if ($expect -ceq 'ready' -and $step.Name -eq 'install-quiet' -and -not @($why | Where-Object { $_ }).Count) {
            Write-Host "Watching for $([int]$mine.watchMinutes) minutes whether anyone is contacted."
            Start-Sleep -Seconds (60 * [int]$mine.watchMinutes)
            $facts = Get-SharingFacts
            $why += @(@(Get-SharingLeftProblem $expect $facts) + @(Get-HelperLogProblem $step.Category $start $facts) | Where-Object { $_ } | ForEach-Object { "after $([int]$mine.watchMinutes) minutes: $_" })
        }
    } catch { $why += $_.Exception.Message }
    $why = @($why | Where-Object { $_ })
    $results.Add([pscustomobject]@{ step = $step.Id; result = $(if ($why.Count) { 'fail' } else { 'pass' }); why = ($why -join '; ') })
    Write-Host "$(if ($why.Count) { "FAIL  $($why -join '; ')" } else { 'pass' })"
}

# --- was anyone contacted? ------------------------------------------------------------------------------------------------------
# The canaries, the first things recorded, must be in the very read that is judged: so the record worked, was read, and did not run full since.
$seen = @(Get-Connections $from @($sharingProgram, $canary))
$connections = @($seen | Where-Object { $_.program -eq $sharingProgram })
$lookedUp = @(Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-DNS-Client/Operational'; StartTime = $from } -ErrorAction SilentlyContinue | ForEach-Object { if ($_.Properties.Count) { ([string]$_.Properties[0].Value).TrimEnd('.') } })
$names = @($lookedUp | Where-Object { $_ -match '(^|\.)torproject\.(org|net)$|^stun\.' })
$recorded = [bool]@($seen | Where-Object { $_.program -eq $canary -and $_.id -eq 5157 }).Count
$namesRecorded = $lookedUp -contains $canaryName
Write-Host "Windows' records: $($seen.Count) connections of the sharing program and the blocked copy of curl.exe, $($lookedUp.Count) entries of names."
[IO.File]::WriteAllText((Join-Path $vmDir 'contacts.json'), (@{ recorded = $recorded; namesRecorded = $namesRecorded; connections = $connections; names = $names } | ConvertTo-Json -Depth 4), $utf8)
$why = @(Get-ContactProblem $recorded $namesRecorded $connections $names | Where-Object { $_ })
$results.Add([pscustomobject]@{ step = 'nobody-contacted'; result = $(if ($why.Count) { 'fail' } else { 'pass' }); why = ($why -join '; ') })

# --- the verdict ---------------------------------------------------------------------------------------------------------------
$failed = @($results | Where-Object { $_.result -ne 'pass' })
$lines = @("Installer test of Puddle Jumper $version on $($os.Caption): $(if ($failed.Count) { "$($failed.Count) of $($results.Count) failed" } else { "all $($results.Count) passed" })", '', '| Step | Result | Why |', '|---|---|---|') +
    @($results | ForEach-Object { "| $($_.step) | $($_.result) | $($_.why -replace '\|', '/' -replace '\s+', ' ') |" })
$lines | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, (($lines -join "`n") + "`n"), $utf8) }
[IO.File]::WriteAllText((Join-Path $Out 'result.json'), (@{ version = $version; windows = [string]$os.Caption; sharingAfterInstall = $expect; steps = $results.ToArray() } | ConvertTo-Json -Depth 4), $utf8)
Get-ChildItem -LiteralPath $vmDir -File | Copy-Item -Destination $Out
exit $(if ($failed.Count) { 1 } else { 0 })
