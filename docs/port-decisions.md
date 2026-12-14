# Port decisions: how to choose, and what to revisit

How sessions decide between matching the TS game and doing something better in Unity, and a register of the choices made only to keep the port moving. Set by Drew on Nov 30, 2026. The C# style rules are in `dev/csharp-conventions.md`; this file is about what to build.

## The rule

Matching the TS game is the **floor**: nothing a player can see or feel may regress, and the golden traces and parity tests must keep passing. It is not the ceiling. Unity can do things a browser couldn't, and improvements are welcome when they are based in fact, fit the game, and are worth their cost.

**Port the why, not only the how** (Drew, Dec 11). TS often did something a certain way because of the browser, WebGL or three.js, or as a shortcut. Before porting a piece, read how TS does it and work out why, then port it to C# with the best option Unity offers, which may be TS's way. "As TS does" is not a reason on its own: the plan says why TS did it, and which Unity options it weighed. Closeness to TS's stills proves the floor; it is not the score. A result better than TS is shown against TS too, in the same stills or numbers.

**Windows first, Mac last** (Drew, Dec 11). Mac is the lowest priority. Quality, effort and Drew's checks go to Windows. A gap that shows only on Mac gets a register row and a card, and never blocks a card or holds a Windows improvement back to keep the two platforms the same.

## Decision tree

Ask these in order for anything you port, fix or touch.

1. **Can a player see or feel it, or do the traces or parity tests check it?**
   - Yes: it must match TS or beat it. "Beat it" must be shown, by compare stills, a ride, or numbers. Changes to feel (physics, controls, timing) need Drew's playtest before they replace TS behaviour.
   - No: you are free to do it however Unity does it best. Go to 2.
2. **Is the TS way a browser constraint, or a shortcut taken to move forward?** Examples: canvas drawing, string-key objects, JS number semantics, single-threaded workarounds, code built at load because the browser couldn't ship assets, a cost limit set for WebGL (an effect kept to the nearest level of detail, a lower sample count, a CPU pass Unity could do on the GPU), anything in the register below. Find out from the TS code, its comments and its git history (`git log -L` or `git log -S` in the TS checkout); when they don't say, judge it from what WebGL and three.js allow and say so.
   - Yes: it's a candidate for improvement. Go to 3.
   - No: port it cleanly to the conventions and move on.
3. **Is the improvement based in fact?** At least one of these:
   - a measurement (a profile, frame or load ms, memory);
   - a visible result (compare stills, side by side with TS);
   - a documented Unity capability, checked against the docs for Unity 6.3, not from memory;
   - a defect the TS way causes (a wrong font on Mac, blur, a blocking readback).

   If not, write it down as an idea (a backlog card with the question to answer, or a short research card) and don't build it.
4. **Does it pay for its cost?** Weigh the gain against:
   - **effort:** S, M or L, as in `unity-port-plan.md`;
   - **Drew's time:** GPU checks, playtests, look rounds. These are the scarce resource, so batch them;
   - **risk:** to traces, saves (TS saves must still import), and files other open cards are editing;
   - **timing:** while many workers run in parallel, prefer changes that don't touch contested files.
5. **Choose the smallest route that captures the gain:**
   - **Fold it in:** cheap, and in a file the card already edits. Follow the fold-in rule in the conventions.
   - **A card:** bigger, or touches other files. Write the evidence, the cost, and a done-when that states the floor ("as good as TS or better at these stills, with these numbers") into the card.
   - **A research card:** promising but unproven. Its done-when is a decision with evidence, not code.
   - **Leave it:** the gain is small or speculative next to its cost. Say so in one line, so nobody re-researches it.

**Never:** trade away the floor for an improvement; rewrite a large area without a measured or visible gain; or start broad churn in folders other open cards are editing.

## Drew's calls

Standing calls Drew made on the TS game that still bind the port, each with its source: a note in the TS project's Claude memory (`C:\Users\Drew\.claude\projects\c--Users-Drew-git-SnowboardAnywhere\memory\`) or a TS PR (`SnowboardAnywhere#<n>`). A plan that goes against one says so and why. A call about one piece of code stays on its TS card and PR thread, which Build X reads per card (`BOARD.md` rule 2). Calls a rule file already states are not repeated here.

