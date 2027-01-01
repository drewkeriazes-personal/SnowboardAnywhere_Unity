"""Renders while modelling: numpy meshes with a colour a vertex, in a soft studio light, from fixed views, on one sheet."""
import math
import os

import bpy
import numpy as np
from mathutils import Vector

VIEWS = {"front": (0, 2, .75), "quarter": (-38, 2, .75), "side": (-90, 2, .75), "quarter_l": (38, 2, .75), "selfie": (0, 10, .42),
         "back": (180, 5, .75), "top": (-25, 40, .75)}


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name, rough=.5, sss=0.0, alpha=None, metal=0.0, coat=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    a = m.node_tree.nodes.new("ShaderNodeVertexColor")
    a.layer_name = "Color"
    m.node_tree.links.new(a.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Coat Weight"].default_value = coat
    if sss:
        b.inputs["Subsurface Weight"].default_value = sss
        b.inputs["Subsurface Radius"].default_value = (.008, .003, .0015)
        b.inputs["Subsurface Scale"].default_value = 1.0
    if alpha:
        img = bpy.data.images.load(alpha)
        img.colorspace_settings.name = "Non-Color"
        t, uv, mul = (m.node_tree.nodes.new(k) for k in ("ShaderNodeTexImage", "ShaderNodeUVMap", "ShaderNodeMixRGB"))
        t.image, uv.uv_map = img, "UVMap"
        m.node_tree.links.new(uv.outputs["UV"], t.inputs["Vector"])
        m.node_tree.links.new(t.outputs["Alpha"], b.inputs["Alpha"])
        mul.blend_type, mul.inputs[0].default_value = "MULTIPLY", 1
        m.node_tree.links.new(a.outputs["Color"], mul.inputs[1])
        m.node_tree.links.new(t.outputs["Color"], mul.inputs[2])
        m.node_tree.links.new(mul.outputs["Color"], b.inputs["Base Color"])
    return m


def add(name, v, f, rgb, mat, uv=None, n=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata(np.asarray(v).tolist(), [], np.asarray(f).tolist())
    me.shade_smooth()
    c = np.ones((len(v), 4))
    c[:, :3] = rgb
    me.color_attributes.new("Color", "FLOAT_COLOR", "POINT").data.foreach_set("color", c.ravel())
    if uv is not None:
        me.uv_layers.new(name="UVMap").data.foreach_set("uv", np.asarray(uv)[np.asarray(f).ravel()].ravel())
    if n is not None:
        me.normals_split_custom_set_from_vertices(np.asarray(n).tolist())
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def studio():
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            for d in prefs.devices:
                d.use = True
            sc.cycles.device = "GPU"
            break
        except TypeError:
            continue
    sc.cycles.samples, sc.cycles.use_denoising = 48, True
    sc.cycles.transparent_max_bounces = 24
    sc.view_settings.view_transform = "AgX"
    w = bpy.data.worlds.new("w")
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (.35, .40, .48, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = .45
    sc.world = w
    for name, at, power, size, col in (("key", (-.9, -1.3, 2.5), 26, .6, (1, .93, .85)), ("rim", (1.1, .9, 2.2), 9, .5, (.8, .9, 1)),
                                       ("fill", (1.2, -1.3, 1.6), 5, 1.2, (1, .9, .8))):
        l = bpy.data.lights.new(name, "AREA")
        l.energy, l.size, l.color = power, size, col
        o = bpy.data.objects.new(name, l)
        o.location = at
        o.rotation_euler = (Vector((0, 0, 1.70)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(o)


def shoot(path, views, at=(0, -.01, 1.705), size=(560, 680), high=.30):
    """the views side by side in one PNG; `high` the metres a view shows top to bottom"""
    from PIL_free import join
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = size
    cam = bpy.data.cameras.new("c")
    o = bpy.data.objects.new("c", cam)
    sc.collection.objects.link(o)
    sc.camera = o
    out = []
    for k in views:
        turn, up, far = VIEWS[k] if isinstance(k, str) else k
        a, e = math.radians(turn), math.radians(up)
        d = Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * (far * high / .30)
        o.location = Vector(at) + d
        o.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
        cam.sensor_fit = "VERTICAL"
        cam.angle = 2 * math.atan(high / 2 / d.length)
        sc.render.filepath = f"{path}.{len(out)}.png"
        bpy.ops.render.render(write_still=True)
        out.append(sc.render.filepath)
    join(out, path)
    for f in out:
        os.remove(f)
