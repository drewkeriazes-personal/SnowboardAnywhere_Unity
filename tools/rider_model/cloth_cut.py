"""
The jacket and the pants as single sheets in the pattern pose (drape.py: the arms 50 degrees out, the rest the bind pose),
cut from signed distances, with their skin weights. No bpy here.

Frame: Blender's, metres, the rider facing -y, x to the rider's left, z up, the origin between the feet.
"""
import numpy as np

import rider_parts as R
import sdf
from sdf import Loft, both_sides, capsule, ellipsoid, smin, smoothstep

SHOULDER, ELBOW, WRIST = (R.J[R.B[n]] for n in ("LeftArm", "LeftForeArm", "LeftHand"))
_A = np.radians(50.0)
ARM_DIR = np.array([np.sin(_A), 0, -np.cos(_A)])
ARM_ACROSS = np.array([np.cos(_A), 0, np.sin(_A)])  # off the arm's outer side
ARM_LEN = SHOULDER[2] - WRIST[2]

HEM, CUFF_AT = 0.865, ARM_LEN - 0.012  # the jacket's hem, and the sleeve's end down the arm from the shoulder
LEG_HEM, WAIST = 0.122, 1.03
JACKET_CELL, PANTS_CELL = 0.0104, 0.0108


def on_arm(p):
    """(down the arm from the shoulder, off its outer side, toward the back) of points on the left"""
    q = p - SHOULDER
    return np.stack([q @ ARM_DIR, q @ ARM_ACROSS, q[:, 1]], axis=1)


def left(p):
    """the points with the right side's folded onto the left"""
    return np.column_stack([np.abs(p[:, 0]), p[:, 1:]])


TORSO_KEYS = [  # (z, cx, cy, +x, -x, front, back)
    (HEM - 0.05, 0, 0.006, 0.232, 0.232, 0.168, 0.182), (0.94, 0, 0.006, 0.228, 0.228, 0.164, 0.178),
    (1.05, 0, 0.004, 0.218, 0.218, 0.156, 0.164), (1.16, 0, 0.002, 0.212, 0.212, 0.152, 0.150),
    (1.28, 0, 0.000, 0.214, 0.214, 0.152, 0.146), (1.38, 0, 0.002, 0.208, 0.208, 0.140, 0.140),
    (1.45, 0, 0.006, 0.182, 0.182, 0.118, 0.122), (1.50, 0, 0.008, 0.138, 0.138, 0.096, 0.104),
    (1.56, 0, 0.008, 0.092, 0.092, 0.086, 0.090), (1.64, 0, 0.004, 0.084, 0.084, 0.084, 0.084)]
SLEEVE_KEYS = [  # (down the arm, across centre, back centre, out, in, front, back)
    (-0.10, -0.01, 0, 0.070, 0.10, 0.092, 0.092), (0.02, 0.0, 0, 0.080, 0.108, 0.098, 0.098), (0.12, 0, 0, 0.082, 0.094, 0.090, 0.092),
    (0.24, 0, 0, 0.076, 0.080, 0.079, 0.082), (0.32, 0, 0, 0.073, 0.074, 0.074, 0.076), (0.42, 0, 0, 0.068, 0.068, 0.069, 0.070),
    (0.50, 0, 0, 0.060, 0.060, 0.062, 0.062), (0.56, 0, 0, 0.053, 0.053, 0.056, 0.056)]


def jacket_solid():
    torso = Loft(TORSO_KEYS, n=2.7, cap=(False, False))
    sleeve = Loft(SLEEVE_KEYS, n=2.15, cap=(True, False), round_r=0.05)

    def arm(p):
        return sleeve(on_arm(p)[:, [1, 2, 0]])
    return lambda p: smin(torso(p), both_sides(arm)(p), 0.055)


def neck_line(p):
    """height over the seam where the collar joins: lower at the front"""
    return p[:, 2] - (1.528 + 0.16 * p[:, 1])


def neck_cut(p):
    """positive in the neck's opening: an upright tube round it, so the shoulders beside it stay whole,
    wider above the collar's seam"""
    r = np.hypot(p[:, 0], p[:, 1] - 0.004)
    return np.maximum(np.minimum(p[:, 2] - 1.49, 0.090 - r), np.minimum(p[:, 2] - 1.525, 0.105 - r))


