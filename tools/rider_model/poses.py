"""
Pose the rider's armature as the game does, for the renders and the deformation checks (render_rider.py).

FK is RiderView.ApplyFK with the angles of Poses.cs (three.js Euler angles in degrees); the legs, and the front hand on
a grab, are solved by a two-bone IK to the bindings as RiderIK does on the snow. three.js's frame maps to Blender's by
the proper rotation blender = (-x, z, y), so a three.js rotation q becomes M q M^T.
"""
import math

import numpy as np
from mathutils import Matrix, Vector

import rider_parts as R

M3 = Matrix(((-1, 0, 0), (0, 0, 1), (0, 1, 0)))


def three_euler(x, y, z, yxz=False):
    """a three.js Euler (degrees) as a rotation in Blender's frame"""
    rx = Matrix.Rotation(math.radians(x), 3, "X")
    ry = Matrix.Rotation(math.radians(y), 3, "Y")
    rz = Matrix.Rotation(math.radians(z), 3, "Z")
    q = ry @ rx @ rz if yxz else rx @ ry @ rz
    return M3 @ q @ M3.transposed()


def three_point(x, y, z):
    return Vector((-x, z, y))


# Poses.cs, PoseTable Board: hipsY, hipsRot, torso, head, lShoulder, rShoulder, lElbow, rElbow, lHip, rHip, lKnee, rKnee
BOARD = {
    "neutral": (0.92, (4, -90, 0), (8, 45, 0), (-6, 40, 0), (10, 0, -55), (10, 0, 55), 25, 25),
    "tuck": (0.68, (12, -90, 0), (45, 40, 0), (-35, 45, 0), (60, 0, -20), (60, 0, 20), 90, 90),
    "carveToeDeep": (0.56, (10, -90, 0), (-24, 50, 0), (-22, 50, 0), (50, 0, -30), (35, 0, 30), 15, 40),
    "carveHeelDeep": (0.54, (0, -90, 0), (26, 35, 0), (14, 35, 0), (50, 0, -25), (35, 0, 20), 25, 35),
    "squat": (0.3, (22, -90, 0), (18, 45, 0), (-30, 45, 0), (70, 0, -25), (70, 0, 25), 20, 20),
    "air": (0.78, (0, -90, 0), (10, 40, 0), (-15, 40, 0), (-40, 0, -110), (-40, 0, 110), 20, 20),
    # not in the game's table: the stress poses and the tucked grab Drew asked to see (knees to the chest, the front
    # hand on the toe edge by IK, the back arm out)
    "armsUp": (0.92, (0, -90, 0), (0, 45, 0), (0, 40, 0), (0, 0, -165), (0, 0, 165), 10, 10),
    "tuckGrab": (0.30, (30, -90, 0), (70, 50, 0), (-55, 45, 0), (60, 0, -30), (-30, 0, 100), 40, 20),
}
RELAXED = dict(lShoulder=(0, 0, -10), rShoulder=(0, 0, 10), elbow=12, knee=8)  # a relaxed stand, knees soft

# Bindings (RiderRig.Snowboard, regular stance): (z along the board, yaw) in three.js; the ankle anchor 4 cm toward
# the heel edge and ANKLE_H + 1 cm above the 2.5 cm-high baseplate, the boot's toe turned to the toe edge
BINDINGS = {"LeftFoot": (-0.28, 15.0), "RightFoot": (0.30, -6.0)}


def binding_ankle(foot):
    z, ang = BINDINGS[foot]
    a = math.radians(ang)
    pos = three_point(-0.04 * math.cos(a), 0.025 + 0.01 + R.ANKLE_H, z + 0.04 * math.sin(a))
    rot = three_euler(0, ang - 90, 0)
    return pos, rot


