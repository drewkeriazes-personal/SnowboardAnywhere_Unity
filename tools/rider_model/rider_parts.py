"""
The rider's parts as signed distance shapes, with each part's skin weights and wind sway mask (no bpy here).

Frame: Blender's, metres, the rider facing -y, x to the rider's left, z up, the body origin between the feet where
RiderRig's `body` transform is. The game's bind pose (RiderRig.Offset, Unity x right, y up, z forward) maps to it as
blender = (-unity.x, -unity.z, unity.y); RiderRig's three.js-frame constants map as blender = (-x, z, y).

Look (Drew's references, Dec 15): baggy park kit. Balloon pants that billow at the shin and gather at the ankle over the
boots, a long boxy jacket to mid-thigh with dropped shoulders, long sleeves bunched at the gloves, a hood hanging behind,
a front zip and chest pockets, a helmet with big goggles. Wider at the bottom than the shoulders.
"""
import numpy as np

from sdf import Loft, both_sides, capsule, ellipsoid, rbox, smax, smin, smoothstep

BONES = ["Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftArm", "LeftForeArm", "LeftHand", "RightArm",
         "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot"]
PARENT = [None, 0, 1, 2, 3, 4, 3, 6, 7, 3, 9, 10, 0, 12, 13, 0, 15, 16]
# RiderRig.Offset in Unity's frame (x right, y up, z forward)
OFFSET_UNITY = [(0, 1.0, 0), (0, 0.1, 0), (0, 0.13, 0), (0, 0.13, 0), (0, 0.17, 0), (0, 0.08, 0),
                (-0.19, 0.13, 0), (0, -0.28, 0), (0, -0.26, 0), (0.19, 0.13, 0), (0, -0.28, 0), (0, -0.26, 0),
                (-0.1, -0.07, 0), (0, -0.44, 0), (0, -0.42, 0), (0.1, -0.07, 0), (0, -0.44, 0), (0, -0.42, 0)]
ANKLE_H = 0.1  # RiderRig.ANKLE_H: the ankle above the boot sole


def unity_to_blender(v):
    return np.array([-v[0], -v[2], v[1]], dtype=float)


def joint_positions():
    """each bone's head in the bind pose (Blender frame), from RiderRig's offsets"""
    pos = []
    for i, off in enumerate(OFFSET_UNITY):
        base = pos[PARENT[i]] if PARENT[i] is not None else np.zeros(3)
        pos.append(base + unity_to_blender(off))
    return np.array(pos)


J = joint_positions()
SOLE_Z = J[14][2] - ANKLE_H  # -0.03: the boot sole under the body origin
B = {n: i for i, n in enumerate(BONES)}


# ---------------------------------------------------------------- weights

def chain(z, bones, bounds, widths):
    """
    Weights down a chain of bones hanging along z (the bind pose has every limb and the spine straight): bone k gives
    way to bone k+1 at height bounds[k], blended over widths[k]. Returns {bone: weights}, summing to 1.
    """
    cum = [smoothstep(-0.5, 0.5, (b - z) / w) for b, w in zip(bounds, widths)]
    out = {bones[0]: 1 - cum[0]}
    for k in range(1, len(bones) - 1):
        out[bones[k]] = cum[k - 1] - cum[k]
    out[bones[-1]] = cum[-1]
    return out


def to_matrix(n, *parts):
    """(share, {bone: weights}) pairs into an (n, 18) matrix"""
    w = np.zeros((n, len(BONES)))
    for share, d in parts:
        for bone, v in d.items():
            w[:, B[bone]] += share * v
    return w


def side_chain(p, left_bones, right_bones, bounds, widths, blend=0.03):
    """a chain for each side, blended across x = 0 (pants, the jacket's arms)"""
    lat = smoothstep(-blend, blend, p[:, 0])
    return to_matrix(len(p), (lat, chain(p[:, 2], left_bones, bounds, widths)),
                     (1 - lat, chain(p[:, 2], right_bones, bounds, widths)))


