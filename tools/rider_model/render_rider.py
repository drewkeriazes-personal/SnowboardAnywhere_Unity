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
import poses  # noqa: E402
import rider_parts as R  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
BLEND = os.path.join(REPO, "unity", "Assets", "Game", "Rider", "Model", "Source~", "Rider.blend")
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


def box(name, size, loc, coll, mat, rot_z=0.0, parent=None):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    ob.parent = parent
    ob.matrix_parent_inverse = Matrix.Identity(4)
    ob.location = loc
    ob.rotation_euler = (0, 0, rot_z)
    return ob


def stand_in_board(coll):
    """RiderRig's board outline (1.56 m, 0.13 m half-width, rounded tips) and blocky bindings: for the renders only"""
    L, wd, tip = 0.78, 0.13, 0.12
    ys = np.linspace(-L, L, 81)
    t = np.clip((ys + L - tip) / (2 * (L - tip)), 0, 1)
    w = wd * (1 - 0.08 * t)
    e = np.abs(ys) - (L - tip)
    w = np.where(e <= 0, w, w * np.sqrt(np.maximum(0.0, 1 - (e / tip) ** 2)))
    w = np.maximum(w, 0.004)
    ring = [(x, y) for x, y in zip(w, ys)] + [(-x, y) for x, y in zip(w[::-1], ys[::-1])]
    n = len(ring)
    verts = [(x, y, 0.0) for x, y in ring] + [(x, y, 0.022) for x, y in ring]
    faces = [tuple(range(n))[::-1], tuple(range(n, 2 * n))]
    faces += [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    me = bpy.data.meshes.new("board")
    me.from_pydata(verts, [], faces)
    me.materials.append(flat_material("board", (0.75, 0.77, 0.8), 0.35))
    board = bpy.data.objects.new("board", me)
    coll.objects.link(board)
    dark = flat_material("binding", (0.03, 0.03, 0.035), 0.5)
    for z3, ang in ((-0.28, 15.0), (0.30, -6.0)):
        a = math.radians(ang)
        c = poses.three_point(0, 0.03, z3)
        heel = poses.three_point(-0.13 * math.cos(a), 0.15, z3 + 0.13 * math.sin(a))
        box("baseplate", (0.3, 0.2, 0.02), c, coll, dark, rot_z=a, parent=board)
        box("highback", (0.03, 0.2, 0.24), heel, coll, dark, rot_z=a, parent=board)
    return board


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
}
STRESS = ["squat", "tuck", "carveToeDeep", "carveHeelDeep", "armsUp", "air", "tuckGrab"]


def _bsdf(material):
    return next(n for n in bpy.data.materials[material].node_tree.nodes if n.type == "BSDF_PRINCIPLED")


def pose_rig(rig, name):
    if name == "bind":
        poses.rest(rig)
        return False
    return poses.apply(rig, name)


def shoot(scene, rig, board, snow, name, spec, path):
    pose, show_board, lean, pos, target, lens, fov, res, sky = spec
    on_board = pose_rig(rig, pose)
    air = name.startswith("air")
    extra = Matrix.Rotation(math.radians(35), 4, "X") @ Matrix.Rotation(math.radians(-25), 4, "Z") if air else None
    place(rig, board, lean, lift=1.3 if air else 0.0, extra=extra)
    board.hide_render = not show_board
    for c in board.children:
        c.hide_render = not show_board
    snow.location.z = 0.0 if on_board else R.SOLE_Z
    snow.hide_render = air
    world(scene, sky)
    camera(scene, pos, target, lens, fov, res)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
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
    tiles = [resized(pixels(p), height) for p in paths if os.path.exists(p)]
    width = sum(t.shape[1] for t in tiles) + gap * (len(tiles) - 1)
    canvas = np.ones((height, width, 4), dtype=np.float32) * np.array([0.12, 0.12, 0.13, 1.0], dtype=np.float32)
    x = 0
    for t in tiles:
        canvas[:, x:x + t.shape[1]] = t
        x += t.shape[1] + gap
    img = bpy.data.images.new("sheet", width, height, alpha=True)
    img.pixels = canvas.ravel()
    img.filepath_raw = out
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print("sheet", out, flush=True)


def main():
    only = None
    if "--" in sys.argv:
        args = sys.argv[sys.argv.index("--") + 1:]
        if "--only" in args:
            only = set(args[args.index("--only") + 1].split(","))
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
    board = stand_in_board(coll)
    snow = ground(coll)
    os.makedirs(OUT, exist_ok=True)
    for name, spec in SHOTS.items():
        if only is None or name in only:
            shoot(scene, rig, board, snow, name, spec, os.path.join(OUT, name + ".png"))
    for pose in STRESS:
        name = "stress_" + pose
        if only is None or name in only or "stress" in only:
            spec = (pose, True, 0, (-3.3, -2.6, 1.3), (0, 0, 0.7), 60, None, (700, 700), SKY)
            shoot(scene, rig, board, snow, name, spec, os.path.join(OUT, name + ".png"))
    if only is None or "recolour" in only:  # the slots recolour alone: Drew's sage jacket over black pants
        base = {s: tuple(_bsdf(s).inputs["Base Color"].default_value)
                for s in ("Jacket", "Pants")}
        for s, rgb in (("Jacket", (0.32, 0.38, 0.27)), ("Pants", (0.012, 0.012, 0.014))):
            _bsdf(s).inputs["Base Color"].default_value = (*rgb, 1)
        shoot(scene, rig, board, snow, "recolour", SHOTS["rest_three_quarter"], os.path.join(OUT, "recolour_sage_black.png"))
        for s, c in base.items():
            _bsdf(s).inputs["Base Color"].default_value = c
    if only is None or "sheets" in only:
        o = lambda n: os.path.join(OUT, n + ".png")
        ref = lambda n: os.path.join(REF, n + ".png")
        sheet([ref("3"), ref("2"), o("rest_front"), o("rest_three_quarter"), o("rest_back")], o("compare_rest"))
        sheet([ref("1"), ref("4"), o("recolour_sage_black"), o("rest_side")], o("compare_recolour"))
        sheet([ref("video_f11"), ref("video_f10"), o("riding_stance"), o("carve_toe_deep")], o("compare_riding"))
        sheet([ref("7"), o("chase"), o("chase_neutral")], o("compare_chase"), height=500)
        sheet([ref("8"), ref("video_f05"), ref("6"), o("air_grab"), o("air_grab_far")], o("compare_air"), height=500)
        sheet([o("stress_" + p) for p in STRESS], o("stress_sheet"), height=420)


main()
