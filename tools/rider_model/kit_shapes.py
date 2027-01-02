"""
The rider's head and hard kit as signed distances (no bpy here): the face, helmet, beanie, goggles, gloves, mitts, boots,
the jacket's collar and hood, and the gaiter. build_rider.py meshes each finely, bakes that onto a light copy
(kit_bake.py) and paints it (kit_paint.py). The clothes are cloth_cut.py's.

Frame: Blender's, metres, the rider facing -y, x to the rider's left, z up, the body origin between the feet.
"""
import functools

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

def face(soft=0.0):
    """the bare face; `soft` bridges its hollows by about that much, for the knit over it: no nostrils, folds or slit"""
    skull = lambda p: ellipsoid(p, (0, 0.008, 1.715), (0.076, 0.098, 0.108))
    jaw = lambda p: ellipsoid(p, (0, -0.030, 1.655), (0.062, 0.066, 0.056))
    jawbone = both_sides(lambda p: capsule(p, (0.058, 0.005, 1.640), (0.016, -0.074, 1.606), 0.014, 0.013))
    chin = lambda p: ellipsoid(p, (0, -0.080, 1.609), (0.021, 0.017, 0.017))
    cheek = both_sides(lambda p: ellipsoid(p, (0.043, -0.060, 1.680), (0.028, 0.029, 0.022)))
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
        d = smin(d, bridge(p), 0.010 + soft)
        d = smin(d, smin(tip(p), wing(p), 0.0045 + soft / 2), 0.0055 + soft)
        d = smin(d, smin(up_l(p), low_l(p), 0.0012 + soft / 2), 0.0038 + soft)
        if soft:
            return smin(d, neck(p), 0.028)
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


def helmet_pads():
    """the ear pads and the liner that shows at the shell's edge"""
    def f(p):
        y, z = p[:, 1], p[:, 2]
        pad_z = np.interp(y, [-0.055, -0.040, -0.02, 0.015, 0.045, 0.07], [1.76, 1.700, 1.650, 1.628, 1.640, 1.68])
        pad = smax(smax(_shell(p) + 0.006, -(_shell(p) + 0.022), 0.004), pad_z - z, 0.010)
        pad = smax(pad, np.maximum(-y - 0.052, y - 0.075), 0.008)
        liner = smax(smax(_shell(p) + 0.005, -(_shell(p) + 0.016), 0.003), helmet_edge(p) - 0.0045 - z, 0.003)
        return smin(pad, liner, 0.004)
    return f


def helmet_soft(skin=None):
    """the pads, the chin strap and its buckle, on `skin` (the rider's own face when none is given)"""
    skin, pads = skin or face(), helmet_pads()
    return lambda p: np.minimum(pads(p), np.minimum(*chin_strap(p, skin(p))))


def helmet_clip(p):
    """the goggle strap's clip and the fit dial at the back"""
    clip = rbox(p, (0, 0.148, 1.738), (0.0085, 0.007, 0.030), 0.004)
    dial = smax(np.hypot(p[:, 0], p[:, 2] - 1.668) - 0.0165 - 0.0009 * np.cos(18 * np.arctan2(p[:, 2] - 1.668, p[:, 0])),
                np.abs(p[:, 1] - 0.142) - 0.008, 0.003)
    return np.minimum(clip, dial)


def helmet(skin=None):
    a, b = helmet_shell(), helmet_soft(skin)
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


# The goggles wrap round an upright axis behind the face: (arc length from the front, radius, height). Their proportions are
# the common ones of six current models, measured off product photos: a frame 1.7 to 1.75 times as wide as high, the nose
# cut a third of the height deep and a quarter of the width across where it flares, the lowest points beside the nose, the
# bottom edge rising a quarter of the height to the temples, the lens bent both ways (toric), its sides 5 cm behind its front.
GOG_AXIS, GOG_R, GOG_Z = np.array([0.0, -0.0200]), 0.100, 1.7260
GOG_HALF, GOG_HIGH, GOG_GAP, LENS_IN = 0.0865, 0.091, 0.003, 0.0045
GOG_EDGE = [  # the frame's edge seen from the front: (share of the half width, share of the height down from the top)
    (0.0, 0.0), (0.30, 0.010), (0.58, 0.05), (0.80, 0.125), (0.93, 0.225), (0.995, 0.40), (1.0, 0.56), (0.965, 0.72),
    (0.87, 0.845), (0.72, 0.94), (0.56, 0.99), (0.42, 1.0), (0.33, 0.975), (0.262, 0.91), (0.205, 0.82), (0.150, 0.735),
    (0.080, 0.69), (0.0, 0.675)]


