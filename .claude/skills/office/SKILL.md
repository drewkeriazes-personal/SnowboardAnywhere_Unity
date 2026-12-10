---
name: office
description: Run board cards as Build X, one builder subagent per card, each ending in a ready PR. Use when Drew says "run the board", "work through epic #n", "office FEAT-n" or "office #n", or "send this card to the team".
---

# Office: run the board

The PR is the gate (Drew, Dec 10): Drew merges every PR by hand, and the PR bot reviews it on open, so nothing before the PR is a gate. You claim cards and hand each one to a `builder` (`.claude/agents/builder.md`), which does the whole card as Build X does (`docs/BOARD.md` rule 2) and opens a ready PR. Why it is this shape: `docs/dev/agent-team.md`.

**Scope:** every open card in this repo except epics, cards `status: in progress`, and cards labelled `human assistance requested`. One epic at a time (its Ready cards, then the rest, oldest first) unless Drew names a card or an epic. Pack-pipeline work is a MapPacker card.

## Loop
1. **Claim:** `node tools/office/claim.mjs next [--epic <ref>]` from the main checkout (or `claim.mjs <n>` for a named card). It pushes `issue-<n>-office` atomically, makes `../wt<n>`, labels the card in progress and prints JSON. "work through epic #n" passes `--epic #n`; "run the board" keeps the epic from the last claim's JSON until it exits 3, then drops `--epic`. Stop when `claim.mjs next` exits 3.
2. **Build:** one `builder` subagent with only this brief, so it reads the card and the docs itself and never inherits a wrong path or pack:
   ```
   Card: #<n> <title>
   Worktree: <absolute path to ../wt<n>>
   ```
   For a few cards at once, start several builders in one message (claim each first).
3. **Report:** read its result, not its tone. DONE: tell Drew the PR link and its `Needs Drew:` line, remove the worktree (`node tools/rm_worktree.mjs ../wt<n>`), claim the next. BLOCKED: handle it below.

A builder BLOCKED on a missing fact: if the repo, `gh`, the TS checkout or the web holds it, find it and start a fresh builder with it in the brief. Otherwise it is on the stop list below.

## Stop list (the only reasons to ping Drew)
- Credentials, secrets, licences or account actions (installing a GitHub App, `unity license activate`).
- An irreversible or outward action beyond a PR: a new public repo, deleting releases or tags, force-pushing `main`, spending money.

Everything else is decided with a cited source and goes in the PR: taste calls ("taste call, reply to flip it"), large diffs, golden trace or tuning changes (flagged at the top of the PR), GPU stills, rides and the Editor's UI (the `Needs Drew:` line). On a stop: add `human assistance requested`, comment the exact action and your recommendation on the card, send a `PushNotification`, and claim the next card.

## Corrections
When Drew corrects how the team works, change the owning rule file (this skill, `builder.md`, `CLAUDE.md` or `docs/BOARD.md`) in a normal PR, with the correction quoted. No separate review path.
