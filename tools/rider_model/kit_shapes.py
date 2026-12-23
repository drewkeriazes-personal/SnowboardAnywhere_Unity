"""
The rider's head and hard kit as signed distances (no bpy here): the face, helmet, beanie, goggles, gloves, mitts, boots,
the jacket's collar and hood, and the gaiter. build_rider.py meshes each finely, bakes that onto a light copy
(kit_bake.py) and paints it (kit_paint.py). The clothes are cloth_cut.py's.

Frame: Blender's, metres, the rider facing -y, x to the rider's left, z up, the body origin between the feet.
"""
import numpy as np

import cloth_cut as C
from sdf import Loft, both_sides, capsule, ellipsoid, rbox, smax, smin, smoothstep

# The head and everything on it is modelled at full size and drawn at this scale about the head joint
HEAD_PIVOT, HEAD_SCALE = np.array([0, 0, 1.61]), 1.0


def head_space(p):
    return HEAD_PIVOT + (p - HEAD_PIVOT) / HEAD_SCALE


def _on_head(f):
    return lambda p: f(head_space(p)) * HEAD_SCALE


def line(p, pts, r):
    """a rope through points `pts`, radius r"""
    return np.min([capsule(p, a, b, r) for a, b in zip(pts[:-1], pts[1:])], axis=0)


# ---------------------------------------------------------------- head

def face():
    skull = lambda p: ellipsoid(p, (0, 0.008, 1.715), (0.076, 0.098, 0.108))
    jaw = lambda p: ellipsoid(p, (0, -0.030, 1.655), (0.062, 0.066, 0.056))
    jawbone = both_sides(lambda p: capsule(p, (0.058, 0.005, 1.640), (0.016, -0.074, 1.606), 0.014, 0.013))
    chin = lambda p: ellipsoid(p, (0, -0.080, 1.609), (0.021, 0.017, 0.017))
    cheek = both_sides(lambda p: ellipsoid(p, (0.043, -0.062, 1.680), (0.028, 0.030, 0.022)))
    bridge = lambda p: capsule(p, (0, -0.090, 1.716), (0, -0.1095, 1.682), 0.0080, 0.0080)
    tip = lambda p: ellipsoid(p, (0, -0.1125, 1.6755), (0.0092, 0.0095, 0.0080))
    wing = both_sides(lambda p: ellipsoid(p, (0.0108, -0.1010, 1.6725), (0.0060, 0.0095, 0.0066)))
    hole = both_sides(lambda p: ellipsoid(p, (0.0060, -0.1055, 1.6665), (0.0030, 0.0052, 0.0036)))
    base = lambda p: ellipsoid(p, (0, -0.079, 1.644), (0.034, 0.022, 0.026))  # the teeth's curve behind the lips
    up_l = both_sides(lambda p: capsule(p, (0.0045, -0.1005, 1.6465), (0.021, -0.0885, 1.6418), 0.0050, 0.0024))
    low_l = both_sides(lambda p: capsule(p, (0.0, -0.0985, 1.6350), (0.0185, -0.0890, 1.6385), 0.0058, 0.0026))
    groove = lambda p: ellipsoid(p, (0, -0.1055, 1.6555), (0.0028, 0.006, 0.0062))  # under the nose
    under = lambda p: ellipsoid(p, (0, -0.1010, 1.6245), (0.013, 0.007, 0.0045))  # under the lower lip
    fold = both_sides(lambda p: capsule(p, (0.0195, -0.0985, 1.668), (0.031, -0.0835, 1.640), 0.0))  # nose to mouth
    neck = lambda p: capsule(p, (0, 0.016, 1.45), (0, 0.008, 1.66), 0.056)

    def f(p):
        d = smin(skull(p), jaw(p), 0.03)
        d = smin(d, jawbone(p), 0.022)
        d = smin(d, cheek(p), 0.020)
        d = smin(d, chin(p), 0.014)
        d = smin(d, base(p), 0.014)
        d = smin(d, bridge(p), 0.010)
        d = smin(d, smin(tip(p), wing(p), 0.0045), 0.0055)
        d = smin(d, smin(up_l(p), low_l(p), 0.0012), 0.0038)
        d = smax(d, -groove(p), 0.004)
        d = smax(d, -under(p), 0.006)
        d = d + 0.0009 * np.exp(-(fold(p) / 0.0055) ** 2)
        slit = np.exp(-((p[:, 2] - 1.6412 + 3.5 * p[:, 0] ** 2) / 0.0009) ** 2) * smoothstep(0.0235, 0.018, np.abs(p[:, 0]))
        d = d + 0.0016 * slit * (p[:, 1] < -0.07)  # the lips meet: a crease, not an opening
        d = smax(d, -hole(p), 0.002)
        return smin(d, neck(p), 0.028)
    return f


