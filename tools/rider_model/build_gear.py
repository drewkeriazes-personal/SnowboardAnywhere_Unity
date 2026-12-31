"""
Builds the boards (../gear_art/outline.py), the strapless boots and their bindings (gear_shapes.py) and the ski boots
(ski_boot.py) into unity/Assets/Game/Rider/Resources/Gear/RiderGear.fbx, with the texture sets RiderGear_{Color,Normal,Mask}.png
and SkiBoot_* beside it; ../gear_art/draw.py draws the boards'.

    blender --background --factory-startup --python tools/rider_model/build_gear.py -- [--quick] [--boards] [--ski] [--crowd]

A boot's origin is its foot bone's, so the game hangs it there as it is; Boot_R is the left one's mirror image on the same
texels. `--quick` is a coarse look in under a minute; `--boards` makes only the boards again, `--ski` only the ski boots and
`--crowd` only the crowd's binding, and all three keep the rest from the saved .blend.
"""
import os
import sys
import time

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "gear_art")]
import binding as B  # noqa: E402
import gear_shapes as G  # noqa: E402
import kit_atlas  # noqa: E402
import kit_pieces as P  # noqa: E402
import outline  # noqa: E402
import ski_boot  # noqa: E402

RIDER = os.path.join(HERE, "..", "..", "unity", "Assets", "Game", "Rider")
OUT = os.path.join(RIDER, "Resources", "Gear")
BLEND = os.path.join(RIDER, "Model", "Source~", "RiderGear.blend")
ROWS, FAR_ROWS = 73, 21  # along a board: a press bends it between them
SIZE, SKI_SIZE = 2048, 1024
BOOT_BOX = (.02, -.24, -.045), (.18, .125, .305)
BED_BOX = (-.17, -.13, -.02), (.18, .13, .29)


def solid(name, shape, paint, tris, box, cell, density):
    return P.Piece(name, name, None, paint, tris, None, lambda: shape, *box, cell, density, static=True)


def pieces():
    return [solid("Boot", G.boot, G.paint_boot, 3000, BOOT_BOX, .0014, 1.25),
            solid("StepIn", G.step_in, G.paint_step_in, 2600, BED_BOX, .0015, .9),
            solid("MiniBoot", G.mini_boot, G.paint_mini_boot, 1600, ((.03, -.18, -.05), (.17, .10, .20)), .0011, 1.1),
            solid("MiniBinding", G.mini_binding, G.paint_mini_binding, 1600, ((-.13, -.10, -.02), (.13, .10, .19)), .0011, .9)]


def add(name, v, n, f, uv, sky, material="Gear"):
    """an object of its own in the file; `uv` is a corner's or a vertex's"""
    me = P.mesh_of(v, f)
    me.name = name
    me.materials.append(bpy.data.materials.get(material) or bpy.data.materials.new(material))
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", (uv if uv.ndim == 3 else uv[f]).ravel())
    me.shade_smooth()
    me.normals_split_custom_set_from_vertices(n.tolist())
    # the kit's shader reads the vertex colour's green as its light from the sky
    attr = me.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
    attr.data.foreach_set("color", np.stack([0 * sky, sky, 0 * sky, 0 * sky + 1], axis=1).ravel())
    me.color_attributes.active_color = attr
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def piece(name, made, origin, mirrored=False, material="Gear"):
    v, n, f, uv = made.lv - origin, made.ln, made.lf, made.uv
    if mirrored:
        flip = np.array([-1.0, 1, 1])
        v, n, f, uv = v * flip, n * flip, f[:, ::-1], uv[:, ::-1]
    return add(name, v, n, f, uv, made.sky, material)


def boards():
    outline.check()
    for art in outline.OUTLINES:
        for end, rows in (("", ROWS), ("_far", FAR_ROWS)):
            v, n, f, uv = outline.mesh(art, rows, fine=not end)
            turn = lambda a: np.stack([-a[:, 0], -a[:, 2], a[:, 1]], axis=1)  # the deck's frame in Unity to Blender's
            add(f"Board_{art}{end}", turn(v), turn(n), f, uv, np.ones(len(v)), f"Board_{art}")


def made_of(pieces, size, name, t0):
    """the pieces' light meshes, and the texture set `name` baked for them from their fine ones"""
    mades = []
    for p in pieces:
        made = P.solid(p, None)
        made.rest_normals(None)
        print(f"  {p.name}: {len(made.hf)} fine, {len(made.lf)} light ({time.time() - t0:.0f}s)", flush=True)
        mades.append(made)
    size = size // 2 if P.QUICK else size
    density, lining = kit_atlas.pack(mades, size)
    filled = kit_atlas.bake(mades, lining, size, OUT, over=1 if P.QUICK else 2, rays=24 if P.QUICK else 48, name=name)
    print(f"{name}: {density:.0f} texels a metre, {filled:.2f} filled")
    return mades


def boots(t0):
    boot, bed, small, small_bed = made_of(pieces(), SIZE, "RiderGear", t0)
    piece("Boot_L", boot, G.FOOT), piece("Boot_R", boot, G.FOOT, True), piece("StepIn", bed, 0)
    piece("MiniBoot_L", small, G.FOOT), piece("MiniBoot_R", small, G.FOOT, True), piece("MiniBinding", small_bed, 0)


def ski_boots(t0):
    near = solid("SkiBoot", ski_boot.boot, ski_boot.paint, 2600, ski_boot.BOX, .0013, 1)
    far = solid("SkiBoot_far", ski_boot.plain, ski_boot.paint, 200, ski_boot.BOX, .004, .4)
    for end, made in zip(("", "_far"), made_of([near, far], SKI_SIZE, "SkiBoot", t0)):
        for side in "LR":
            piece(f"SkiBoot{end}_{side}", made, G.FOOT, side == "R", "SkiBoot")


def crowd_binding():
    v, n, f = B.crowd()
    add("Binding_far", v, n, f, np.zeros((len(v), 2)), np.ones(len(v)))  # drawn in one colour


def main():
    t0 = time.time()
    P.QUICK = "--quick" in sys.argv
    parts = {"--boards": (boards, ("Board_",)), "--ski": (lambda: ski_boots(t0), ("SkiBoot",)),
             "--crowd": (crowd_binding, ("Binding_far",))}
    again = [k for k in parts if k in sys.argv]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if not again:
        boots(t0)
    for k in again or parts:
        parts[k][0]()
    if again:  # the rest as it was, last: the unwrap edits every object there is
        made = tuple(n for k in again for n in parts[k][1])
        with bpy.data.libraries.load(BLEND) as (kept, into):
            into.objects = [o for o in kept.objects if not o.startswith(made)]
        for o in into.objects:
            bpy.context.scene.collection.objects.link(o)
            for slot in o.material_slots:  # one of a name made above already comes in numbered
                slot.material = bpy.data.materials.get(slot.material.name.split(".")[0], slot.material)
        for lib in list(bpy.data.libraries):  # or the .blend could not be written over
            bpy.data.libraries.remove(lib)
    bpy.ops.object.select_all(action="SELECT")
    bpy.context.view_layer.objects.active = bpy.context.selected_objects[0]
    # as build_rider.py's export_fbx, so the same importer settings fit
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "RiderGear.fbx"), use_selection=True, object_types={"MESH"},
                             apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=False,
                             mesh_smooth_type="FACE", use_triangles=True, use_tspace=False, colors_type="LINEAR", bake_anim=False,
                             use_custom_props=False, path_mode="AUTO")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    print({o.name: len(o.data.polygons) for o in bpy.context.selected_objects}, f"{time.time() - t0:.0f}s")


main()
