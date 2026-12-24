# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Tries a published Puddle Jumper, which is built for x64, on GitHub's Windows 11 on Arm machine (#115, .github\workflows\arm-trial.yml). It runs nowhere else:
it installs and removes Puddle Jumper and changes the firewall.

.DESCRIPTION
The setup file comes from the release's own page and must have the SHA-256 the release's SHA256SUMS.txt gives. The steps are taken by the shared library's guest
scripts (lib\sgc-shared\tools\lifecycle) and judged by its rules (SgcLifecycle.psm1, with docs\audit\lifecycle.json), as in the installer test of a release;
ArmTrial.psm1 has the steps (Get-ArmTrialPlan) and judges what is this trial's own.

Each step says pass, fail, or could not be tried. Only a run in which every step passed ends well.

What is shared: a firewall rule blocks the sharing program from every address, as in the installer test, but for one step. 'broker' lets it out until it has
reached the Tor Project's broker once, eight minutes at most, and then blocks it again. In that time it is a real proxy, and the broker may send it a person.

What it writes names no address: every line goes through the shared library's Hide-Address, and a picture is of the app's window alone.

Exit code: 0 every step passed, 1 a step failed, 2 the trial could not be made, 3 none failed but not every step could be tried. GitHub shows every one but 0 as
a failed run, so the summary says which.
#>
param(
    # the published version, such as 0.9.2
    [Parameter(Mandatory)][string]$Version,
    # where the evidence and the verdict go
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') {
    Write-Host 'This runs only on a machine GitHub made for the run: it installs and removes Puddle Jumper and changes the firewall.' -ForegroundColor Red
    exit 2
}

trap { if (Get-Command Stop-Trial -ErrorAction SilentlyContinue) { Stop-Trial "$($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))" }; Write-Host "The trial could not be made, so it says nothing about Puddle Jumper (line $($_.InvocationInfo.ScriptLineNumber))."; exit 2 }
$root = Split-Path -Parent $PSScriptRoot
$library = Join-Path $root 'lib\sgc-shared\tools'
$guest = Join-Path $library 'lifecycle\Lifecycle-Guest.ps1'
$guestSharing = Join-Path $library 'lifecycle\Lifecycle-Sharing.ps1'
Import-Module (Join-Path $library 'SgcLifecycle.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'InstallerOnRunner.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'ArmTrial.psm1') -Force
$ps51 = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
$utf8 = New-Object Text.UTF8Encoding $false

# the shared library's own Hide-Address, taken out of its script, which cannot be loaded without running it
$found = [Management.Automation.Language.Parser]::ParseFile($guestSharing, [ref]$null, [ref]$null).Find({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] -and $a.Name -eq 'Hide-Address' }, $true)
if (-not $found) { Write-Host 'The shared library has no Hide-Address, so nothing could be written safely.' -ForegroundColor Red; exit 2 }
. ([scriptblock]::Create($found.Extent.Text))
function Hide-Machine([string]$Text) { (Hide-Address $Text) -replace [regex]::Escape($env:COMPUTERNAME), '[computer]' }
function Say([string]$Text) { Write-Host (Hide-Machine $Text) }
function Stop-Trial([string]$Why) {
    # about the trial, not about Puddle Jumper: no verdict is given
    $said = Hide-Machine "The trial could not be made, so it says nothing about Puddle Jumper: $Why"
    Write-Host $said
    if ($env:GITHUB_STEP_SUMMARY) { [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, "$($said -replace '<', '&lt;')`n", $utf8) }
    exit 2
}

$config = Get-Content -LiteralPath (Join-Path $root 'docs\audit\lifecycle.json') -Raw | ConvertFrom-Json
$problem = Get-ArmVersionProblem $Version $config
if ($problem) { Stop-Trial $problem }
$service = [string]@($config.sharing.services)[0]
$program = [Environment]::ExpandEnvironmentVariables([string]$config.sharing.block)
$folder = Split-Path -Parent $program
$conf = Join-Path $folder 'snowflake.conf'
$homeRule = 'SgcLabs-SgcSnowflake-HomeNetwork'
$block = 'RunnerTest-Block'
$run = Join-Path $env:RUNNER_TEMP 'pj-arm'
$seen = Join-Path $run 'out'
New-Item -ItemType Directory -Force -Path $run, $seen, $Out | Out-Null

