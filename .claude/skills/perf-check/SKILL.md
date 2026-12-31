---
name: perf-check
description: Measure the built Unity player's frame cost at a resort's compare spots and on a ride, and check it against the project's budgets (GPU and frame time, draw calls, triangles, memory). Use when Drew asks why the game is slow, before and after optimisation work, or when adding anything that scales with the scene (trees, chunks, shadows, particles).
---

# Performance check

`node tools/perf_budgets.mjs` runs the production player, not a bench scene, and reads Unity's own counters (`docs/dev/testing.md` > Perf budgets has every option and the report's fields). It needs the GPU, a built player and the packs, so it runs on Drew's PC: say so in the PR's `Needs Drew:` line when you can't run it. The player runs muted (`-mute`), but its borderless window covers the screen and takes the keyboard focus for the run (`docs/dev/testing.md` > Perf budgets).

## Procedure
1. Build the player from the commit to measure (Editor closed on the checkout): `Unity.exe -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.EditorTools.Build.Windows -logFile -` (`CLAUDE.md` > Setup, Editor, builds). A release player, as shipped; a development player (`Build.WindowsDevelopment`, into `unity/Builds/WindowsDevelopment/`; measure it with `--exe`) also fills `gfxUsedMB` and the per-pass GPU times, but its frame times are not the game's.
2. Before the change: `node tools/perf_budgets.mjs vail --out <scratch>/before.json`. Close what else draws on the GPU first; the 15th percentile GPU time tolerates a busy GPU, the frame times do not.
3. After the change, with the player rebuilt: `node tools/perf_budgets.mjs vail --against <scratch>/before.json`. It prints a line per view and ride window, each view's GPU time beside the old one, and every budget broken; exit 1 on a break.
4. A few spots are enough while iterating (`node tools/perf_budgets.mjs vail born-free the-slot-corner --hold 5 --ride 5`); run the whole resort before the PR. `--preset low|medium|high` measures a Graphics detail level; the default settings are Medium. When a view breaks a budget, `--ablate` at that spot names the system behind it: what hiding the terrain, the trees, the buildings, the lifts, the props, the snow effects and the shadow pass each saves; when it is the terrain, `--terms` at that spot names the shader term behind it.
5. Stutter is judged with `--vsync` (frames paced by the display, as in play); the medians and budgets with it off.

## Budgets (`tools/perf_budgets.json`)
- `desktop` (1920 x 1080, the default): frame under 16 ms at every view and on the ride, no main-thread frame over 50 ms while riding, under 1,500 draw calls and 2.5 M triangles (not TS's 2 M; the reason is in the JSON's `why`), under 1.5 M trees in memory, managed heap under 600 MB after a collection, graphics memory under 300 MB where the player reports it.
- The target is an aging mid-range gaming PC like Drew's (RTX 2070 SUPER class, 1080p, 60 fps). The MacBook Air budget was dropped on Dec 18; a real Low preset would be its own card.
- A budgeted metric that was not measured is a break, not a pass. A new budget is a new key in the JSON (a row field, or `stat.median`, `stat.p95`, `stat.max`).

## Reading a break
- GPU time up at a view: the row's `passes` (a development player) name the sky, clouds, lens and snow effects passes; the rest is the terrain, trees and shadows in URP's own passes. Compare `treesDrawn` (LOD0, LOD1, LOD2, impostors), `chunks` and `triangles` with the old report.
- Frame time up but GPU time flat: the CPU. `cpuMainMs` against `cpuRenderMs` says which thread; then the Unity Profiler on a development player.
- `ride/tuck` slow frames (`frameMs.over33`, `frameMs.max`): streaming. Terrain chunk builds and tree cell uploads are the usual causes.

## Why is it over budget
When `--ablate` has named the system but not the reason, look inside one frame. Ablation hides a system from every pass at once, so it can say "the trees" and never "the trees, drawn twice".

| Question | Tool |
| --- | --- |
| Which passes run, in what order, and which pass draws this object again? | Frame Debugger |
| Why did these draws not batch, and which shader pass and keywords did they use? | Frame Debugger (`Batch cause`, `LightMode`, `Keywords`) |
| Which pass or draw takes the GPU's time? | RenderDoc (the event browser's timer button) |
| What is in this texture, buffer or depth target at this draw? | RenderDoc |

Neither judges a budget: the Frame Debugger shows no times, and RenderDoc times a replay of the frame. The verdict is still `--against` on the release player.

1. **Build a development player** (Editor closed): step 1's command with `Build.WindowsDevelopment`. A release player's passes have no names.
2. **Get the held view's command line.** `node tools/perf_budgets.mjs vail mid-vail-wildwood --exe unity/Builds/WindowsDevelopment/SnowboardAnywhere.exe --out <scratch>/dev.json --hold 5 --ride 5` prints it. Name one spot, and keep `--out` off the saved report. Before running the line again, put quotes round the exe and every path, and set `-perfHold 600` so the view stays up. The first view in the spot's `spot.json` is held first.
3. **RenderDoc** (`C:\Program Files\RenderDoc`, not on PATH; if it is missing, tell Drew, don't install it), in PowerShell:
   ```
   & "C:\Program Files\RenderDoc\renderdoccmd.exe" capture -w -c "<scratch>\frame" "<exe>" <the rest of the line>
   ```
   Wait until the terrain and trees stop filling in (up to 3 minutes; the log says nothing until the hold ends), then press F12 with the game in front. Close the game, open the `.rdc` in `qrenderdoc.exe`, and click the timer button in the event browser. Capture on the PC you read it on. `-load-renderdoc` is the Editor's argument, not the player's: it is for capturing the Game view.
4. **Frame Debugger**: run the step 2 line by itself, open the project in the Editor, then Window > Analysis > Frame Debugger, pick the player in the target selector and enable it. Search the event list by pass name.
5. Look for a pass nobody asked for, the same objects under two passes, and one pass holding most of the time. Then find who asks for that pass (a renderer feature, a `ConfigureInput`), change it, and measure with `--against`.

**Worked example: the prepass nobody chose (#441).** The numbers are from the records. The capture steps were written afterwards: #441 was found by reading code and timing it with the effect off, and nobody has captured that frame.
- The break: the trees at Mid-Vail Wildwood stayed over their 5 ms target (#102) after their own shaders and meshes were cut. Hiding the trees would only have said "trees".
- What the frame held, from URP's source: `DrawDepthNormalPrepass` (`LightMode` `DepthNormals`) ahead of `DrawOpaqueObjects`, with the terrain and near trees in both. In the Frame Debugger that is the sign to look for: the same draws under two passes. RenderDoc's timer would then price the first one.
- Who asked: the ambient occlusion feature in `unity/Assets/Settings/PC_Renderer.asset`, left from URP's template, with `Source: DepthNormals`. No card had decided it.
- The verdict, from the release player (`docs/research/perf-log.md`, 2026-12-25, `bec13d78` against `b0678536`): worst view 8.95 to 8.04 ms, draw calls 1,367 to 824, triangles 3.42 M to 2.09 M.
- Today's frame should have no `DrawDepthNormalPrepass`. If one is back, a feature is reading normals (`docs/dev/trees.md`).

## Record
Append a dated row per measured build to the Unity table in `docs/research/perf-log.md`: commit, pack, preset, the worst view's GPU p15 and the tuck's frame median and p95, draw calls, triangles, heap, and what changed. A time more than 20% over the last row blocks the PR until it is explained (`--against` breaks on it).
