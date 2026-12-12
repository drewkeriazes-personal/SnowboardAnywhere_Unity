# Workspace layout and multi-session rules

Drew runs more than one Claude session on this project, and the agent team runs several more. This is the contract between them. The repo layout table is in `CLAUDE.md` > Stack and layout; the card recipe and the worktree rules are in `docs/BOARD.md`.

## Single source of truth: this repo
- `drewkeriazes-personal/SnowboardAnywhere_Unity`, branch `main`. Canonical checkout on Drew's PC: `C:\Users\Drew\Projects\SA_Unity\SnowboardAnywhere_Unity`, with each card's worktree beside it (`..\wt<n>`, branch `issue-<n>-<slug>`).
- Two sibling repos are read, not written, from here: the TS game (`C:\Users\Drew\git\SnowboardAnywhere`, the port's reference) and the pipeline (`C:\Users\Drew\git\MapPacker-SnowboardAnywhere`, which publishes the packs). Work in either is a card and a PR in that repo, under its own `CLAUDE.md`.
- Packs are not in git: they sit in `C:\Users\Drew\Projects\SA_Unity\packs`, beside the checkouts, and tools and tests find them through `SBA_PACKS` (else `packs/` beside the checkout). Never link a folder into a worktree's `packs/`.
- Code that exists only in a session's sandbox or worktree is not done. Commit on the card's branch, push, and land through a PR; rebase on `origin/main` on conflict.
- Shared notes live in `docs/` here. Where to start: `docs/HANDOFF.md`.

The TS repo's version of this page (its `game/` layout, `raw/` data and the pipeline's early divergences) is `docs/workspace-and-sessions.md` there.
