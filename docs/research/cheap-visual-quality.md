# Cheap visual quality: lighting, depth and atmosphere for little GPU

Research, Dec 21, 2026, on `main` at f2fd849e. The question: which proven techniques make Snowboard Anywhere look better (lighting, shading, depth, atmosphere) at little cost on the target machine (RTX 2070 SUPER, 1080p, 60 fps), done the way shipped games do it. Stylised is fine; photoreal is not the goal. No code changed; Drew picks which ideas become cards.

The builder-facing glossary of technique names, each with its status and fit for this game, is `.claude/skills/gamedev-toolbox/SKILL.md`.

## Snow first

Snow is Drew's first area, and it already looks good, so each idea here says what it does today (file:line), what gets better, and what could get worse. Only ideas that are clearly better are listed; the "keep as is" list below them says where a well-known technique would be a step back.

| Rank | Idea | Today | What gets better | What could get worse | Cost | Lean |
| --- | --- | --- | --- | --- | --- | --- |
| S1 | **One snow light for terrain, tracks and prints.** Light the track ribbons and bootprints with the terrain's snow terms (wrap, subsurface tint, shade tint, sky visibility, canopy dim, sheen), from `TerrainSnow.hlsl`, as the rock caps already do | Tracks and prints are plain Lambert plus SH (`unity/Assets/Game/Snow/Tracks.shader:57-58`, `Bootprints.shader:58-59`); the terrain has the full set (`Terrain.shader:411-427`); rock caps share it (`Rocks.shader:76,101-107`) | Tracks in shade get the snow's blue instead of grey; under trees and in gullies they stop reading brighter than the snow around them (the terrain darkens by sky visibility and canopy, the ribbon does not) | Nothing expected; the lips fade into terrain lit the same way, so the seam gets smaller | a few ALU on the track pixels | card worth filing |
| S2 | **Analytic trench shadow and sky occlusion.** From the cross-section the ribbon already knows (depth, wall slope, which side, the track's direction), shade the floor: the sunward wall's shadow reaches depth x cot(sun elevation) x the sun's angle across the track, and the walls cut the floor's sky light | Nothing: the shadow map's 15 to 20 cm texels (one 4096 cascade over a 460 m view, `PC_RPAsset.asset:46,57-58`) can't resolve a 5 to 25 cm trench, and the ribbon is pulled 9 cm toward the camera (`Tracks.shader:46`) | Powder trenches and boot holes read deep at low sun: the "fake the sun into the tracks" look Drew named, done properly | On a groomer (5 cm floors) almost nothing changes; a wrong side or sign shows as a lit floor under a shadowed wall, which a stills test catches | a few ALU; one or two extra vertex values (the across offset is already in `spread`, `TrackLane.cs:156`) | card worth filing |
| S3 | **Sky ambient as full SH** (overall idea 5) | Two colours only (`SkyRig.cs:186-198`) | Shaded snow is bluer facing away from the sun and warmer facing it, as on a clear day | Moves away from TS's hemisphere: needs compare stills | 0 GPU | card worth filing |
| S4 | **Shadow-edge tint.** Tint the soft edge of a cast shadow toward the subsurface colour | Cyan only at the N.L terminator (`Terrain.shader:420-421`) | Tree and rider shadows on snow get the cyan rim real snow shows | Too strong reads as a halo; the edge width comes from the shadow filter, not physics, so keep it faint | free | card worth filing, small, with Drew's eye on stills |
| S5 | **Far-field glints.** Count-based sparkle that keeps its density at any distance (Deliot and Belcour 2023, Unity) past where today's per-cell glints end | Glints only while a 4 cm cell covers a pixel (`Terrain.shader:316-326`), so a few tens of metres | A sunlit bowl across the valley glitters, as it does on a bluebird day | Shimmer in motion if it aliases; cost (TS cut glints to 0.3 ms in FEAT-236, and the paper says glinty shaders cost more than smooth PBR) | unknown: measure | card worth filing as a measured experiment, behind S1 to S4 |
| S6 | **Spindrift** off exposed ridges in wind, from the exposure map and the wind, drawn with the existing analytic particles | None | Wind you can see on the summits (patrol lens: the mountain's mood) | Particle fill cost on ridgelines; must stay off in calm weather | small, one draw | card worth filing |

Keep as is (a known technique that would be worse here):
- **Tessellated displacement snow:** the deformation texture's 12.5 cm texel (512 px over 64 m, `SnowDeform.cs`) cannot hold the 1 cm knife cut and steep walls the ribbons draw; it would soften every track.
- **Parallax occlusion mapping and decals for tracks or skid marks:** the tracks are real geometry with a packed floor, lips and a scraped band; POM breaks at the grazing angles a rider looks along.
- **A real SSS pass or rim light on snow:** wrap plus the cyan term and the GGX sheen already give the soft, back-lit look for a few ALU.
- **VFX Graph spray:** the spray, flakes and puffs are one analytic draw each with no simulation pass (`docs/dev/snow.md` > How they draw).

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
| Trees in shadow | built (#713): near trees take the shade of what stands between them and the sun | `TreeNear.shader` `StandSun` |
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

## Every "use" term, ranked

The toolbox (`.claude/skills/gamedev-toolbox/SKILL.md`) judges 124 named techniques: 79 use, 45 skip. Every technique that is good for this game is a use; a skip says why not and when to revisit. Below are all the uses that are new work, ranked by gain per cost on the target machine, each with its card one-liner. Nothing here is high-end: no ray tracing, froxel fog or temporal AA; each is the precomputed or cached version of the effect.

| Rank | Technique | Card one-liner | Gain | Cost |
| --- | --- | --- | --- | --- |
| 1 | SSAO off (the SSAO term is a skip; this card removes it) | #441: drop URP SSAO and its DepthNormals prepass; keep the tree occlusion's depth | budget back for everything below | negative |
| 2 | Shared snow lighting (S1) | Light track ribbons and bootprints with the terrain's snow terms from `TerrainSnow.hlsl` | tracks match the snow in shade and under trees | a few ALU |
| 3 | Ambient SH from the sky, sky-blue shadows (S3) | Project the sky-view table into L2 SH for the ambient probe, once a minute | shade warm toward the sun, blue away from it | 0 GPU |
| 4 | Analytic trench shadow and sky occlusion (S2) | Shade track and print floors from their cross-section: the sun-side wall's shadow and the walls' sky cut | deep powder trenches at low sun | a few ALU |
| 5 | Texture compression | Tree kit atlases as BC7 albedo, BC5 normals, BC4 snow masks instead of RGBA32 | about 4x less VRAM and fetch bandwidth in the forest | an import change |
| 6 | Horizon mapping | #217: mountain shadows past the shadow map from a baked horizon map, terrain and far trees | the biggest depth gain at low sun | 1 to 2 reads per far pixel, a bake |
| 7 | Cloud shadows, light cookies | Cloud shadows: the cumulus layer as a scrolling main-light cookie (or own map) read by terrain and trees | moving shadows, scale | under 0.1 ms |
| 8 | Per-tree shadow sampling (shadows) | Trees take the sun's shadow once per tree at a point outside the crown | no sunlit trees inside a ridge's shade | one lookup per vertex |
| 9 | Shadow-edge tint (S4) | Tint cast-shadow penumbras on snow toward the subsurface colour | the cyan rim real snow shows | free |
| 10 | Height fog with sun in-scattering | Fog brightening toward the sun, with height falloff per weather, in `AtmospherePass` | depth and mood | a few ALU |
| 11 | Local fog volumes | Analytic fog volumes (valley inversions, cloud sitting in a bowl) in `AtmospherePass` | "more volumetric" without volumetrics | a few ALU per volume |
| 12 | Tree shade map (port) | Port TS FEAT-171: cached tree shadow quads on the snow past the shadow map | forest shadow stripes at mid distance; parity | 0 to 0.3 ms (TS) |
| 13 | Alpha to coverage on far LODs | #410: impostor atlas mips that keep coverage | far forest stops shimmering | small |
| 14 | Minimum pixel width | Lift cables and rope lines keep a pixel's width and fade, as the track ribbons do | no dashed cables far off | a vertex-shader change |
| 15 | Frame Debugger and RenderDoc | Add both to the perf-check skill as the step that explains a budget break | faster, sourced perf fixes | docs only |
| 16 | Volumetric lighting (light shafts) | Forest light shafts at low sun: half-resolution radial blur of a sky-and-sun mask | the glade going quiet, sun through trees | about 0.3 ms, in trees at low sun only |
| 17 | Bloom | Snow glare: our own mip-chain bloom after `AtmospherePass`, faint | sunlit snow reads as bright | under 0.4 ms |
| 18 | Motion-streaked flakes | Stretch falling flakes along their motion relative to the camera | speed you feel in a storm | a vertex-shader change |
| 19 | Interactive wind | Boughs bend as the rider brushes them, through a global beside the shed | the forest reacts | small |
| 20 | Spindrift (S6) | Wind plumes off exposed ridges from the exposure map and the wind, with the analytic particles | visible wind on the summits | one draw, in wind only |
| 21 | Shadows and cascades | A second cascade (8192 x 4096 atlas) after #442 culls the casters | crisp rider and near-tree shadows | about 0.3 to 0.8 ms, 64 MB; measure |
| 22 | GPU Resident Drawer, URP GPU occlusion | Turn on the Resident Drawer and GPU occlusion for buildings, lifts and props, measured against today's 6,100 draw calls | CPU frame and draw calls back | a setting plus a perf run |
| 23 | Volume framework (as zones) | Zones (in trees, valley fog, on a lift) as eased parameters on the sky rig | the light changes as you ride into a place | CPU only |
| 24 | Lens flare | Faint goggle glare in `LensPass` when the sun is in view, faded by its visible share | the sun feels bright through goggles | small |
| 25 | Microfacet glints, far field (S5) | Measured experiment: count-based sparkle past today's glint range | slopes glitter across the valley | unknown; measure |
| 26 | Detail maps | Fabric weave detail maps on the rider's gear for first person and the dressing room | gear holds up close | a texture per fabric |
| 27 | Depth of field | Depth of field in replays, the menu still and a photo mode, never while riding | cinematic replays | post-like pass in those views only |
| 28 | Colour grading | With #220: a LUT per time of day read in `AtmospherePass` | golden hour and blue hour looks | one LUT read |
| 29 | Dynamic weather volumes | With #220: snowfall and fog by altitude band as the weather moves | a storm on the summit, clear below | small |
| 30 | Spline path following, steering behaviours, time slicing | Fold into #688 (FEAT-559): Catmull-Rom run paths with swinging side offset, separation and stem avoidance, far riders ticked at 1 to 4 Hz | riders that carve and dodge, cheaply | CPU |
| 31 | Utility AI | NPC riders choose runs and lines by scored curves (steepness, crowding, snow, skill) | riders that read the mountain | CPU |
| 32 | Influence maps | Use the pack's traffic map (#184) as the crowd's density and line map | crowds where real ones are | data already planned |
| 33 | Smart objects | Lift lines, corrals and the lodge advertise their use, so the base crowd queues and gathers | a lived-in base area | CPU |
| 34 | Coyote time | Arcade only: a late pop off a lip still counts for about 0.1 s | forgiving arcade jumps | a sim constant; arcade traces |
| 35 | Decal projectors | Epic 25: screen-space decals for park dye lines and kicker scrapes | readable park features | one pass, park only |
| 36 | Multi-ray terrain sampling, surface types for rails | Epic 25: nose, centre and tail ground samples on built features, and a rail surface type | clean transitions on kickers and rails | sim change; re-record traces |
| 37 | Shader-driven animation | When flags, rope lines or cable bounce arrive: animate them in the vertex shader, not with bones | life at the base at no CPU | small |
| 38 | Metallic map | When authored metal arrives (lift towers, bindings, rails): metallic maps for the metal parts only | believable metal | an asset rule, no card |

Uses already built or standing practice (keep them; no card): URP, Forward+, realtime lighting, baked lighting as pack bakes (sky visibility), physically based sky, volumetric clouds, PBR with the metallic/smoothness workflow, albedo, smoothness, normal and AO maps, subsurface (snow and trees), slope-based rock and snow, triplanar rock, vertex colour masks, interactive snow deformation, interactive shaders via globals, hand-written HLSL, Render Graph passes, render textures and buffers, tone mapping, SRP Batcher, GPU instancing, RenderMeshIndirect, LOD, dithered crossfade, HLOD, impostors, Hi-Z occlusion, MSAA, alpha to coverage on near LODs, dynamic FOV, streamed chunked sectors, surface types, FSM, perception, input buffering, juice.

## Needs Drew

Needs Drew (GPU, all one round):
- #441: side-by-side stills at the compare spots and the chase camera with SSAO on and off, plus Wildwood tree GPU time.
- Low-sun stills (`StillCapture -time 8` and `-time 16`, vail, china-bowl-north-rim and mid-vail-wildwood) as the before set for ideas 1, 4 and 5.
- A perf-check row before and after idea 7.
- Forest stills and a perf-check row before and after compressing the tree kit atlases (ranked list 5).
- Low-sun stills of a powder trench and a groomer track (chase camera, `-time 8`) before S1, S2 and S4.

Not checked: no idea was prototyped or measured; costs are estimates from the techniques' shape and this repo's own perf rows.
