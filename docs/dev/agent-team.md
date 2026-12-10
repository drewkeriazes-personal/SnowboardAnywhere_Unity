# The agent team (FEAT-609)

A main Claude session, the **lead**, runs each `agent-ok` card through a writer and a separate checker. The **author** subagent builds the card. A script (gate 1) and the read-only **gatekeeper** subagent check it, and the gatekeeper never sees the author's reasoning. Then the lead pushes and opens the PR the usual way, and the PR bot and Drew review it. This is the personal setup from the Office Agent Team Playbook v2 (Dec 5, 2026), on top of this repo's board, worktrees and PR automation. The full playbook, with what was taken from v2 and what was left out, is the "Office Playbook: SnowboardAnywhere" doc.

**Pilot:** sim cards only (`unity/Packages/com.snowboardanywhere.sim/`, `dotnet/SnowboardAnywhere.Sim*`). Their claims can all be checked without a GPU, by `dotnet test` and the golden traces. A second area gets added once the gatekeeper has caught real issues on sim cards.

## Running it
- Label a Ready card `agent-ok`. It needs a one-line goal, testable acceptance criteria, its code paths and a size of one PR (the card contract in `.claude/skills/office/SKILL.md`). `human-only` and `pair` mark cards the team leaves alone.
- In a session on the main checkout, say "run the board" or "office FEAT-123". The `office` skill holds the route table and the loop. "Run the board" keeps taking cards until none is free or 3 `agent-ok` cards are in progress (`claim.mjs --max`), so your review queue stays short.
- **Several sessions at once:** start as many "run the board" sessions as you like, all on the main checkout. Each takes the next free card through `node tools/office/claim.mjs next`, which pushes `issue-<n>-office`. GitHub accepts the first push, and a second session's push is not a fast-forward, so that session moves on to the next card. Cards with any `issue-<n>-*` branch on origin are skipped, and a card whose files overlap another in-flight job goes back to Ready. `claim.mjs next --dry-run` lists what is free.
- **A dead session's claim** keeps its card: the branch, the `status: in progress` label and `office/jobs/<n>/job.md` (its handoff) stay. To resume it, say "office #n" in a new session (it reuses `../wt<n>` and the branch). To release it, `git push origin --delete issue-<n>-office`, `node tools/rm_worktree.mjs ../wt<n>` and set the card back to `status: ready`.
- Cards that change a golden trace, a tuning constant or more than about 300 lines stop after the plan for your OK (the plan gate).
- A card the team can't finish gets a card comment with the question or findings, and the lead stops. One rework is allowed, then it comes to you.

## Gates

| Gate | Run by | Checks |
| --- | --- | --- |
| 0. Plan | Lead; you for large cards | Files to touch exist, scope, size |
| 1. Check script | `node tools/office/check.mjs <issue>` in the card worktree | Clean tree, repo rules (with wiki-map pointers), `dotnet test` on every test project that compiles a changed file, tools tests. Writes `office/jobs/<issue>/check.log` |
| 2. Gatekeeper | `.claude/agents/gatekeeper.md`, fresh context, read-only | Check log is fresh and green, every criterion has a test or line, every symbol used exists, tests prove something, scope, CLAUDE.md rules |
| 3. Review | The PR bot, then you | As for every PR. You merge |

## Files

| File | Role |
| --- | --- |
| `.claude/skills/office/SKILL.md` | The lead: route table, card contract, loop, brief template |
| `.claude/agents/author.md` | Edit-mode worker. Works only in `../wt<n>` |
| `.claude/agents/gatekeeper.md` | Read-only checker. Returns ACCEPT or REJECT and the review package for the PR body |
| `tools/office/guard.mjs` | PreToolUse hook in both agent files. Blocks git writes, `gh`, installs, secret files, and writes outside `../wt<n>` or `office/jobs/` |
| `tools/office/claim.mjs` | Atomic claim of the next free card, WIP limit |
| `tools/office/check.mjs` | Gate 1 |
| `docs/wiki-map.md` | Pointers from topics to code paths and symbols. `tools/ci/repo_rules.py` fails CI when one breaks |
| `office/jobs/<issue>/` | Gitignored, main checkout: `job.md` (plan, one log line per step, the handoff) and `check.log` |

Status lives on the card. The job file holds detail only. A correction becomes a check, an agent-file rule or a test on its own card, never a lessons file.

## Differences from v2
- Repo automation stays: sessions commit, push and open PRs, and the PR bots push fixes. v2's "only the human commits" is for the work setup. Here, only the workers are fenced, by their tool lists and the guard hook.
- Three roles to start (lead, author, gatekeeper). No planner, fixer, curator or auditor until a need shows: the lead plans, a red-CI card goes to the author with a root-cause brief, and the PR bot is the second review.
- No `AGENTS.md` or Copilot agent files, since nothing here runs Copilot. `CLAUDE.md` is the rules file.
- No active-work or changelog files: worktrees, branches and PRs show what is in flight, and git history records rule edits.
