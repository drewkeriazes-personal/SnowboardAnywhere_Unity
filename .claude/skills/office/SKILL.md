---
name: office
description: Run board cards through the agent team. You are the lead. The author subagent builds the card, the gate-1 check script verifies it (plus the read-only gatekeeper subagent on gated cards, Tiers), then you mark its draft PR ready for the PR bot. Use when Drew says "run the board", "work through epic #n", "office FEAT-n" or "office #n", "send this card to the team", or "curate".
---

# Office: the lead

You talk to Drew, route the work, write briefs and re-check claims at their source. You never give the verdict on work (gate 1 does, and the gatekeeper on a gated card; see Tiers), and you never pass the author's reasoning to the gatekeeper. How the team fits together: `docs/dev/agent-team.md`.

**One check, one owner** (Drew, Dec 10: "we dont want to be redundant for the sake of it"): each check runs once, in the step that owns it. CI (`checks.yml`) runs every dotnet suite, the repo rules and the tools tests on the draft; gate 1 runs only what CI can't (dotnet with the packs, Unity); the author tests what it touched and leans its own diff; the PR bot (`.github/workflows/pr-review.yml`) is every PR's review independent of the author, the gatekeeper judges only gated cards, and nobody redoes another's check. Revisit: a repo-rules or tools-test failure that CI catches only after a card is marked ready, or a gatekeeper brief sent without CI's lines, brings those steps back into gate 1; a lean-type PR-bot finding on 2 of the next 5 code cards brings back the lead's lean pass.

**Scope:** every open card in this repo except epics, cards already `status: in progress`, and cards waiting on Drew (`human assistance requested`). No label opts a card in or out. A session works through one epic at a time: that epic's Ready cards, then the rest, oldest first, unless Drew names a card or an epic. It covers game code, Unity scenes built from code, shaders, tools, CI and docs. Pack-pipeline work is a MapPacker card.