def head_skin():
    return _on_head(face())


HELMET_C, HELMET_R = np.array([0, 0.014, 1.740]), np.array([0.106, 0.131, 0.119])


def _shell(p, off=0.0):
    crown = ellipsoid(p, HELMET_C, HELMET_R)
    nape = ellipsoid(p, (0, 0.040, 1.700), (0.099, 0.108, 0.082))
    return smin(crown, nape, 0.03) - off


def helmet_edge(p):
    """the shell's lower edge: over the goggles, up over the ears, low at the nape"""
    return np.interp(p[:, 1], [-0.14, -0.080, -0.045, -0.015, 0.03, 0.07, 0.15], [1.774, 1.772, 1.752, 1.706, 1.690, 1.664, 1.650])


HELMET_VENTS = [  # (from, to) over the crown, left side and the middle; the last two at the back
    ((0.0, -0.070, 1.86), (0.0, -0.020, 1.88)), ((0.036, -0.060, 1.85), (0.044, -0.004, 1.865)),
    ((0.068, -0.030, 1.83), (0.078, 0.022, 1.832)),
    ((0.0, 0.020, 1.88), (0.0, 0.070, 1.86)), ((0.040, 0.030, 1.86), (0.034, 0.082, 1.838)), ((0.036, 0.128, 1.775), (0.058, 0.112, 1.765)),
    ((0.030, 0.140, 1.700), (0.056, 0.126, 1.694))]


def helmet_vents(p):
    q = C.left(p)
    out = np.full(len(p), 1.0)
    for a, b in HELMET_VENTS:
        a, b = (HELMET_C + (np.array(x) - HELMET_C) * 1.0 for x in (a, b))
        along = (b - a) / np.linalg.norm(b - a)
        m = (a + b) / 2
        r = (m - HELMET_C) / np.linalg.norm(m - HELMET_C)
        side = np.cross(r, along)
        u, s = (q - m) @ along, (q - m) @ side
        half = np.linalg.norm(b - a) / 2 + 0.006
        d = np.hypot(np.maximum(np.abs(u) - half + 0.007, 0), s) - 0.0072 * (1 - 0.45 * np.clip(u / half, -1, 1))
        out = np.minimum(out, np.where((q - HELMET_C) @ r > 0.02, d, 1.0))
    return out


def helmet_shell():
    def f(p):
        s = _shell(p)
        x, z = np.abs(p[:, 0]), p[:, 2]
        # a raised band over the crown, a stepped two-piece shell: the lower half stands 3 mm proud under a crisp line
        band = 0.0035 * smoothstep(0.029, 0.024, x) * smoothstep(1.77, 1.80, z)
        line_z = 1.752 + 0.10 * np.maximum(p[:, 1], -0.03) - 0.25 * np.maximum(p[:, 1] - 0.05, 0)
        low = 0.0038 * smoothstep(line_z + 0.0015, line_z - 0.0015, z) * smoothstep(-0.075, -0.045, p[:, 1])
        d = s - band - low
        edge = helmet_edge(p)
        brim = 0.006 * smoothstep(0.013, 0.002, z - edge) * smoothstep(-0.055, -0.095, p[:, 1])
        d = smax(d - brim, edge - z, 0.0045)
        vents = helmet_vents(p)
        return smax(d, -smax(vents, -(s + 0.0075), 0.003), 0.0040)
    return f


def chin_strap(p, skin):
    """(the strap from the ear pads round under the chin, its buckle on the left jaw), both sunk into the skin at the back"""
    at = (p[:, 2] - 1.643 - 0.85 * p[:, 1]) / 1.31  # off the strap's plane, from under the ear to under the chin
    band = smax(np.abs(skin + 0.0005) - 0.0040, np.abs(at) - 0.0085, 0.001)
    band = np.maximum(band, np.maximum(p[:, 2] - 1.665, p[:, 1] - 0.016))
    buckle = smax(np.abs(skin - 0.002) - 0.0052, np.maximum(np.abs(at) - 0.0110, np.abs(p[:, 1] + 0.028) - 0.0085), 0.0022)
    return band, np.where(p[:, 0] > 0.012, buckle, 1.0)


