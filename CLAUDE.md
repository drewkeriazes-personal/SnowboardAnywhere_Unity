# SnowboardAnywhere Unity port: working notes for Claude

**Read this first (FEAT-399, U-01).** This repo is the Unity port (EPIC-19, drewkeriazes-personal/SnowboardAnywhere#882; #882 is full at 100 sub-issues, so new cards are sub-issues of the continuation, SnowboardAnywhere#906): a copy of the TS game repo with its full history, then `game/` removed. Plan of record: `docs/unity-port-plan.md` (decisions D1 to D8, every story and its done-when). The notes below the line are the Unity 6.3 notes (FEAT-400, U-02); the TS game's own notes stay in the TS repo's `CLAUDE.md`.
- Port source: the TS game is drewkeriazes-personal/SnowboardAnywhere (checkout `C:\Users\Drew\git\SnowboardAnywhere`). The history is shared, so `git show <commit>:game/src/...` works here for any TS commit up to the copy (01077ed).
- Checkouts: this repo is `C:\Users\Drew\Projects\SA_Unity\SnowboardAnywhere_Unity`; worktrees go beside it (`git worktree add ..\wt<n> -b issue-<n>-<slug> origin/main`, then `node tools/seed_library.mjs ..\wt<n>`, which copies the main checkout's Unity `Library` so the first run skips a full import; `claim.mjs` does both). Run `gh repo set-default drewkeriazes-personal/SnowboardAnywhere_Unity` in a new clone so PRs never open on the TS repo.
- Golden physics traces (FEAT-398) are in `fixtures/traces/`. They are recorded in the TS repo (`game/tools/trace_record.mjs`); copy them here when the TS physics changes.
- Claim a card by pushing its branch before any other work; stop if the push fails. One owner per `.unity` or `.prefab` file; build scenes from code where possible.
- Unity CLI from agent shells: the native `unity` CLI. Commit before big asks to Unity's Claude Code plugin; it edits the open Editor.
- CI (U-03) runs only license-free `dotnet test`; Unity builds and anything on the GPU run on Drew's PC. Say in the PR what you ran and what needs Drew's GPU.

---

## Stack and layout

- Unity **6000.3.29f1** (6.3 LTS, pinned because it has GameCI images `unityci/editor:ubuntu-6000.3.29f1-windows-mono-4` and `-mac-mono-4`; some patches have none, so check Docker Hub before moving the pin). URP with a Forward+ renderer, Mono scripting backend, API compatibility .NET Standard 2.1, the Input System package (Active Input Handling: Input System Package), Asset Serialization Force Text, Visible Meta Files. Targets: Windows and Apple Silicon (D3).
- **This repo plays resort packs; it does not build them** (EPIC-16): the pipeline lives in `C:\Users\Drew\git\MapPacker-SnowboardAnywhere` (drewkeriazes-personal/MapPacker-SnowboardAnywhere), which publishes packs as releases (`gh release download synth/v5 -R drewkeriazes-personal/MapPacker-SnowboardAnywhere -p synth.zip`, unzipped into `packs/synth/`). Pipeline work is a MapPacker card and PR. The pack layout is MapPacker's [`docs/pack-format.md`](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere/blob/main/docs/pack-format.md). Never junction or symlink a folder into a worktree's `packs/`: `git worktree remove` follows it and empties the target.
- Coordinates are local metres: pack x east, y north, z up. Unity is x east, y up, z north, and every conversion goes through `WorldFrame` (`unity/Assets/Game/World/`, U-40). Never put lat/lon in the renderer or physics.

| Path | What |
| --- | --- |
| `unity/` | The Unity project: `Assets/`, `Packages/manifest.json` and `packages-lock.json`, `ProjectSettings/`, and `unity/.gitignore` (github/gitignore `Unity.gitignore`; it ignores `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Builds/` and the generated `*.csproj`, `*.sln`, `*.slnx`) |
| `unity/Assets/Scenes/Main.unity` | The one scene in Build Settings |
| `unity/Assets/Editor/Build.cs` | Batchmode player builds (`SnowboardAnywhere.EditorTools.Build.Windows`, `.Mac`, and `.Release` for both) into `unity/Builds/<platform>/`; release zips: `tools/release/package.mjs` (`docs/dev/releases.md`) |
| `unity/Packages/com.snowboardanywhere.<area>/` | Embedded packages of plain C# (`Runtime/` with an asmdef that sets `"noEngineReferences": true`): `pack` (U-10), `sim` (U-13). Unity picks up an embedded package with no `manifest.json` entry |
| `dotnet/SnowboardAnywhere.<Area>/` | A hand-written SDK-style `.csproj` over that package's `Runtime/**/*.cs`: `netstandard2.1`, `LangVersion` 9, `EnableDefaultCompileItems=false` |
| `dotnet/SnowboardAnywhere.<Area>.Tests/` | `net8.0`, NUnit 3.x (so the tests port into Unity's test runner), referencing the project above |
| `.vscode/extensions.json`, `unity/.vscode/` | The VS Code Unity extension recommendation, and explorer and search settings that hide `Library/`, `Temp/`, `obj/` and the `.meta` files (the rest of `.vscode/` stays gitignored) |
| `fixtures/` | Golden physics traces (FEAT-398) and pack fixtures the tests compare against |
| `.github/workflows/checks.yml` | `dotnet test` on every `dotnet/*.Tests/*.csproj`, plus the repo rules (U-03). Keep the name: `pr-review.yml` waits for it |
| `.github/workflows/unity.yml` | GameCI EditMode and PlayMode tests and players, off: manual only and needs a Pro seat's `UNITY_SERIAL` (U-90) |

The `.csproj` files live outside `unity/` because `dotnet build` writes `bin/` and `obj/` next to the project, and Unity would import those DLLs and fail on duplicate types.

## C# limits

- Unity 6.3 compiles C# 9: no init-only setters, no covariant returns, no module initializers. Records need an `IsExternalInit` shim, and Unity can't serialize them. The API surface is .NET Standard 2.1. Code under `unity/Packages/com.snowboardanywhere.*/Runtime/` keeps to these limits so it compiles in both Unity and `dotnet/`.
- Physics and pack code is UnityEngine-free, in double precision with `System.Math` (D6). `UnityEngine` types stay in `Assets/` and in a package's non-Runtime folders.
- **Port the behaviour exactly, write clean C# (FEAT-494).** The goal is a Unity game that plays like the latest TS game, written as C# a senior reviewer would approve. When porting, carry every behaviour detail across: constants, update order, edge cases, clamps, and the why a C# reader needs. The TS game and its history are always there to read (the TS checkout named at the top of `CLAUDE.md`, or `git show 01077ed:game/src/...` in this repo), so the C# never mirrors TS to stay traceable. Each ported type's summary names its TS source once (`Port of game/src/sim/Rider.ts`); the longer TS history stays in the TS file. A later TS fix ports by reading its TS diff and matching the behaviour under the tests, not by matching lines. Do not carry TS idioms across: no lowercase public members, no `Dictionary<string, object>` as a JS object, no strings where an enum belongs, no long `Action<>` callbacks. Fidelity is proven by the golden traces and the parity tests, not by matching TS names. A TS behaviour a change drops (an initial value, a reset path, a first sample) is a regression unless the card or `docs/port-decisions.md` says otherwise; it is never a taste call. JS number semantics (`Sim.DetMath`) are a behaviour, not a style: use them only where a result must match TS bit for bit (RNG, hashes, seeded placement). Rules: `docs/dev/csharp-conventions.md`. Code already ported in TS style is converted by the Phase 8 cards (`docs/unity-port-plan.md`); until its card lands, a small fix in such a file keeps the file's style, and anything new follows the conventions.

## Choosing what to build

- **Matching TS is the floor, not the ceiling** (Drew, Nov 30). Nothing a player can see or feel may regress, and the traces must pass. Improvements that are based in fact and worth their cost in effort, Drew's GPU and playtest time, and risk are welcome. Before porting something, find out why TS did it that way, then walk the decision tree in `docs/port-decisions.md` (Drew, Dec 11: "as TS does" is not a reason; Mac is the lowest priority). It also holds the register of shortcuts taken to move forward, each with the trigger for revisiting it. When you take a shortcut on purpose, add a row there.

## Setup, Editor, builds

- Machine setup (once): `docs/dev/setup.md`. The Editor is `C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe`.
- **Unity CLI from agent shells:** the native `unity` CLI (1.x, `unity --version`), never the Unity Hub command line (it fails from Claude Code shells unless `ELECTRON_RUN_AS_NODE` is cleared). Useful: `unity editors`, `unity license status`, `unity open unity --until-ready`, `unity status`, `unity close unity`. The Editor, batchmode included, needs an active license: if `unity license status` shows none, Drew runs `unity auth login` and `unity license activate --personal --accept-eula`. Sessions never activate it themselves.
- Build a Windows player from the repo root (exit 0 and `unity/Builds/Windows/SnowboardAnywhere.exe` on success; `.Mac` builds `unity/Builds/Mac/SnowboardAnywhere.app`):
  ```
  "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.EditorTools.Build.Windows -logFile -
  ```
  Batchmode can't open a project that is already open in the Editor; close it first (`unity close unity`).
- Code editor: **VS Code** with the Unity extension (`visualstudiotoolsforunity.vstuc`, recommended in `.vscode/extensions.json`; it pulls in C# Dev Kit and C#). The project carries `com.unity.ide.visualstudio` 2.0.29, which serves both VS Code and Visual Studio; never add the deprecated `com.unity.ide.vscode`. In the Editor, Edit > Preferences > External Tools > External Script Editor: Visual Studio Code (a per-user preference, not a project file), then Regenerate project files. That writes `unity/unity.slnx` and the `*.csproj` files (gitignored). Open the `unity/` folder in VS Code; `dotnet build unity/unity.slnx` checks them headlessly.
- Visual Studio 2026 ("Game development with Unity" workload) is the supported second editor, for heavy debugging and refactors: set External Script Editor to Visual Studio 2026 and Regenerate project files (`docs/dev/setup.md`).
- **Unity's Claude Code plugin:** `claude plugin install unity@claude-plugins-official --scope local` (the official directory, already configured in Claude Code). The same plugin is `unity@unity-agent-plugin` after `claude plugin marketplace add Unity-Technologies/unity-agent-plugin`. The project carries `com.unity.pipeline` (`unity pipeline install --project-path unity`), which the plugin's skills drive. They need the Editor open: `unity open unity --until-ready`, then `unity status`. **Commit before big asks to the plugin**: it edits scenes and assets in the open Editor, and a clean tree is the only undo.
- Commit before letting any Unity tool (the Editor, batchmode, the plugin, a package upgrade) rewrite assets, so its changes show as their own diff. Review that diff and drop churn in `ProjectSettings/` and `packages-lock.json` that the change did not need.
- Every asset under `unity/Assets/` and `unity/Packages/` has its `.meta` committed with it (Visible Meta Files). A missing `.meta` gets a new GUID on the next import and breaks every reference to the asset. Never commit `unity/Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Builds/`, `obj/` or `bin/`: check `git status` before each commit.
- **One owner per `.unity` or `.prefab` file** at a time (Smart Merge helps but is no lock); build scenes and objects from code where possible.

## Merging Unity YAML (Smart Merge)

`.gitattributes` marks scenes, prefabs, assets, materials, animations and `.meta` files `-text merge=unityyamlmerge diff`, and binaries under `unity/` as LFS. Git does not run Smart Merge by itself: on a conflict in one of those files, run `git mergetool`. Set it up once per machine:

```
git config --global merge.tool unityyamlmerge
git config --global mergetool.unityyamlmerge.trustExitCode false
git config --global mergetool.unityyamlmerge.cmd "'C:/Program Files/Unity/Hub/Editor/6000.3.29f1/Editor/Data/Tools/UnityYAMLMerge.exe' merge -p \"\$BASE\" \"\$REMOTE\" \"\$LOCAL\" \"\$MERGED\""
```

Update the path when the pin moves. Git LFS (`git lfs install` once) stores textures, models, audio, fonts and native libraries under `unity/`; packs (`*.zip`) never go in LFS or git.

## Checks

- New code that reads a field (a rider's `Edge`, a mode's state) first greps every place that writes it, and handles or names each one: `Rider.TurnRound()` flips `Edge`, so a turn tracker that ignored it ended a turn on every switch. Build X lists them as `Cases:` (`docs/BOARD.md` rule 2).
- Tests drive the shipped code path. When a change moves a TS-parity expectation, re-record it from TS with the same change applied; never make members internal or add `InternalsVisibleTo` to keep a test on the old behaviour.
- CI (`.github/workflows/checks.yml`, U-03) runs only license-free work: `dotnet test` on every `dotnet/*.Tests/*.csproj` and the repo rules (D7). Before pushing a change under `dotnet/` or a package's `Runtime/`, run `dotnet test dotnet/<Project>.Tests`.
- Unity builds, play mode and edit mode tests, and anything on the GPU run on Drew's PC. While building, run only your area's test assemblies (`node tools/unity_tests.mjs --assembly <name>[,<name>]`); run every assembly once, on the PR's final commit, before it is ready (`node tools/unity_tests.mjs`, which `tools/office/check.mjs` runs; Editor closed on that checkout, `SBA_PACKS` set; it finds new test assemblies itself, prints per-assembly counts and exits 1 on a failure). A PR built by several workers runs it once, after the lead merges them. Every run waits for one of the machine's Unity slots (2, `SBA_UNITY_SLOTS`; more at once slowed the same tests 20x), so start it in the background and keep working. Logic that needs no Unity goes in an engine-free core tested by `dotnet test` (seconds, in CI) rather than a Unity test. Say in the PR what you ran (the build command and its exit code, the tests and their totals) and what needs Drew's GPU. Batch Drew's GPU checks: let 3 or 4 PRs stack up, then one round of compare stills and rides.
- CI never activates Unity Personal (U-90, D7): `.github/workflows/unity.yml` (GameCI) is manual only and refuses to start without a paid seat's `UNITY_SERIAL`. Never add Unity secrets; the license reasoning is in `docs/dev/testing.md` > Unity tests and the CI license.

## Board, git and docs

- Agent team (FEAT-643): "run the board" or "office FEAT-n" works through the board an epic at a time (any open card, Ready first; not `human assistance requested`), one `builder` subagent per card doing Build X (`docs/BOARD.md` rule 2) end to end to a ready PR (`.claude/skills/office/`, `docs/dev/agent-team.md`). The PR is the gate: decide from cited sources instead of asking, and stop only for the office skill's stop list. `docs/wiki-map.md` points from topics to code; fix a pointer your change breaks.
- Start with `docs/HANDOFF.md` (the read order, picking up a card, where the port stands) and `docs/BOARD.md` (how the kanban works; the board is GitHub Projects https://github.com/users/drewkeriazes/projects/2 with one issue per card). Drew says "build FEAT-012", the session builds it on a branch, references the id in the commit, and opens a PR with `Fixes #N` so merging closes the issue. New work gets a new issue first, except a quick change Drew asks for directly that fits an open PR: make it live in that PR, not as a card another agent redoes every step for (a card for tracking is fine: the PR body names it with `Fixes #N`). A problem found along the way gets filed without asking, after searching the board for an existing card (`docs/BOARD.md` rule 3). Card ids come from `tools/card_id.py`.
- TS and Unity cards: a general idea gets a card here, a TS-only one stays in the TS repo with `ts-only`, and one wanted in both is two linked cards. The TS backlog was sorted once in `docs/ts-backlog-split.md` (`docs/BOARD.md` > TS cards and Unity cards).
- Parallel sessions: one git worktree and branch per card (`issue-<number>-<slug>`), made by hand (`claude --worktree` names branches `worktree-<name>`, which breaks the convention). Land through a PR; never commit in another session's checkout or push to `main` directly. Remove a worktree with `node tools/rm_worktree.mjs ../wt<n>` from the main checkout. Details in `docs/BOARD.md` > Parallel sessions.
- Docs travel with the change: a PR that changes what a player or developer sees updates the docs in the same PR. Keys, modes, cameras or setup steps go in `README.md`; features, code layout, test tools and setup detail go on their area's page under `docs/dev/` (index: `docs/developer-guide.md`; a new area gets a page and an index row). A PR with nothing user-facing leaves them alone.
- Docs-first PRs (BUG-089): when a PR's first push is docs only, open it as a draft and mark it ready once the code is in. Cloud sessions mark it ready through REST, not `gh pr ready`; see `docs/BOARD.md` rule 2.
- Lean code (FEAT-352, FEAT-513): before writing new code, grep for an existing helper; reuse it, use Unity or the .NET standard library, or write the minimum. Files aim under 600 lines (over 600 is a lean finding: split it when you next add to it), and no file crosses 1,000 lines in a PR; split it instead. Comments say why, a constraint or a unit, and carry no card ids or history: that lives in git and the cards. The full rules (method length, lines under 140 characters, one home per helper, move PRs, and the byte-identical DLL proof for a comment pass) are in `docs/dev/csharp-conventions.md` > Code architecture. Before the first push of any PR that changes code, run the `lean` skill (`.claude/skills/lean/`) on the branch and apply its cuts; bugs stay with `/code-review` and the PR bot. Every PR description ends with a "Not checked:" line.
- PR review comments: the Claude reviewer bot comments on every PR. When Drew replies "yes" on one (or posts "yes" / "yes 1" as a PR comment for items in the summary), `.github/workflows/pr-feedback.yml` applies and pushes it on its own. For thumbs-ups, use the `pr-feedback` skill: apply the liked ones in one commit and one push, then reply on each comment.
- Do not assert Bonvo internals from memory; the verified capture is in `docs/bonvo-teardown-and-build-plan.md`.
- No em dashes in prose.
- Commit messages: plain, no `Co-Authored-By` or session-link trailers. Commits are authored as Drew.
