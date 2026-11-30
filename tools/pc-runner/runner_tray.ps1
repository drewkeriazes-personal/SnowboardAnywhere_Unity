# SBA runner tray: runs a self-hosted runner (<RunnerDir>\run.cmd) with no window and puts an icon in the
# notification area. It runs in the logged-on desktop session, so jobs keep the desktop GPU (not session 0).
# This file is the canonical copy (FEAT-512); it runs from C:\sba-runner-tray\runner_tray.ps1, so copy it there after
# a change (docs/pc-runner.md).
#
#   conhost.exe --headless powershell -NoProfile -ExecutionPolicy Bypass -File C:\sba-runner-tray\runner_tray.ps1
#     (MapPacker's sba-pc: C:\actions-runner, 'SBA runner')
#   ... runner_tray.ps1 -RunnerDir C:\actions-runner-unity -Name "SBA Unity runner"   (the Unity repo's sba-pc-unity)
#
# Menu: Show output (live tail of the runner's console output), Open diag logs, Start runner, Stop runner, Exit.
# Double-click the icon for Show output. If a runner is already running (e.g. in a console), it watches that one
# and never starts a second. One tray per runner folder: a second tray for the same folder exits at once.
param([string]$RunnerDir = 'C:\actions-runner', [string]$Name = 'SBA runner')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

# the default folder keeps the mutex name it always had; another folder gets its own, so two trays can run
$mutexName = 'Local\SBA-runner-tray'
if ($RunnerDir.TrimEnd('\') -ne 'C:\actions-runner') { $mutexName += '-' + ($RunnerDir.ToLowerInvariant() -replace '[^a-z0-9]', '_') }
$created = $false
$mutex = New-Object System.Threading.Mutex($true, $mutexName, [ref]$created)
if (-not $created) { exit }

$trayDir = Join-Path $RunnerDir '_tray'
New-Item -ItemType Directory -Force -Path $trayDir | Out-Null
$log = Join-Path $trayDir 'run.log'
$script:stopping = $false
$script:wasUp = $false

function Get-RunnerProcs {
    @(Get-Process Runner.Listener, Runner.Worker -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($RunnerDir.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase) })  # trailing \ so C:\actions-runner never matches C:\actions-runner-unity
}
function Test-Up { @(Get-RunnerProcs | Where-Object ProcessName -eq 'Runner.Listener').Count -gt 0 }
function Test-Busy { @(Get-RunnerProcs | Where-Object ProcessName -eq 'Runner.Worker').Count -gt 0 }

function Start-Runner {
    if (Test-Up) { return }
    # PATH fresh from the registry, so a PATH change since logon (e.g. Git's bin for the bash steps) reaches the runner
    $env:Path = ([Environment]::GetEnvironmentVariable('Path', 'Machine'), [Environment]::GetEnvironmentVariable('Path', 'User') |
        Where-Object { $_ }) -join ';'
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = "$env:SystemRoot\System32\cmd.exe"
    $psi.Arguments = "/c `"`"$RunnerDir\run.cmd`" > `"$log`" 2>&1`""
    $psi.WorkingDirectory = $RunnerDir
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    [System.Diagnostics.Process]::Start($psi) | Out-Null
    $script:stopping = $false
}

function Stop-Runner {
    $script:stopping = $true
    foreach ($p in Get-RunnerProcs) { & taskkill.exe /T /F /PID $p.Id 2>&1 | Out-Null }
}

function Confirm-StopWhileBusy {
    if (-not (Test-Busy)) { return $true }
    $r = [System.Windows.Forms.MessageBox]::Show('A job is running. Stopping now fails that job. Stop anyway?',
        $Name, 'YesNo', 'Warning')
    return $r -eq 'Yes'
}

function Get-LastJobLine {
    if (-not (Test-Path -LiteralPath $log)) { return $null }
    try {
        $fs = New-Object System.IO.FileStream($log, 'Open', 'Read', 'ReadWrite')
        $sr = New-Object System.IO.StreamReader($fs)
        $text = $sr.ReadToEnd(); $sr.Close()
    } catch { return $null }
    $m = [regex]::Matches($text, '(Running job: .+|Job .+ completed with result: \w+)')
    if ($m.Count) { return $m[$m.Count - 1].Value.Trim() } else { return $null }
}

$icon = $null
$listenerExe = Join-Path $RunnerDir 'bin\Runner.Listener.exe'
if (Test-Path -LiteralPath $listenerExe) { $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($listenerExe) }
if (-not $icon) { $icon = [System.Drawing.SystemIcons]::Application }

$tray = New-Object System.Windows.Forms.NotifyIcon
$tray.Icon = $icon
$tray.Text = $Name
$tray.Visible = $true

$menu = New-Object System.Windows.Forms.ContextMenuStrip
$miStatus = $menu.Items.Add($Name); $miStatus.Enabled = $false
$menu.Items.Add('-') | Out-Null
$miShow = $menu.Items.Add('Show output')
$miDiag = $menu.Items.Add('Open diag logs')
$menu.Items.Add('-') | Out-Null
$miStart = $menu.Items.Add('Start runner')
$miStop = $menu.Items.Add('Stop runner')
$menu.Items.Add('-') | Out-Null
$miExit = $menu.Items.Add('Stop runner and exit')
$tray.ContextMenuStrip = $menu

$showOutput = {
    if (-not (Test-Path -LiteralPath $log)) {
        [System.Windows.Forms.MessageBox]::Show("No output yet: this tray didn't start the runner, or it hasn't written anything.`n$log", $Name) | Out-Null
        return
    }
    Start-Process powershell.exe -ArgumentList '-NoProfile', '-NoExit', '-Command',
        "`$Host.UI.RawUI.WindowTitle = '$Name output (closing this leaves the runner running)'; Get-Content -LiteralPath '$log' -Tail 200 -Wait"
}
$miShow.add_Click($showOutput)
$tray.add_DoubleClick($showOutput)
$miDiag.add_Click({ Start-Process explorer.exe (Join-Path $RunnerDir '_diag') })
$miStart.add_Click({ Start-Runner })
$miStop.add_Click({ if (Confirm-StopWhileBusy) { Stop-Runner } })
$miExit.add_Click({
    if (Confirm-StopWhileBusy) {
        Stop-Runner
        $tray.Visible = $false
        [System.Windows.Forms.Application]::Exit()
    }
})

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 5000
$timer.add_Tick({
    $up = Test-Up
    $busy = Test-Busy
    $state = if (-not $up) { 'stopped' } elseif ($busy) { 'running a job' } else { 'idle, listening' }
    $tip = "${Name}: $state"
    if ($tip.Length -gt 63) { $tip = $tip.Substring(0, 63) }
    $tray.Text = $tip
    $last = Get-LastJobLine
    $miStatus.Text = if ($last) { "$state | $last" } else { $state }
    $miStart.Enabled = -not $up
    $miStop.Enabled = $up
    if ($script:wasUp -and -not $up -and -not $script:stopping) {
        $tray.ShowBalloonTip(10000, "$Name stopped", "The runner exited on its own. Output: $log", 'Warning')
    }
    $script:wasUp = $up
})

Start-Runner
$timer.Start()
[System.Windows.Forms.Application]::Run()
$timer.Stop()
$tray.Dispose()
$mutex.ReleaseMutex()
