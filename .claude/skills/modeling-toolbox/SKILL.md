---
name: modeling-toolbox
description: The proper names of proven 3D modeling techniques (form, cloth folds, baking, surfaces, trim, wear, far versions), each with what Snowboard Anywhere does today, whether it fits and why, its cost and a source, plus the steps, corrections and budgets behind the rider v4 and lift tower work. Load it when a card makes or changes the look of a thing you can see (rider, creature, lift, building, sign, rail, prop), before the plan is written.
---

# Modeling toolbox

**Notices first:** shape and size at the distance the player sees it.
**Always asks:** what is visible from here, and what does it cost?

Name the two or three rows that matter in `Decisions:` and say why. Do not use them all. "Fake colour, shadow or light" comes before any row here: fix that first (the mindset's One world rule, once it is in). Snow, trees, terrain and post belong to `gamedev-toolbox`.

Paths: `G/` is `unity/Assets/Game/`, `R/` is `tools/rider_model/`, both on `main` at 9dcbe5f8 (Dec 23). **(868)** marks code that is only in PR #868 at 394fbf74: Drew approved its look on Dec 23, it is not merged, and it has not run in Unity, so its cost is counted from meshes, not measured. `B/` is `G/World/Built/` (868). PRs #896, #897 and #898 are spreading that look to buildings, lifts and props: read them before starting a second version of the same thing.

## 1. Start from what looks wrong

| What you see | Usually means | Look up |
| --- | --- | --- |
| Folds look painted on, or run in even waves | Folds were drawn by a formula, not made by cloth hanging | Cloth simulation drape |
| Looks bubbly, soft, like balloons | Everything has the same roundness; no hard edge or seam breaks it up | Construction detail as relief; Chamfer |
| Looks like a toy or a plain box, even with a good texture | The big shape or the way it is put together is wrong | Form before detail |
| Crisp up close, mush from the chase camera | Fine detail blurs away with distance; nothing bold is left | Value contrast at edges |
| Metal looks like plastic, or black | It has nothing to reflect, or everything shines the same | `gamedev-toolbox`: Reflection probes, Smoothness map |
| Every material has the same shine | One smoothness for the whole thing | `gamedev-toolbox`: Smoothness map |
| Edges look razor sharp and never catch the light | Real edges are slightly cut or rounded | Chamfer |
| Walls look like cardboard | Windows and doors are flush with the wall | Reveal |
| Looks pasted on or floating; just as bright under the eaves | No darkening where parts meet | Baked vertex occlusion |
| The picked colour is not the colour you get, or looks dirty | The photo's own light and colour is in the texture | Evened albedo |
| Recolouring also dyes the zips, soles or trim | One colour over everything | Tint mask |
| Wood grain is stretched, or bricks change size between walls | Texture is not tied to real size | UVs in metres |
| Blurry patch beside a sharp one on the same model | Texture space is shared out badly | Atlas and texel density |
| Thin wrong-coloured lines at seams, worse far away | Neighbouring texture pieces bleed together | Atlas and texel density |
| Lighting breaks along a seam, or dents look like bumps | Baker and game disagree about direction | Matching tangents |
| Paint wear looks like an even outline | Wear follows the edge with no reason | Broken-up edge wear |
| Goes flat or pinched where it bends | Skinning averages two bones | Helper bones |
| Glitters or crawls as you move | Relief smaller than a pixel | Relief fade |
| Pops when you get near | The swap happens while the loss still shows | Far versions by pixel size |
| Thin parts break into dashes far away | Part is under a pixel wide | `gamedev-toolbox`: Minimum pixel width |

## 2. The steps that worked

Used on rider v4 (PR #852, card #851) or the building, lift tower and rail (PR #868, card #864). Many things changed at once on both, so no single step is proven to be the cause.

| # | Step | Used in | How to check it |
| --- | --- | --- | --- |
| 1 | Say what looks wrong today, in words anyone can see ("no seams, zips, pockets, weave or folds you can see from the chase camera") | #852 | Someone else can point at each fault in a picture |
| 2 | Collect photos of the real thing and list its parts by trade name. Look only: never trace, texture from or commit one | both | Links in the plan; sizes read off a photo say "estimated" (`docs/research/real-structures.md`, 868) |
| 3 | Rank what makes it read as real, for the distance it is seen from. V4's order: folds, then seams, then weave | #852 | The plan has the order, and work stops at the point where the next item is not visible |
| 4 | Pick the route. **A fixed shape, or a soft one:** Blender script, fine mesh, bake (`R/`). **Many copies, or a size that varies:** code-built mesh with shared surfaces (`B/`, 868) | both | The plan says which, and why |
| 5 | Write down what must not move: bones, footprint, collider, seat height, the line the board grinds. One critic round on the plan | both | A test for each. #868: the rail's top within 1 mm of the grind line, colliders the same with the new look on and off |
| 6 | Measure proportions across several real examples, not one. V4's goggles: 1.7 to 1.75 times as wide as high, nose cut a third of the height | #852 | The numbers sit in the code beside the shape (`R/kit_shapes.py:194-200`) |
| 7 | Build big to small: main form, then folds or joints, then fine relief, then material | both | It reads as the right thing with every texture off |
| 8 | Script a check for each way parts can go wrong together: cloth through cloth, skin through goggles, a hole | both | `checks()` in `R/build_rider.py:228`; `BuiltTests` (868). Put the fault in on purpose and see it fail |
| 9 | Render the same fixed views every round, with the last round beside it: all sides, close, chase height, the worst poses, every colour | both | `R/render_rider.py:33` (`SHOTS`); `tools/built/preview.py:31` (868), which draws the game's own meshes with its light and film curve |
| 10 | Make the far versions, and look at each beside the next at its real swap distance | both | Rider's far body from 17 m; #868's shot named `switches` |
| 11 | Show Drew early, change what he names, show before and after | both | V4: one sheet a round, r2 beside r3. #868: one building, one lift, one rail before the look spreads |
| 12 | Look in the game, in sun and in shade, then ride it | #852 only | V4's textures first came into Unity as cube maps, and the flat joints (#875) were only noticed riding. #868 still owes this step |

## 3. The terms

**Cost** is what a row adds in the game. "Build time" means nothing at play time. A source marked (summary only) was read as a search summary because the page could not be opened from here.

### Shape

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Form before detail (primary, secondary, tertiary shapes) | Get the outline and big masses right, then the medium parts, then the small ones | v4: the drape and modelled pieces first, paint after (`R/README.md` step table). A miss: the park jumps had six rounds of polish on one mound that should have been two pieces (#798) | **use, always first.** We are seen from a chase camera at speed, so the outline does most of the work, and no texture fixes a wrong structure | None | [Modeling order](https://steveyang.readthedocs.io/Modeling/Non-destructive/ND-Intermediate/Modeling_Order/) (summary only) |
| Cloth simulation drape | Cut flat panels a little too long and let a solver hang them on a body | v4's jacket and pants, settled in the riding pose, the one seen most (`R/drape.py:101`; extra length is `grow`, `:105,143`) | **use** for clothes, and for pads, banners and flags that hang still. Drape in the pose the player sees, then check the resting pose: v4's shoulders came out square and needed their own shape (`R/cloth_cut.py:116`). Skip for moving flags (vertex shader, `gamedev-toolbox`) | Build time | [Blender: cloth shape](https://docs.blender.org/manual/en/4.1/physics/cloth/settings/shape.html) (summary only) |
| Distance-field modeling with surface nets | Describe a rounded shape by formulas that blend into each other, then turn it into a mesh | helmet, goggles, gloves, boots, hood, face (`R/sdf.py:15,142`, `R/kit_shapes.py`); the yeti too | **use** for padded, moulded or bodily shapes made by script. V3 had it as well, so it is not what set v4 apart. Skip for boxes, tubes and beams: it rounds what should be crisp and needs thinning after | Build time | [Quilez: smooth minimum](https://iquilezles.org/articles/smin), [surface nets](https://docs.rs/fast-surface-nets) (both summary only) |
| Sweep, lathe and extrude | A tube along a bent path; a turned shape; an outline pulled along a line | `B/BuiltMesh.cs:171,218,259` (868): chair frames, tower tubes and wheels, seat pads. The ring is carried along the bend so it does not twist (`:170-186`) | **use** for lifts, rails, railings, poles. A real chair is one bent tube, so build it as one (`G/Lifts/LiftKit.cs:182`, 868) | Sides times points. #868 lowers both with distance | [Rotation minimizing frames](https://www.microsoft.com/en-us/research/?p=344486) (summary only) |
| Chamfer (bevel) | Cut each hard edge back a few millimetres so it catches a line of light | `B/BuiltMesh.cs:115-157` (868): 3 mm to 5 cm by part, dropped when smaller than the version's finest size (`:128`) | **use** on edges near the rider: chair, rail, station, sign frames. Skip on anything only seen past about 60 m | A box goes from 12 to 44 triangles, near version only | [Polycount: mid-poly bevels](https://polycount.com/discussion/238054/weighted-normals-mid-poly-workflow-clarification) (summary only) |
| Reveal | The depth a window or door sits back in its wall | 17 cm (`G/Buildings/VillageKit.cs:17`, 868), estimated from a photo. Flat stripes on `main` (`G/Buildings/Buildings.shader`) | **use** on any wall near the rider: it gives a shadow line and makes the wall look thick. Real geometry near, flat once 17 cm is under a pixel (`:176`) | Four extra faces a window near; none far | [Recessed windows](https://architizer.com/blog/inspiration/collections/recessed-window/amp/) (summary only) |
| Helper bones | In-between bones that turn part of the way, so a bent joint keeps its size | not on `main`, which uses shape keys (`R/correctives.py`). PR #876 (open, not run in Unity) adds them: a deep-squat knee kept 22% of its section before; the worst riding joint keeps 77% after | **use** for anything skinned that bends far. A shape key is right at one angle only, and the far body has none. Skip for rigid things | #876: 32 to 62 bones for each near rider, same triangles; frame time not measured. 64 with the two the jacket's hem lies on the thighs by (`R/spread.py`, LAPS): cloth that turns about a joint far behind it crumples, so its helper's pivot sits on the cloth | [Autodesk: skinning volume loss](https://download.autodesk.com/us/maya/2011help/files/WS1a9193826455f5ff-72a156fc122ce7955e0-7e69.htm) (summary only) |
| Modular snap kit | Walls, corners and roofs made once and snapped on a grid | not used: buildings come from real map outlines | **skip:** real footprints are not on a grid, so pieces would gap or stretch. Generate from the outline (`VillageKit`, 868). Revisit for indoor rooms we design ourselves | More objects and draws | [Skyrim's modular kits](https://gamedeveloper.com/design/skyrim-s-modular-approach-to-level-design) (summary only) |
| Hand sculpting | Push detail into millions of triangles with brushes | not used; everything is built by script | **skip:** an agent cannot steer brush strokes from the command line or repeat them, and a note from Drew must be a changed number, not a redo. Revisit if a person sculpts | An artist's hours | none; our own workflow (`R/README.md`) |
| Downloaded, scanned or AI-generated meshes | Take a finished model from outside | none in rider v4, the yeti or #868. Outside models are for comparison renders only (`R/README.md` > References) | **skip:** #851 asks for our own work, and a found mesh brings its own style, triangle layout and licence. CC0 *textures* are fine (Evened albedo) | Licence checks and clean-up | `docs/research/licensing-and-attribution.md` |

### Surface

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| High to low poly bake | Build a very fine mesh, then store its bumps and crevice shade in textures on a light one | v4 (`R/kit_atlas.py:184-257`), looking in from 6 to 10 mm off the light mesh (`:203`) | **use** for a fixed shape seen close: rider gear, a sign, a gate, a mascot. **Skip** for towers and buildings: each has its own size, so a bake would not fit; use shared surfaces. A bake cannot change the outline, so v4's cargo pockets stand out in the mesh as well (`R/kit_paint.py:284`) | V4: about 17 MB for four maps; build time | [Marmoset: baking](https://docs.marmoset.co/?p=1383), [Autodesk: baking](https://help.autodesk.com/cloudhelp/2022/ENU/3DSMax-Rendering/files/GUID-FE6AA784-59DB-4F11-8C4F-FE6CB3FCB1BF.htm) (both summary only) |
| Construction detail as relief | Seams, stitches, zips, welds and joints drawn as height where the real thing is joined | v4, as height in mm on the flat pattern so it folds with the cloth (`R/kit_paint.py:50,66,72,88`). On #868, seams and bolts are small boxes (`RailKit.cs:101`, `LiftKit.cs:72`) | **use:** ask how the real thing is made and put a line at every join. Bake it on one-off pieces; use small parts on code-built ones, dropped early | Free once baked. As parts: 12 triangles each, near only | [Marmoset: baking](https://docs.marmoset.co/?p=1383) on what a normal map can carry (summary only) |
| Tint mask | The texture says how much of the chosen colour each spot takes; trim keeps its own | v4: fixed colour plus share x outfit colour (`G/Rider/Resources/RiderKit.hlsl:23`, `R/kit_paint.py:19`), colours held between 0.022 and 0.8 so black and white keep their folds (`G/Rider/RiderKit.cs:18,66`) | **use** wherever one model comes in several colours: outfits, chairs, cabins, sign families. Add the colour, as v4 does; it leaves no pale fringe at edges | One texture channel | [Bungie: customizable characters](https://gdcvault.com/play/1020412/Building-Customizable-Characters-for-Bungie) (summary only) |
| Atlas, texel density and edge padding | All pieces share one image; pieces seen most get more pixels; gaps are filled so blurring does not bleed | v4: head and lens 1.7, gloves 1.5, clothes 1, binding 0.8 (`R/kit_pieces.py:320-351`); 5 texels between pieces (`R/kit_atlas.py:130`); gaps filled (`R/kit_bake.py:157`) | **use** for a one-off baked model. **Skip** for built things: tiled wood and steel need far more detail than one image can hold; use the array | One material for the set | [Substance: baking settings](https://helpx.adobe.com/substance-3d-bake/bakers-settings/common-parameters.html) (summary only) |
| Matching tangents (MikkTSpace) | The baker and the game must agree which way a bump leans | v4 bakes with the same method Unity uses (`R/kit_atlas.py:154`), green pointing up (`R/kit_bake.py:7`). #868 needs none: its shader works direction out from the UVs (`Surface.hlsl:35-53`) | **use** on every bake: same triangles and same normals in the baker and the file you ship. For code-built meshes copy #868's way | None | [Substance: tangent space](https://helpx.adobe.com/substance-3d-bake/features/tangent-space.html) (summary only) |
| Texture array with a material number per vertex | A stack of same-size textures in one material; each corner of the mesh says which it wears | 868: 11 surfaces, colour and relief (`B/BuiltSurface.cs:11,33`, `B/BuiltLook.Unity.cs:49`); number in vertex colour alpha (`Surface.hlsl:27`). `main` has an array for tree shade only (`TerrainTreeShade.hlsl:8`) | **use** as the default for everything built: a whole building is one draw. Add a surface before adding a material. Skip for clothes | 29 MB shared by everything; about 2.7 MB per added surface | [Unity: texture arrays](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/texture2darray) (summary only) |
| UVs in metres | Texture size tied to real size, grain running along the board | 868: written by every mesh builder (`B/BuiltMesh.cs:97,115`), one repeat size per surface (`B/BuiltSurface.cs:34-48`), each board starting at a new spot (`:125`) | **use** for all code-built things. Check a known size: siding is eight boards in 0.9 m. Triplanar only where a mesh has no UVs (`gamedev-toolbox`) | None | our own; `docs/dev/world.md` > Built surfaces (868) |
| Evened albedo | Flatten a photo texture's brightness and most of its colour, so the tint is the colour you see | 868: mean brightness 0.35, large blotches divided out (`tools/built/prep_textures.py:27-40,137`), divided back in the shader (`Surface.hlsl:41`). CC0 sets from ambientCG | **use** on every photo texture. It also hides the repeat and keeps the calm look Drew picked (#864). Never use a reference photo as a texture | Build time | [Substance: delight](https://helpx.adobe.com/substance-3d-sampler/filters/tools/delight-ai-powered.html), [ambientCG licence](https://docs.ambientcg.com/license) (both summary only) |
| Value contrast at edges | Dark or pale lines where parts meet, bold enough to survive distance | v4: near-black zips (`R/kit_paint.py:14,77`), yokes 14% darker (`:174`), pale soles. 868: pale window surrounds, dark tyres | **use:** the cheapest way to stay crisp at chase distance, where fine maps have blurred. Two or three places, not every edge. Test in the black and the white outfit | None | [Valve: Dota 2 character texture guide](https://support.steampowered.com/kb/8700-SJKN-4322/dota-2-character-texture-guide) (summary only) |
| Broken-up edge wear | Wear where something really rubs, heavier in some places than others | 868: paint ground off the rail's top edge unevenly (`RailKit.cs:28,57`); the bent end no board touches keeps its paint (`:68`); a few small chips (`prep_textures.py`, `scuffs`) | **use** where you can name what rubs: rail tops, chair bars, tower ladders. **Skip** all-over grime: the look is real but calm, and nothing should pull the eye off the snow (#864) | Rail near: 3,164 triangles against 414 before, all changes together | [Edge wear, broken up](https://www.strayspark.studio/learn/tutorials/procedural-edge-wear-blender) (summary only) |
| Baked vertex occlusion | Darken corners of the mesh where parts meet, stored in the mesh itself | v4's far body (`R/kit_atlas.py:234`). **Missing on 868:** occlusion is always 1 (`Built.shader:105`) and the sky's fill is not blocked by walls. `Quad` can darken corners (`BuiltMesh.cs:97`) but no kit passes it a value | **use, as a measured trial** on built things: under eaves, balconies, catwalks and seats. Direct shadows already come from the sun, so this matters on shaded sides. Keep it soft. The mesh needs a corner where the shade changes | No texture; perhaps a few more triangles near | [Unity: bake occlusion to vertices](https://docs.unity.com/en-us/asset-transformer-sdk/2026.5/manual/functions/bakeao.md) (summary only) |
| Relief fade | Let fine bumps fade out before they shrink under a pixel and glitter | 868: relief fades from 50 to 160 m and roughness settles to an average (`Surface.hlsl:19,46-50`). V4's weave fades by its own mips (`RiderKit.hlsl:4-5`) | **use** the fade on every built surface. **Skip** the fuller fix (roughness corrected per mip, "Toksvig") until a ride shows glitter the fade misses | Saves a texture read past 160 m | [NVIDIA: mipmapping normal maps](https://developer.download.nvidia.com/whitepapers/2006/Mipmapping_Normal_Maps.pdf) (summary only) |
| Trim sheet | One texture of ready-made strips (mouldings, edges, panels) that many models borrow from | not used | **skip:** the array does this job, with tiling and real scale, and code-built trim has real depth. A sheet needs an artist to lay it out. Revisit for carved lodge signs or fancy fascia | One more texture set | [Roblox: trim sheets](https://create.roblox.com/docs/tutorials/curriculums/environmental-art/develop-polished-assets) (summary only) |
| Weighted normals | Tilt a bevel's shading so big faces stay flat and the edge looks round | not used: #868's chamfers are flat strips (`BuiltMesh.cs:143`) | **skip:** a flat strip of 3 to 15 mm already catches the light, and the difference shows only within a few metres. Revisit for the chair you ride and the gear room | Same triangles, slightly fewer vertices | [Polycount: mid-poly bevels](https://polycount.com/discussion/238054/weighted-normals-mid-poly-workflow-clarification) (summary only) |

### Distance

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Far versions by pixel size | Swap to a lighter version where what it lost is one pixel wide | 868: versions keep parts over 5 cm, 14 cm, 45 cm and 1.3 m, and take over at 62, 175, 561 and 1,621 m (`B/BuiltDetail.cs:13,29`), made by the same code as the near one (`BuiltMesh.Finest`, `:35`). The rider swaps at 10% of screen height (`G/Rider/RiderRigModel.cs:30`) | **use** for every new kit. Rule of thumb at 1440p: distance in metres is about 1,250 x the smallest kept size in metres. Ship the far versions in the same PR. Keep outline parts however thin (`Keep`): a tower's arm, a chair's frame | 11 m tower: 8,420, 2,766, 196, 180, 144 triangles | [Pixel error and distance](https://gamedev.net/forums/topic/526127-geometric-error-calculation) (summary only) |
| Merge fine rows far away | Replace many thin parts with one part of their average colour | 868: 8 wheels become one bar (`LiftKit.cs:124`), 23 slats one grey sheet (`:168`), seats one pad (`:230`); window bars too (`VillageKit.cs:224`) | **use** on slats, railings, wheels, boards, nets. Just deleting them changes the colour and the swap shows; the average does not | Much of the tower's drop from 8,420 to 196 | our own; `docs/dev/world.md` > Built surfaces (868) |
| Small-triangle cost (quad overdraw) | Triangles only a few pixels big cost far more than their number suggests | measured here: finer snow cells at the park jumps cost 8 to 16% more GPU for 0.07 M triangles; finer still, 20 to 33% (`docs/research/perf-log.md`, Dec 22, BUG-290) | **use as a limit:** past the first swap, drop slivers, round ends and small bolts first. If a view gets slow, look at triangle size before count | Saves GPU | [Unreal art optimization: pixel cost](https://unrealartoptimization.github.io/book/pipelines/pixel) (summary only) |

### Already in `gamedev-toolbox`: read it there

- **Materials:** PBR, albedo, metallic, smoothness, normal, ambient occlusion and detail maps; triplanar; decal projectors; parallax (skip); tessellation (skip, and v4 did not use it).
- **Metal and glass:** Reflection probes (skip; read the sky in the shader). #868 does exactly that (`Surface.hlsl:68`, `Built.shader:110-112`), so call `Mirrored`, do not write another.
- **Fur, hair, dissolve, wind:** as listed there. The yeti is the example.
- **Distance and cost:** LOD, dithered crossfade, HLOD, impostors, minimum pixel width, GPU instancing, SRP Batcher, alpha to coverage, texture compression.

Two of its rows need a note. "Unity's LODGroup: skip" is about trees and terrain: the rider uses one on `main` and #868 uses one for its building and rail. The "about 6,100 draw calls" in GPU Resident Drawer is from Dec 11; after BUG-215 the same log shows 1,244 (Dec 21).

## 4. Drew's corrections, as rules

| Date | His words | Rule | Where |
| --- | --- | --- | --- |
| Dec 15 | "If we want to revert to the original model to save performance it should be an easy asset swap." | Keep the old look one switch away until the new one is measured | #288 |
| Dec 21 | "very hard to see the actual ramps" and "the snow feels super flat" | Judge shape in the game's light, from where you ride | #755 |
| Dec 21 | "not good enough for the base terrain park MVP" | Correct and tested is not the same as looks real | #755 |
| Dec 22 | "Are they supposed to be one large structure? Or two ramps." | Find out how the real thing is put together before polishing it | #798 |
| Dec 23 | "make the lines crisp and more real looking. more texture." | Smooth shapes in flat colour read as fake | #851 |
| Dec 23 | "the green rider has a skin colored helmet" | Look at every colour preset on the new model | #851 |
| Dec 23 | "should hug the nose a bit more. look at example photos of popular brands to correct the lens shape" | Measure the real product, and fit each part to what it touches | #851 |
| Dec 23 | "are you addressing the neck ring?" | A join between two parts needs its own design | #851 |
| Dec 23 | "the shoulders look too square" | Check the resting pose, not only the pose it was built in | #851 |
| Dec 23 | "take a look at the real structures online to get help with modeling" | Photos of the real thing come before the first shape | #864 |
| Dec 23 | "the model for the rider has meat and a person under the jacket" | Keep the volume when it moves | #875 |
| Dec 26 | "it just looks so flat. we need it to blend better and not look so obviously different" | A far stand-in takes its colour, light and snow from the thing it stands in for, and its texture never drops to one flat tone | #930 |
| Dec 26 | "this shouldnt be a custom solution for vail, but something we do everywhere" | Drive a look from data every pack has, and judge it on several resorts | #930 |
| Dec 25 | "bones out unrealistically ... needing meat in them. the fabric is stretched tight in some places where it shouldnt be. and the hips jaunt out wierdly" | Put a real leg under the cloth, thickest at the thigh, and judge the bend with textures off first | #917 |

Written on cards in someone else's words, so the sense is his but not the wording:

- Real, but calm: softened contrast, nothing pulls the eye off the snow (#864).
- Full quality for what the rider can see clearly or touch; a cheap stand-in far away (#864, Dec 23).
- V4's cloth may be very slightly too crinkly. He is not sure and wants no change now (#851).

## 5. Budgets

**Limits written in the repo**

| What | Limit | Where |
| --- | --- | --- |
| Whole frame at 1080p, RTX 2070 SUPER | 16 ms, 1,500 draw calls, 4 M triangles | `tools/perf_budgets.json` |
| Graphics memory | 300 MB, checked only where the player reports it | same |
| All shared surfaces and new buildings, lifts or props | 0.5 ms more GPU and 20 more draw calls at the worst village and lift views | cards #864 to #867 |
| Yeti | under 1 ms at chase distance (0.24 ms measured at 11 m) | #846, #847 |
| Rider's far body | under 3,500 triangles | `G/Rider/Tests/RiderModelTests.cs:118` |
| Trees | within 16 m 14,000 (spires only), near 600 (400 broadleaf, 200 small), middle 96, far 8 triangles; shrubs 40 to 96; 31 MiB of textures | `G/Trees/Kit/Bake/TreeKitBudget.cs:16-36` |

**What pieces cost today. These are not limits**

| Piece | Triangles | Note |
| --- | --- | --- |
| Rider v4 | about 35,000 near, 3,250 far | V3 was about 14,000 near. Frame cost in a ride not measured |
| Binding, each | 2,400 | the crowd keeps plain boxes |
| Yeti, near, mouth shut | about 125,000 | hide, undercoat, locks and head (`tools/yeti_model/README.md`) |
| Vail building (868) | 24,448 near, 616 farthest | 90 on `main` |
| Lift tower, 11 m (868) | 8,420 near, 144 farthest | 432 on `main` |
| Chair, 4 seats (868) | 2,304 near, 68 farthest | 156 on `main` |
| Rail (868) | 3,164 near, 44 farthest | 414 on `main` |

**How to use them**

- The last whole-frame rows (Dec 22) are 1,082 to 1,246 draw calls and 2.8 to 3.1 M triangles at park views, before v4 and #868 merged. So there is room for roughly 0.9 M triangles and 250 calls there, shared by everything new. Other views are not in those rows.
- #868 counts 2.3 M triangles for all 1,956 Vail buildings in the new look, all round the eye. One view shows fewer, but that alone could use most of the room, and shadows draw them again. The buildings are the ones to watch.
- V4 took no draw call or triangle limit of its own, and the total is what a player feels: measure with `perf-check`, before and after.

**No limit exists** for the near rider, a lift tower, chair, station, building, sign, gate or rail, nor for texture memory per piece. Do not invent one: put the count beside the piece's old count in the PR, and hold the whole frame to the table above.