def rigid(bone):
    return lambda p: to_matrix(len(p), (1.0, {bone: np.ones(len(p))}))


def w_head_skin(p):
    return to_matrix(len(p), (1.0, chain(p[:, 2], ["Head", "Neck", "Spine2"], [1.60, 1.52], [0.06, 0.06])))


SPINE = (["Neck", "Spine2", "Spine1", "Spine", "Hips"], [1.55, 1.36, 1.23, 1.08], [0.08, 0.12, 0.12, 0.12])


def w_jacket(p):
    """
    the spine down the torso; the dropped shoulders lean on the arms so they follow a raised arm; the hem's front leans
    on the thighs so a squat lifts it off the thighs
    """
    n, x, y, z = len(p), p[:, 0], p[:, 1], p[:, 2]
    w = to_matrix(n, (1.0, chain(z, *SPINE)))
    s = 0.65 * smoothstep(0.10, 0.22, np.abs(x)) * smoothstep(1.30, 1.44, z)
    lat = smoothstep(-0.05, 0.05, x)
    arm = to_matrix(n, (lat, {"LeftArm": np.ones(n)}), (1 - lat, {"RightArm": np.ones(n)}))
    w = (1 - s)[:, None] * w + s[:, None] * arm
    t = 0.3 * smoothstep(0.98, 0.85, z) * smoothstep(0.10, -0.12, y)
    leg = to_matrix(n, (lat, {"LeftUpLeg": np.ones(n)}), (1 - lat, {"RightUpLeg": np.ones(n)}))
    return (1 - t)[:, None] * w + t[:, None] * leg


def w_sleeves(p):
    return side_chain(p, ["Spine2", "LeftArm", "LeftForeArm", "LeftHand"], ["Spine2", "RightArm", "RightForeArm", "RightHand"],
                      [1.50, 1.21, 0.93], [0.08, 0.12, 0.08])


def w_gloves(p):
    return side_chain(p, ["LeftForeArm", "LeftHand"], ["RightForeArm", "RightHand"], [0.97], [0.05])


def w_pants(p):
    """the volume mostly on the thigh and shin with soft falloff, the ankle gather on the foot, the dropped crotch on the hips"""
    w = side_chain(p, ["Hips", "LeftUpLeg", "LeftLeg", "LeftFoot"], ["Hips", "RightUpLeg", "RightLeg", "RightFoot"],
                   [0.90, 0.49, 0.11], [0.22, 0.28, 0.10])
    c = 0.5 * (1 - smoothstep(0.0, 0.07, np.abs(p[:, 0]))) * smoothstep(0.66, 0.80, p[:, 2])
    hips = to_matrix(len(p), (1.0, {"Hips": np.ones(len(p))}))
    return (1 - c)[:, None] * w + c[:, None] * hips


def w_boots(p):
    return side_chain(p, ["LeftLeg", "LeftFoot"], ["RightLeg", "RightFoot"], [0.16], [0.10])


def w_body(p):
    """the reference body under the clothes: by nearest bone segment, blended over a few cm (inverse distance)"""
    heads = J
    tails = J.copy()
    for i, par in enumerate(PARENT):
        if par is not None:
            tails[par] = J[i] if BONES[i] not in ("LeftArm", "RightArm", "LeftUpLeg", "RightUpLeg") else tails[par]
    tails[B["Head"]] = J[B["Head"]] + (0, 0, 0.2)
    tails[B["Spine2"]] = J[B["Neck"]]
    tails[B["Hips"]] = J[B["Spine"]]
    for hand in ("LeftHand", "RightHand"):
        tails[B[hand]] = J[B[hand]] + (0, 0, -0.12)
    for foot in ("LeftFoot", "RightFoot"):
        tails[B[foot]] = J[B[foot]] + (0, -0.18, -0.07)
    d = np.stack([capsule(p, heads[i], tails[i], 0.0) for i in range(len(BONES))], axis=1)
    w = 1.0 / np.maximum(d, 0.01) ** 6
    return w


