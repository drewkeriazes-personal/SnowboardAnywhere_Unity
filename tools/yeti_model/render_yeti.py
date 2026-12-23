"""
Pictures of the built yeti for review, in the game's poses, into docs/compare/yeti-model/ (out of git).

    blender --background --factory-startup --python tools/yeti_model/render_yeti.py -- [--only face,chase] [--size 700] [--tag r1-]

EEVEE, lit as the game is (a sun, a sky's ambient off the snow), the coat's look built from the vertex data the shader
reads (Monster/Resources/YetiFur.hlsl): the root's darkness, the strands, hair that sags.
"""
import os
import subprocess
import sys
import time

import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "rider_model")]
import yeti_poses as P  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(REPO, "docs", "compare", "yeti-model")
MODEL = os.path.join(REPO, "unity", "Assets", "Game", "Monster", "Model")
SHOTS = {  # pose, lod, camera, target, lens, (w, h), light
    "face": ("stand", 0, (.55, -2.3, 3.10), (0, -.3, 3.10), 75, (1, 1), "sun"),
    "face_front": ("stand", 0, (0, -2.6, 3.02), (0, -.3, 3.10), 80, (1, 1), "shade"),
    "face_snarl": ("chase", 0, (.7, -3.3, 2.7), (0, -.75, 2.95), 80, (1, 1), "sun"),
    "mouth": ("roar_low", 0, (0, -2.7, 3.0), (0, -.4, 3.0), 110, (1, 1), "sun"),
    "mouth_left": ("roar_low", 0, (2.1, -1.9, 3.0), (0, -.35, 3.0), 110, (1, 1), "sun"),
    "mouth_right": ("roar_low", 0, (-2.1, -1.9, 3.0), (0, -.35, 3.0), 110, (1, 1), "sun"),
    "mouth_below": ("roar_low", 0, (.3, -2.5, 2.3), (0, -.4, 2.95), 110, (1, 1), "sun"),
    "half": ("roar_mid", 0, (0, -2.7, 3.0), (0, -.4, 3.0), 110, (1, 1), "sun"),
    "half_left": ("roar_mid", 0, (2.1, -1.9, 3.0), (0, -.35, 3.0), 110, (1, 1), "sun"),
    "half_right": ("roar_mid", 0, (-2.1, -1.9, 3.0), (0, -.35, 3.0), 110, (1, 1), "sun"),
    "half_below": ("roar_mid", 0, (.3, -2.5, 2.3), (0, -.4, 2.95), 110, (1, 1), "sun"),
    "wide": ("roar", 0, (0, -2.7, 3.0), (0, -.4, 2.95), 110, (1, 1), "sun"),
    "wide_left": ("roar", 0, (2.1, -1.9, 3.0), (0, -.35, 2.95), 110, (1, 1), "sun"),
    "wide_right": ("roar", 0, (-2.1, -1.9, 3.0), (0, -.35, 2.95), 110, (1, 1), "sun"),
    "wide_below": ("roar", 0, (.3, -2.5, 2.3), (0, -.4, 2.9), 110, (1, 1), "sun"),
    "shut": ("stand", 0, (0, -2.7, 3.0), (0, -.4, 3.05), 110, (1, 1), "sun"),
    "shut_left": ("stand", 0, (2.1, -1.9, 3.0), (0, -.35, 3.05), 110, (1, 1), "sun"),
    "shut_right": ("stand", 0, (-2.1, -1.9, 3.0), (0, -.35, 3.05), 110, (1, 1), "sun"),
    "shut_below": ("stand", 0, (.3, -2.5, 2.3), (0, -.4, 3.0), 110, (1, 1), "sun"),
    "eyes_snarl": ("roar_mid", 0, (.55, -2.3, 3.25), (0, -.5, 3.21), 190, (1, .6), "sun"),
    "roar_far": ("chase", 0, (1.6, -9.5, 1.9), (0, 0, 2.6), 90, (1, 1), "sun"),
    "eyes": ("stand", 0, (.55, -2.3, 3.25), (0, -.5, 3.23), 190, (1, .5), "sun"),
    "body": ("stand", 0, (3.2, -6.6, 2.0), (0, 0, 1.75), 62, (1, 1.15), "sun"),
    "body_shade": ("stand", 0, (-3.2, -6.6, 2.0), (0, 0, 1.75), 62, (1, 1.15), "shade"),
    "back": ("stand", 0, (-3.8, 6.2, 2.6), (0, 0, 1.75), 62, (1, 1.15), "sun"),
    "chase": ("chase", 0, (1.6, -7.5, 1.9), (0, 0, 2.2), 50, (1, 1.2), "sun"),
    "chase_mid": ("chase", 1, (3, -19, 3), (0, 0, 2.0), 70, (1, 1), "sun"),
    "chase_mid_shade": ("chase2", 1, (-3, -19, 3), (0, 0, 2.0), 70, (1, 1), "shade"),
    "far": ("chase", 2, (8, -60, 8), (0, 0, 2.0), 100, (1, 1), "sun"),
    "lod1_close": ("chase", 1, (1.6, -7.5, 1.9), (0, 0, 2.2), 50, (1, 1.2), "sun"),
    "lod2_close": ("chase", 2, (1.6, -7.5, 1.9), (0, 0, 2.2), 50, (1, 1.2), "sun"),
    "back_light": ("chase", 0, (-2.6, 7.0, 2.3), (0, 0, 2.1), 50, (1, 1.2), "back"),
    "seated": ("seated", 0, (1.2, -5.0, 1.7), (0, -.25, 1.2), 52, (1, 1), "lodge"),
    "seated_face": ("seated", 0, (.2, -3.0, 2.2), (0, -.2, 1.98), 80, (1, 1), "lodge"),
    "sip": ("sip", 0, (2.2, -4.6, 2.0), (0, -.25, 1.35), 52, (1, 1), "lodge"),
    "leaning": ("leaning", 0, (2.6, -6.6, 2.1), (0, 0, 1.75), 58, (1, 1.15), "lodge"),
    "eat": ("eat", 0, (1.5, -5.6, 4.6), (0, 0, 2.5), 45, (1, 1), "sun"),
    "eatwide": ("eatwide", 0, (1.5, -5.6, 4.0), (0, 0, 2.5), 45, (1, 1), "sun"),
    "hand": ("seated", 0, (.5, -2.9, 1.9), (-.25, -.8, 1.55), 65, (1, 1), "lodge"),
}


