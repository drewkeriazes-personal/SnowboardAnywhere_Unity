"""
Pose the rider's armature as the game does, for the renders and the deformation checks (render_rider.py).

FK is RiderView.ApplyFK with the angles of Poses.cs (three.js Euler angles in degrees); the legs, and the front hand on
a grab, are solved by a two-bone IK to the bindings as RiderIK does on the snow. three.js's frame maps to Blender's by
the proper rotation blender = (-x, z, y), so a three.js rotation q becomes M q M^T.
"""
import math

import numpy as np
from mathutils import Matrix, Vector

import grip
import rider_parts as R
import shoulder
import stance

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
    "crouch": (0.55, (8, -90, 0), (30, 45, 0), (-25, 45, 0), (-30, 0, -60), (-30, 0, 60), 40, 40),
    "squat": (0.3, (22, -90, 0), (18, 45, 0), (-30, 45, 0), (70, 0, -25), (70, 0, 25), 20, 20),
    "air": (0.78, (0, -90, 0), (10, 40, 0), (-15, 40, 0), (-40, 0, -110), (-40, 0, 110), 20, 20),
    "grab": (0.60, (10, -90, 0), (40, 40, 10), (-30, 40, 0), (30, 0, -40), (80, 0, 30), 30, 10),
    "land": (0.50, (8, -90, 0), (35, 45, 0), (-25, 45, 0), (20, 0, -50), (20, 0, 50), 60, 60),
    "pressTail": (0.92, (2, -90, -20), (-2, 50, 0), (-12, 45, 0), (15, 0, -112), (-25, 0, 128), 15, 25),
    "pressNose": (0.92, (6, -90, 20), (12, 40, 0), (-14, 40, 0), (-25, 0, -128), (15, 0, 112), 25, 15),
    # BalanceBody's arms going round as he loses it, at the two ends of the circle: one high ahead, the other low behind
    "windmill": (0.84, (4, -90, 0), (8, 45, 0), (-6, 40, 0), (60, 0, -145), (-40, 0, 95), 25, 25),
    "windmillBack": (0.84, (4, -90, 0), (8, 45, 0), (-6, 40, 0), (-40, 0, -95), (60, 0, 145), 25, 25),
    # the hands moved by ARM_IK: a hard carve's inside hand on the snow, both behind the back
    "handDrag": (0.56, (10, -90, 0), (-24, 50, 0), (-22, 50, 0), (50, 0, -30), (35, 0, 30), 15, 40),
    "handsBack": (0.92, (4, -90, 0), (8, 45, 0), (-6, 40, 0), (5, 0, -12), (5, 0, 12), 20, 20),
    # not in the game's table: the stress poses and the tucked grab Drew asked to see (knees to the chest, the front
    # hand on the toe edge by IK, the back arm out)
    "armsUp": (0.92, (0, -90, 0), (0, 45, 0), (0, 40, 0), (0, 0, -165), (0, 0, 165), 10, 10),
    "tuckGrab": (0.30, (45, -90, 0), (70, 50, 0), (-55, 45, 0), (60, 0, -30), (-30, 0, 100), 40, 20),
}
# Poses.cs, standing on the snow, the chest over the feet; the right hand (the skier's both) moved by ARM_IK
STANDING = {
    "carry": (0.97, (3, 0, 0), (4, 0, 0), (-4, 0, 0), (0, 0, -6), (0, 0, 6), 15, 15),
    "carryShoulder": (0.93, (10, 0, 0), (10, 0, 0), (-14, 0, 0), (0, 0, -10), (0, 0, 10), 80, 80),
    "carryCrawl": (0.68, (30, 0, 0), (40, 0, 0), (-45, 0, 0), (60, 0, -10), (30, 0, 10), 30, 30),
    "carrySkis": (0.97, (3, 0, 0), (4, 0, 0), (-4, 0, 0), (0, 0, -6), (0, 0, 6), 15, 15),
    "skiTuck": (0.66, (15, 0, 0), (60, 0, 0), (-50, 0, 0), (75, 0, -10), (75, 0, 10), 110, 110),
    # the ski table's other bends of the legs, and seated on a chair
    "skiNeutral": (0.94, (4, 0, 0), (12, 0, 0), (-8, 0, 0), (35, 0, -15), (35, 0, 15), 50, 50),
    "skiCrouch": (0.55, (8, 0, 0), (35, 0, 0), (-25, 0, 0), (-10, 0, -20), (-10, 0, 20), 40, 40),
    "skiSquat": (0.32, (22, 0, 0), (18, 0, 0), (-30, 0, 0), (70, 0, -15), (70, 0, 15), 20, 20),
    "boardSeated": (0.42, (0, 0, 0), (5, 20, 0), (0, 0, 0), (-20, 0, -15), (-20, 0, 15), 70, 70),
    "skiSeated": (0.42, (0, 0, 0), (5, 0, 0), (0, 0, 0), (-20, 0, -15), (-20, 0, 15), 70, 70),
}
STANDING_LEGS = {  # by FK: the thigh forward and out, and the knee's bend
    "skiTuck": (70, 1.2, 100), "carryCrawl": (35, 0, 95), "skiNeutral": (22, 1.8, 35), "skiCrouch": (80, 1.8, 115),
    "skiSquat": (115, 1.8, 140), "boardSeated": (85, 11, 60), "skiSeated": (85, 3, 60)}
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
    return Vector((0, 0, hipsY)), L


