# Cheap visual quality: lighting, depth and atmosphere for little GPU

Research, Dec 21, 2026, on `main` at f2fd849e. The question: which proven techniques make Snowboard Anywhere look better (lighting, shading, depth, atmosphere) at little cost on the target machine (RTX 2070 SUPER, 1080p, 60 fps), done the way shipped games do it. Stylised is fine; photoreal is not the goal. No code changed; Drew picks which ideas become cards.

The builder-facing glossary of technique names, each with its status and fit for this game, is `.claude/skills/gamedev-toolbox/SKILL.md`.

## What the game already does (audit)

The baseline is stronger than a stock URP game. Most items on the usual "cheap tricks" list are already in:

| Technique | Status | Where |
| --- | --- | --- |
| Baked terrain AO (sky visibility, 16 directions, 170 m horizon) | done | pack `ao/` tiles (MapPacker `docs/pack-format.md` > AO tiles), `_TerrainAo` (`unity/Assets/Game/Terrain/Shaders/TerrainLook.cs:16`), applied at `Terrain.shader:411-414` |
| Faked snow light: wrap, subsurface, GGX sheen, crystal glints, shade tint, trench-wall shade | done | `Terrain.shader:416-427`, `:316-326`, `:240` |
| Aerial perspective and ACES tone mapping, physically based sky, valley fog | done | `AtmospherePass` (`unity/Assets/Game/Sky/AtmospherePass.cs:13`), `docs/dev/sky.md` |
| Sky-tinted ambient | partly: a two-colour hemisphere only (constant + the up band of the SH) | `SkyRig.cs:117-124`, `:186-198` |
| Sun shadows | one 4096 cascade to 460 m; 4 cascades only on Ultra | `PC_RPAsset.asset:46,57-58`; `GraphicsApply.cs:47` |
| Tree impostors with baked normal atlases, dithered LOD crossfade, alpha to coverage | done | `docs/dev/trees.md` > Tree instancing, LOD and impostors |
| MSAA 4x | done (0.6 to 1.9 ms) | `PC_RPAsset.asset:28`; `docs/research/perf-log.md` Unity rows |
| SSAO | on, but almost nothing reads it | `PC_Renderer.asset:68-83`; see idea 2 |
| Shadows past 460 m (mountains, trees) | none | idea 1, idea 6 |
| Trees in shadow | never: trees take no shadows | `TreeNear.shader:7,236`, `TreeFar.shader:108` |
| Cloud shadows | none (TS has none either) | idea 3 |

Frame budget: the worst view is 8.0 ms GPU at Medium (`perf-log.md`, 2026-12-11, 25f95b45), so about 8 ms is left under 16.6 ms. Every idea below is a fraction of a millisecond except where noted.

## Ranked ideas

Each: what it is, what the game has now, gain, cost, effort, risk, and the lean.

### 1. Mountain shadows past the shadow map, from a horizon map (card exists: #217, FEAT-532)