def helmet_soft():
    """the ear pads and the liner that shows at the shell's edge, the chin strap and its buckle"""
    skin = face()

    def f(p):
        y, z = p[:, 1], p[:, 2]
        pad_z = np.interp(y, [-0.055, -0.040, -0.02, 0.015, 0.045, 0.07], [1.76, 1.700, 1.650, 1.628, 1.640, 1.68])
        pad = smax(smax(_shell(p) + 0.006, -(_shell(p) + 0.022), 0.004), pad_z - z, 0.010)
        pad = smax(pad, np.maximum(-y - 0.052, y - 0.075), 0.008)
        liner = smax(smax(_shell(p) + 0.005, -(_shell(p) + 0.016), 0.003), helmet_edge(p) - 0.0045 - z, 0.003)
        band, buckle = chin_strap(p, skin(p))
        return np.minimum(smin(pad, liner, 0.004), np.minimum(band, buckle))
    return f


def helmet_clip(p):
    """the goggle strap's clip and the fit dial at the back"""
    clip = rbox(p, (0, 0.148, 1.738), (0.0085, 0.007, 0.030), 0.004)
    dial = smax(np.hypot(p[:, 0], p[:, 2] - 1.668) - 0.0165 - 0.0009 * np.cos(18 * np.arctan2(p[:, 2] - 1.668, p[:, 0])),
                np.abs(p[:, 1] - 0.142) - 0.008, 0.003)
    return np.minimum(clip, dial)


def helmet():
    a, b = helmet_shell(), helmet_soft()
    return _on_head(lambda p: np.minimum(np.minimum(a(p), b(p)), helmet_clip(p)))


BEANIE_C, BEANIE_R = np.array([0, 0.010, 1.724]), np.array([0.089, 0.110, 0.118])


def beanie_edge(p):
    return np.interp(p[:, 1], [-0.14, -0.06, -0.01, 0.06, 0.15], [1.776, 1.772, 1.692, 1.655, 1.650])


def beanie():
    """a knit cap to the ears with a folded cuff, slack at the crown"""
    def f(p):
        edge = beanie_edge(p)
        slack = ellipsoid(p, BEANIE_C + (0, 0.022, 0.030), BEANIE_R * (0.86, 0.90, 0.90))
        shell = smin(ellipsoid(p, BEANIE_C, BEANIE_R), slack, 0.02)
        ang = np.arctan2(p[:, 0], -(p[:, 1] - BEANIE_C[1]))
        sag = 0.0022 * np.sin(5 * ang + 30 * (p[:, 2] - 1.8)) * smoothstep(1.80, 1.83, p[:, 2]) * smoothstep(1.875, 1.84, p[:, 2])
        d = smax(shell - sag, edge - p[:, 2], 0.005)
        cuff = smax(ellipsoid(p, BEANIE_C, BEANIE_R + 0.0075), np.abs(p[:, 2] - edge - 0.0275) - 0.0275, 0.007)
        return smin(d, cuff, 0.003)
    return _on_head(f)


# The goggles wrap round a vertical axis behind the face: (arc length from the front, radius, height)
GOG_AXIS, GOG_Z, GOG_FRONT, GOG_GAP = np.array([0.0, 0.025]), 1.728, 0.1435, 0.004


def goggle_space(p):
    x, y = p[:, 0] - GOG_AXIS[0], p[:, 1] - GOG_AXIS[1]
    return 0.112 * np.arctan2(x, -y), np.hypot(x, y), p[:, 2] - GOG_Z


def goggle_outline(a, dz, inset=0.0):
    """the goggles seen from the front, in (arc, height): a rounded oblong, wider at the top, with the nose cut up into it"""
    half, r = np.array([0.101 - inset, 0.043 - inset]), 0.034 - inset
    q = np.stack([np.abs(a) * (1 - 0.9 * np.minimum(dz, 0)), np.abs(dz)], axis=1) - (half - r)
    box = np.linalg.norm(np.maximum(q, 0), axis=1) + np.minimum(q.max(axis=1), 0) - r
    nose = np.hypot(a / 0.027, (dz + 0.050) / 0.036) - 1.0
    return smax(box, -nose * 0.026 + inset, 0.009)


