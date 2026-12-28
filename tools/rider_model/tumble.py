"""Crash poses for the volume check: RagdollBody.cs's particles thrown on flat snow and RiderRagdoll.cs's bones turned onto them"""
import math

import numpy as np
from mathutils import Matrix, Quaternion, Vector

import poses
import rider_parts as R
import shoulder

B, STEP, HEAD_TOP = R.B, 1 / 120, 18
JOINTS = R.BONES[:HEAD_TOP]  # the bones with a particle: all but the collar bones, which go with the arms
RIGHT = Vector((-1, 0, 0))  # Unity's +x in the bind pose
BRACES = [("LeftUpLeg", "RightUpLeg"), ("LeftArm", "RightArm"), ("LeftArm", "Spine"), ("RightArm", "Spine"), ("LeftUpLeg", "Spine2"),
          ("RightUpLeg", "Spine2"), ("LeftArm", "LeftUpLeg"), ("RightArm", "RightUpLeg"), ("Hips", "Neck"), ("Spine2", "Head")]
FOLD = [("LeftUpLeg", "LeftLeg", "LeftFoot", .35), ("RightUpLeg", "RightLeg", "RightFoot", .35),
        ("LeftArm", "LeftForeArm", "LeftHand", .3), ("RightArm", "RightForeArm", "RightHand", .3)]
AIM = [("Hips", "Spine", "UpLeg"), ("Spine", "Spine1", None), ("Spine1", "Spine2", None), ("Spine2", "Neck", "Arm"),
       ("Neck", "Head", None), ("Head", None, None)] + [(s + a, s + b, None) for s in ("Left", "Right") for a, b in
       (("Arm", "ForeArm"), ("ForeArm", "Hand"), ("UpLeg", "Leg"), ("Leg", "Foot"))]


# RiderRagdoll.Turns: the most a bone turns about its own length from its parent's (degrees), about a body's own range
TURNS = {"Neck": 60, "Head": 30, "Arm": 70, "ForeArm": 80, "UpLeg": 45, "Leg": 15}


def limit(name, parent, cur):
    """`cur` turned back about the bone's own length to within TURNS of how it hangs from `parent`"""
    most = TURNS[name.replace("Left", "").replace("Right", "")]
    q = parent.inverted() @ cur
    twist = poses._twist(q)
    return parent @ q @ Quaternion((0, 0, 1), math.radians(min(max(twist, -most), most) - twist))


def _over(b):
    """the joint a bone's particle is tied to: an arm's is the chest"""
    return "Spine2" if b in ("LeftArm", "RightArm") else R.BONES[R.PARENT[B[b]]]


def _falls(speed, seed, pose, turn_limb):
    rng = np.random.default_rng(seed)
    hips, L, _ = poses.solve(pose)
    W, P = poses._world(hips, L)
    p = np.array([P[b] for b in JOINTS] + [P["Head"] + W["Head"] @ Vector((0, 0, .2))])
    p[:, 2] += .15
    v = np.array([0, -speed, 0.0])
    swing = rng.uniform(-.4, .4)
    axis = np.array([math.cos(swing), math.sin(swing), 0]) * min(6, 1.5 + speed * .25) * rng.choice([-1, 1])
    old = p - (v + np.cross(axis, p - p[0])) * STEP
    links = [(B[b], B[_over(b)], 0) for b in JOINTS[1:]] + [(B["Head"], HEAD_TOP, 0)]
    links += [(B[a], B[b], 0) for a, b in BRACES] + [(B[a], B[c], k) for a, _, c, k in FOLD]
    size = lambda a, b: np.linalg.norm(p[a] - p[b])
    rest = [size(a, b) if not k else (size(a, m) + size(m, b)) * k
            for (a, b, k), m in zip(links, [None] * (len(links) - 4) + [B[f[1]] for f in FOLD])]
    radius = np.array([.14] + [.07] * 4 + [.12] + [.07] * 12 + [.12])
    W = {b: W[b].to_quaternion() for b in R.BONES}
    for frame in range(150):
        for _ in range(2):
            v, old = (p - old) * .995, p.copy()
            p = p + v - np.array([0, 0, 9.81 * STEP * STEP])
            for _ in range(8):
                for (a, b, k), r in zip(links, rest):
                    d = p[b] - p[a]
                    n = max(np.linalg.norm(d), 1e-6)
                    if not k or n < r:
                        p[a], p[b] = p[a] + d * (n - r) / n * .5, p[b] - d * (n - r) / n * .5
                under = p[:, 2] < radius
                p[under, 2] = radius[under]
            slow = (p - old)[under]
            old[under] = p[under] - slow * .97
        _turn(W, p, turn_limb)
        if frame % 10 == 0:
            turns = {b: q.to_matrix() for b, q in W.items()}
            yield frame, turns, shoulder.places(turns, p[0])


def _turn(W, p, turn_limb):
    """RiderRagdoll.Update: each bone swung onto its particle from where its parent carried it, the trunk's twisted onto the hips and
    shoulders"""
    local = {b: (W[R.BONES[R.PARENT[i]]].inverted() @ W[b] if R.PARENT[i] is not None else W[b]) for i, b in enumerate(R.BONES)}
    aim = {a[0]: a for a in AIM}
    for i in R.ORDER:
        b, parent = R.BONES[i], R.PARENT[i]
        cur = W[R.BONES[parent]] @ local[b] if parent is not None else W[b]
        if b in aim:
            _, child, line = aim[b]
            c = HEAD_TOP if child is None else B[child]
            bind = Vector((0, 0, 1)) if child is None else Vector(R.J[c] - R.J[i]).normalized()
            want = Vector(p[c] - p[i]).normalized()
            cur = (cur @ bind).rotation_difference(want) @ cur
            if line:
                t, sx = Vector(p[B["Right" + line]] - p[B["Left" + line]]), cur @ RIGHT
                t, sx = t - want * t.dot(want), sx - want * sx.dot(want)
                if t.length > 1e-3 and sx.length > 1e-3:
                    cur = sx.rotation_difference(t) @ cur
            elif turn_limb and not b.startswith("Spine"):
                cur = limit(b, W[_over(b)], cur)
        W[b] = cur
    turns = {b: q.to_matrix() for b, q in W.items()}
    shoulder.carry(turns)
    W.update({s + "Shoulder": turns[s + "Shoulder"].to_quaternion() for s, _ in shoulder.SIDES})


def falls(turn_limb=True):
    """(what, turns, places) every few frames of a few crashes"""
    for speed in (6, 14, 25):
        for seed in range(4):
            for frame, W, P in _falls(speed, seed, ("neutral", "carveToeDeep", "air", "tuck")[seed], turn_limb):
                yield f"crash {speed} m/s, {seed}, frame {frame}", W, P