def limit(w, k=4, floor=0.01):
    """keep each vertex's k largest weights, drop those under `floor`, normalise"""
    w = w.copy()
    if w.shape[1] > k:
        cut = np.partition(w, -k, axis=1)[:, -k][:, None]
        w[w < cut] = 0
    w[w < floor] = 0
    return w / np.maximum(w.sum(axis=1, keepdims=True), 1e-9)


# ---------------------------------------------------------------- sway mask (vertex colour R)

def sway_none(p):
    return np.zeros(len(p))


def sway_jacket(p):
    hood = smoothstep(0.08, 0.12, p[:, 1]) * smoothstep(1.40, 1.46, p[:, 2]) * (1 - smoothstep(1.60, 1.66, p[:, 2]))
    return np.maximum(smoothstep(1.10, 0.845, p[:, 2]), 0.35 * hood)


def sway_sleeves(p):
    return smoothstep(1.12, 0.88, p[:, 2])


def sway_pants(p):
    """free over the billow at the shin; the elastic ankle gather moves less"""
    return smoothstep(0.62, 0.22, p[:, 2]) * (1 - 0.3 * smoothstep(0.16, 0.09, p[:, 2]))


# ---------------------------------------------------------------- shapes

def head_skin():
    skull = lambda p: ellipsoid(p, (0, 0.008, 1.715), (0.076, 0.098, 0.108))
    jaw = lambda p: ellipsoid(p, (0, -0.035, 1.655), (0.062, 0.068, 0.058))
    chin = lambda p: ellipsoid(p, (0, -0.072, 1.615), (0.03, 0.025, 0.022))
    cheek = both_sides(lambda p: ellipsoid(p, (0.042, -0.062, 1.68), (0.03, 0.035, 0.03)))
    nose = lambda p: capsule(p, (0, -0.094, 1.706), (0, -0.113, 1.672), 0.011, 0.014)
    nostrils = both_sides(lambda p: ellipsoid(p, (0.012, -0.104, 1.668), (0.011, 0.012, 0.009)))
    lip_u = lambda p: ellipsoid(p, (0, -0.091, 1.645), (0.025, 0.013, 0.008))
    lip_l = lambda p: ellipsoid(p, (0, -0.088, 1.631), (0.022, 0.012, 0.008))
    mouth = lambda p: ellipsoid(p, (0, -0.101, 1.6385), (0.023, 0.012, 0.0022))
    neck = lambda p: capsule(p, (0, 0.012, 1.47), (0, 0.004, 1.66), 0.058)

    def f(p):
        d = smin(skull(p), jaw(p), 0.03)
        d = smin(d, cheek(p), 0.02)
        d = smin(d, chin(p), 0.015)
        d = smin(d, nose(p), 0.01)
        d = smin(d, nostrils(p), 0.006)
        d = smin(d, smin(lip_u(p), lip_l(p), 0.004), 0.006)
        d = smax(d, -mouth(p), 0.002)
        return smin(d, neck(p), 0.03)
    return f


HELMET_C, HELMET_R = np.array([0, 0.012, 1.738]), np.array([0.103, 0.124, 0.12])


def helmet():
    def edge(p):
        """the helmet's lower edge: above the goggles at the front, over the ears at the sides, low at the back"""
        z_edge = np.interp(p[:, 1], [-0.14, -0.07, -0.03, 0.05, 0.15], [1.768, 1.768, 1.675, 1.64, 1.638])
        return z_edge - p[:, 2]

    def f(p):
        d = smax(ellipsoid(p, HELMET_C, HELMET_R), edge(p), 0.012)
        for x in (-0.034, 0.0, 0.034):  # vents along the top
            d = smax(d, -capsule(p, (x, -0.035, 1.862), (x, 0.085, 1.85), 0.007), 0.004)
        brim = rbox(p, (0, -0.108, 1.776), (0.06, 0.012, 0.005), 0.004,
                    rot=_rx(np.radians(-18)))
        return smin(d, brim, 0.01)
    return f


