"""Draw built pieces offline, lit and tone mapped as the game does it, from the meshes the game's own code makes.

    dotnet run --project dotnet/SnowboardAnywhere.BuiltPreview -- <packs>/vail/features.json <meshes>
    blender --background --factory-startup --python tools/built/preview.py -- <meshes> <out folder> [shot ...] [--tag r1-]

The materials do what World/Shaders/Surface.hlsl does, term for term: the sun with shadows, the sky's flat fill (which no
wall blocks, as in the game), the sky seen in metal and glass, then the game's exposure and film curve (SkyLight at a 40
degree sun; SkyAtmosphere.shader). A mesh with no "uv" is drawn as flat vertex colours, which is how things looked before.
Judge shape and material here; judge colour in the game (StillCapture -heroes).
"""
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:]
TAG = ARGS[ARGS.index("--tag") + 1] if "--tag" in ARGS else ""
if TAG:
    del ARGS[ARGS.index("--tag"):ARGS.index("--tag") + 2]
MESHES, OUT, ONLY = ARGS[0], ARGS[1], ARGS[2:]
TEX = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "unity", "Assets", "Game", "World", "Built", "Resources",
    "Built")
SUN, SKY, GROUND, EXPOSURE = np.array([1.178, 1.072, .946]), (.232, .255, .286), (.198, .218, .245), 0.75
ZENITH, HORIZON = (.10, .26, .62), (.54, .95, 1.05)
SNOW = 11 + 1
# shot: pieces with where each stands (x, up, z), camera, what it looks at, vertical field of view, sun azimuth and height
SHOTS = {
    "building": ([("building", (0, 0, 0))], (44, 4.5, 58), (8, 7.4, 24), 40, (72, 34)),
    "building_gable": ([("building", (0, 0, 0))], (15, 1.8, 62), (6, 9.5, 41), 50, (40, 34)),
    "building_near": ([("building", (0, 0, 0))], (27, 1.8, 41), (17, 5.0, 28), 55, (72, 34)),
    "tower": ([("tower", (0, 0, 0)), ("chair", (1.6, 11, -7)), ("chair", (-1.6, 11, 9, 180))], (7.5, 2.4, -17), (0, 6.6, 0), 44, (215,
        36)),
    "tower_head": ([("tower", (0, 0, 0)), ("chair", (1.6, 11, -4.5)), ("chair", (-1.6, 11, 5, 180))], (5.2, 7.6, -7.4), (0.2, 10.5, 0),
        44, (215, 36)),
    "chair": ([("chair", (0, 3, 0))], (2.6, 2.1, -3.4), (0, 1.75, 0), 40, (215, 36)),
    "cabin": ([("gondola_tower", (0, 0, 0)), ("cabin", (3.2, 14, -8, 180)), ("cabin_glass", (3.2, 14, -8, 180)), ("cabin",
        (-3.2, 14, 6)), ("cabin_glass", (-3.2, 14, 6))], (9, 8.6, -17), (0.6, 11.6, -5), 34, (150, 36)),
    "cabin_near": ([("cabin", (0, 4.5, 0)), ("cabin_glass", (0, 4.5, 0))], (4.2, 2.2, -4.6), (0, 2.0, 0), 38, (150, 36)),
    "gondola_station": ([("gondola_station", (0, 0, 0)), ("cabin", (3.2, 7.5, -13, 180)), ("cabin_glass", (3.2, 7.5, -13, 180)),
        ("cabin", (-3.2, 7.5, -7)), ("cabin_glass", (-3.2, 7.5, -7))], (23, 3.2, -22), (0, 5.2, -1), 44, (150, 36)),
    "sheltered_station": ([("sheltered_station", (0, 0, 0))], (12, 3.0, -13), (0, 1.8, -1), 40, (150, 36)),
    "gondola_station_end": ([("gondola_station", (0, 0, 0))], (15, 2.2, 26), (0, 5.6, 2), 40, (40, 34)),
    "express_station": ([("express_station", (0, 0, 0)), ("chair", (1.6, 7.5, -11, 180)), ("chair", (-1.6, 7.5, -5))], (17, 3.0,
        -17), (0, 5.2, -1), 44, (150, 36)),
    "express_station_end": ([("express_station", (0, 0, 0))], (13, 2.2, 20), (0, 5.6, 1), 40, (40, 34)),
    "fixed_station": ([("fixed_station", (0, 0, 0)), ("chair", (1.6, 7.5, -9, 180)), ("chair", (-1.6, 7.5, -3))], (15, 3.0, -15),
        (0, 5.2, 0), 44, (150, 36)),
    "surface_lift": ([("surface_station", (0, 0, 0)), ("surface_tower", (0, 0, -9)), ("tbar", (0.9, 3.9, -4, 180)), ("platter",
        (-0.9, 3.9, -5)), ("carpet", (4.5, 0, -14))], (9, 2.4, -17), (1, 1.8, -4), 46, (150, 36)),
    "cabin_inside": ([("cabin", (0, 4.5, 0)), ("cabin", (0, 4.5, -14))], (0.35, 2.1, 0.75), (-0.3, 1.75, -1.2), 75, (150, 36)),
    "rail": ([("rail", (0, 0.55, 0))], (-3.4, -0.55, 5.4), (0.0, -1.15, 6.6), 52, (300, 34)),
    "rail_near": ([("rail", (0, 0.55, 0))], (-1.5, -1.0, 8.6), (0, -1.75, 9.9), 52, (300, 34)),
}