def _fk_locals(p):
    hipsY, hips, torso, head, ls, rs, le, re = p
    L = {b: Matrix.Identity(3) for b in R.BONES}
    L["Hips"] = three_euler(-hips[0], hips[1], hips[2], yxz=True)
    for b, s in (("Spine", 0.4), ("Spine1", 0.3), ("Spine2", 0.3)):
        L[b] = three_euler(-torso[0] * s, torso[1] * s, torso[2] * s)
    L["Neck"] = three_euler(-head[0] * 0.4, head[1] * 0.4, head[2] * 0.4)
    L["Head"] = three_euler(-head[0] * 0.6, head[1] * 0.6, head[2] * 0.6)
    L["LeftArm"], L["RightArm"] = three_euler(*ls), three_euler(*rs)
    L["LeftForeArm"], L["RightForeArm"] = three_euler(le, 0, 0), three_euler(re, 0, 0)
    return hipsY, L


def _world(hipsY, L):
    """each bone's world rotation (rest frames taken as identity, as the game's are) and joint position"""
    W, P = {}, {}
    for i, b in enumerate(R.BONES):
        par = R.PARENT[i]
        if par is None:
            W[b] = L[b]
            P[b] = Vector((0, 0, hipsY))
        else:
            pb = R.BONES[par]
            W[b] = W[pb] @ L[b]
            P[b] = P[pb] + W[pb] @ Vector(R.J[i] - R.J[par])
    return W, P


def _frame(d, bend):
    d = d.normalized()
    b = (bend - d * bend.dot(d)).normalized()
    return Matrix((d, b, d.cross(b))).transposed()


def two_bone(root, target, l1, l2, hint, rest_bend):
    """world rotations of the upper and lower bone that put the end on `target`, the middle joint toward `hint`"""
    axis = target - root
    d = min(axis.length, (l1 + l2) * 0.999)
    axis.normalize()
    x = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
    h = math.sqrt(max(l1 * l1 - x * x, 0.0))
    perp = (hint - axis * hint.dot(axis)).normalized()
    mid = root + axis * x + perp * h
    end = root + axis * d
    rest = _frame(Vector((0, 0, -1)), rest_bend).transposed()
    return _frame(mid - root, hint) @ rest, _frame(end - mid, hint) @ rest


# RiderView.Settle's knee poles: where the pelvis faces plus the board's nose times (toeIn -/+ bow), the front knee
# bowed back toward the back one and the back knee forward; a deep toeside lean drives both toward the nose
KNEE_BOW, KNEE_TOE_IN, DEEP_FROM, LEAN_MAX = 0.25, 2.5, 0.3, 1.05
NOSE = Vector((0, -1, 0))  # the board's nose (three.js -z)


def knee_poles(chest, lean_deg):
    lean = math.radians(lean_deg)
    t = min(max((lean - DEEP_FROM) / (LEAN_MAX - DEEP_FROM), 0.0), 1.0)
    toe_in = KNEE_TOE_IN * t * t * (3 - 2 * t) if lean > 0 else 0.0
    return (chest + NOSE * (toe_in - KNEE_BOW)).normalized(), (chest + NOSE * (toe_in + KNEE_BOW)).normalized()


# the shoulder checks, standing relaxed: (left arm, right arm, elbow) as Blender rotations of the arms from the bind
# pose (hanging down); the right side mirrors the left
_Ry, _Rx, _Rz = (lambda d: Matrix.Rotation(math.radians(d), 3, "Y")), (lambda d: Matrix.Rotation(math.radians(d), 3, "X")), \
    (lambda d: Matrix.Rotation(math.radians(d), 3, "Z"))
ARM_CHECKS = {
    "armsOut": (_Ry(-90), _Ry(90), _Rx(0)),  # level, out to the sides
    "armsUpHigh": (_Ry(-165), _Ry(165), _Rx(0)),
    "armsCross": (_Rz(-35) @ _Rx(-80), _Rz(35) @ _Rx(-80), _Rx(-35)),  # reaching forward across the chest
}

HEAD_CHECKS = {"headTurned": (_Rz(20), _Rz(45)), "headUp": (_Rx(-12), _Rx(-18)), "headTucked": (_Rx(12), _Rx(14))}  # (neck, head)