def _rx(a):
    c, s = np.cos(a), np.sin(a)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


GOG_AXIS, GOG_Z = np.array([0.0, 0.025]), 1.727


def _goggle_space(p):
    """(arc length round the face from the front, radius from the goggles' vertical axis, height)"""
    x, y = p[:, 0] - GOG_AXIS[0], p[:, 1] - GOG_AXIS[1]
    rho = np.hypot(x, y)
    phi = np.arctan2(x, -y)
    return np.stack([0.112 * phi, rho, p[:, 2]], axis=1)


def _nose_notch(p):
    return ellipsoid(p, (0, -0.105, 1.688), (0.026, 0.06, 0.027))


def goggle_frame():
    def f(p):
        q = _goggle_space(p)
        d = rbox(q, (0, 0.110, GOG_Z), (0.152, 0.013, 0.042), 0.009)
        return smax(d, -_nose_notch(p), 0.006)
    return f


def goggle_lens():
    def f(p):
        q = _goggle_space(p)
        q[:, 1] = q[:, 1] + 2.0 * (q[:, 2] - GOG_Z) ** 2  # spherical lens: it bulges at the middle
        d = rbox(q, (0, 0.121, GOG_Z), (0.13, 0.0075, 0.034), 0.006)
        return smax(d, -_nose_notch(p), 0.006)
    return f


def goggle_strap():
    def f(p):
        outer = ellipsoid(p, HELMET_C, HELMET_R + 0.009)
        inner = ellipsoid(p, HELMET_C, HELMET_R - 0.003)
        zc = GOG_Z + 0.24 * np.maximum(p[:, 1], 0)
        band = np.abs(p[:, 2] - zc) - 0.021
        d = smax(smax(outer, -inner, 0.002), band, 0.004)
        return smax(d, -p[:, 1] - 0.004, 0.004)
    return f


# The jacket's body: (z, cx, cy, +x, -x, front, back)
JACKET_KEYS = [  # hip length: the hem over the top of the seat
    (0.845, 0, 0.005, 0.255, 0.255, 0.178, 0.195),
    (0.92, 0, 0.005, 0.250, 0.250, 0.175, 0.190),
    (1.00, 0, 0.005, 0.242, 0.242, 0.170, 0.180),
    (1.08, 0, 0.005, 0.234, 0.234, 0.166, 0.170),
    (1.18, 0, 0.005, 0.230, 0.230, 0.168, 0.158),
    (1.30, 0, 0.005, 0.236, 0.236, 0.168, 0.152),
    (1.40, 0, 0.005, 0.240, 0.240, 0.155, 0.145),
    (1.46, 0, 0.005, 0.225, 0.225, 0.13, 0.13),
    (1.51, 0, 0.005, 0.17, 0.17, 0.105, 0.105),
    (1.55, 0, 0.005, 0.11, 0.11, 0.09, 0.09),
]


def _jacket_disp(z, th):
    folds = 0.006 * np.sin(7 * th + 9 * z) * smoothstep(1.10, 0.90, z)
    blouse = 0.010 * np.exp(-((z - 0.905) / 0.045) ** 2)  # the body blouses over the cinched hem band
    band = -0.004 * smoothstep(0.88, 0.87, z)
    return folds + blouse + band


def jacket_body():
    return Loft(JACKET_KEYS, n=2.5, round_r=0.03, disp=_jacket_disp)


