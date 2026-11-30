# FEAT-512: the first step of every job on sba-pc-unity (docs/pc-runner.md), after the checkout of main. Fails the
# job when the actor is not in .github/maintainers.txt, Unity has no active license, or the Editor is open (a
# Unity.exe from the Hub's Editor folder without -batchmode), and puts UNITY_EDITOR (the Editor of
# unity/ProjectSettings/ProjectVersion.txt) in the job's environment for the later steps.
$ErrorActionPreference = 'Stop'

$trusted = @(Get-Content -LiteralPath .github/maintainers.txt | ForEach-Object { ($_ -split '#')[0].Trim() } | Where-Object { $_ })
foreach ($who in $env:GITHUB_ACTOR, $env:GITHUB_TRIGGERING_ACTOR) {
    if ($trusted -cnotcontains $who) { Write-Output "::error::$who is not in .github/maintainers.txt"; exit 1 }
}

$ErrorActionPreference = 'Continue'   # PowerShell 5.1 turns a native command's stderr into an error under Stop
$license = (& unity license status 2>$null | Out-String)
$code = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
Write-Output $license.Trim()
if ($code -ne 0 -or $license -notmatch '(?m)^Unity (Personal|Plus|Pro|Enterprise|Industry)\b') {
    Write-Output "::error::No active Unity license (unity license status). Drew: unity auth login, then unity license activate --personal --accept-eula"
    exit 1
}

$open = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" |
    Where-Object { $_.ExecutablePath -like '*\Editor\Unity.exe' -and $_.CommandLine -notmatch '-batchmode' })
if ($open.Count) {
    $open | ForEach-Object { Write-Output "  pid $($_.ProcessId): $($_.CommandLine)" }
    Write-Output "::error::Unity Editor is open; rerun when it's closed"
    exit 1
}

$version = [regex]::Match((Get-Content -Raw unity/ProjectSettings/ProjectVersion.txt), 'm_EditorVersion: (\S+)').Groups[1].Value
$editor = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
if (-not (Test-Path -LiteralPath $editor)) { Write-Output "::error::Unity $version is not installed ($editor)"; exit 1 }
[System.IO.File]::AppendAllText($env:GITHUB_ENV, "UNITY_EDITOR=$editor`n")   # no BOM: the runner reads KEY=VALUE lines
Write-Output "Actor $env:GITHUB_ACTOR, license active, no Editor open, Unity $version"