def posed(lod, pose):
    parts = [dict(np.load(os.path.join(OUT, f"Yeti_LOD{lod}{k}.npz"))) for k in ("", "_Open" if P.gapes(pose) else "_Closed")]
    parts[1]["faces"] = parts[1]["faces"] + len(parts[0]["v"])
    d = {k: np.concatenate([p[k] for p in parts]) for k in parts[0]}
    mm = np.einsum("vb,bij->vij", d["w"], P.skin_of(pose))
    v = np.einsum("vij,vj->vi", mm[:, :3, :3], d["v"]) + mm[:, :3, 3]
    n = np.einsum("vij,vj->vi", mm[:, :3, :3], d["n"])
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    hair = np.zeros(len(v), bool)
    hair[np.unique(d["faces"][np.asarray(d["mats"]) == 2])] = True
    t, L = d["uv1"].T
    down = np.array([0, 0, -1.]) + n * n[:, 2:3]  # the sag, along the hide
    v += down * (hair * t * t * L * .42)[:, None]
    d.update(v=v, n=n)
    return d


def math(tree, op, a, b=None, c=None, clamp=False):
    m = tree.nodes.new("ShaderNodeMath")
    m.operation, m.use_clamp = op, clamp
    for i, x in enumerate((a, b, c)):
        if hasattr(x, "links"):
            tree.links.new(x, m.inputs[i])
        elif x is not None:
            m.inputs[i].default_value = x
    return m.outputs[0]


def tex(tree, name, uv):
    t = tree.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(os.path.join(MODEL, name + ".png"), check_existing=True)
    t.image.colorspace_settings.name = "Non-Color"
    t.image.alpha_mode = "CHANNEL_PACKED"
    u = tree.nodes.new("ShaderNodeUVMap")
    u.uv_map = uv
    tree.links.new(u.outputs[0], t.inputs[0])
    return t


