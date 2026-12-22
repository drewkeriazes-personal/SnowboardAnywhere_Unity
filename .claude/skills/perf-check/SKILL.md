---
name: perf-check
description: Measure the built Unity player's frame cost at a resort's compare spots and on a ride, and check it against the project's budgets (GPU and frame time, draw calls, triangles, memory). Use when Drew asks why the game is slow, before and after optimisation work, or when adding anything that scales with the scene (trees, chunks, shadows, particles).
---

# Performance check

`node tools/perf_budgets.mjs` runs the production player, not a bench scene, and reads Unity's own counters (`docs/dev/testing.md` > Perf budgets has every option and the report's fields). It needs the GPU, a built player and the packs, so it runs on Drew's PC: say so in the PR's `Needs Drew:` line when you can't run it. The player runs muted (`-mute`), but its borderless window covers the screen and takes the keyboard focus for the run (`docs/dev/testing.md` > Perf budgets).

## Procedure
1. Build the player from the commit to measure (Editor closed on the checkout): `Unity.exe -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.EditorTools.Build.Windows -logFile -` (`CLAUDE.md` > Setup, Editor, builds). A release player, as shipped; a development player also fills `gfxUsedMB` and the per-pass GPU times, but its frame times are not the game's.
2. Before the change: `node tools/perf_budgets.mjs vail --out <scratch>/before.json`. Close what else draws on the GPU first; the 15th percentile GPU time tolerates a busy GPU, the frame times do not.
3. After the change, with the player rebuilt: `node tools/perf_budgets.mjs vail --against <scratch>/before.json`. It prints a line per view and ride window, each view's GPU time beside the old one, and every budget broken; exit 1 on a break.
4. A few spots are enough while iterating (`node tools/perf_budgets.mjs vail born-free the-slot-corner --hold 5 --ride 5`); run the whole resort before the PR. `--preset low|medium|high` measures a Graphics detail level; the default settings are Medium. When a view breaks a budget, `--ablate` at that spot names the system behind it: what hiding the terrain, the trees, the buildings, the lifts, the props, the snow effects and the shadow pass each saves; when it is the terrain, `--terms` at that spot names the shader term behind it.
5. Stutter is judged with `--vsync` (frames paced by the display, as in play); the medians and budgets with it off.

## Budgets (`tools/perf_budgets.json`)
- `desktop` (1920 x 1080, the default): frame under 16 ms at every view and on the ride, no main-thread frame over 50 ms while riding, under 1,500 draw calls and 4 M triangles (TS's 2 M was never met by TS at Vail; the reason is in the JSON's `why`), under 1.5 M trees in memory, managed heap under 600 MB after a collection, graphics memory under 300 MB where the player reports it.
- The target is an aging mid-range gaming PC like Drew's (RTX 2070 SUPER class, 1080p, 60 fps). The MacBook Air budget was dropped on Dec 18; a real Low preset would be its own card.
- A budgeted metric that was not measured is a break, not a pass. A new budget is a new key in the JSON (a row field, or `stat.median`, `stat.p95`, `stat.max`).

## Reading a break
- GPU time up at a view: the row's `passes` (a development player) name the sky, clouds, lens and snow effects passes; the rest is the terrain, trees and shadows in URP's own passes. Compare `treesDrawn` (LOD0, LOD1, LOD2, impostors), `chunks` and `triangles` with the old report.
- Frame time up but GPU time flat: the CPU. `cpuMainMs` against `cpuRenderMs` says which thread; then the Unity Profiler on a development player.
- `ride/tuck` slow frames (`frameMs.over33`, `frameMs.max`): streaming. Terrain chunk builds and tree cell uploads are the usual causes.

## Record
Append a dated row per measured build to the Unity table in `docs/research/perf-log.md`: commit, pack, preset, the worst view's GPU p15 and the tuck's frame median and p95, draw calls, triangles, heap, and what changed. A time more than 20% over the last row blocks the PR until it is explained (`--against` breaks on it).
