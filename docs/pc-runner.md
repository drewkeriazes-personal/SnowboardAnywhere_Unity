# Unity jobs on Drew's PC (FEAT-512)

CI has no Unity license (D7, `docs/dev/testing.md` > Unity tests and the CI license), so Unity builds, Unity
tests and GPU stills run on Drew's PC. Five workflows run them there from the Actions tab, on a self-hosted runner
named `sba-pc-unity`, set up the same way as MapPacker's `sba-pc` (MapPacker's `docs/pc-runner.md`):

| Workflow | Input | What it does |
| --- | --- | --- |
| `unity-verify.yml` (Unity verify) | `pr` | Merges the PR's head into `main` in the runner's `verify\` folder, then every `dotnet test` (with the packs), the batchmode compile (fails on `error CS` or `Shader error in`) and `node tools/unity_tests.mjs` with `SBA_PACKS`, `SBA_STILLS` and `SBA_MUSIC` set, failing when any test is skipped. Posts the commit status `unity-verify` on the PR's head; the stills, compile log and test results are the run's artifact |
| `player-build.yml` (Player build) | none | `Build.Windows` of `main`, then the player smoke test (below); `unity/Builds/Windows` is the artifact `SnowboardAnywhere-win-<commit>` |
| `unity-stills.yml` (Unity stills) | `pack`, `spots`, `round` | `node tools/unity_spots.mjs <pack> [spots]` with the spots under `docs/compare/<pack>/` on `main`; `docs/compare/unity/<pack>/` is the artifact `unity-stills-<pack>`. With `round` on, the GPU round instead (below) |
| `menu-stills.yml` (Menu stills) | none | `node tools/menu_stills.mjs --latest`: the menu pictures the game ships with, shot from `main` on the newest published packs; the pictures and their `index.json` are the artifact `menu-stills`. Every release runs it first |
| `release-build.yml` (Release) | `version`, `notes`, `dry_run`, `fresh_install` | The whole release (`docs/dev/releases.md`). After a hosted job has checked the version is new (`tools/release/new_version.sh`), it runs Menu stills here, then its `build` job: `node tools/release/package.mjs --version <version>` with those pictures, runs the Windows zip as a rider's first start (the smoke test's `-FreshInstall`, below; the input `fresh_install`, default on, leaves it out when the catalog or the download is down) and uploads the two zips and `SHA256SUMS.txt` as the run's artifact. Hosted jobs then check the zips, publish the release and copy it to the downloads repo; `dry_run` stops after the checks |

Each job first runs `tools/pc-runner/preflight.ps1`: the actor must be in `.github/maintainers.txt`,
`unity license status` must show an active license, and an open Editor (a `Unity.exe` from the Hub's Editor folder
without `-batchmode`) fails the job at once with "Unity Editor is open; rerun when it's closed". Batchmode can't open
a project open in the Editor, and the Editor and a job would share the GPU and the license. Another checkout's
batchmode run (a session's tests) does not stop a job.

## The player smoke test

`tools/pc-runner/player_smoke.ps1` runs the built player on Drew's desktop (rendering, so not batchmode) at 1280 x 720
with `-packs C:\Users\Drew\Projects\SA_Unity\packs -quitAfter 20` and its log in the job's temp folder (`-logFile`), in
a fresh user folder (`SBA_USER_DIR`), so it opens the default resort and leaves Drew's settings, saves and Player.log
alone. `-quitAfter 20` counts from the menu going live, so a slow load does not cut the run short; a player whose menu
is not live 180 s after start logs `App: menu never went live within 180 s` and quits with exit code 1, and the script
waits 180 s plus the 20 s plus 60 s of grace before it kills the player. It fails the job when the log has any
`Exception`, the menu never went live over the terrain (`App: menu live`), or the player did not quit by itself with
exit code 0. A failed run's `build-log` artifact holds the player's log. Run it locally from
the repo root after `Build.Windows`:

```
powershell -ExecutionPolicy Bypass -File tools\pc-runner\player_smoke.ps1 -Packs C:\Users\Drew\Projects\SA_Unity\packs
```

`-FreshInstall <slug>` in place of `-Packs` is a rider's first start: no `-packs`, `SBA_PACKS` cleared for the player
and the same fresh user folder, so the player opens the first-run screen, and `-get <slug>` picks that resort there. It
downloads from the public catalog (so the run needs the network), and the menu must come up over it. On top of the
checks above it fails when `<user folder>\packs\<slug>\meta.json` is missing (a pack found anywhere else would also
bring the menu up) or the player logged that the slug is not in the list. The 180 s cap applies twice, to the download
and to the load. The release's `build` job runs it on the exe unzipped from the Windows zip, with
`mount-bohemia`, the smallest published pack (38 MB); when that pack leaves the catalog, change the slug in
`release-build.yml`. Locally, on any player folder with no `packs` folder beside the exe:

```
powershell -ExecutionPolicy Bypass -File tools\pc-runner\player_smoke.ps1 -Exe <folder>\SnowboardAnywhere.exe -FreshInstall mount-bohemia
```

## Dispatching

Actions tab > pick the workflow > **Run workflow** (branch `main`, the only one it runs on) > fill the input. Or:

```
gh workflow run unity-verify.yml -f pr=175
gh workflow run player-build.yml
gh workflow run unity-stills.yml -f pack=vail -f spots="prima-browns-face"
gh workflow run unity-stills.yml -f round=true
gh workflow run menu-stills.yml
gh workflow run release-build.yml -f version=0.2.2
```

Runs take turns (`concurrency: sba-pc-unity`, and the runner takes one job at a time). GitHub keeps one pending
run per concurrency group: with one running and one waiting, a third dispatch cancels the waiting one, so start
the next when the queue is empty. A job waits in GitHub's queue while the PC is off or the runner stopped, for up
to 24 hours.

Unity verify runs the PR's C# and tools on the PC (its tests, editor scripts, `tools/unity_tests.mjs`): dispatch it
for a PR you have read. The workflow itself always comes from `main`; a PR's own workflow files never run here.

## The GPU round

Drew's GPU checks of merged PRs (stills against TS, perf runs, rides) run as one batch, so he only judges them.
`tools/gpu_round.mjs` does each step; its header has the commands, `tools/test_gpu_round.py` its tests.

1. **The list** is the merged PRs labelled `gpu: pending`, filtered with `is:pr is:merged label:"gpu: pending"`. Each
   one names its items in a `GPU round:` line: the PR body's, or the last one in a maintainer's comment on the PR (to
   add or correct items after the merge). Parts are split by `;`:
   `GPU round: stills vail prima-browns-face born-free; perf vail; a ride at Mid-Vail Wildwood`.
   `stills <pack> <spot>...` (spots under `docs/compare/<pack>/`) and `perf <pack> [spot...]` (no spots: every
   spot) are shot; any other part is done by hand and only listed. A label per PR, not one tracking issue: office
   sessions run in parallel, and one shared issue body edited by several of them loses items.
2. **The run:** `gh workflow run unity-stills.yml -f round=true`. A hosted job reads the list and opens a
   `gpu round` issue with one line per item: `<pack>/<spot>` (one line for a spot several PRs wait on), `perf/<pack>`,
   `hand/<pr>-<n>`, and `fix/<pr>-<n>` for what the round can't shoot (no `GPU round:` line, a bad slug, a spot with no
   `spot.json`), each naming its PRs. The PC job then gets the plan (only slugs reach a command line; no token): it
   shoots each pack's pending spots with `unity_spots.mjs --ts-shoot`, the TS column from the TS checkout
   (`C:\Users\Drew\git\SnowboardAnywhere`, built once into the job's temp folder through `SHOT_DIST`, so its own
   `dist/` is not touched), builds the Windows player in `stills\` when a perf item is pending and runs
   `perf_budgets.mjs` for each perf pack. A hosted job comments the result on the round issue, with the TS branch and
   commit (flagged when it is not `main` at `origin/main`: pull the TS checkout before a round).
3. **The page** is the artifact `gpu-round-<run id>` (kept 90 days): download it and open `index.html`. A drag slider
   per view, TS left and Unity right (arrow keys move it), the two stills side by side under it, each perf pack's rows
   and its breaks of the `desktop` budget, and the by-hand lines. Each line has good, bad and a note; the box at the
   bottom collects them as a comment, with a Copy button and a link to the round issue.
4. **Marking**, on the round issue: tick a line's box for good, or comment `good <key>` and `bad <key>: <note>` lines
   (what the page's Copy gives). `gpu-round.yml` (GitHub's machines, maintainers only, one run per issue at a time)
   writes each verdict into its line; a bad one files a `type: bug` card in Ready quoting the note, named in the line,
   and added to the board with `ADD_TO_PROJECT_PAT` (an issue opened with the workflow token starts no
   `add-to-project.yml`). A PR whose every line has a verdict gets a comment and loses `gpu: pending`; the issue closes
   when every line has one. A line with a verdict is never redone, so a rerun files no second card.

The round's PC job is a mode of `unity-stills.yml` rather than its own workflow because the job-started hook names
the workflows it lets through (Safety, below), and a new one would mean reinstalling the hook.

## The workspaces

Each workflow checks out `main` into its own folder under
`C:\actions-runner-unity\_work\SnowboardAnywhere_Unity\SnowboardAnywhere_Unity\`: `verify\` (unity-verify, which
then merges the PR), `stills\` (unity-stills and menu-stills) and `trusted\` (player-build and release-build). Each job checks out
with `clean: false` and then `git clean -ffd`, so tracked and untracked files are reset but the gitignored
`unity/Library` stays between runs (the first job in a folder imports the whole project, many minutes; later ones
reuse it). To start one over, stop the runner and delete its folder.

The folders are kept apart because `git clean -ffd` keeps ignored folders: a PR's compiled assemblies and imported
assets in `verify\unity\Library` would otherwise reach the next player build and a shipped release zip. Only
`main` is ever checked out in `trusted\`, so players and release zips are built from `main`'s own import.
unity-stills builds only `main` too, but it can be dispatched with any inputs, so it stays out of `trusted\` as
well.

Packs are read in place from `C:\Users\Drew\Projects\SA_Unity\packs` (`SBA_PACKS`, `SBA_SYNTH_PACK`) and never
written. Nothing is linked into a checkout's `packs/` (`git worktree remove` and `git clean` follow a junction
and empty its target). `SBA_MUSIC` is the checkout's own `music\` (the music bundle's source, pulled with LFS).
Stills from unity-verify go to the job's temp folder (`SBA_STILLS`).

## Safety: a public repo and a runner on Drew's PC

GitHub advises against self-hosted runners on public repositories: anyone can open a pull request, and a PR can
edit a workflow file to ask for the runner's label. The runner therefore takes only the five workflows above, from
`main`, dispatched by a maintainer, behind three locks, as `sba-pc` does:

1. **The workflows:** `workflow_dispatch` only (no `pull_request` or `push` trigger), and each job's `if:` requires
   a `workflow_dispatch` on `refs/heads/main`. Inputs reach scripts only through environment variables, checked
   against their shapes before use. Each job uses the environment `sba-pc-unity`, whose deployment branches are
   `main` only, so a run from any other branch is refused before a step runs. The preflight checks the actor
   against `main`'s `.github/maintainers.txt`.
2. **The runner's job-started hook** (`tools/pc-runner/job_started.ps1`, installed to `C:\sba-runner-hook-unity\`
   with its own copy of `maintainers.txt`, outside every checkout so no PR or branch can change it). The runner
   runs it before every job; it fails any job that is not one of the five workflows at `@refs/heads/main`, a
   `workflow_dispatch`, with no head ref, started (or re-run) by a maintainer. Lock 1 lives in workflow files a PR
   can edit, so this is the one that stops a PR that edits a workflow.
3. **Repo settings:** the runner is registered on this repository only (no org runner group), and fork PR
   workflows wait for approval (Settings > Actions > General > Approval for running fork pull request workflows
   from contributors: **Require approval for all external contributors**, as on MapPacker).

Tokens: the workflow token is in the environment only of the steps that call `gh` (the PR's head and the commit
status, the release's version check, which reads the releases with a read-only token); no step that runs Unity or
builds a player gets it, and the checkout keeps no credentials (`persist-credentials: false`). The release is
published by a hosted job, never from the PC.

Builds that ship: player-build and release-build check out into `trusted\`, where no PR's code is ever checked
out or built, so nothing a PR compiled or imported reaches a player or a release zip through a shared
`unity/Library` (The workspaces, above). This keeps PR build output apart; it is not a sandbox. unity-verify runs
the PR's code as Drew, with his files and network, so that code could still write anywhere on the PC. That is why
Unity verify is dispatched only for a PR Drew has read. It is not routine: the office lead's end pass runs the same checks locally, and the runner stays for releases and the GPU round (Revisit: a failure the end pass missed that Unity verify would have caught).

## Setup (done once, Nov 30)

1. The runner, 2.338.2 like `sba-pc`, in `C:\actions-runner-unity` (the release zip from github.com/actions/runner,
   its sha256 checked against the release notes), registered with a repo token
   (`gh api -X POST repos/drewkeriazes-personal/SnowboardAnywhere_Unity/actions/runners/registration-token --jq .token`):

   ```
   .\config.cmd --url https://github.com/drewkeriazes-personal/SnowboardAnywhere_Unity --token <token> --name sba-pc-unity --labels sba-pc-unity --work _work --unattended
   ```

   No `--runasservice`: a service runs in session 0, without Drew's desktop, GPU and Unity license.
2. The hook: from a checkout of `main`, `powershell -ExecutionPolicy Bypass -File tools\pc-runner\install_hook.ps1`.
   It copies `main`'s `job_started.ps1` and `.github/maintainers.txt` to `C:\sba-runner-hook-unity\` and sets
   `ACTIONS_RUNNER_HOOK_JOB_STARTED` in `C:\actions-runner-unity\.env`. Run it again whenever either file changes on
   `main`, then restart the runner (it reads `.env` only at start).
3. The environment `sba-pc-unity` (Settings > Environments), deployment branches: `main` only.
4. The tray: the Startup shortcut `SBA Unity runner.lnk`
   (`%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup`), beside MapPacker's `SBA runner.lnk`:
   target `C:\Windows\System32\conhost.exe`, arguments
   `--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\sba-runner-tray\runner_tray.ps1 -RunnerDir C:\actions-runner-unity -Name "SBA Unity runner"`,
   working directory `C:\actions-runner-unity`.

Settings > Actions > Runners then shows `sba-pc-unity` Idle, with the labels `self-hosted`, `Windows`, `X64`,
`sba-pc-unity`.

## The tray

`tools/pc-runner/runner_tray.ps1` is the canonical copy; it runs from `C:\sba-runner-tray\runner_tray.ps1`, so copy
it there after a change (both runners' trays use that one file). It starts `<RunnerDir>\run.cmd` with no window, in
Drew's session, and puts an icon in the notification area whose tooltip and menu say `-Name` (`SBA runner`, the
default, for MapPacker's `sba-pc`; `SBA Unity runner` for this one) and the state: stopped, idle, or running a job.
Menu: Show output (a live tail of `<RunnerDir>\_tray\run.log`; double-click does the same), Open diag logs, Start
runner, Stop runner, Stop runner and exit. Each runner folder gets its own tray (a second tray for the same folder
exits at once). Idle, a runner is about 70 MB and near-zero CPU.

## Taking it offline

- For a while: tray > **Stop runner** (or **Stop runner and exit**). Dispatched runs wait in GitHub's queue (24
  hours at most) and start when the runner is back (tray > Start runner, or log on again).
- Not at logon: delete `SBA Unity runner.lnk` from the Startup folder.
- For good: stop it, then in `C:\actions-runner-unity` run `.\config.cmd remove --token <token>` (the token from
  Settings > Actions > Runners > sba-pc-unity > Remove, or
  `gh api -X POST repos/drewkeriazes-personal/SnowboardAnywhere_Unity/actions/runners/remove-token --jq .token`),
  delete the Startup shortcut and the folder.
