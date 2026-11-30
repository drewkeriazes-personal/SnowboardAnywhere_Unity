# Smoke test of a built Windows player: runs it rendering (not batchmode) on a pack for -Seconds, then fails when the
# player did not quit by itself, never brought up the menu, or logged any Exception. The player gets a fresh user folder
# (SBA_USER_DIR), so it opens the default resort and never touches the player's own settings and saves. Run by
# player-build.yml after Build.Windows; locally, from the repo root:
#   powershell -ExecutionPolicy Bypass -File tools\pc-runner\player_smoke.ps1 -Packs C:\Users\Drew\Projects\SA_Unity\packs
param(
    [Parameter(Mandatory = $true)][string]$Packs,
    [string]$Exe = 'unity\Builds\Windows\SnowboardAnywhere.exe',
    [string]$Log = (Join-Path ([IO.Path]::GetTempPath()) 'player-smoke.log'),
    [int]$Seconds = 20,
    # time to load the resort and to quit, on top of -Seconds
    [int]$GraceSeconds = 120
)
$ErrorActionPreference = 'Stop'

$Exe = (Resolve-Path -LiteralPath $Exe).Path
$Log = [IO.Path]::GetFullPath($Log)
if (Test-Path -LiteralPath $Log) { Remove-Item -LiteralPath $Log }
$userDir = Join-Path ([IO.Path]::GetTempPath()) ("sba-smoke-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $userDir | Out-Null
$env:SBA_USER_DIR = $userDir

$playerArgs = @('-packs', "`"$Packs`"", '-quitAfter', $Seconds, '-logFile', "`"$Log`"",
    '-screen-width', 1280, '-screen-height', 720, '-screen-fullscreen', 0)
Write-Output "player_smoke: $Exe $($playerArgs -join ' ')"
$player = Start-Process -FilePath $Exe -ArgumentList $playerArgs -PassThru
$failures = @()
if (-not $player.WaitForExit(($Seconds + $GraceSeconds) * 1000)) {
    Stop-Process -Id $player.Id -Force
    $failures += "the player did not quit within $($Seconds + $GraceSeconds) s"
}
Remove-Item -LiteralPath $userDir -Recurse -Force -ErrorAction SilentlyContinue

if (-not (Test-Path -LiteralPath $Log)) { Write-Output "::error::player_smoke: no log at $Log"; exit 1 }
$lines = Get-Content -LiteralPath $Log
$exceptions = @($lines | Select-String -SimpleMatch 'Exception')
if ($exceptions.Count) {
    $exceptions | Select-Object -First 20 | ForEach-Object { Write-Output "  $($_.LineNumber): $($_.Line)" }
    $failures += "the player logged $($exceptions.Count) lines with Exception"
}
if (-not ($lines | Select-String -SimpleMatch 'App: menu live')) { $failures += 'the menu never went live over the terrain (no "App: menu live" line)' }

if ($failures.Count) {
    $failures | ForEach-Object { Write-Output "::error::player_smoke: $_" }
    Write-Output "player_smoke: log $Log"
    exit 1
}
Write-Output "player_smoke: passed (menu up, no exceptions, quit after $Seconds s); log $Log"
