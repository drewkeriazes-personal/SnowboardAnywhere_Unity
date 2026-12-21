---
name: gamedev-toolbox
description: The proper names of proven game-dev techniques (render pipeline, lighting, materials, post, performance, AI, feel), each with what Snowboard Anywhere does today, whether it fits this game and why, and a source. Read when a card says "build X" in one of these areas, so the plan names a known pattern instead of inventing one, and so nobody reaches for a technique this game has ruled out.
---

# Game-dev toolbox

Unity is the product now. Parity with TS is the floor, not the ceiling (`CLAUDE.md` > Choosing what to build). When a card touches one of these areas, name the technique in `Decisions:`, cite this entry, and say which mountain-mindset question it serves (fun, real, built well) and which lens settled it.

How to read an entry: **Fit** is use (build on it), maybe (only with a measured reason), or skip (don't reach for it here). The reason is about this game: a streamed pack world (no authored scene), 1 m DEM terrain over tens of km², URP Forward+ with the post stack off (`AtmospherePass` tone maps), 4x MSAA with alpha-to-coverage trees, the RTX 2070 SUPER at 1080p60 (about 8 ms GPU used, `docs/research/perf-log.md`), and the realistic and arcade modes. `G/` is `unity/Assets/Game/`. The ranked visual ideas with costs are in `docs/research/cheap-visual-quality.md`.

## Render pipeline

| Term | What | Ours | Fit | Source |
| --- | --- | --- | --- | --- |
| URP vs HDRP | Unity's scalable pipeline vs its high-end one (volumetrics, SSGI, physical sky built in) | URP (`CLAUDE.md` > Stack) | use URP. HDRP's extras cost what a 2070 at 60 fps can't spare, and the sky, haze and snow light are already custom in URP (technical artist) | [Unity: render pipelines](https://docs.unity3d.com/6000.3/Documentation/Manual/render-pipelines-overview.html) |
| Forward | Each object shaded once per pass with its lights | not used | skip: per-object light limits, no gain over Forward+ | [URP rendering paths](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/rendering-paths-comparison.html) |
| Forward+ | Forward with lights binned per screen tile, no per-object limit, MSAA works | used (`unity/Assets/Settings/PC_Renderer.asset:51`) | use: one sun plus a few lift and lodge lights, and MSAA for the tree cards | same |
| Deferred | Write a G-buffer, light in screen space | not used | skip: no hardware MSAA (the trees rely on it), and our custom terrain and tree lighting would have to fit URP's G-buffer | [URP deferred path](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/rendering/deferred-rendering-path-landing.html) |

## Lighting and shadows

| Term | What | Ours | Fit | Source |
| --- | --- | --- | --- | --- |
| Baked lighting | Light solved offline into textures or probes | not in Unity's sense; the packs bake terrain sky visibility instead (`G/Terrain/Shaders/TerrainLook.cs:16`) | use the idea, not the tool: bake per pack in MapPacker or at load, never in an Editor scene (there is none per resort) | [Lighting modes](https://docs.unity3d.com/6000.3/Documentation/Manual/lighting-mode.html) |
| Mixed lighting | Baked indirect plus realtime direct | not used | skip: needs lightmaps or probes baked in a scene | same |
| Realtime lighting | Everything lit each frame | used: the sun, `SampleSH` ambient | use: the sun moves (time of day, #220) and the world streams | same |
| Lightmapping | Per-surface baked light textures | not used | skip: tens of km² of streamed terrain have no lightmap UVs or scene; the 2 m AO tiles are our lightmap | [Progressive Lightmapper](https://docs.unity3d.com/6000.3/Documentation/Manual/progressive-lightmapper.html) |
| Progressive GPU Lightmapper | Unity's GPU path-traced lightmap baker | not used | skip: same reason; it bakes a scene in the Editor | same |
| Adaptive Probe Volumes (APV) | Bricks of light probes placed and baked automatically | not used (`PC_RPAsset.asset:36`) | skip: bakes per scene in the Editor; ambient from the sky model (below) covers outdoors | [URP APV](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/probevolumes.html) |
| Light probes | Baked ambient samples for moving objects | not used; one global SH probe from the sky (`G/Sky/SkyRig.cs:117-124`) | skip baked; maybe a few runtime SH samples inside lodges or under lifts | [Light probes](https://docs.unity3d.com/6000.3/Documentation/Manual/LightProbes.html) |
| Ambient SH from the sky | The sky projected into spherical harmonics as ambient | partly: two colours only (`SkyRig.cs:186-198`) | use: full L2 from the sky-view table costs no GPU; shade gets the sun-side warmth (real) | [HDRP ambient probe](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/ambient-light-probe.html), [SH lighting](https://en.wikipedia.org/wiki/Spherical_harmonic_lighting) |
| Screen space global illumination (SSGI) | Ray-marched bounce light from the depth buffer | not used; URP 17.3 has none (HDRP only; its Surface Cache GI feature is experimental) | skip: bounce from snow is mostly the uniform fill the ambient gives, and SSGI costs milliseconds and flickers at screen edges | [HDRP SSGI](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/Override-Screen-Space-GI.html) |
| Reflection probes | Cubemaps for specular reflections | URP default only | maybe: lift glass and a lodge; snow is rough, so the terrain gains nothing | [Reflection probes](https://docs.unity3d.com/6000.3/Documentation/Manual/ReflectionProbes.html) |
| Screen space reflections (SSR) | Reflections from the screen's own colour | not used; not in URP 17.3 | skip: nothing glossy enough on a mountain; water (#224) uses a Fresnel sky blend instead | [HDRP SSR](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/Override-Screen-Space-Reflection.html) |
| Height fog with sun in-scattering | Analytic fog by altitude and distance, brighter toward the sun | partly: aerial perspective and valley fog (`G/Sky/Model/SkyLight.cs:215`) | use: the cheapest depth there is; add a forward-scattering lobe and height falloff per weather (real: inversions, storm murk) | [Quilez: better fog](https://iquilezles.org/articles/fog/) |
| Local fog volumes | Fog in a shape (a valley, a cloud bank) blended into the global one | not used | use, analytically in `AtmospherePass` (an ellipsoid or a height band per volume), not HDRP's volumetric version: a morning inversion in Vail Village, cloud sitting in a bowl | [HDRP local fog](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/create-a-local-fog-effect.html) |
| Volumetric lighting (light shafts, god rays) | Visible beams where sun passes gaps | not used | maybe: forest shafts at low sun from a half-resolution radial blur of a sky-and-sun mask, about 0.3 ms; only in trees and only at low sun (rider: the glade going quiet) | [GPU Gems 3 ch. 13](https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process) |
| Volumetric fog (froxels) | Fog in a 3D camera grid, lit and shadowed per cell | not used; URP has none | skip now: 1 to 3 ms and a custom pass; the analytic fog above gets most of the look. Revisit if storm or forest fog needs shadowed in-scattering | [HDRP fog](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/fog.html) |
| Shadows and cascades | Shadow map from the sun, split by distance | one 4096 cascade to 460 m (`PC_RPAsset.asset:46,57-58`), 4 on Ultra (`G/UI/Settings/GraphicsApply.cs:47`) | use; maybe 2 cascades for a sharp rider shadow once #442 cuts the casters | [URP shadows](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/shadows-in-urp.html), [shadow resolution](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/shadow-resolution-urp.html) |
| Horizon mapping | Precomputed horizon angles per texel; sun under the horizon means shadow | not used (#217) | use: mountain shadows past 460 m for one or two texture reads (real, at low sun) | [Horizon mapping](https://en.wikipedia.org/wiki/Horizon_mapping) |
| Cloud shadows | The sun's view of the cloud layer as a 2D shadow map on the ground | not used | use: the default weather has cumulus; drifting shadows add scale for under 0.1 ms | [Unreal: volumetric clouds](https://dev.epicgames.com/documentation/en-us/unreal-engine/volumetric-cloud-component-in-unreal-engine) |

## Materials and shaders

| Term | What | Ours | Fit | Source |
| --- | --- | --- | --- | --- |
| PBR | Energy-conserving shading from measured-like inputs | used where it matters: GGX on snow (`G/Terrain/Terrain.shader:425`), URP Lit on the rider | use: keeps snow, rock and gear consistent under every sun and weather | [LearnOpenGL: PBR theory](https://learnopengl.com/PBR/Theory) |
| Metallic/smoothness workflow | Unity's PBR inputs: albedo, metallic, smoothness (1 - roughness) | rider (`RiderLit`, URP Lit) | use for authored assets (rider, gear, buildings, lifts) | [Metallic vs specular](https://docs.unity3d.com/6000.3/Documentation/Manual/StandardShaderMetallicVsSpecular.html), [URP Lit](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/lit-shader.html) |
| Albedo map | Base colour with no lighting baked in | used on authored assets; terrain colour is procedural | use: never paint shadows into albedo | same |
| Metallic map | Where a surface is metal | barely: lift towers and bindings | maybe: only for metal parts; most of the mountain is 0 | same |
| Smoothness / roughness map | How sharp the highlight is | snow roughness is computed per pixel (`Terrain.shader:407-408`) | use: ice, groomed and powder differ mainly here (real) | same |
| Normal map | Per-pixel surface direction | trees' detail map, rock photo sets; snow relief is analytic | use; detail normals only if #629's term costs say the analytic snow bump is expensive | same |
| Ambient occlusion map | Baked crevice darkening | terrain sky visibility (pack `ao/`), rider baked AO (#570) | use: baked beats screen-space here | same |
| Shader Graph | Node-based shader authoring | not used: shaders are hand-written HLSL with compile tests | skip for core shaders (graphs are Editor-UI assets, hard to diff and review, and our lighting contract is custom); maybe for a one-off effect | [Shader Graph](https://docs.unity3d.com/6000.3/Documentation/Manual/shader-graph.html) |
| Dissolve | Alpha-clip against noise to make an object appear or vanish | not used | maybe: ghost and monster spawns; write it in HLSL | same |
| Interactive wind | Vertex sway driven by wind plus nearby movers | tree wind (`G/Trees/Shaders/TreeNear.shader:21`); the shed reacts to hits | maybe: boughs bending as the rider brushes them, beside the shed (game feel) | [GPU Gems 3 ch. 16 (Crysis vegetation)](https://developer.nvidia.com/gpugems/gpugems3/part-iii-rendering/chapter-16-vegetation-procedural-animation-and-shading-crysis) |
| Stylised / cel shading | Banded lighting, outlines | not used | skip: the look is lit low-poly, and bands would fight the physical sky and the snow's soft light | same as Shader Graph |
| Subsurface scattering (trees) | Light through thin leaves and needles | translucency in the needle fill (`TreeNear.shader:8`) | use (done): back-lit crowns at low sun | [Jimenez: separable SSS](https://www.iryoku.com/separable-sss/) |
| Subsurface / wrap lighting (snow) | Light wraps past the terminator; snow glows soft | wrap and SSS term (`Terrain.shader:420-421`) | use (done): never replace with true SSS, the fake is the right cost | same |
| Glints (sparkle) | Rare tilted micro-facets catching the sun | crystal glints (`Terrain.shader:316-326`) | use (done): cut by pixel size already | — |
| Sky-blue shadows | Shade on snow lit by sky only | shade tint plus ambient (`Terrain.shader:426`) | use: improves with the ambient SH above | — |
| Snow accumulation | Snow by slope, height and season over rock | snowpack and burial (`G/Terrain/Shaders/TerrainSnowpack.hlsl`, #214) | use | — |
| Deformable snow | Tracks stamped into a render-texture height field | `G/Snow/SnowDeform.cs:21`, track ribbons | use (done); parallax occlusion mapping: skip, the tracks are geometry | `docs/dev/snow.md` |
| Triplanar mapping | Texture projected on three axes for cliffs | rock (`G/Terrain/Shaders/TerrainRock.hlsl:1`) | use (done) | — |

## Camera polish and post

| Term | What | Ours | Fit | Source |
| --- | --- | --- | --- | --- |
| Volume framework | Global and local volumes whose post settings blend as the camera enters a zone | URP post is off (`G/Riding/RideScene.cs:221`); our blends are code (the canopy eased over 2 s, `G/Trees/Generation/CanopyFollow.cs:10`) | maybe: the zone idea, yes (in trees, in valley fog, on a lift); URP Volumes, no, since `AtmospherePass` owns tone mapping. Add zones as eased parameters on the sky rig | [URP Volumes](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/Volumes.html) |
| Tone mapping | HDR to display curve | ACES in `AtmospherePass` (`G/Sky/AtmospherePass.cs:13`) | use (done) | [URP tonemapping](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/post-processing-tonemapping.html) |
| Colour grading (LUT: contrast, saturation, split toning) | A 3D lookup applied after tone mapping | not used | maybe: one LUT read is cheap, but grade only with #220's time-of-day looks; a grade with no art direction only drifts from the reference | [URP color lookup](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/Post-Processing-Color-Lookup.html) |
| SSAO | Screen-space crevice darkening | on, read only by the rider (`PC_Renderer.asset:68-83`) | skip: turn it off (#441); baked AO covers terrain and rider | [URP SSAO](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/post-processing-ssao.html) |
| Bloom | Bright pixels bleed light | not used | maybe: a little glare off sunlit snow and the sun disc reads as brightness (real); must be our own mip-chain pass after `AtmospherePass`, under 0.4 ms, and never wash out the terrain ahead | [URP bloom](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/post-processing-bloom.html) |
| Depth of field | Blur by distance from a focus plane | not used | skip while riding (the rider must read the terrain ahead); maybe in replays, the menu and a photo mode (film maker) | [URP post overview](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/integration-with-post-processing.html) |
| Motion blur | Blur along screen motion | not used | skip while riding at 60 fps: it smears the terrain you read and hides chatter that should be felt. Helps only where frames are sparse or cinematic: a replay camera at 30 fps, a speed-line effect in arcade tuck | [URP motion blur](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/Post-Processing-Motion-Blur.html) |

## Performance

| Term | What | Ours | Fit | Source |
| --- | --- | --- | --- | --- |
| SRP Batcher | Keeps material data on the GPU so many draws are cheap | on (`PC_RPAsset.asset:72`) | use: keep shaders' per-material data in `UnityPerMaterial` | [SRP Batcher](https://docs.unity3d.com/6000.3/Documentation/Manual/SRPBatcher.html) |
| GPU instancing | One draw, many copies | trees, rocks, shrubs share one instance buffer | use | [GPU instancing](https://docs.unity3d.com/6000.3/Documentation/Manual/GPUInstancing.html) |
| RenderMeshInstanced / RenderMeshIndirect | Script-driven instanced draws; Indirect takes counts from a GPU buffer | Indirect after a compute cull (`G/Trees/TreeRenderer.cs:496`) | use Indirect for anything that scales with the scene | [RenderMeshIndirect](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Graphics.RenderMeshIndirect.html) |
| Draw-call batching (static, dynamic) | Merge meshes on the CPU | dynamic off (`PC_RPAsset.asset:73`); static n/a | skip: streamed meshes are built at run time; the SRP Batcher and instancing do the job | [Draw call batching](https://docs.unity3d.com/6000.3/Documentation/Manual/DrawCallBatching.html) |
| GPU Resident Drawer | URP draws MeshRenderers through BatchRendererGroup automatically | off (`PC_RPAsset.asset:86`) | maybe: for buildings, lifts and props (many GameObjects), measured; the forest already does better by hand | [GPU Resident Drawer](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/gpu-resident-drawer.html) |
| LOD | Fewer triangles far away | terrain quadtree (`G/Terrain/TerrainLod.cs`), tree bands | use; Unity's LODGroup: skip, it is per GameObject and cannot drive instanced or quadtree content | [LOD](https://docs.unity3d.com/6000.3/Documentation/Manual/LevelOfDetail.html) |
| Dithered LOD crossfade | Screen-door blend between two LODs | Bayer crossfade (`TreeNear.shader:188`) | use (done): no pop at band edges | — |
| HLOD | Many far objects merged into one proxy | the clump canopy and far tree ring (`G/Trees/ClumpCanopy.cs`) | use (done) | [HLOD](https://en.wikipedia.org/wiki/Hierarchical_level_of_detail) |
| Impostors | Far objects as baked-view cards with normals | 8-direction normal and snow atlases (`docs/dev/trees.md`) | use (done) | same |
| Occlusion culling (Unity, baked) | Umbra visibility baked per scene | not used | skip: needs a baked static scene | [Occlusion culling](https://docs.unity3d.com/6000.3/Documentation/Manual/OcclusionCulling.html) |
| GPU occlusion culling (Hi-Z) | Cull against last frame's depth pyramid | `G/Trees/TreeOcclusion.cs`; URP's own needs the Resident Drawer | use ours for the forest; maybe URP's for buildings with the Resident Drawer | [URP GPU culling](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/gpu-culling.html) |
| MSAA | Hardware multisample edges | 4x (`PC_RPAsset.asset:28`), 0.6 to 1.9 ms | use: alpha to coverage on tree cards needs it, and it never ghosts at speed | [URP anti-aliasing](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/anti-aliasing.html) |
| TAA | Jittered frames accumulated over time | not used | skip: URP runs it only with post on and MSAA off, and thin cards under a fast camera ghost | same |
| STP | Unity's spatial-temporal upscaler | not used (`PC_RPAsset.asset:30`) | skip: temporal, so it needs MSAA off | [STP](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/stp/stp-upscaler.html) |
| FSR | AMD upscaling; URP 17.3 ships FSR 1, spatial | not used | maybe: a future Low preset on weaker GPUs; the target runs native 1080p | same as anti-aliasing |
| DLSS | NVIDIA's temporal AI upscaler | not in URP 17.3 | skip: needs a plugin, is temporal (no MSAA), and the target needs no upscale | same |

Whether Unity's systems beat our TS-era LOD and culling: not for the terrain or the forest. LODGroup, baked occlusion and static batching all assume an authored scene; ours streams. The compute cull, Hi-Z occlusion and indirect draws already are the "proper" GPU-driven version. Unity's Resident Drawer and GPU culling are worth a measured try only for GameObject content (buildings, lifts).

## AI and world

| Term | What | Ours | Fit | Source |
| --- | --- | --- | --- | --- |
| Finite state machine (FSM) | Explicit states and transitions | Outrun phases and monster modes (`unity/Packages/com.snowboardanywhere.sim/Runtime/Gameplay/Outrun.cs:11-12`), trial states | use: the default for one chaser or a lift; use enums, not strings | [Game Programming Patterns: State](https://gameprogrammingpatterns.com/state.html) |
| Behaviour trees | Hierarchical tasks with selectors and sequences | not used | maybe: only when NPC riders or patrol get many behaviours; an FSM per agent is clearer until then | [Behavior trees for AI](https://www.gamedeveloper.com/programming/behavior-trees-for-ai-how-they-work) |
| Utility AI (response curves) | Score each option with curves, pick the best | not used | maybe: the natural fit for NPC riders choosing a run or line (steepness, crowding, snow, skill) (level designer: a reason to go left or right) | [Game AI Pro: utility theory](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter09_An_Introduction_to_Utility_Theory.pdf), [Dave Mark, GDC](https://www.gdcvault.com/play/1014535/Improving-AI-Decision-Modeling-Through) |
| GOAP | Plan a chain of actions toward a goal | not used | skip: our agents' goals are short (chase, ride down); planning is cost and debugging with no gain | [Orkin: AI of F.E.A.R.](https://www.gamedevs.org/uploads/three-states-plan-ai-of-fear.pdf) |
| Blackboard | Shared memory agents read and write | not used | maybe: when several agents share facts (a patrol knowing the closed runs); not for one monster | [Game AI Pro 2 ch. 6](http://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter06_Preventing_Animation_Twinning_Using_a_Simple_Blackboard.pdf) |
| Perception / sensory systems | What an agent can see or hear, with memory | sight range and a 2 m ground march for line of sight (`Outrun.cs:65,292`) | use (done): keep it fair, a crash earned not random (patrol: respect the mountain) | [Game AI Pro 2 ch. 28 (Splinter Cell)](http://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter28_Modeling_Perception_and_Awareness_in_Tom_Clancy's_Splinter_Cell_Blacklist.pdf) |
| Influence maps | A grid of values (danger, traffic) agents read | the pack's traffic map is one (MapPacker `docs/pack-format.md` > Traffic map) | use it as the influence map for NPC lines and tracks before building another | [Game AI Pro 2 ch. 30](http://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter30_Modular_Tactical_Influence_Maps.pdf) |
| Smart objects | The object advertises its use (a lift line, a bench, a jump) | not used; people are static (`G/People/StaticPeople.cs`) | maybe: when the mountain gets living people (community: lift-line talk, the apres) | [Game AI Pro 2 ch. 11](http://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter11_Smart_Zones_to_Create_the_Ambience_of_Life.pdf) |
| Time slicing / AI LOD | Spread work over frames; think less often far away | used outside AI: upload budgets (`G/Trees/TreeRenderer.cs:57`), one shade layer a frame (TS) | use for any agent count over a handful: tick far NPCs at 1 to 4 Hz | [Game AI Pro: LOD trader](http://www.gameaipro.com/GameAIPro/GameAIPro_Chapter14_Phenomenal_AI_Level-of-Detail_Control_with_the_LOD_Trader.pdf), [Update method](https://gameprogrammingpatterns.com/update-method.html) |
| Unity AI Navigation (NavMesh) | Baked walkable mesh and path agents | not used | skip: a bake over tens of km² of 1 m DEM, streamed, is too big and too slow to rebuild; riders follow physics down slopes, not paths. Use the pack's run and lift graph and the breadcrumb trail instead | [AI Navigation](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/index.html) |
| Coyote time | A short grace to jump after leaving the edge | not used | maybe in arcade only: a late pop off a lip still counts for about 0.1 s; never in realistic (real feel, fair challenge) | [Celeste and TowerFall physics](https://maddymakesgames.com/articles/celeste_and_towerfall_physics/index.html) |
| Input buffering | An early press is held until it can act | partly: squat spring window 0.25 s, press after landing 0.5 s (`unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Tuning.cs:86,121`) | use: name it so builders extend these windows, not invent new ones | same |
| Juice | Feedback that makes actions feel physical (spray, thump, shake) | spray, landing sound, camera shake (`G/Camera/CameraPose.cs:10`) | use, with the mindset's rule: polish makes it feel physical, it never hides a broken mechanic | [Juice it or lose it](https://www.youtube.com/watch?v=Fy0aCDmgnxg) |
