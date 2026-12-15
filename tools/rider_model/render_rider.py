"""
Render the modelled rider for review into docs/compare/rider-model/: the rest views, the riding poses on a
stand-in board (render only, never exported), the chase view at the game's camera angle, a tucked grab in the air, the
deformation stress poses, and sheets that put Drew's reference photos beside the renders.

    blender --background --factory-startup --python tools/rider_model/render_rider.py [-- --only name,name]
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import correctives  # noqa: E402
import poses  # noqa: E402
import binding as B  # noqa: E402
import rider_parts as R  # noqa: E402
import stand_in  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
BLEND = os.path.join(REPO, "unity", "Assets", "Game", "Rider", "Model", "Source~", "Rider_v3.blend")
OUT = os.path.join(REPO, "docs", "compare", "rider-model")
REF = os.path.join(OUT, "reference")
SKY = (0.42, 0.56, 0.78)
DEEP_SKY = (0.06, 0.2, 0.55)


def setup_render(scene):
    scene.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            if any(d.type == kind for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == kind
                scene.cycles.device = "GPU"
                break
        except TypeError:
            continue
    scene.cycles.samples = 96
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"


def world(scene, colour):
    w = scene.world or bpy.data.worlds.new("World")
    scene.world = w
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (*colour, 1)
    bg.inputs["Strength"].default_value = 1.0


def flat_material(name, rgb, rough=0.6, metal=0.0):
    m = bpy.data.materials.new(name)
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    return m


def ground(coll):
    me = bpy.data.meshes.new("snow")
    s = 60
    me.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
    me.materials.append(flat_material("snow", (0.85, 0.87, 0.9), 0.85))
    ob = bpy.data.objects.new("snow", me)
    coll.objects.link(ob)
    return ob


def camera(scene, pos, target, lens=None, fov_y=None, res=(900, 1200)):
    cam = scene.camera
    cam.location = Vector(pos)
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    cam.data.sensor_fit = "VERTICAL" if fov_y else "AUTO"
    if fov_y:
        cam.data.angle_y = math.radians(fov_y)
    else:
        cam.data.lens = lens
    scene.render.resolution_x, scene.render.resolution_y = res


def place(rig, board, lean_deg=0.0, lift=0.0, extra=None):
    """the rider and board together, leaned about the toe edge (Blender -x, the chest side) as the game's lean group"""
    m = Matrix.Translation((-0.13, 0, lift)) @ Matrix.Rotation(math.radians(-lean_deg), 4, "Y") @ \
        Matrix.Translation((0.13, 0, 0))
    if extra is not None:
        m = Matrix.Translation((0, 0, lift)) @ extra @ Matrix.Translation((0, 0, -lift)) @ m
    rig.matrix_world = m
    board.matrix_world = m


