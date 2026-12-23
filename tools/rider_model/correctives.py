"""
Corrective shape keys for the knees, hips and shoulders, and the formula that drives them (bpy).

Linear blend skinning loses volume where a limb bends: the baggy pants pinched into a lumpy bag in the deep carve and
the tucked grab, and behind a deep knee the cloth folded through itself into shards. Each key is a target shape at
the joint's full bend minus the linear skinning there, taken back into the bind pose through the vertex's blended skin
matrix, so adding it before linear skinning gives the target at that bend:
    hips:  dual quaternion skinning, which keeps the volume
    shoulders (the jacket's, the arm raised SHOULDER_FULL degrees out to the side): dual quaternion skinning, so the
           cap keeps its volume and the armpit folds instead of tearing, plus a shrug: the top of the shoulder and the
           collar's side lift up to SHRUG m, so the shoulder line rounds and rises with the arm (there is no clavicle)
    knees: each vertex kept at its bind distance from the leg's axis, along its bind direction from the axis turned by
           its own blended rotation. Linear skinning pulls the cloth behind the knee along a chord, through the axis
           and inside out; this keeps every vertex on its own side, so nothing turns inside out.

Driving them (the Unity step does this each frame from the bone rotations; drive() below is the same formula):

    knee:  value = clamp01(angle(thigh, shin) / KNEE_FULL)
           thigh = the UpLeg bone's direction (hip to knee), shin = the Leg bone's (knee to ankle), in any one frame
    hip:   value = clamp01(flex / HIP_FULL),  flex = atan2(t.forward, -t.up)
           t = the thigh direction in the Hips bone's frame (Unity bind frame: up +y, forward +z), so a thigh straight
           down is 0, forward is positive and back is negative (clamped to 0)
    shoulder: value = clamp01((elevation - SHOULDER_FROM) / (SHOULDER_FULL - SHOULDER_FROM))
           elevation = angle(a, down) in degrees, a = the upper arm's direction (shoulder to elbow) in the Spine2 bone's
           frame, down = its bind direction there (straight down, Unity -y): out to the side, forward or up all count
"""
import math

import bpy
import numpy as np
from mathutils import Matrix, Vector

import grip
import kit_shapes as K
import rider_parts as R

KNEE_FULL, HIP_FULL = 110.0, 90.0  # degrees: the bend each key is made at
SHOULDER_FROM, SHOULDER_FULL = 20.0, 130.0  # degrees of arm elevation: the shoulder keys start, and are made at
SHRUG = 0.022  # m: how far the top of the shoulder rises at full elevation
MAX_MOVE = 0.06
CREASE_GAP = 0.004  # m: the thigh's and the shin's cloth either side of the crease behind a bent knee
KEYS = {  # key: (bone, axis, degrees); in the bind pose's frame a knee bends the shin back (+y), a hip the thigh forward
    "Knee_L": ("LeftLeg", "X", KNEE_FULL), "Knee_R": ("RightLeg", "X", KNEE_FULL),
    "Hip_L": ("LeftUpLeg", "X", -HIP_FULL), "Hip_R": ("RightUpLeg", "X", -HIP_FULL),
    "Shoulder_L": ("LeftArm", "Y", -SHOULDER_FULL), "Shoulder_R": ("RightArm", "Y", SHOULDER_FULL),  # out to the side
}
SHRUG_OBJECTS = {"Rider_Jacket"}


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
    """each vertex's blended skin matrix (4x4) in the current pose"""
    skin = {pb.name: pb.matrix @ pb.bone.matrix_local.inverted() for pb in rig.pose.bones}
    n = len(ob.data.vertices)
    m = np.zeros((n, 4, 4))
    names = {g.index: g.name for g in ob.vertex_groups if g.name in skin}
    for v in ob.data.vertices:
        for g in v.groups:
            if g.group in names:
                m[v.index] += g.weight * np.array(skin[names[g.group]])
    return m