def goggle_space(p):
    x, y, dz = p[:, 0] - GOG_AXIS[0], p[:, 1] - GOG_AXIS[1], p[:, 2] - GOG_Z
    # the upright curve and a lean in toward the cheeks, as if the radius grew off the middle height
    return GOG_R * np.arctan2(x, -y), np.hypot(x, y) + 2.0 * dz ** 2 - 0.03 * dz, dz


@functools.lru_cache(maxsize=None)
def _goggle_map(step=0.0005, wide=0.135, high=0.075):
    """the distance off the frame's edge over (arc, height), once, on a grid"""
    k = np.array(GOG_EDGE)
    pts = np.stack([GOG_R * np.arcsin(k[:, 0] * GOG_HALF / GOG_R), GOG_HIGH * (0.5 - k[:, 1])], axis=1)
    pts = np.concatenate([pts, pts[-2:0:-1] * (-1, 1)])
    for _ in range(4):  # corner cutting: the points' smooth closed curve
        after = np.roll(pts, -1, axis=0)
        pts = np.stack([.75 * pts + .25 * after, .25 * pts + .75 * after], axis=1).reshape(-1, 2)
    a, z = np.arange(-wide, wide + step, step), np.arange(-high, high + step, step)
    q = np.stack(np.meshgrid(a, z, indexing="ij"), axis=-1).reshape(-1, 2)
    best, inside = np.full(len(q), 1.0), np.zeros(len(q), bool)
    for b, c in zip(pts, np.roll(pts, -1, axis=0)):
        e, w = c - b, q - b
        t = np.clip(w @ e / max(e @ e, 1e-15), 0, 1)
        best = np.minimum(best, np.hypot(*(w - t[:, None] * e).T))
        cross = (b[1] > q[:, 1]) != (c[1] > q[:, 1])
        if cross.any():
            inside[cross] ^= q[cross, 0] < b[0] + (q[cross, 1] - b[1]) * e[0] / e[1]
    return np.where(inside, -best, best).reshape(len(a), len(z)), a[0], z[0], step


def goggle_outline(a, dz, inset=0.0):
    """the distance off the frame's edge seen from the front, in (arc, height); `inset` for the lens' own"""
    grid, a0, z0, step = _goggle_map()
    u = np.clip((a - a0) / step, 0, grid.shape[0] - 1.001)
    v = np.clip((dz - z0) / step, 0, grid.shape[1] - 1.001)
    i, k = u.astype(int), v.astype(int)
    fu, fv = u - i, v - k
    return ((grid[i, k] * (1 - fu) + grid[i + 1, k] * fu) * (1 - fv)
            + (grid[i, k + 1] * (1 - fu) + grid[i + 1, k + 1] * fu) * fv) + inset


def goggle_shell(p):
    """the hard frame: a slim rim round a flush lens, its body behind it, the outriggers to the strap"""
    a, rho, dz = goggle_space(p)
    o = goggle_outline(a, dz)
    rim = smax(np.abs(rho - GOG_R + 0.005) - 0.005, smax(o, -(o + 0.0055), 0.001), 0.0022)
    body = smax(smax(np.abs(rho - GOG_R + 0.0085) - 0.0075, o + 0.0015, 0.004), -(o + 0.0095), 0.003)
    q = np.column_stack([np.abs(p[:, 0]), p[:, 1], np.zeros(len(p))])
    tall = 0.0185 + 0.0105 * smoothstep(-0.040, -0.066, p[:, 1])
    side = smax(capsule(q, (0.0815, -0.066, 0), (0.1000, -0.022, 0), 0.0042), np.abs(dz - 0.003) - tall, 0.003)
    return np.minimum(smin(rim, body, 0.0015), side)


def goggle_foam(p):
    """the foam from the frame back onto the face, coming in to the sides of the nose; `goggle_frame` lays it on the skin"""
    a, rho, dz = goggle_space(p)
    o = goggle_outline(a, dz)
    nose = smoothstep(0.036, 0.020, np.abs(a)) * smoothstep(0.005, -0.015, dz) * smoothstep(-0.049, -0.036, dz)
    return smax(smax(rho - GOG_R + 0.0145, 0.050 - rho, 0.004), smax(o - 0.0005 - 0.0130 * nose, -(o + 0.013), 0.004), 0.004)


def goggle_frame(skin=None):
    """the frame and its foam, fitted to `skin` (the rider's own face when none is given)"""
    skin = skin or face()

    def f(p):
        s = skin(p)
        return np.minimum(smax(goggle_shell(p), GOG_GAP - s, 0.003), smax(goggle_foam(p), -0.0012 - s, 0.001))
    return _on_head(f)