def times(tree, a, b):
    m = tree.nodes.new("ShaderNodeMix")
    m.data_type, m.blend_type = "RGBA", "MULTIPLY"
    m.inputs[0].default_value = 1
    tree.links.new(a, m.inputs[6])
    tree.links.new(b, m.inputs[7])
    return m.outputs[2]


def material(kind):
    m = bpy.data.materials.new(kind)
    tr = m.node_tree
    L = tr.links
    bsdf = next(n for n in tr.nodes if n.type == "BSDF_PRINCIPLED")
    out = next(n for n in tr.nodes if n.type == "OUTPUT_MATERIAL")
    col = tr.nodes.new("ShaderNodeVertexColor")
    col.layer_name = "Col"
    uv1 = tr.nodes.new("ShaderNodeUVMap")
    uv1.uv_map = "UV1"
    sep = tr.nodes.new("ShaderNodeSeparateXYZ")
    L.new(uv1.outputs[0], sep.inputs[0])
    t = sep.outputs[0]
    if kind == "Skin":
        L.new(math(tr, "SUBTRACT", 1, t), bsdf.inputs["Roughness"])
        b = tr.nodes.new("ShaderNodeBump")
        b.inputs["Distance"].default_value = .006
        L.new(tex(tr, "YetiSkin", "UV0").outputs[0], b.inputs["Height"])
        L.new(math(tr, "MULTIPLY", sep.outputs[1], .55), b.inputs["Strength"])
        L.new(b.outputs[0], bsdf.inputs["Normal"])
        k = col.outputs[1]
    else:
        im = tex(tr, "YetiLocks" if kind == "Locks" else "YetiStrands", "UV0")
        rgb = tr.nodes.new("ShaderNodeSeparateColor")
        L.new(im.outputs[0], rgb.inputs[0])
        if kind == "Locks":
            a = math(tr, "MULTIPLY_ADD", im.outputs[1], 2.2, -.55, True)
            shade = math(tr, "MULTIPLY", math(tr, "MULTIPLY_ADD", rgb.outputs[0], .95, .42), math(tr, "MULTIPLY_ADD", rgb.outputs[1], .45, .58))
            root = math(tr, "MULTIPLY_ADD", math(tr, "POWER", t, .7), .68, .34)
        else:
            a = math(tr, "GREATER_THAN", rgb.outputs[0], math(tr, "MULTIPLY", t, .9))
            shade = math(tr, "MULTIPLY_ADD", rgb.outputs[1], .45, .55)
            root = math(tr, "MULTIPLY_ADD", t, .42, .24)
        k = math(tr, "MULTIPLY", math(tr, "MULTIPLY", shade, root), math(tr, "MULTIPLY_ADD", col.outputs[1], .7, .3))
        bsdf.inputs["Roughness"].default_value = .62
        bsdf.inputs["Specular IOR Level"].default_value = .25
    base = times(tr, times(tr, col.outputs[0], col.outputs[0]), k)
    L.new(base, bsdf.inputs["Base Color"])
    if kind != "Skin":
        thin = tr.nodes.new("ShaderNodeBsdfTranslucent")
        L.new(base, thin.inputs[0])
        mix, cut = tr.nodes.new("ShaderNodeMixShader"), tr.nodes.new("ShaderNodeMixShader")
        mix.inputs[0].default_value = .22 if kind == "Locks" else 0
        L.new(bsdf.outputs[0], mix.inputs[1])
        L.new(thin.outputs[0], mix.inputs[2])
        L.new(a, cut.inputs[0])
        L.new(tr.nodes.new("ShaderNodeBsdfTransparent").outputs[0], cut.inputs[1])
        L.new(mix.outputs[0], cut.inputs[2])
        L.new(cut.outputs[0], out.inputs[0])
    return m