def goggle_frame():
    """the frame, a rim 5 mm wide round a flush lens, its outriggers to the strap, and the foam behind it on the face"""
    skin = face()

    def f(p):
        a, rho, dz = goggle_space(p)
        o = goggle_outline(a, dz)
        rim = smax(np.abs(rho - 0.1325) - (GOG_FRONT - 0.1325), smax(o, -(o + 0.0055), 0.001), 0.0022)
        body = smax(smax(np.abs(rho - 0.122) - 0.0125, o + 0.002, 0.004), -(o + 0.0095), 0.003)
        foam = smax(smax(np.abs(rho - 0.103) - 0.013, o + 0.0035, 0.004), -(o + 0.017), 0.004)
        side = smax(np.abs(rho - 0.127) - 0.0045, smax(np.abs(np.abs(a) - 0.106) - 0.013, np.abs(dz - 0.003) - 0.019, 0.006), 0.003)
        d = np.minimum(smin(rim, body, 0.0015), smin(foam, side, 0.001))
        return smax(d, GOG_GAP - skin(p), 0.003)
    return _on_head(f)


def goggle_lens():
    """a big lens curved round the face, flush in its rim"""
    def f(p):
        a, rho, dz = goggle_space(p)
        rho = rho + 0.55 * dz ** 2
        return smax(np.abs(rho - (GOG_FRONT - 0.0052)) - 0.0040, goggle_outline(a, dz, 0.0035), 0.0020)
    return _on_head(f)


def goggle_strap(over=None):
    """the strap round the helmet (or the beanie), 40 mm wide, with its slider"""
    on = _shell if over is None else over

    def f(p):
        zc = GOG_Z + 0.004 + 0.085 * np.maximum(p[:, 1], 0)
        s = on(p)
        d = smax(np.abs(s - 0.0046) - 0.0028, np.abs(p[:, 2] - zc) - 0.0195, 0.0012)
        slider = smax(np.abs(s - 0.0072) - 0.0022, np.maximum(np.abs(np.abs(p[:, 0]) - 0.066) - 0.007, np.abs(p[:, 2] - zc) - 0.0225),
                      0.002)
        return smax(np.minimum(d, np.where(p[:, 1] > 0.06, slider, 1.0)), -p[:, 1] - 0.026, 0.002)
    return _on_head(f)


def beanie_strap():
    return goggle_strap(lambda p: ellipsoid(p, BEANIE_C, BEANIE_R + 0.0060))


def covered(p):
    """head skin nobody can see: under both the helmet and the beanie, behind the goggles, down in the gaiter"""
    a, rho, dz = goggle_space(head_space(p))
    eyes = (goggle_outline(a, dz) < -0.013) & (p[:, 1] < 0) & (rho < GOG_FRONT - 0.006)
    return (np.maximum(helmet()(p), beanie()(p)) < -0.004) | eyes | (p[:, 2] < 1.555)


# ---------------------------------------------------------------- collar, hood, gaiter

def collar():
    """the stand collar the hood is sewn to: open wide enough for the chin, its top edge rolled"""
    keys = [(1.455, 0, 0.010, 0.112, 0.112, 0.118, 0.116), (1.50, 0, 0.008, 0.104, 0.104, 0.112, 0.108),
            (1.545, 0, 0.004, 0.092, 0.092, 0.102, 0.096),
            (1.575, 0, 0.000, 0.088, 0.088, 0.100, 0.092), (1.64, 0, -0.004, 0.092, 0.092, 0.108, 0.094)]
    out, hollow = Loft(keys, n=2.1, cap=(False, False)), Loft(keys, n=2.1, cap=(False, False), disp=lambda z, th: -0.0075)

    def f(p):
        top = 1.594 + 0.12 * p[:, 1]
        seam = C.neck_line(p)
        d = smax(out(p), -hollow(p), 0.003)
        return smax(d, np.maximum(p[:, 2] - top, -0.040 - seam), 0.006)
    return f