def goggle_lens():
    """a big lens bent both ways round the face, flush in its rim"""
    def f(p):
        a, rho, dz = goggle_space(p)
        return smax(np.abs(rho - GOG_R + 0.0052) - 0.0040, goggle_outline(a, dz, LENS_IN), 0.0020)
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


def _capped(p):
    """under both the helmet and the beanie, or behind the goggles"""
    a, rho, dz = goggle_space(head_space(p))
    eyes = (goggle_outline(a, dz) < -0.013) & (p[:, 1] < 0) & (rho < GOG_R - 0.010)
    return (np.maximum(helmet()(p), beanie()(p)) < -0.004) | eyes


def covered(p):
    """head skin nobody can see: capped, or down in the gaiter"""
    return _capped(p) | (p[:, 2] < 1.555)


def under_knit(p):
    """the balaclava's knit nobody can see: capped, or down in the collar"""
    return _capped(p) | (p[:, 2] < 1.520)


# ---------------------------------------------------------------- collar, hood, gaiter

COLLAR_KEYS = [(1.455, 0, 0.010, 0.094, 0.094, 0.088, 0.096), (1.50, 0, 0.008, 0.099, 0.099, 0.104, 0.102),
               (1.545, 0, 0.004, 0.090, 0.090, 0.103, 0.095),
               (1.575, 0, 0.002, 0.082, 0.082, 0.099, 0.086), (1.64, 0, 0.000, 0.077, 0.077, 0.098, 0.080)]


def _slack(z, th):
    """soft cloth standing by itself: a fold or two leaning round it, less at the front where the zip holds it"""
    front = np.exp(-((th + np.pi / 2) / 0.45) ** 2)
    up = smoothstep(1.50, 1.54, z)
    d = 0.0046 * np.sin(2 * np.pi * (z - 1.50) / 0.052 + 1.7 * np.sin(2 * th + 0.6)) + 0.0022 * np.sin(3 * th + 1.1)
    return up * (d * (1 - 0.75 * front) + 0.0015 * front)


COLLAR_IN = Loft(COLLAR_KEYS, n=2.1, cap=(False, False), disp=lambda z, th: _slack(z, th) - 0.0075)


def collar_top(p):
    """the collar's top edge: higher behind, not quite level"""
    th = np.arctan2(p[:, 1], p[:, 0])
    return 1.594 + 0.12 * p[:, 1] + 0.0030 * np.sin(2 * th + 0.5) + 0.0018 * np.sin(5 * th)


def collar():
    """the soft stand collar the hood is sewn to, leaning in to the neck"""
    out = Loft(COLLAR_KEYS, n=2.1, cap=(False, False), disp=_slack)

    def f(p):
        d = smax(out(p), -COLLAR_IN(p), 0.003)
        return smax(d, np.maximum(p[:, 2] - collar_top(p), -0.040 - C.neck_line(p)), 0.006)
    return f


HOOD_RIM = np.array([  # the brim's middle line, left side: from behind the neck round to the front of the collar
    (0.0, 0.140, 1.580), (0.058, 0.130, 1.577), (0.094, 0.090, 1.564), (0.104, 0.038, 1.542), (0.097, -0.024, 1.520),
    (0.066, -0.074, 1.502)])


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
        roll = np.min([capsule(np.column_stack([ax, y, z]), a, b, r0, r1) for a, b, r0, r1 in
                       zip(HOOD_RIM[:-1], HOOD_RIM[1:], (0.026, 0.026, 0.027, 0.025, 0.021), (0.026, 0.027, 0.025, 0.021, 0.012))], axis=0)
        d = smin(d, roll - 0.6 * sag, 0.022)
        mouth = ellipsoid(p, (0, 0.112, 1.594), (0.078, 0.020, 0.062))  # down into it, behind the neck
        d = smax(d, -mouth, 0.014)
        neck = ellipsoid(p, (0, 0.0, 1.56), (0.083, 0.088, 0.16))  # into the collar's wall: the brim grows out of it
        return smax(d, -neck, 0.010)
    return f


def balaclava():
    """
    a thin stretch knit over the nose, the mouth, the jaw and the neck, down into the collar: the face's own shape with
    its fine parts bridged, 2 mm off the skin, so it runs under the goggles' foam, the chin strap and the helmet
    """
    face_, neck = face(soft=0.014), Loft(NECK_KEYS, n=2.0, cap=(True, True), round_r=0.008,
                                         disp=lambda z, th: 0.0016 * np.sin(2 * np.pi * z / 0.034 + 1.3 * np.sin(2 * th + 0.4)))

    def f(p):
        tube = smax(neck(p), COLLAR_IN(p) + 0.0008 + 1.2 * np.maximum(p[:, 2] - collar_top(p) + 0.010, 0), 0.003)
        return smin(face_(p) - 0.0022, tube, 0.022)
    return f