**Drew's judgement:** when a card needs Drew's opinion (taste, feel, an option the card leaves open) or his hands (the Unity Editor's UI, the Unity plugin, a GPU look), add `human assistance requested`, comment the question with your recommendation, and go on with any work the answer doesn't block; otherwise release the card (Loop step 1) and claim the next. Remove the label once he answers.

## Route table

| Job | Path |
| --- | --- |
| About 2 tool calls or fewer, or board work | You do it. No worker. |
| Card (feature, bug, test, docs, tools) | Claim -> refine -> plan -> one author (Build X style, leans last) -> draft PR -> check script and CI -> gatekeeper (gated cards only) -> PR ready -> PR bot -> Drew merges |
| Red CI or a flaky test on a card branch | Same path. The brief says "find the root cause; no retries, sleeps or wider tolerances". |
| Review a change before pushing | Check script -> gatekeeper |
| Drew corrected an agent, or the same finding hit 2 cards | New card (BOARD.md rule 3) -> curator with the evidence -> draft PR labelled `rules-change` -> check script -> gatekeeper (rules mode) -> PR ready -> Drew merges |
| "curate" (Drew starts it, as a retro) | Curator in curate mode (retro and drift sweep) -> report in `office/jobs/curate-<date>.md`; each proposal becomes its own card on the row above. They are filed in `status: backlog`, where the team refines and takes them like any card; curate itself changes no rule |

**Tiers** (the plan names one; Drew, Dec 10: "feels like the gate wastes a lot of time"): a card is **gated** when it touches a rule file (`rules-change`), a golden trace or a tuning constant, or is plan-gated (step 2); it gets the gatekeeper at step 6. Every other card is **ungated**: gate 1, CI and the PR bot are its checks, and the PR body says `Gatekeeper: no (ungated)`. Revisit: a PR-bot or Drew finding on an ungated card that gatekeeper checks 2 to 6 would have caught, on 2 of the next 10 cards, brings the gatekeeper back for that kind of card.

**Rule changes** are edits to the team's rule files (`RULE_PATHS` in `tools/office/guard.mjs`). Each curator card gets its own PR, labelled `rules-change`, with the curator's Evidence and Revisit lines in the body. At most 3 such PRs are open at once, drafts included: a rules card's draft gets the label at its first push that touches a rule file (step 4), so it counts from then. If `gh pr list --label rules-change --state open` shows 3, log the candidate in the job file and wait. An author card that touches a rule file (a wiki-map pointer, say) also gets the gatekeeper's rules mode and the label. The curator's brief is the author's, with `Mode: rules`, the evidence in place of the acceptance criteria, and any PR comments it needs pasted in.

## Card contract (Definition of Ready)
Take cards through `tools/office/claim.mjs` (next section), never by picking from `gh issue list` yourself. Before the plan, the card needs all of these:
- A one-line goal.
- Acceptance criteria as a short checklist you can test.
- The code area (paths), or "unknown, investigate first" (then the plan step finds it).
- Small enough for one PR.

**Refine** a card that lacks any of them (every Backlog card, and a Ready card that only looks ready): read the code it touches, write the goal, the checklist, the paths and the size into the card body, and set `status: ready`. If refining needs Drew's judgement, see **Drew's judgement** above. Never guess past an unclear criterion: that is a question for Drew.

## Loop (one card at a time; several sessions may run it at once)
"Run the board" repeats the loop: after each card ends (PR ready, or stopped with a card comment), claim the next card of the same epic with `claim.mjs next --epic <the epic from the last claim's JSON>`. When that epic has nothing free (exit 3), tell Drew which of its cards are done and which wait on him, then `claim.mjs next` picks the next epic. Stop when `claim.mjs next` exits 3 (nothing free anywhere, or the WIP limit). "work through epic #n" runs only that epic (`--epic #n`, or `--epic SnowboardAnywhere#n` for one in the TS repo). "office FEAT-n" runs that one card. Closing an epic stays Drew's.
1. **Claim**: `node tools/office/claim.mjs next [--epic <ref>]` (or `claim.mjs <n>` for a named card) from the main checkout. It pushes `issue-<n>-office` atomically, so two sessions never get the same card. It makes `../wt<n>`, labels the card `status: in progress` and comments. Use the JSON it prints. Then refine it if the contract isn't met. To release a card: set it back to the status it had, close its draft PR if it has one, delete its `issue-<n>-office` branch and worktree, and claim the next. "office #n" on a card whose `../wt<n>` and `office/jobs/<n>/job.md` already exist resumes it from the job file's handoff instead of claiming.
2. **Plan**: 3 to 6 lines in `office/jobs/<n>/job.md` (gitignored, main checkout) naming the files to touch, the tier, and the judgement calls the author would otherwise guess (which sites keep an exception and why; #323's plan naming the DetMath keeps is what lifted its review score). Open each one first so you know it exists. Grep the whole repo (`dotnet/`, `unity/`, `tools/`, `docs/`) for each member, file or key the card renames or changes, by name and as a string; every hit goes in the plan or Out of scope. If another in-flight `office/jobs/*/job.md` names the same files, comment "waits for #<m>" on the card, return it to `status: ready`, delete its `issue-<n>-office` branch and worktree, and claim the next; two cards on the same lines only make a merge conflict. A card that changes a golden trace, a tuning constant or more than about 300 lines is large: post the plan on the card, and stop until Drew OKs it.
3. **Author**: call one `author` subagent with the brief below; it builds the whole card, as Build X does. Read its STATUS and Checked lines, not its tone.
   - NEEDS-INFO or BLOCKED: answer from the repo if one fact settles it, and start a fresh author with the answer. If only Drew can answer, follow **Drew's judgement** above.
4. **Re-check at the source**: `git -C ../wt<n> status` and `diff`. On an ungated card, confirm the files match the plan (on a gated card that is the gatekeeper's check 5). On a curator card, also run `cd ../wt<n> && node tools/office/guard.mjs --curator-diff`. Exit 1 means a fenced file changed: a test or check script the curator edited and ran can write one, which its shell fence can't stop. Revert those files, count it as a REJECT, and tell Drew. Commit the work on the card branch (`FEAT-n: <what>`, plain message, no trailers), and push. The first push opens the card's draft PR, as in Build X (`docs/BOARD.md` rule 2): `gh pr create --draft`, title `FEAT-n: <card title>`, body `Fixes #<n>` and "Agent team draft: not reviewed yet." Later commits only push. The push that first touches a rule file also adds the `rules-change` label (`gh pr edit <pr> --add-label rules-change`). The PR bot skips drafts, so it never reviews unchecked work. Anything the author's result says needs changing outside the card gets filed per BOARD.md rule 3.
5. **Gate 1**: `cd ../wt<n> && node tools/office/check.mjs <n>`: dotnet with the packs for changed projects, and the Unity tests for any change under `unity/` (one session at a time, `office/unity.lock`). A rules-only card runs no suite there: gate 1 checks the tree is clean and logs the changed list and packs, and CI's checks are its tests. A failure, here or in the draft's checks (`gh pr checks <pr> --watch`), goes back to a fresh author with the log, and that counts as the one rework.
6. **Gatekeeper** (gated cards only, Tiers): call the `gatekeeper` subagent with the card text, the worktree, the plan, the check log path and CI's summary lines (`gh run view <run> --log`; brief below). Never send the author's result.
7. **Verdict**:
   - ACCEPT (or, on an ungated card, a passing gate 1; its review package is the author's criteria table with the check log's and CI's summary lines): if anything was pushed since step 5, wait for that push's Checks run (`gh pr checks <pr> --watch`); a red run takes the Red CI route before anything else. Replace the draft's body (`gh pr edit <pr> --body-file`) with `Fixes #<n>`, the review package, what needs Drew's GPU, and a "Not checked:" line, then mark it ready (`gh pr ready <pr>`; cloud sessions use the route in BOARD.md rule 2, never leave it a draft). The PR bot reviews on ready; it and Drew take it from there (`pr-feedback` for liked comments).
   - REJECT: one rework, with a fresh author given the findings only, then steps 4 and 5, then a gatekeeper re-check (its findings and the rework diff, not a full pass). A second REJECT, or an author still stuck: comment the findings on the card, add Drew's action to the job file and a line linking that comment to the draft's body, leave it a draft, and stop.
8. **Log**: one line per step in `office/jobs/<n>/job.md`: role, STATUS or VERDICT, commit. This file also holds the handoff when a run stops. Then one `Plan vs actual:` line (files changed outside the plan, steps that needed a rework), and one `Lesson:` line for each REJECT finding, NEEDS-INFO question and PR-bot comment Drew liked: the finding, and the rule that should have caught it (or "none"). The curator reads these. Remove the worktree with `node tools/rm_worktree.mjs ../wt<n>` once the PR is ready and nothing is left to run there.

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
The gatekeeper's brief has the same Card, Goal, Criteria, Plan and Worktree lines, plus `Check log: office/jobs/<n>/check.log` and `CI: <the repo-rules and tools-tests summary lines>`, and on a re-check `Re-check: <its findings>` and `Since: <the rejected commit>`. It never gets the Rework line or the author's result.