def jacket():
    body = jacket_body()
    hem_hollow = Loft(JACKET_KEYS, n=2.5, cap=(False, False), disp=lambda z, th: _jacket_disp(z, th) - 0.02)
    collar_keys = [(1.47, 0, 0.008, 0.10, 0.10, 0.095, 0.10), (1.56, 0, 0.008, 0.092, 0.092, 0.085, 0.09),
                   (1.70, 0, 0.008, 0.088, 0.088, 0.082, 0.088)]
    collar = Loft(collar_keys, round_r=0.01)
    collar_hollow = Loft(collar_keys, cap=(False, False), disp=lambda z, th: -0.013)
    hood = lambda p: ellipsoid(p, (0, 0.165, 1.50), (0.15, 0.065, 0.10))
    hood_roll = lambda p: capsule(p, (-0.09, 0.125, 1.585), (0.09, 0.125, 1.585), 0.035)

    def f(p):
        z, y = p[:, 2], p[:, 1]
        core = body(p)
        top = 1.64 + 0.3 * y  # the collar's top: low under the chin, high at the nape
        c = smax(collar(p), z - top, 0.006)
        d = smin(core, c, 0.025)
        d = smin(d, smin(hood(p), hood_roll(p), 0.03), 0.035)
        placket = np.maximum(np.maximum(np.abs(p[:, 0]) - 0.016, core - 0.007), y)
        d = smin(d, np.maximum(placket, z - 1.60), 0.004)
        dome = z - (1.06 - 2.0 * (p[:, 0] ** 2 + y ** 2))  # a domed ceiling: a flat one folds when decimated
        d = smax(d, -smax(hem_hollow(p), dome, 0.04), 0.004)
        return smax(d, -smax(collar_hollow(p), 1.53 - z, 0.02), 0.004)
    return f


SLEEVE_KEYS = [  # left sleeve: (z, cx, cy, out, in, front, back)
    (0.88, 0.200, 0, 0.080, 0.076, 0.078, 0.078),
    (0.93, 0.200, 0, 0.085, 0.080, 0.083, 0.083),
    (1.00, 0.200, 0, 0.080, 0.076, 0.078, 0.078),
    (1.08, 0.198, 0, 0.080, 0.075, 0.076, 0.077),
    (1.18, 0.197, 0, 0.082, 0.076, 0.078, 0.080),
    (1.27, 0.195, 0, 0.084, 0.078, 0.080, 0.082),
    (1.38, 0.192, 0, 0.086, 0.080, 0.083, 0.083),
    (1.46, 0.190, 0, 0.078, 0.074, 0.076, 0.076),
]


def _sleeve_disp(z, th):
    bunch = 0.007 * np.sin(2 * np.pi * (z - 0.88) / 0.045 + 0.8 * np.sin(2 * th)) * smoothstep(1.08, 0.98, z)
    elbow = 0.004 * np.sin(2 * np.pi * (z - 1.14) / 0.05 + th) * np.exp(-((z - 1.19) / 0.05) ** 2)
    return bunch + elbow


def sleeves():
    s = Loft(SLEEVE_KEYS, round_r=0.05, disp=_sleeve_disp)
    hollow = Loft(SLEEVE_KEYS, cap=(False, False), disp=lambda z, th: _sleeve_disp(z, th) - 0.022)
    left = lambda p: smax(s(p), -smax(hollow(p), p[:, 2] - 1.0, 0.03), 0.003)
    return both_sides(left)


def gloves():
    keys = [(0.745, 0.188, -0.014, 0.034, 0.030, 0.056, 0.050), (0.775, 0.188, -0.014, 0.038, 0.033, 0.060, 0.054),
            (0.83, 0.193, -0.010, 0.045, 0.038, 0.068, 0.060), (0.89, 0.197, -0.005, 0.047, 0.042, 0.070, 0.064),
            (0.95, 0.198, 0, 0.050, 0.046, 0.058, 0.054), (1.01, 0.198, 0, 0.046, 0.046, 0.046, 0.046)]
    mitt = Loft(keys, n=2.2, round_r=0.025)
    thumb = lambda p: capsule(p, (0.180, -0.055, 0.925), (0.168, -0.085, 0.855), 0.024, 0.02)
    return both_sides(lambda p: smin(mitt(p), thumb(p), 0.012))


