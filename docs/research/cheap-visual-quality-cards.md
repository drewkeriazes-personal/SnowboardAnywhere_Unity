# Card drafts: the 38 new-work "use" items

Drafts for Drew to review before anything is filed. They come from the ranked list in [cheap-visual-quality.md](cheap-visual-quality.md) > Every "use" term, ranked; the technique rows are in `.claude/skills/gamedev-toolbox/SKILL.md`. Each draft was written against the mountain mindset (`.claude/skills/mountain-mindset/SKILL.md`). It gives:

- the story;
- the fun and real lean, with the lens that settles it;
- how it behaves in realistic and arcade mode;
- the Unity approach with file:line pointers;
- the cost and what perf-check measures;
- done when, plus a Needs Drew line;
- the board fit.

Every judgement reads "leaning X because Y" so it can be flipped. Paths are from the repo root. Line numbers are from this branch on Dec 21.

The board was searched with `gh issue list --state all --limit 1000` and the bodies of #184, #217, #219, #220, #221, #240, #241, #387, #410, #441 and #442 were read. Costs are estimates for the target machine (RTX 2070 SUPER, 1080p, 60 fps); perf-check (`node tools/perf_budgets.mjs <pack> <spots> --hold 3 --ride 3`) gives the measured numbers: GPU ms (p15), frame ms (median, max), draw calls and triangles at the compare spots and on a ride.

## Summary

| # | Item | Board fit (leaning) | Epic |
| --- | --- | --- | --- |
| 1 | SSAO off | is #441 | #906 |
| 2 | Shared snow lighting (S1) | new | EPIC-21 |
| 3 | Sky ambient SH (S3) | new | EPIC-22 |
| 4 | Analytic trench shadow (S2) | merge into #2's card | EPIC-21 |
| 5 | Texture compression | new | EPIC-20 |
| 6 | Horizon mapping | is #217, plus a MapPacker bake card | EPIC-22 |
| 7 | Cloud shadows | new | EPIC-22 |
| 8 | Per-tree shadow sampling | new | EPIC-20 |
| 9 | Shadow-edge tint (S4) | new | EPIC-21 |
| 10 | Height fog with sun in-scattering | new | EPIC-22 |
| 11 | Local fog volumes | merge into #220 | EPIC-22 |
| 12 | Tree shade map port | new | #906 |
| 13 | Alpha to coverage on far LODs | is #410 | #906 |
| 14 | Minimum pixel width (boundary rope) | new, small | EPIC-26 |
| 15 | Frame Debugger and RenderDoc | new, docs only | EPIC-30 |
| 16 | Light shafts | is #221 | EPIC-22 |
| 17 | Bloom | new | EPIC-22 |
| 18 | Motion-streaked flakes | merge into #219 | EPIC-22 |
| 19 | Interactive wind (boughs) | new, linked to #205 | EPIC-20 |
| 20 | Spindrift (S6) | is part of #219 | EPIC-22 |
| 21 | Second shadow cascade | new, after #442 | EPIC-30 |
| 22 | GPU Resident Drawer and GPU occlusion | merge into #387 (PR #691) | #906 |
| 23 | Zones on the sky rig | new | EPIC-22 |
| 24 | Lens flare (goggle glare) | new | EPIC-22 |
| 25 | Far-field glints (S5) | new, an experiment | EPIC-21 |
| 26 | Detail maps on gear | new | EPIC-33 |
| 27 | Depth of field off the ride | new | EPIC-27 |
| 28 | Colour grading | merge into #220 | EPIC-22 |
| 29 | Dynamic weather volumes | merge into #220 | EPIC-22 |
| 30 | NPC path following, steering, time slicing | drop: built in PR #688 | none |
| 31 | Utility AI | drop for now | none |
| 32 | Influence maps | merge into #184 | #906 |
| 33 | Smart objects (lift lines) | new | EPIC-23 |
| 34 | Coyote time | new | EPIC-24 |
| 35 | Decals for the park | merge into #241 and #240 | EPIC-25 |
| 36 | Multi-ray sampling on features | merge into #241 and #240 | EPIC-25 |
| 37 | Shader-driven flags | merge into #219 | EPIC-22 |
| 38 | Metallic maps | drop: an asset rule, not a card | none |

**Counts.** 20 new cards and 14 merges into existing cards. Item 4 folds into new card 2, and 3 items are dropped. By the epic each item ends up under:

| Epic | Items |
| --- | --- |
| EPIC-22 | 14 (6 new; 8 in #217, #219, #220, #221) |
| #906 | 5 (#441, #410, #387, #184, and the shade map port as a new card) |
| EPIC-21 | 4 (3 new cards) |
| EPIC-20 | 3 |
| EPIC-25 | 2 (both into #241 and #240) |
| EPIC-30 | 2 |
| EPIC-23, EPIC-24, EPIC-26, EPIC-27, EPIC-33 | 1 each |
| Dropped | 3 |

---

## 1. SSAO off

- **Story:** The forest runs smoother, because every near tree is no longer drawn twice. Nothing on screen changes except the rider's soft contact shading, which a frame drop in the glades would cost far more than.
- **Fun vs real:** Leaning fun, because a smooth frame in Wildwood is what keeps flow. Lens: technical artist. Source: #441's measurement, 6.75 to 7.25 ms of trees with or without SSAO.
- **Modes:** Same in both.
- **Unity approach:**
  - Remove the SSAO feature from `unity/Assets/Settings/PC_Renderer.asset:68-83`.
  - Keep `TreeOcclusion` working on MSAA's resolved depth, as #441 already lists.
  - The rider shaders sample SSAO (#570); give them a constant instead.
- **Cost:** Saves one DepthNormals prepass of every opaque and alpha-tested object (about 1 to 2 ms in forest, per #441). perf-check: GPU ms at Wildwood and born-free before and after.
- **Done when:** #441's own list. **Needs Drew:** before and after stills of the rider in the glade and on the open run.
- **Board fit:** Leaning "is #441" because it is the same change. Epic #906 (TS has no AO, so this is a port fix).

## 2. Shared snow lighting (S1)

- **Story:** Your carve line and bootprints look like the snow they are cut into. In shade they turn the same cool blue, under trees they dim with the canopy, and at low sun their walls glow, instead of standing out as flat grey grooves.
- **Fun vs real:** Leaning real, because tracks that read as snow tell you what the snow is doing. Lens: rider (reading your own line back up the hill) and technical artist.
- **Modes:** Same in both.
- **Unity approach:**
  - Move the snow lighting block (`unity/Assets/Game/Terrain/Terrain.shader:411-427`: wrap, subsurface, GGX sheen, shade tint, sky visibility, canopy) into a function in `unity/Assets/Game/Terrain/Shaders/TerrainSnow.hlsl`.
  - Call it from `Terrain.shader`, `unity/Assets/Game/Snow/Tracks.shader:46,57-58` and `unity/Assets/Game/Snow/Bootprints.shader:58-59`, which today light with plain Lambert plus SH.
  - The terrain's output must stay byte-identical, so the shared function is a move, not a rewrite.
- **Cost:** A few ALU per track and print pixel, about 0.05 ms where tracks fill the screen. perf-check: a ride with many tracks (ride row) before and after.
- **Done when:**
  - Terrain stills are unchanged.
  - Tracks in shade and under trees match the snow beside them in the #684 trailcheck and walkcheck stills.
  - **Needs Drew:** trailcheck stills at noon, low sun and under trees.
- **Board fit:** Leaning new, because no card covers track lighting. #682 / PR #684 is the stills harness to judge it with. Epic EPIC-21.

## 3. Ambient light from the sky (S3)

- **Story:** Shaded snow on the sun's side of the sky reads warm, and on the far side reads blue, as it does on a real clear morning. Today every shadow gets the same two-colour fill.
- **Fun vs real:** Leaning real, because the blue-and-warm shade is what a rider remembers of a bluebird day. Lens: technical artist. Source: [HDRP ambient light probe](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/ambient-light-probe.html).
- **Modes:** Same in both.
- **Unity approach:**
  - Project the sky-view table that `SkyRig` already builds (`unity/Assets/Game/Sky/SkyRig.cs:126`) into L2 spherical harmonics.
  - Set them as `RenderSettings.ambientProbe` in place of `Hemisphere(sky, ground)` (`SkyRig.cs:117-124`, 186-198). Do it once a minute with the sun clock, `SkyRig.cs:226-232`.
  - Keep the ground term so the overall brightness stays TS's.
- **Cost:** 0 GPU; a few hundred CPU samples a minute. perf-check: no change expected; one hold row to confirm.
- **Done when:** The shade is visibly bluer away from the sun at `-time 8` and `-time 16`, and the overall exposure stays within the #218 ratio. **Needs Drew:** low-sun stills at two compare spots.
- **Board fit:** Leaning new, because #218 is snow brightness, not ambient direction. Link both. Epic EPIC-22.

## 4. Analytic trench shadow (S2)

- **Story:** A deep powder trench at low sun has its sun-side wall's shadow lying in the floor and a darker bottom, so you see how deep you went.
- **Fun vs real:** Leaning real, because depth you can see rewards the deep line. Lens: rider.
- **Modes:** Same in both.
- **Unity approach:**
  - From the track's cross-section (depth and width already in the ribbon's vertex data, `unity/Assets/Game/Snow/Tracks.shader:46`), compute the wall height on the sun side against the sun's elevation. Use that as a shadow factor, and the wall's sky cut as occlusion.
  - Feed both into the shared snow light from card 2.
- **Cost:** A few ALU per track pixel. perf-check: same ride row as card 2.
- **Done when:** Trenches deeper than 20 cm show a shadowed floor at `-time 8`, and groomer tracks look as before. **Needs Drew:** trench stills before and after.
- **Board fit:** Leaning merge into card 2's card, because it needs card 2's shared function and edits the same two shaders (one owner per file). Epic EPIC-21.

## 5. Texture compression for the tree kit

- **Story:** The forest loads faster and holds its frame when you drop into dense trees. Nothing looks different.
- **Fun vs real:** Leaning fun (smoothness), with no real cost. Lens: technical artist. Source: [Block compression](https://learn.microsoft.com/en-us/windows/win32/direct3d10/d3d10-graphics-programming-guide-resources-block-compression).
- **Modes:** Same in both.
- **Unity approach:**
  - `unity/Assets/Game/Trees/Editor/TreeKitImporter.cs:59-62` builds every atlas as `TextureFormat.RGBA32`.
  - Compress after the mips are built (`EditorUtility.CompressTexture`): BC7 for albedo, BC5 for normals, BC4 for single-channel snow masks.
  - The runtime impostor bake (`TreeKitGpu.Bake`) stays a render texture.
- **Cost:** About 4x less VRAM and fetch bandwidth for the kit atlases. A GPU gain in forest (estimate 0.2 to 0.5 ms), plus load time. perf-check: GPU ms at Wildwood, and memory (the perf-check memory row).
- **Done when:**
  - The kit's import size drops about 4x.
  - Forest stills show no visible change at the #680 forest check views.
  - **Needs Drew:** the #680 forest stills before and after.
- **Board fit:** Leaning new, because #497 is clump atlas readback, not compression. Epic EPIC-20.

## 6. Horizon mapping (mountain shadows)

- **Story:** At low sun, the valley behind a ridge falls into the ridge's shadow, kilometres out. The mountain gets its shape and depth back.
- **Fun vs real:** Leaning real, because big shadows across a valley are the most recognisable thing about a mountain at golden hour. Lens: film maker and trail-map artist. Source: [Horizon mapping](https://en.wikipedia.org/wiki/Horizon_mapping).
- **Modes:** Same in both.
- **Unity approach:**
  - As #217 describes: a horizon map baked from the pack's mid and far heights, read in `Terrain.shader` past the shadow distance, after the shadow lookup at `Terrain.shader:308-309`.
  - The bake belongs in MapPacker (the pack is the truth).
- **Cost:** 1 to 2 texture reads per far pixel, about 0.1 to 0.2 ms; the pack grows by a few MB. perf-check: GPU ms at the low-sun spot.
- **Done when:** #217's own done-when. **Needs Drew:** `-time 8` and `-time 16` stills at Vail.
- **Board fit:** Leaning "is #217", plus a MapPacker card for the bake (#217 is marked research, so it moves to build once Drew picks it). Epic EPIC-22.

## 7. Cloud shadows

- **Story:** Under broken cloud, patches of shadow slide across the slopes and the light on your run changes as you ride. The mountain feels big and alive.
- **Fun vs real:** Leaning real, because moving cloud shadow is how a rider reads wind and scale. It is cheap. Lens: film maker. Source: [URP light component](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/light-component.html) (main-light cookie).
- **Modes:** Same in both.
- **Unity approach:**
  - Render the cumulus coverage (`unity/Assets/Game/Sky/Resources/SkyClouds.shader:24-30`, same noise and wind time) into a small 2D map projected along the sun.
  - Read it as a main-light cookie, or as our own `_SA_CloudShadow` global sampled where `Terrain.shader:309` and the tree shaders take the sun.
  - Weather presets with no cumulus skip it (`unity/Assets/Game/Sky/Model/Weather.cs:15`).
- **Cost:** One 256 to 512 px map a frame plus one read per lit pixel, under 0.1 ms. perf-check: GPU ms on Few, Scattered and Broken.
- **Done when:** Under Broken, the shadows move with the clouds overhead and match their gaps; Off and Overcast are unchanged. **Needs Drew:** a ride under Broken.
- **Board fit:** Leaning new, because #219 (wind) and #220 (time of day) don't cover cloud shadows. Epic EPIC-22.

## 8. Per-tree shadow sampling

- **Story:** A tree standing in a ridge's or a stand's shadow is dark, not sunlit, so the shade under a forest reads as one place.
- **Fun vs real:** Leaning real, because sunlit trees in deep shade break the forest's light. Lens: technical artist.
- **Modes:** Same in both.
- **Unity approach:**
  - Trees take no shadow today, as TS (`unity/Assets/Game/Trees/Shaders/TreeNear.shader:234-236`; also `TreeFar.shader:108`, `Clumps.shader:225`), because per-pixel cascades put a crown's far side in its own shadow.
  - Instead, take the shadow once per tree, in the vertex stage, at a point outside the crown toward the sun, and scale the sun term with it.
  - This is an improvement past TS, allowed by the parity floor (`docs/port-decisions.md`).
- **Cost:** One shadow lookup per vertex in the tree passes; under 0.2 ms in Wildwood (estimate). perf-check: GPU ms at Wildwood.
- **Done when:** Trees in a ridge's shadow at `-time 16` are shaded, and trees in the open look as before. **Needs Drew:** low-sun forest stills.
- **Board fit:** Leaning new, under EPIC-20, and noted in `docs/port-decisions.md` when built.

## 9. Shadow-edge tint (S4)

- **Story:** Where a tree's shadow meets sunlit snow, there is a thin cyan rim, as real snow shows. Shadows feel like snow and not paint.
- **Fun vs real:** Leaning real; it is free. Lens: technical artist.
- **Modes:** Same in both.
- **Unity approach:** In `Terrain.shader:411-427`, tint the subsurface colour by `shadowAttenuation`'s partial range (0.1 to 0.9), on snow only (`snowW`). Once card 2 lands, do it in the shared function so tracks get it too.
- **Cost:** Free (2 ALU). perf-check: none needed.
- **Done when:** Shadow edges on snow show the tint in a close still, and rock is unchanged. **Needs Drew:** one close still at a tree shadow.
- **Board fit:** Leaning new, because it is small and stands alone. Build it after card 2 for one owner of `TerrainSnow.hlsl`. Epic EPIC-21.

## 10. Height fog with sun in-scattering

- **Story:** Looking toward a low sun, the haze glows warm; looking away, it stays blue. The air between you and the far peaks has a direction.
- **Fun vs real:** Leaning real, because the haze lighting up toward the sun is how distance reads. Lens: film maker. Source: [Quilez: better fog](https://iquilezles.org/articles/fog/).
- **Modes:** Same in both.
- **Unity approach:**
  - `AtmoApply` (`unity/Assets/Game/Sky/Resources/SkyAtmosphere.shader:80-92`) mixes in the horizon colour by azimuth, but has no forward-scatter lobe.
  - Add a Henyey-Greenstein term on `dot(rd, sun)`, weighted by the haze optical depth `odH`, with its strength per weather in `SkyLight`.
- **Cost:** A few ALU per pixel in the full-screen pass, under 0.05 ms. perf-check: one hold row.
- **Done when:** At `-time 8` facing the sun, the haze is brighter and warmer, and away from it the haze is unchanged. **Needs Drew:** two low-sun stills, toward and away from the sun.
- **Board fit:** Leaning new, because #220 moves the sun but does not change how the haze scatters it. Epic EPIC-22.

## 11. Local fog volumes

- **Story:** On a first-chair morning, cloud sits in one bowl and the next is clear.
- **Fun vs real:** Leaning real, but second order. The valley fog already exists as one global layer (`unity/Assets/Game/Sky/Model/SkyLight.cs:215`, the second layer in `AtmoApply`, toggled from `unity/Assets/Game/App/EyeFlow.cs:227`). Lens: film maker.
- **Modes:** Same in both.
- **Unity approach:** Analytic volumes (box or ellipsoid) added to `AtmoApply`'s optical depth, placed from the pack's terrain (low basins), with their weight from #220's time of day.
- **Cost:** A few ALU per volume per pixel; cap at 4. perf-check: one hold row.
- **Done when:** A morning still shows fog in one basin and not its neighbour. **Needs Drew:** a first-chair still.
- **Board fit:** Leaning merge into #220, because its story already names "a first-chair morning with valley haze", and the volumes need its clock. Epic EPIC-22.

## 12. Tree shade map port (TS FEAT-171)

- **Story:** Past the shadow map, the snow under a forest still carries the trees' shadow stripes, so mid-distance glades are not flat white.
- **Fun vs real:** Leaning real, and it is TS parity. Lens: rider (reading the glade ahead).
- **Modes:** Same in both.
- **Unity approach:**
  - Port TS FEAT-171's cached tree shadow quads. Read the TS source before porting (TS checkout, `game/src/trees/`).
  - Draw into a shade map sampled in `Terrain.shader` beside the canopy term (`TerrainSnow.hlsl:26`, `coverForest`).
- **Cost:** 0 to 0.3 ms (TS measured). perf-check: GPU ms at the forest spots.
- **Done when:** The stills match TS at the shade map's distances. **Needs Drew:** TS and Unity compare stills.
- **Board fit:** Leaning new, because no open card covers it: the parity row points at #114 (closed) and #184 (unrelated). Epic #906 (port).

## 13. Alpha to coverage on far LODs

- **Story:** The far forest stops shimmering as you ride.
- **Fun vs real:** Leaning both; shimmer reads as a broken render. Lens: technical artist.
- **Modes:** Same in both.
- **Unity approach:** As #410: impostor atlas mips that keep coverage, then `AlphaToMask` on `TreeFar.shader`.
- **Cost:** Small; perf-check per #410.
- **Done when:** #410's own done-when. **Needs Drew:** a far-forest ride capture.
- **Board fit:** Leaning "is #410". Epic #906.

## 14. Minimum pixel width for the boundary rope

- **Story:** The orange boundary rope stays a clean thin line far down the run, instead of breaking into dashes.
- **Fun vs real:** Leaning both; a broken line reads as a bug, and the rope tells you where the edge is. Lens: patrol (the boundary has to read).
- **Modes:** Same in both.
- **Unity approach:**
  - The lift haul ropes already fade by projected width (`unity/Assets/Game/Lifts/Resources/LiftUnlit.shader:1-4`, used at `unity/Assets/Game/Lifts/LiftNetwork.Unity.cs:39`).
  - The boundary rope is a 3 cm tube mesh (`unity/Assets/Game/Props/BoundaryRope.cs:21-22`), which aliases past about 80 m. Draw it as lines with the same `_Cover` fade, or widen its vertices to one pixel and fade the alpha.
  - The #222 lift-line ropes can reuse it when built.
- **Cost:** A vertex-shader change; none measurable.
- **Done when:** The rope reads as unbroken at 200 m in a still. **Needs Drew:** one boundary still.
- **Board fit:** Leaning new and small (earlier drafts said "lift cables", but those are done). Epic EPIC-26, where the boundary comes from the pack.

## 15. Frame Debugger and RenderDoc in perf-check

- **Story:** When a budget breaks, the next builder finds the culprit in minutes. A smooth game is what keeps it fun.
- **Fun vs real:** Neither; it is tooling. Lens: technical artist. Sources: [Frame Debugger](https://docs.unity3d.com/6000.3/Documentation/Manual/frame-debugger-window.html), [Unity RenderDoc integration](https://docs.unity3d.com/6000.3/Documentation/Manual/RenderDocIntegration.html).
- **Modes:** n/a.
- **Unity approach:** Add a "why is it over budget" step to `.claude/skills/perf-check/SKILL.md`: a development player capture with RenderDoc (`-load-renderdoc`), and the Frame Debugger in the Editor for pass order. Say which questions each answers.
- **Cost:** Docs only.
- **Done when:** The skill has the step with one worked example (the SSAO prepass from #441). **Needs Drew:** none, though running a capture needs his GPU once.
- **Board fit:** Leaning new. Epic EPIC-30.

## 16. Light shafts

- **Story:** At low sun in the trees, light comes through the trunks in shafts, and the glade goes quiet.
- **Fun vs real:** Leaning real, but keep it faint: strong shafts read as a filter. Lens: film maker and sound designer (the quiet glade).
- **Modes:** Same in both.
- **Unity approach:** As #221: a half-resolution radial blur of a sky-and-sun mask beside `AtmospherePass`, off on Low.
- **Cost:** Under 1 ms per #221; estimate 0.3 ms at half resolution. perf-check: GPU ms at low sun in trees.
- **Done when:** #221's own. **Needs Drew:** low-sun forest stills.
- **Board fit:** Leaning "is #221", the same card. Epic EPIC-22.

## 17. Bloom

- **Story:** Sunlit snow and the sun's rim on the ridge read bright, the way snow hurts your eyes on a clear day.
- **Fun vs real:** Leaning real, kept faint. Overdone bloom is the opposite of real. Lens: film maker. Source: [URP bloom](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/post-processing-bloom.html).
- **Modes:** Same in both.
- **Unity approach:**
  - URP post is off (`unity/Assets/Game/Ride/RideScene.cs:221`), and `AtmospherePass` tone maps.
  - Add our own mip-chain bloom (threshold above snow's tone-mapped white, 5 mips) inside or right after `unity/Assets/Game/Sky/AtmospherePass.cs:58`, before `LensPass` (`unity/Assets/Game/Lens/LensPass.cs:39`).
  - It is on a setting, off on Low.
- **Cost:** Under 0.4 ms at 1080p (estimate). perf-check: GPU ms at a sunny spot.
- **Done when:** Noon snow glows faintly at sunlit edges, and the #218 ratio is unchanged. **Needs Drew:** noon stills with it on and off.
- **Board fit:** Leaning new. Epic EPIC-22.

## 18. Motion-streaked flakes

- **Story:** In a storm at speed, the flakes streak past you, and speed is felt even in a whiteout.
- **Fun vs real:** Leaning fun, because it is a speed cue. It is also real: that is what a camera and eyes see. Lens: game-feel designer.
- **Modes:** Same in both.
- **Unity approach:** In `unity/Assets/Game/Vfx/Resources/SnowParticles.shader:38,63` (camera-facing quads), stretch each quad along the flake's velocity relative to the camera (rider velocity minus the wind from `unity/Assets/Game/Vfx/FallingSnow.cs:45`), with its alpha spread over the length.
- **Cost:** A vertex-shader change. perf-check: a storm ride.
- **Done when:** At 15 m/s in a storm, the flakes streak; standing still, they are round. **Needs Drew:** a storm ride.
- **Board fit:** Leaning merge into #219, because it lists "falling snow following the wind" and owns `SnowParticles.shader`'s wind. One card avoids two owners. Epic EPIC-22.

## 19. Interactive wind (boughs)

- **Story:** Ride close past a spruce and its boughs swing back behind you.
- **Fun vs real:** Leaning fun, and it is real. Lens: game-feel designer (the world reacts). Source: [GPU Gems 3 ch. 16](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis).
- **Modes:** Same in both.
- **Unity approach:**
  - Set a global with the rider's position and velocity, as the cloth wind does (`unity/Assets/Game/Rider/RiderWind.cs`).
  - Add a decaying push to the bough sway in `TreeNear.shader`, beside `_WindK` / `_TreeWindTime` (`TreeNear.shader:21,38-39`), within 2 m of the rider.
  - Only LOD0 sways today, so only LOD0 gets it.
- **Cost:** Small; a few ALU per LOD0 vertex. perf-check: GPU ms at Wildwood.
- **Done when:** A close pass visibly moves the boughs, and they settle in about 1 s. **Needs Drew:** a glade ride.
- **Board fit:** Leaning new, linked to #205 (snow bombs near the rider), which could reuse the same global. Epic EPIC-20.

## 20. Spindrift (S6)

- **Story:** On a windy day, snow streams off the summit ridges, and the wind is something you see.
- **Fun vs real:** Leaning real. Lens: patrol and avalanche forecaster (wind loading is real).
- **Modes:** Same in both.
- **Unity approach:**
  - As #219: plumes from the exposure map (`unity/Assets/Game/Terrain/TerrainExposure.cs`) and the wind field.
  - Draw them with the analytic particle path that `SnowVfx` uses (`unity/Assets/Game/Vfx/SnowVfx.cs`).
- **Cost:** One draw, in wind only.
- **Done when:** #219's own done-when.
- **Board fit:** Leaning "is part of #219", which lists spindrift. Epic EPIC-22.

## 21. Second shadow cascade

- **Story:** The rider's shadow and the near trees' shadows are crisp, and far shadows stay where they are.
- **Fun vs real:** Leaning real; a crisp rider shadow grounds the landing. Lens: game-feel designer (you read your landing from your shadow). Source: [URP shadows](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/shadows-in-urp.html).
- **Modes:** Same in both.
- **Unity approach:**
  - Today: one 4096 cascade to 460 m (`unity/Assets/Settings/PC_RPAsset.asset:46,57-58`), and four only on the experimental flag (`unity/Assets/Game/UI/Settings/GraphicsApply.cs:47`).
  - After #442 cuts the casters, try two cascades on High: an 8192 x 4096 atlas with the split at about 60 m.
- **Cost:** Estimate 0.3 to 0.8 ms and 64 MB; measure. perf-check: GPU ms and memory at Wildwood and born-free, one versus two cascades.
- **Done when:** Rider shadow edges are crisp at the chase camera, and the perf rows stay in budget. **Needs Drew:** a ride capture and the perf rows.
- **Board fit:** Leaning new, blocked by #442 (the casters must be cut first, or the second cascade doubles the forest's shadow draw). Epic EPIC-30.

## 22. GPU Resident Drawer and URP GPU occlusion

- **Story:** Vail holds its frame at the base area, where buildings, lifts and props crowd the view.
- **Fun vs real:** Leaning fun (smoothness). Lens: technical artist. Source: [GPU Resident Drawer](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/gpu-resident-drawer.html).
- **Modes:** Same in both.
- **Unity approach:**
  - GRD is off (`PC_RPAsset.asset:86`).
  - Buildings and lifts draw as plain `MeshRenderer`s (`unity/Assets/Game/Buildings/Buildings.cs:40`, `unity/Assets/Game/Lifts/LiftNetwork.Unity.cs:198`), which GRD would batch.
  - Trees use their own indirect path and are unaffected.
  - Needs the Forward+ path we have, and SRP Batcher compatible shaders.
- **Cost:** A setting plus a perf run; the gain is CPU and draw calls. perf-check: draw calls and frame ms at born-free and the-slot-corner (#387's rows).
- **Done when:** The draw calls at #387's rows drop toward the 1,500 budget with no visual change. **Needs Drew:** the perf rows.
- **Board fit:** Leaning merge into #387, because PR #691 is building that card now and GRD is one candidate fix. Pass it to #691's builder rather than file a rival card. Epic #906.

## 23. Zones on the sky rig

- **Story:** Ride into the trees and the light softens and the air goes still. Ride onto a lift and the view opens. Places feel different.
- **Fun vs real:** Leaning real, kept subtle. Lens: sound designer and film maker (the glade goes quiet).
- **Modes:** Same in both.
- **Unity approach:**
  - A small zone set (in trees from the canopy cover the terrain already reads, `TerrainSnow.hlsl:26`; in valley fog; on a lift) that eases sky-rig parameters (exposure, haze, fill) over 1 to 2 s.
  - This is the URP Volume pattern without URP post, in `unity/Assets/Game/Sky/SkyRig.cs`.
  - #202's forest reverb can read the same zone.
- **Cost:** CPU only.
- **Done when:** Entering a stand eases the light within 2 s with no pop. **Needs Drew:** a glade ride.
- **Board fit:** Leaning new, linked to #202. Epic EPIC-22. Source: [URP Volumes](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/Volumes.html).

## 24. Lens flare (goggle glare)

- **Story:** Turn toward the sun and your goggles catch a faint glare. The sun feels bright through the lens.
- **Fun vs real:** Leaning real, kept faint and lens-coloured. Lens: film maker.
- **Modes:** Same in both.
- **Unity approach:**
  - In `unity/Assets/Game/Lens/LensPass.cs` and `unity/Assets/Game/Lens/Resources/GoggleLens.shader:56`, add a few ghosts along the sun-to-centre axis.
  - Fade by the sun's visible share: sample depth at the sun's screen position over a few taps.
  - Tint by the worn lens (#446 fixes that colour).
- **Cost:** Small; a few taps in the existing pass.
- **Done when:** Glare shows only with the sun in view and unblocked. **Needs Drew:** sun-in-view stills.
- **Board fit:** Leaning new, linked to #446. Epic EPIC-22.

## 25. Far-field glints (S5)

- **Story:** Across the valley on a sunny day, slopes glitter.
- **Fun vs real:** Leaning real, but unproven. Lens: technical artist. Source: [Deliot and Belcour 2023 (Unity)](https://arxiv.org/pdf/2306.05051).
- **Modes:** Same in both.
- **Unity approach:** Today's glints stop past a pixel per 4 cm cell (`Terrain.shader:316-326`). Try a count-based glint (the expected number of facets in the pixel's footprint) past that range, on snow only.
- **Cost:** Unknown; the card is the measurement.
- **Done when:** A perf row and stills decide it: keep it if it costs under 0.2 ms and reads as glitter, not noise. **Needs Drew:** sunny stills and the perf row.
- **Board fit:** Leaning new, as an experiment card with a kill criterion. Epic EPIC-21.

## 26. Detail maps on gear

- **Story:** In first person and in the dressing room, your jacket and pants show their weave up close.
- **Fun vs real:** Leaning real. Lens: player (gear you picked looks like gear). Source: [Catlike: detail textures](https://catlikecoding.com/unity/tutorials/rendering/part-14/).
- **Modes:** Same in both.
- **Unity approach:** A tiling detail normal per fabric kind, blended in `unity/Assets/Game/Rider/Resources/RiderStyle.hlsl` by distance (off past 5 m).
- **Cost:** One texture per fabric, one read per rider pixel.
- **Done when:** Close stills in the gear screen show the weave, and the chase view is unchanged. **Needs Drew:** gear-screen stills.
- **Board fit:** Leaning new, linked to #283 (gear screen). Epic EPIC-33.

## 27. Depth of field off the ride

- **Story:** Replays and the menu still look like a film: the rider sharp, the background soft.
- **Fun vs real:** Leaning fun. Never while riding: blur hides the line. Lens: film maker.
- **Modes:** Not in a ride, so the mode does not apply.
- **Unity approach:**
  - A half-resolution gather DoF after `AtmospherePass`, enabled only in the replay viewer (`unity/Assets/Game/Camera/RideCamera.cs:76`) and the menu shot (`unity/Assets/Game/App/EyeFlow.cs:22`), focused on the rider.
  - Fits #250's menu backdrop and #286's replays.
- **Cost:** About 0.5 ms, only in those views.
- **Done when:** Replay and menu stills show focus on the rider, and the ride camera never blurs. **Needs Drew:** replay stills.
- **Board fit:** Leaning new. Epic EPIC-27.

## 28. Colour grading

- **Story:** Golden hour looks golden, and blue hour looks blue.
- **Fun vs real:** Leaning real, from measured references, not a filter look. Lens: film maker. Source: [URP color lookup](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/Post-Processing-Color-Lookup.html).
- **Modes:** Same in both.
- **Unity approach:** A 32^3 LUT per time-of-day key, blended by #220's clock and read in `AtmospherePass` after tone mapping.
- **Cost:** One LUT read per pixel.
- **Done when:** It is judged inside #220's done-when.
- **Board fit:** Leaning merge into #220, which needs it to sell golden hour. Epic EPIC-22.

## 29. Dynamic weather volumes

- **Story:** It is storming on the summit and clear at the base, and you ride out of the cloud.
- **Fun vs real:** Leaning real. Lens: patrol (weather varies with altitude).
- **Modes:** Same in both.
- **Unity approach:** Weather by altitude band: falling snow, fog and flat light weighted by height (`unity/Assets/Game/Sky/Model/Weather.cs:52-55`), eased as the camera's elevation changes.
- **Cost:** Small.
- **Done when:** It is judged inside #220's done-when.
- **Board fit:** Leaning merge into #220, because moving weather lives with the clock. Epic EPIC-22.

## 30. NPC path following, steering, time slicing (dropped)

- **Leaning drop**, because PR #688 already builds it: `unity/Assets/Game/People/Crowd.cs` on `issue-244-office` has a path follower with turns, a forward look that gives way, a soft bump, spawning out of view, and a 40-rider cap.
- What it does not have (a centripetal Catmull-Rom smoothing of the run line, and ticking far riders at 1 to 4 Hz) goes to #688's builder as review notes.
- File a card only if the perf rows show the crowd's CPU cost or a ride shows kinked lines.

## 31. Utility AI (dropped for now)

- **Leaning drop for now**, because #688's riders ride one run line each.
- Choosing between runs at a junction by scored curves (steepness, crowding, snow, skill) only matters once riders cross junctions.
- Revisit after Drew rides #688: if the crowd looks like it is on rails, file it under EPIC-28.

## 32. Influence maps

- **Story:** The crowd is where real crowds are: thick on the busy traverse and the lift exit, thin in the side glade.
- **Fun vs real:** Leaning real, from the pack's data. Lens: map and data builder.
- **Modes:** Same in both.
- **Unity approach:** Today `CrowdLines` weights slots by grade (`CrowdLines.cs:93` on #688's branch). Replace or multiply the weights with the pack's traffic map once #184 reads it. Source: [Game AI Pro 2 ch. 30](http://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter30_Modular_Tactical_Influence_Maps.pdf).
- **Cost:** Data already planned.
- **Done when:** The crowd density follows the traffic map at two Vail spots.
- **Board fit:** Leaning merge into #184, because #184 is where the Unity side reads traffic, and the crowd is its first consumer. Epic #906.

## 33. Smart objects at the lifts

- **Story:** The base area queues: riders wait in the lift maze, shuffle forward, and load the chair.
- **Fun vs real:** Leaning real. Lens: community (lift-line talk) and level designer.
- **Modes:** Same in both.
- **Unity approach:**
  - Lift mazes and loading points advertise a "wait here" slot.
  - Static people (`unity/Assets/Game/People/StaticPeople.cs`, from `PeoplePlan`) and stopped crowd riders take slots and step forward on each chair.
  - The maze geometry is in `unity/Assets/Game/Lifts/LiftNetwork.Unity.cs`; #222 is the duckable rope.
- **Cost:** CPU, a few dozen agents at the base only.
- **Done when:** A base-area still shows a queue in the maze that moves with the chairs. **Needs Drew:** a base ride.
- **Board fit:** Leaning new, linked to #222 and #244. Source: [Game AI Pro 2 ch. 11](http://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter11_Smart_Zones_to_Create_the_Ambience_of_Life.pdf). Epic EPIC-23.

## 34. Coyote time (arcade)

- **Story:** In arcade mode, popping a frame late off a lip still sends you, so jumps feel forgiving.
- **Fun vs real:** Leaning fun, in arcade only. Realistic keeps the real pop: you leave the lip when you leave it. Lens: game-feel designer. Source: [Celeste and TowerFall physics](https://maddymakesgames.com/articles/celeste_and_towerfall_physics/index.html).
- **Modes:**
  - Arcade: a pop within about 0.1 s of leaving the ground counts as a pop from the lip.
  - Realistic: unchanged.
- **Unity approach:**
  - `Jumps.Jump` pops only on the ground (`unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Jumps.cs:49-52`), and `Collision.cs:113` clears `OnGround` with `AirTime = 0`.
  - Allow the pop while `AirTime` is under a tuning constant in arcade, using the lip's normal.
  - A sim change: re-record the arcade traces it moves (`docs/BOARD.md` rule 2), and check #686's press rules.
- **Cost:** None at runtime.
- **Done when:** An arcade trace with a late pop lands the jump, and realistic traces are byte-identical. **Needs Drew:** an arcade ride on a kicker.
- **Board fit:** Leaning new, linked to #686. Epic EPIC-24.

## 35. Decals for the park

- **Story:** Kicker lips have their dye lines, and rails show scrape marks, so you read the feature as you drop in.
- **Fun vs real:** Leaning real, and readability is fun. Lens: level designer. Source: [URP decals](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/renderer-feature-decal.html).
- **Unity approach:** Screen-space decals (URP's decal feature, ScreenSpace technique, no DBuffer) on park features only.
- **Board fit:** Leaning merge into #241 (kickers) and #240 (rails), as a story line in each, because decals without the features have nothing to mark. Epic EPIC-25.

## 36. Multi-ray sampling on park features

- **Story:** On a kicker or a box, the board follows the feature's shape cleanly from nose to tail. No tip into the lip, and no hang over the knuckle.
- **Fun vs real:** Leaning real. Lens: rider.
- **Modes:** Both. It is the ground shape, not assistance.
- **Unity approach:**
  - Today the ground normal comes from one central difference at the rider's centre (`unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/DemGround.cs:116-124`).
  - On built features, sample nose, centre and tail, and add a rail surface type beside `SnowKind`.
  - This is a sim change: re-record the traces.
- **Board fit:** Leaning merge into #241 and #240, because it only matters on built features. Epic EPIC-25.

## 37. Shader-driven flags

- **Story:** Flags at the lift terminals snap in the wind.
- **Fun vs real:** Leaning real. Lens: community (the base area looks lived in).
- **Unity approach:** Vertex-shader cloth on a quad, driven by #219's wind field, as the rider's clothes flutter (`unity/Assets/Game/Rider/Resources/RiderWind.hlsl`).
- **Board fit:** Leaning merge into #219, which lists "flags on lift terminals". Epic EPIC-22.

## 38. Metallic maps (dropped as a card)

- **Leaning drop as a card**, because it is an authoring rule, not work: when metal assets arrive (lift towers, rails, bindings), they carry metallic maps on the metal parts only.
- The rule already sits in the toolbox's Metallic map row, where a builder will meet it.

---

Not checked:

- No costs are measured; the numbers are estimates until perf-check runs.
- PR #688's crowd code was read from its branch tip on Dec 21 and may change before it merges.
- No stills were taken.
- No cards are filed.
