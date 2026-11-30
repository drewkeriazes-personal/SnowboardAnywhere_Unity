# Smoke test of a built Windows player: runs it rendering (not batchmode) on a pack until -Seconds after the menu goes
# live, then fails when the player did not quit cleanly, never brought up the menu, or logged any Exception. The player gets a fresh user folder
# (SBA_USER_DIR), so it opens the default resort and never touches the player's own settings and saves. Run by
# player-build.yml after Build.Windows; locally, from the repo root:
#   powershell -ExecutionPolicy Bypass -File tools\pc-runner\player_smoke.ps1 -Packs C:\Users\Drew\Projects\SA_Unity\packs
param(
    [Parameter(Mandatory = $true)][string]$Packs,
    [string]$Exe = 'unity\Builds\Windows\SnowboardAnywhere.exe',
    [string]$Log = (Join-Path ([IO.Path]::GetTempPath()) 'player-smoke.log'),
    [int]$Seconds = 20,
    # time to quit, on top of the menu's cap and -Seconds
    [int]$GraceSeconds = 60
)
# App.MenuLiveCapSeconds: -quitAfter quits with exit code 1 when the menu is not live this long after start
$menuCap = 180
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
$null = $player.Handle   # keeps the handle open, so ExitCode is readable after the exit
$failures = @()
$wait = $menuCap + $Seconds + $GraceSeconds
if (-not $player.WaitForExit($wait * 1000)) {
    Stop-Process -Id $player.Id -Force
    $failures += "the player did not quit within $wait s"
}
elseif ($player.ExitCode -ne 0) { $failures += "the player quit with exit code $($player.ExitCode)" }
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
Write-Output "player_smoke: passed (menu up, no exceptions, quit $Seconds s after it); log $Log"
