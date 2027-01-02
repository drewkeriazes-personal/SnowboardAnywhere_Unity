"""
The local's head as signed distances (no bpy here): skull, face, lids, ears and neck, and the round eyes behind the lids.

Frame: rider_model's (Blender, metres, facing -y, x to his left, z up), on the rider's own head joint, so the rider's
helmet and goggles (kit_shapes.py) fit him.

The proportions are ratios measured off several photos of a real person, by eye and ruler, scaled by 63 mm between the
pupils. Seen from the front: face width at the cheekbones 2.2 eye spacings, at the mouth 1.85; eye to chin 1.84, eye to the
nose's base 0.76, eye to mouth 1.12, eye to hairline 1.10; nose 0.58 wide, mouth 0.83, moustache 1.1. No photo is in the repo.
"""
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.append(os.path.join(HERE, "..", "rider_model"))
from sdf import Loft, both_sides, capsule, ellipsoid, rbox, smax, smin, smoothstep  # noqa: E402

EYE = np.array([.0315, -.0715, 1.7165])  # the left eyeball's middle
BALL = .0122
LID = .0139  # the lids' outside, from the same middle
MOUTH_Z = 1.6435

# front half of the head by height: (z, cx, cy, left, right, front, back)
FACE = [(1.595, 0, 0, .012, .012, .060, .03), (1.601, 0, 0, .0250, .0250, .0745, .03), (1.609, 0, 0, .0365, .0365, .0825, .03),
        (1.619, 0, 0, .0462, .0462, .0850, .03), (1.631, 0, 0, .0535, .0535, .0852, .04), (1.645, 0, 0, .0588, .0588, .0870, .04),
        (1.662, 0, 0, .0630, .0630, .0880, .05), (1.680, 0, 0, .0660, .0660, .0872, .05), (1.700, 0, 0, .0680, .0680, .0855, .05),
        (1.718, 0, 0, .0690, .0690, .0860, .05), (1.736, 0, 0, .0692, .0692, .0905, .05), (1.755, 0, 0, .0700, .0700, .0912, .05),
        (1.772, 0, 0, .0665, .0665, .0850, .05), (1.786, 0, 0, .0560, .0560, .0720, .05)]


# the nose from its base up to between the brows, a wedge with a broad flat ridge: (z, cx, cy, left, right, front, back)
NOSE = [(1.6690, 0, -.0800, .0140, .0140, .0285, .01), (1.6760, 0, -.0800, .0138, .0138, .0345, .01), (1.6820, 0, -.0800, .0132, .0132,
    .0338, .01),
        (1.6920, 0, -.0800, .0122, .0122, .0298, .01), (1.7030, 0, -.0800, .0114, .0114, .0247, .01), (1.7140, 0, -.0800, .0106, .0106,
            .0195, .01),
        (1.7240, 0, -.0800, .0106, .0106, .0150, .01), (1.7340, 0, -.0800, .0120, .0120, .0132, .01)]


def under_jaw(p):
    """over 0 below the jaw's line, from the chin up to the ear"""
    return (1.6010 + .40 * np.maximum(p[:, 1] + .066, 0) - p[:, 2]) / 1.08


