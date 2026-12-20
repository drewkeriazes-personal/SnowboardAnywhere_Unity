---
name: office
description: Run board cards as Build X, one builder subagent per card, each ending in a ready PR. Use when Drew says "run the board", "work through epic #n", "office FEAT-n" or "office #n", "send this card to the team", or "office retro".
---

# Office: run the board

The PR is the gate (Drew, Dec 10): Drew merges every PR by hand, and the PR bot reviews it on open, so nothing before the PR is a gate. You claim cards and hand each one to a `builder` (`.claude/agents/builder.md`), which does the whole card as Build X does (`docs/BOARD.md` rule 2) and opens a ready PR. Why it is this shape: `docs/dev/agent-team.md`.

**Scope:** every open card in this repo except epics, cards `status: in progress`, and cards labelled `human assistance requested`. One epic at a time unless Drew names a card or an epic; within it, the cards covering the most open or gap rows of `docs/parity-audit.md` first, because the office's job is the way to parity (`docs/port-decisions.md` > After the port catches up), then Ready, then oldest. Keep `--max` at 3: at 6 the usage limit stopped 4 of 10 runs (retro 1). Pack-pipeline work is a MapPacker card.

## Loop
1. **Claim:** `node tools/office/claim.mjs next [--epic <ref>]` from the main checkout (or `claim.mjs <n>` for a named card). It pushes `issue-<n>-office` atomically, opens its draft PR, makes `../wt<n>`, labels the card in progress and prints JSON. "work through epic #n" passes `--epic #n`; "run the board" keeps the epic from the last claim's JSON until it exits 3, then drops `--epic`. Stop when `claim.mjs next` exits 3.
2. **Build:** one `builder` subagent with only this brief, so it reads the card and the docs itself and never inherits a wrong path or pack:
   ```
   Card: #<n> <title>
   Worktree: <absolute path to ../wt<n>>
   ```
   For a few cards at once, start several builders in one message (claim each first). A builder does one job, reports and ends; all waiting (the full suite, CI) is yours (Revisit: a builder blocked over 5 minutes in #609's usage).
3. **Report:** read its result, not its tone. DONE: post the run line on the PR, update the decision queue, remove the worktree (`node tools/rm_worktree.mjs ../wt<n>`), claim the next. A PR that leaves its card open (a slice, a follow-up step) sets the card's status label back to the one the claim JSON's `was` names, so the next claim can take it. BLOCKED: handle it below. The run line is what the retro measures with, posted on every run, its numbers copied from the usage the Agent tool reports for the builder (tool uses, duration; the token figure is peak context, not spend, and per-PR usage stays out of a public repo, so cost reviews read the week's usage as a share of the plan limit); a run cut off by the usage limit says so and gives what was reported:
   ```
   gh pr comment <pr> --body "Office run: <minutes> min, <tool uses> tool calls. Parity: <n> rows closed. Cases: <n>, <n> proved to bite. Critic: <n> challenges, <n> taken. Lessons: <each PR bot finding taken, and the rule that should have caught it, or none>."
   ```
   **End pass**, when a batch's builders are DONE: merge their PRs' heads onto one integration commit and run each touched repo's own checks there once (Unity: `node tools/office/check.mjs`, with each PR's Unity bite checks listed by their exact text; MapPacker: `pytest pipeline/tests` and its format-check against the game). Fix a test or fixture failure yourself; a real logic fix goes to a fresh builder on that PR, with the failing check's output in its brief (the card plan and PR body carry the rest). Post `End pass: <commit> PASS` on each PR, watch its CI and send a red check back to it, then `/clear` before the next batch (Revisit: end-pass failures per batch, and lead context size).
4. **Decision queue:** one open issue titled `Decision queue` (make it if there is none) holds only what waits on Drew, rewritten on each report by `node tools/office/queue.mjs --write` (it reads the PR bodies, so a taste call or `Needs Drew:` line belongs there): the ready PRs in merge order (stacked and conflicting ones last; drafts are still being built), each PR's taste calls and `Needs Drew:` line, and the stop-list items. Tell Drew it changed; he reads it instead of asking for the merge order.

A builder BLOCKED on a missing fact: if the repo, `gh`, the TS checkout or the web holds it, find it and start a fresh builder with it in the brief. Otherwise it is on the stop list below.

## Stop list (the only reasons to ping Drew)
- Credentials, secrets, licences or account actions (installing a GitHub App, `unity license activate`).
- An irreversible or outward action beyond a PR: a new public repo, deleting releases or tags, force-pushing `main`, spending money.

Everything else is decided with a cited source and goes in the PR: taste calls ("taste call, reply to flip it"), large diffs, golden trace or tuning changes (flagged at the top of the PR), GPU stills, rides and the Editor's UI (the `Needs Drew:` line; GPU stills, perf runs and rides also go on the GPU round list, a `GPU round:` line and the label `gpu: pending`, `docs/pc-runner.md` > The GPU round). On a stop: add `human assistance requested`, comment the exact action and your recommendation on the card, send a `PushNotification`, and claim the next card.

## Corrections and the retro
When Drew corrects how the team works, change the owning rule file in a normal PR, with the correction quoted. Fold it into the line that already covers the topic; add a line only when none does, and say in the PR which line it went into (Drew, Dec 11: no curator, no new noise), and the signal the next retro will read to keep or cut it (`Revisit:`). A step both flows run lives in `docs/BOARD.md` rule 2 or `CLAUDE.md`; only what an unattended run does differently lives in `builder.md`, `critic.md` or this skill.

"Office retro" is the office's own corrections, and only Drew calls it. Never open a rules PR per card.
1. **Gather** the office PRs merged since the last retro PR (`gh pr list --state merged --limit 50 --json number,title,headRefName,mergedAt`, heads ending `-office`). For each: the bot's and Drew's comments (`gh pr view <n> --comments`), any follow-up PR on the same card, and the run line. Also the rule changes merged since then (`git log --oneline <last retro merge>..origin/main -- .claude/ docs/BOARD.md CLAUDE.md docs/port-decisions.md tools/office/`), read for what each one removed as well as what it added: every removed step is listed as meant or lost (retro 1 missed that #373 dropped the draft PR at the claim).
2. **Audit** every fifth of them (at least one): a fresh `general-purpose` subagent on `sonnet` gets only the mountain mindset (`.claude/skills/mountain-mindset/SKILL.md`), the card and `gh pr diff <n>`, not the PR body. It scores card criteria, correctness, tests, code quality, and scope and risk from 1 to 10 with file:line evidence, and names the most important flaw. It runs nothing.
3. **Propose one rules PR.** A miss seen once is a note in the PR; a miss seen twice, or one Drew flagged, changes a rule. Each change quotes its evidence (the PR and the comment). Prefer fixing or cutting a line to adding one, and cut a step the run lines show never changes anything: the critic is on trial on these numbers. Write rules as outcomes, not steps. Each retro also reads the `Revisit:` signals of a few of the oldest rules and cuts those that never fire, and a new model gets one trial batch, measured by end-pass failures, PR bot findings and usage (Revisit: rule count per retro). Each rule change from step 1 is confirmed (the plans and PRs since show it at work), tightened, or cut.