def _world(hips, L):
    """
    each bone's world rotation (rest frames taken as identity, as the game's are) and joint position, the collar bones where the
    arms have them
    """
    W = {}
    for i in R.ORDER:
        b, par = R.BONES[i], R.PARENT[i]
        W[b] = L[b] if par is None else W[R.BONES[par]] @ L[b]
    shoulder.carry(W)
    return W, shoulder.places(W, hips)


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
    return _frame(mid - root, perp) @ rest, _frame(end - mid, perp) @ rest


def _basis(nose, deck_out):
    """GearCarry.Basis: the gear's axes in the chest's frame, three.js"""
    z = -np.array(nose, float) / np.linalg.norm(nose)
    y = np.array(deck_out, float) - z * np.dot(deck_out, z)
    y /= np.linalg.norm(y)
    return np.stack([np.cross(y, z), y, z], axis=1)


GEAR = {  # GearCarry.cs: the gear's axes and place in the chest's frame, and the right hand's grip on it (three.js)
    "carry": (_basis((0, 0.32, -1), (1, 0.18, 0)), (0.262, -0.35, -0.02), grip.hooked((0.1248, 0.011, 0), (-1, 0, 0), (0, -1, 0))),
    "carryShoulder": (_basis((0, 0.45, -1), (1, 0.3, 0)), (0.2, 0.1, 0.12),
                     grip.cupped((0.126, 0.011, -0.42), (-1, 0, 0), (0, -0.94, -0.342))),
    # scrambling, in the upright body's frame
    "carryCrawl": (_basis((0, 0.2, -1), (1, 0.18, 0)), (0.262, -0.23, -0.02), grip.hooked((0.1248, 0.011, 0), (-1, 0, 0), (0, -1, 0))),
    "carrySkis": (_basis((0, -0.3, -1), (1, 0, 0)), (0.2, 0.22, 0), grip.hooked((-0.05, 0, -0.38), (1, 0, 0), (0, -1, 0))),
}
GEAR_POLE = (0.7, -1, 0.4)  # RiderView.Foot HandTo: the elbow out and back, in the chest's frame
ARM_IK = {  # pose: [(side, the bone its frame is of, the hand's place there, the elbow's pole (three.js, right side))]
    "skiTuck": [(s, "Spine2", three_point(k * 0.14, -0.15, -0.38), (0.7, -0.3, 0.6)) for s, k in (("Left", -1), ("Right", 1))],
    "handsBack": [(s, "Spine", three_point(k * 0.02, 0.12, 0.23), (1, -0.2, 0.2)) for s, k in (("Left", -1), ("Right", 1))],
}
WRIST_BEND, WRIST_SHARE, TWIST_MOST = 65.0, 0.4, 130.0  # RiderIK.TurnHand: degrees, and the wrist's part of a twist
ELBOW_POINT = Vector((0, 1, 0))  # RiderIK.TwoBoneArm: the back of the arm is the side its elbow points to


SHOULDER_TWIST = 35.0  # RiderIK.EaseTwist: the most a shoulder turns about its own arm (degrees), the elbow taking the rest


def ease_twist(W, side):
    """the upper arm turned back about its own length to SHOULDER_TWIST, the joints and the forearm where they were"""
    q = (W[side + "Shoulder"].transposed() @ W[side + "Arm"]).to_quaternion()
    twist = _twist(q)
    over = twist - min(max(twist, -SHOULDER_TWIST), SHOULDER_TWIST)
    W[side + "Arm"] = W[side + "Arm"] @ Matrix.Rotation(math.radians(-over), 3, "Z")


def reach(W, P, side, target, pole):
    """one arm put on `target` (world), its elbow toward `pole`"""
    for _ in range(3):  # the shoulder goes with the arm, so the arm is solved again from where that puts it
        wa, wf = two_bone(P[side + "Arm"], target, 0.28, 0.26, pole.normalized(), ELBOW_POINT)
        W[side + "Arm"], W[side + "ForeArm"], W[side + "Hand"] = wa, wf, wf
        shoulder.carry(W)
        P[side + "Arm"] = shoulder.places(W, P["Hips"])[side + "Arm"]


