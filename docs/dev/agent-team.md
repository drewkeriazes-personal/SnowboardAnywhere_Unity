# The agent team (FEAT-609, FEAT-612)

A main Claude session, the **lead**, plans each card and one **author** subagent builds it, as Build X does (`docs/BOARD.md` rule 2). A script (gate 1) checks it; the read-only **gatekeeper** subagent, which never sees the author's reasoning, runs only on gated cards: rule files, golden traces, tuning constants and plan-gated cards (Tiers in `.claude/skills/office/SKILL.md`). The lead opens a draft PR at the card's first commit and marks it ready once its gates and CI pass; then the PR bot, the review independent of the author on every PR, and Drew review it. This is the personal setup from the Office Agent Team Playbook v2 (Dec 5, 2026), on top of this repo's board, worktrees and PR automation. The full playbook, with what was taken from v2 and what was left out, is the "Office Playbook: SnowboardAnywhere" doc.

**Scope:** every open card except epics, cards in progress, and cards labelled `human assistance requested`. No label opts a card in or out. Each session works through one epic at a time (its Ready cards, then the rest, oldest first) before moving to the next epic, so related cards land together; name a card ("office FEAT-123") or an epic ("work through epic #191") to choose. The lead refines a Backlog card (checklist, paths, size, written into the card) before building it. When a card needs your judgement (taste, feel, an open option) or your hands (the Editor's UI, the Unity plugin), the lead adds `human assistance requested`, comments the question with its recommendation, and moves on; answer on the card and it removes the label. Pack-pipeline work is a MapPacker card. Criteria only you can check (GPU stills, a ride, feel) go in the PR's "Needs Drew" line, batched as `CLAUDE.md` > Checks says.

## Running it
- Any open card is the team's to take. Before building, it needs a one-line goal, testable acceptance criteria, its code paths (or "unknown, investigate first") and a size of one PR (the card contract in `.claude/skills/office/SKILL.md`); the lead writes in whatever is missing.
- In a session on the main checkout, say "run the board" or "office FEAT-123". The `office` skill holds the route table and the loop. "Run the board" keeps taking cards until none is free or 3 of the team's cards (`issue-<n>-office` branches) are in progress (`claim.mjs --max`), so your review queue stays short.
- **Several sessions at once:** start as many "run the board" sessions as you like, all on the main checkout. Each takes the next free card through `node tools/office/claim.mjs next` (sessions on the same epic take its cards in turn), which pushes `issue-<n>-office`. GitHub accepts the first push, and a second session's push is not a fast-forward, so that session moves on to the next card. Cards with any `issue-<n>-*` branch on origin are skipped, and a card whose files overlap another in-flight job goes back to Ready. `claim.mjs next --dry-run` lists what is free.
- **A dead session's claim** keeps its card: the branch, the `status: in progress` label and `office/jobs/<n>/job.md` (its handoff) stay. To resume it, say "office #n" in a new session (it reuses `../wt<n>` and the branch). To release it, close its draft PR, `git push origin --delete issue-<n>-office`, `node tools/rm_worktree.mjs ../wt<n>` and set the card back to `status: ready`.
- Cards that change a golden trace, a tuning constant or more than about 300 lines stop after the plan for your OK (the plan gate).
- **Draft PRs show what is in flight.** Each card the team is working on has a draft PR (`Fixes #<n>`), pushed at every commit. The PR bot skips drafts and pr-shepherd leaves them to their lead, so nothing reviews or pushes to the card before the lead marks it ready. Ready means the team's gates passed and it is yours to review.
- A card the team can't finish gets a card comment with the question or findings, and the lead stops. Its draft stays open with a link to that comment; a released card's draft is closed. One rework is allowed, then it comes to you.

## Rule changes and the curator
The team's own rules are the files in `RULE_PATHS` (`tools/office/guard.mjs`): `.claude/`, `tools/office/`, `tools/ci/repo_rules.py`, `CLAUDE.md`, `docs/BOARD.md`, `docs/wiki-map.md` and this page. They change through the **curator** (`.claude/agents/curator.md`), and never as a side effect of a card.
- **Where lessons come from.** After each card, the lead writes a `Plan vs actual:` line and a `Lesson:` line in its job file for every REJECT finding, NEEDS-INFO question and PR-bot comment you liked, with the rule that should have caught it. When you correct an agent, or the same finding hits 2 cards, the lead files a card for the curator.
- **What the curator writes.** The strongest form that fits: a script check with a test, then a test, then one line in the owning agent or skill file, then prose. Every change cites its evidence and carries a `Revisit:` line saying what signal shows it worked. It links `CLAUDE.md` rules instead of copying them, and it may loosen a guard, gate or check only when the card asks for it. `guard.mjs --rules-only` stops it from writing anything outside `RULE_PATHS`, and from editing its own fence and role, `.claude/settings*.json` or `CLAUDE.md` (`CURATOR_NEVER`): for those it hands you the exact line to apply. Its shell is an allowlist of reads and tests (`CURATOR_COMMANDS`) with no file redirects, so it cannot get around that fence with `sed -i`, `echo >` or a flag such as `git diff --output`. A test or check script it edited and then ran still could, so the lead runs `node tools/office/guard.mjs --curator-diff` on every curator card, and a fenced file in the diff is a REJECT. `tools/test_guard.py` pins both fences. One incident makes a rule only when you corrected it; otherwise the finding must show on 2 cards.
- **How it is reviewed.** Gate 1, then the gatekeeper in rules mode: evidence, one home, no quiet weakening, every role still checked, strongest form, a Revisit line. Then its own PR, labelled `rules-change`, which you merge. At most 3 `rules-change` PRs are open at once, so rule edits never pile up unreviewed.
- **"curate"** runs the curator over the job logs and the rule history (`git log -- <rule paths>`). It reports in `office/jobs/curate-<date>.md`: findings seen on 2 or more cards with no rule, and rule changes older than 2 weeks to keep, sharpen or cut. It also sweeps for drift: paths, scripts, labels and commands the rule files name that no longer exist, and rule files that disagree. Each proposal becomes its own card.
- **Retro:** say "curate" whenever you want one; about once a week, or after a run of cards, keeps the job logs short. It is never scheduled: you start it.

## Gates

| Gate | Run by | Checks |
| --- | --- | --- |
| 0. Plan | Lead; you for large cards | Files to touch exist, a whole-repo grep for what the card changes, scope, size, the judgement calls, tier (gated or not, in the office skill) |
| 1. Check script | `node tools/office/check.mjs <issue>` in the card worktree | Only what CI can't: clean tree, `dotnet test` on every test project that compiles a changed file, and `tools/unity_tests.mjs` for any change under `unity/` (one session at a time, `office/unity.lock`). Repo rules (with wiki-map pointers) and tools tests run only in CI (`checks.yml`) on the draft. Tests run with the packs (`SBA_PACKS`, else `packs/` beside the checkout, as in `docs/dev/testing.md`); missing synth or vail fails, and a suite with skips says `SKIPPED`. Writes `office/jobs/<issue>/check.log` |
| 2. Gatekeeper | `.claude/agents/gatekeeper.md`, fresh context, read-only; gated cards only | Check log and the draft's CI lines are fresh and green (it never reruns those suites), every criterion has a test or line, every symbol used exists, tests prove something, scope, CLAUDE.md rules. After a rework, only its findings and the rework diff |
| 3. Review | The PR bot, then you | As for every PR. You merge |

## Files

| File | Role |
| --- | --- |
| `.claude/skills/office/SKILL.md` | The lead: route table, card contract, loop, brief template |
| `.claude/agents/author.md` | Edit-mode worker. Works only in `../wt<n>` |
| `.claude/agents/gatekeeper.md` | Read-only checker. Returns ACCEPT or REJECT and the review package for the PR body. Rules mode for rule changes |
| `.claude/agents/curator.md` | Edit mode, rule files only. Turns corrections into checks or rules with evidence; "curate" reviews past rule changes |
| `tools/office/guard.mjs` | PreToolUse hook in every agent file. Blocks git writes, `gh`, installs, secret files, and writes outside `../wt<n>` or `office/jobs/`. `--rules-only` adds the curator's fence (`RULE_PATHS`) |
| `tools/office/claim.mjs` | Atomic claim of the next free card, WIP limit |
| `tools/office/check.mjs` | Gate 1 |
| `docs/wiki-map.md` | Pointers from topics to code paths and symbols. `tools/ci/repo_rules.py` fails CI when one breaks |
| `office/jobs/<issue>/` | Gitignored, main checkout: `job.md` (plan, one log line per step, `Lesson:` lines, the handoff) and `check.log`; `curate-<date>.md` reports |

Status lives on the card. The job file holds detail only. Lessons wait in job files only until the curator turns them into a check or rule; there is no lessons file to grow.

## Differences from v2
- Repo automation stays: sessions commit, push and open PRs, and the PR bots push fixes. v2's "only the human commits" is for the work setup. Here, only the workers are fenced, by their tool lists and the guard hook.
- Four roles (lead, author, gatekeeper, curator). No planner, fixer or auditor until a need shows: the lead plans, a red-CI card goes to the author with a root-cause brief, and the PR bot is the second review.
- No `AGENTS.md` or Copilot agent files, since nothing here runs Copilot. `CLAUDE.md` is the rules file.
- No active-work or changelog files: worktrees, branches and PRs show what is in flight. v2's changelog with its waiting queue is the `rules-change` label and its cap of 3 open PRs, and git history records each rule edit.