LEG_KEYS = [  # left leg: (z, cx, cy, out, in, front, back); very full from the seat down, gathered at the ankle
    (0.075, 0.100, 0.000, 0.088, 0.085, 0.098, 0.108),
    (0.10, 0.100, 0.000, 0.086, 0.083, 0.095, 0.105),
    (0.135, 0.104, -0.005, 0.097, 0.085, 0.104, 0.108),
    (0.19, 0.112, -0.010, 0.125, 0.095, 0.130, 0.125),
    (0.27, 0.120, -0.010, 0.150, 0.102, 0.155, 0.148),
    (0.38, 0.126, -0.010, 0.163, 0.105, 0.165, 0.158),
    (0.50, 0.128, -0.010, 0.166, 0.105, 0.166, 0.158),
    (0.60, 0.128, -0.005, 0.163, 0.104, 0.164, 0.158),
    (0.70, 0.128, 0.000, 0.157, 0.100, 0.160, 0.160),
    (0.80, 0.124, 0.005, 0.130, 0.100, 0.148, 0.155),
    (0.85, 0.118, 0.007, 0.108, 0.098, 0.138, 0.148),
    (0.90, 0.112, 0.010, 0.100, 0.095, 0.130, 0.140),
    (0.95, 0.108, 0.010, 0.098, 0.093, 0.128, 0.138),
    (1.02, 0.105, 0.010, 0.095, 0.090, 0.125, 0.135),
]


def _leg_disp(z, th):
    billow = smoothstep(0.66, 0.5, z) * smoothstep(0.12, 0.2, z)
    folds = (0.012 * np.sin(5 * th + 4 * z) + 0.008 * np.sin(3 * th - 6 * z + 1.0)) * billow
    ruffle = 0.007 * np.sin(11 * th + 2.0) * np.exp(-((z - 0.14) / 0.03) ** 2)
    stack = 0.006 * np.sin(2 * np.pi * (z - 0.1) / 0.035 + np.sin(3 * th)) * smoothstep(0.2, 0.12, z)
    return folds + ruffle + stack


def pants_legs():
    return both_sides(Loft(LEG_KEYS, n=2.2, round_r=0.012, disp=_leg_disp))


def pants():
    hollow = Loft(LEG_KEYS, n=2.2, cap=(False, False), disp=lambda z, th: _leg_disp(z, th) - 0.017)
    seat = pants_seat()
    legs = pants_legs()
    holes = both_sides(lambda p: smax(hollow(p), p[:, 2] - 0.32, 0.05))

    def f(p):
        d = smin(seat(p), legs(p), 0.05)
        d = smax(d, p[:, 2] - (1.12 - 2.0 * (p[:, 0] ** 2 + p[:, 1] ** 2)), 0.03)  # domed top, inside the jacket
        return smax(d, -holes(p), 0.003)
    return f


def pants_seat():
    """the full seat with a dropped crotch; above the jacket's hem it narrows to sit inside it"""
    return Loft([(0.70, 0, 0.01, 0.04, 0.04, 0.06, 0.06), (0.74, 0, 0.01, 0.13, 0.13, 0.10, 0.11),
                 (0.80, 0, 0.01, 0.215, 0.215, 0.15, 0.17), (0.85, 0, 0.01, 0.225, 0.225, 0.152, 0.168),
                 (0.91, 0, 0.01, 0.218, 0.218, 0.148, 0.162), (0.98, 0, 0.01, 0.21, 0.21, 0.144, 0.156),
                 (1.10, 0, 0.01, 0.20, 0.20, 0.138, 0.148)], n=2.3, round_r=0.06)


def waistband():
    """the darker waistband that shows under the jacket's hem: a band standing 8 mm proud of the pants"""
    body = pants()
    return lambda p: smax(body(p) - 0.008, np.abs(p[:, 2] - 0.82) - 0.03, 0.004)


