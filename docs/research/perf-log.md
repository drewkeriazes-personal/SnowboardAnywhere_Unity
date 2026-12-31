# Performance log

One row per measurement (the `perf-check` skill). Tree rows come from `cd game && npx vite build && node tools/treeperf.mjs vail <spots> --gpu` on Drew's PC (RTX 2070 SUPER, ANGLE D3D11, 1920 x 1080, eye camera at the `docs/compare/` views); "trees" is the frame with the tree group drawn minus the frame without it, shadow pass included.

| date | commit | pack | view | frame ms (median) | frame calls / tris | tree calls / tris | change |
|---|---|---|---|---|---|---|---|
| 2026-11-10 | 67da46d (main) | vail | blue-sky-hornsilver/east | 7.1 | 834 / 4.78 M | 100 / 2.41 M | before FEAT-158 |
| 2026-11-10 | 67da46d (main) | vail | blue-sky-hornsilver/south | 7.5 | 857 / 4.71 M | 98 / 2.31 M | before FEAT-158 |
| 2026-11-10 | 67da46d (main) | vail | blue-sky-belles-camp/east | 6.8 | 830 / 4.60 M | 106 / 2.27 M | before FEAT-158 |
| 2026-11-10 | 67da46d (main) | vail | blue-sky-petes-express/north | 11.3 | 1354 / 5.63 M | 106 / 2.20 M | before FEAT-158 |
| 2026-11-10 | 67da46d (main) | vail | mid-vail-wildwood/east | 10.4 | 1068 / 4.70 M | 108 / 1.64 M | before FEAT-158 |
| 2026-11-10 | FEAT-158 | vail | blue-sky-hornsilver/east | 7.2 | 813 / 3.61 M | 79 / 1.24 M | near sets culled per tile, shadow prefix, cone undersides out of the shadow pass, far meshes packed to their band |
| 2026-11-10 | FEAT-158 | vail | blue-sky-hornsilver/south | 7.7 | 837 / 3.78 M | 78 / 1.37 M | same |
| 2026-11-10 | FEAT-158 | vail | blue-sky-belles-camp/east | 6.5 | 820 / 3.71 M | 95 / 1.38 M | same |
| 2026-11-10 | FEAT-158 | vail | blue-sky-petes-express/north | 12.5 | 1352 / 4.72 M | 104 / 1.28 M | same |
| 2026-11-10 | FEAT-158 | vail | mid-vail-wildwood/east | 9.4 | 1057 / 4.25 M | 97 / 1.18 M | same |
| 2026-11-10 | 30a335a (main) | vail | blue-sky-hornsilver/east | 8.3 | 836 / 3.64 M | 79 / 1.24 M | FEAT-070 epic done check: all five cards merged (shrubs in), 23 views, these are the worst |
| 2026-11-10 | 30a335a (main) | vail | blue-sky-hornsilver/south | 8.3 | 860 / 3.81 M | 78 / 1.37 M | same |
| 2026-11-10 | 30a335a (main) | vail | blue-sky-belles-camp/north | 10.9 | 1489 / 4.75 M | 109 / 1.36 M | same |
| 2026-11-10 | 30a335a (main) | vail | blue-sky-petes-express/north | 12.0 | 1382 / 4.76 M | 104 / 1.28 M | same |
| 2026-11-10 | 30a335a (main) | vail | blue-sky-petes-express/southwest | 13.6 | 834 / 3.50 M | 89 / 1.05 M | same |
| 2026-11-10 | 30a335a (main) | vail | mid-vail-wildwood/east | 9.6 | 1078 / 4.26 M | 97 / 1.18 M | same |
| 2026-11-10 | 30a335a (main) | vail | born-free/southeast | 11.1 | 1168 / 3.82 M | 98 / 0.74 M | same |

Frame times on this GPU vary by 1 to 3 ms between runs of the same build; the call and triangle counts are repeatable.

Riding (FEAT-158, a 20 s tuck with carves alternating every 1.5 s from the Vail spawn, chase camera): `Vegetation.update` + `cull` median 0.10 ms, p95 0.20 ms, max 1.5 ms per frame; 62 near-set and 1 far repack.

## FEAT-229 step 1: fine, mask and dir tiles at the Born Free start (2026-11-11)

