# The agent team (FEAT-609, FEAT-643)

"Run the board" is Build X (`docs/BOARD.md` rule 2) in a loop. The main session claims a card and hands it to one **builder** subagent, which researches, decides, builds, tests and opens a ready PR. The PR bot reviews every PR on open, and Drew merges by hand: **the PR is the gate**, so nothing before it is one.

## Running it
- In a session on the main checkout, say "run the board", "work through epic #n" or "office FEAT-123". The `office` skill (`.claude/skills/office/SKILL.md`) holds the loop and the stop list.
- **Several sessions at once:** each takes the next free card through `node tools/office/claim.mjs next`, which pushes `issue-<n>-office` atomically, so two sessions never get the same card. `--dry-run` lists what is free; `--max` (default 3) caps the team's cards in progress so the review queue stays short.
- **Decisions, not questions.** The builder answers each open question from the repo, the TS checkout, `gh`, docs or the web, and posts its `Decisions:` with sources on the card and in the PR. A taste call is still made, marked "taste call, reply to flip it".
- **The only stops:** credentials and account actions, and irreversible actions beyond a PR. GPU stills, rides and the Editor's UI go in the PR's `Needs Drew:` line and don't block.
- **A dead session's claim** keeps its branch and the `status: in progress` label. Release it with `git push origin --delete issue-<n>-office`, `node tools/rm_worktree.mjs ../wt<n>` and the card's status set back.
- **Corrections** to how the team works go straight into the owning file (the office skill, `.claude/agents/builder.md`, `CLAUDE.md`, `docs/BOARD.md`) in a normal PR.

## Files

| File | Role |
| --- | --- |
| `.claude/skills/office/SKILL.md` | The loop, the brief, the stop list |
| `.claude/agents/builder.md` | One card end to end: research, cited decisions, build, tests, lean, check script, ready PR |
| `tools/office/claim.mjs` | Atomic claim of the next free card, WIP limit |
| `tools/office/check.mjs` | What CI can't run: `dotnet test` with the packs (`SBA_PACKS`) for changed projects, and the Unity tests for changes under `unity/` (one at a time, `office/unity.lock`). Log: `office/jobs/<n>/check.log` |
| `tools/office/guard.mjs` | The builder's PreToolUse hook: no edits outside a `../wt<n>` worktree, no secret files |

## Why it is this shape (Dec 10 review of the sessions and job logs)
The first version had a lead, an author, a read-only gatekeeper and a curator, with tiers, plan gates and a separate path for rule changes. In its first two days, 12 of 16 merged PRs changed the team's own rules and 4 changed the game. The gatekeeper cost about as much as the author (#155: ~9 min and 116k tokens, mostly rerunning suites) and found what the PR bot exists to find. The lead's hand-written briefs caused errors (wrong packs, a worktree the guard blocked), and the stops asked Drew questions the code answered. The plan step was what lifted quality in the FEAT-623 A/B, so the builder keeps it (whole-repo grep, named decisions) and drops the handoffs.