def hood():
    """
    the hood lying on the back: a deep pouch of three panels hanging from the collar, its opening a rolled brim that comes
    round both sides of the neck, the cloth sagging into soft folds
    """
    def f(p):
        x, y, z = p[:, 0], p[:, 1], p[:, 2]
        ax = np.abs(x)
        drop = 1.53 - z
        sag = 0.0026 * np.sin(110 * ax - 40 * drop + 0.8) * smoothstep(0.015, 0.05, ax) * smoothstep(0.02, 0.09, drop)
        sag = sag + 0.0026 * np.sin(62 * drop + 300 * ax ** 2 + 9 * x) * smoothstep(0.05, 0.10, drop)
        bag = ellipsoid(p, (0, 0.142, 1.500), (0.132, 0.046, 0.080))
        tail = ellipsoid(p, (0, 0.156, 1.415), (0.104, 0.038, 0.088))
        d = smin(bag, tail, 0.075) - sag
        rim = [(0.0, 0.158, 1.585), (0.062, 0.146, 1.583), (0.104, 0.098, 1.572), (0.112, 0.040, 1.548), (0.104, -0.022, 1.520),
               (0.088, -0.066, 1.496)]
        roll = np.min([capsule(np.column_stack([ax, y, z]), a, b, r0, r1) for a, b, r0, r1 in
                       zip(rim[:-1], rim[1:], (0.026, 0.026, 0.027, 0.025, 0.021), (0.026, 0.027, 0.025, 0.021, 0.012))], axis=0)
        d = smin(d, roll - 0.6 * sag, 0.022)
        mouth = ellipsoid(p, (0, 0.120, 1.592), (0.082, 0.026, 0.070))  # down into it, behind the neck
        d = smax(d, -mouth, 0.014)
        neck = ellipsoid(p, (0, 0.0, 1.56), (0.091, 0.096, 0.16))
        return smax(d, -neck, 0.010)
    return f


def gaiter():
    """a knit neck tube under the chin, in soft rings"""
    keys = [(1.49, 0, 0.012, 0.072, 0.072, 0.078, 0.070), (1.54, 0, 0.008, 0.069, 0.069, 0.078, 0.068),
            (1.585, 0, 0.002, 0.070, 0.070, 0.082, 0.070), (1.62, 0, 0.004, 0.066, 0.066, 0.070, 0.070)]
    fold = lambda z, th: 0.0030 * np.sin(2 * np.pi * z / 0.026 + 1.2 * np.sin(th * 1.0) + 0.6 * np.sin(3 * th))
    tube = Loft(keys, n=2.0, cap=(True, False), disp=fold, round_r=0.008)
    return lambda p: smax(tube(p), p[:, 2] - (1.594 + 0.10 * p[:, 1]), 0.007)


# ---------------------------------------------------------------- hands

HAND = np.array([0.19, 0.0, 0.95])  # the left hand joint; the fist hangs below it, the thumb forward (-y)
FINGERS = [  # (across, how thick, how far down its knuckle): index, middle, ring, little
    (-0.0345, 0.0122, -0.086), (-0.0115, 0.0128, -0.090), (0.0115, 0.0124, -0.088), (0.0335, 0.0112, -0.081)]


def _finger(q, y, r, k):
    pts = [(0.0065, y, k + 0.016), (0.0085, y * 1.02, k - 0.006), (0.0030, y * 1.02, k - 0.036), (-0.0215, y * 0.98, k - 0.046),
           (-0.0345, y * 0.96, k - 0.026)]
    d = capsule(q, pts[0], pts[1], r * 1.02)
    for a, b, r0, r1 in zip(pts[1:-1], pts[2:], (1.0, 0.95, 0.92), (0.95, 0.92, 0.86)):
        d = smin(d, capsule(q, a, b, r * r0, r * r1), 0.0022)
    return d