`cd game && npx vite build && node tools/tileperf.mjs vail 60 --gpu --straight [--emulate-coarse]` on Drew's PC (RTX 2070 SUPER, ANGLE D3D11, headless, 1920 x 1080, local server), branch `issue-537-tile-measure` on 4db2efe. Load: frames back to back with the warm-up budgets from session ready until nothing is in flight or building ("settled"). Ride: a 60 s straight tuck from the Vail start (Born Free), 1,305 m, top 123 km/h. `--emulate-coarse` drops the fine requests of 4 and 8 m chunks, which then build from mid: the most a 4 m set could save, since its own few tiles are not fetched. Two runs of each, interleaved; ranges are over both. Decode is main-thread time (copy and conversion after `createImageBitmap`); the PNG decode itself runs off the main thread.

| | today | 4 and 8 m chunks without fine (emulated) |
|---|---|---|
| session ready / its first frame done | 1.8 s / 8.1 to 8.3 s | 1.7 to 1.8 s / 8.0 to 8.1 s |
| last fine tile in | 12.2 s | 1.7 s (spawn box only) |
| last mask and dir tile in | 12.1 to 12.2 s | 12.1 to 12.2 s |
| settled | 14.8 to 15.0 s | 14.6 to 14.7 s |
| fine tiles at load: fetched, MB, decode | 46, 12.0 MB, 69 to 70 ms (1.5 ms a tile, max 5.1) | 12, 3.1 MB, 18 to 25 ms |
| fine resident at the start | 46: 6 for 1 and 2 m chunks, **40 only for 4 and 8 m chunks** | 12 |
| fine resident at the ride's end | 58 to 62: 6 for 1 and 2 m chunks, 39 to 42 only for 4 and 8 m, 13 to 14 kept but unused | 19 to 22 |
| fine over the whole run: fetched, MB, decode | 58 to 62, 15.0 to 16.2 MB, 86 to 89 ms; 4 and 8 m only: 39 to 40 tiles, 10.1 to 10.5 MB (65 to 67%), 56 to 57 ms (63 to 66%) | 19 to 22, 4.9 to 5.7 MB, 34 to 37 ms |
| ride frame ms (15-frame means): median / p95 | 8.6 to 8.8 / 11.1 to 11.2 | 8.5 to 8.8 / 11.1 to 11.4 |

