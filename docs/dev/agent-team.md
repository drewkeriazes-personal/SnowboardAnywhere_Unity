# The agent team (FEAT-609, FEAT-643, FEAT-649)

"Run the board" is Build X (`docs/BOARD.md` rule 2) in a loop. The main session claims a card and hands it to one **builder** subagent, which researches, plans, builds, tests and opens a ready PR. The PR bot reviews every PR on open, and Drew merges by hand: **the PR is the gate**, so nothing before it is one.

**One recipe, one office layer.** Rule 2 is the recipe for a session with Drew and for a builder alike. The office files hold only what an unattended run does differently: nobody to ask, a critic in place of Drew's refine round, a result block, a run line, and a retro in place of Drew's live corrections. A step that would help both flows goes in rule 2, never in the office files.

## Running it
- In a session on the main checkout, say "run the board", "work through epic #n" or "office FEAT-123". The `office` skill (`.claude/skills/office/SKILL.md`) holds the loop and the stop list.
- **Several sessions at once:** each takes the next free card through `node tools/office/claim.mjs next`, which pushes `issue-<n>-office` atomically, so two sessions never get the same card. It takes the card covering the most unfinished rows of `docs/parity-audit.md` (sections 2 to 4: open or gap; section 5: partly or not ported) first, since the office's job is the way to parity. `--dry-run` lists what is free, with each card's parity rows; `--max` (default 3) caps the team's cards in progress so the review queue and the usage limit hold.
- **The main checkout's leftovers.** Every claim leaves its local `issue-<n>-office` branch behind, since `rm_worktree.mjs` removes only the worktree. Before the push, the claim checks the main checkout: a local branch merged into `origin/main` is moved to the new claim (nothing is lost), and so is one whose tip is a closed or squash-merged PR's head, since GitHub keeps that commit. One with commits no PR's head matches (behind its PR counts), one still checked out in a worktree, or a non-empty `../wt<n>` stops that card unpushed with the command that clears it: `next` tries the next card, and `claim.mjs <n>` exits 4. If the worktree or the label fails after the push, the claim names the step, undoes itself (label, worktree, local branch, then the pushed branch) and exits 1, so the card is free again. It removes only what it made: another worktree at `../wt<n>`, one with changes, or a pushed branch that moved on is left and reported, and an undo that fails prints its command. A failed draft PR or comment only warns, and the claim stands.
- **Decisions, not questions.** The builder answers each open question from the repo, the TS checkout, `gh`, docs or the web, and posts its plan (`Decisions:` with sources, `Cases:` for every writer of the state its code reads) on the card before its first edit. A taste call is still made, marked "taste call, reply to flip it".
- **The plan critic (on trial).** Before the first edit the builder starts one `critic`: a cheap, read-only, fresh-context subagent that reads the plan, the card and the code the plan cites, and returns at most 5 challenges. The builder takes or rebuts each. It never sees code and runs nothing, so it is not the old gatekeeper. Each PR's run line records what it changed; the retro cuts it if that stays at nothing.
- **The only stops:** credentials and account actions, and irreversible actions beyond a PR. GPU stills, rides and the Editor's UI go in the PR's `Needs Drew:` line and don't block. GPU stills, perf runs and rides also go in a `GPU round:` line with the label `gpu: pending`: that is the list the GPU round shoots and Drew marks in one sitting (`docs/pc-runner.md` > The GPU round).
- **A dead session's claim** keeps its branch and the `status: in progress` label. Release it with `gh pr close <pr>` (its draft), `git push origin --delete issue-<n>-office`, `node tools/rm_worktree.mjs ../wt<n>` and the card's status set back.
- **Corrections** from Drew go straight into the owning file in a normal PR. **"Office retro"** (Drew calls it; never scheduled, never per card) turns the bot's and Drew's comments on the merged office PRs, plus a blind audit of every fifth, into one batched rules PR. Each retro is written up under `docs/dev/retros/`, and the next one starts where the last one's PR merged. Between retros, what waits on Drew (merge order, taste calls, `Needs Drew:` lines, stops) is in one `Decision queue` issue the office keeps current.

## Files

| File | Role |
| --- | --- |
| `docs/BOARD.md` rule 2 | Build X: research, plan, build, check, ship. Shared with sessions Drew runs by hand |
| `.claude/skills/office/SKILL.md` | The loop, the brief, the run line, the stop list, the retro |
| `.claude/agents/builder.md` | What an unattended run adds to rule 2: no questions, the critic, the result block |
| `.claude/agents/critic.md` | One round of challenges to a plan, before any code |
| `tools/office/claim.mjs` | Atomic claim of the next free card, WIP limit |
| `tools/office/parity.mjs` | The unfinished rows of `docs/parity-audit.md` per card (each table judged by its Outcome or Coverage column), for the claim order |
| `tools/office/check.mjs` | What CI can't run: `dotnet test` with the packs (`SBA_PACKS`) for changed projects, and the Unity tests for changes under `unity/` (one at a time, `office/unity.lock` in the main checkout). Log: `office/check.log` in the checkout it runs in. A pass is not rerun on the same commit |
| `tools/office/guard.mjs` | The builder's PreToolUse hook: no edits outside a `../wt<n>` worktree, no secret files |
| `tools/office/usage.mjs` | Where the tokens go, from the session transcripts: cost per agent type and session, cache rebuilds, the share before the first edit. `--check` holds the last week to `usage_budgets.json` (baseline: `docs/dev/retros/2026-12-15-usage.md`) |

## Why it is this shape

**Dec 10, the first two days.** The first version had a lead, an author, a read-only gatekeeper and a curator, with tiers, plan gates and a separate path for rule changes. 12 of 16 merged PRs changed the team's own rules and 4 changed the game. The gatekeeper cost about as much as the author (#155: ~9 min and 116k tokens, mostly rerunning suites) and found what the PR bot exists to find. The lead's hand-written briefs caused errors (wrong packs, a worktree the guard blocked), and the stops asked Drew questions the code answered.

**Dec 10, two blind A/Bs against a plain Build X subagent (#86, #273).** One win each, at the same cost (about 21 minutes and 63 turns per arm on #273).
- Research was not the gap: both #273 arms read the same files, `Rider.TurnRound()` included, before their first edit. Only one handled it, and it then proved its test by deleting the handling line. So rule 2 asks for a `Cases:` list and a bite check, for both flows.
- The office arm posted its `Decisions:` after its commit, so nothing challenged the plan. On #86 its plan listed a dropped TS behaviour as a taste call (PR #361), which a reader of the plan alone could have caught. The PR bot passed #370 with no findings. Hence a critic that reads the plan, on trial.
- The builder stays a custom agent: the A/B does not separate the agent type from the rules it was given, and the custom agent keeps the guard hook and a fixed prompt. Its prompt no longer repeats rule 2, which is how the two drifted apart.
- The office arm reported skips it had not looked into, and the Build X arm avoided `check.mjs` because it wrote into the main checkout. Both are fixed in rule 2 and the script.