# the left leg under the pants: (z, cx, cy, out, in, front, back). The thigh is full in front and to the outside, the knee
# narrower than either end, the calf high on the shin and all behind it
THIGH_KEYS = [(0.44, 0.100, 0.000, 0.051, 0.051, 0.059, 0.049), (0.49, 0.100, 0.000, 0.060, 0.059, 0.069, 0.059),
              (0.56, 0.100, 0.000, 0.069, 0.064, 0.080, 0.067), (0.66, 0.101, 0.000, 0.087, 0.077, 0.105, 0.096),
              (0.76, 0.103, 0.002, 0.096, 0.086, 0.111, 0.113), (0.86, 0.103, 0.006, 0.093, 0.084, 0.099, 0.111),
              (0.96, 0.100, 0.008, 0.070, 0.078, 0.080, 0.090)]
SHIN_KEYS = [(0.05, 0.100, 0.000, 0.040, 0.040, 0.044, 0.046), (0.18, 0.100, 0.000, 0.047, 0.045, 0.045, 0.056),
             (0.28, 0.100, 0.002, 0.058, 0.055, 0.052, 0.077), (0.37, 0.100, 0.004, 0.065, 0.061, 0.055, 0.087),
             (0.44, 0.100, 0.002, 0.061, 0.059, 0.062, 0.069), (0.49, 0.100, 0.000, 0.059, 0.058, 0.068, 0.057),
             (0.53, 0.100, 0.000, 0.051, 0.051, 0.057, 0.051)]


def manikin():
    """[(shape, box lo, box hi, {bone: share}, or None for the spine's chain)]: a clothed body in separate limbs, to drape on"""
    j = lambda n: R.J[R.B[n]]
    trunk = Loft([(0.84, 0, 0.012, 0.140, 0.140, 0.100, 0.110), (0.92, 0, 0.012, 0.168, 0.168, 0.116, 0.126),
                  (1.02, 0, 0.006, 0.166, 0.166, 0.116, 0.116), (1.14, 0, 0.002, 0.166, 0.166, 0.118, 0.112),
                  (1.28, 0, 0.000, 0.178, 0.178, 0.124, 0.120), (1.40, 0, 0.004, 0.172, 0.172, 0.112, 0.116),
                  (1.47, 0, 0.008, 0.130, 0.130, 0.090, 0.098), (1.52, 0, 0.008, 0.080, 0.080, 0.076, 0.080)], n=2.4, round_r=0.03)
    # round, and filled between the two sides: the cloth of loose pants hangs across from one to the other
    seat = both_sides(lambda p: ellipsoid(p, (0.062, 0.046, 0.870), (0.092, 0.070, 0.115)), 0.09)
    out = [(lambda p: smin(trunk(p), seat(p), 0.04), (-0.2, -0.16, 0.74), (0.2, 0.18, 1.54), None)]
    for side, s in (("Left", 1), ("Right", -1)):
        for a, b, r0, r1 in (("Arm", "ForeArm", 0.066, 0.052), ("ForeArm", "Hand", 0.052, 0.042)):
            p0, p1 = j(side + a), j(side + b)
            lo, hi = np.minimum(p0, p1) - r0 - 0.02, np.maximum(p0, p1) + r0 + 0.02
            out.append((lambda p, p0=p0, p1=p1, r0=r0, r1=r1: capsule(p, p0, p1, r0, r1), lo, hi, {side + a: 1.0}))
        for bone, keys in (("UpLeg", THIGH_KEYS), ("Leg", SHIN_KEYS)):
            limb = Loft(keys, n=2.0, round_r=0.04)
            near, far = sorted((-0.01 * s, 0.22 * s))
            out.append((lambda p, limb=limb, s=s: limb(p * (s, 1, 1)), (near, -0.13, keys[0][0] - 0.02), (far, 0.14, keys[-1][0] + 0.02),
                        {side + bone: 1.0}))
    return out


def manikin_mesh(cell=0.014):
    """(vertices, quads, weights) of the manikin in the bind pose"""
    vs, qs, ws, base = [], [], [], 0
    for f, lo, hi, bones in manikin():
        v, q = sdf.surface_nets(f, lo, hi, cell)
        vs.append(v)
        qs.append(q + base)
        ws.append(R.limit(R.to_matrix(len(v), (1.0, R.chain(v[:, 2], *R.SPINE) if bones is None else {b: np.full(len(v), x) for b,
                                                                      x in bones.items()}))))
        base += len(v)
    return np.concatenate(vs), np.concatenate(qs), np.concatenate(ws)