def lean_about_toe_edge(lean_deg):
    """the rider and board together, leaned about the toe edge (Blender -x, the chest side) as the game's lean group"""
    return Matrix.Translation((-0.13, 0, 0)) @ Matrix.Rotation(math.radians(-lean_deg), 4, "Y") @ Matrix.Translation((0.13, 0, 0))


def _twist(q):
    return math.degrees(math.remainder(2 * math.atan2(q.z, q.w), math.tau))


def turn_hand(W, side, want):
    """RiderIK.TurnHand: the hand turned to `want` within a wrist's bend, the twist shared up the forearm"""
    fore = W[side + "ForeArm"]
    q = (fore.transposed() @ want).to_quaternion()
    twist = _twist(q)
    swing = q @ Matrix.Rotation(math.radians(twist), 3, "Z").to_quaternion().inverted()
    bend = math.degrees(swing.angle)
    print(f"  {side} wrist: bent {bend:.0f}, twisted {twist:.0f}")
    swing = Matrix.Identity(3).to_quaternion().slerp(swing, min(1, WRIST_BEND / max(bend, 1e-3)))
    twist = min(max(twist, -TWIST_MOST), TWIST_MOST)
    roll = Matrix.Rotation(math.radians(twist * (1 - WRIST_SHARE)), 3, "Z")
    W[side + "Hand"] = fore @ swing.to_matrix() @ Matrix.Rotation(math.radians(twist), 3, "Z")
    W[side + "ForeArm"] = fore @ roll


def gear_place(name, W, P):
    """the carried gear in the world: (turn, place)"""
    axes, at, _ = GEAR[name]
    ref = Matrix.Identity(3) if name == "carryCrawl" else W["Spine2"]
    return ref @ M3 @ Matrix(axes.tolist()) @ M3.transposed(), P["Spine2"] + ref @ three_point(*at)


def hand_to(W, P, side, turn, place, hold):
    """RiderView.HandTo: a hand to its hold on a thing at (turn, place)"""
    edge, fingers, palm, on = hold
    fingers, palm = turn @ three_point(*fingers), turn @ three_point(*palm)
    s = 1 if side == "Right" else -1  # at rest the right hand's palm is +x, its fingers down
    want = Matrix((palm * s, (palm * s).cross(fingers), -fingers)).transposed()
    wrist = place + turn @ three_point(*edge) - want @ Vector((-s * on[0], 0, on[1]))
    print(f"  {side} wrist {(wrist - P[side + 'Arm']).length:.3f} m from the shoulder")
    x, y, z = GEAR_POLE
    reach(W, P, side, wrist, W["Spine2"] @ three_point(s * x, y, z))
    turn_hand(W, side, want)


def _carry(name, W, P):
    hand_to(W, P, "Right", *gear_place(name, W, P), GEAR[name][2])
    if name == "carryCrawl":  # the free hand on a 30 degree slope ahead
        up = Matrix.Rotation(math.radians(-30), 3, "X")
        hand_to(W, P, "Left", up, three_point(-0.25, 0.29, -0.5), grip.cupped((0, 0, 0), (0, -1, 0), (0, 0, -1)))