- **Looks are judged from every view and light** (ground, aerial, far ridges, noon, dawn): rank each, say where an option loses, and consider a mix by distance over one winner. A ground-view winner was reversed from the air. (`judge-looks-from-the-air-too`)
- **Forest changes are judged at the chase camera, with and without new snow;** the chase camera matters most. At it, High's own far trees beat clump impostors, so TS draws clumps only on Low (from 600 m) and past Medium's trees. (`feat-292-clump-impostors-state`, SnowboardAnywhere#645; `session-2026-11-24`)
- **The ridges round a resort get real lidar trees** (the far ring), drawn by the same tree renderer; the land-cover shading read as a flat slab with blotches and is only a start for a new range. (`surrounding-ranges-real-trees`, SnowboardAnywhere#512)
- **Snow stays white under drawn trees;** the timber paint starts past them, and far impostors widen instead (2.5x, 1.75x near openings). Rejected, not to be proposed again: a crown-footprint paint fade, a look-down falloff, a stand density cap, 2.5x everywhere (blurred runs from the air), natural width at openings (too thin). (`bug-142-forest-ground-state`, SnowboardAnywhere#868)
- **Board tracks are the ribbon trench plus a soft sag** read from the deform texture's mip at about 1 m a texel. A sharp heightfield trench from a texture this size aliased into beads on diagonals and cost about 120 draw calls; Drew preferred the ribbon. A finer deform that shows better is a step 3 improvement, with stills. (`feat-044-deform-snow-state`, SnowboardAnywhere#324)
- **Tree lines:** the bobsled trench feel stays, lines stay narrow (wide ones were hard to see), stems move to the bank and are never deleted, trim is for glades only, never every tree, and the steep trench walls stay. The baked fall-line rider lines are the reference, not the lines planned from the runs. (`feat-333-303-tree-lines-state`, SnowboardAnywhere#770; `stale-local-packs`; `session-2026-11-24`)
- **A look or feel is judged on the released pack.** A pack copied or built locally has no `.catalog.json` and never updates or warns; a stale Vail without baked tree lines once made the game feel like a regression. Quote the pack's `meta.json` `build` (or its release) beside any still or ride verdict, and refresh the pack before calling a regression. (`stale-local-packs`)
- **LOD0 trees reach 800 m on High, 400 on Medium, 200 on Low:** Drew rode 800 at 60 fps and called it great. (`bug-107-lod0-reach-state`, SnowboardAnywhere#657)
- **Drew owns every feature's why.** No detail the data or the engine can't back (generated saplings, deadfall or logs the lidar can't see); before building a detail, check what it leans on (a moving clock, wind, the data) exists. A research card's follow-up ideas go to Drew as a list, not onto the board as build cards (bugs are still filed, rule 3). (`scope-ownership`; SnowboardAnywhere#816, #822, #832, #833, #834, #838, closed or parked for this)
- **New sound sources are Drew's call:** he prefers good open-source samples or his own recordings to procedural synthesis. Porting TS's existing synthesized sounds is TS behaviour, not a new source. (`scope-ownership`, SnowboardAnywhere#838)
- **Research visuals and measured data are also kept as private claude.ai artifacts** (images, numbers and the source commit together); the repo copy stays the canonical one. (`save-research-visuals-as-artifacts`)

## Register: decisions taken to move forward

Each row was a reasonable call at the time, not a final design. Revisit it when its trigger fires. Add a row whenever a session takes a shortcut on purpose (code gets `// shortcut:` and a card, as the `lean` skill says).

| Decision | Why it was taken | Revisit when | Card |
| --- | --- | --- | --- |
| Ports kept TS names and structure | Fastest faithful port; traces read fields by name | Now | #153 to #158, #160 |
| `DetMath` kept in `TerrainWellTests`' grid ground and ride start, outside RNG, hashes and placement | They mirror the TS script's `Math.hypot`, and the test holds the ride to TS at 1e-9 | If that test moves to a tolerance | #323 |
| `DetMath` kept in `Collider` (`brushAt`, `resolve`), `Courses` and `Boundary.resample`, outside RNG, hashes and placement | Their TS parity fixtures (`ColliderQueryTests`, `CourseBoundaryTests`) compare bit for bit, and `System.Math` misses by the last bit | If those tests move to a tolerance | #155 |
| `DetMath` kept in `Geom2D.SegDist`, which the sim also calls (`Boundary`, `LiftLine`) | People placement (`PeoplePlan`) is seeded and needs it bit for bit; `Geom2DTests.SegDistMatchesTheCopiesItReplaced` pins it | When #323 moves people placement to its own copy, or the sim callers move to a tolerance | #155 |
| Hand-written JSON parser, `Dictionary<string, object>` | No dependency in the plain C# packages | Now | #142 (step 1), #156 |
| Canvas emulation (`Canvas2D`, `MapRaster`; `GreyCanvas` now runs only in the Editor's tree kit bake, #169) | Copied TS's browser canvas look exactly | Now | #170, #171 |
| Scenes and most objects built from code; `Main.unity` rebuilt by `MainScene.Build`, only the main camera a prefab | Parallel agents can't merge `.unity` and `.prefab` YAML; #157 moved App's wiring into a composition root and its tuning into `GameConfig.asset` | When parallel agents drop to about 2 | #157 |
| The spike scenes and `Assets/Spike/` stay (the menu and ride left them in #91) | The production pieces landed separately | Now: nothing in the game path uses them | #158 |
| Settings kept as a JSON object that round-trips unknown fields | TS saves must import unchanged | With typed JSON; the import must still pass | #156 |
| Near-tree tone judged only by a builder's read of the stills | The stills and the ride both light the trees with SkyRig (#91); #169 found the near-black crowns were the trees taking their own cascades' shadows, which TS's never do (`receiveShadow = false`, `Vegetation.ts`), and turned that off | Drew's GPU compare of `back-bowls-campbells`, `china-bowl-north-rim` and `mid-vail-wildwood` against TS | #169 |
| On a chair or gondola the rider stands on the network's own carrier (`LiftNetwork.Update` with no `hide`), not seated in their own chair or cabin, and the ride waits behind the map and the lift picker (TS drive `hold` carries on) | #172 wires the lift ride; the rider chair, the gondola cabin and rack and the seated pose are their own port | Next | #470 |
| No procedural forest past the cover levels (TS `proceduralForest`): there the ground draws no forest tone and gets no canopy lift | Unity's coarse chunks take the forest from the cover levels per pixel (U-42); on Vail, Big Sky and Breckenridge the far cover level spans the far DEM's data (100 km each way), so only synth's mid and far ground and the outer 500 m blend lack it | A pack whose cover levels do not span its DEM, or a still showing bare ridges far off | #114 |
| Terrain, trees, roads and bridges stream round the camera in their own updates, not from the ride frame; rocks and shrubs stream round the ride focus and the camera, with no prefetch point ahead (#399) | Their components already did; TS streams the trees round the rider when attached | If a still shows trees popping near the rider in a far camera | none |
| Unity tests and builds run only on Drew's PC | Unity Personal on CI runners is a licence grey area (D7) | If a Pro seat or a clear licence answer appears | U-90 |
| TS's sin hash (rock variants and each rock's tint, each tree's snow load) replaced by the integer `Hash.position01` (the tint by `Hash.species01`); those variants and tints differ from TS by design | `sin` differs between platforms (fdlibm in V8, the C runtime's in .NET, each GPU's own), so a pack would look different on Windows and Mac; porting fdlibm cost more, and no player can tell which variant sits where | If Drew wants the exact TS variants at the compare spots | #77 |
| Tree lines planned from the runs (packs without baked lines, TS `?treelines=runs`) not ported; older packs without baked lines are unsupported | Every current pack bakes its tree lines (synth/v5, Vail 20261125) | If an unbaked pack matters again | #79 (closed, Nov 30) |
| Rock and shrub cells have their own reader (`Game/World/RecordCells`), not `TreeStream`; their instances still draw through `TreeRenderer` | `TreeStream` generates a cell's trees from the pack's stands on its own schedule; rocks and shrubs are plain record files with TS's own load rules (a 2500 m box, the shrubs' reach) | If a third record layer appears or `TreeStream` is generalised | #83 |
| The out of bounds yeti leaves with no snow puff, and its chase is silent (no roars, steps or breathing); Outrun's chase sounds, music stages and war drums are not in either | `Monsters` has no puffs until the particles port (`Game/Monster/Monsters.cs`), and the chase sounds need new DSP voices and a panner, split from #378 to their own card | The particles port lands (puffs), or #430 (sounds) | #430 |
| The ride starts at `GameConfig.StartRun` (Born Free), not the pack's `meta.start` | Moving the start moves the Outrun golden run (`fixtures/outrun/vail-outrun.json`, recorded from Born Free), so it needs a TS re-record; split from #378 | #431 | #431 |
| `-cam eye` in the player holds the menu's eye camera at `-x -y -h -pitch -fov -eye`, with no keys to walk, look, rise or zoom (TS `ChaseCamera.ts` eye mode) | Photo pairs are shot by the Editor's `StillCapture`; the held view reuses `MenuFlow.HoldEye` (the perf run's) instead of a new camera mode and bindings | Someone needs to match a photo in the player itself, or the menu shots get picked in the player (TS P-key `saveShot`) | #129 |
| On foot the rider is drawn standing on the board at the sim's position (TS `world/riderView/FootPose.ts` draws the unstrap crouch, the walk and sprint cycle, the scramble and the board carried) | Strapping out and walking reached the ride with #380; drawing them is a rider body port that needs GPU stills against TS, like #383's items | #485 lands | #485 |
| Settings > Cache resort files and Keep built resort data (and its Clear) do nothing in Unity: the rows stay, saved and round-tripped, with a note | TS has them because a page cannot keep files: the browser's fetch cache for pack files (`pack/fetch.ts`) and IndexedDB for built terrain, stems and cloud noise (`core/builtData.ts`). Unity reads packs from disk (`PackLibrary`) and keeps no built data, so there is nothing to switch. No doc holds Drew's own reason for the drop | Unity caches built data between loads, or streams packs over the network; or Drew names a cache he wants | #382 |
| The replay records on the sim's fixed steps (`Replay.step` on `Rider.OnStep`), so behind the map and in free fly it records nothing; TS samples the still rider there at 20 Hz | The fixed-step sampling (U-27) keeps the spacing off the frame rate; a clip skips the still spans instead of showing a frozen rider | If a player wants the still spans in a replay | #381 |
| The replay viewer's ?debug take tool (I / O mark a span, L saves it as a menu ghost take, TS `devSaves.saveTake`) is not ported | Unity has no take writer (`AttractTake` only reads) | When menu ghost takes are recorded in Unity | #381 |
| The default mogul field is the FEAT-685 preset (`MogulShape.Default`: shelf 0.7, tight 0.7, variety 0.4, wander 0.15, skew 0.3), not TS's field; TS's stays as `-mogulShape ported`. Its traces (`moguls-*-preset`) are recorded from the C# sim, and the TS mogul traces, mogulcheck, snowcheck and the terrain field fixtures run on `Ported` | Drew, Dec 13 (#500): "i liked how big and hard they were", the "Moguls all knobs" ride of FEAT-685. TS has no shape knobs, so nothing can be re-recorded from TS; mogulcheck's crest and riding limits are TS's targets, which the preset passes on purpose (33 degree p95 crest 2.23 m against 1.3 to 1.8) | Drew picks other values after a ride, or TS gains the knobs | #500 |
| Unity pinned to 6000.3.29f1 | Matching GameCI images exist | When moving the pin, check Docker Hub first | none |
| Under MSAA on Metal and Vulkan, where URP resolves the depth in hardware and does not bind its samples, the atmosphere pass reads the one resolved depth: a tree top only partly over the sky turns to sky or keeps a trace of the clear colour, not TS's soft edge | The fix reads the depth samples, which D3D binds (`AtmospherePass`); the Mac path needs its own copy of the samples | Mac stills of tree tops against the sky look harder than Windows | #404 |
| No `-account`: no fake signed-in account from the command line (`GameOptions.NotPorted`) | TS's fakes are an in-memory Firebase (`account/fakeAccount.ts` MemoryAuth) for its browser checks; the Unity tests hand `App` an `IAccountService` (`AccountMenuTests`' fake, and #486's `App.TestAccount`), tests and stills get one that never signs in (`App.MountAccount`), and no Unity tool passes `-account` | A tool or a manual check needs a signed-in, maintainer or password-only fake in the player | #385 |
| The time trial ghost's pass cue plays TS's Outrun boost whoosh voice (`RideAudio.GhostPass`, a bandpass noise burst sweeping 500 to 3000 Hz), procedural | Drew prefers open-source samples or his own recordings to new procedural sounds; no sample was picked, and the voice itself belongs to #430's ChaseAudio port | Drew picks a sample, or #430 ports ChaseAudio's boost whoosh | #507, #430 |
| The minimap draws the lift names round the rider with the full map's label placer (`LabelLayer.PlaceNames`, nearest first, at most 4) and redraws every 50 ms of real time instead of every 3rd frame | TS's every 3rd frame is 50 ms at 60 fps; a time throttle keeps that on any frame cap | A still or a ride shows names flicker or lag | #412 |
| The Fire ghost's light on the snow is a warm disc draped on the ground, beside its point light, and its melt shows only inside the snow deformation window round the rider (64 m) | `Terrain.shader` has no additional-light loop (only `RiderSnow.shader` has `_ADDITIONAL_LIGHTS`), and adding one is a terrain-wide cost for one effect; the melt reuses the tracks' `SnowDeform` window instead of a second one | The terrain gains additional lights for another feature, or a ghost far ahead needs its melt seen | #506 |

Researched decisions that stand on their own (D4 custom chunked terrain over Unity Terrain, D5 `RenderMeshIndirect` trees, D6 double-precision sim) are not shortcuts. Revisit them only with new evidence, such as a profile or a Unity release that changes the trade.

## After the port catches up

Once U-98 (parity) is signed off with no open or gap row left in [`parity-audit.md`](parity-audit.md), the TS game stops being the reference for anything new. New features land in Unity first (D8), and this file's floor becomes "don't regress what the Unity game does today", proven by its own compare stills, traces and tests.
