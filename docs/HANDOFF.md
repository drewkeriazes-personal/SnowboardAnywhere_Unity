# Handoff: picking up the Unity port

Read this first when you start on this repo with no context. It says what to read, where things are, how a card gets built, and where the port stands. It holds pointers, not copies: the rules live in `CLAUDE.md`, the card recipe in `docs/BOARD.md` rule 2, the detail of each system on its page under `docs/dev/`, and the port's state in `docs/parity-audit.md`. When one of those changes, this file needs no edit; when the read order or a home in it moves, fix it here in the same PR.

The TS game's own handoff (its state on 2026-11-16 and the dated notes behind it) is not here: it is `docs/HANDOFF.md` in the TS repo, and `git show 01077ed:docs/HANDOFF.md` shows the copy this repo started from.

## Read order

1. `CLAUDE.md`: the stack, the repo layout table, the C# limits, what runs where, the board and git rules. Everything else assumes it.
2. This file.
3. `docs/BOARD.md`: how the kanban works, and rule 2 (Build X), the steps from a card to a ready PR. Until #319 (FEAT-619) lands, some of its lines still describe the TS repo: `render-budgets`, `tsc`, `npm run get`, `game/node_modules` and Vite dev servers are TS-only. Here packs come from `SBA_PACKS` and the checks are `dotnet test` and `node tools/unity_tests.mjs` (below).
4. The card: `gh issue view <n> --comments`, with its Clean C# and Port decisions sections.
5. `docs/wiki-map.md` (topic to file and symbol), then the area's page under `docs/dev/` (index: `docs/developer-guide.md`).
6. When the card ports TS code: `docs/port-decisions.md` and `docs/dev/csharp-conventions.md` (both below), and the TS source.

`docs/unity-port-plan.md` is the plan of record: decisions D1 to D8 and every story with its done-when. `docs/README.md` indexes the research notes, most of them written for the TS game.

## Where things are

| What | Where |
| --- | --- |
| This repo | drewkeriazes-personal/SnowboardAnywhere_Unity, checkout `C:\Users\Drew\Projects\SA_Unity\SnowboardAnywhere_Unity`; worktrees beside it (`..\wt<n>`) |
| The TS game (the port's reference) | drewkeriazes-personal/SnowboardAnywhere, checkout `C:\Users\Drew\git\SnowboardAnywhere`. The history is shared, so `git show <commit>:game/src/...` works here up to 01077ed |
| The pipeline (packs) | drewkeriazes-personal/MapPacker-SnowboardAnywhere, checkout `C:\Users\Drew\git\MapPacker-SnowboardAnywhere`; pipeline work is a MapPacker card |
| Packs on Drew's PC | `C:\Users\Drew\Projects\SA_Unity\packs` (synth, vail, breckenridge, bigsky), named by `SBA_PACKS`; a missing one is a release download (`CLAUDE.md` > Stack and layout). Never link a folder into a worktree's `packs/` |
| The board | https://github.com/users/drewkeriazes/projects/2; a new port card is a sub-issue of SnowboardAnywhere#906 (EPIC-19's continuation, port work only); any other card goes under its area epic (#187 to #201, `CLAUDE.md`) |
| Golden traces and fixtures | `fixtures/` (recorded in the TS repo; `docs/dev/testing.md` > Physics traces) |
| The agent team | `docs/dev/agent-team.md`, `.claude/skills/office/`, `tools/office/` |

## Picking up a card

The steps are `docs/BOARD.md` rule 2; this is the short version with this repo's commands.

1. **Claim it** by pushing its branch before anything else: `git worktree add ..\wt<n> -b issue-<n>-<slug> origin/main` and push, or `node tools/office/claim.mjs next` for the agent team (it opens the draft PR). Stop if the push fails: someone else has it.
2. **Research and plan** as rule 2 says, and post the plan (`Decisions:`, `Port:`, `Cases:`) on the card before the first edit.
3. **Build** in the worktree. Plain C# goes under `unity/Packages/com.snowboardanywhere.*/Runtime/` with a `dotnet/` project and tests; Unity code goes under `unity/Assets/Game/`. Scenes and objects are built from code (one owner per `.unity` or `.prefab`).
4. **Test** what you touched: `dotnet test dotnet/SnowboardAnywhere.<Area>.Tests` for plain C#, and for a change under `unity/`, `node tools/unity_tests.mjs` with the Editor closed on that checkout and `SBA_PACKS` set (`docs/dev/testing.md`). Unity needs an active license (`unity license status`); only Drew activates it.
5. **Check and ship**: the `lean` skill, then `node tools/office/check.mjs <n>`, which must print PASS, then a ready PR with `Fixes #<n>` and the body rule 2 describes. CI runs only `dotnet test` and the repo rules; anything on the GPU goes in the PR's `Needs Drew:` line.

## Where the port stands

As of Dec 11, 2026 (`main` at f6a43ee4). The live record is `docs/parity-audit.md`; its first lines give the counts and its section 9 the gap cards.

- **The physics is at parity**: the sim checks are ported and the ten golden traces replay within 1e-9.
- **The world, the menus and the three modes are in.** What is missing is mostly wiring and view work on top of a sim that already has the behaviour: lift riding (#172), the rider drawn on foot (#485), the snow settings reaching the snow you ride (#384), the Outrun chase sounds (#430), and the other cards in the audit's section 9.
- **Not at parity yet** until the audit's sections 2 to 5 have no open or gap row and Drew has looked at the side stacks in its section 6. Until then the TS game is the reference for every behaviour.
- To see what is free: `node tools/office/claim.mjs --dry-run` lists unclaimed cards with the parity rows each one closes; `node tools/office/parity.mjs` counts the unfinished rows per card.

## Clean C# (Phase 8)

The rules are `docs/developer-guide.md` > [C# conventions](dev/csharp-conventions.md): port the behaviour exactly, write the C# a senior reviewer would approve, and the fold-in rule for converting files a card already edits. `docs/unity-port-plan.md` > Phase 8 has the stories.

Open on Dec 11: #154 (FEAT-496, the sim rename pass, in progress), #156 (FEAT-498, typed JSON), #158 (FEAT-500, delete `unity/Assets/Spike/`), #160 (FEAT-501, the `unity/Assets/Game/` rename pass) and #161 (FEAT-502, CI flags TS idioms). Closed: #152, #153, #155, #157. Until a folder's card lands, a small fix in a file still in TS style keeps that file's style. Refresh: `gh issue view <n> --json state` for each, or `docs/parity-audit.md` section 7.

## Port decisions

`docs/port-decisions.md` holds the rule (matching TS is the floor, not the ceiling; port the why, not only the how; Windows first, Mac last), the decision tree to walk before porting anything, Drew's standing calls from the TS game, and the register of shortcuts taken to move forward. Take a shortcut on purpose and you add a row.

Register rows open on Dec 11, by card: the TS names and structure (#154, #156, #158, #160), the hand-written JSON parser and the settings object that keeps unknown fields (#142, #156), the canvas emulation (#169, #170, #171), `unity/Assets/Spike/` (#158), the trees' look in the ride (#169), lift riding (#172), the out of bounds yeti's puff and the chase sounds (#430), the start at Born Free (#431) and the MSAA edge on hardware depth resolve, Vulkan and iOS only (#404). The rest stand until their trigger fires: `DetMath` at its bit-exact call sites, scenes built from code, streaming in each component's own update, Unity tests on Drew's PC only (D7), and the editor pin. Refresh: `docs/parity-audit.md` section 8, or the register's Card column.