def inside(v, m):
    """how deep the deepest of the points `v` is in the manikin, in the pose `m` (m)"""
    deep = 0
    for shape, _, _, bones in manikin():
        way = m[R.B["Hips" if bones is None else next(iter(bones))]]
        deep = max(deep, -shape((v - way[:3, 3]) @ way[:3, :3]).min())
    return deep


def shoulders(p):
    """
    the shoulders of a coat on a rider who stands with the arms down: the line falls about 20 degrees from the collar, turns
    over a round cap at the joint, and the sleeve hangs from it (left side)
    """
    line = capsule(p, (0.055, 0.006, 1.452), (0.168, 0.004, 1.409), 0.076, 0.068)
    sleeve = capsule(p, (0.174, 0.004, 1.402), (0.187, 0.0, 1.21), 0.067, 0.070)
    return smin(line, sleeve, 0.03)


def _drawn_in(q, shape, zone, keep, fold=0.012):
    """points past `shape` brought back onto it over the share `zone`, keeping up to `fold` of what stood off times `keep`"""
    d, eps = shape(q), 1e-4
    g = np.stack([(shape(q + eps * np.eye(3)[i]) - d) / eps for i in range(3)], axis=1)
    over = np.maximum(d, 0)
    return q - g * (zone(q, g) * (over - keep * fold * np.tanh(over / fold)))[:, None]


def stood_up(bind):
    """
    the jacket's bind places for a rider who stands: the drape is of a crouch with raised arms, and straightening that stacks
    the cloth into a square corner over each joint and a belly in front. Both come in to a standing coat's line, the folds kept
    """
    trunk = Loft(TORSO_KEYS, n=2.5, cap=(False, False))
    q = _drawn_in(left(bind), shoulders, lambda q, g: smoothstep(1.27, 1.37, q[:, 2]) * smoothstep(0.075, 0.115, q[:, 0])
                  * smoothstep(-0.35, 0.15, g[:, 0] + g[:, 2]), 0.33)
    q = _drawn_in(q, trunk, lambda q, g: smoothstep(0.90, 1.00, q[:, 2]) * smoothstep(1.40, 1.30, q[:, 2])
                  * smoothstep(0.17, 0.13, q[:, 0]) * smoothstep(0.3, 0.7, -g[:, 1]), 0.6)
    yoke = lambda q: (q[:, 2] - 1.516 + 0.38 * (np.hypot(q[:, 0], q[:, 1] - 0.004) - 0.10)) / 1.07
    q = _drawn_in(q, yoke, lambda q, g: smoothstep(0.19, 0.15, np.hypot(q[:, 0], q[:, 1])), 0.0)  # under the collar's foot
    q[:, 0] *= np.where(bind[:, 0] < 0, -1.0, 1.0)
    return q


LEG_KEYS = [  # left leg: (z, cx, cy, out, in, front, back): roomy over the thigh, in at the knee, straight over the boot
    (LEG_HEM - 0.05, 0.101, 0.000, 0.083, 0.078, 0.092, 0.102), (0.18, 0.101, 0.000, 0.088, 0.081, 0.095, 0.104),
    (0.28, 0.102, 0.002, 0.097, 0.085, 0.098, 0.109), (0.38, 0.102, 0.002, 0.099, 0.085, 0.100, 0.113),
    (0.49, 0.102, 0.000, 0.099, 0.086, 0.112, 0.099), (0.57, 0.103, 0.000, 0.108, 0.092, 0.120, 0.109),
    (0.67, 0.105, 0.001, 0.118, 0.101, 0.133, 0.128), (0.77, 0.106, 0.004, 0.115, 0.104, 0.133, 0.142),
    (0.86, 0.104, 0.008, 0.101, 0.100, 0.118, 0.138), (0.96, 0.10, 0.010, 0.090, 0.100, 0.112, 0.126),
    (1.08, 0.095, 0.008, 0.080, 0.100, 0.105, 0.115)]


def leg_hem(p):
    """the height the pants end at: in front over the boot's top, a finger over the binding's ankle strap"""
    return LEG_HEM + 0.019 * smoothstep(0.03, -0.09, p[:, 1])


