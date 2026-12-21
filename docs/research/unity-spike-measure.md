# Unity spike performance baseline (FEAT-406, U-14)

A dated record. FEAT-500 (#158) deleted the spike, its SpikeAll player and `tools/spike_measure/`; the views moved to `unity/Assets/Game/Terrain/Editor/views.json`. The game's frame cost is measured now by the player's `-perf` run and `tools/perf_budgets.mjs` (the `perf-check` skill), and the forest's by `TreesMeasure`.

The Unity port is a go. This page is the starting line for the "perform and look better than TS" goal: the whole Phase 1 spike (U-11 terrain, U-12 trees, U-13 ride in one scene) against the TS game at the same four views, on the same PC. A laptop column is to do when a laptop is available (kit below).

## Method

**Views** (`unity/Assets/Spike/Measure/views.json`, read by both games), eye camera at x, y (pack metres), heading h clockwise from north, pitch, vertical FOV, eye height above the snow:

| view | x, y | h, pitch, fov, eye | where it comes from |
|---|---|---|---|
| vail-start | -722.64, 510.17 | 162, -8, 75, 1.7 m | the TS game's Vail start: pack `meta.start`, the Back Bowls gateway landmark; pitch and FOV as FEAT-236's gpu_ab start view |
| born-free | -3245.3, 2220.8 | -2.7, -8, 75, 1.7 m | U-13's Born Free start (`RunStart`, the TS time trial's way), looking down the run |
| slot-corner | -640, 368 | 112, -4, 50, 1.7 m | `docs/compare/vail/the-slot-corner/spot.json` (view sun-up) |
| aerial | -727, 524 | 160, -18, 50, 700 m | TS `game/tools/canopy-views.json` aerial (FEAT-154), the views file gpu_ab.mjs uses by default |

**Unity** (`tools/spike_measure/unity.mjs`): the Windows player of `Assets/Scenes/SpikeAll.unity` (`SpikeAllScene.BuildPlayer`), D3D12, fullscreen 1920 x 1080, vsync and the frame cap off, Mono, a release build. With `-measure` (`SpikeMeasure.cs`) it waits for the ride to be ready, then per view: place the eye camera (the rider hidden), wait until the terrain has nothing unbuilt or in flight and no tree stem reload runs, 3 s warm-up, 10 s hold. GPU and CPU times per frame from `FrameTimingManager` (Player setting "Frame Timing Stats" on, the one ProjectSettings change), draw calls and triangles from the player's render counters, Unity's memory counters. Two passes:
- **spike**: the spike as merged, sun shadows off, near tree meshes to 1 km.
- **tslike**: the TS High settings the spike can match: main light shadows, one cascade (TS draws one 4096 map over a 520 m box round the rider, `world/Sky.ts`), 4096, soft, 300 m; terrain and near trees cast and receive; near tree meshes to 1,500 m (TS `trees/index.ts` b2 on High). Set at run time on the URP asset; no asset changed.

**TS** (`tools/spike_measure/ts.mjs`): TS `main` at 27513b7, `npx vite build`, served locally with `SHOT_PACKS`-style `/packs/` from the shared packs folder (vail, build 20261125T165832Z-503a2e, the same pack Unity read). Real Chrome 158 through Playwright's `chrome` channel (ANGLE D3D11), and once more in Playwright's Chromium (`--chromium`, what the TS repo's tools use) as a cross-check. GPU time is `game/tools/gpu_ab.mjs`'s method copied (that tool has no Chrome option): the `?headless` page stepped by `window.__step`, the High preset at pixel ratio 1, 12:00 and clear, settled the same way, then 8 rounds of 16 frames each inside an `EXT_disjoint_timer_query_webgl2` query after 10 warm-up frames (128 frames a view). Draw calls and triangles from `renderer.info` (shadow pass included), JS heap after a forced collection, CPU as the wall time of one `__step(1)` on the main thread.

**Both:** medians with the 15th percentile in brackets (gpu_ab reports the p15: another program on the GPU only adds time). Memory from outside by `procmem.ps1`: the process tree's private bytes and the Windows "GPU Process Memory" dedicated and shared counters (the Unity player; for TS every Chrome process of the run's profile), peak over the four views. Time to first ride: from process start (Unity) or browser launch (TS, a fresh profile, nothing cached) to the rider at the Born Free start with nothing loading: Unity's terrain settled, trees loaded, sim ready; TS riding (the menu's Ride pressed the moment the menu shows) with no tiles in flight, no vegetation pending and no terrain builds for three polls.