def _hands(name, W, P, lean_deg):
    if name in GEAR:
        _carry(name, W, P)
    for side, bone, at, (x, y, z) in ARM_IK.get(name, []):
        target = P[bone] + W[bone] @ at
        reach(W, P, side, target, W[bone] @ three_point(x if side == "Right" else -x, y, z))
        if name == "handsBack":
            ease_twist(W, side)
    if name == "handDrag":  # RiderView.HandsAboveSnow: the hand nearer the snow down onto it and out
        m = lean_about_toe_edge(lean_deg)
        side = min(("Left", "Right"), key=lambda s: (m @ P[s + "Hand"]).z)
        on_snow = m @ P[side + "Hand"]
        on_snow.z, on_snow.x = 0.02, on_snow.x - 0.08
        reach(W, P, side, m.inverted() @ on_snow, W["Spine2"] @ three_point(0.7 if side == "Right" else -0.7, -1, 0.4))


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
    """the hips' place and {bone: local rotation (3x3, rest = identity)} for a named pose at a lean (degrees, + toeside)"""
    if name in HEAD_CHECKS:
        hips, L, _ = solve("relaxed")
        L["Neck"], L["Head"] = HEAD_CHECKS[name]
        return hips, L, False
    if name in ARM_CHECKS:
        hips, L, _ = solve("relaxed")
        L["LeftArm"], L["RightArm"], elbow = ARM_CHECKS[name]
        L["LeftForeArm"] = L["RightForeArm"] = elbow
        return hips, L, False
    if name == "relaxed":
        L = {b: Matrix.Identity(3) for b in R.BONES}
        L["LeftArm"], L["RightArm"] = three_euler(*RELAXED["lShoulder"]), three_euler(*RELAXED["rShoulder"])
        L["LeftForeArm"] = L["RightForeArm"] = three_euler(RELAXED["elbow"], 0, 0)
        a = math.radians(RELAXED["knee"])  # thigh forward by a, shin back by a, the foot flat: the hips drop to match
        for up, low, foot in (("LeftUpLeg", "LeftLeg", "LeftFoot"), ("RightUpLeg", "RightLeg", "RightFoot")):
            L[up], L[low], L[foot] = (Matrix.Rotation(-a, 3, "X"), Matrix.Rotation(2 * a, 3, "X"),
                                      Matrix.Rotation(-a, 3, "X"))
        drop = (0.44 + 0.42) * (1 - math.cos(a))
        return Vector((0, 0, R.J[0][2] - drop)), L, False
    standing = name in STANDING
    hips, L = _fk_locals((STANDING if standing else BOARD)[name])
    if standing:
        _, relaxed, _ = solve("relaxed")
        thigh, out, knee = STANDING_LEGS.get(name, (0, 0, 0))
        for s in ("Left", "Right"):
            for b in ("UpLeg", "Leg", "Foot"):
                L[s + b] = relaxed[s + b]
            if knee:
                L[s + "UpLeg"], L[s + "Leg"] = three_euler(thigh, 0, -out if s == "Left" else out), three_euler(-knee, 0, 0)
                L[s + "Foot"] = three_euler(knee - thigh + 15, 0, 0)
    W, P = _world(hips, L)
    if standing:
        _hands(name, W, P, lean_deg)
        return hips, _locals(W), False
    feet = [(s + "UpLeg", *binding_ankle(s + "Foot"), hint)
            for s, hint in zip(("Left", "Right"), knee_poles(W["Hips"] @ Vector((0, -1, 0)), lean_deg))]
    by = stance.sit(P, feet, abs(lean_deg) > math.degrees(DEEP_FROM))
    at = {b: p + by for b, p in P.items()}

    def legs():
        for up, ankle, boot, hint in feet:
            low, foot = up.replace("Up", ""), up.replace("UpLeg", "Foot")
            W[up], W[low] = two_bone(at[up], ankle, 0.44, 0.42, stance.over_boot(at[up], ankle, boot, hint)[0], Vector((0, -1, 0)))
            W[foot] = boot
            at[low], at[foot] = at[up] + W[up] @ Vector((0, 0, -0.44)), ankle
    legs()
    laid = min(max(math.radians(lean_deg) / DEEP_FROM, 0), 1)  # over on his toes he keeps the chest up
    deg = stance.fold(at) * (1 - laid * laid * (3 - 2 * laid))
    pivot = (at["LeftUpLeg"] + at["RightUpLeg"]) / 2
    pelvis, back, neck = stance.turn(deg * stance.PELVIS_SHARE), stance.turn(deg), stance.turn(deg / 2)
    hips = pivot + pelvis @ (at["Hips"] - pivot)
    W["Hips"] = pelvis @ W["Hips"]
    for b in ("Spine", "Spine1", "Spine2"):
        W[b] = back @ W[b]
    W["Neck"] = neck @ W["Neck"]
    W, P = _world(hips, _locals(W))  # the arms point where they did
    at = P
    legs()
    _hands(name, W, P, lean_deg)
    if name == "tuckGrab":  # the front hand on the toe edge between the bindings
        target = three_point(0.15, 0.15, -0.12)  # the wrist, the mitten's palm over the edge
        print("grab reach", round((target - P["LeftArm"]).length, 3), "of", 0.54)
        reach(W, P, "Left", target, Vector((-0.1, -0.6, 0.8)))  # the elbow out toward the nose and up
    return hips, _locals(W), True


def _locals(W):
    out = {}
    for i, b in enumerate(R.BONES):
        par = R.PARENT[i]
        out[b] = W[b] if par is None else W[R.BONES[par]].transposed() @ W[b]
    return out


def carried(name):
    """the carried gear's matrix in the world"""
    hips, L, _ = solve(name)
    W, P = _world(hips, L)
    turn, at = gear_place(name, W, P)
    return Matrix.Translation(at) @ turn.to_4x4()


def apply(rig, name, lean_deg=0.0):
    """pose the armature object `rig`; returns True when the pose stands on the board (False: standing on the snow)"""
    at, L, on_board = solve(name, lean_deg)
    L = _locals(_world(at, L)[0])
    for pb in (rig.pose.bones[b] for b in R.BONES):
        rest = pb.bone.matrix_local.to_3x3()
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (rest.transposed() @ L[pb.name] @ rest).to_quaternion()
        pb.location = (0, 0, 0)
    hips = rig.pose.bones["Hips"]
    rest = hips.bone.matrix_local.to_3x3()
    hips.location = rest.transposed() @ (at - Vector((0, 0, R.J[0][2])))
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