$plan = Get-ArmTrialPlan
$results = New-Object System.Collections.Generic.List[object]
$notes = New-Object System.Collections.Generic.List[string]
$os = Get-CimInstance Win32_OperatingSystem
$windows = "$($os.Caption) on Arm (build $($os.BuildNumber))"

# What was seen, without addresses: the guest scripts' records and the installer's logs. Their pictures show the whole desktop, so they stay here.
function Save-Evidence {
    foreach ($f in @(Get-ChildItem -LiteralPath $seen -File | Where-Object { $_.Extension -in '.json', '.log' })) {
        # Windows Installer writes its log as UTF-16 with a mark, the others are UTF-8: the reader goes by the mark
        try { [IO.File]::WriteAllText((Join-Path $Out $f.Name), (Hide-Machine ([IO.File]::ReadAllText($f.FullName))), $utf8) } catch { Say "$($f.Name) could not be kept: $($_.Exception.Message)" }
    }
    $v = Get-ArmVerdict $plan $results
    [IO.File]::WriteAllText((Join-Path $Out 'result.json'), (Hide-Machine (@{ version = $Version; windows = $windows; verdict = $v.verdict; steps = $v.steps; notes = $notes.ToArray() } | ConvertTo-Json -Depth 5)), $utf8)
}

# Takes one step. Its script gives one result; an error of the trial's own is 'not tried', never a pass.
function Invoke-Step([string]$Id, [scriptblock]$Do) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    $r = try { & $Do } catch { New-ArmResult 'not tried' "the trial's own error: $($_.Exception.Message)" }
    if (@($r).Count -ne 1 -or $r.result -isnot [string]) { $r = New-ArmResult 'not tried' 'the trial gave no single result for this step' }
    $results.Add([pscustomobject]@{ step = $Id; result = $r.result; why = (Hide-Machine $r.why); seconds = [int]$t.Elapsed.TotalSeconds })
    Say "$($r.result.ToUpperInvariant())  $($plan[$Id])$(if ($r.why) { ": $($r.why)" })"
    Save-Evidence
}
function Test-Passed([string]$Id) { [bool]@($results | Where-Object { $_.step -ceq $Id -and $_.result -ceq 'pass' }).Count }
function Join-Problems($Problems) { $p = @($Problems | Where-Object { $_ }); if ($p.Count) { New-ArmResult 'fail' ($p -join '; ') } else { New-ArmResult 'pass' '' } }

# --- the machine and the published file ------------------------------------------------------------------------------------------
$setup = Join-Path $run 'setup.exe'
$hash = ''
Invoke-Step 'machine' {
    $facts = [pscustomobject]@{ architecture = [int]@(Get-CimInstance Win32_Processor)[0].Architecture; productType = [int]$os.ProductType; build = [int]$os.BuildNumber }
    $wrong = @(Get-ArmMachineProblem $facts)
    if ($wrong.Count) { return New-ArmResult 'not tried' ($wrong -join '; ') }
    $name = "PuddleJumperSetup-$Version.exe"
    $from = "https://github.com/sgc-labs/PuddleJumper/releases/download/puddle-jumper-v$Version"
    $sums = Join-Path $run 'SHA256SUMS.txt'
    foreach ($f in @(@("$from/SHA256SUMS.txt", $sums), @("$from/$name", $setup))) {
        foreach ($try in 1..3) { try { Invoke-WebRequest -Uri $f[0] -OutFile $f[1] -UseBasicParsing; break } catch { if ($try -eq 3) { return New-ArmResult 'not tried' "$($f[0]) could not be downloaded: $($_.Exception.Message)" }; Start-Sleep -Seconds 10 } }
    }
    $listed = Get-ListedHash ([IO.File]::ReadAllText($sums)) $name
    if (-not $listed) { return New-ArmResult 'not tried' "the release's SHA256SUMS.txt does not give $name one SHA-256" }
    $script:hash = Get-LifecycleSha256 $setup
    if ($hash -ne $listed) { return New-ArmResult 'not tried' "$name has SHA-256 $hash, and the release's SHA256SUMS.txt says $listed" }
    Say "$name, SHA-256 $hash, on $windows."
    New-ArmResult 'pass' ''
}
if (-not (Test-Passed 'machine')) { Stop-Trial "$($results[0].why)" }

