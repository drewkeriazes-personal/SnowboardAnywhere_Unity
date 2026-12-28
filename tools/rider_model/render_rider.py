"""
Pictures of the modelled rider for review into docs/compare/rider-v4/ (out of git): the head, the hands and feet close,
the riding poses on a stand-in board, the chase camera's view, and the rider in every outfit preset.

    blender --background --factory-startup --python tools/rider_model/render_rider.py -- [--only name,name] [--tag r1-]
        [--size 700] [--presets path/to/Settings.cs]
        [--blend another/Rider_v4.blend]

EEVEE, lit as the game is (a sun, the sky's light off the snow), the materials read from the same textures and combined as
Resources/RiderKit.hlsl does. While the game runs it takes the processor instead (pick_engine).
"""
import math
import os
import re
import subprocess
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import binding as B  # noqa: E402
import grip  # noqa: E402
import poses  # noqa: E402
import rider_parts as R  # noqa: E402
import spread  # noqa: E402
import stand_in  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
MODEL = os.path.join(REPO, "unity", "Assets", "Game", "Rider", "Model")
BLEND = os.path.join(MODEL, "Source~", "Rider_v4.blend")
OUT = os.path.join(REPO, "docs", "compare", "rider-v4")
SETTINGS = os.path.join(REPO, "unity", "Assets", "Game", "UI", "Settings", "Settings.cs")
SHOTS = {  # pose, on the board, lean, camera, target, lens (or -fov y), (w, h)
    "head": ("relaxed", False, 0, (0.55, -0.95, 1.70), (0, 0, 1.655), 85, (1, 1)),
    "face": ("relaxed", False, 0, (0.10, -0.80, 1.62), (0, -.05, 1.645), 110, (1, 1)),
    "head_side": ("relaxed", False, 0, (1.1, -0.10, 1.72), (0, 0.02, 1.655), 85, (1, 1)),
    "head_back": ("relaxed", False, 0, (-0.55, 1.05, 1.78), (0, 0.02, 1.63), 80, (1, 1)),
    "nose": ("relaxed", False, 0, (0.12, -0.55, 1.44), (0, -.08, 1.675), 120, (1, 1)),
    "head_above": ("relaxed", False, 0, (-0.50, 1.00, 2.10), (0, 0.02, 1.60), 80, (1, 1)),
    "head_turned": ("headTurned", False, 0, (0.55, -0.95, 1.70), (0, 0, 1.655), 85, (1, 1)),
    "head_up": ("headUp", False, 0, (1.1, -0.10, 1.72), (0, 0.02, 1.655), 85, (1, 1)),
    "head_tucked": ("headTucked", False, 0, (1.1, -0.10, 1.72), (0, 0.02, 1.655), 85, (1, 1)),
    "beanie": ("relaxed", False, 0, (0.55, -0.95, 1.70), (0, 0, 1.655), 85, (1, 1)),
    "front": ("relaxed", False, 0, (0.0, -4.6, 1.2), (0, 0, 0.90), 80, (.7, 1)),
    "three_quarter": ("relaxed", False, 0, (2.9, -3.6, 1.4), (0, 0, 0.90), 80, (.7, 1)),
    "back": ("relaxed", False, 0, (-1.6, 4.3, 1.5), (0, 0, 0.90), 80, (.7, 1)),
    "side": ("relaxed", False, 0, (4.6, 0, 1.2), (0, 0, 0.90), 80, (.7, 1)),
    "chest": ("relaxed", False, 0, (0.7, -1.7, 1.45), (0, 0, 1.26), 70, (1, 1)),
    "leg": ("relaxed", False, 0, (1.75, -0.9, 0.75), (0.08, 0, 0.55), 70, (1, 1)),
    "hands": ("relaxed", False, 0, (0.75, -0.75, 0.98), (0.21, -0.02, 0.90), 80, (1, 1)),
    "hand_front": ("relaxed", False, 0, (0.10, -0.95, 0.90), (0.21, -0.02, 0.90), 80, (1, 1)),
    "mitts": ("relaxed", False, 0, (0.75, -0.75, 0.98), (0.21, -0.02, 0.90), 80, (1, 1)),
    "boot": ("relaxed", False, 0, (0.75, -0.95, 0.42), (0.10, -0.03, 0.10), 75, (1, 1)),
    "binding": ("neutral", True, 0, (-0.95, -0.95, 0.60), (0, -0.27, 0.13), 70, (1, 1)),
    "binding_back": ("neutral", True, 0, (0.95, -0.85, 0.60), (0, -0.27, 0.16), 70, (1, 1)),
    "riding": ("neutral", True, 0, (-4.2, -2.4, 1.5), (0, 0, 0.78), 70, (1, 1)),
    "riding_back": ("neutral", True, 0, (4.0, 2.2, 1.6), (0, 0, 0.78), 70, (1, 1)),
    "crouch": ("squat", True, 0, (-3.4, -2.6, 1.3), (0, 0, 0.62), 70, (1, 1)),
    "carve": ("carveToeDeep", True, 40, (-4.2, -1.9, 1.5), (-.3, 0, 0.50), 70, (1, 1)),
    "grab": ("tuckGrab", True, 0, (-2.2, -2.9, 0.9), (0, 0, 0.62), 60, (1, 1)),
    "arms_out": ("armsOut", False, 0, (0.9, -3.2, 1.5), (0, 0, 1.2), 60, (1.3, 1)),
    "arms_up": ("armsUpHigh", False, 0, (1.2, -3.4, 1.4), (0, 0, 1.45), 60, (.8, 1)),
    "carry": ("carry", False, 0, (0.36, -1.83, 1.4), (-.26, -.10, 1.0), -40, (1, 1)),  # the gear room's own view
    "carry_out": ("carry", False, 0, (-2.6, -.9, 1.3), (-.2, 0, 1.0), 70, (1, 1)),
    "carry_back": ("carry", False, 0, (-1.3, 2.4, 1.4), (-.2, 0, 1.0), 70, (1, 1)),
    "grip_out": ("carry", False, 0, (-1.0, -.45, .98), (-.28, -.03, .93), 90, (1, 1)),
    "grip_under": ("carry", False, 0, (.35, -.85, .62), (-.28, -.03, .93), 90, (1, 1)),
    "grip_above": ("carry", False, 0, (.1, -1.3, 1.35), (-.27, -.03, 1.05), 85, (1, 1)),
    "carry_shoulder": ("carryShoulder", False, 0, (-1.5, -2.2, 1.5), (-.2, -.1, 1.3), 70, (1, 1)),
    "grip_shoulder": ("carryShoulder", False, 0, (.45, -1.2, 1.5), (-.2, -.38, 1.45), 80, (1, 1)),
    "carry_crawl": ("carryCrawl", False, 0, (-2.6, -1.4, 1.1), (-.1, -.2, .7), 60, (1, 1)),
    "crawl_hand": ("carryCrawl", False, 0, (1.3, -1.6, .9), (.2, -.4, .45), 70, (1, 1)),
    "carry_skis": ("carrySkis", False, 0, (-1.5, -2.2, 1.5), (-.2, -.1, 1.3), 70, (1, 1)),
    "ski_tuck": ("skiTuck", False, 0, (-2.2, -2.2, 1.2), (0, -.1, 0.75), 60, (1, 1)),
    "hand_drag": ("handDrag", True, 62, (-3.0, -1.6, 1.3), (-.6, 0, 0.35), 60, (1, 1)),
    "hands_back": ("handsBack", True, 0, (2.6, 1.6, 1.6), (0, 0, 1.0), 60, (1, 1)),
    "arms_tuck": ("tuck", True, 0, (-2.6, -1.8, 1.4), (0, 0, 0.85), 60, (1, 1)),
    "arms_grab": ("grab", True, 0, (-2.6, -1.8, 1.2), (0, 0, 0.75), 60, (1, 1)),
    "land": ("land", True, 0, (-2.6, -1.8, 1.2), (0, 0, 0.7), 60, (1, 1)),
    "press_tail": ("pressTail", True, 0, (-3.2, -1.2, 1.4), (0, 0, 1.0), 60, (1, 1)),
    "press_nose": ("pressNose", True, 0, (-3.2, 1.2, 1.4), (0, 0, 1.0), 60, (1, 1)),
    "windmill": ("windmill", True, 0, (-3.2, -1.2, 1.4), (0, 0, 1.0), 60, (1, 1)),
    "arms_up_close": ("armsUpHigh", False, 0, (.9, -2.3, 1.5), (0, 0, 1.55), 60, (1, 1)),
    "arms_out_back": ("armsOut", False, 0, (-1.3, 3.0, 2.3), (0, 0, 1.4), 80, (1, 1)),
    "press_back": ("pressTail", True, 0, (0, 3.2, 2.5), (0, 0, 1.25), 75, (1, 1)),
    "hands_back_behind": ("handsBack", True, 0, (0, 3.2, 2.3), (0, 0, 1.15), 80, (1, 1)),
    "press_close": ("pressTail", True, 0, (-1.9, -1.1, 1.5), (0, 0, 1.25), 55, (1, 1)),
    "windmill_close": ("windmill", True, 0, (-1.9, -1.3, 1.6), (0, 0, 1.3), 50, (1, 1)),
    "windmill_back": ("windmillBack", True, 0, (3.0, 1.8, 1.4), (0, 0, 1.0), 60, (1, 1)),
    "squat_knees": ("squat", True, 0, (-1.7, -1.5, 0.75), (-.1, 0, 0.38), 60, (1, 1)),
    "carve_knees": ("carveToeDeep", True, 40, (-1.9, -1.9, 0.9), (-.35, 0, 0.42), 60, (1, 1)),
    "carve_heel": ("carveHeelDeep", True, -40, (-3.0, -1.6, 1.2), (.2, 0, 0.55), 60, (1, 1)),
    "squat_back": ("squat", True, 0, (2.6, 2.0, 0.8), (0, 0, 0.55), 60, (1, 1)),
    "chase_stand": ("relaxed", False, 0, (0, 3.6, 2.2), (0, 0, 1.0), 60, (1, 1)),
    "chase_side": ("neutral", True, 0, (-3.4, 3.4, 1.9), (0, 0, 0.9), 60, (1, 1)),
    "chase": ("neutral", True, 0, (0, 4.6, 2.1), (0, 0, 0.6), -70, (1.6, 1)),
    "chase_carve": ("carveToeDeep", True, 25, (0, 4.6, 2.1), (0, 0, 0.6), -70, (1.6, 1)),
    "lod1": ("neutral", True, 0, (-4.2, -2.4, 1.5), (0, 0, 0.78), 70, (1, 1)),
}
SHOW = {"beanie": {"Rider_Beanie"}, "mitts": {"Rider_Mitts"}, "lod1": {"Rider_LOD1"}}
SKY, SKY_LIGHT = (0.42, 0.52, 0.70), 0.85