def pants_ease(p):
    """how much longer the pants' cloth is than their pattern: slack everywhere, and the room a bend takes over the seat and the knee"""
    seat = smoothstep(0, 0.05, p[:, 1]) * smoothstep(0.70, 0.80, p[:, 2]) * smoothstep(1.0, 0.94, p[:, 2])
    knee = smoothstep(0, -0.04, p[:, 1]) * smoothstep(0.14, 0.05, np.abs(p[:, 2] - 0.49))
    return 0.02 + 0.16 * seat + 0.12 * knee


def pants_solid():
    legs = both_sides(Loft(LEG_KEYS, n=2.15, cap=(False, True), round_r=0.03))
    seat = Loft([(0.735, 0, 0.012, 0.04, 0.04, 0.060, 0.065), (0.785, 0, 0.012, 0.12, 0.12, 0.106, 0.116),
                 (0.85, 0, 0.014, 0.176, 0.176, 0.128, 0.154), (0.92, 0, 0.012, 0.182, 0.182, 0.126, 0.150),
                 (1.00, 0, 0.006, 0.174, 0.174, 0.118, 0.126), (1.08, 0, 0.006, 0.168, 0.168, 0.114, 0.122)], n=2.15, round_r=0.04)
    return lambda p: smin(legs(p), seat(p), 0.05)


def _smoothed(quads, v, where, rounds):
    """points of a sheet run together with their neighbours over the share `where`, in and out by turns so it keeps its size (Taubin)"""
    e = np.concatenate([quads[:, [i, (i + 1) % 4]] for i in range(4)])
    e = np.concatenate([e, e[:, ::-1]])
    count = np.bincount(e[:, 0], minlength=len(v))[:, None]
    v = v.copy()
    for step in (0.6, -0.62) * rounds:
        mean = np.zeros_like(v)
        np.add.at(mean, e[:, 0], v[e[:, 1]])
        v += where[:, None] * step * (mean / count - v)
    return v


def calmed(pattern, quads, v):
    """the draped pants with the small crumples behind the knee and down the calf run together, so the few big folds are left"""
    where = smoothstep(-0.05, 0.02, pattern[:, 1]) * smoothstep(0.17, 0.23, pattern[:, 2]) * smoothstep(0.70, 0.60, pattern[:, 2])
    return _smoothed(quads, v, 0.15 + 0.85 * where, 10)


def calmed_hem(pattern, quads, v):
    """the draped jacket with the small crumples where its hem lies on the thighs run together: a heavy shell's hem hangs flat there"""
    where = smoothstep(0.12, 0.04, pattern[:, 1]) * smoothstep(HEM + 0.22, HEM + 0.12, pattern[:, 2])
    return _smoothed(quads, v, where, 25)


def stood_legs(pattern, quads, bind):
    """
    the pants' bind places for a rider who stands: they are draped with the legs apart and the hips bent, and closing those laps
    the inside of one leg over the other and folds the seat over in a shelf. Each leg keeps its own side and the shelf runs out
    """
    x, y, z = pattern.T
    side, low = np.where(x < 0, -1.0, 1.0), smoothstep(0.73, 0.64, z)
    v, off = bind.copy(), bind[:, 0] * side
    kept = np.where(off < 0.018, 0.002 + 0.016 * np.exp(np.minimum(off - 0.018, 0) / 0.016), off)
    v[:, 0] += side * low * (kept - off)
    behind = smoothstep(-0.02, 0.05, y) * smoothstep(0.50, 0.62, z) * smoothstep(0.98, 0.90, z)
    inner = smoothstep(0.09, 0.05, np.abs(x)) * smoothstep(0.45, 0.55, z) * smoothstep(0.76, 0.68, z)
    return _smoothed(quads, v, np.maximum(0.6 * behind, inner), 45)


def rim_of(q):
    """the vertices on a sheet's open edges"""
    e = np.sort(np.concatenate([q[:, [0, 1]], q[:, [1, 2]], q[:, [2, 3]], q[:, [3, 0]]]), axis=1)
    e, n = np.unique(e, axis=0, return_counts=True)
    return np.unique(e[n == 1])