def _radial(ob, m, rig, shin):
    """
    the knee target: each vertex of the bent leg (between the thigh's middle and the shin's) at its bind distance from
    the leg's axis (the vertical line through the hip, knee and ankle), along its bind offset turned by its blended
    rotation, from its axis point moved by its blended skin; elsewhere linear skinning as is. Then the crease: cloth
    behind a deep knee would pass through the cloth of the other segment, so a thigh vertex is kept on the thigh's
    side of the plane that halves the bend, a shin vertex on the shin's, CREASE_GAP apart
    """
    co = np.empty(len(ob.data.vertices) * 3)
    ob.data.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    knee = R.J[R.B[shin]]
    axis = np.stack([np.full(len(co), knee[0]), np.full(len(co), knee[1]), co[:, 2]], axis=1)
    off = co - axis
    side = np.sign(co[:, 0]) == np.sign(knee[0])
    zone = side & (co[:, 2] > knee[2] - 0.22) & (co[:, 2] < knee[2] + 0.22)
    rot = m[:, :3, :3]
    lbs = np.einsum("nij,nj->ni", rot, co) + m[:, :3, 3]
    a = np.einsum("nij,nj->ni", rot, axis) + m[:, :3, 3]
    turned = np.einsum("nij,nj->ni", rot, off)
    scale = np.linalg.norm(off, axis=1) / np.maximum(np.linalg.norm(turned, axis=1), 1e-9)
    target = a + turned * scale[:, None]
    pb = rig.pose.bones[shin]
    down, bent = np.array([0.0, 0.0, -1.0]), np.array((pb.tail - pb.head).normalized())
    n = -(down + bent) / np.linalg.norm(down + bent)  # + toward the thigh's side
    index = lambda name: ob.vertex_groups[name].index if name in ob.vertex_groups else -1
    upper, lower = index(R.BONES[R.PARENT[R.B[shin]]]), index(shin)
    w_up, w_low = np.zeros(len(co)), np.zeros(len(co))
    for v in ob.data.vertices:
        for g in v.groups:
            if g.group == upper:
                w_up[v.index] = g.weight
            elif g.group == lower:
                w_low[v.index] = g.weight
    s = (target - np.array(pb.head)) @ n
    thigh = w_up >= w_low
    push = np.where(thigh, np.minimum(s - CREASE_GAP, 0), np.maximum(s + CREASE_GAP, 0)) * (off[:, 1] > 0)  # behind
    target = target - push[:, None] * n
    return np.where(zone[:, None], target, lbs)


def _shrug(ob, side):
    """0 to 1 over the top of one shoulder: from the side of the collar out over the cap, fading down the arm"""
    co = np.empty(len(ob.data.vertices) * 3)
    ob.data.vertices.foreach_get("co", co)
    x, z = co[0::3] * side, co[2::3]
    return R.smoothstep(0.05, 0.14, x) * R.smoothstep(1.30, 1.44, z) * (1 - R.smoothstep(0.24, 0.30, x))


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
            bpy.context.view_layer.update()
            m = _blended_linear(ob, rig)
            if key.startswith("Knee"):
                target = _radial(ob, m, rig, bone)
            else:
                mod.use_deform_preserve_volume = True
                target = _evaluated(ob)
                mod.use_deform_preserve_volume = False
            delta = target - lin
            if np.abs(delta).max() < min_move:
                continue
            moved = np.linalg.norm(delta, axis=1) > 1e-5
            rest_delta = np.zeros_like(delta)
            rest_delta[moved] = np.linalg.solve(m[moved, :3, :3], delta[moved][:, :, None])[:, :, 0]
            if key.startswith("Shoulder") and ob.name in SHRUG_OBJECTS:
                rest_delta[:, 2] += SHRUG * _shrug(ob, 1 if key.endswith("L") else -1)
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


def add_grips(objects):
    """the hands' keys Grip_L and Grip_R: open to hold a board (grip.py)"""
    for ob in objects:
        co = np.empty(len(ob.data.vertices) * 3)
        ob.data.vertices.foreach_get("co", co)
        co = co.reshape(-1, 3)
        side = np.sign(co[:, 0])
        q = co * np.stack([side, np.ones(len(co)), np.ones(len(co))], axis=1)
        q = grip.opened(q - K.HAND, "Mitt" in ob.name) + K.HAND
        q[:, 0] *= side
        if ob.data.shape_keys is None:
            ob.shape_key_add(name="Basis", from_mix=False)
        for key, s in (("Grip_L", 1), ("Grip_R", -1)):
            ob.shape_key_add(name=key, from_mix=False).data.foreach_set("co", np.where((side == s)[:, None], q, co).ravel())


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
        chest = P["Spine2"].matrix.to_3x3() @ P["Spine2"].bone.matrix_local.to_3x3().inverted()
        a = chest.inverted() @ direction(s + "Arm")  # in the bind frame, where the arm hangs straight down
        elevation = math.degrees(a.angle(Vector((0, 0, -1)), 0.0))
        out["Shoulder_" + side] = min(max((elevation - SHOULDER_FROM) / (SHOULDER_FULL - SHOULDER_FROM), 0.0), 1.0)
    return out


def drive(rig, objects, gripping=0.0):
    """set every object's corrective keys from the current pose, and the right hand's grip"""
    v = values(rig)
    v["Grip_R"] = gripping
    for ob in objects:
        keys = ob.data.shape_keys
        if keys is None:
            continue
        for kb in keys.key_blocks[1:]:
            kb.value = v.get(kb.name, 0.0)
    return v