SHOTS = {
    # name: (pose, board shown, lean, camera position, target, lens or None, fov_y or None, resolution, sky)
    "rest_front": ("relaxed", False, 0, (0, -5.2, 1.0), (0, 0, 0.9), 70, None, (900, 1200), SKY),
    "rest_side": ("relaxed", False, 0, (5.2, 0, 1.0), (0, 0, 0.9), 70, None, (900, 1200), SKY),
    "rest_back": ("relaxed", False, 0, (0, 5.2, 1.0), (0, 0, 0.9), 70, None, (900, 1200), SKY),
    "rest_three_quarter": ("relaxed", False, 0, (3.7, -3.7, 1.3), (0, 0, 0.9), 70, None, (900, 1200), SKY),
    "bind_pose_front": ("bind", False, 0, (0, -5.2, 1.0), (0, 0, 0.9), 70, None, (900, 1200), SKY),
    "riding_stance": ("neutral", True, 0, (-4.4, -2.2, 1.5), (0, 0, 0.75), 70, None, (1200, 1000), SKY),
    "riding_stance_side": ("neutral", True, 0, (-5.0, 0, 1.0), (0, 0, 0.75), 70, None, (1200, 1000), SKY),
    "carve_toe_deep": ("carveToeDeep", True, 40, (-4.6, -1.2, 1.6), (-0.3, 0, 0.45), 70, None, (1200, 1000), SKY),
    "carve_heel_deep": ("carveHeelDeep", True, -38, (2.2, -4.4, 1.3), (0.3, 0, 0.55), 70, None, (1200, 1000), SKY),
    "chase": ("carveToeDeep", True, 25, (0, 4.6, 2.1), (0, 0, 0.6), None, 70, (1280, 720), SKY),
    "chase_neutral": ("neutral", True, 0, (0, 4.6, 2.1), (0, 0, 0.6), None, 70, (1280, 720), SKY),
    "air_grab": ("tuckGrab", True, 0, (-2.0, -2.9, 0.5), (0, 0, 1.6), 50, None, (1200, 1000), DEEP_SKY),
    "air_grab_far": ("tuckGrab", True, 0, (-4.5, -6.5, 0.8), (0, 0, 1.6), 85, None, (1000, 1000), DEEP_SKY),
    # the gear screen's close-up (a turntable at head height), the variants, the low detail copy, a ski pole in the fist
    "head_closeup": ("relaxed", False, 0, (0.55, -0.85, 1.72), (0, 0, 1.66), 85, None, (900, 900), SKY),
    "goggles_front": ("relaxed", False, 0, (0, -0.95, 1.69), (0, 0, 1.67), 85, None, (900, 900), SKY),
    "goggles_side": ("relaxed", False, 0, (0.95, -0.12, 1.69), (0, -0.05, 1.67), 85, None, (900, 900), SKY),
    "riding_back": ("neutral", True, 0, (4.0, 1.6, 1.4), (0, 0, 0.75), 70, None, (1000, 1000), SKY),
    # the same angles as the turnaround reference (reference/turnaround f04, f01, f09): standing relaxed, and in the
    # game's riding pose on the board; then straight down from above (the map and high chase view)
    "turn_front": ("relaxed", False, 0, (-0.4, -4.6, 1.9), (0, 0, 0.85), 70, None, (640, 640), SKY),
    "turn_side": ("relaxed", False, 0, (-4.6, 1.2, 1.7), (0, 0, 0.85), 70, None, (640, 640), SKY),
    "turn_back": ("relaxed", False, 0, (0.4, 4.6, 1.9), (0, 0, 0.85), 70, None, (640, 640), SKY),
    "turn_game_front": ("neutral", True, 0, (-4.6, -0.4, 1.9), (0, 0, 0.85), 70, None, (640, 640), SKY),
    "turn_game_side": ("neutral", True, 0, (-1.2, -4.6, 1.7), (0, 0, 0.85), 70, None, (640, 640), SKY),
    "turn_game_back": ("neutral", True, 0, (4.6, 0.4, 1.9), (0, 0, 0.85), 70, None, (640, 640), SKY),
    "top_down": ("neutral", True, 0, (0.15, 0.25, 5.2), (0, 0, 0.5), 50, None, (640, 640), SKY),
    # the bindings with the boots in (the front foot's), and empty on the board
    "binding_side": ("neutral", True, 0, (0.05, -1.25, 0.22), (0, -0.28, 0.12), 60, None, (800, 700), SKY),
    "binding_front": ("neutral", True, 0, (-0.85, -0.45, 0.42), (0, -0.28, 0.1), 60, None, (800, 700), SKY),
    "binding_top": ("neutral", True, 0, (0.55, -0.42, 0.95), (0, -0.28, 0.06), 55, None, (800, 700), SKY),
    "binding_empty": ("neutral", True, 0, (-0.75, -0.95, 0.75), (0, -0.05, 0.08), 55, None, (1000, 700), SKY),
    "binding_empty_back": ("neutral", True, 0, (0.8, -0.75, 0.55), (0, -0.28, 0.12), 60, None, (800, 700), SKY),
    # the front binding on its own (no deck): as on the gear screen
    "binding_alone_side": ("neutral", True, 0, (0.05, -1.3, 0.16), (0, -0.28, 0.12), 70, None, (800, 700), SKY),
    "binding_alone_front": ("neutral", True, 0, (-1.05, -0.4, 0.3), (0, -0.28, 0.11), 70, None, (800, 700), SKY),
    "binding_alone_back": ("neutral", True, 0, (1.0, -0.1, 0.45), (0, -0.28, 0.12), 70, None, (800, 700), SKY),
    "binding_alone_top": ("neutral", True, 0, (0.02, -0.3, 1.25), (0, -0.28, 0.05), 50, None, (800, 700), SKY),
    "binding_alone_three_quarter": ("neutral", True, 0, (-0.6, -0.95, 0.6), (0, -0.28, 0.1), 60, None, (800, 700), SKY),
    "head_closeup_back": ("relaxed", False, 0, (-0.6, 0.85, 1.72), (0, 0, 1.62), 85, None, (900, 900), SKY),
    "variants_beanie_mitts": ("relaxed", False, 0, (3.7, -3.7, 1.3), (0, 0, 0.9), 70, None, (900, 1200), SKY),
    "lod1": ("relaxed", False, 0, (3.7, -3.7, 1.3), (0, 0, 0.9), 70, None, (900, 1200), SKY),
    "lod1_chase": ("carveToeDeep", True, 25, (0, 4.6, 2.1), (0, 0, 0.6), None, 70, (1280, 720), SKY),
    "pole_grip": ("relaxed", False, 0, (0.75, -0.55, 0.95), (0.21, 0, 0.84), 85, None, (900, 900), SKY),
}
# the shoulder checks, front and three-quarter: (pose, on the board, chest height); on the board the rider faces -x
SHOULDER_POSES = {"armsOut": (False, 1.3), "armsUpHigh": (False, 1.35), "armsCross": (False, 1.3),
                  "tuckGrab": (True, 0.75), "neutral": (True, 1.15)}
