"""
Corrective shape keys for the knees and hips, and the formula that drives them (bpy).

Linear blend skinning loses volume where a limb bends: the baggy pants pinched into a lumpy bag in the deep carve and
the tucked grab. Each key here is the difference between dual quaternion skinning (which keeps the volume) and linear
skinning at the joint's full bend, taken back into the bind pose through the vertex's blended skin matrix, so adding
it before linear skinning gives the volume-kept shape at that bend.

Driving them (the Unity step does this each frame from the bone rotations; drive() below is the same formula):

    knee:  value = clamp01(angle(thigh, shin) / KNEE_FULL)
           thigh = the UpLeg bone's direction (hip to knee), shin = the Leg bone's (knee to ankle), in any one frame
    hip:   value = clamp01(flex / HIP_FULL),  flex = atan2(t.forward, -t.up)
           t = the thigh direction in the Hips bone's frame (Unity bind frame: up +y, forward +z), so a thigh straight
           down is 0, forward is positive and back is negative (clamped to 0)
"""
import math

import bpy
import numpy as np
from mathutils import Matrix

KNEE_FULL, HIP_FULL = 110.0, 90.0  # degrees: the bend each key is made at
MAX_MOVE = 0.06
KEYS = {  # key: (bone, axis, degrees); in the bind pose's frame a knee bends the shin back (+y), a hip the thigh forward
    "Knee_L": ("LeftLeg", "X", KNEE_FULL), "Knee_R": ("RightLeg", "X", KNEE_FULL),
    "Hip_L": ("LeftUpLeg", "X", -HIP_FULL), "Hip_R": ("RightUpLeg", "X", -HIP_FULL),
}


def _rest_pose(rig):
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)


def _bend(rig, bone, axis, degrees):
    pb = rig.pose.bones[bone]
    rest = pb.bone.matrix_local.to_3x3()
    world = Matrix.Rotation(math.radians(degrees), 3, axis)
    pb.rotation_quaternion = (rest.transposed() @ world @ rest).to_quaternion()


def _evaluated(ob):
    bpy.context.view_layer.update()
    e = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    me = e.to_mesh()
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    e.to_mesh_clear()
    return co.reshape(-1, 3)


def _blended_linear(ob, rig):
    """each vertex's blended skin matrix (3x3 part) in the current pose"""
    skin = {pb.name: (pb.matrix @ pb.bone.matrix_local.inverted()).to_3x3() for pb in rig.pose.bones}
    n = len(ob.data.vertices)
    m = np.zeros((n, 3, 3))
    names = {g.index: g.name for g in ob.vertex_groups if g.name in skin}
    for v in ob.data.vertices:
        for g in v.groups:
            if g.group in names:
                m[v.index] += g.weight * np.array(skin[names[g.group]])
    return m


def add(rig, objects, min_move=0.001):
    """add the keys to every object a bend moves by more than `min_move` (m); returns {object: [keys]}"""
    made = {}
    for key, (bone, axis, deg) in KEYS.items():
        _rest_pose(rig)
        _bend(rig, bone, axis, deg)
        for ob in objects:
            mod = next(m for m in ob.modifiers if m.type == "ARMATURE")
            mod.use_deform_preserve_volume = False
            lin = _evaluated(ob)
            mod.use_deform_preserve_volume = True
            dq = _evaluated(ob)
            mod.use_deform_preserve_volume = False
            delta = dq - lin
            if np.abs(delta).max() < min_move:
                continue
            bpy.context.view_layer.update()
            m = _blended_linear(ob, rig)
            moved = np.linalg.norm(delta, axis=1) > 1e-5
            rest_delta = np.zeros_like(delta)
            rest_delta[moved] = np.linalg.solve(m[moved], delta[moved][:, :, None])[:, :, 0]
            size = np.linalg.norm(rest_delta, axis=1, keepdims=True)  # a guard: no corrective moves cloth over 6 cm
            rest_delta *= np.minimum(1.0, MAX_MOVE / np.maximum(size, 1e-9))
            if ob.data.shape_keys is None:
                ob.shape_key_add(name="Basis", from_mix=False)
            sk = ob.shape_key_add(name=key, from_mix=False)
            base = np.empty(len(ob.data.vertices) * 3)
            ob.data.vertices.foreach_get("co", base)
            sk.data.foreach_set("co", (base.reshape(-1, 3) + rest_delta).ravel())
            made.setdefault(ob.name, []).append(key)
    _rest_pose(rig)
    return made


def values(rig):
    """{key: value} from the posed armature, by the formula in the module docstring"""
    bpy.context.view_layer.update()
    P = {pb.name: pb for pb in rig.pose.bones}

    def direction(name):
        pb = P[name]
        return (pb.tail - pb.head).normalized()

    out = {}
    for side in ("L", "R"):
        s = "Left" if side == "L" else "Right"
        thigh, shin = direction(s + "UpLeg"), direction(s + "Leg")
        knee = math.degrees(thigh.angle(shin, 0.0))
        out["Knee_" + side] = min(max(knee / KNEE_FULL, 0.0), 1.0)
        hips = P["Hips"].matrix.to_3x3() @ P["Hips"].bone.matrix_local.to_3x3().inverted()  # rest frame to posed
        t = hips.inverted() @ thigh  # Blender bind frame: up +z, forward -y
        flex = math.degrees(math.atan2(-t.y, -t.z))
        out["Hip_" + side] = min(max(flex / HIP_FULL, 0.0), 1.0)
    return out


def drive(rig, objects):
    """set every object's corrective keys from the current pose"""
    v = values(rig)
    for ob in objects:
        keys = ob.data.shape_keys
        if keys is None:
            continue
        for kb in keys.key_blocks[1:]:
            kb.value = v.get(kb.name, 0.0)
    return v