def ear(p):
    """the left ear in its own frame: x out of the head, y back, z up"""
    a, b = np.radians(20), np.radians(-8)
    out = np.array([np.cos(a), np.sin(a), 0])
    back = np.array([-np.sin(a) * np.cos(b), np.cos(a) * np.cos(b), np.sin(b)])
    q = (p - np.array([.0725, .0120, 1.7030])) @ np.stack([out, back, np.cross(out, back)], 1)
    x, y, z = q.T
    yy = y - .004 * smoothstep(-.01, .03, z)
    wide = np.interp(z, [-.032, -.020, 0, .018, .031], [.0075, .0105, .0145, .0175, .0130])
    d = smax(ellipsoid(np.column_stack([x, yy, z]), (.004, 0, 0), (.0055, .0190, .0325)), np.abs(yy) - wide - .002, .004)
    ring = np.hypot(yy / .0155, (z - .004) / .0270)
    helix = np.hypot((ring - 1) * .018, x - .0075) - .0032
    helix = helix + .02 * smoothstep(-.010, -.020, z) + .02 * smoothstep(-.004, -.010, yy) * smoothstep(.010, .000, z)
    anti = capsule(q, (.0068, .0060, -.014), (.0068, .0065, .010), .0028)
    d = smin(smin(d, helix, .004), anti, .004)
    bowl = ellipsoid(q, (.0100, -.0025, -.003), (.0052, .0080, .0110))
    d = smax(d, -bowl, .003)
    tragus = ellipsoid(q, (.0055, -.0118, -.004), (.0042, .0035, .0060))
    return smin(d, tragus, .003)


def lids(p, close=0.0):
    """(the lids' shell, over 0 outside the slit between them) round the left eye"""
    q = p - EYE
    r = np.linalg.norm(q, axis=1)
    u = q[:, 0]
    w = np.clip(1 - np.abs(u / .0146) ** 2.1, 0, 1)
    tilt = .05 * u
    up = .0042 * w ** .62 + tilt - .0004 - .0080 * close * w
    low = -.0045 * w ** .80 + tilt - .0004
    slit = np.maximum(q[:, 2] - up, low - q[:, 2])
    slit = np.maximum(slit, np.abs(u) - .0144)
    return r - LID, np.where(q[:, 1] < 0, slit, 1.0)


