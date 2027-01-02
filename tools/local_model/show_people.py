"""
Pictures of the three people on the modelled rider's body, in his poses and his light (tools/rider_model/render_rider.py):

    blender --background --factory-startup --python tools/local_model/show_people.py -- <Person> --heads <dir> --out <dir>
        [--only head,face,...] [--size 700]

`--heads` is where build_heads.py --out left his .blend and maps. The shots are render_rider's SHOTS, and a few of his own.
"""
import os
import shutil
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "rider_model"))
import binding as B  # noqa: E402
import render_rider as V  # noqa: E402
import rider_parts as R  # noqa: E402
import spread  # noqa: E402
import stand_in  # noqa: E402

# RiderPeople.cs has the same colours, lenses and second tones
WEAR = {
    "Local": dict(jacket="#176ca2", pants="#806c4f", helmet="#aac84b", gloves="#16181c", lens="ffd23f"),
    "Friend": dict(jacket="#2b2d31", pants="#bf6129", helmet="#3f4246", gloves="#141518", lens="ff8a00"),
    "Mate": dict(jacket="#1a4a2b", pants="#15171b", helmet="#0f1012", gloves="#8a5f33", lens="2f7bff"),
}
SHOTS = {
    "near": ("relaxed", False, 0, (0, -2.0, 1.62), (0, 0, 1.45), 60, (1, 1)),
    "nape": ("relaxed", False, 0, (0, 1.1, 1.74), (0, 0.02, 1.66), 85, (1, 1)),
}


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    arg = lambda k, d=None: args[args.index(k) + 1] if k in args else d
    name, heads, out = args[0], arg("--heads"), arg("--out")
    V.SHOTS.update(SHOTS)
    bpy.ops.wm.open_mainfile(filepath=V.BLEND)
    scene, rig = bpy.context.scene, bpy.data.objects["Rider"]
    for o in ("Rider_Skin", "Rider_Helmet", "Rider_Goggles", "Rider_LOD1"):
        bpy.data.objects.remove(bpy.data.objects[o])
    with bpy.data.libraries.load(os.path.join(heads, f"Rider_{name}.blend")) as (src, dst):
        dst.objects = ["Head"]
    head = dst.objects[0]
    scene.collection.objects.link(head)
    head.parent = rig
    next(m for m in head.modifiers if m.type == "ARMATURE").object = rig
    coll = bpy.data.collections.new("RenderOnly")
    scene.collection.children.link(coll)
    snow, sun = V.stage(scene, coll)
    spread.build(rig, [o for o in bpy.data.objects if o.type == "MESH" and o.parent == rig and o.name != "Body"])
    slots = {s: V.dress(bpy.data.materials[s], scene["detail_tiles"]) for s in R.SLOTS + B.SLOTS if s in bpy.data.materials}
    shutil.copy(os.path.join(V.MODEL, "RiderKit_Detail.png"), heads)  # every set shares it
    V.MODEL = heads
    for m in [s.material for s in head.material_slots]:
        slots[m.name] = V.dress(m, 20, f"RiderHead_{name}")
    wear = WEAR[name]
    R.COLOURS["Goggles"] = int(wear["lens"], 16)
    V.outfit(slots, wear)
    for m in head.material_slots:
        V.outfit({m.name.split(".")[0]: slots[m.name]}, wear)
    board = stand_in.board(coll, V.flat_material)
    os.makedirs(out, exist_ok=True)
    for shot in arg("--only", "face,head,head_side,nape,near").split(","):
        V.shoot(scene, rig, board, snow, sun, shot, os.path.join(out, f"{name}_{shot}.png"), int(arg("--size", "700")))


if __name__ == "__main__":
    main()