def pick_engine(scene):
    """EEVEE, or while the game runs Cycles on half the processor, so a ride keeps the graphics card to itself"""
    riding = b"snowboardanywhere.exe" in subprocess.run(["tasklist"], capture_output=True).stdout.lower()
    scene.render.engine = "CYCLES" if riding else "BLENDER_EEVEE"
    if riding:
        scene.cycles.device, scene.cycles.samples, scene.cycles.use_denoising = "CPU", 32, True
        scene.render.threads_mode, scene.render.threads = "FIXED", max(1, os.cpu_count() // 2)


def linear(hexa):
    c = [int(hexa.lstrip("#")[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]


def presets(path):
    """[(name, {part: '#rrggbb'})] out of the game's own list"""
    text = open(path, encoding="utf8").read()
    text = text[text.index("OUTFIT_PRESETS"):]
    text = text[:text.index("};")]
    out = []
    for row in re.findall(r'^.*#[0-9a-fA-F]{6}.*$', text, re.M):
        words = re.findall(r'"([^"]*)"', row)
        hexes = [w for w in words if re.fullmatch(r"#[0-9a-fA-F]{6}", w)]
        name = next(w for w in words if not w.startswith("#"))
        out.append((name, dict(zip(("jacket", "pants", "helmet", "board", "gloves"), hexes))))
    return out


# ---------------------------------------------------------------- materials

class Nodes:
    def __init__(self, m):
        self.t = m.node_tree
        self.bsdf = next(n for n in self.t.nodes if n.type == "BSDF_PRINCIPLED")

    def new(self, kind, *inputs, **props):
        n = self.t.nodes.new(kind)
        for k, x in props.items():
            setattr(n, k, x)
        for i, x in enumerate(inputs):
            if isinstance(x, bpy.types.NodeSocket):
                self.t.links.new(x, n.inputs[i])
            elif x is not None:
                n.inputs[i].default_value = x
        return n

    def math(self, op, *a, clamp=False):
        return self.new("ShaderNodeMath", *a, operation=op, use_clamp=clamp).outputs[0]

    def mix(self, k, a, b, mode="MIX"):
        n = self.new("ShaderNodeMix", data_type="RGBA", blend_type=mode)
        for i, x in ((0, k), (6, a), (7, b)):
            if isinstance(x, bpy.types.NodeSocket):
                self.t.links.new(x, n.inputs[i])
            else:
                n.inputs[i].default_value = x
        return n.outputs[2]

    def picture(self, name, srgb=False, tiles=1.0, kit="RiderKit"):
        uv = self.new("ShaderNodeUVMap", uv_map="UVMap").outputs[0]
        if tiles != 1:
            uv = self.new("ShaderNodeVectorMath", uv, (tiles, tiles, 1), operation="MULTIPLY").outputs[0]
        im = bpy.data.images.load(os.path.join(MODEL, f"{kit}_{name}.png"), check_existing=True)
        im.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
        im.alpha_mode = "CHANNEL_PACKED"
        t = self.new("ShaderNodeTexImage", uv, image=im)
        s = self.new("ShaderNodeSeparateColor", t.outputs[0])
        return t, (*s.outputs[:3], t.outputs[1])


def dress(material, tiles, kit="RiderKit"):
    """the look of the texture set `kit` on one slot's material; returns the (outfit colour, accent colour) inputs"""
    n = Nodes(material)
    colour, (_, _, _, tint) = n.picture("Color", True, kit=kit)
    _, (occ, smooth, cloth, accent) = n.picture("Mask", kit=kit)
    _, (nx, ny, _, _) = n.picture("Normal", kit=kit)
    _, (wx, wy, gx, gy) = n.picture("Detail", tiles=tiles)
    own = n.new("ShaderNodeRGB")
    trim = n.new("ShaderNodeRGB")
    dye = n.mix(tint, (0, 0, 0, 1), n.mix(accent, own.outputs[0], trim.outputs[0]))
    base = n.mix(1.0, colour.outputs[0], dye, "ADD")
    grey = n.new("ShaderNodeCombineColor", *[n.math("MULTIPLY_ADD", occ, .75, .25)] * 3).outputs[0]
    n.t.links.new(n.mix(1.0, base, grey, "MULTIPLY"), n.bsdf.inputs["Base Color"])
    signed = n.math("MULTIPLY_ADD", cloth, 2, -1)
    weave, grain = n.math("MAXIMUM", signed, 0), n.math("MAXIMUM", n.math("MULTIPLY", signed, -1), 0)
    out = []
    for m, w, g in ((nx, wx, gx), (ny, wy, gy)):
        d = n.math("ADD", n.math("MULTIPLY", n.math("SUBTRACT", w, .5), weave), n.math("MULTIPLY", n.math("SUBTRACT", g, .5), grain))
        out.append(n.math("ADD", m, n.math("MULTIPLY", d, .8)))
    v = n.new("ShaderNodeCombineColor", *out, 1.0).outputs[0]
    z = n.math("SQRT", n.math("MAXIMUM", n.math("SUBTRACT", 1,
                                                n.math("ADD",
                                                       *[n.math("POWER", n.math("ABSOLUTE", n.math("MULTIPLY_ADD", o, 2, -1)),
                                                                2) for o in out])), .01))
    n.t.links.new(n.math("MULTIPLY_ADD", z, .5, .5), v.node.inputs[2])
    bend = n.new("ShaderNodeNormalMap", uv_map="UVMap")
    n.t.links.new(v, bend.inputs["Color"])
    n.t.links.new(bend.outputs[0], n.bsdf.inputs["Normal"])
    n.t.links.new(n.math("SUBTRACT", 1, smooth), n.bsdf.inputs["Roughness"])
    return own.outputs[0], trim.outputs[0]


def outfit(slots, o):
    squeeze = lambda c: [min(max(x, .022), .80) for x in c]
    part = {"Jacket": o["jacket"], "Pants": o["pants"], "Helmet": o["helmet"], "Gloves": o["gloves"]}
    for s, (own, trim) in slots.items():
        c = part.get(s)
        if c is None and s == "BindingHighback":
            c = o["helmet"]
        rgb = squeeze(linear(c)) if c else linear("%06x" % R.COLOURS.get(s, 0x808080))
        own.default_value = (*rgb, 1)
        trim.default_value = (*squeeze(linear(o["gloves"])), 1)


def flat_material(name, rgb, rough=0.6, metal=0.0):
    m = bpy.data.materials.new(name)
    b = Nodes(m).bsdf
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value, b.inputs["Metallic"].default_value = rough, metal
    return m


# ---------------------------------------------------------------- the set

def stage(scene, coll):
    scene.eevee.taa_render_samples = 48
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.render.image_settings.file_format = "PNG"
    w = scene.world or bpy.data.worlds.new("World")
    scene.world = w
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value, bg.inputs["Strength"].default_value = (*SKY, 1), SKY_LIGHT
    me = bpy.data.meshes.new("snow")
    me.from_pydata([(-60, -60, 0), (60, -60, 0), (60, 60, 0), (-60, 60, 0)], [], [(0, 1, 2, 3)])
    me.materials.append(flat_material("snow", (0.85, 0.87, 0.9), 0.85))
    snow = bpy.data.objects.new("snow", me)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.data.angle = 4.6, math.radians(1.0)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    for o in (snow, sun, cam):
        coll.objects.link(o)
    scene.camera = cam
    return snow, sun


def place(rig, board, lean_deg):
    """the rider and board together, leaned about the toe edge (Blender -x, the chest side) as the game's lean group"""
    m = poses.lean_about_toe_edge(lean_deg)
    rig.matrix_world = m
    board.matrix_world = m


def shoot(scene, rig, board, snow, sun, name, path, size, wear=frozenset()):
    pose, on, lean, pos, target, lens, (w, h) = SHOTS[name]
    show = SHOW.get(name, set()) | wear
    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == rig and o.name != "Body"]
    for o in meshes:
        o.hide_render = o.name not in show if "Rider_LOD1" in show else (
            (o.name in R.VARIANTS or o.name == "Rider_LOD1") and o.name not in show) or o.name in {R.VARIANTS.get(s) for s in show}
        o.hide_set(False)
    on_board = poses.apply(rig, pose, lean)
    spread.pose(rig)
    carried = pose in poses.GEAR
    grip.drive(meshes, float(carried))
    place(rig, board, lean)
    if carried:
        board.matrix_world = poses.carried(pose)
    for o in [board, *board.children]:
        o.hide_render = not (on or carried and pose != "carrySkis")
    snow.location.z = 0.0 if on_board else R.SOLE_Z
    cam = scene.camera
    cam.location = Vector(pos)
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    cam.data.sensor_fit = "VERTICAL" if lens < 0 else "AUTO"
    if lens < 0:
        cam.data.angle_y = math.radians(-lens)
    else:
        cam.data.lens = lens
    away = Vector(target) - Vector(pos)
    # the sun over the camera's left shoulder, 38 degrees up, wherever the camera is
    turn = math.atan2(away.y, away.x) - math.radians(52)
    sun.rotation_euler = Vector((math.cos(turn) * .79, math.sin(turn) * .79, -.62)).to_track_quat("-Z", "Y").to_euler()
    scene.render.resolution_x, scene.render.resolution_y = int(size * w), int(size * h)
    scene.render.filepath = path
    pick_engine(scene)
    bpy.ops.render.render(write_still=True)
    print("rendered", path, flush=True)


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    arg = lambda k, d: args[args.index(k) + 1] if k in args else d
    only, tag, size = arg("--only", None), arg("--tag", ""), int(arg("--size", "700"))
    bpy.ops.wm.open_mainfile(filepath=arg("--blend", BLEND))
    scene = bpy.context.scene
    coll = bpy.data.collections.new("RenderOnly")
    scene.collection.children.link(coll)
    snow, sun = stage(scene, coll)
    rig = bpy.data.objects["Rider"]
    spread.build(rig, [o for o in bpy.data.objects if o.type == "MESH" and o.parent == rig and o.name != "Body"])
    slots = {s: dress(bpy.data.materials[s], scene["detail_tiles"]) for s in R.SLOTS + B.SLOTS}
    board = stand_in.board(coll, flat_material)
    os.makedirs(OUT, exist_ok=True)
    looks = presets(arg("--presets", SETTINGS))
    want = only.split(",") if only else list(SHOTS)
    wear = frozenset(w for w in arg("--wear", "").split(",") if w)  # variants on for every picture: Rider_Balaclava,Rider_Beanie
    for slot, k in (("Skin", "--face"), ("Goggles", "--lens")):  # what the balaclava and the lens are tinted
        R.COLOURS[slot] = int(arg(k, "%06x" % R.COLOURS[slot]).lstrip("#"), 16)
    for name in want:
        if name == "presets":
            for i, (_, o) in enumerate(looks):
                outfit(slots, o)
                for view in ("three_quarter", "back"):
                    shoot(scene, rig, board, snow, sun, view, os.path.join(OUT, f"{tag}preset_{i}_{view}.png"), size)
            continue
        outfit(slots, looks[int(arg("--look", "0"))][1])
        shoot(scene, rig, board, snow, sun, name, os.path.join(OUT, f"{tag}{name}.png"), size, wear)


if __name__ == "__main__":
    main()
