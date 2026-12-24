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

Each step says pass, fail, or could not be tried. Only a run in which every step passed ends well. One step may stay untried: 'no-tray' starts the app while
Windows' first sign-in page is open, and GitHub's machine does not always have that page. The summary then says that the tray fix is not proved.

What is shared: a firewall rule blocks the sharing program from every address, as in the installer test, but for one step. 'broker' lets it out until it has
reached the Tor Project's broker once, eight minutes at most, and then blocks it again. In that time it is a real proxy, and the broker may send it a person.

With -Compare it runs on GitHub's x64 machine, to tell what is Arm's from what is GitHub's. The sharing program is then blocked throughout.

What it writes names no address: every line goes through the shared library's Hide-Address. A picture is of the app's window alone, or, when the app shows none,
of the screen, too small to read.

Exit code: 0 every step passed ('no-tray' may be untried), 1 a step failed, 2 the trial could not be made, 3 none failed but not every step could be tried.
GitHub shows every one but 0 as a failed run, so the summary says which.
#>
param(
    # the published version, such as 0.9.2
    [Parameter(Mandatory)][string]$Version,
    # where the evidence and the verdict go
    [Parameter(Mandatory)][string]$Out,
    # on the x64 machine
    [switch]$Compare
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

$plan = Get-ArmTrialPlan -Compare:$Compare
$results = New-Object System.Collections.Generic.List[object]
$notes = New-Object System.Collections.Generic.List[string]
$os = Get-CimInstance Win32_OperatingSystem
$windows = "$($os.Caption) on $(if ($Compare) { 'x64' } else { 'Arm' }) (build $($os.BuildNumber))"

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
    $wrong = @(Get-ArmMachineProblem $facts -Compare:$Compare)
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
Add-Type -Namespace ArmTrial -Name N -UsingNamespace System.Collections.Generic, System.Text -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
[StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
public class W { public IntPtr Handle; public string Class, Title; public bool Visible, Minimised; public int Cloaked, Left, Top, Width, Height; }
delegate bool Each(IntPtr window, IntPtr data);
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string type, IntPtr title);
[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr window, uint message, IntPtr w, IntPtr l);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
[DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr more);
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
[DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
[DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint which);
[DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr data);
[DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out RECT rect);
[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
[DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr window, StringBuilder text, int size);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr window, StringBuilder text, int size);
[DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int what, out int value, int size);
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ICON {
    public int Size; public IntPtr Window; public uint Id, Flags, Message; public IntPtr Picture;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
    public uint State, StateMask; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
    public uint Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
    public uint InfoFlags; public Guid Item; public IntPtr Balloon;
}
[DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint what, ref ICON icon);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint more, string type, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
[DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
public static bool TakesIcon() {   // an icon of the script's own, taken away at once
    IntPtr w = CreateWindowExW(0, "Static", null, 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    if (w == IntPtr.Zero) { throw new InvalidOperationException("no window could be made for the test icon"); }
    try {
        ICON i = new ICON(); i.Size = Marshal.SizeOf(typeof(ICON)); i.Window = w; i.Id = 1; i.Flags = 1; i.Message = 0x8001;
        bool taken = Shell_NotifyIconW(0, ref i);
        if (taken) { Shell_NotifyIconW(2, ref i); }
        return taken;
    } finally { DestroyWindow(w); }
}
public static IntPtr At(int x, int y) { POINT p; p.X = x; p.Y = y; return GetAncestor(WindowFromPoint(p), 2); }
public static W[] Of(int process) {
    List<W> all = new List<W>();
    EnumWindows(delegate(IntPtr h, IntPtr d) {
        uint owner; GetWindowThreadProcessId(h, out owner);
        if (owner != (uint)process) { return true; }
        StringBuilder c = new StringBuilder(256), t = new StringBuilder(256); RECT r; int cloaked;
        GetClassNameW(h, c, 256); GetWindowTextW(h, t, 256); GetWindowRect(h, out r);
        if (DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0) { cloaked = -1; }
        W w = new W(); w.Handle = h; w.Class = c.ToString(); w.Title = t.ToString(); w.Visible = IsWindowVisible(h); w.Minimised = IsIconic(h); w.Cloaked = cloaked;
        w.Left = r.Left; w.Top = r.Top; w.Width = r.Right - r.Left; w.Height = r.Bottom - r.Top;
        all.Add(w); return true;
    }, IntPtr.Zero);
    return all.ToArray();
}
'@
[void][ArmTrial.N]::SetProcessDPIAware()
function Save-Picture([int]$Left, [int]$Top, [int]$Width, [int]$Height, [string]$Path, [int]$Smaller = 1) {
    # gives how many colours a grid of its points has, the title bar's quarter left out: one is an empty picture
    $b = New-Object Drawing.Bitmap $Width, $Height
    $g = [Drawing.Graphics]::FromImage($b)
    try {
        $g.CopyFromScreen($Left, $Top, 0, 0, $b.Size)
        if ($Path) {
            $small = New-Object Drawing.Bitmap $b, ([int]($Width / $Smaller)), ([int]($Height / $Smaller))
            try { $small.Save($Path, [Drawing.Imaging.ImageFormat]::Png) } finally { $small.Dispose() }
        }
        $colours = @{}
        for ($x = 0; $x -lt $Width; $x += [Math]::Max(1, [int]($Width / 40))) { for ($y = [int]($Height / 4); $y -lt $Height; $y += [Math]::Max(1, [int]($Height / 40))) { $colours[$b.GetPixel($x, $y).ToArgb()] = 1 } }
        return $colours.Count
    } finally { $g.Dispose(); $b.Dispose() }
}
$noDesktop = ''
try { if ([ArmTrial.N]::GetShellWindow() -eq [IntPtr]::Zero) { $noDesktop = 'this session has no Windows desktop' } else { $null = Save-Picture 0 0 200 200 '' } } catch { $noDesktop = "this session's screen cannot be seen: $($_.Exception.Message)" }

# GitHub's Arm machine can start with Windows' first sign-in page over the desktop (actions/runner-images#15364).
function Get-Front([int]$X = [ArmTrial.N]::GetSystemMetrics(0) / 2, [int]$Y = [ArmTrial.N]::GetSystemMetrics(1) / 2) {
    $w = [ArmTrial.N]::At($X, $Y)
    $id = [uint32]0; [void][ArmTrial.N]::GetWindowThreadProcessId($w, [ref]$id)
    [pscustomobject]@{ Window = $w; Id = $id; Name = [string](Get-Process -Id $id -ErrorAction SilentlyContinue).Name }
}
function Test-Taskbar { [ArmTrial.N]::FindWindowW('Shell_TrayWnd', [IntPtr]::Zero) -ne [IntPtr]::Zero }
function Get-DesktopWord { "taskbar: $(if (Test-Taskbar) { 'yes' } else { 'no' }), takes a tray icon: $(if ([ArmTrial.N]::TakesIcon()) { 'yes' } else { 'no' }), in front: '$((Get-Front).Name)'" }
# The page is open and Windows refuses tray icons, as for a person who has just signed in for the first time.
function Test-PageOpen { (Get-Front).Name -ceq 'WWAHost' -and -not [ArmTrial.N]::TakesIcon() }
function Wait-PageGone([int]$Seconds) { for ($i = 0; $i -lt $Seconds -and (Get-Front).Name -ceq 'WWAHost'; $i++) { Start-Sleep -Seconds 1 }; (Get-Front).Name -cne 'WWAHost' }
function Open-Desktop {
    $before = Get-DesktopWord
    $front = Get-Front
    if ($front.Name -cne 'WWAHost') { return "The desktop after the install: $before. Nothing was closed." }
    foreach ($w in $front.Window, [ArmTrial.N]::FindWindowW('Shell_OOBEProxy', [IntPtr]::Zero)) { if ($w -ne [IntPtr]::Zero) { [void][ArmTrial.N]::PostMessageW($w, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) } }   # WM_CLOSE
    $how = 'closed'
    if (-not (Wait-PageGone 20)) { $how = 'ended'; Stop-Process -Id $front.Id -Force -ErrorAction SilentlyContinue; [void](Wait-PageGone 20) }
    for ($i = 0; $i -lt 60 -and -not [ArmTrial.N]::TakesIcon(); $i++) { Start-Sleep -Seconds 1 }
    "The desktop after the install: $before. Windows' first sign-in page was $how. After that: $(Get-DesktopWord)."
}
# The Start menu lies above every window, one kept on top too. The Windows key closes it, whichever window has the keyboard.
function Close-StartMenu([int]$X, [int]$Y) {
    for ($i = 0; $i -lt 5 -and (Get-Front $X $Y).Name -cin 'StartMenuExperienceHost', 'SearchHost'; $i++) {
        [ArmTrial.N]::keybd_event(0x5B, 0, 1, [UIntPtr]::Zero); [ArmTrial.N]::keybd_event(0x5B, 0, 3, [UIntPtr]::Zero)
        Start-Sleep -Seconds 2
    }
}

function Get-AppProcess { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match [string]$config.sharing.processPattern }) }
function Get-AppWindow { @(Get-AppProcess | ForEach-Object { [ArmTrial.N]::Of($_.Id) }) }
function Wait-AppWindow([int]$Seconds) {
    $until = (Get-Date).AddSeconds($Seconds)
    do {
        $w = @(Get-AppWindow | Where-Object { $_.Title -ceq 'Puddle Jumper' -and $_.Visible -and -not $_.Minimised -and $_.Cloaked -le 0 -and $_.Width -ge 100 -and $_.Height -ge 100 }) | Select-Object -First 1
        if ($w) { return $w }
        Start-Sleep -Milliseconds 500
    } until ((Get-Date) -ge $until)
}
# What Windows knows of an app that shows no window.
function Get-AppDetail([datetime]$From) {
    $read = { param($do) try { & $do } catch { "not read: $($_.Exception.Message)" } }
    [ordered]@{
        processes = @(Get-AppProcess | ForEach-Object {
                $p = $_
                [ordered]@{ name = $p.Name; id = $p.Id; session = $p.SessionId; cpuSeconds = (& $read { [Math]::Round($p.TotalProcessorTime.TotalSeconds, 1) })
                    command = (& $read { [string](Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)").CommandLine })
                    threads = (& $read { @($p.Threads | ForEach-Object { "$($_.ThreadState) $(if ([string]$_.ThreadState -eq 'Wait') { $_.WaitReason })".Trim() } | Group-Object | ForEach-Object { "$($_.Count) $($_.Name)" }) })
                    modules = (& $read { @($p.Modules | ForEach-Object ModuleName) }) }
            })
        windows = @(Get-AppWindow | Select-Object Class, Title, Visible, Minimised, Cloaked, Left, Top, Width, Height)
        ownSession = (Get-Process -Id $PID).SessionId
        taskbar = Test-Taskbar
        explorer = @(Get-Process -Name explorer -ErrorAction SilentlyContinue).Count
        errors = @(& $read { Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $From } -ErrorAction SilentlyContinue |
                    Where-Object { $_.ProviderName -in '.NET Runtime', 'Application Error', 'Application Hang', 'Windows Error Reporting' -and $_.Message -match 'PuddleJumper' } |
                    Select-Object -First 10 | ForEach-Object { "$($_.ProviderName) $($_.Id): $($_.Message)" } })
    }
}
function Stop-App {
    Get-AppProcess | Stop-Process -Force -ErrorAction SilentlyContinue
    for ($i = 0; $i -lt 20 -and @(Get-AppProcess).Count; $i++) { Start-Sleep -Milliseconds 500 }
    if (@(Get-AppProcess).Count) { throw 'the app that was open did not end' }
}
# Starts the app once from nothing. The second start comes only after what Windows knew is kept: it asks the first copy to show itself.
function Open-App([string]$Id) {
    Stop-App
    $from = Get-Date
    Start-Process -FilePath ([string]$config.app.program)
    $w = Wait-AppWindow 120
    $look = [ordered]@{ shown = [bool]$w; seconds = [int]((Get-Date) - $from).TotalSeconds; processes = @(Get-AppProcess).Count; shownBySecondStart = $null; detail = $null }
    if (-not $w) {
        $look.detail = Get-AppDetail $from
        try { $null = Save-Picture 0 0 ([ArmTrial.N]::GetSystemMetrics(0)) ([ArmTrial.N]::GetSystemMetrics(1)) (Join-Path $Out "$Id-screen.png") ([Math]::Ceiling([ArmTrial.N]::GetSystemMetrics(0) / 360)) } catch { $look.detail.picture = "none: $($_.Exception.Message)" }
        Start-Process -FilePath ([string]$config.app.program)
        $w = Wait-AppWindow 30
        $look.shownBySecondStart = [bool]$w
    }
    [IO.File]::WriteAllText((Join-Path $seen "$Id.app.json"), ($look | ConvertTo-Json -Depth 6), $utf8)
    [pscustomobject]@{ look = [pscustomobject]$look; window = $w }
}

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

    if (-not $Compare) {
        Invoke-Step 'no-tray' {
            if ($noDesktop) { return New-ArmResult 'not tried' $noDesktop }
            $saw = Get-DesktopWord
            if (-not (Test-PageOpen)) { return Get-NoTrayResult $false $false $null $saw }
            try { $open = Open-App 'no-tray'; Get-NoTrayResult $true (Test-PageOpen) $open.look $saw } finally { Stop-App }
        }
    }
    # the other steps are for an ordinary desktop
    if (-not $noDesktop) { $notes.Add($(try { Open-Desktop } catch { "The desktop was not read: $($_.Exception.Message)" })); Say $notes[-1] }

    Invoke-Step 'window' {
        if ($noDesktop) { return New-ArmResult 'not tried' $noDesktop }
        $open = Open-App 'window'
        $opened = Get-OpenResult $open.look
        if ($opened.result -cne 'pass') { return $opened }
        Invoke-Guest $guestSharing 'status' 'window'
        $s = Read-Seen 'window.status-000.json'
        if ($s.window -ne $true -or -not [string]$s.status) { return New-ArmResult 'fail' 'the window opened without a status' }
        $w = $open.window
        # above every other window, so that the picture is of it
        [void][ArmTrial.N]::SetWindowPos($w.Handle, [IntPtr](-1), 0, 0, 0, 0, 0x13); Start-Sleep -Seconds 1
        $x = $w.Left + [int]($w.Width / 2); $y = $w.Top + [int]($w.Height / 2)
        Close-StartMenu $x $y
        if ([ArmTrial.N]::At($x, $y) -ne $w.Handle) { return New-ArmResult 'not tried' "the window opened and says '$($s.status)', but '$((Get-Front $x $y).Name)' covers it, so no picture was taken" }
        $colours = Save-Picture $w.Left $w.Top $w.Width $w.Height (Join-Path $Out 'main-window.png')
        [void][ArmTrial.N]::SetWindowPos($w.Handle, [IntPtr](-2), 0, 0, 0, 0, 0x13)
        if (-not @(Get-AppProcess).Count) { return New-ArmResult 'fail' 'the app ended after its window opened' }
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

    if (-not $Compare) {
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
    }
    try { Assert-Blocked 'guard-again' } catch { Stop-Service -Name $service -Force -ErrorAction SilentlyContinue; throw }

    Invoke-Step 'reopen' {
        if ($noDesktop) { return New-ArmResult 'not tried' $noDesktop }
        if ((Get-SharingFacts).state -cne 'Running') { return New-ArmResult 'not tried' 'sharing was not on' }
        Get-OpenResult (Open-App 'reopen').look
    }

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