$uac = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
$notes.Add("User Account Control on this machine: EnableLUA $($uac.EnableLUA), ConsentPromptBehaviorAdmin $($uac.ConsentPromptBehaviorAdmin). Where it is off, Windows' permission prompt was not tried.")
# with a prompt nobody can answer, a setting and Start sharing would fail for the machine's reason
$noPermission = if ([int]$uac.EnableLUA -ne 0 -and [int]$uac.ConsentPromptBehaviorAdmin -ne 0) { "Windows asks for permission on this machine, and nobody is there to answer" } else { '' }
$six = [bool]@(Get-NetIPAddress -AddressFamily IPv6 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -match '^[23]' }).Count
$notes.Add($(if ($six) { 'This machine has a public IPv6 address.' } else { 'This machine has no public IPv6 address: the firewall rule was read for IPv6, and sharing over IPv6 was not tried.' }))

# --- the run's folder, as the guest scripts read it --------------------------------------------------------------------------------
[IO.File]::WriteAllText((Join-Path $run 'files.json'), (@{ installer = 'setup.exe' } | ConvertTo-Json), $utf8)
$about = [pscustomobject]@{ expectedVersion = $Version; installer = [pscustomobject]@{ name = 'setup.exe'; sha256 = $hash } }
function Copy-Config { $config | ConvertTo-Json -Depth 12 | ConvertFrom-Json }
# emulated programs start more slowly, so each wait is longer than in the installer test
function Set-GuestConfig($Config, [int]$WindowSeconds = 300) {
    $Config | Add-Member -NotePropertyName quietSeconds -NotePropertyValue 600 -Force
    $Config | Add-Member -NotePropertyName windowSeconds -NotePropertyValue $WindowSeconds -Force
    $Config.app.startSeconds = 60
    [IO.File]::WriteAllText((Join-Path $run 'config.json'), ($Config | ConvertTo-Json -Depth 12), $utf8)
}
Set-GuestConfig (Copy-Config)
function Invoke-Guest([string]$Script, [string]$Action, [string]$Step) {
    $said = @(& $ps51 -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $Script -Action $Action -Run $run -Step $Step -Allowed $env:COMPUTERNAME 2>&1 | ForEach-Object { [string]$_ })
    if ($LASTEXITCODE -ne 0) { throw "the guest script's $Action ended with $LASTEXITCODE`: $((@($said | Select-Object -First 4)) -join ' ')" }
}
function Read-Seen([string]$Name) { [IO.File]::ReadAllText((Join-Path $seen $Name)) | ConvertFrom-Json }
# one job of the installer test, and the shared library's word on it
function Invoke-Job([string]$Id, [string]$Category, [string]$Action, [string]$Expect, $JudgeBy = $config, [string]$Phase = 'R', [bool]$Damage = $false) {
    $step = [pscustomobject]@{ Id = $Id; Phase = $Phase; Name = $Id; Category = $Category; Action = $Action; Rules = ''; Expect = $Expect; Open = $false; OpenedBy = ''; Damage = $Damage }
    if ($Damage) { Invoke-Guest $guest 'damage' $Id }
    if ($Action -ne 'state') { Invoke-Guest $guest $Action $Id }
    if ($Expect -ne 'places-saved') { Invoke-Guest $guest 'state' $Id }
    $judged = Get-LifecycleStepResult $step $about $JudgeBy $seen $env:COMPUTERNAME
    if ($judged.result -eq 'pass') { return }
    if ([string]$judged.why -like 'the state could not be read in full*') { throw [string]$judged.why }   # the machine's, not the app's
    if ([string]$judged.why) { [string]$judged.why } else { 'the judge gave no reason' }
}

# --- the block on the sharing program ------------------------------------------------------------------------------------------------
Set-NetFirewallProfile -All -Enabled True
New-NetFirewallRule -Name $block -DisplayName $block -Direction Outbound -Action Block -Program $program -Profile Any -Enabled True | Out-Null
function Assert-Blocked([string]$Step) {
    Invoke-Guest $guest 'sharing-guard' $Step
    $g = Read-Seen "$Step.guard.json"
    if ($g.ok -ne $true) { throw "the firewall does not block the sharing program ($($g.firewall -join '; ') $($g.error))" }
}
Assert-Blocked 'guard'