NECK_KEYS = [(1.49, 0, 0.010, 0.096, 0.096, 0.106, 0.098), (1.55, 0, 0.004, 0.090, 0.090, 0.102, 0.092),
             (1.578, 0, 0.002, 0.084, 0.084, 0.098, 0.084), (1.598, 0, 0.004, 0.073, 0.073, 0.088, 0.073),
             (1.618, 0, 0.008, 0.058, 0.058, 0.066, 0.060)]


def gaiter():
    """a knit neck tube bunched up between the collar and the jaw: it fills the collar to the wall and closes on the neck"""
    fold = lambda z, th: 0.0032 * np.sin(2 * np.pi * z / 0.021 + 1.6 * np.sin(th + 0.7) + 0.9 * np.sin(3 * th))
    tube = Loft(NECK_KEYS, n=2.0, cap=(True, True), disp=fold, round_r=0.008)

    def f(p):
        inside = COLLAR_IN(p) + 0.0008 + 1.2 * np.maximum(p[:, 2] - collar_top(p) + 0.010, 0)  # and in from its edge
        return smax(smax(tube(p), inside, 0.003), p[:, 2] - (1.604 + 0.12 * p[:, 1]), 0.010)
    return f


# ---------------------------------------------------------------- hands

HAND = np.array([0.19, 0.0, 0.95])  # the left hand joint; the fist hangs below it, the thumb forward (-y)
FINGERS = [  # (across, how thick, how far down its knuckle): index, middle, ring, little
    (-0.0345, 0.0122, -0.086), (-0.0115, 0.0128, -0.090), (0.0115, 0.0124, -0.088), (0.0335, 0.0112, -0.081)]


THUMB = [(-0.006, -0.032, -0.030), (-0.011, -0.0530, -0.058), (-0.0215, -0.0590, -0.086), (-0.0305, -0.0585, -0.106)]
MITTEN_THUMB = [(-0.006, -0.034, -0.032), (-0.0125, -0.0580, -0.062), (-0.0245, -0.0670, -0.091)]
MITTEN = (0.0, 0.0150, -0.0865)  # the mitten's fingers, as one
MITTEN_HALF = 0.0315  # across


def finger_line(y, r, k):
    """a finger's joints in the loose fist, from inside the palm to the tip, and its girth down it"""
    return ([(0.0065, y, k + 0.016), (0.0085, y * 1.02, k - 0.006), (0.0030, y * 1.02, k - 0.036), (-0.0215, y * 0.98, k - 0.046),
             (-0.0345, y * 0.96, k - 0.026)], [r * 1.02, r, r * 0.95, r * 0.92, r * 0.86])


def _finger(q, y, r, k):
    pts, rs = finger_line(y, r, k)
    d = capsule(q, pts[0], pts[1], rs[0])
    for i in (1, 2, 3):
        d = smin(d, capsule(q, pts[i], pts[i + 1], rs[i], rs[i + 1]), 0.0022)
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
        th = THUMB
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
        across = np.column_stack([q[:, 0], q[:, 1] - np.clip(q[:, 1], -MITTEN_HALF, MITTEN_HALF), q[:, 2]])
        d = smin(smin(cuff, palm, 0.018), _finger(across, *MITTEN), 0.006)
        th = MITTEN_THUMB
        t = capsule(q, th[0], th[1], 0.0175, 0.0165)
        t = smin(t, capsule(q, th[1], th[2], 0.0165, 0.0150), 0.004)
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


def pull_loop(p):
    """the webbing loop at the back of the shaft's top, that the boot is pulled on by"""
    ring = np.abs(np.hypot((p[:, 1] - 0.074) / 0.8, (p[:, 2] - 0.258) / 1.4) - 0.0125) - 0.0018
    return smax(ring, np.abs(p[:, 0] - BOOT_X) - 0.008, 0.001)


def boot_worn(p):
    """the left boot as the pants hang over it: its shaft with the padded top, and room for the loop at the back"""
    return np.minimum(_upper(p) - 0.004, capsule(p, (BOOT_X, 0.066, 0.25), (BOOT_X, 0.076, 0.262), 0.014))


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
        return np.minimum(d, pull_loop(p))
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