def boots():
    sole = Loft([(-0.215, 0.10, -0.010, 0.045, 0.045, 0.019, 0.017), (-0.17, 0.10, -0.012, 0.063, 0.063, 0.018, 0.018),
                 (-0.08, 0.10, -0.012, 0.066, 0.066, 0.018, 0.018), (0.06, 0.10, -0.012, 0.062, 0.062, 0.018, 0.018),
                 (0.098, 0.10, -0.012, 0.055, 0.055, 0.018, 0.018)], axis="y", n=4, round_r=0.02)
    upper = Loft([(-0.212, 0.10, 0.03, 0.035, 0.035, 0.025, 0.03), (-0.19, 0.10, 0.03, 0.05, 0.05, 0.03, 0.04),
                  (-0.12, 0.10, 0.04, 0.058, 0.058, 0.04, 0.045), (-0.04, 0.10, 0.06, 0.06, 0.06, 0.06, 0.07),
                  (0.03, 0.10, 0.07, 0.058, 0.058, 0.07, 0.07), (0.09, 0.10, 0.05, 0.05, 0.05, 0.05, 0.05)],
                 axis="y", n=2.5, round_r=0.03)
    shaft = Loft([(0.02, 0.10, 0.015, 0.06, 0.06, 0.075, 0.075), (0.15, 0.10, 0.01, 0.062, 0.062, 0.07, 0.068),
                  (0.25, 0.10, 0.005, 0.066, 0.066, 0.075, 0.07), (0.27, 0.10, 0.005, 0.066, 0.066, 0.075, 0.07)],
                 round_r=0.02)
    return both_sides(lambda p: smin(smin(sole(p), upper(p), 0.012), shaft(p), 0.03))


def body():
    """the body under the clothes (not exported): an adult on RiderRig's joints, the clothes sized round it"""
    torso = Loft([(0.80, 0, 0.01, 0.15, 0.15, 0.09, 0.11), (0.92, 0, 0.01, 0.17, 0.17, 0.10, 0.12),
                  (1.02, 0, 0.0, 0.145, 0.145, 0.095, 0.095), (1.15, 0, 0.0, 0.15, 0.15, 0.105, 0.095),
                  (1.28, 0, 0.0, 0.165, 0.165, 0.12, 0.105), (1.40, 0, 0.0, 0.175, 0.175, 0.11, 0.10),
                  (1.47, 0, 0.0, 0.17, 0.17, 0.08, 0.08), (1.53, 0, 0.0, 0.07, 0.07, 0.06, 0.06)], n=2.2, round_r=0.04)
    arm = lambda p: smin(capsule(p, J[6], J[7], 0.05, 0.042),
                         smin(capsule(p, J[7], J[8], 0.04, 0.03),
                              rbox(p, J[8] + (0, -0.005, -0.06), (0.014, 0.045, 0.06), 0.012), 0.015), 0.02)
    leg = lambda p: smin(capsule(p, J[12], J[13], 0.085, 0.056),
                         smin(capsule(p, J[13], J[14], 0.054, 0.035),
                              rbox(p, J[14] + (0, -0.07, -0.06), (0.045, 0.12, 0.035), 0.03), 0.03), 0.03)
    head = head_skin()

    def f(p):
        d = smin(torso(p), both_sides(arm)(p), 0.04)
        d = smin(d, both_sides(leg)(p), 0.05)
        return smin(d, head(p), 0.02)
    return f


