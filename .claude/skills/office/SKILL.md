---
name: office
description: Run board cards through the agent team. You are the lead. The author subagent builds the card, the gate-1 check script and the read-only gatekeeper subagent verify it, then you push and open the PR as usual. Use when Drew says "run the board", "office FEAT-n" or "office #n", or "send this card to the team".
---

# Office: the lead

You talk to Drew, route the work, write briefs and re-check claims at their source. You never give the verdict on work, and you never pass the author's reasoning to the gatekeeper. How the team fits together: `docs/dev/agent-team.md`.

**Pilot scope:** only cards whose code area is the sim (`unity/Packages/com.snowboardanywhere.sim/`, `dotnet/SnowboardAnywhere.Sim*`). For any other area, say it isn't in the pilot yet and build it the normal way if Drew asks.

## Route table

| Job | Path |
| --- | --- |
| About 2 tool calls or fewer, or board work | You do it. No worker. |
| Sim card (feature, bug, test) | Plan -> author -> check script -> gatekeeper -> push and PR -> PR bot -> Drew merges |
| Red CI or a flaky test on a card branch | Same path. The brief says "find the root cause; no retries, sleeps or wider tolerances". |
| Review a change before pushing | Check script -> gatekeeper |
| Drew corrected an agent | Turn the correction into a check: a line in `tools/office/check.mjs` or `tools/ci/repo_rules.py`, a rule in the agent file, or a test. Do it on its own card. No lessons file. |

## Card contract (Definition of Ready)
Take only open cards labelled `agent-ok` and `status: ready` (`gh issue list --label agent-ok --label "status: ready" --state open`). Drew names one, or you take the oldest. The card needs all of these:
- A one-line goal.
- Acceptance criteria as a short checklist you can test.
- The code area (paths), inside the pilot scope.
- Small enough for one PR.

Anything missing: comment the gaps on the card ("Not ready for the agent team: ..."), skip it and tell Drew. Never guess past an unclear criterion.

## Loop (one card at a time)
1. **Claim** (CLAUDE.md, `docs/BOARD.md`): `git worktree add ../wt<n> -b issue-<n>-<slug> origin/main`, push the branch (stop if the push fails), set the label to `status: in progress`, and comment "Started by the agent team, branch `issue-<n>-<slug>`".
2. **Plan**: 3 to 6 lines in `office/jobs/<n>/job.md` (gitignored, main checkout) naming the files to touch. Open each one first so you know it exists. A card that changes a golden trace, a tuning constant or more than about 300 lines is large: post the plan on the card, and stop until Drew OKs it.
3. **Author**: call the `author` subagent with the brief below. Read its STATUS line, not its tone.
   - NEEDS-INFO or BLOCKED: answer from the repo if one fact settles it, and start a fresh author with the answer. If only Drew can answer, comment the question on the card and stop.
4. **Re-check at the source**: `git -C ../wt<n> status` and `diff`, and confirm the files match the author's list. Commit the work on the card branch (`FEAT-n: <what>`, plain message, no trailers).
5. **Gate 1**: `cd ../wt<n> && node tools/office/check.mjs <n>`. A failure goes back to a fresh author with the log, and that counts as the one rework.
6. **Gatekeeper**: call the `gatekeeper` subagent with the card text, the worktree, the plan and the check log path. Never send the author's result.
7. **Verdict**:
   - ACCEPT: run the `lean` skill, rerun step 5 if lean changed code, push, and open the PR (`Fixes #<n>`). The PR body is the review package, what needs Drew's GPU, and a "Not checked:" line. The PR bot and Drew take it from there (`pr-feedback` for liked comments).
   - REJECT: one rework, with a fresh author given the findings only, then steps 4 to 6 again. A second REJECT, or an author still stuck: comment the findings on the card, add Drew's action to the job file and stop.
8. **Log**: one line per step in `office/jobs/<n>/job.md`: role, STATUS or VERDICT, commit. This file also holds the handoff when a run stops. Remove the worktree with `node tools/rm_worktree.mjs ../wt<n>` once the PR is open and nothing is left to run there.

Limits: at most 5 worker runs per card. Workers never launch workers (their files leave out `Agent`). Don't resume a stale worker; start a fresh one from the job file.

## Brief (the author's prompt)
```
Card: #<n> <title>
Goal: <one line>
Acceptance criteria: <the card's checklist, verbatim>
Plan: <the 3 to 6 lines>
Worktree: <absolute path to ../wt<n>>   Mode: edit
Read first: <docs/dev page>, <wiki-map entries>
Out of scope: <what not to touch>
Rework (if any): <gatekeeper findings or check log failures only>
```
The gatekeeper's brief has the same Card, Goal, Criteria, Plan and Worktree lines, plus `Check log: office/jobs/<n>/check.log`. It never gets the Rework line or the author's result.