# the pieces drawn either side of each switch of level, as big as they are then (shot "switches"), and how far they are lifted
# clear of the snow (m)
SWITCHES = {"building": 0, "tower": 0, "chair": 6, "rail": 4, "cabin": 7, "gondola_station": 0, "express_station": 0,
    "fixed_station": 0}


class Nodes:
    """a small helper: arithmetic on shader sockets"""

    def __init__(self, tree):
        self.t = tree

    def new(self, kind, **props):
        n = self.t.nodes.new(kind)
        for k, v in props.items():
            setattr(n, k, v)
        return n

    def link(self, a, b):
        self.t.links.new(a, b)

    def math(self, op, a, b=0.0, c=0.0):
        n = self.new("ShaderNodeMath", operation=op)
        for i, v in enumerate((a, b, c)):
            self.put(v, n.inputs[i])
        return n.outputs[0]

    def vec(self, op, a, b=(0, 0, 0)):
        n = self.new("ShaderNodeVectorMath", operation=op)
        self.put(a, n.inputs[0])
        self.put(b, n.inputs[3] if op == "SCALE" else n.inputs[1])
        return n.outputs[1] if op == "DOT_PRODUCT" else n.outputs[0]

    def mix(self, a, b, k):
        return self.vec("ADD", self.vec("SCALE", a, self.math("SUBTRACT", 1.0, k)), self.vec("SCALE", b, k))

    def put(self, v, socket):
        if isinstance(v, bpy.types.NodeSocket):
            self.link(v, socket)
        else:
            socket.default_value = v

    def smooth(self, v, a, b):
        n = self.new("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
        self.put(v, n.inputs[0])
        n.inputs[1].default_value, n.inputs[2].default_value = a, b
        return n.outputs[0]


def surface(looks, index, swept):
    """the node twin of Surface.hlsl for one surface number"""
    name = f"surface {index}{' swept' if swept else ''}"
    mat = bpy.data.materials.new(name)
    mat.node_tree.nodes.clear()
    n = Nodes(mat.node_tree)
    tint = n.new("ShaderNodeVertexColor", layer_name="Col").outputs[0]
    geo = n.new("ShaderNodeNewGeometry")
    normal, metal, rough, albedo = geo.outputs["Normal"], 0.0, 0.85, tint
    if looks is None:
        metal, rough = {0: (0.0, 0.85), 1: (0.35, 0.55), 2: (0.0, 0.45), 3: (1.0, 0.3)}[index]
    else:
        look = looks[index]
        metal, rough = look["metallic"], look["roughness"]
        base = os.path.join(TEX, look["name"])
        path = next((base + e for e in ("_albedo.jpg", "_albedo.png") if os.path.exists(base + e)), None)
        if path:
            uv = n.vec("SCALE", n.new("ShaderNodeUVMap", uv_map="UV").outputs[0], 1 / look["repeat"])
            alb = n.new("ShaderNodeTexImage", image=bpy.data.images.load(path, check_existing=True))
            nrm = n.new("ShaderNodeTexImage", image=bpy.data.images.load(base + "_nrm.jpg", check_existing=True))
            nrm.image.colorspace_settings.name = "Non-Color"
            if path.endswith(".png"):
                alb.image.alpha_mode = "CHANNEL_PACKED"
            n.link(uv, alb.inputs[0])
            n.link(uv, nrm.inputs[0])
            tone = n.vec("SCALE", alb.outputs[0], 1 / 0.35)
            albedo = n.vec("MULTIPLY", tone, tint)
            split = n.new("ShaderNodeSeparateColor")
            n.link(nrm.outputs[0], split.inputs[0])
            rough = n.math("MINIMUM", n.math("MULTIPLY", split.outputs[2], look["roughness"]), 1.0)
            if path.endswith(".png"):
                bare = n.math("SUBTRACT", 1.0, alb.outputs[1])
                albedo = n.mix(albedo, n.vec("SCALE", tone, 0.13), bare)
                metal = n.math("MULTIPLY", bare, 0.2)
            x, y = (n.math("MULTIPLY_ADD", split.outputs[i], 2.0, -1.0) for i in (0, 1))
            z = n.math("SQRT", n.math("MAXIMUM", 0.0, n.math("SUBTRACT", 1.0, n.math("ADD", n.math("MULTIPLY", x, x), n.math("MULTIPLY",
                y, y)))))
            pack = n.new("ShaderNodeCombineColor")
            for i, v in enumerate((x, y, z)):
                n.link(n.math("MULTIPLY_ADD", v, 0.5, 0.5), pack.inputs[i])
            bump = n.new("ShaderNodeNormalMap", uv_map="UV")
            bump.inputs[0].default_value = look["relief"]
            n.link(pack.outputs[0], bump.inputs[1])
            normal = bump.outputs[0]
            if not swept:  # a dusting on what faces up, thicker in the texture's hollows
                lum = n.vec("DOT_PRODUCT", tone, (.21, .72, .07))
                up = n.vec("DOT_PRODUCT", geo.outputs["Normal"], (0, 0, 1))
                snow = n.smooth(n.math("ADD", up, n.math("MULTIPLY", n.math("SUBTRACT", 1.0, lum), 0.25)), 0.55, 0.85)
                albedo = n.mix(albedo, (.82, .86, .92), snow)
                rough = n.math("ADD", n.math("MULTIPLY", rough, n.math("SUBTRACT", 1.0, snow)), n.math("MULTIPLY", snow, 0.85))
                metal = n.math("MULTIPLY", metal, n.math("SUBTRACT", 1.0, snow))
    bsdf = n.new("ShaderNodeBsdfPrincipled")
    n.put(albedo, bsdf.inputs["Base Color"])
    n.put(metal, bsdf.inputs["Metallic"])
    n.put(rough, bsdf.inputs["Roughness"])
    n.put(normal, bsdf.inputs["Normal"])
    if index == 0 and looks is None:
        bsdf.inputs["Specular IOR Level"].default_value = 0
    up = n.math("MULTIPLY_ADD", n.vec("DOT_PRODUCT", normal, (0, 0, 1)), 0.5, 0.5)
    fill = n.vec("MULTIPLY", n.vec("SCALE", albedo, n.math("SUBTRACT", 1.0, metal)), n.mix(GROUND, SKY, up))
    emit = n.new("ShaderNodeEmission")
    n.link(fill, emit.inputs[0])
    add = n.new("ShaderNodeAddShader")
    n.link(bsdf.outputs[0], add.inputs[0])
    n.link(emit.outputs[0], add.inputs[1])
    n.link(add.outputs[0], n.new("ShaderNodeOutputMaterial").inputs[0])
    return mat


MADE = {}


def mesh(name, looks):
    if name in MADE:
        return MADE[name]
    with open(os.path.join(MESHES, name + ".json")) as f:
        d = json.load(f)
    pos, nrm, col = (np.array(d[k], np.float32).reshape(-1, w) for k, w in (("pos", 3), ("nrm", 3), ("col", 4)))
    tri = np.array(d["tri"], np.int32).reshape(-1, 3)[:, ::-1].ravel()  # the mirror below turns every face inside out
    swap = [0, 2, 1]  # Unity's y up to Blender's z up
    m = bpy.data.meshes.new(name)
    n = len(tri)
    m.vertices.add(n)
    m.vertices.foreach_set("co", pos[tri][:, swap].ravel())
    m.loops.add(n)
    m.loops.foreach_set("vertex_index", np.arange(n, dtype=np.int32))
    m.polygons.add(n // 3)
    m.polygons.foreach_set("loop_start", np.arange(0, n, 3, dtype=np.int32))
    flat = "uv" not in d
    kind = np.rint(col[tri[::3], 3] * (1 if flat else 255)).astype(np.int32)
    slots = sorted(set(kind.tolist()))
    for k in slots:
        m.materials.append(surface(None, k, False) if flat else surface(looks, k // 2, k % 2))
    m.polygons.foreach_set("material_index", np.searchsorted(slots, kind).astype(np.int32))
    c = m.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    rgba = col[tri].copy()
    rgba[:, 3] = 1
    c.data.foreach_set("color", rgba.ravel())
    if not flat:
        m.uv_layers.new(name="UV").data.foreach_set("uv", np.array(d["uv"], np.float32).reshape(-1, 2)[tri].ravel())
    m.update()
    m.normals_split_custom_set(nrm[tri][:, swap].tolist())
    MADE[name] = m
    return m


def film(rgb):
    """SkyAtmosphere.shader's exposure and ACES curve"""
    a = np.array([[.59719, .35458, .04823], [.07600, .90834, .01566], [.02840, .13383, .83777]])
    b = np.array([[1.60475, -.53108, -.07367], [-.10208, 1.10813, -.00605], [-.00327, -.07276, 1.07602]])
    v = rgb * (EXPOSURE / 0.6) @ a.T
    v = (v * (v + .0245786) - .000090537) / (v * (.983729 * v + .432951) + .238081)
    v = np.clip(v @ b.T, 0, 1)
    return np.where(v <= .0031308, v * 12.92, 1.055 * v ** (1 / 2.4) - .055)


def world(scene):
    w = bpy.data.worlds.new("sky")
    w.node_tree.nodes.clear()
    n = Nodes(w.node_tree)
    up = n.vec("DOT_PRODUCT", n.new("ShaderNodeTexCoord").outputs["Generated"], (0, 0, 1))
    sky = n.mix(HORIZON, ZENITH, n.math("POWER", n.math("MAXIMUM", up, 0.0), 0.45))
    seen = n.mix((.95, .93, .88), sky, n.smooth(up, -0.03, 0.02))  # sunlit snow below the horizon
    bg = n.new("ShaderNodeBackground")
    n.link(n.vec("SCALE", seen, n.math("SUBTRACT", 1.0, n.new("ShaderNodeLightPath").outputs["Is Diffuse Ray"])), bg.inputs[0])
    n.link(bg.outputs[0], n.new("ShaderNodeOutputWorld").inputs[0])
    scene.world = w


def shoot(name, pieces, eye, at, fov, sun, looks, crop=0):
    scene = bpy.context.scene
    for o in list(scene.objects):
        bpy.data.objects.remove(o)
    pt = lambda p: Vector((p[0], p[2], p[1]))  # noqa: E731
    for piece, where in pieces:
        o = bpy.data.objects.new(piece, mesh(piece, looks))
        o.location = pt(where)
        o.rotation_euler.z = math.radians(where[3]) if len(where) > 3 else 0
        scene.collection.objects.link(o)
    slope = math.radians(14) if name.startswith("rail") else 0
    bpy.ops.mesh.primitive_grid_add(x_subdivisions=2, y_subdivisions=2, size=900, rotation=(-slope, 0, 0))
    ground = bpy.context.object
    paint = ground.data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    paint.data.foreach_set("color", [.82, .86, .92, 1] * len(ground.data.loops))
    ground.data.materials.append(surface(looks, SNOW, True))
    light = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    light.data.energy, light.data.color, light.data.angle = math.pi, SUN.tolist(), math.radians(0.6)
    az, el = map(math.radians, sun)
    light.rotation_euler = Vector((math.sin(az) * math.cos(el), math.cos(az) * math.cos(el), math.sin(el))).to_track_quat("Z",
        "Y").to_euler()
    scene.collection.objects.link(light)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.location = pt(eye)
    cam.rotation_euler = (pt(at) - pt(eye)).to_track_quat("-Z", "Y").to_euler()
    cam.data.clip_end = 5000
    cam.data.sensor_fit, cam.data.angle = "VERTICAL", math.radians(fov)
    scene.collection.objects.link(cam)
    scene.camera = cam
    r = scene.render
    r.use_border = r.use_crop_to_border = crop > 0
    if crop:  # the middle of a 1440p picture
        r.resolution_x, r.resolution_y = 2560, 1440
        r.border_min_x, r.border_max_x = 0.5 - crop / 2560, 0.5 + crop / 2560
        r.border_min_y, r.border_max_y = 0.5 - min(crop, 720) / 1440, 0.5 + min(crop, 720) / 1440
    raw = os.path.join(OUT, "raw.exr")
    scene.render.filepath = raw
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(raw)
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(-1, 4)
    px[:, :3], px[:, 3] = film(px[:, :3].astype(np.float64)), 1
    out = bpy.data.images.new("out", w, h)
    out.pixels.foreach_set(px.ravel())
    out.file_format, out.filepath_raw = "PNG", os.path.join(OUT, f"{TAG}{name}.png")
    out.save()
    bpy.data.images.remove(img)
    os.remove(raw)
    print("wrote", out.filepath_raw)


def main():
    os.makedirs(OUT, exist_ok=True)
    with open(os.path.join(MESHES, "surfaces.json")) as f:
        looks = json.load(f)
    s = bpy.context.scene
    s.render.engine = "CYCLES"
    s.cycles.samples, s.cycles.use_denoising, s.cycles.diffuse_bounces, s.cycles.max_bounces = 96, True, 0, 2
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type == "OPTIX"
    s.cycles.device = "GPU"
    s.render.resolution_x, s.render.resolution_y = 1280, 860
    s.view_settings.view_transform = "Raw"
    s.render.image_settings.file_format = "OPEN_EXR"
    world(s)
    for name, (pieces, *rest) in SHOTS.items():
        if ONLY and name not in ONLY:
            continue
        shoot(name, pieces, *rest, looks)
        old = [(p + "-before", at) for p, at in pieces]
        if all(os.path.exists(os.path.join(MESHES, p + ".json")) for p, _ in old):
            shoot(name + "-before", old, *rest, looks)
    for piece, up in SWITCHES.items():
        box = np.array([v.co for v in mesh(piece, looks).vertices])
        lo, hi = box.min(0), box.max(0)
        at, size = ((lo + hi) / 2)[[0, 2, 1]], (hi - lo).max() * 1.1
        for level, finest in enumerate(json.load(open(os.path.join(MESHES, "levels.json")))[1:], 1):
            name = f"switch-{piece}-{level}"
            if ONLY and name not in ONLY and "switches" not in ONLY:
                continue
            away = finest * 1440 / (2 * math.tan(math.radians(30)))
            look = (at[0], at[1] + up, at[2])
            eye = (at[0] + away * 0.6, look[1] + away * 0.05, at[2] + away * 0.8)
            for side, lod in (("near", level - 1), ("far", level)):
                what = piece + (f"-{lod}" if lod else "")
                shoot(f"{name}-{side}", [(what, (0, up, 0))], eye, look, 60, (72, 34), looks, int(size / finest / 2) + 12)


main()
