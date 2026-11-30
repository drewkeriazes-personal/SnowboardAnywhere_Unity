# FEAT-512: install sba-pc-unity's job-started hook, after config.cmd has registered the runner (docs/pc-runner.md).
# It never registers a runner and never touches the repo's settings.
#
#   powershell -ExecutionPolicy Bypass -File tools\pc-runner\install_hook.ps1 [-RunnerDir C:\actions-runner-unity]
#       [-HookDir C:\sba-runner-hook-unity]
#
# Copies main's tools/pc-runner/job_started.ps1 and .github/maintainers.txt to HookDir, outside the runner folder
# (GitHub's rule for hook scripts) and outside every checkout, so no PR can change the lock, and sets
# ACTIONS_RUNNER_HOOK_JOB_STARTED in <RunnerDir>\.env (other lines are kept). Before this card is on main it copies
# this checkout's files, with a warning. Re-run it after either file changes on main, then restart the runner
# (tray > Stop runner, Start runner): it reads .env only at start.
param(
    [string]$RunnerDir = 'C:\actions-runner-unity',
    [string]$HookDir = 'C:\sba-runner-hook-unity'
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

if (-not (Test-Path -LiteralPath (Join-Path $RunnerDir '.runner'))) { throw "no registered runner at ${RunnerDir}: run config.cmd first" }
$runnerFull = [System.IO.Path]::GetFullPath($RunnerDir).TrimEnd('\') + '\'
if (([System.IO.Path]::GetFullPath($HookDir).TrimEnd('\') + '\').StartsWith($runnerFull, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "HookDir $HookDir is inside the runner folder: GitHub says hook scripts must live outside it"
}

# main's copy, not a branch's
& git -C $repoRoot fetch -q origin main
if ($LASTEXITCODE -ne 0) { throw "git fetch origin main failed in $repoRoot" }
function Get-MainFile([string]$path) {
    $ErrorActionPreference = 'Continue'   # PowerShell 5.1 makes git's stderr an error under Stop
    $text = & git -C $repoRoot show "origin/main:$path" 2>$null
    if ($LASTEXITCODE -eq 0) { return $text }
    Write-Warning "$path is not on origin/main yet: copying this checkout's"
    Get-Content -LiteralPath (Join-Path $repoRoot $path)
}
New-Item -ItemType Directory -Force -Path $HookDir | Out-Null
$maintainers = Get-MainFile '.github/maintainers.txt'
Set-Content -LiteralPath (Join-Path $HookDir 'job_started.ps1') -Value (Get-MainFile 'tools/pc-runner/job_started.ps1') -Encoding UTF8
Set-Content -LiteralPath (Join-Path $HookDir 'maintainers.txt') -Value $maintainers -Encoding UTF8

$key = 'ACTIONS_RUNNER_HOOK_JOB_STARTED'
$envPath = Join-Path $RunnerDir '.env'
$lines = @()
if (Test-Path -LiteralPath $envPath) { $lines = @(Get-Content -LiteralPath $envPath | Where-Object { ($_ -split '=', 2)[0] -ne $key }) }
$lines += "$key=$(Join-Path $HookDir 'job_started.ps1')"
# no BOM: the runner reads .env as plain KEY=VALUE lines
[System.IO.File]::WriteAllLines($envPath, [string[]]$lines, (New-Object System.Text.UTF8Encoding($false)))

Write-Output "hook: $(Join-Path $HookDir 'job_started.ps1') (maintainers: $((($maintainers | ForEach-Object { ($_ -split '#')[0].Trim() }) | Where-Object { $_ }) -join ', '))"
Write-Output ".env: $envPath"
Write-Output "Restart the runner (tray > Stop runner, Start runner) so it reads .env."
