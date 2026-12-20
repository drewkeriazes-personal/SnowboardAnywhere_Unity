---
name: lean
description: Cut and tighten the current branch before it is pushed. Finds code that does not need to exist, duplicates something already in the repo, or makes the code harder to read, and applies the cuts that keep behavior. Quality and size only; correctness bugs are /code-review's job and the PR bot's. Use when Drew says "lean", "tighten this", "cut this down", "quality pass", "thermo review", or before the first push of any PR that changes code (CLAUDE.md, FEAT-352).
---

# Lean pass

One pass over the branch diff, by you, inline. No subagents unless the diff is over about 800 changed lines (then one Explore agent per top-level folder, each given the mountain mindset, `.claude/skills/mountain-mindset/SKILL.md`, and only its slice of the diff). Read the diff and the files it touches, nothing else unless a rule below sends you there.

## 1. Scope
- `git diff --stat origin/main...HEAD`, then `git diff origin/main...HEAD -- <files>`. Uncommitted work: add `git diff HEAD`.
- Review only added or changed lines. Old code is out of scope unless the change makes it dead or duplicates it.
- Skip docs-only diffs: say so and stop.

## 2. The ladder (for every new function, class, file, option or branch)
Take the first rung that holds and flag the code if a higher rung was available:
1. Does it need to exist? (Not asked for by the card, no caller, "for later".)
2. Is it already in this repo? This rung saves the most: grep for the name and for the idea (a lerp, a clamp, a tile lookup, a dispose loop). Link the existing one.
3. Does Unity or the .NET standard library already do it? (CLAUDE.md > Lean code)
4. Does an installed package do it? (`unity/Packages/manifest.json` and the embedded `com.snowboardanywhere.*` packages only; never add one for this.)
5. Can it be a few lines instead of a module?

## 3. Structure checks
- **File size:** files aim under 600 lines; 1,000 is the hard cap (`docs/dev/csharp-conventions.md` > Code architecture, rule 5). A file the diff adds to that is over 600 is a finding: split it now if the diff is about that area, else name it for its split card. A file that crosses 1,000 lines in this diff is a hard stop. A file already over 600 (list them with rule 5's command) may grow only by wiring, about 20 lines, with the logic in a new file; past that, split first. Either way, search the board for a split card and file one if none exists (BOARD.md rule 3), so a reason in the PR is never the end of it.
- **Length:** a method past about 80 lines (shader source excepted) is a finding; past 150 it splits. A line over 140 characters gets broken.
- **Code judo:** a restructure that keeps behavior and removes code (merge two near-copies, replace a flag-driven branch with data, delete a wrapper that only forwards).
- **Spaghetti:** one-off `if` checks for a special case dropped into shared code; a feature's logic leaking into terrain, pack or sim code that do not own it.
- **Magic:** clever indirection, string-keyed dispatch, or hidden state where a direct call would read plainly.
- **Engine boundary:** a game rule (a branch on game state, a tuning number, a timer) added to a Unity-side class, or engine-free code that reads `Time.*` or a wall clock that drives a rule; move the rule to the core and pass the time in; or a mutable static or static event added to engine-free code, which becomes a parameter or an instance the shell owns (`docs/dev/csharp-conventions.md` > Engine boundary, rules 14 to 16). Ordering Unity components and null checks on engine objects are plumbing, not findings.
- **Types:** new `!` null-forgiving suppressions, casts that hide a case, or `object` or `dynamic` where a type belongs, instead of handling the real case (`docs/dev/csharp-conventions.md`).
- **TS idioms in new C# (FEAT-494):** in any added or rewritten C# (small fixes inside a file still waiting for its Phase 8 card keep that file's style), flag lowercase public members, `Dictionary<string, object>` used as a JS object, `Sim.DetMath` math with no determinism need, strings standing in for enums, and `Action<>` callbacks with more than two parameters. The rule is in `docs/dev/csharp-conventions.md`.
- **Names and numbers:** a bare number with units gets a named constant (`ClumpReachE`); a name that needs a comment to explain it gets renamed.
- **Comments:** keep the why, a constraint or a unit; cut the what. Added comments carry no card ids and no history (dates, "Drew picked", rejected variants, tuning logs); an XML summary is at most a third of its member, a file header at most 6 lines. Before cutting a long comment, check its reasoning has a home (card, PR, `docs/`, or the TS file). A known limit taken on purpose gets `// shortcut: <limit>, <when to revisit>` and a board card (BOARD.md rule 3), not just the comment.

## 4. Never cut
Pack loading validation, `Dispose()` and `Destroy` of runtime meshes and textures on unload, fixed-timestep physics, coordinate conversions, error handling that stops silent wrong output, accessibility, or anything the card asked for.

## 5. Apply
- Sort findings: structural regressions, missed code judo, spaghetti, type holes, size, names. Keep at most 8; drop nits a reader would not miss.
- Apply the ones that keep behavior and are local to the diff. Then rerun `dotnet test dotnet/<Project>.Tests` for each touched test project, and `node tools/unity_tests.mjs --assembly <the touched areas' test assemblies>` if the diff touches `unity/` (Editor closed, packs as in `docs/dev/testing.md`). If the change touches rendering, say what needs Drew's GPU. Revisit: a TS tool name back in this skill, or 0 cuts across 10 cards.
- Leave the rest as a list for Drew with the file and line and one line on why.

## 6. Report (short)
```
Lean: -<n> lines (<before> to <after>), <k> cuts applied, <m> left for you.
Applied: <file:line> <what>   (one line each)
Left:    <file:line> <what, why it needs you>
Not checked: <what you skipped, e.g. visuals, MapPacker side>
```
