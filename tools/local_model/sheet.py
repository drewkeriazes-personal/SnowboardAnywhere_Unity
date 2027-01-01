"""The finished model as the file has it, in Cycles: whole from three sides, then his face and hands close."""
import os

import bpy
import numpy as np

import look as L


def _node(m, kind, **set_):
    n = m.node_tree.nodes.new(kind)
    for k, v in set_.items():
        setattr(n, k, v)
    return n


def dress(ob, out, scene):
    """the game's maps on a mesh, as the shader reads them"""
    m = ob.data.materials[0]
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    link = m.node_tree.links.new
    def image(name, data):
        i = bpy.data.images.load(os.path.join(out, name + ".png"), check_existing=True)
        i.colorspace_settings.name = "Non-Color" if data else "sRGB"
        i.alpha_mode = "CHANNEL_PACKED"  # their alpha is data too
        return _node(m, "ShaderNodeTexImage", image=i)
    if ob.name.startswith("Hair"):
        t, a, mul = image("Local_Locks", True), _node(m, "ShaderNodeVertexColor", layer_name="Color"), _node(m, "ShaderNodeVectorMath",
            operation="MULTIPLY")
        link(a.outputs[0], mul.inputs[0])
        link(a.outputs[0], mul.inputs[1])
        by = _node(m, "ShaderNodeVectorMath", operation="MULTIPLY")
        link(mul.outputs[0], by.inputs[0])
        link(t.outputs[0], by.inputs[1])
        bright = _node(m, "ShaderNodeVectorMath", operation="SCALE")
        bright.inputs["Scale"].default_value = 1.9
        link(by.outputs[0], bright.inputs[0])
        link(bright.outputs[0], b.inputs["Base Color"])
        link(t.outputs[1], b.inputs["Alpha"])
        b.inputs["Roughness"].default_value = .45
        return
    c, n, k = image(f"Local_{scene}_Color", False), image(f"Local_{scene}_Normal", True), image(f"Local_{scene}_Mask", True)
    split, inv, nm = _node(m, "ShaderNodeSeparateColor"), _node(m, "ShaderNodeMath", operation="SUBTRACT"), _node(m, "ShaderNodeNormalMap")
    inv.inputs[0].default_value = 1
    link(k.outputs[0], split.inputs[0])
    link(split.outputs[1], inv.inputs[1])
    link(inv.outputs[0], b.inputs["Roughness"])
    link(c.outputs[0], b.inputs["Base Color"])
    link(n.outputs[0], nm.inputs["Color"])
    link(nm.outputs[0], b.inputs["Normal"])
    if ob.name.startswith("Lens"):
        b.inputs["Metallic"].default_value = .9
    else:
        link(k.outputs[1], b.inputs["Subsurface Weight"])
        b.inputs["Subsurface Radius"].default_value, b.inputs["Subsurface Scale"].default_value = (.008, .003, .0015), .6


def shoot(s, meshes, out, path):
    for o in meshes:
        dress(o, out, s.name)
    L.studio()
    up = np.array([0, 0, s.pose.lift])
    head, hands = s.pose.carry("Head", np.array([0, -.03, 1.70])) + up, [(s.pose.P[k] + s.pose.P[k[:-4] + "Middle2"]) / 2
        + up for k in ("LeftHand", "RightHand")]
    mid = (head + s.pose.P["Hips"] + up) / 2 - [0, .12, .12]
    turn = np.degrees(np.arctan2(-s.pose.W["Head"][0, 1], s.pose.W["Head"][1, 1]))
    L.shoot(path + ".a.png", [(0, 6, 2.4), (-52, 10, 2.4), (52, 10, 2.4), (150, 14, 2.4)], at=tuple(mid), size=(620, 860), high=1.62)
    L.shoot(path + ".b.png", [(turn, 2, .8), (turn - 40, 3, .8), (turn - 88, 3, .8), (turn + 40, 4, .8)], at=tuple(head), size=(620, 720),
        high=.34)
    L.shoot(path + ".c.png", [(25, 20, .8), (-60, 20, .8)], at=tuple(hands[0]), size=(620, 480), high=.26)
    L.shoot(path + ".d.png", [(-25, 20, .8), (60, 20, .8)], at=tuple(hands[1]), size=(620, 480), high=.26)
