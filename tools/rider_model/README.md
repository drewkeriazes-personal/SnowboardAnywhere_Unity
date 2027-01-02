# Rider model (Blender, headless)

Builds the modelled rider (Settings > Rider model, Rider v4) and its texture set, and renders it for review. Everything is
made here in code: no downloaded mesh, texture or photo. A later model replaces this one; the earlier rounds (v1 to v3)
are in git up to commit e427ba9d.

```
blender --background --factory-startup --python tools/rider_model/build_rider.py [-- --quick] [--drape cache.npz]
blender --background --factory-startup --python tools/rider_model/render_rider.py [-- --only name,name --tag r1- --size 640 --wear Rider_Balaclava --face #2080c0]
```

`build_gear.py` builds the strapless boots, their bindings and the mini board's own (`gear_shapes.py`), with the boards from
[`../gear_art`](../gear_art/README.md), into `Resources/Gear/RiderGear.fbx`; `--boards` makes only the boards again (a second),
`--ski` only the ski boots (`ski_boot.py`, about two minutes), `--crowd` only the crowd's light binding (seconds).
After a full build put its texels a metre in `RiderRigGear.GearTiles`, and the ski boots' in `SkiBootTiles`. `render_gear.py` renders them.

The gear room's people ride on this body with heads of their own, which [`../local_model`](../local_model/README.md) builds
(`build_heads.py`) from the helmet, goggles, neck tube, atlas and bake here: after a change to those, build the heads again.

| Step | Where |
| --- | --- |
| The jacket and pants are cut as flat panels in an arms-out pose, dropped on a manikin by Blender's cloth solver and moved into a soft riding pose, so the folds are real ones; skinned back to the bind pose | `cloth_cut.py`, `drape.py`, `poses.py` |
| The hard and padded pieces (helmet, goggles, gloves, boots, hood, face) as signed distance fields | `kit_shapes.py`, `binding.py`, `sdf.py` |
| The drapes made fit to stand in: crumples run together, each pant leg on its own side, the jacket's hem hung on the laps' bones and stood off the pants | `cloth_cut.py` (`calmed`, `stood_legs`, `calmed_hem`), `hem.py` |
| Each piece's paint and relief (seams, stitching, zips, ripstop, mesh), a function of the place on its pattern | `kit_paint.py` |
| A fine mesh per piece, the light one the game draws, and LOD1's | `kit_pieces.py` |
| The atlas: charts, packing, and the fine mesh and the paint baked onto the light one | `kit_atlas.py`, `kit_bake.py` |
| The bones, the vertex colours, the shape keys, the FBX | `build_rider.py`, `rider_parts.py`, `grip.py` |
| The joints spread over a few bones and the bones the hem lies on the thighs by, as the game builds them (previews and the check only) | `spread.py`, `tumble.py` (the ragdoll's falls) |
| The collar bones, turned by the arms as the game turns them (`RiderRigShoulders.cs`: change both) | `shoulder.py` |
| The check that he keeps his volume in every pose: `blender --background <Rider_v4.blend> --python volume.py`, exit 1 when a ring of cloth flattens; `--no-spread` shows what it catches. It also holds the legs: the thigh over the knee, no cap on a bent knee, no corner at the hips, slack at the knee and seat, the hem over the pants, not crumpled and not open to look through him, and the boot, pant leg and binding clear of each other at every lean a boot allows | `volume.py`, `legs.py` |

It writes `Rider_v4.fbx` and `RiderKit_{Color,Normal,Mask,Detail}.png` to `unity/Assets/Game/Rider/Model/` and the `.blend`
to its `Source~/`, which Unity skips. `--quick` is coarser and writes no FBX; `--drape` keeps the simulated cloth between
runs. The jacket's cloth is kept in `jacket_drape.npz`, so a change to the pants does not lay all its folds anew: delete the
file to drape the jacket again. After a build, put its `detail_tiles` in `Resources/RiderKit.mat` (the `_DetailAlbedoMap` tiling). What each map holds
is in `docs/dev/rider.md` > The modelled rider. `render_rider.py --presets <Settings.cs>` renders every preset outfit; `--wear`
puts variants on in every picture, `--face` tints the balaclava
and `--lens` the goggles.

Renders and references stay local, out of git: `docs/compare/rider-v4/` (gitignored) and Drew's copy at
`C:\Users\Drew\Projects\SA_Unity\rider-model-renders\`.

The goggles' proportions (`kit_shapes.GOG_EDGE`) are what six current models have in common, measured off their makers'
product photos; no outline is a copy of one. The jacket is draped on a rider in a crouch with the arms out, so
`cloth_cut.stood_up` rounds its shoulders and flattens its front for one who stands.

References: Drew's photos and two turnaround videos of paid Sketchfab assets (look only, never copied, traced or
imported), board and binding pictures (look only), and "Snowboarder Onirix" (https://skfb.ly/oYyrt) by onirix, licensed
under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/), used for comparison renders only:
none of its geometry is in this model.

Shape keys (`RiderRig.FinishPose` drives them each frame):

| Key | On | Value |
| --- | --- | --- |
| Grip_L, Grip_R | Rider_Gloves, Rider_Mitts | how far the hand is on something it holds (`RiderRig.HandOpen`): the fist opened to a hook round a board's edge (`grip.py`) |
