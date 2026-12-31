"""
Pictures of the gear room's own boards, boots and bindings for review, into docs/compare/gear/ (out of git).

    blender --background --factory-startup --python tools/rider_model/render_gear.py -- [--only name,name] [--size 900] [--out folder]
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "gear_art")]
import kit_pieces as P  # noqa: E402
import render_rider as RR  # noqa: E402
import rider_parts as R  # noqa: E402



def dressed(material, kit, own=(0, 0, 0), accent=(.8, .8, .8)):
    for socket, c in zip(RR.dress(material, 50, "../Resources/Gear/" + kit), (own, accent)):
        socket.default_value = (*c, 1)


def board(scene, art, at=(0, 0, 0), turn=(0, 0, 0), binding=None):
    """a board and, on it, `binding` under each foot (RiderRig.Snowboard's places, riding regular)"""
    deck = put(f"Board_{art}", at, 0, scene)
    deck.rotation_euler = turn
    made = [deck]
    for z, turned in ((.28, -15), (-.30, 6)) if binding else ():
        b = put(binding, (0, -z, .025), math.radians(turned), scene)
        b.parent = deck
        made.append(b)
    return made


def put(name, at, turn=0.0, scene=None):
    ob = bpy.data.objects.new(name, bpy.data.meshes[name])
    ob.location, ob.rotation_euler = at, (0, 0, turn)
    scene.collection.objects.link(ob)
    return ob


def aim(scene, sun, at, target, lens, size, path):
    cam = scene.camera
    cam.location = at
    cam.rotation_euler = (Vector(target) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    away = Vector(target) - Vector(at)
    turn = math.atan2(away.y, away.x) - math.radians(52)
    sun.rotation_euler = Vector((math.cos(turn) * .79, math.sin(turn) * .79, -.62)).to_track_quat("-Z", "Y").to_euler()
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


PAIRS = {"boots": "Boot", "minis": "MiniBoot", "ski": "SkiBoot", "ski far": "SkiBoot_far"}
SHOTS = {  # (camera, target, lens), what is there
    "boot_out": ((.75, -.75, .42), (0, -.03, .12), 85, ("boots",)),
    "boot_in": ((-.85, -.55, .35), (0, -.03, .12), 85, ("boots",)),
    "boot_back": ((.45, .95, .45), (0, 0, .12), 85, ("boots",)),
    "boot_over": ((.35, -.55, .85), (0, -.03, .12), 85, ("boots",)),
    "step_in": ((.75, -.55, .60), (0, 0, .09), 80, ("StepIn",)),
    "step_in_toe": ((-.80, -.45, .50), (0, 0, .09), 80, ("StepIn",)),
    "ski_out": ((.75, -.75, .42), (0, -.05, .13), 85, ("ski",)),
    "ski_side": ((1.1, -.06, .20), (0, -.06, .14), 85, ("ski",)),
    "ski_in": ((-.85, -.55, .35), (0, -.05, .13), 85, ("ski",)),
    "ski_back": ((.45, .95, .45), (0, 0, .13), 85, ("ski",)),
    "ski_over": ((.35, -.55, .85), (0, -.05, .13), 85, ("ski",)),
    "ski_far": ((.75, -.75, .42), (0, -.05, .13), 85, ("ski far",)),
    "mini_boot": ((.65, -.65, .32), (0, 0, .07), 100, ("minis",)),
    "mini_binding": ((-.60, -.45, .42), (0, 0, .06), 90, ("MiniBinding",)),
    "mini_binding_back": ((.60, -.35, .42), (0, 0, .06), 90, ("MiniBinding",)),
}


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    arg = lambda k, d: args[args.index(k) + 1] if k in args else d
    out, size = arg("--out", os.path.join(RR.REPO, "docs", "compare", "gear")), int(arg("--size", "900"))
    bpy.ops.wm.open_mainfile(filepath=os.path.join(RR.MODEL, "Source~", "RiderGear.blend"))
    scene = bpy.context.scene
    for o in list(scene.objects):
        bpy.data.objects.remove(o)
    dressed(bpy.data.materials["Gear"], "RiderGear")
    own, accent = ([float(x) for x in c.split(",")] for c in arg("--ski", ".022,.024,.03;.6,.06,.04").split(";"))
    dressed(bpy.data.materials["SkiBoot"], "SkiBoot", own, accent)
    snow, sun = RR.stage(scene, scene.collection)
    snow.location.z = 0
    RR.pick_engine(scene)
    for name in arg("--only", ",".join(SHOTS)).split(","):
        at, target, lens, what = SHOTS[name]
        made = []
        for w in what:
            if w in PAIRS:
                made += [put(f"{PAIRS[w]}_{side}", (x, 0, R.ANKLE_H), 0, scene) for side, x in (("L", .09), ("R", -.09))]
            else:
                made.append(put(w, (0, 0, .01), 0, scene))
        aim(scene, sun, at, target, lens, size, os.path.join(out, f"{name}.png"))
        for o in made:
            bpy.data.objects.remove(o)


if __name__ == "__main__":
    main()