function Get-SharingFacts {
    $w = Get-CimInstance Win32_Service -Filter "Name='$service'"
    $stop = Get-Item -LiteralPath (Join-Path $folder 'data\stopped') -ErrorAction SilentlyContinue
    $id = if ($w) { [int]$w.ProcessId } else { 0 }
    [pscustomobject]@{
        service = [bool]$w; found = [bool]$w; account = [string]$w.StartName; state = [string]$w.State; startMode = [string]$w.StartMode; delayed = [bool]$w.DelayedAutoStart; processId = $id
        running = $(if ($id) { [string](Get-Process -Id $id -ErrorAction SilentlyContinue).Path } else { '' })
        machine = $(if (Test-Path -LiteralPath $program) { Get-ProgramMachine ([IO.File]::ReadAllBytes($program)) } else { 'missing' })
        stopFile = [bool]($stop -and $stop.Length -gt 0); stopFileWritten = $(if ($stop) { $stop.LastWriteTimeUtc.ToString('o') } else { '' })
        rules = @(Get-NetFirewallRule -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq $homeRule -or $_.DisplayName -eq $homeRule } | ForEach-Object {
                [pscustomobject]@{ enabled = ([string]$_.Enabled -eq 'True'); direction = [string]$_.Direction; action = [string]$_.Action
                    program = [Environment]::ExpandEnvironmentVariables([string]($_ | Get-NetFirewallApplicationFilter).Program); addresses = @(($_ | Get-NetFirewallAddressFilter).RemoteAddress) }
            })
    }
}

# Whether this session has a desktop a window can be on. Without one a missing window says nothing about the app.
Add-Type -AssemblyName System.Drawing
Add-Type -Namespace ArmTrial -Name N -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr GetShellWindow();
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool GetWindowRect(System.IntPtr window, out RECT rect);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr window);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr GetForegroundWindow();
'@
[void][ArmTrial.N]::SetProcessDPIAware()
function Save-Picture([int]$Left, [int]$Top, [int]$Width, [int]$Height, [string]$Path) {
    # gives how many colours a grid of its points has, the title bar's quarter left out: one is an empty picture
    $b = New-Object Drawing.Bitmap $Width, $Height
    $g = [Drawing.Graphics]::FromImage($b)
    try {
        $g.CopyFromScreen($Left, $Top, 0, 0, $b.Size)
        if ($Path) { $b.Save($Path, [Drawing.Imaging.ImageFormat]::Png) }
        $colours = @{}
        for ($x = 0; $x -lt $Width; $x += [Math]::Max(1, [int]($Width / 40))) { for ($y = [int]($Height / 4); $y -lt $Height; $y += [Math]::Max(1, [int]($Height / 40))) { $colours[$b.GetPixel($x, $y).ToArgb()] = 1 } }
        return $colours.Count
    } finally { $g.Dispose(); $b.Dispose() }
}
$noDesktop = ''
try { if ([ArmTrial.N]::GetShellWindow() -eq [IntPtr]::Zero) { $noDesktop = 'this session has no Windows desktop' } else { $null = Save-Picture 0 0 200 200 '' } } catch { $noDesktop = "this session's screen cannot be seen: $($_.Exception.Message)" }

# --- the steps -----------------------------------------------------------------------------------------------------------------------
Invoke-Step 'clean-start' {
    # nothing is installed yet, so what is found here is the machine's
    $found = @(Invoke-Job 'clean-start' 'install' 'state' 'clean')
    if ($found.Count) { New-ArmResult 'not tried' ($found -join '; ') } else { New-ArmResult 'pass' '' }
}
if (Test-Passed 'clean-start') { Invoke-Step 'install' { Join-Problems (Invoke-Job 'install' 'install' 'quiet-install' 'installed') } }