def gloves():
    """
    five-finger gloves in a loose fist. RiderRig's ski pole hangs along the hand bone from 3.5 cm under the wrist, so the
    palm is solid round that line
    """
    def one(p):
        q = p - HAND
        cuff = Loft([(-0.040, 0, 0, 0.0330, 0.0310, 0.0410, 0.0410), (-0.012, 0.002, 0, 0.0370, 0.0360, 0.0420, 0.0420),
                     (0.016, 0.003, 0, 0.0400, 0.0400, 0.0425, 0.0430), (0.040, 0.003, 0, 0.0390, 0.0390, 0.0400, 0.0400)], n=2.3,
                     round_r=0.006)(q)
        palm = rbox(q, (0.0, -0.001, -0.058), (0.0190, 0.0435, 0.0390), 0.0165)
        pad = rbox(q, (0.0165, -0.001, -0.066), (0.0055, 0.0370, 0.0230), 0.0050)  # the padded back
        d = smin(smin(cuff, palm, 0.016), pad, 0.0035)
        for y, r, k in FINGERS:
            d = smin(d, _finger(q, y, r, k), 0.0042)
        th = [(-0.006, -0.032, -0.030), (-0.011, -0.0530, -0.058), (-0.0225, -0.0545, -0.088), (-0.0335, -0.0440, -0.108)]
        t = capsule(q, th[0], th[1], 0.0165, 0.0142)
        t = smin(t, capsule(q, th[1], th[2], 0.0140, 0.0132), 0.003)
        t = smin(t, capsule(q, th[2], th[3], 0.0132, 0.0118), 0.003)
        d = smin(d, t, 0.007)
        strap = smax(np.abs(cuff - 0.0016) - 0.0016, np.abs(q[:, 2] + 0.0165) - 0.0095, 0.001)
        return np.minimum(d, strap)
    return both_sides(one)


def mitts():
    """the mitten: the fingers in one, curled, the thumb apart"""
    def one(p):
        q = p - HAND
        cuff = Loft([(-0.040, 0, 0, 0.0350, 0.0330, 0.0430, 0.0430), (-0.012, 0.002, 0, 0.0370, 0.0360, 0.0425, 0.0425),
                     (0.016, 0.003, 0, 0.0400, 0.0400, 0.0425, 0.0430), (0.040, 0.003, 0, 0.0390, 0.0390, 0.0400, 0.0400)], n=2.3,
                     round_r=0.006)(q)
        palm = rbox(q, (0.001, -0.001, -0.066), (0.0235, 0.0480, 0.0470), 0.0215)
        curl = rbox(q, (-0.0150, 0.000, -0.112), (0.0268, 0.0460, 0.0250), 0.0205)
        d = smin(smin(cuff, palm, 0.018), curl, 0.018)
        t = capsule(q, (-0.006, -0.034, -0.032), (-0.0125, -0.0580, -0.062), 0.0175, 0.0165)
        t = smin(t, capsule(q, (-0.0125, -0.0580, -0.062), (-0.0265, -0.0575, -0.094), 0.0165, 0.0150), 0.004)
        d = smin(d, t, 0.006)
        strap = smax(np.abs(cuff - 0.0016) - 0.0016, np.abs(q[:, 2] + 0.0165) - 0.0095, 0.001)
        return np.minimum(d, strap)
    return both_sides(one)


# ---------------------------------------------------------------- boots

BOOT_X = 0.10
LACE_ROWS = [(-0.118, 0.0665), (-0.099, 0.0800), (-0.081, 0.0960), (-0.0655, 0.1150), (-0.0560, 0.1370),
             (-0.0515, 0.1610)]  # (y, z) up the instep


def _sole(p):
    keys = [(-0.213, BOOT_X, -0.012, 0.028, 0.028, 0.014, 0.016), (-0.194, BOOT_X, -0.015, 0.048, 0.046, 0.015, 0.021),
            (-0.150, BOOT_X, -0.017, 0.0580, 0.0540, 0.013, 0.0215), (-0.080, BOOT_X, -0.017, 0.0555, 0.0495, 0.013, 0.0215),
            (0.000, BOOT_X, -0.017, 0.0500, 0.0465, 0.013, 0.0215), (0.060, BOOT_X, -0.017, 0.0500, 0.0480, 0.013, 0.0215),
            (0.096, BOOT_X, -0.016, 0.0410, 0.0400, 0.014, 0.0205)]
    return Loft(keys, axis="y", n=4.5, round_r=0.005)(p)