# name: (shape, box lo, box hi, cell, triangles after decimation, object, material slot, weights, sway)
PARTS = {
    "head_skin": (head_skin, (-0.1, -0.14, 1.45), (0.1, 0.12, 1.85), 0.0035, 600, "Rider_Head", "Skin", w_head_skin, sway_none),
    "helmet": (helmet, (-0.13, -0.15, 1.6), (0.13, 0.16, 1.88), 0.004, 650, "Rider_Head", "Helmet", rigid("Head"), sway_none),
    "goggle_frame": (goggle_frame, (-0.14, -0.14, 1.66), (0.14, 0.06, 1.8), 0.003, 320, "Rider_Head", "Jacket", rigid("Head"), sway_none),
    "goggle_lens": (goggle_lens, (-0.14, -0.15, 1.67), (0.14, 0.04, 1.79), 0.003, 220, "Rider_Head", "Goggles", rigid("Head"), sway_none),
    "goggle_strap": (goggle_strap, (-0.13, -0.03, 1.68), (0.13, 0.16, 1.82), 0.003, 180, "Rider_Head", "Helmet", rigid("Head"), sway_none),
    "jacket": (jacket, (-0.28, -0.21, 0.80), (0.28, 0.26, 1.73), 0.005, 3600, "Rider_Torso", "Jacket", w_jacket, sway_jacket),
    "sleeves": (sleeves, (-0.3, -0.11, 0.84), (0.3, 0.11, 1.53), 0.0045, 1500, "Rider_Limbs", "Jacket", w_sleeves, sway_sleeves),
    "gloves": (gloves, (-0.27, -0.12, 0.72), (0.27, 0.08, 1.03), 0.003, 800, "Rider_Limbs", "Gloves", w_gloves, sway_none),
    "waistband": (waistband, (-0.29, -0.19, 0.77), (0.29, 0.21, 0.87), 0.003, 300, "Rider_Limbs", "Gloves", w_pants, sway_none),
    "pants": (pants, (-0.32, -0.2, 0.05), (0.32, 0.2, 1.13), 0.005, 4600, "Rider_Limbs", "Pants", w_pants, sway_pants),
    "boots": (boots, (-0.18, -0.24, -0.04), (0.18, 0.12, 0.3), 0.004, 900, "Rider_Limbs", "Boots", w_boots, sway_none),
}
SLOTS = ["Jacket", "Pants", "Helmet", "Gloves", "Boots", "Skin", "Goggles"]
COLOURS = {  # Drew's default (references 6 to 8 and the video): off-white jacket, khaki pants, matte black helmet
    "Jacket": (0xe4e5e8, 0.85, 0.0), "Pants": (0x8a7454, 0.9, 0.0), "Helmet": (0x141414, 0.65, 0.0),
    "Gloves": (0x121212, 0.8, 0.0), "Boots": (0xcdbd9c, 0.75, 0.0), "Skin": (0xd9b08c, 0.8, 0.0),
    "Goggles": (0xff9a3c, 0.12, 0.9),
}
# Slot sharing, because the game recolours by these seven slots only: the goggle frame takes the jacket's colour (white
# on the default, matching the kit), the strap the helmet's, the darker waistband the gloves'.


def hidden_by_gear(p):
    """head skin under the helmet, goggles or collar, which the build trims away (never seen, and it would z-fight)"""
    inside = np.minimum(helmet()(p), goggle_frame()(p))
    collar = Loft([(1.40, 0, 0.008, 0.09, 0.09, 0.08, 0.088), (1.70, 0, 0.008, 0.075, 0.075, 0.069, 0.075)], cap=(False, False))
    under_collar = np.maximum(collar(p), p[:, 2] - (1.625 + 0.3 * p[:, 1]))
    return (inside < -0.003) | (under_collar < -0.004)


def poke_through(parts):
    """
    vertices of an inner layer that stand outside the layer meant to cover them (m: within 2 mm counts): the pants under
    the jacket, the boots under the pants, the gloves' cuffs in the sleeves
    """
    def count(inner, z_min, outer):
        v = parts[inner]
        v = v[v[:, 2] > z_min]
        return int((outer(v) > -0.002).sum()), len(v)
    sleeve = Loft(SLEEVE_KEYS, round_r=0.05, disp=_sleeve_disp)
    return {"pants_in_jacket": count("pants", 0.87, jacket_body()),
            "boots_in_pants": count("boots", 0.09, pants_legs()),
            "gloves_in_sleeves": count("gloves", 0.92, both_sides(sleeve))}