Mask and dir (2 m, 1 km tiles; the card leaves them as they are): 15 each at the start, 11 of them only for 4 and 8 m chunks; 18 to 20 over the run, 13 to 14 only for 4 and 8 m. Dir tiles take 27 to 35 ms each on the main thread while riding (max 51 to 63 ms), 82 to 96% of it for 4 and 8 m chunks: BUG-087 (#542). Mask tiles take 1.2 to 1.5 ms while riding.

**Verdict: not worth building for load or decode time.** The 4 and 8 m only tiles are two thirds of the fine tiles fetched and of fine decode, but that decode is under 60 ms of main-thread time in a whole run, and the load does not settle sooner without them (14.6 to 14.7 s against 14.8 to 15.0 s, within run-to-run noise). The first frame (6.3 s: shader compile and the first chunk builds) and the mask and dir tiles set the load; responses wait for the main thread while that frame runs (fetch wall time about 6 s a tile). What a 4 m set would still buy: about 40 MB less JS heap (40 fewer 1 MB Float32 tiles resident) and about 10 MB less to download per session, which counts on a hosted build over a slow link, not locally (first-download size is FEAT-230, #538). Caveats: headless with a local server, so no network time; one run of each mode crashed about 15 s in at the same spot (1,181 m) and the tile counts held.

Look (headed, `--shots`, the three modes on the same frames after a restart at the spawn): on mid (`--emulate-coarse`) the 4 and 8 m ring goes visibly softer, its small rolls smoothed out; built from a 4 m box average (`--look4`, how the set would look) it cannot be told from today. The ride is the same in all three (physics and prefetch keep reading fine). So the set changes nothing a player sees or feels, and on its own buys only the heap and the download. In a boot zip (FEAT-230, #538) it is what lets the ring look finished with only the fine tiles round the start; the findings are on that card.

## BUG-087: tile decode stalls while riding (2026-11-11)

`node tools/tileperf.mjs vail 60 --gpu --straight`, same setup as FEAT-229 above, now also reporting ao and moguls. Main-thread decode per tile (median of the run, max in brackets); "riding" is the 60 s ride, 3 to 9 tiles per set:

| set | before, riding | before, load | dir / ao / moguls on the 2D canvas | after (2D canvas + fenced mask readback), riding | after, load |
|---|---|---|---|---|---|
| dir | 24.1 (40.3) | 2.8 (14.4) | 0.7 to 0.9 (1.1) | 0.6 to 0.9 (1.1) | 0.6 (0.8) |
| ao | 26.3 (58.7) | 2.9 (25.8) | 0.7 to 0.8 (1.0) | 0.5 to 0.6 (0.7) | 0.6 (1.7) |
| moguls | 12.0 (41.1) | 2.5 (18.6) | 0.8 to 0.9 (1.0) | 0.6 to 0.7 (0.8) | 0.6 (1.1) |
| mask | 1.4 (1.5) | 2.2 (4.9) | **19.5 to 22.7 (42.5)** | 1.3 to 1.4 (1.7) | 1.5 to 2.0 (2.9) |

The cause was the synchronous `readPixels` in `decodeRGBA`: on its own (no game rendering) a tile reads back in about 1.3 ms, but while the game renders it waits for the frame's GPU work, and whichever readback runs first pays it. Moving the greyscale sets (ao, dir, moguls) to the 2D canvas, which is exact for them (byte-identical on 40 tiles each; it is not for the mask, whose alpha would wipe RGB), handed the whole wait to the mask, so the mask reads back into a GPU buffer and copies out once a fence passes. All 212 resident mask, dir, ao and moguls tiles are byte-identical to the old decode, and the ride covers the same 1,154.9 m. Settled 15.0 to 15.3 s (16.1 before), ride frame time median 9.1 to 9.8 ms, p95 11.4 to 12.4 (10.1 / 12.8 before). Not changed: `CoverSet` and the stand images (`Vegetation`) still use the synchronous `decodeRGBA`; the cover loads once at the start and Vail has no stand images.

## FEAT-086: the full scene in real play (2026-11-11)

`node tools/playperf.mjs vail --gpu [--vsync | --headed] [--ablate] [--at -3256,2723]` on 23245d6 (main), quality high, auto quality off, 1920 x 1080. Stand = 6 s after a restart at the spot (the rider slides to about 10 km/h); tuck = 10 s with ArrowUp. Frame ms median / p95 / max, frames over 33 ms; main thread median. Report: `docs/research/perf-pass-2026-11.md`.

| browser, mode | place | stand | tuck | calls / tris | heap |
|---|---|---|---|---|---|
| Chrome, DevTools window, vsync | start | 9.9 / 13.0 / 20.3, 0 | 10.3 / 17.7 / 45.0, 5 | 712 to 745 / 3.30 to 3.47 M | 1.09 to 1.13 GB |
| Playwright Chromium, headed, vsync | start | 22.4 / 26.5 / 105, 3; main 10.1 | 19.9 / 22.8 / 30.0, 0; main 8.2 | 687 to 705 / 3.2 M | 1.1 GB |
| Playwright Chromium, headless, vsync off (2 runs) | start | 18.9 to 19.2 / 29 to 32 / 343, 9 to 10 | 12.2 to 13.0 / 80 to 105 / 177, 56 to 66 | 686 to 703 / 3.15 to 3.23 M | 1.08 to 1.14 GB |
| Playwright Chromium, headless, vsync off (2 runs) | Born Free | 14.0 to 14.8 / 53 to 55 / 115, 28 to 37 | 13.4 to 14.5 / 55 to 62 / 140, 55 to 58 | 929 to 938 / 3.23 to 3.30 M | 1.30 GB |

Vsync off queues frames and stalls them (100 to 370 ms, headed or not, with the main thread idle or blocked in WebGL); it is right for medians and `--ablate`, not for stutter. Ablation (eye camera, vsync off): start 18.1 ms, terrain 10.3, sun 4.6, shadow pass 1.8, hemisphere light 1.3, clouds 1.3; Born Free 11.8 ms, terrain 3.1, shadow pass 2.9, bridges 2.5 (180 calls), roads 1.7, lifts 1.5, trees 1.3. Cards: FEAT-236 (#556) terrain, FEAT-237 (#557) shadows, BUG-090 (#558) heap.

## FEAT-229 steps 2 to 4: the 4 m height set, and the FEAT-230 boot zip measured and parked (2026-11-12)

The 4 m set is in this PR (#583); the boot zip is not. FEAT-230 (#538) is parked: the boot zip saves about 30 s once per download, but holds only 19 of Vail's 144 tree cells, none of the far tree ring and 19 of 144 ao tiles, so the first ride shows a forest that stops on a 1 km cell line across the bowls and a bare horizon, then pops in when the rest lands. The boot code and `tileperf.mjs --get` were taken out of the PR (the code is at 73a8f2a in its history); the numbers below are the record.

`cd game && npx vite build && node tools/tileperf.mjs vail 60 --gpu --straight --get <catalog> --mbps <N> [--full]` on Drew's PC (RTX 2070 SUPER, ANGLE D3D11, headless, 1920 x 1080), branch `issue-538-boot-pack`. The pack is a copy of the Vail pack on disk with the coarse set added (`python pipeline/coarse_set.py`, MapPacker) and `formatVersion` set to 1 for the test; the zips are MapPacker's `boot_split.py` and `zip_pack` output in a scratch folder with a local catalog, served by tileperf at the given rate. Nothing was published. Time to first ride = download and unzip (in Node, as the dev server does) + page load to settled (tileperf's load: frames back to back until nothing is in flight or building). Other sessions shared the GPU, so page load times spread by several seconds between runs of the same mode and ride frame times are not comparable here.

Zips: full 254 MB; boot 71 MB (cover 17.6, fine 14.2 in 52 tiles, coarse 14, mid 12, features 3.5, trees 2.9 in 19 cells, far 2.8, mask 2.4, ao 1.3), round meta.start (Born Free) and the game's start (the Back Bowls gateway), 1 km plus 300 m along the 15 runs that pass them; rest 183 MB.

| start, link | full zip: download / page load / first ride | boot zip: download / page load / first ride | rest in |
|---|---|---|---|
| Born Free (`SHOT_QUERY=&x=-3246.3&y=2241.8&h=-2.7`), 50 Mbit/s, 2 runs each | 43.0 / 19.8 / **62.7 s**; 42.1 / 17.0 / **59.0 s** | 11.7 / 14.9 / **26.6 s**; 11.7 / 20.0 / **31.7 s** | 43.4 to 43.9 s after the click, 10.6 to 15.1 s into the ride |
| Back Bowls gateway (the game's Vail start), 100 Mbit/s | 22.9 / 31.1 / **54.1 s**; 22.2 / 19.8 / **42.1 s** | 6.3 / 26.0 / **32.4 s**; 6.2 / 23.9 / **30.1 s** | 24.5 to 26.6 s, before the ride started |
| Back Bowls gateway, 50 Mbit/s | | 11.8 / 20.9 / **32.6 s**; 12.0 / 23.6 / **35.6 s** | 43.9 to 46.3 s, 8.5 to 9.4 s into the ride |

The pack already on disk (no download) settles in 18.6 to 29.4 s at the Back Bowls gateway and 21.9 s at Born Free in the same session, so the page load column is the same work in every mode; the boot zip takes the download from 42 to 43 s to 12 s at 50 Mbit/s (6 s at 100). In every boot run the rider stayed on the 1 m heights (the boot area is wider than what a 60 s tuck from these starts reached before the rest came), and after the rest the chunks settled in 0.6 to 1.5 s.

Leaving the boot area (`--get` on a 300 m boot zip with no run corridors, 54 MB, at 25 Mbit/s, Born Free, `--shots`): the rest landed 49 s into the ride; the rider spent 50 batches (12.5 s) off the 1 m heights while the pack was partial, about 890 m from the start, riding the coarse (4 m) set, with the physics warning naming the rest. Stills against the same frames on the whole pack: the ground, the far terrain and the 4 and 8 m ring look the same; the tree cells outside the boot area are missing until the rest lands (the cover levels still colour the forest), then they and the fine chunks come in. No holes, no errors.

FEAT-229 step 4, the same run on the whole pack at Born Free: at load, fine 12 tiles, 3.1 MB, decode 29 ms, plus coarse 6 tiles, 2.4 MB, 18 ms (step 1: fine 46 tiles, 12.0 MB, 69 to 70 ms); over load and ride, fine 18 tiles, 4.6 MB, 40 ms, plus coarse 9 tiles, 3.2 MB, 23 ms (step 1: fine 58 to 62 tiles, 15.0 to 16.2 MB, 86 to 89 ms). No fine tile is fetched for a 4 or 8 m chunk any more. The look of the ring is step 1's `--look4` (the same box average), which could not be told from 1 m.

## FEAT-236: terrain fragment cost (2026-11-17)

Drew's PC, RTX 2070 SUPER, High, 1920 x 1080. By the time the card was picked up the terrain's share at the start had already fallen from FEAT-086's 10.3 ms to 3.9 to 5.1 ms on `main` (a0be728, `playperf.mjs --ablate`, three runs).

Which shader terms cost what (`playperf.mjs vail --gpu --ablate --variants tools/terrain-terms.json`: one term switched off at a time, eye camera, wall clock, each against the unpatched shader just before and after; start / Born Free in ms): all detail off 2.6 / 3.3, the snow bump normal (`SNOWH`, 27 value-noise lookups as three fbm sums taken three times for the finite difference) 1.2 / 1.3, moguls 0.8 / 0, rock and talus surfaces 0.7 / 0.5, the rock threshold noise 0.5 / 0.5, snow tone 0.3 / 0.4, glints 0.3 / 0.2, cover levels, tree shade, corduroy and timber crowns 0 to 0.3 (noise is about 0.3). The shadow lookups the terrain receives are 1.0 / 0.

What changed: the rock and talus surfaces (triplanar photo textures, their noise, the ledge test) are worked out only where the noise could lift the vertex weight past the edge (rock weight + 0.3, talus 0.65 x weight + 0.35, over 0.5 minus the edge); elsewhere the result was exactly 0, and most of the mountain is snow. The textures in the branch take explicit gradients (`rockSurfaceG`, `screeSurfaceG`). The glint hashes run only while a 4 cm cell is over a pixel (beyond that their weight was 0), the ripple noise only inside its 140 m fade, and the snow bump only where there is snow. The picture is the same: stills of the start, Born Free, The Slot corner and the 700 m aerial against `main` from the same camera differ only in the drifting clouds and the trees' sway, as `main` against itself does.

Tried and dropped: fading noise octaves to their mean once their cells are under two pixels (in `SNOWH`, the snow tone and grain). On the pixel's narrow side it saved 0.6 ms from the air but cost 0.3 to 0.4 ms on the ground views (`gpu_ab.mjs`), and it changes the far snow.

Result, `gpu_ab.mjs vail --gpu --presets high` (GPU time, two runs that agree within 0.2 ms): start 7.74 to 7.05 ms, Born Free 11.12 to 10.18, The Slot corner 10.92 to 9.37, aerial 13.40 to 11.65 (mean 1.2 ms less). `playperf.mjs --ablate`, two rounds alternating with `main`: terrain at the start 2.8 to 3.5 ms (main 3.9 to 4.2 in the same rounds), at Born Free 1.5 to 1.7 ms (main 1.9 to 2.2).

## Unity: the far mountains (FEAT-861)

The columns are those of the table below.

| Date | Commit | Pack, preset, size, GPU | Worst view GPU ms | Tuck frame ms (median, p95) | Draw calls | Triangles | Heap MB | What changed |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2026-12-26 | bec13d78 | vail (the four wide far-range views of `fixtures/views/vail-far-ranges.json`; 4 s holds, 3 runs each interleaved, p15 medians), medium, 1920x1080, RTX 2070 SUPER, no other Unity, two to four other busy programs | 9.36 (eagles-nest-southwest) | not held | 1099 | 2.42 M | 634 | Before FEAT-861. Poppyfields 6.77, Sleepy Time 6.14, Gore Range 7.50 |
| 2026-12-26 | 01aa3d0b | the same | 9.31 (eagles-nest-southwest) | not held | 1099 | 2.42 M | 638 | FEAT-861: the relief map on the far mountains. Poppyfields 6.81, Sleepy Time 6.27, Gore Range 7.36: within the runs' own spread, since the near rock noise is no longer worked out there. Menu live 18.5 to 19.1 s, runs of 18.0 to 19.7 s on both sides |
| 2026-12-26 | 6656ca86 | the same views, a local Vail v20 with the winter rock layer added, 3 runs each against 01aa3d0b, one or two other busy programs | 9.22 (eagles-nest-southwest; 01aa3d0b 9.34) | not held | 1099 | 2.42 M | 640 | FEAT-875: the pack's winter rock on the far mountains. Poppyfields 6.83 to 6.82, Sleepy Time 6.10 to 6.28, Gore Range 7.37 to 7.37; menu live 18.4 to 18.6 s: no change past the spread |

## Unity: the menu's load step (BUG-337)

The `menu and screens` step of the `App: menu live` line at Vail, windowed, RTX 2070 SUPER, the first two rows with other work on the PC, the rest on a quiet one, each start with a fresh user folder. `menu ghosts` is the part of it that builds the riders behind the menu.

| Build | menu and screens | menu ghosts | What |
| --- | --- | --- | --- |
| 2eec1580 (Dec 25) | 2.0 s, then 1.4 and 1.5 | not timed | the ghosts on the Original body |
| e5d41066 (Dec 28) | 10.3 s | not timed | Rider v4 the default body: 52 ghosts build one each |
| 2dd97fef (Dec 29) | 9.3, 8.7, 8.7 s | 8.2, 7.5, 7.6 s | the same ghosts, with their own load step; menu live at 27.3, 26.4, 26.7 s |
| 6a1dd9ae (Dec 29) | 1.42, 1.43, 1.44 s | 0.25, 0.25, 0.26 s | BUG-337: the ghosts share one body; menu live at 18.3, 18.6, 18.5 s |
| 2dd97fef, Original picked | 9.6 s | 8.1 s | each ghost built v4 first, then Original |
| 6a1dd9ae, Original picked | 1.6 s | 0.33 s | each ghost starts on Original |

## Unity (FEAT-466)

One row per measured build of the Unity player (`node tools/perf_budgets.mjs`, the `perf-check` skill; `docs/dev/testing.md` > Perf budgets). GPU is the worst view's 15th percentile; frame is the tuck's median and p95.

| Date | Commit | Pack, preset, size, GPU | Worst view GPU ms | Tuck frame ms (median, p95) | Draw calls | Triangles | Heap MB | What changed |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2026-12-11 | ec2afcb6 | vail (mid-vail-wildwood, born-free, the-slot-corner; 8 s holds), medium, 1920x1080, RTX 2070 SUPER | 5.72 (mid-vail-wildwood/north) | 7.57, 9.41 | 6169 | 3.48 M | 569 | Before FEAT-480: no MSAA |
| 2026-12-11 | a754ae7c | the same | 7.63 (mid-vail-wildwood/north) | 7.01, 9.58 | 6152 | 3.47 M | 567 | FEAT-480: 4x MSAA, alpha to coverage on LOD0, the atmosphere pass reading the depth samples. GPU p15 up 0.6 to 1.9 ms (18 to 33%) at every view; hazing each depth sample, not their mean, cost 0.05 to 0.1 ms more, so the rise is MSAA itself. TS pays the same: its canvas has MSAA |
| 2026-12-11 | 25f95b45 | the same | 8.00 (mid-vail-wildwood/north) | 6.89, 8.50 | 6108 | 3.47 M | 586 | FEAT-480 second pass: LOD1 takes alpha to coverage by the MSAA rule. Against #405's head (41faacbd) measured the same day, GPU p15 moved -1.9% to +1.0% at the views, noise: at 4x LOD1 already had it |
| 2026-12-21 | 5e38733e | vail (born-free, the-slot-corner; 3 s holds, `--ablate`), medium, 1920x1080, RTX 2070 SUPER, other sessions on the GPU | 8.28 (born-free/southeast) | 20.39, 29.29 | 6489 | 3.55 M | 648 | Before BUG-215. Hiding the lifts saved 291 to 5,369 draw calls a view: a GameObject per carrier |
| 2026-12-21 | 3affd825 | the same | 8.44 (born-free/southeast) | 8.53, 12.61 | 1244 | 2.80 M | 843 | BUG-215: each lift's carriers one instanced draw (TS `InstancedMesh`); views 935 to 1,202 calls, the lifts 9 to 98 of them; CPU main median 8.4-12.0 to 4.0-7.8 ms. Heap up from main's own changes since 5e38733e (#701); main-thread spikes at born-free/northwest not GC (#729) |
| 2026-12-22 | c452a783 | vail (six park views at Golden Peak, a scratch spot; 5 s holds), medium, 1920x1080, RTX 2070 SUPER | 11.86 (park/golden-over) | 8.95, 11.01 | 1246 | 3.07 M | 670 | Before FEAT-556's paint, signs and fences |
| 2026-12-22 | 979450ec | the same | 12.91 (park/golden-over) | 8.83, 10.06 | 1246 | 3.07 M | 669 | FEAT-556: sprayed dye, signs, flags, rope, net and gate. GPU p15 up 0.3 to 1.1 ms (4 to 10%) at the park views, the ride within 2%; 9 draw calls and 0.07 M triangles. Parks step at load 25 to about 285 ms (1 m tiles, the painted atlas, the fence) |
| 2026-12-22 | a50e4ade | vail (six park jump views at Golden Peak, a scratch spot; 3 s holds, 3 runs each interleaved, p15 medians), medium, 1920x1080, RTX 2070 SUPER | 9.86 (park/S-lift) | not held | 1082 | 2.84 M | not held | Before BUG-290: a jump is one mound on 1 m cells |
| 2026-12-22 | 7539c40b | the same | 11.38 (park/S-lift) | not held | 1118 | 2.91 M | not held | BUG-290: takeoff, drop and landing on 50 cm cells near the camera. GPU p15 up 8 to 16% at the jump views, 22 to 48 draw calls. The small triangles are the cost: on 1 m cells with the same shader it measured as before, and 25 cm cells cost 20 to 33% |
| 2026-12-25 | bec13d78 | vail (born-free, mid-vail-wildwood, sleepy-time-road, the-slot-corner; 6 s holds, 2 runs each interleaved), medium, 1920x1080, RTX 2070 SUPER | 8.95 (wildwood/north) | 8.34 | 1367 | 3.42 M | 687 | Before #441 |
| 2026-12-25 | b0678536 | the same | 8.04 (wildwood/north) | 7.75 | 824 | 2.09 M | 682 | #441: ambient occlusion off, no prepass. GPU 0.4 to 0.9 ms less at every view, 0.6 on the ride; about 40% fewer draw calls and triangles |
| 2026-12-25 | b3bbc032 | vail (born-free, the-slot-corner; 5 s holds), medium, scattered clouds, 1920x1080, RTX 2070 SUPER; another Unity run open | 7.80 (born-free/north) | 8.67, 9.07 | 1288 | 2.85 M | 661 | FEAT-845 baseline |
| 2026-12-25 | b3bbc032 | the same, `--weather sunnysnow` | 8.40 (born-free/southeast) | 8.64, 9.51 | 1289 | 2.87 M | 663 | FEAT-845: 9,000 sunlit flakes in a 30 m box, and few clouds' sky. GPU p15 -1 to +11% (at most 0.8 ms) at the views, the ride's frame medians within 1%. The heap is over its 600 MB budget in both |
| 2026-12-26 | dde3bca0 | vail (mid-vail-wildwood/north, born-free/southeast, the-slot-corner/sun-up; 3 s holds, `-time 7.6`), medium, 1920x1080, RTX 2070 SUPER | 8.74 (mid-vail-wildwood/north) | 8.56, 10.08 | 1372 | 3.42 M | not held | FEAT-532: the mountains' shade. The whole effect off and on again five times at each view, each off window against the shipped ones either side: GPU p15 -0.02, 0.01 and 0.00 ms (medians), no added draws or triangles. `-nomountainshade` in a launch of its own: 8.72 at the same view |
| 2026-12-29 | 6b59aa8a | vail (every spot), medium, 1920x1080, RTX 2070 SUPER | 19.31 (prima-browns-face/northeast) | 9.43, 10.26 | 1038 | 2.54 M | 911 | `main`, the baseline for #991. The heap is over its 600 MB budget, and one view over 16 ms, in both |
| 2026-12-29 | f20fb75c | the same | 19.01 (prima-browns-face/northeast) | 9.28, 10.06 | 1038 | 2.54 M | 917 | #991, nine PRs in one. GPU p15 median -0.08 ms over 65 views. back-bowls-yonder/southwest reads 6.5 or 8.3 ms from launch to launch on `main` too. The goggle lens pass is 0.37 ms with the sun in view, 0.41 without |
| 2026-12-29 | d0ce1f35 | the same | 19.10 (prima-browns-face/northeast) | 9.42, 10.12 | 1078 | 2.54 M | 910 | #991, all ten PRs. GPU p15 median -0.07 ms over 65 views, back-bowls-yonder/southwest +1.7 (the same launch to launch swing), every other view within 0.7. 11 of the 21 spots and part of a twelfth were measured again, because another game was running the first time |
| 2026-12-29 | 2dd97fef | keystone (bergman, dercum, dercum-near of `fixtures/views/keystone-breckenridge.json`; 6 s holds, 5 s ride, 2 runs each interleaved), medium, sunny snow, 1920x1080, RTX 2070 SUPER | 9.62 (dercum) | 10.96, 11.37 | 968 | 2.33 M | 660 | Before FEAT-897. The heap is over its 600 MB budget on both sides |
| 2026-12-29 | 6a1dd9ae | the same | 9.51 (dercum) | 10.67, 11.29 | 967 | 2.33 M | 631 | FEAT-897 (thinner sunny snow haze, far runs cut out of the painted forest), with #1007. GPU p15 0.0 to 0.3 ms less at every view, no added draws or triangles; heap within the launch to launch swing. Load to the menu 14.3 and 13.9 s before, 14.5 and 14.0 after |
| 2026-12-29 | 6df1369c | vail (mid-vail-wildwood, blue-sky-hornsilver, sleepy-time-road, prima-browns-face; 6 s holds, 5 s ride, 2 runs each interleaved), medium, 1920x1080, RTX 2070 SUPER | 18.66 (prima-browns-face/northeast) | 9.22, 9.60 | 1077 | 2.38 M | 811 | `main`, before FEAT-479. The heap is over its 600 MB budget on both sides |
| 2026-12-29 | e55cb980 | the same | 16.02 (prima-browns-face/northeast) | 9.09, 9.37 | 1077 | 2.38 M | 822 | FEAT-479 (trees past 150 m cast as cones and draw one-quad cards, not 250 m). GPU p15: mid-vail-wildwood east -0.99, north -1.51, prima-browns-face/northeast -2.65, blue-sky-hornsilver/south -2.16 (its launches 1.3 apart), sleepy-time-road 0. In the Trees scene without sun shadows the trees are 6.0 east and 5.4 north, from 6.5 and 5.8: the 5 ms target is still missed |
| 2026-12-31 | 541dd94d, its cuts switched off | vail (mid-vail-wildwood, blue-sky-hornsilver, sleepy-time-road, prima-browns-face; 3 s holds, 5 s ride, 1 run each), medium, 1920x1080, RTX 2070 SUPER, other sessions on the PC | 16.90 (prima-browns-face/northeast) | 9.73, 11.56 | 1077 | 2.38 M | 820 | Before BUG-276 |
| 2026-12-31 | 541dd94d | the same | 16.96 (prima-browns-face/northeast) | 10.16, 11.50 | 1077 | 2.38 M | 636 | BUG-276: far tiles let go, the cover levels, ski lines and tree cells keep only what is read after upload. Views 769-799 to 597-636 MB, the ride 820 and 806 to 631 and 617. The PR has the heap by holder. Its last cuts (clump atlases, goggle masks, map canvas, about 35 MB) are not in this row |
| 2026-12-31 | 05bfb2fa | vail (unload-signs, 9 views; 10 s holds and ride), medium, 1920x1080, RTX 2070 SUPER, quiet PC | 8.19 (wildwood-arriving) | 9.67, 9.98 | 981 | 2.32 M | 744 | `main`, the baseline for #1069 |
| 2026-12-31 | 3c4f9801 | the same | 8.25 (wildwood-arriving) | 9.73, 10.03 | 1002 | 2.32 M | 587 | #1069, ten PRs in one. The unload signs add 7 to 22 draw calls a view; GPU p15 -0.04 to +0.07 ms |
| 2026-12-31 | 3c4f9801 | vail (every spot; 3 s holds, 60 s ride), the same otherwise | 16.53 (prima-browns-face/northeast) | 11.08, 10.84 | 1078 | 2.54 M | 676 | #1069. The heap is under 600 MB at the first ten views and 603 to 676 at the other 62, against 910 on #991's builds. It climbs with the spots visited; the code lets far tiles go, so probably something else is kept (not walked). BUG-276 stays open |
| 2026-12-31 | 0743654e | vail (patrol-signs, unload-signs, six-seat-chairs, boundary-rope, mid-vail-wildwood, back-bowls-sign; 5 s holds, 10 s ride, 2 runs each), Dec 29 pack, medium, 1920x1080, RTX 2070 SUPER, quiet PC | 14.37 (six-seat-chairs/beside-down-rope) | 11.02, 13.08 | 1091 | 2.38 M | 622 | `main`, the baseline for #1075. The heap is over 600 MB at 13 of 39 views and on the ride. Load to the menu 19.5 and 19.1 s |
| 2026-12-31 | 06c3bf62 | the same | 13.74 (six-seat-chairs/beside-down-rope) | 11.17, 13.19 | 1107 | 2.38 M | 619 | #1075, eleven cards in one. GPU p15 median -0.01 ms over 39 views, the worst +0.21 (boundary-rope/far-350-snow), the patrol signs +0.13 at most. Heap as `main`, load 19.1 s both times. Planning the patrol signs during the load and keeping every sign's meshes had cost 16 MB and 1.6 s, so the plan now starts once the resort has loaded and only near signs are made |
