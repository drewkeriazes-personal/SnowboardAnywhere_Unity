# FEAT-512: the job-started hook of sba-pc-unity, the Unity repo's self-hosted runner on Drew's PC
# (ACTIONS_RUNNER_HOOK_JOB_STARTED in C:\actions-runner-unity\.env; docs/pc-runner.md). The runner runs it before
# every job it takes, and a non-zero exit fails the job before any of its steps run.
#
# The repo is public, so this is the lock no pull request can open: the workflows' own checks live in workflow files,
# and a fork PR or a branch can edit a workflow file to ask for the sba-pc-unity label. This copy lives outside every
# checkout (install_hook.ps1 copies it with main's maintainers.txt), so only Drew changes it. It lets through one
# thing: one of the PC workflows below, from main, dispatched (or re-run) by a maintainer.
# Copied from MapPacker's tools/pc-runner/job_started.ps1 (FEAT-344).

$repo = 'drewkeriazes-personal/SnowboardAnywhere_Unity'
$workflows = 'release-build', 'unity-verify', 'unity-stills', 'menu-stills', 'player-build' |
    ForEach-Object { "$repo/.github/workflows/$_.yml@refs/heads/main" }

$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$listPath = Join-Path $here 'maintainers.txt'
$trusted = @()
if (Test-Path -LiteralPath $listPath) {
    $trusted = @(Get-Content -LiteralPath $listPath | ForEach-Object { ($_ -split '#')[0].Trim() } | Where-Object { $_ })
}

$actor = "$env:GITHUB_ACTOR"
$by = if ($env:GITHUB_TRIGGERING_ACTOR) { "$env:GITHUB_TRIGGERING_ACTOR" } else { $actor }
$why = @()
if ($trusted.Count -eq 0) { $why += "no maintainers in $listPath (install_hook.ps1 copies main's .github/maintainers.txt)" }
if ("$env:GITHUB_REPOSITORY" -cne $repo) { $why += "repository is '$env:GITHUB_REPOSITORY', not $repo" }
if ("$env:GITHUB_EVENT_NAME" -cne 'workflow_dispatch') { $why += "event is '$env:GITHUB_EVENT_NAME', not workflow_dispatch" }
if ("$env:GITHUB_REF" -cne 'refs/heads/main') { $why += "ref is '$env:GITHUB_REF', not refs/heads/main" }
if ($workflows -cnotcontains "$env:GITHUB_WORKFLOW_REF") { $why += "workflow is '$env:GITHUB_WORKFLOW_REF', not one of the PC workflows on main" }
if ("$env:GITHUB_HEAD_REF") { $why += "the run has a head ref ('$env:GITHUB_HEAD_REF'): pull request code" }
if (-not $actor -or ($trusted -cnotcontains $actor)) { $why += "actor '$actor' is not a maintainer" }
if ($trusted -cnotcontains $by) { $why += "'$by' (who started or re-ran it) is not a maintainer" }

if ($why.Count -gt 0) {
    Write-Output "::error::sba-pc-unity (Drew's PC) takes only the PC workflows from main, dispatched by a maintainer. Refused:"
    $why | ForEach-Object { Write-Output "  - $_" }
    exit 1
}
Write-Output "sba-pc-unity: $env:GITHUB_WORKFLOW_REF dispatched by $actor, allowed"
exit 0
