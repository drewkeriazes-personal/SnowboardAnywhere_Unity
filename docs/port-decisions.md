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

## Register: decisions taken to move forward

Each row was a reasonable call at the time, not a final design. Revisit it when its trigger fires. Add a row whenever a session takes a shortcut on purpose (code gets `// shortcut:` and a card, as the `lean` skill says).

| Decision | Why it was taken | Revisit when | Card |
| --- | --- | --- | --- |
| Ports kept TS names and structure | Fastest faithful port; traces read fields by name | Now | #153 to #158, #160 |
| `DetMath` kept in `TerrainWellTests`' grid ground and ride start, outside RNG, hashes and placement | They mirror the TS script's `Math.hypot`, and the test holds the ride to TS at 1e-9 | If that test moves to a tolerance | #323 |
| `DetMath` kept in `Collider` (`brushAt`, `resolve`), `Courses` and `Boundary.resample`, outside RNG, hashes and placement | Their TS parity fixtures (`ColliderQueryTests`, `CourseBoundaryTests`) compare bit for bit, and `System.Math` misses by the last bit | If those tests move to a tolerance | #155 |
| `DetMath` kept in `Geom2D.SegDist`, which the sim also calls (`Boundary`, `LiftLine`) | People placement (`PeoplePlan`) is seeded and needs it bit for bit; `Geom2DTests.SegDistMatchesTheCopiesItReplaced` pins it | When #323 moves people placement to its own copy, or the sim callers move to a tolerance | #155 |
| Hand-written JSON parser, `Dictionary<string, object>` | No dependency in the plain C# packages | Now | #142 (step 1), #156 |
| Canvas emulation (`GreyCanvas`, `Canvas2D`, `MapRaster`) | Copied TS's browser canvas look exactly | Now | #169, #170, #171 |
| Scenes and most objects built from code; `Main.unity` rebuilt by `MainScene.Build`, only the main camera a prefab | Parallel agents can't merge `.unity` and `.prefab` YAML; #157 moved App's wiring into a composition root and its tuning into `GameConfig.asset` | When parallel agents drop to about 2 | #157 |
| The spike scenes and `Assets/Spike/` stay (the menu and ride left them in #91) | The production pieces landed separately | Now: nothing in the game path uses them | #158 |
| Settings kept as a JSON object that round-trips unknown fields | TS saves must import unchanged | With typed JSON; the import must still pass | #156 |
| Trees lit only by StillCapture's fixed sun in checks | No production scene yet | #91 lights them with SkyRig in the ride; compare forest tone and near-tree shadows on Drew's GPU | #169 |
| No lift riding in the production ride (`RideDriver.OnLift` is a stand-in) | #91 wires the scene, not the lift ride port | Next | #172 |
| Buildings show before the ground under them is real (no `TerrainLod.groundReady`, TS BUG-088); rocks wait for the height tiles under their cell but not for the drawn chunks | TerrainLod has no ground-ready query yet | With the groundReady port | #173 |
| The storm's new snow does not grow while riding; trees keep a fixed snow load (no `treeSnowState`); no landmark toast | Kept #91 to the lead notes | Next | #173 |
| Terrain, trees, roads and bridges stream round the camera in their own updates, not from the ride frame; rocks and shrubs stream round the ride focus and the camera, with no prefetch point ahead (#399) | Their components already did; TS streams the trees round the rider when attached | If a still shows trees popping near the rider in a far camera | none |
| Unity tests and builds run only on Drew's PC | Unity Personal on CI runners is a licence grey area (D7) | If a Pro seat or a clear licence answer appears | U-90 |
| TS's sin hash (rock variants and each rock's tint, each tree's snow load) replaced by the integer `Hash.position01` (the tint by `Hash.species01`); those variants and tints differ from TS by design | `sin` differs between platforms (fdlibm in V8, the C runtime's in .NET, each GPU's own), so a pack would look different on Windows and Mac; porting fdlibm cost more, and no player can tell which variant sits where | If Drew wants the exact TS variants at the compare spots | #77 |
| Tree lines planned from the runs (packs without baked lines, TS `?treelines=runs`) not ported; older packs without baked lines are unsupported | Every current pack bakes its tree lines (synth/v5, Vail 20261125) | If an unbaked pack matters again | #79 (closed, Nov 30) |
| Rock and shrub cells have their own reader (`Game/World/RecordCells`), not `TreeStream`; their instances still draw through `TreeRenderer` | `TreeStream` generates a cell's trees from the pack's stands on its own schedule; rocks and shrubs are plain record files with TS's own load rules (a 2500 m box, the shrubs' reach) | If a third record layer appears or `TreeStream` is generalised | #83 |
| Unity pinned to 6000.3.29f1 | Matching GameCI images exist | When moving the pin, check Docker Hub first | none |
| Under MSAA on Metal and Vulkan, where URP resolves the depth in hardware and does not bind its samples, the atmosphere pass reads the one resolved depth: a tree top only partly over the sky turns to sky or keeps a trace of the clear colour, not TS's soft edge | The fix reads the depth samples, which D3D binds (`AtmospherePass`); the Mac path needs its own copy of the samples | Mac stills of tree tops against the sky look harder than Windows | #404 |

Researched decisions that stand on their own (D4 custom chunked terrain over Unity Terrain, D5 `RenderMeshIndirect` trees, D6 double-precision sim) are not shortcuts. Revisit them only with new evidence, such as a profile or a Unity release that changes the trade.

## After the port catches up

Once U-98 (parity) is signed off with no open or gap row left in [`parity-audit.md`](parity-audit.md), the TS game stops being the reference for anything new. New features land in Unity first (D8), and this file's floor becomes "don't regress what the Unity game does today", proven by its own compare stills, traces and tests.
