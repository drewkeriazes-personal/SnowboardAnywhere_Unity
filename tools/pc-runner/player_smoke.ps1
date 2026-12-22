# Smoke test of a built Windows player: runs it rendering (not batchmode) on a pack until -Seconds after the menu goes
# live, then fails when the player did not quit cleanly, never brought up the menu, or logged any Exception. The player gets a fresh user folder
# (SBA_USER_DIR), so it opens the default resort and never touches the player's own settings and saves. Run by
# player-build.yml after Build.Windows; locally, from the repo root:
#   powershell -ExecutionPolicy Bypass -File tools\pc-runner\player_smoke.ps1 -Packs C:\Users\Drew\Projects\SA_Unity\packs
# -FreshInstall <slug> is a rider's first start instead (release-build.yml runs it on the release zip's exe): no -packs,
# SBA_PACKS cleared, so the player opens the first-run screen, downloads that resort from the public catalog (-get) and
# must bring the menu up over it, with the pack installed in the fresh user folder. It needs the network.
param(
    [string]$Packs,
    [string]$FreshInstall,
    [string]$Exe = 'unity\Builds\Windows\SnowboardAnywhere.exe',
    [string]$Log = (Join-Path ([IO.Path]::GetTempPath()) 'player-smoke.log'),
    [int]$Seconds = 20,
    # time to quit, on top of the menu's cap and -Seconds
    [int]$GraceSeconds = 60
)
# App.MenuLiveCapSeconds: -quitAfter quits with exit code 1 when the menu is not live this long after start
$menuCap = 180
$ErrorActionPreference = 'Stop'
if ([bool]$Packs -eq [bool]$FreshInstall) { Write-Output '::error::player_smoke: give -Packs <dir> or -FreshInstall <slug>'; exit 1 }

$Exe = (Resolve-Path -LiteralPath $Exe).Path
$Log = [IO.Path]::GetFullPath($Log)
if (Test-Path -LiteralPath $Log) { Remove-Item -LiteralPath $Log }
$userDir = Join-Path ([IO.Path]::GetTempPath()) ("sba-smoke-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $userDir | Out-Null
$env:SBA_USER_DIR = $userDir

if ($FreshInstall) { $env:SBA_PACKS = $null; $from = @('-get', $FreshInstall) } else { $from = @('-packs', "`"$Packs`"") }
# -mute: the runner is Drew's PC; the audio still starts, so a broken audio init still logs its Exception
$playerArgs = $from + @('-mute', '-quitAfter', $Seconds, '-logFile', "`"$Log`"",
    '-screen-width', 1280, '-screen-height', 720, '-screen-fullscreen', 0)
Write-Output "player_smoke: $Exe $($playerArgs -join ' ')"
$player = Start-Process -FilePath $Exe -ArgumentList $playerArgs -PassThru
$null = $player.Handle   # keeps the handle open, so ExitCode is readable after the exit
$failures = @()
# a first start has the cap twice: once to download on the first-run screen, once to load the resort
$wait = $menuCap * $(if ($FreshInstall) { 2 } else { 1 }) + $Seconds + $GraceSeconds
if (-not $player.WaitForExit($wait * 1000)) {
    Stop-Process -Id $player.Id -Force
    $failures += "the player did not quit within $wait s"
}
elseif ($player.ExitCode -ne 0) { $failures += "the player quit with exit code $($player.ExitCode)" }
# a pack found anywhere else (a packs folder beside the exe, a dev folder) would also bring the menu up
if ($FreshInstall -and -not (Test-Path -LiteralPath (Join-Path $userDir "packs\$FreshInstall\meta.json"))) {
    $failures += "$FreshInstall was not installed in the user folder ($userDir\packs)"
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
$lines | Select-String -SimpleMatch 'FirstRun: -get' | ForEach-Object { $failures += $_.Line }

if ($failures.Count) {
    $failures | ForEach-Object { Write-Output "::error::player_smoke: $_" }
    Write-Output "player_smoke: log $Log"
    exit 1
}
$how = if ($FreshInstall) { "$FreshInstall downloaded on first run, " } else { '' }
Write-Output "player_smoke: passed (${how}menu up, no exceptions, quit $Seconds s after it); log $Log"