def build(d, mats):
    me = bpy.data.meshes.new("yeti")
    f = [tuple(q[:3]) if q[2] == q[3] else tuple(q) for q in d["faces"].tolist()]
    me.from_pydata(d["v"].tolist(), [], f)
    for m in mats:
        me.materials.append(m)
    me.polygons.foreach_set("material_index", d["mats"])
    me.polygons.foreach_set("use_smooth", [True] * len(f))
    loops = np.empty(len(me.loops), int)
    me.loops.foreach_get("vertex_index", loops)
    for k in ("uv0", "uv1", "uv2"):
        me.uv_layers.new(name=k.upper()).data.foreach_set("uv", d[k][loops].ravel())
    me.color_attributes.new("Col", "FLOAT_COLOR", "POINT").data.foreach_set("color", d["c"].ravel())
    me.normals_split_custom_set_from_vertices(d["n"].tolist())
    ob = bpy.data.objects.new("yeti", me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def mug(pose):
    """a stand-in for the gear room's mug, to see the grip"""
    c, up = P.mug(P.POSES[pose]())
    bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=.085, depth=.24, location=c)
    ob = bpy.context.object
    ob.rotation_euler = Vector(up).to_track_quat("Z", "Y").to_euler()
    m = bpy.data.materials.new("mug")
    next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (.35, .18, .07, 1)
    ob.data.materials.append(m)
    return ob


def light(kind, sun, sky):
    """sun: elevation, bearing from his front, power; its colour; the sky's colour and power"""
    (el, az, power), warm, col, amb = {
        "sun": ((38, -40, 4.6), (1, .95, .88), (.42, .52, .70, 1), .85), "shade": ((20, 170, 0), (1, 1, 1), (.44, .56, .78, 1), 1.0),
        "lodge": ((24, 40, 2.0), (1, .62, .32), (.42, .33, .25, 1), .75), "back": ((22, 168, 5.0), (1, .95, .88), (.42, .52, .70, 1), .8)}[kind]
    e, a = np.radians(el), np.radians(az)
    d = Vector((np.sin(a) * np.cos(e), -np.cos(a) * np.cos(e), np.sin(e)))
    sun.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    sun.data.energy, sun.data.color = power, warm
    sky.inputs[0].default_value, sky.inputs[1].default_value = col, amb


def wait_for_the_game():
    """the GPU is the player's first: no picture is started while the game runs on this PC"""
    if os.name != "nt":
        return
    while "snowboardanywhere.exe" in subprocess.run(["tasklist"], capture_output=True, text=True).stdout.lower():
        time.sleep(5)


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

    def get(k, d):
        return args[args.index(k) + 1] if k in args else d
    only, size, tag = get("--only", ",".join(SHOTS)).split(","), int(get("--size", "700")), get("--tag", "")
    sc = bpy.context.scene
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 24
    sc.view_settings.view_transform = "AgX"
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.angle = np.radians(1.5)
    snow = bpy.data.meshes.new("snow")
    snow.from_pydata([(-90, -90, 0), (90, -90, 0), (90, 90, 0), (-90, 90, 0)], [], [(0, 1, 2, 3)])
    sm = bpy.data.materials.new("snow")
    next(n for n in sm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (.80, .84, .90, 1)
    snow.materials.append(sm)
    for o in (cam, sun, bpy.data.objects.new("snow", snow)):
        sc.collection.objects.link(o)
    sc.camera = cam
    sc.world = sc.world or bpy.data.worlds.new("w")
    sky = next(n for n in sc.world.node_tree.nodes if n.type == "BACKGROUND")
    mats = [material(k) for k in ("Skin", "Coat", "Locks")]
    made, last = [], None
    for name in only:
        pose, lod, at, to, lens, (w, h), lit = SHOTS[name]
        if last != (pose, lod):
            for o in made:
                bpy.data.objects.remove(o)
            made, last = [build(posed(lod, pose), mats)], (pose, lod)
            if pose in ("seated", "sip", "leaning"):
                made.append(mug(pose))
        light(lit, sun, sky)
        cam.location, cam.data.lens = at, lens
        cam.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        sc.render.resolution_x, sc.render.resolution_y = int(size * w), int(size * h)
        sc.render.filepath = os.path.join(OUT, f"{tag}{name}.png")
        wait_for_the_game()
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