def solve(name, lean_deg=0.0):
    """{bone: local rotation (3x3, rest = identity)} and the hips' height for a named pose at a lean (degrees, + toeside)"""
    if name in HEAD_CHECKS:
        hipsY, L, _ = solve("relaxed")
        L["Neck"], L["Head"] = HEAD_CHECKS[name]
        return hipsY, L, False
    if name in ARM_CHECKS:
        hipsY, L, _ = solve("relaxed")
        L["LeftArm"], L["RightArm"], elbow = ARM_CHECKS[name]
        L["LeftForeArm"] = L["RightForeArm"] = elbow
        return hipsY, L, False
    if name == "relaxed":
        L = {b: Matrix.Identity(3) for b in R.BONES}
        L["LeftArm"], L["RightArm"] = three_euler(*RELAXED["lShoulder"]), three_euler(*RELAXED["rShoulder"])
        L["LeftForeArm"] = L["RightForeArm"] = three_euler(RELAXED["elbow"], 0, 0)
        a = math.radians(RELAXED["knee"])  # thigh forward by a, shin back by a, the foot flat: the hips drop to match
        for up, low, foot in (("LeftUpLeg", "LeftLeg", "LeftFoot"), ("RightUpLeg", "RightLeg", "RightFoot")):
            L[up], L[low], L[foot] = (Matrix.Rotation(-a, 3, "X"), Matrix.Rotation(2 * a, 3, "X"),
                                      Matrix.Rotation(-a, 3, "X"))
        drop = (0.44 + 0.42) * (1 - math.cos(a))
        return R.J[0][2] - drop, L, False
    hipsY, L = _fk_locals(BOARD[name])
    W, P = _world(hipsY, L)
    chest = W["Hips"] @ Vector((0, -1, 0))
    for (up, low, foot), hint in zip((("LeftUpLeg", "LeftLeg", "LeftFoot"), ("RightUpLeg", "RightLeg", "RightFoot")),
                                     knee_poles(chest, lean_deg)):
        pos, rot = binding_ankle(foot)
        wu, wl = two_bone(P[up], pos, 0.44, 0.42, hint, Vector((0, -1, 0)))
        W[up], W[low], W[foot] = wu, wl, rot
    if name == "tuckGrab":  # the front hand on the toe edge between the bindings
        target = three_point(0.15, 0.15, -0.12)  # the wrist, the mitten's palm over the edge
        print("grab reach", round((target - P["LeftArm"]).length, 3), "of", 0.54)
        hint = Vector((-0.1, -0.6, 0.8)).normalized()  # the elbow out toward the nose and up
        wa, wf = two_bone(P["LeftArm"], target, 0.28, 0.26, hint, Vector((0, 1, 0)))
        W["LeftArm"], W["LeftForeArm"], W["LeftHand"] = wa, wf, wf
    out = {}
    for i, b in enumerate(R.BONES):
        par = R.PARENT[i]
        out[b] = W[b] if par is None else W[R.BONES[par]].transposed() @ W[b]
    return hipsY, out, True


def apply(rig, name, lean_deg=0.0):
    """pose the armature object `rig`; returns True when the pose stands on the board (False: standing on the snow)"""
    hipsY, L, on_board = solve(name, lean_deg)
    for pb in rig.pose.bones:
        rest = pb.bone.matrix_local.to_3x3()
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (rest.transposed() @ L[pb.name] @ rest).to_quaternion()
        pb.location = (0, 0, 0)
    hips = rig.pose.bones["Hips"]
    rest = hips.bone.matrix_local.to_3x3()
    hips.location = rest.transposed() @ Vector((0, 0, hipsY - R.J[0][2]))
    return on_board


def rest(rig):
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)


def pose_names():
    return list(BOARD)


def ankle_targets():
    return {f: np.array(binding_ankle(f)[0]) for f in BINDINGS}