if (Test-Passed 'install') {
    Invoke-Step 'programs' {
        # the x64 build is what is tried: an Arm64 or missing program would make this another trial
        $wrong = foreach ($p in ([string]$config.app.program), $program) {
            $m = if (Test-Path -LiteralPath $p) { Get-ProgramMachine ([IO.File]::ReadAllBytes($p)) } else { 'missing' }
            if ($m -cne 'x64') { "$p is $m" }
        }
        Join-Problems $wrong
    }

    Invoke-Step 'window' {
        if ($noDesktop) { return New-ArmResult 'not tried' $noDesktop }
        Invoke-Guest $guestSharing 'status' 'window'
        $s = Read-Seen 'window.status-000.json'
        if ($s.window -ne $true) {
            # once more: the first start of an emulated program is its slowest
            Start-Sleep -Seconds 20
            Invoke-Guest $guestSharing 'status' 'window'
            $s = Read-Seen 'window.status-000.json'
        }
        $apps = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match [string]$config.sharing.processPattern })
        if ($s.window -ne $true) { return New-ArmResult 'fail' "no window with a status opened within a minute and a half (the app is $(if ($apps.Count) { 'running' } else { 'not running' }))" }
        if (-not [string]$s.status) { return New-ArmResult 'fail' 'the window opened without a status' }
        $w = @($apps | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero }) | Select-Object -First 1
        if (-not $w) { return New-ArmResult 'fail' 'the window was there and is gone' }
        $r = New-Object ArmTrial.N+RECT
        [void][ArmTrial.N]::SetForegroundWindow($w.MainWindowHandle); Start-Sleep -Seconds 1
        [void][ArmTrial.N]::GetWindowRect($w.MainWindowHandle, [ref]$r)
        if ($r.Right - $r.Left -lt 100 -or $r.Bottom - $r.Top -lt 100) { return New-ArmResult 'fail' 'the window has no size' }
        if ([ArmTrial.N]::GetForegroundWindow() -ne $w.MainWindowHandle) { return New-ArmResult 'not tried' "the window opened and says '$($s.status)', but Windows did not bring it to the front, so no picture was taken" }
        $colours = Save-Picture $r.Left $r.Top ($r.Right - $r.Left) ($r.Bottom - $r.Top) (Join-Path $Out 'main-window.png')
        $w.Refresh()
        if ($w.HasExited) { return New-ArmResult 'fail' 'the app ended after its window opened' }
        if ($colours -lt 4) { return New-ArmResult 'not tried' "the window opened and says '$($s.status)', but its picture is empty, so whether it is drawn is not known" }
        $notes.Add("The app's window said: $($s.status)")
        New-ArmResult 'pass' ''
    }

    # Settings and Start sharing are pressed by the shared guest script, in one go, as docs\audit\lifecycle.json lists the buttons
    $confBefore = if (Test-Path -LiteralPath $conf) { [IO.File]::ReadAllText($conf) } else { '' }
    $started = @('Start sharing was not tried')
    Invoke-Step 'settings' {
        if ($noPermission) { return New-ArmResult 'not tried' $noPermission }
        if ($noDesktop) { return New-ArmResult 'not tried' $noDesktop }
        if (-not @($config.sharing.rules | Where-Object { $_ -match 'ASave=' }).Count) { return New-ArmResult 'not tried' 'docs\audit\lifecycle.json saves no setting' }
        Assert-Blocked 'start'
        $script:started = @(Invoke-Job 'start' 'install' 'set-up-sharing' 'shared')
        $confAfter = if (Test-Path -LiteralPath $conf) { [IO.File]::ReadAllText($conf) } else { '' }
        Get-SettingsResult $confBefore $confAfter @((Read-Seen 'start.run.json').pressed)
    }
    Invoke-Step 'start' {
        if ($noPermission) { return New-ArmResult 'not tried' $noPermission }
        if ($noDesktop) { return New-ArmResult 'not tried' $noDesktop }
        if (@($started) -ccontains 'Start sharing was not tried') { return New-ArmResult 'not tried' 'the step before it ended first' }
        Join-Problems $started
    }
    if (-not (Test-Passed 'start') -and [string](Get-Service -Name $service -ErrorAction SilentlyContinue).Status -eq 'Paused') {
        # so that the sharing program itself is still tried
        try { Resume-Service -Name $service; $notes.Add('Start sharing was not seen to work in the app, so Windows itself was told to continue the service for the next two steps.') } catch { $notes.Add("Windows could not continue the service: $($_.Exception.Message)") }
        Start-Sleep -Seconds 5
    }

    Invoke-Step 'service' { Join-Problems (Get-ArmServiceProblem (Get-SharingFacts) $program) }

    Invoke-Step 'broker' {
        if (-not (Get-SharingFacts).found) { return New-ArmResult 'not tried' 'the service is not there' }
        $port = [regex]::Match([IO.File]::ReadAllText($conf), '(?m)^MetricsPort=([0-9]+)\s*$').Groups[1].Value
        $key = Join-Path $folder 'data\status.key'
        # whether another program on this machine reaches the same two servers (an answer of 500 or more is the server's own trouble, and the sharing program counts it as a failure too)
        $reach = { param($url) foreach ($i in 1..2) { $code = & (Join-Path ([Environment]::SystemDirectory) 'curl.exe') '--silent' '--output' 'NUL' '--max-time' '15' '--write-out' '%{http_code}' $url; if ([string]$code -match '^[1-4][0-9]{2}$') { return $true } }; return $false }
        $page = $null; $since = 0
        try {
            Disable-NetFirewallRule -Name $block
            $since = [Math]::Floor(((Get-Date).ToUniversalTime() - [datetime]'1970-01-01').TotalSeconds)
            Restart-Service -Name $service -Force      # it polls at once, not after the wait that follows a failed try
            $until = (Get-Date).AddMinutes(8)
            do {
                Start-Sleep -Seconds 2
                try { $page = Read-SharingPage (Invoke-WebRequest -Uri "http://127.0.0.1:$port/metrics" -Headers @{ Authorization = "Bearer $([IO.File]::ReadAllText($key).Trim())" } -UseBasicParsing -TimeoutSec 5).Content } catch { }
            } until (($page -and $page.broker -eq 1) -or (Get-Date) -ge $until)
        } finally { try { Enable-NetFirewallRule -Name $block } catch { Stop-Service -Name $service -Force; throw } }
        $brokerOther = $true; $relayOther = $true
        if (-not ($page -and $page.broker -eq 1)) { $brokerOther = & $reach 'https://snowflake-broker.torproject.net/'; $relayOther = & $reach 'https://snowflake.torproject.net/' }
        if ($page) { $notes.Add("The sharing program's own page: state $($page.state), network type $($page.nat), broker $($page.broker), Snowflake server $($page.bridge).") }
        Get-BrokerResult $page $since $brokerOther $relayOther
    }
    try { Assert-Blocked 'guard-again' } catch { Stop-Service -Name $service -Force -ErrorAction SilentlyContinue; throw }

    Invoke-Step 'stop' {
        if ($noDesktop) { return New-ArmResult 'not tried' $noDesktop }
        if ((Get-SharingFacts).state -cne 'Running') { return New-ArmResult 'not tried' 'sharing was not on' }
        # the window driver ends an app's run when sharing is on, so here it runs to its time limit, and what it saw last is judged
        $c = Copy-Config
        $c.sharing.rules = @('AAction=^Stop sharing$'); $c.sharing.started.said = '^Stopped'; $c.sharing.services = @()
        Set-GuestConfig $c 180
        try { Assert-Blocked 'stop'; Invoke-Guest $guest 'set-up-sharing' 'stop' } finally { Set-GuestConfig (Copy-Config) }
        $f = Get-SharingFacts
        Join-Problems (Get-StopProblem (Read-Seen 'stop.run.json') $f.state $f.stopFile)
    }

    Invoke-Step 'start-again' {
        if (-not (Test-Passed 'stop')) { return New-ArmResult 'not tried' 'sharing was not stopped in the app' }
        $c = Copy-Config
        $c.sharing.rules = @('AAction=^Start sharing$'); $c.sharing.started.before = '^Stopped'
        Set-GuestConfig $c
        try { Assert-Blocked 'start-again'; Join-Problems (Invoke-Job 'start-again' 'install' 'set-up-sharing' 'shared' $c) } finally { Set-GuestConfig (Copy-Config) }
    }

    Invoke-Step 'repair' {
        $was = Get-SharingFacts
        $wrong = @(Invoke-Job 'repair' 'repair' 'quiet-repair' 'installed' $config 'R' $true)
        Join-Problems ($wrong + @(Get-RepairProblem $was (Get-SharingFacts)))
    }

    Invoke-Step 'remove' {
        # a quiet removal may leave the window's place in the person's profile and nothing else: the library judges that by a step of its own plan
        $judge = Copy-Config; $phase = 'R'; $wrong = @()
        $places = if ($noDesktop) { $null } else { @(Get-LifecyclePlan $config | Where-Object { $_.Phase -eq 'C' -and $_.Action -eq 'save-places' }) | Select-Object -First 1 }
        if ($places) { $phase = 'C'; $wrong += @(Invoke-Job $places.Id 'uninstall' 'save-places' 'places-saved') }
        elseif ($judge.app.PSObject.Properties.Name -contains 'windowsFile') { $judge.app.PSObject.Properties.Remove('windowsFile') }
        Join-Problems ($wrong + @(Invoke-Job 'remove' 'uninstall' 'quiet-remove' 'clean' $judge $phase))
    }
}

# --- the verdict -----------------------------------------------------------------------------------------------------------------------
Save-Evidence
$verdict = Get-ArmVerdict $plan $results
$lines = @(Format-ArmSummary $verdict $Version $windows $notes.ToArray() | ForEach-Object { Hide-Machine $_ })
$lines | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_STEP_SUMMARY) { [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, (($lines -join "`n") + "`n"), $utf8) }
exit $verdict.exitCode