def _sheet(f, lo, hi, cell, cuts):
    """the surface as quads with the parts past each cut (a function, positive = cut off) gone and the edge laid on the cut"""
    v, q = sdf.surface_nets(f, lo, hi, cell, relax=8)
    for cut in cuts:
        q = q[(cut(v)[q] < cell * 0.35).all(axis=1)]
        used = np.unique(q)
        back = -np.ones(len(v), int)
        back[used] = np.arange(len(used))
        v, q = v[used], back[q]
        rim = rim_of(q)
        d = cut(v[rim])
        near = np.abs(d) < cell * 1.6
        rim, d = rim[near], d[near]
        eps = 1e-4
        g = np.stack([(cut(v[rim] + eps * np.eye(3)[i]) - d) / eps for i in range(3)], axis=1)
        v[rim] -= g * (d / np.maximum((g * g).sum(1), 1e-9))[:, None]
    return v, q


def jacket_sheet(cell=JACKET_CELL):
    return _sheet(jacket_solid(), (-0.75, -0.24, HEM - 0.03), (0.75, 0.24, 1.60), cell,
                  [lambda p: HEM - p[:, 2], neck_cut, lambda p: on_arm(left(p))[:, 0] - CUFF_AT])


def pants_sheet(cell=PANTS_CELL):
    return _sheet(pants_solid(), (-0.30, -0.2, LEG_HEM - 0.03), (0.30, 0.22, 1.06), cell,
                  [lambda p: leg_hem(p) - p[:, 2], lambda p: p[:, 2] - WAIST])


# ---------------------------------------------------------------- weights, in the pattern pose

def arm_share(p, off=0.0):
    """0 on the trunk to 1 on the arm (left side): how near the arm's line is, against the trunk's, each by its girth; `off` is given the trunk"""
    d_arm = capsule(p, SHOULDER, SHOULDER + ARM_DIR * ARM_LEN, 0.0)
    d_trunk = capsule(p, (0, 0, 0.9), (0, 0, 1.44), 0.0)
    return smoothstep(-0.55 + off, 0.60 + off, d_trunk / 0.20 - d_arm / 0.105)


YOKE = 0.5  # how much more of the cloth over the joint is the trunk's: on the arm it would dip beside the neck as the arm rises


def collar_share(q):
    """0 beside the neck and down the ribs to 1 over the shoulder joint (left side): what of the trunk's cloth goes with the collar bone"""
    return smoothstep(0.02, 0.10, q[:, 0]) * smoothstep(1.22, 1.40, q[:, 2])


def w_jacket(p):
    n, y, z = len(p), p[:, 1], p[:, 2]
    w = R.to_matrix(n, (1.0, R.chain(z, *R.SPINE)))
    q = left(p)
    top = smoothstep(0.0, 0.07, q[:, 2] - SHOULDER[2])
    s = arm_share(q, YOKE * top) * smoothstep(0.0, 0.05, q[:, 0])
    down = -on_arm(q)[:, 0]  # R.chain hangs down z: the arm's own length, negated
    is_left, ones = (p[:, 0] > 0) * 1.0, np.ones(n)
    chain = lambda side: R.chain(down, [side + "Arm", side + "ForeArm", side + "Hand"],
                                 [-(SHOULDER[2] - ELBOW[2]), -(ARM_LEN + 0.03)], [0.13, 0.06])
    arm = R.to_matrix(n, (is_left, chain("Left")), (1 - is_left, chain("Right")))
    c, side = collar_share(q)[:, None], R.to_matrix(n, (is_left, {"LeftShoulder": ones}), (1 - is_left, {"RightShoulder": ones}))
    w = (1 - c) * w + c * side
    w = (1 - s)[:, None] * w + s[:, None] * arm
    # the hem's front quarters lean on their own thigh, so a raised leg lifts the hem instead of coming through it, and
    # its back on the lower back, so a forward bend lifts it off the waistband
    t = 0.5 * smoothstep(1.02, 0.87, z) * smoothstep(0.07, -0.09, y) * smoothstep(0.0, 0.07, q[:, 0]) * (1 - s)
    leg = R.to_matrix(n, (is_left, {"LeftUpLeg": ones}), (1 - is_left, {"RightUpLeg": ones}))
    w = (1 - t)[:, None] * w + t[:, None] * leg
    b = 0.35 * smoothstep(1.0, 0.86, z) * smoothstep(0.06, 0.14, y) * (1 - s)
    return R.limit((1 - b)[:, None] * w + b[:, None] * R.to_matrix(n, (1.0, {"Spine": ones})))