for _pose, (_board, _z) in SHOULDER_POSES.items():
    _f, _q = ((-2.6, 0, _z + 0.1), (-1.8, -1.8, _z + 0.3)) if _board else ((0, -2.6, _z + 0.1), (1.8, -1.8, _z + 0.3))
    SHOTS[f"shoulder_{_pose}_front"] = (_pose, _board, 0, _f, (0, 0, _z), 55, None, (640, 640), SKY)
    SHOTS[f"shoulder_{_pose}_tq"] = (_pose, _board, 0, _q, (0, 0, _z), 55, None, (640, 640), SKY)
# the meshes a shot shows in place of the default rider
SHOW = {"variants_beanie_mitts": {"Rider_Beanie": "Rider_Helmet", "Rider_Mitts": "Rider_Gloves"}}
LOD_SHOTS = {"lod1", "lod1_chase"}
ALONE_SHOTS = {n for n in SHOTS if n.startswith("binding_alone")}  # the bindings without the deck
EMPTY_SHOTS = {"binding_empty", "binding_empty_back"} | ALONE_SHOTS  # no rider
STRESS = ["squat", "tuck", "carveToeDeep", "carveHeelDeep", "armsUp", "air", "tuckGrab"]


def shade_occlusion():
    """the rider's materials darkened by vertex colour G (1 - occlusion), as the game's rider shader does"""
    for slot in R.SLOTS + B.SLOTS:
        m = bpy.data.materials[slot]
        nodes, links = m.node_tree.nodes, m.node_tree.links
        bsdf = _bsdf(slot)
        colour = tuple(bsdf.inputs["Base Color"].default_value)
        attr = nodes.new("ShaderNodeVertexColor")
        attr.layer_name = "Color"
        split = nodes.new("ShaderNodeSeparateColor")
        mix = nodes.new("ShaderNodeMix")
        mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
        mix.inputs["Factor"].default_value = 1.0
        _socket(mix.inputs, "A_Color").default_value = colour
        links.new(attr.outputs["Color"], split.inputs["Color"])
        links.new(split.outputs["Green"], _socket(mix.inputs, "B_Color"))
        links.new(_socket(mix.outputs, "Result_Color"), bsdf.inputs["Base Color"])


def _socket(sockets, identifier):
    """a Mix node has a float, a vector and a colour socket of each name: pick by identifier"""
    return next(s for s in sockets if s.identifier == identifier)


def _bsdf(material):
    return next(n for n in bpy.data.materials[material].node_tree.nodes if n.type == "BSDF_PRINCIPLED")


def _base(slot):
    """the colour input the slot's colour is set on (the multiply's A once shade_occlusion has run)"""
    mix = next(n for n in bpy.data.materials[slot].node_tree.nodes if n.type == "MIX")
    return _socket(mix.inputs, "A_Color")


def pose_rig(rig, name, lean=0.0):
    if name == "bind":
        poses.rest(rig)
        on_board = False
    else:
        on_board = poses.apply(rig, name, lean)
    correctives.drive(rig, rider_meshes(rig))
    return on_board


def rider_meshes(rig):
    return [o for o in bpy.data.objects if o.type == "MESH" and o.parent == rig and o.name != "Body"]


def show_meshes(rig, name):
    """the default rider, or a shot's variants in place of the pieces they replace, or the low detail copy alone"""
    swap = SHOW.get(name, {})
    for o in rider_meshes(rig):
        if name in EMPTY_SHOTS:
            o.hide_render = True
        elif name in LOD_SHOTS:
            o.hide_render = o.name != "Rider_LOD1"
        else:
            o.hide_render = o.name == "Rider_LOD1" or (o.name in R.VARIANTS and o.name not in swap) or o.name in swap.values()