## PC: RTX 2070 SUPER, Ryzen 5 3600X, 32 GB, 1920 x 1080 (2026-11-29)

Nothing else drawing (GPU at 4% before the runs; Drew's Unity Editor was open and idle on the main checkout). Raw JSON: `docs/research/unity-spike-measure/pc-2026-11-29/`. Laptop: to do when a laptop is available.

| view | TS, Chrome | TS, Playwright Chromium | Unity spike | Unity tslike | laptop: TS / Unity |
|---|---:|---:|---:|---:|---|
| vail-start: GPU ms | 8.54 (8.01) | 11.06 (8.60) | 1.08 (1.07) | 2.14 (2.12) | to do |
| born-free: GPU ms | 12.03 (10.71) | 14.05 (12.16) | 1.29 (1.29) | 2.82 (2.79) | to do |
| slot-corner: GPU ms | 12.77 (11.06) | 12.18 (11.06) | 0.81 (0.80) | 1.47 (1.45) | to do |
| aerial: GPU ms | 12.56 (12.45) | 12.53 (12.45) | 1.00 (1.00) | 1.84 (1.83) | to do |
| CPU main thread ms (start / Born Free / Slot / aerial) | 9.9 / 15.7 / 13.9 / 13.3 | 10.9 / 14.0 / 12.6 / 13.4 | 1.3 / 1.1 / 1.1 / 1.0 | 1.3 / 1.3 / 1.2 / 1.1 | to do |
| draw calls (same order) | 716 / 915 / 570 / 430 | same | 403 / 403 / 303 / 227 | 413 / 413 / 313 / 237 | to do |
| triangles, M | 4.57 / 8.23 / 3.74 / 3.04 | same | 0.86 / 0.86 / 0.63 / 0.46 | same | to do |
| time to first ride | 23.6 s (menu at 14.9 s) | 36.5 s | 9.6 s | 8.8 s | to do |
| process private memory, peak | 2,892 MB | 2,772 MB | 1,570 MB | 1,667 MB | to do |
| GPU memory dedicated / shared, peak | 748 / 350 MB | 749 / 354 MB | 303 / 264 MB | 337 / 268 MB | to do |
| JS heap / Unity "Total Used Memory" | 919 MB | 919 MB | 530 MB | 500 MB | to do |

Repeatability: a shorter TS Chrome run (2 rounds) gave 7.99 / 11.48 / 10.14 / 12.44 ms, and FEAT-236 measured 7.05 / 10.18 / 9.37 / 11.65 ms with gpu_ab.mjs at its views, so TS GPU times hold within about 1 to 2.5 ms between runs. Unity GPU times repeated within 0.02 ms over three runs. Unity's time to first ride was 8.8 to 15.5 s over four runs (the slow ones were the first launch after a build or an unzip); TS Chrome 23.1 to 23.6 s over two.

## How comparable

- **GPU time: comparable as a measure, not as a picture.** Both are GPU timestamps over the whole frame (TS: a timer query round one `__step`, shadow pass included; Unity: `FrameTimingManager.gpuFrameTime`). Both at 1920 x 1080, no MSAA, same pack, same camera. But the spike draws far less (list below), so the Unity columns are a floor, not the cost of a finished port. TS runs through ANGLE on D3D11, Unity on native D3D12.
- **CPU time: not comparable.** TS's number is the main-thread wall time of a stepped frame, which includes WebGL submission and waits on the GPU; Unity's is the main thread's own time. Read them only as "TS's main thread is busy about 10 to 15 ms a frame at these views".
- **Draw calls and triangles: rough.** TS counts both the main and shadow passes. Unity's are the release player's render counters: each indirect tree draw counts as one call, and its instances' triangles are not counted (the near and impostor trees drawn are in the JSON: 1.6 k to 42 k near and 206 k to 393 k impostors a view). The terrain's selected chunks hold 1.9 to 2.4 M triangles before frustum culling.
- **Memory: rough, and against Unity.** Each spike part loads its own `PackReader`, so Unity holds the pack up to three times. Chrome's figure is every process of the profile (browser, GPU, renderer, utility).
- **Time to first ride: not like for like.** Unity has no menu, no audio, no lifts or colliders to build; TS waits on its menu (14.9 s to the menu, 2.2 s more to riding, 6.5 s more until nothing loads). TS cached nothing (a fresh profile); Unity has no cache to use.

## What the spike leaves out

TS costs from the TS perf docs, on this PC at 1920 x 1080 High. FEAT-086's ablation is wall clock with vsync off and was taken before FEAT-236 and FEAT-237, so it overstates; gpu_ab numbers are GPU time.

| left out of the spike | TS cost where measured |
|---|---|
| Terrain shading detail: snow bump normal, moguls, rock and talus textures, glints, snow tone, cover levels, AO, tracks, corduroy, canopy tint | terrain share 2.8 to 3.5 ms at the start, 1.5 to 1.7 ms at Born Free; all detail off saved 2.6 / 3.3 ms (perf-log, FEAT-236) |
| The full sunlight model (snow wrap, glints) and the hemisphere light | sun 4.6 ms, hemisphere 1.3 ms at the start (FEAT-086 ablation) |
| Shadows as TS draws them (the spike pass draws no shadows; tslike casts terrain and near trees only) | 0.3 to 0.9 ms GPU, map pass and lookups together (gpu_ab, FEAT-237); the shadow pass at the start is 311 calls, 1.4 M triangles |
| Sky dome and clouds, weather, valley fog | clouds 1.3 ms at the start, 0.5 ms in the forest (FEAT-086) |
| Tree look: alpha cards to 800 m, LOD cones and crossed quads, per-tree tint, sway, shrubs, clumps (the spike draws solid stand-in meshes and one impostor quad) | trees 0.1 ms at the start, 1.3 ms in the forest (FEAT-086); 79 to 109 calls and 1.0 to 2.4 M triangles (perf-log) |
| Lifts, bridges, roads, buildings | at Born Free: bridges 2.5 ms (180 calls), roads 1.7 ms, lifts 1.5 ms (FEAT-086) |
| Rocks, signs and landmarks, people | not measured on their own (rocks: 0.07 M shadow triangles) |
| The rider rig, snow spray, tracks and deformation, speed lines | deform 0.1 to 0.5 ms main thread (FEAT-086); GPU not measured |
| Colliders, game modes, menus, audio | main thread; TS game logic is under 2 ms a frame (perf-pass-2026-11) |

## Laptop (to do when a laptop is available)

1. On this PC, build the kit: the player (`SpikeAllScene.BuildPlayer`), a TS build (`npx vite build --outDir <dir>` in the TS checkout's `game/`), then `node tools/spike_measure/kit.mjs --ts-dist <dir>`. It writes `unity/Builds/SpikeMeasureKit.zip` (about 180 MB; gitignored, never uploaded).
2. Copy the zip and `C:\Users\Drew\Projects\SA_Unity\packs\vail` (about 300 MB) to the laptop by USB stick.
3. On the laptop follow `README-laptop.txt` in the zip: unzip, put the pack at `packs\vail` beside the scripts, then `npm install`, `node unity.mjs --out results --size native`, `node ts.mjs --out results --size 1920x1080`, `node report.mjs results`. It needs Node 20 or later and Chrome; plug the laptop in.
4. Paste the table from `report.mjs` and the `results` folder back; the laptop column above gets those numbers.