def head(p):
    s = np.column_stack([np.abs(p[:, 0]), p[:, 1:]])
    face = smax(Loft(FACE, n=2.25, cap=(True, True), round_r=.014)(p), under_jaw(p), .020)
    skull = ellipsoid(p, (0, .012, 1.7385), (.0755, .1020, .0885))
    d = smin(face, skull, .030)
    d = smin(d, capsule(s, (.0560, .0060, 1.6540), (.0240, -.0560, 1.6190), .0115, .0115), .024)  # the jaw's edge
    d = smin(d, ellipsoid(s, (.0420, -.0490, 1.6900), (.0195, .0270, .0170)), .034)  # the cheekbone
    d = smin(d, ellipsoid(p, (0, -.0735, 1.6165), (.0205, .0140, .0135)), .018)  # a small round chin, no further out than the lip
    d = smin(d, ellipsoid(p, (0, -.0735, 1.6480), (.0340, .0205, .0240)), .014)  # the teeth's curve
    d = smin(d, capsule(s, (.0090, -.0880, 1.7310), (.0450, -.0745, 1.7345), .0078, .0062), .012)  # the brow's ridge

    socket = ellipsoid(s, (.0300, -.0990, 1.7145), (.0200, .0195, .0108))
    d = smax(d, -socket, .012)
    shell, slit = lids(s)
    d = smin(d, shell, .0042)
    d = d + .0010 * np.exp(-((np.hypot(s[:, 0] - EYE[0], s[:, 2] - EYE[2] + .004) - .0128) / .0016) ** 2) \
        * smoothstep(-.064, -.074, s[:, 1]) * (s[:, 2] > EYE[2] + .002)  # the crease over the upper lid
    d = smax(d, -np.maximum(slit, shell - .002), .0009)
    d = smax(d, -(np.linalg.norm(s - EYE, axis=1) - BALL - .0002), .0005)

    nose = Loft(NOSE, n=1.75, cap=(True, True), round_r=.004)(p)
    tip = ellipsoid(p, (0, -.1070, 1.6768), (.0102, .0098, .0084))
    wing = ellipsoid(s, (.0125, -.0965, 1.6735), (.0062, .0115, .0070))
    d = smin(d, nose, .0085)
    d = smin(d, smin(tip, wing, .0060), .0060)
    d = smax(d, -ellipsoid(s, (.0064, -.1020, 1.6660), (.0034, .0066, .0030)), .0020)

    # lips: the upper a shallow bow, full in the middle; the lower one fuller, both thinning into the corners
    upper = smin(capsule(s, (0, -.0922, 1.6464), (.0100, -.0912, 1.6468), .0040, .0038),
                 capsule(s, (.0100, -.0912, 1.6468), (.0240, -.0838, 1.6442), .0038, .0014), .003)
    lower = smin(capsule(s, (0, -.0918, 1.6392), (.0090, -.0908, 1.6396), .0050, .0046),
                 capsule(s, (.0090, -.0908, 1.6396), (.0230, -.0838, 1.6434), .0046, .0014), .003)
    d = smin(d, smin(upper, lower, .0016), .0060)
    d = smax(d, -ellipsoid(p, (0, -.1005, 1.6585), (.0030, .0065, .0055)), .0060)  # under the nose
    d = smax(d, -ellipsoid(p, (0, -.0975, 1.6290), (.0160, .0080, .0042)), .0080)  # under the lower lip
    fold = capsule(s, (.0200, -.0940, 1.6700), (.0320, -.0790, 1.6420), 0)
    d = d + .0008 * np.exp(-(fold / .0055) ** 2)
    line = np.exp(-((p[:, 2] - MOUTH_Z - .6 * p[:, 0] ** 2) / .0013) ** 2) * smoothstep(.0250, .0170, s[:, 0])
    d = d + .0013 * line * (p[:, 1] < -.065)
    frown = np.exp(-((s[:, 0] - .0062) / .0016) ** 2) * smoothstep(1.727, 1.733, p[:, 2]) * smoothstep(1.752, 1.742, p[:, 2])
    d = d + .0002 * frown * (p[:, 1] < -.07)

    neck = Loft([(1.40, 0, .034, .064, .064, .058, .058), (1.48, 0, .026, .0535, .0535, .0550, .0570), (1.55, 0, .022, .0490, .0490,
        .0550, .0560),
                 (1.61, 0, .022, .0485, .0485, .0550, .0590), (1.68, 0, .026, .0480, .0480, .0530, .0610)], n=2.05, cap=(False, True))(p)
    neck = smin(neck, capsule(s, (.0530, .0240, 1.6450), (.0140, -.0270, 1.4700), .0095), .018)
    neck = smin(neck, ellipsoid(p, (0, -.0340, 1.5640), (.0095, .0095, .0150)), .012)
    neck = smin(neck, capsule(p, (0, -.0520, 1.6180), (0, -.0300, 1.5960), .0150, .0200), .022)  # the soft of the throat
    d = smin(d, neck, .024)
    return smin(d, ear(s), .0050)


def eyes(p):
    """the left eye: a ball with the cornea's dome on it"""
    q = p - EYE
    return smin(np.linalg.norm(q, axis=1) - BALL, np.linalg.norm(q - np.array([0, -.0052, 0]), axis=1) - .0078, .0008)


def near(f, lo, hi, step=.006, band=2.2):
    """`f` worked out fully only close to its surface, else read off a coarse grid: ten times quicker to mesh finely"""
    lo, hi = np.asarray(lo) - step, np.asarray(hi) + 2 * step
    n = np.ceil((hi - lo) / step).astype(int) + 1
    g = np.stack(np.meshgrid(*[lo[i] + step * np.arange(n[i]) for i in range(3)], indexing="ij"), -1).reshape(-1, 3)
    grid = np.concatenate([f(g[i:i + 200000]) for i in range(0, len(g), 200000)]).reshape(n)

    def quick(p):
        i = np.clip(np.rint((p - lo) / step).astype(int), 0, n - 1)
        d = grid[tuple(i.T)].copy()
        k = np.abs(d) < band * step
        if k.any():
            d[k] = f(p[k])
        return d
    return quick