def pole(coll, rig):
    """RiderRig.Pole on the left hand for the grip close-up: a 2.5 cm shaft from 3.5 cm under the wrist along the hand"""
    me = bpy.data.meshes.new("pole")
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=24, radius1=0.0125, radius2=0.0125, depth=1.15)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(flat_material("pole", (0.6, 0.1, 0.08), 0.4))
    ob = bpy.data.objects.new("pole", me)
    coll.objects.link(ob)
    bpy.context.view_layer.update()
    hand = rig.pose.bones["LeftHand"]
    along = (hand.tail - hand.head).normalized()
    centre = rig.matrix_world @ (hand.head + along * (0.035 + 0.575))
    ob.matrix_world = Matrix.Translation(centre) @ along.to_track_quat("Z", "Y").to_matrix().to_4x4()
    return ob


def shoot(scene, rig, board, snow, name, spec, path):
    pose, show_board, lean, pos, target, lens, fov, res, sky = spec
    show_meshes(rig, name)
    on_board = pose_rig(rig, pose, lean)
    air = name.startswith("air")
    extra = Matrix.Rotation(math.radians(35), 4, "X") @ Matrix.Rotation(math.radians(-25), 4, "Z") if air else None
    place(rig, board, lean, lift=1.3 if air else 0.0, extra=extra)
    board.hide_render = not show_board or name in ALONE_SHOTS
    for c in board.children:
        c.hide_render = not show_board
    snow.location.z = 0.0 if on_board else R.SOLE_Z
    snow.hide_render = air
    world(scene, sky)
    camera(scene, pos, target, lens, fov, res)
    stick = pole(board.users_collection[0], rig) if name == "pole_grip" else None
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    if stick:
        bpy.data.objects.remove(stick)
    print("rendered", path, flush=True)


def pixels(path):
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    bpy.data.images.remove(img)
    return px


def resized(px, height):
    h, w = px.shape[:2]
    width = max(1, round(w * height / h))
    ys = np.clip((np.arange(height) + 0.5) * h / height, 0, h - 1).astype(int)
    xs = np.clip((np.arange(width) + 0.5) * w / width, 0, w - 1).astype(int)
    return px[ys][:, xs]


def sheet(paths, out, height=600, gap=12):
    """the images side by side at one height (left to right in `paths` order)"""
    grid([paths], out, height, gap)


def grid(rows, out, height=600, gap=12):
    """rows of images, each row side by side at one height, the rows stacked top to bottom"""
    bg = np.array([0.12, 0.12, 0.13, 1.0], dtype=np.float32)
    lines = []
    for paths in rows:
        tiles = [resized(pixels(p), height) for p in paths if os.path.exists(p)]
        line = np.ones((height, sum(t.shape[1] for t in tiles) + gap * (len(tiles) - 1), 4), dtype=np.float32) * bg
        x = 0
        for t in tiles:
            line[:, x:x + t.shape[1]] = t
            x += t.shape[1] + gap
        lines.append(line)
    width = max(line.shape[1] for line in lines)
    canvas = np.ones((len(lines) * (height + gap) - gap, width, 4), dtype=np.float32) * bg
    for i, line in enumerate(lines[::-1]):  # image rows run bottom to top
        canvas[i * (height + gap):i * (height + gap) + height, :line.shape[1]] = line
    img = bpy.data.images.new("sheet", width, canvas.shape[0], alpha=True)
    img.pixels = canvas.ravel()
    img.filepath_raw = out
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print("sheet", out, flush=True)