def _upper(p):
    foot = Loft([(-0.209, BOOT_X, 0.020, 0.030, 0.030, 0.025, 0.020), (-0.190, BOOT_X, 0.020, 0.045, 0.043, 0.025, 0.034),
                 (-0.150, BOOT_X, 0.022, 0.0560, 0.0520, 0.027, 0.0410), (-0.110, BOOT_X, 0.028, 0.0550, 0.0490, 0.033, 0.0490),
                 (-0.060, BOOT_X, 0.040, 0.0520, 0.0470, 0.045, 0.0750), (0.000, BOOT_X, 0.055, 0.0500, 0.0470, 0.060, 0.070),
                 (0.055, BOOT_X, 0.055, 0.0500, 0.0480, 0.060, 0.060), (0.090, BOOT_X, 0.045, 0.0400, 0.0390, 0.050, 0.050)],
                axis="y", n=2.5, round_r=0.024)(p)
    shaft = Loft([(0.03, BOOT_X, 0.022, 0.0510, 0.0490, 0.075, 0.066), (0.10, BOOT_X, 0.014, 0.0530, 0.0510, 0.072, 0.068),
                  (0.17, BOOT_X, 0.006, 0.0580, 0.0550, 0.067, 0.070), (0.235, BOOT_X, 0.002, 0.0600, 0.0580, 0.066, 0.068),
                  (0.262, BOOT_X, 0.002, 0.0600, 0.0580, 0.066, 0.068)], round_r=0.012)(p)
    return smin(foot, shaft, 0.026)


def _instep(p):
    """how far round from the front middle of the boot, m: the tongue's half width and the eyestays are measured in it"""
    return np.abs(p[:, 0] - BOOT_X)


def tongue_area(p):
    """negative on the tongue: up the front from the toe cap to the top"""
    wide = 0.0185 + 0.06 * np.maximum(p[:, 2] - 0.10, 0)
    return np.maximum(_instep(p) - wide, np.where(p[:, 2] > 0.12, p[:, 1] + 0.02, np.maximum(-0.128 - p[:, 1], p[:, 1] + 0.02)))


def boot_left():
    def one(p):
        u = _upper(p)
        y, z = p[:, 1], p[:, 2]
        t = tongue_area(p)
        d = u + 0.0045 * smoothstep(0.0012, -0.0012, t)  # the tongue lies lower than the eyestays
        cap = 0.0022 * smoothstep(-0.1370, -0.1390, y + 0.35 * _instep(p) ** 2 / 0.05)  # the toe cap
        back = 0.0022 * smoothstep(0.045, 0.047, y - 0.25 * np.maximum(0.06 - z, 0)) * smoothstep(0.185, 0.182, z)
        stay = 0.0018 * smoothstep(0.018, 0.016, t) * smoothstep(-0.001, 0.001, t)
        d = d - np.maximum(np.maximum(cap, back), stay)
        pad = 0.004 * smoothstep(0.228, 0.236, z)  # the padded top
        d = d - pad
        rand = smax(np.abs(u - 0.0012) - 0.0022, np.abs(z - 0.0040 - 0.25 * np.maximum(-0.170 - y, 0)) - 0.0110, 0.0015)
        sole = _sole(p)
        d = np.minimum(np.minimum(smin(d, sole, 0.002), rand), self_laces(p))
        loop = smax(np.abs(np.hypot((y - 0.074) / 0.8, (z - 0.258) / 1.4) - 0.0125) - 0.0018, np.abs(p[:, 0] - BOOT_X) - 0.008, 0.001)
        return np.minimum(d, loop)
    return one


def boot_plain(p):
    """the left boot's outline for far away: no laces, no relief"""
    return np.minimum(_upper(p), _sole(p))


def boots():
    return both_sides(boot_left())


def self_laces(p):
    """the laces crossing the tongue, row to row, and the bow tied at the top"""
    out = np.full(len(p), 1.0)
    for i, (y, z) in enumerate(LACE_ROWS):
        w = 0.0225 + 0.06 * max(z - 0.10, 0)
        a, b = np.array([BOOT_X - w, y + 0.004, z - 0.003]), np.array([BOOT_X + w, y + 0.004, z - 0.003])
        mid = np.array([BOOT_X, y - 0.0025, z + 0.0012])
        out = np.minimum(out, line(p, [a, mid, b], 0.0022))
        if i + 1 < len(LACE_ROWS):
            y2, z2 = LACE_ROWS[i + 1]
            w2 = 0.0225 + 0.06 * max(z2 - 0.10, 0)
            m2 = np.array([BOOT_X, (y + y2) / 2 - 0.0035, (z + z2) / 2 + 0.0015])
            for s in (-1, 1):
                out = np.minimum(out, line(p, [(BOOT_X - s * w, y + 0.004, z - 0.003), m2, (BOOT_X + s * w2, y2 + 0.004, z2 - 0.003)],
                                           0.0020))
    return out