- **What:** precomputed horizon elevation per texel in N azimuths, from the height sets; a pixel is shadowed when the sun is under its horizon in the sun's direction. Horizon mapping dates to Max 1988 and is the standard way to shadow terrain without drawing it from the sun ([Horizon mapping](https://en.wikipedia.org/wiki/Horizon_mapping)); soft variants run a 1024² field in real time ([Snyder and Nowrouzezahrai 2008](https://diglib.eg.org/handle/10.2312/CGF.v27i4pp1275-1283)).
- **Now:** nothing shadows terrain or trees past 460 m (`PC_RPAsset.asset:57`); a far slope is shaded only by N.L and the 170 m AO (`Terrain.shader:411-427`). The pack AO bake already measures horizon angles (MapPacker `pipeline/terrain_ao.py`), just only to 170 m.
- **Gain:** the largest of any idea at low sun: whole valleys in a ridge's shadow, which is most of the depth in a morning or evening mountain view. None at noon.
- **Cost:** a bake at load or in MapPacker; at run time one or two texture reads per far pixel. Well under 0.2 ms.
- **Effort:** medium (bake, texture array, terrain and far-tree shaders, a fade where the shadow map ends). **Risk:** low; the card already names the fade and the far trees.
- **Leaning: card worth filing (move #217 from research to build, first of the set)** because it is the biggest visual gain per millisecond in this list, it is precomputed shading in exactly Drew's "fake it, don't render it" sense, and the card is already written.

### 2. Turn SSAO off (card exists: #441, FEAT-681)

- **What:** URP's SSAO came with the URP template (fb82dc81) and no card chose it.
- **Now:** `PC_Renderer.asset:68-83`, DepthNormals source, full resolution. It forces a DepthNormals prepass of the terrain and near trees, but only shaders compiled with `_SCREEN_SPACE_OCCLUSION` sample the result: the rider (`RiderSnow.shader:48` and URP Lit `RiderLit`). Terrain, trees, rocks, buildings and lifts never read it (`grep SCREEN_SPACE_OCCLUSION`; `docs/dev/trees.md` > SSAO prepass). The terrain already has baked AO, and the rider got baked AO in #570 (FEAT-734).
- **Gain:** visually almost none lost. It is the budget for ideas 3 to 6. URP's own source shows the DepthNormals source adds the normals input to SSAO's requirements (`ScreenSpaceAmbientOcclusion.ResolveFeatureSettings`, [Unity Graphics](https://github.com/unity-technologies/graphics/blob/master/Packages/com.unity.render-pipelines.universal/Runtime/RendererFeatures/ScreenSpaceAmbientOcclusion.cs)); #441 measured the trees at about the same cost with the prepass as #102 saved with occlusion.
- **Cost:** negative (saves the prepass, likely 1 ms or more in forest). **Effort:** small, plus #441's two side effects (`TreeOcclusion` needs a resolved depth with no prepass; the atmosphere pass reads depth). **Risk:** low.
- **Leaning: card worth filing (build #441 with the "off" option)** because it costs a full geometry pass for a darkening that lands only on the rider, who already has baked AO.

### 3. Cloud shadows on the terrain and trees (new)

- **What:** the sun's view of the cloud layer as a low-resolution 2D transmittance map over the terrain, sampled once per pixel. Shipped engines do this: Unreal's directional light "Cast Cloud Shadows" uses a cloud shadow map from the sun, reaching kilometres from the camera ([Volumetric Cloud component](https://dev.epicgames.com/documentation/en-us/unreal-engine/volumetric-cloud-component-in-unreal-engine), [Directional lights](https://dev.epicgames.com/documentation/en-us/unreal-engine/directional-lights-in-unreal-engine)); Frostbite does the same with its cloud system ([Hillaire 2016](https://media.contentapi.ea.com/content/dam/eacom/frostbite/files/s2016_pbs_frostbite_sky_clouds.pdf)).
- **Now:** the default weather is scattered cumulus (`docs/dev/sky.md` > Clouds), ray marched in `SkyClouds.shader` from `_SA_CloudBase` (a 64³ noise already on the GPU, `SkyClouds.shader:24,44-49`), but the ground never darkens under them. TS has none either.
- **Gain:** large on the default weather: moving cloud shadows sliding over the bowls are the classic cue for scale and depth on a big landscape, and they tie the sky to the ground. Also gameplay readable: patches of flat light where a cloud sits.
- **Cost:** a compute or fragment pass that marches the cloud slab along the sun direction into, say, a 256² map over 8 to 16 km, redrawn every few frames as the wind moves (the cloud time advances slowly); one texture read in `Terrain.shader` (multiplies `sun.shadowAttenuation`, `Terrain.shader:418`) and the tree shaders. Under 0.1 ms amortised.
- **Effort:** medium (the same density function as `SkyClouds.shader`, so the shadows sit under the clouds drawn). **Risk:** low to medium: it must match the drawn clouds or it reads as wrong; the particles' and rider's light (`ParticleLight`) should take it too.
- **Leaning: card worth filing** because it reuses noise the game already has, costs almost nothing, and adds motion and scale that no other idea here does. It is an improvement past TS, which `CLAUDE.md` > Choosing what to build welcomes.

### 4. Trees take the sun's shadow per tree, not per pixel (new)

- **What:** sample the shadow map once per tree (or per vertex) at a point outside the crown toward the sun, instead of per pixel. Per-pixel self-shadowing on card foliage is the known problem (cards shadow their own neighbours black), and the usual fixes are to disable it or soften it ([Polycount](https://polycount.com/discussion/comment/2717544), [Unreal forum](https://forums.unrealengine.com/t/lightmass-disable-self-shadowing-on-static-meshes/381408)); per-vertex lighting with a shadow-map factor is the documented tree approach ([Candussi et al. 2005](https://sites.cs.ucsb.edu/~holl/pubs/Candussi-2005-EG.pdf)).
- **Now:** trees take no shadows at all (`TreeNear.shader:7`, `GetMainLight()` with no shadow coordinate at `:236`; `TreeFar.shader:108`), as TS, because per-pixel lookups turned a crown's far side near black. So a stand in a ridge's shadow, or in a bigger tree's, stays fully sunlit: in a shaded gully the trees glow.
- **Gain:** medium to large at low sun inside 460 m; forests sit in the terrain's shade. With idea 1 and idea 3, the same factor carries the mountain and cloud shadows to the far trees and impostors.
- **Cost:** one shadow lookup per vertex (or per instance in the cull) for LOD0 and LOD1 inside the shadow distance. Small next to the fragments under MSAA.
- **Effort:** small to medium. **Risk:** low; the per-tree point avoids the self-shadowing that made TS drop it.
- **Leaning: card worth filing** because it fixes a visible wrong (lit trees in shade) cheaply, and it is the hook ideas 1 and 3 need for the forest.

### 5. Directional sky ambient from the sky model (new)

- **What:** project the sky the game already computes (the sky-view table, `SkyRig.cs` builds it on the CPU) into full L2 spherical harmonics for `RenderSettings.ambientProbe`, instead of a two-colour hemisphere. This is what HDRP's "Dynamic" ambient mode does: the ambient probe is computed from the current sky ([HDRP ambient light probe](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/ambient-light-probe.html)), and the sky-view LUT is the source in Unreal's atmosphere ([Hillaire 2020](https://diglib.eg.org/handle/10.1111/cgf14050)).
- **Now:** `SkyRig.Hemisphere` sets only the constant and the up band (`SkyRig.cs:186-198`), so shade has no azimuth: the snow in shadow is the same blue facing the sun side of the sky as facing away from it.
- **Gain:** moderate and everywhere: shaded snow and tree sides warm toward the bright sun-side sky and cool on the far side, which is how snow in shade reads on a real clear day. Best at low sun.
- **Cost:** zero GPU (every shader already calls `SampleSH`); a CPU projection of a small table once a minute when the sun moves.
- **Effort:** small. **Risk:** medium on look: it moves away from TS's hemisphere, so the golden vectors in `fixtures/sky/light.json` stay for the hemisphere part and the change needs compare stills and Drew's eye. Watch #218 (FEAT-533), which tunes the same sky brightness.
- **Leaning: card worth filing** because it is a small change with no GPU cost that improves every shaded pixel, but behind ideas 1 to 4 since the gain is subtler.

### 6. Port the tree shade map (port gap, no open card)

- **What:** TS FEAT-171 (`game/src/world/TreeShade.ts`): one quad per tree laid on the ground as its shadow, drawn from above into three nested cached layers (512, 1,024, 2,048 m) and read by the terrain past the shadow map; redrawn only when the camera moves 20 % of a layer or the sun turns 0.25 degrees.
- **Now:** not ported. `Terrain.shader:21-22,30` ("Left to its card"); `_TerrainTreeEnd` is set and unread; `docs/parity-audit.md` row "Tree shade map" is open and points at #114, which is closed, and #184, which is a different card. So it has no open card.
- **Gain:** forest shadow stripes on the snow at mid distance, where today the snow between far trees is lit flat. It is a TS behaviour a player can see, so missing it is a regression by `CLAUDE.md`.
- **Cost:** a cached render target and a read in the terrain; TS's own number for its terrain shade terms was 0 to 0.3 ms (`perf-log.md` line 101).
- **Effort:** medium. **Risk:** low (TS has the design and the constants).
- **Leaning: card worth filing (a port card under #906)** because it is a parity gap with nobody holding it, not an optional improvement.

### 7. Two shadow cascades for sharp shadows near the rider (new, measure first)

- **What:** split the one 4096 cascade into two: a near one of a few tens of metres and the rest. URP packs 2 cascades into a 4096 x 2048 atlas, 2048 each ([UniversalRenderPipeline.InitializeMainLightShadowResolution](https://github.com/unity-technologies/graphics/blob/master/Packages/com.unity.render-pipelines.universal/Runtime/UniversalRenderPipeline.cs)), so the far tile would need the atlas at 8192 x 4096 to keep today's far texel.
- **Now:** one cascade fit to a 460 m view (`PC_RPAsset.asset:58`), so roughly 15 to 20 cm texels at the rider, softened further by the high soft-shadow filter (`:69`); 4 cascades only on Ultra (`GraphicsApply.cs:47`).
- **Gain:** crisp rider, board and near-trunk shadows: the part of the frame the camera always frames.
- **Cost:** the near casters drawn a second time (rider, near trees) and the cascade select per pixel; plausibly 0.3 to 0.8 ms, 64 MB more shadow memory at 8192. Do #442 (FEAT-682, shadow casters only where they reach the view) first.
- **Effort:** small (settings and the Graphics presets). **Risk:** medium: TS has one map, so this is a deliberate improvement; the far cascade must not get blurrier.
- **Leaning: card worth filing, after #441 and #442** because the gain is where the player looks, but it spends real milliseconds, so it should land on the budget ideas 2 and #442 free, with a perf-check row.

## Skipped, with the reason

- **TAA or a temporal upscaler (STP, FSR, DLSS) instead of MSAA. Skip.** URP runs TAA only with post-processing on and MSAA off (`UniversalCameraData.IsTemporalAAEnabled`, [source](https://github.com/unity-technologies/graphics/blob/master/Packages/com.unity.render-pipelines.universal/Runtime/FrameData/UniversalCameraData.cs)), and temporal upscalers refuse MSAA ([UpscalerPostProcessPass](https://github.com/unity-technologies/graphics/blob/master/Packages/com.unity.render-pipelines.universal/Runtime/Passes/PostProcess/UpscalerPostProcessPass.cs)). The game keeps URP post off (its own tone mapping, `docs/dev/sky.md`), the tree cards rely on alpha to coverage under MSAA (FEAT-480), and thin cards under a fast camera are the worst case for TAA ghosting. Revisit only if MSAA's 0.6 to 1.9 ms is needed back.
- **Light probes or Adaptive Probe Volumes. Skip.** APV bakes in the Editor per scene; the world here streams from packs at run time, so there is no scene to bake. The terrain's baked AO plus idea 5 cover what probes would add outdoors.
- **Colour grading LUT. Skip for now.** One 32³ lookup in the atmosphere pass is cheap, but it is a tool, not a gain: without an art direction per time of day it only moves away from TS. Revisit with #220 (FEAT-535, living time of day), where per-hour grades are the usual way to sell golden hour.
- **Height and aerial fog. Already done** (`AtmospherePass`, valley fog).
- **Snow subsurface, sparkle and sun-faked tracks. Already done** (`Terrain.shader:316-326,416-427`; `Tracks.shader` lit like the terrain).
- **Imposter lighting and dithered LOD crossfade. Already done** (normal atlases, Bayer crossfade; `docs/dev/trees.md`).
- **Detail normal textures instead of analytic snow noise. Skip until measured.** TS's snow bump cost 1.2 ms (`perf-log.md` line 101), but Unity already takes analytic gradients (`Terrain.shader:3`); the Unity per-term numbers are on the GPU round (#629, FEAT-765). File only if the snow relief term shows up there.
- **Screen-space contact shadows. Skip.** URP has none built in; idea 7 gets the same near sharpness through the shadow map the game already pays for.

## Shortlist across every toolbox term

The toolbox (`.claude/skills/gamedev-toolbox/SKILL.md`) judges 105 named techniques: 52 use, 20 maybe, 33 skip. Most "use" rows are already built (physically based sky, volumetric clouds, impostors, Hi-Z culling, analytic particles, deformable snow). The rest, the new work that applies to this game, ranked by gain per cost on the target machine. Nothing here is a high-end feature: no ray tracing, no froxel fog, no temporal AA; each one is the right-way, precomputed or cached version of the effect.

| Rank | Technique | Card one-liner | Gain | Cost |
| --- | --- | --- | --- | --- |
| 1 | SSAO off | #441: drop URP SSAO and its DepthNormals prepass; keep the tree occlusion's depth | budget back for everything below | negative (saves a geometry pass) |
| 2 | Ambient SH from the sky | Ambient from the sky model: project the sky-view table into L2 SH for the ambient probe, once a minute | every shaded pixel gets sun-side warmth and anti-sun blue | 0 GPU, small CPU |
| 3 | Texture compression | Tree kit atlases as BC7 albedo, BC5 normals, BC4 snow masks instead of RGBA32 | about 4x less VRAM and fetch bandwidth in the forest, no visible change | an import change and a stills check |
| 4 | Horizon mapping | #217: mountain shadows past the shadow map from a baked horizon map, terrain and far trees | the biggest depth gain at low sun | 1 to 2 texture reads per far pixel, a bake |
| 5 | Cloud shadows (light cookie) | Cloud shadows: the cumulus layer as a scrolling main-light cookie or shadow map, read by terrain and trees | moving shadows, scale, sky tied to ground | under 0.1 ms |
| 6 | Per-tree shadow sampling | Trees take the sun's shadow once per tree at a point outside the crown | no more sunlit trees inside a ridge's shade; the hook for 4 and 5 in the forest | one lookup per vertex, small |
| 7 | Height fog with sun in-scattering, local fog volumes | Fog that brightens toward the sun and per-weather height falloff, plus analytic fog volumes (valley inversions, cloud in a bowl) in `AtmospherePass` | depth and mood, Drew's "more volumetric" without volumetrics | a few ALU in an existing full-screen pass |
| 8 | Tree shade map (port) | Port TS FEAT-171: cached tree shadow quads on the snow past the shadow map | forest shadow stripes at mid distance; a parity gap | cached target, 0 to 0.3 ms (TS) |
| 9 | Alpha to coverage on far LODs | #410: impostor atlas mips that keep coverage, so far forest stops shimmering | stable far forest in motion | small |
| 10 | Frame Debugger and RenderDoc | Add both to the perf-check skill as the "why" step after a budget break | faster, sourced perf fixes | docs only |
| 11 | Shadow cascades | Two cascades (8192 x 4096 atlas) after #442 culls the casters | crisp rider and near-tree shadows | about 0.3 to 0.8 ms, 64 MB; measure |

Worth a measured try later (maybe): forest light shafts at low sun (about 0.3 ms), a snow-glare bloom of our own after `AtmospherePass`, colour grading with #220's time of day, decals for terrain park marks (Epic 25), minimum pixel width on lift cables.

## Needs Drew

Needs Drew (GPU, all one round):
- #441: side-by-side stills at the compare spots and the chase camera with SSAO on and off, plus Wildwood tree GPU time.
- Low-sun stills (`StillCapture -time 8` and `-time 16`, vail, china-bowl-north-rim and mid-vail-wildwood) as the before set for ideas 1, 4 and 5.
- A perf-check row before and after idea 7.
- Forest stills and a perf-check row before and after compressing the tree kit atlases (shortlist 3).

Not checked: no idea was prototyped or measured; costs are estimates from the techniques' shape and this repo's own perf rows.