def main():
    only, tag = None, ""
    if "--" in sys.argv:
        args = sys.argv[sys.argv.index("--") + 1:]
        if "--only" in args:
            only = set(args[args.index("--only") + 1].split(","))
        if "--before" in args:  # render the shoulder shots from an earlier build, named before_*
            global BLEND
            BLEND, tag = args[args.index("--before") + 1], "before_"
    bpy.ops.wm.open_mainfile(filepath=BLEND)
    scene = bpy.context.scene
    setup_render(scene)
    coll = bpy.data.collections.new("RenderOnly")
    scene.collection.children.link(coll)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    coll.objects.link(cam)
    scene.camera = cam
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 4.0
    sun.data.angle = math.radians(3)
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    coll.objects.link(sun)
    rig = bpy.data.objects["Rider"]
    shade_occlusion()
    board = stand_in.board(coll, flat_material)
    snow = ground(coll)
    os.makedirs(OUT, exist_ok=True)
    for name, spec in SHOTS.items():
        if only is None or name in only:
            shoot(scene, rig, board, snow, name, spec, os.path.join(OUT, tag + name + ".png"))
    for pose in STRESS:
        name = "stress_" + pose
        if only is None or name in only or "stress" in only:
            spec = (pose, True, 0, (-3.3, -2.6, 1.3), (0, 0, 0.7), 60, None, (700, 700), SKY)
            shoot(scene, rig, board, snow, name, spec, os.path.join(OUT, name + ".png"))
    if only is None or "recolour" in only:  # the slots recolour alone: Drew's sage jacket over black pants
        base = {s: tuple(_base(s).default_value) for s in ("Jacket", "Pants")}
        for s, rgb in (("Jacket", (0.32, 0.38, 0.27)), ("Pants", (0.012, 0.012, 0.014))):
            _base(s).default_value = (*rgb, 1)
        shoot(scene, rig, board, snow, "recolour", SHOTS["rest_three_quarter"], os.path.join(OUT, "recolour_sage_black.png"))
        for s, c in base.items():
            _base(s).default_value = c
    if only is None or "sheets" in only:
        o = lambda n: os.path.join(OUT, n + ".png")
        ref = lambda n: os.path.join(REF, n + ".png")
        sheet([ref("3"), ref("2"), o("rest_front"), o("rest_three_quarter"), o("rest_back")], o("compare_rest"))
        sheet([ref("1"), ref("4"), o("recolour_sage_black"), o("rest_side")], o("compare_recolour"))
        sheet([ref("video_f11"), ref("video_f10"), o("riding_stance"), o("carve_toe_deep")], o("compare_riding"))
        sheet([ref("7"), o("chase"), o("chase_neutral")], o("compare_chase"), height=500)
        sheet([ref("8"), ref("video_f05"), ref("6"), o("air_grab"), o("air_grab_far")], o("compare_air"), height=500)
        sheet([o("stress_" + p) for p in STRESS], o("stress_sheet"), height=420)
        sheet([ref("video_f12"), ref("video_f11"), o("riding_back"), o("rest_back"), o("head_closeup_back")], o("compare_back"))
        sheet([o("goggles_front"), o("head_closeup"), o("goggles_side")], o("goggles_sheet"))
        turn = lambda n: os.path.join(REF, "turnaround", n + ".png")
        sheet([turn("f04"), o("turn_front"), turn("f01"), o("turn_side"), turn("f09"), o("turn_back")], o("compare_turnaround"),
              height=520)
        sheet([turn("f04"), o("turn_game_front"), turn("f01"), o("turn_game_side"), turn("f09"), o("turn_game_back")],
              o("compare_turnaround_game"), height=520)
        game = lambda n: os.path.join(REF, "turnaround2", n + ".png")
        sheet([turn("f04"), o("turn_game_front"), game("f03"), turn("f09"), o("turn_game_back"), game("f08"), o("top_down"),
               game("f23")], o("compare_both_worlds"), height=480)
        sheet([o("binding_side"), o("binding_front"), o("binding_top")], o("bindings_sheet"), height=520)
        grid([[o(f"before_shoulder_{p}_front"), o(f"shoulder_{p}_front"), o(f"before_shoulder_{p}_tq"), o(f"shoulder_{p}_tq")]
              for p in SHOULDER_POSES], o("compare_shoulders"), height=300)
        oni = lambda n: os.path.join(REF, "onirix", n + ".png")
        sheet([o("chase_neutral"), oni("onirix_chase_a"), o("top_down"), oni("onirix_top"), o("turn_game_front"),
               oni("onirix_side_a")], o("compare_onirix"), height=420)
        bind = lambda n: os.path.join(REF, "bindings", n + ".png")
        sheet([bind("13"), o("binding_alone_top"), bind("14"), o("binding_alone_back"), bind("15"),
               o("binding_alone_three_quarter")], o("compare_bindings"), height=440)
        sheet([o("binding_alone_side"), o("binding_alone_front"), o("binding_alone_top"), o("binding_alone_three_quarter")],
              o("bindings_alone_sheet"), height=440)
        sheet([o("rest_three_quarter"), o("variants_beanie_mitts"), o("lod1"), o("head_closeup"), o("pole_grip")],
              o("pieces_sheet"), height=600)


main()
