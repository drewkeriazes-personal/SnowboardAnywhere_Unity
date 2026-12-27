"""
What each piece of the rider's kit is made of and how it is sewn: for points on a piece's pattern, the relief (m), the
cloth's own colour, how much the outfit tints it, how smooth it is, its weave or grain, and the accent colour's share.
Measured on the pattern (cloth_cut.py's sheets before they are draped; the modelled pieces as they are), so a seam runs
straight along the cloth and folds with it. No bpy here.
"""
import numpy as np

import cloth_cut as C
import kit_shapes as K
from sdf import capsule, smoothstep

MM = 0.001
BLACK, CHARCOAL, STEEL, BONE, GUM = (np.array(c) for c in ((.030, .031, .034), (.060, .062, .068), (.32, .33, .35), (.66, .62, .53),
                                                           (.34, .22, .12)))
WOVEN, KNIT, LEATHER, RUBBER, PLASTIC = 1.0, 0.0, -1.0, -0.6, -0.12


class Coat:
    """
    `own` the cloth's fixed colour and `dye` how much of the outfit's colour it takes: the look is own + dye * colour, so
    the two blend across an edge, and down the mips, without the light fringe a mask over one colour gives
    """

    def __init__(self, n, rgb=.93, tint=1.0, smooth=.30, weave=WOVEN):
        self.h = np.zeros(n)
        self.own, self.dye = np.ones((n, 3)) * rgb * (1 - tint), np.ones(n) * np.mean(rgb) * tint
        self.smooth, self.weave, self.accent = (np.full(n, float(x)) for x in (smooth, weave, 0.0))

    def fill(self, k, rgb=None, tint=0.0, smooth=None, weave=None, accent=None):
        """lay a material over the share k (0..1) of each point; rgb None keeps the colour under it"""
        k = np.clip(k, 0, 1)
        if rgb is not None:
            self.own += (np.asarray(rgb) * (1 - tint) - self.own) * k[:, None]
            self.dye += (np.mean(rgb) * tint - self.dye) * k
        for name, x in (("smooth", smooth), ("weave", weave), ("accent", accent)):
            if x is not None:
                a = getattr(self, name)
                a += (x - a) * k

    def tone(self, by):
        """the colour times `by`, a number or one per channel for each point"""
        by = np.asarray(by)
        self.own *= by if by.ndim == 2 else by[:, None]
        self.dye *= by.mean(axis=1) if by.ndim == 2 else by

    def shade(self, k, by):
        self.tone(1 + (by - 1) * np.clip(k, 0, 1))

    def seam(self, d, s, on=1.0, stitch=1, gap=4.2 * MM, width=1.0):
        """
        a sewn line: d the distance across it, s along it (m), `on` where it runs. The cloth dips into the join and swells
        beside it; `stitch` rows of thread run on the + side (0 none, 1, 2), or both sides (-1)
        """
        near = np.abs(d) < 0.022
        if not near.any():
            return
        pucker = 0.75 + 0.25 * np.sin(s * 2 * np.pi / 0.013 + 1.7 * np.sin(s * 41))
        self.h += on * width * (-0.95 * MM * np.exp(-(d / (1.25 * MM)) ** 2) + 0.55 * MM * pucker
                                * np.exp(-((np.abs(d) - 4.5 * MM) / (5 * MM)) ** 2))
        self.shade(on * np.exp(-(d / (1.1 * MM)) ** 2), .50)
        rows = {0: (), 1: (gap,), 2: (gap, gap + 5.5 * MM), -1: (gap, -gap)}[stitch]
        for r in rows:
            self.stitches(d - r, s, on)

    def stitches(self, d, s, on=1.0):
        dash = smoothstep(0.10, 0.22, np.abs(((s / (4.6 * MM)) % 1) - 0.5))
        thread = np.exp(-(d / (0.75 * MM)) ** 2)
        self.h += on * MM * (-0.42 * np.exp(-(d / (1.5 * MM)) ** 2) + 0.50 * thread * dash)
        self.shade(on * thread * (1 - dash), .62)

    def zip(self, d, s, half, on=1.0, tape=6.5 * MM, puller=True):
        """a water-resistant zip: dark tape pressed in the cloth, the coil down its middle; s runs -half..half"""
        end = smoothstep(half, half - 1.2 * MM, np.abs(s))
        k = on * end * smoothstep(tape, tape - 1.0 * MM, np.abs(d))
        self.h += on * end * (-0.9 * MM) * smoothstep(tape + 1.2 * MM, tape - 0.4 * MM, np.abs(d))
        self.fill(k, BLACK, 0, .52, PLASTIC)
        coil = np.exp(-(d / (1.7 * MM)) ** 2)
        teeth = 0.6 + 0.4 * np.sin(s * 2 * np.pi / (2.8 * MM))
        self.h += k * coil * 1.0 * MM * teeth
        self.fill(k * coil * teeth, CHARCOAL * 1.6, 0, .6)
        self.stitches(np.abs(d) - tape - 2.4 * MM, s, on * end)
        if puller:
            tab = on * smoothstep(0.6 * MM, -0.6 * MM, np.maximum(np.abs(d) - 3.4 * MM, np.abs(s - half + 0.013) - 0.012))
            self.h += tab * 2.2 * MM
            self.fill(tab, STEEL * .55, 0, .62, 0)

    def patch(self, d, up=1.2 * MM, on=1.0, edge=1.0 * MM):
        """a layer sewn on: d its outline (negative inside); returns its share"""
        k = on * smoothstep(edge, -edge, d)
        self.h += k * up
        self.shade(on * np.exp(-((d - 0.6 * MM) / (1.2 * MM)) ** 2), .60)
        return k


def noise(p, size, seed=0):
    """smooth value noise in -1..1 at points p (m), its cells `size` across"""
    x = p / size + seed * 17.31
    i = np.floor(x)
    f = x - i
    f = f * f * (3 - 2 * f)

    def at(o):
        k = (i + o) @ np.array([12.9898, 78.233, 37.719])
        return (np.sin(k) * 43758.5453) % 1 * 2 - 1
    out = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = (f[:, 0] if a else 1 - f[:, 0]) * (f[:, 1] if b else 1 - f[:, 1]) * (f[:, 2] if c else 1 - f[:, 2])
                out = out + w * at(np.array([a, b, c]))
    return out


def iso(f, p, eps=0.0015):
    """a field's zero as a distance, metres"""
    v = f(p)
    g = np.stack([(f(p + eps * e) - f(p - eps * e)) / (2 * eps) for e in np.eye(3)], axis=1)
    return v / np.maximum(np.linalg.norm(g, axis=1), 1e-6)


def box(a, b, ha, hb, r):
    qa, qb = np.abs(a) - (ha - r), np.abs(b) - (hb - r)
    return np.hypot(np.maximum(qa, 0), np.maximum(qb, 0)) + np.minimum(np.maximum(qa, qb), 0) - r


def segment(a, b, p0, p1):
    """(across, along from the middle, half length) of points (a, b) about a line in the plane"""
    p0, p1 = np.array(p0), np.array(p1)
    u = (p1 - p0) / np.linalg.norm(p1 - p0)
    m = (p0 + p1) / 2
    return (a - m[0]) * u[1] - (b - m[1]) * u[0], (a - m[0]) * u[0] + (b - m[1]) * u[1], np.linalg.norm(p1 - p0) / 2


def worn_cloth(c, p, seed=0):
    """what no cloth is without: small creases, and a shade that wanders"""
    c.h += 0.42 * MM * (np.abs(noise(p * [1, 1, .6], .021, seed)) + 0.5 * np.abs(noise(p, .009, seed + 1)))
    c.tone(1 + .030 * noise(p, .055, seed + 2) + .018 * noise(p, .013, seed + 3))
    c.smooth += .04 * noise(p, .04, seed + 4)


PEAKS = [(-.088, -.040), (-.034, .040), (-.018, .018), (.006, .056), (.030, .010), (.044, .028), (.088, -.040)]


def peaks(a, b, k=1.0):
    """our own mark, a ridge line of three peaks over a bar: negative inside"""
    xs, zs = np.array(PEAKS).T * k
    top = np.interp(a, xs, zs, left=-1, right=-1)
    ridge = np.maximum(b - top, -0.040 * k - b) * 0.72
    inner = np.maximum(b - top + 0.013 * k, -0.031 * k - b) * 0.72  # an outline above, solid snow caps under the tips
    caps = np.maximum(ridge, -(b - top + 0.030 * k + 0.006 * k * np.sin(a / k * 420)) * 0.7)
    bar = box(a, b + 0.052 * k, 0.088 * k, 0.0045 * k, 0.001 * k)
    return np.minimum(np.minimum(np.maximum(ridge, -inner), caps), bar)


# ---------------------------------------------------------------- the clothes

def jacket(p, n):
    c = Coat(len(p), smooth=.32)
    worn_cloth(c, p)
    x, y, z = p.T
    q = C.left(p)
    ax = q[:, 0]
    along, across, behind = C.on_arm(q).T
    trunk = smoothstep(.02, -.02, iso(lambda v: C.arm_share(C.left(v)) - .60, p))
    sleeve = 1 - trunk
    front, back = smoothstep(.012, -.012, y), smoothstep(-.012, .012, y)
    hole = iso(lambda v: C.arm_share(C.left(v)) - .60, p)
    c.seam(-hole, np.arctan2(y, z - 1.42) * .11, stitch=2)
    # the yokes, a hair deeper in tone so the block reads from the chase camera
    fy, by = z - (1.352 + .10 * (ax - .1)), z - (1.372 - .05 * ax)
    c.seam(fy, x, trunk * front, stitch=2)
    c.seam(by, x, trunk * back, stitch=2)
    c.shade(trunk * (front * smoothstep(-1 * MM, 1 * MM, fy) + back * smoothstep(-1 * MM, 1 * MM, by)), .86)
    c.seam(y, z, trunk * smoothstep(1.345, 1.33, z) * (ax > .1), stitch=1)
    c.seam(y, x, trunk * smoothstep(1.44, 1.46, z), stitch=1)  # over the shoulder
    # princess seams down the back, from the yoke to the hem
    c.seam(ax - (.112 - .05 * (z - 1.0)), z, trunk * back * smoothstep(1.372, 1.360, z) * (y > .05), stitch=1)
    # sleeves: the seam under the arm, one down the back of it, darts that bend the elbow, the cuff
    c.seam(behind, along, sleeve * (across < 0), stitch=1)
    c.seam(across - .012, along, sleeve * (behind > .02) * smoothstep(.03, .05, along), stitch=2)
    for t in (.255, .280, .305):
        c.seam(along - t, across, sleeve * (behind > .035) * smoothstep(.040, .030, np.abs(across + .03)), stitch=0)
    c.seam(along - (C.CUFF_AT - .030), behind + across, sleeve, stitch=2)
    c.shade(smoothstep(C.CUFF_AT - .031, C.CUFF_AT - .029, along) * sleeve, .90)
    c.stitches(along - (C.CUFF_AT - .004), behind + across, sleeve)
    round_ = np.arctan2(behind, across) * .056  # round the wrist from its outer side
    tab = box(round_ + .012, along - (C.CUFF_AT - .0165), .036, .0125, .004)
    k = c.patch(tab, 2.0 * MM, sleeve * (across > -.02))
    c.fill(k, None, None, .42, LEATHER * .7, accent=1)
    c.stitches(tab + 3.0 * MM, round_ + along, sleeve * (across > -.02))
    # the storm flap over the zip, its snaps, the zip showing down its edge
    chest = smoothstep(-.045, -.055, y)
    flap = np.maximum(np.abs(x - .0105) - .0225, z - 1.60)
    k = c.patch(flap, 2.6 * MM, chest, edge=.8 * MM)
    c.shade(k, .93)
    c.stitches(flap + 3.2 * MM, z, chest * (np.abs(x - .0105) > .012))
    c.stitches(flap + 8.0 * MM, z, chest * (np.abs(x - .0105) > .012))
    c.zip(x + .0185, z - 1.20, .345, chest, tape=6.0 * MM, puller=False)
    for zs in (.905, 1.02, 1.135, 1.25, 1.365, 1.48):
        r = np.hypot(x - .0105, z - zs)
        k = chest * smoothstep(6.4 * MM, 5.8 * MM, r)
        c.h += k * (1.3 * MM - .6 * MM * smoothstep(3.0 * MM, 2.0 * MM, r))
        c.fill(k, CHARCOAL, 0, .62, 0)
    # chest pockets with upright zips, hand pockets with slanted ones under a welt
    d, s, half = segment(ax, z, (.118, 1.185), (.104, 1.322))
    c.zip(d, s, half, chest * trunk)
    d, s, half = segment(ax, z, (.140, .985), (.172, 1.135))
    welt = box(d + .0135, s, .0085, half + .004, .002)
    c.patch(welt, 1.6 * MM, chest * trunk)
    c.zip(d, s, half, smoothstep(-.02, -.03, y) * trunk)
    c.zip(behind - .014, along - .125, .085, sleeve * (across < 0), puller=False)  # pit zips
    pocket = box(np.arctan2(behind, across) * .075 + .02, along - .165, .038, .050, .007)  # the pass pocket on the left arm
    on = sleeve * (across > 0) * (x > 0)
    c.patch(pocket, 1.3 * MM, on)
    c.stitches(pocket + 3 * MM, along + behind, on)
    c.zip(np.arctan2(behind, across) * .075 + .02 - .026, along - .165, .038, on, tape=4.5 * MM)
    # the hem: turned up and stitched, a cord in it with a toggle each side
    c.seam(z - (C.HEM + .027), x + y, trunk, stitch=1)
    c.stitches(z - (C.HEM + .005), x + y, trunk)
    c.h += trunk * 1.1 * MM * np.exp(-((z - C.HEM - .014) / .006) ** 2)
    tog = box(ax - .150, z - (C.HEM + .014), .0095, .0062, .003)
    k = c.patch(tog, 3.4 * MM, chest * trunk)
    c.fill(k, CHARCOAL, 0, .5, PLASTIC)
    # prints: the mark across the back, small on the chest, up the right sleeve
    ink = trunk * (y > .05) * smoothstep(.5 * MM, -.5 * MM, peaks(-x, z - 1.205, 1.18))
    ink = np.maximum(ink, trunk * chest * smoothstep(.3 * MM, -.3 * MM, peaks(x - .078, z - 1.392, .30)))
    ink = np.maximum(ink, sleeve * (across > 0) * (x < 0) * smoothstep(.4 * MM, -.4 * MM, peaks(-behind * 1.1, -(along - .10), .45)))
    c.fill(ink, None, None, .50, .55, accent=1)
    return c


def collar(p, n):
    c = Coat(len(p), smooth=.32)
    worn_cloth(c, p, 3)
    x, y, z = p.T
    top = K.collar_top(p)
    inside = smoothstep(.2, -.2, (n * np.column_stack([x, y, np.zeros(len(p))]) / np.maximum(np.hypot(x, y), 1e-6)[:, None]).sum(1))
    c.stitches(z - top + .007, np.arctan2(x, y) * .09, 1 - inside)
    c.seam(z - top + .034, np.arctan2(x, y) * .09, 1 - inside, stitch=1)
    c.fill(inside, CHARCOAL * 1.3, 0, .12, KNIT)
    chest = (y < -.03) * (1 - inside)
    flap = np.maximum(np.abs(x - .0105) - .0225, z - top + .002)
    c.patch(flap, 2.4 * MM, chest, edge=.8 * MM)
    c.stitches(flap + 3.2 * MM, z, chest * (np.abs(x - .0105) > .012))
    c.zip(x + .0185, z - 1.45, .14, chest, tape=6 * MM, puller=True)
    return c


def hood(p, n):
    c = Coat(len(p), smooth=.32)
    worn_cloth(c, p, 5)
    x, y, z = p.T
    ax = np.abs(x)
    c.seam(ax - (.046 + .10 * np.maximum(1.50 - z, 0)), z, y > .10, stitch=2)
    rim = K.HOOD_RIM
    q = C.left(p)
    d = np.min([capsule(q, a, b, 0) for a, b in zip(rim[:-1], rim[1:])], axis=0)
    out = d - .0225
    c.seam(iso(lambda v: np.min([capsule(C.left(v), a, b, 0) for a, b in zip(rim[:-1], rim[1:])], axis=0) - .0245, p), ax + y,
           smoothstep(.0, .02, y) * (n[:, 1] > -.2), stitch=2)
    deep = smoothstep(.004, -.006, K.ellipsoid(p, (0, .120, 1.592), (.083, .027, .071)) - .001) * (z < 1.60)
    c.fill(deep, CHARCOAL * 1.2, 0, .12, KNIT)
    c.shade(smoothstep(.0, .01, -out) * 0, 1)
    tab = box(x, z - 1.400, .016, .021, .004)  # the volume strap at the back
    k = c.patch(tab, 2.0 * MM, y > .15)
    c.fill(k, None, None, .42, LEATHER * .7, accent=1)
    c.stitches(tab + 3 * MM, x + z, y > .15)
    return c


CARGO = dict(z=.615, half_z=.088, half_s=.078, at=.012)


def cargo(p):
    """(round the outer thigh, down it, negative inside the pocket, negative inside its flap)"""
    q = C.left(p)
    s = np.arctan2(q[:, 1] - CARGO["at"], q[:, 0] - .105) * .120
    d = p[:, 2] - CARGO["z"]
    outer = np.where(q[:, 0] > .11, 0, .05)
    return s, d, box(s, d, CARGO["half_s"], CARGO["half_z"], .010) + outer, box(s, d - .066, CARGO["half_s"] + .003, .029, .007) + outer


def pants_relief(p):
    """how far the pockets stand off the cloth, m: in the fine mesh and the light one alike, so they show in outline"""
    _, d, pocket, flap = cargo(p)
    bag = .0075 * smoothstep(.0015, -.012, pocket) + .003 * smoothstep(.002, -.045, pocket)
    return bag + .0045 * smoothstep(.0012, -.0012, flap)


def pants(p, n):
    c = Coat(len(p), smooth=.26)
    worn_cloth(c, p, 7)
    x, y, z = p.T
    q = C.left(p)
    ax = q[:, 0]
    outer, inner = smoothstep(.11, .13, ax), smoothstep(.105, .09, ax)
    front, back = smoothstep(.0, -.02, y), smoothstep(.0, .02, y)
    crotch = z > .735
    s, d, pocket, flap = cargo(p)
    off = smoothstep(-.002, .002, pocket)
    c.seam(y - .008, z, outer * off, stitch=2)
    c.seam(y, z, inner * ~crotch, stitch=1)
    c.seam(x, z + y, crotch * 1.0, stitch=-1)
    # knees: a panel between two bowed seams, darts either side
    for z0, bow in ((.590, .5), (.395, -.4)):
        c.seam(z - z0 - bow * (ax - .11) ** 2 * 6, ax, front * (y < -.05), stitch=2)
    knee = front * (y < -.05) * smoothstep(.590, .585, z - .5 * (ax - .11) ** 2 * 6) * smoothstep(.395, .400, z + .4 * (ax - .11) ** 2 * 6)
    c.shade(knee, .93)  # hardly darker than the leg: a dark patch reads as a knee cap
    c.fill(knee, None, None, .18)
    for zd in (.455, .495, .535):
        c.seam(z - zd, y, (outer + inner) * smoothstep(.030, .018, np.abs(y + .058)) * (y < -.02), stitch=0)
    c.seam(np.abs(x) + 1.3 * np.abs(y - .01) - .062, x + y, (z < .80) * (z > .70) * (np.abs(x) < .09), stitch=1)  # the crotch's gusset
    # the seat's panel and its pockets
    seat = z - (.755 + .8 * (ax - .1) ** 2)
    c.seam(seat, x, back * (y > .04), stitch=2)
    bp = box(ax - .100, z - .862, .062, .012, .004)
    c.patch(bp, 2.2 * MM, back * (y > .05))
    c.stitches(bp + 2.6 * MM, x, back * (y > .05))
    d2, s2, half = segment(ax, z, (.088, .960), (.150, .845))
    c.zip(d2, s2, half, front * (y < -.03))
    fly = np.abs(ax - .036 * smoothstep(.775, .82, z))
    c.stitches(np.where(x > 0, fly, 1.0), z, front * (z > .78))
    # vents, and cloth that takes an edge on the inside of the ankles
    c.zip(y - .062, z - .755, .070, outer * (ax > .15))
    guard = np.maximum(z - (.262 - .5 * np.maximum(-y - .06, 0)), ax - .108)
    k = c.patch(guard, .9 * MM)
    c.fill(k, None, None, .40, RUBBER)
    c.shade(k, .55)
    c.stitches(guard + 3 * MM, z + y, (guard < 0) * 1.0)
    # the cargo pocket: sewn on, a pleat down it, its flap with two snaps
    edge = np.exp(-(pocket / (1.6 * MM)) ** 2)
    c.shade(edge, .55)
    c.stitches(pocket + 3.6 * MM, s + d, outer)
    c.seam(s, d, outer * (pocket < -.004) * (flap > 0), stitch=-1, gap=9 * MM)
    c.shade(np.exp(-((flap - .8 * MM) / (1.4 * MM)) ** 2) * outer, .50)
    c.stitches(flap + 3.0 * MM, s + d, outer)
    c.stitches(flap + 8.0 * MM, s + d, outer)
    for so in (-.050, .050):
        r = np.hypot(s - so, d - .052)
        k = outer * smoothstep(6.4 * MM, 5.8 * MM, r)
        c.h += k * (1.3 * MM - .6 * MM * smoothstep(3 * MM, 2 * MM, r))
        c.fill(k, CHARCOAL, 0, .62, 0)
    label = box(s - .058, d + .060, .013, .0085, .001)
    k = c.patch(label, .8 * MM, outer)
    c.fill(k, None, None, .4, .4, accent=1)
    c.seam(z - (C.leg_hem(p) + .026), x + y, stitch=2)
    c.stitches(z - (C.leg_hem(p) + .004), x + y)
    return c


# ---------------------------------------------------------------- the head

SKIN = np.array([.60, .37, .25])


def head(p, n):
    c = Coat(len(p), SKIN, 0, .38, LEATHER * .25)
    q = K.head_space(p)
    x, y, z = q.T
    ax = np.abs(x)
    c.tone(1 + .035 * noise(q, .012, 1) + .03 * noise(q, .004, 2))
    flush = np.exp(-(((ax - .040) / .022) ** 2 + ((z - 1.676) / .017) ** 2)) + .9 * np.exp(-((ax / .014) ** 2
                                                                      + ((z - 1.672) / .012) ** 2)) * (y < -.09)
    c.tone(1 - np.clip(flush, 0, 1)[:, None] * np.array([.02, .20, .20]))  # cold cheeks and nose
    beard = smoothstep(1.668, 1.645, z) * smoothstep(1.575, 1.600, z) * smoothstep(.045, -.02, y)
    mouth = np.exp(-((ax / .024) ** 4 + ((z - 1.641) / .0085) ** 4)) * (y < -.075)
    beard = beard * (1 - mouth) + .55 * np.exp(-((ax / .024) ** 4
                                                 + ((z - 1.6545) / .0055) ** 2)) * (y < -.08) * (1 - np.exp(-(x / .003) ** 2) * .5)
    speck = .5 + .5 * noise(q, .0016, 4)
    c.tone(1 - (beard * (.20 + .26 * speck))[:, None] * np.array([.80, .95, 1.0]))
    c.tone(1 - np.clip(mouth, 0, 1)[:, None] * np.array([.17, .43, .38]))
    c.shade(np.exp(-((z - 1.6412 + 3.5 * x ** 2) / .0011) ** 2) * smoothstep(.0245, .019, ax) * (y < -.07), .35)  # where the lips meet
    c.smooth += .12 * mouth - .06 * beard
    seam = np.exp(-((z - 1.6412 + 3.5 * x * x) / .0011) ** 2) * (ax < .0235) * (y < -.08)
    c.tone(1 - .62 * seam)
    hole = np.exp(-(((ax - .0066) / .0036) ** 2 + ((z - 1.6615) / .0036) ** 2 + ((y + .1085) / .006) ** 2))
    c.tone(1 - .75 * hole)
    hair = smoothstep(-.036, -.020, y + .12 * (z - 1.68)) * smoothstep(1.632, 1.655, z + .25 * np.maximum(y, 0) * 0)
    strand = .75 + .25 * noise(q * [1, 1, .12], .0016, 6)
    c.fill(hair, np.array([.050, .034, .022]), 0, .32, 0)
    c.tone(1 - hair * (1 - strand))
    c.h += hair * .5 * MM * strand + .10 * MM * noise(q, .0018, 7) * (1 - hair)
    return c


def helmet(p, n):
    c = Coat(len(p), rgb=.95, smooth=.46, weave=PLASTIC)
    q = K.head_space(p)
    x, y, z = q.T
    ax = np.abs(x)
    s = K._shell(q)
    vents = K.helmet_vents(q)
    line_z = 1.752 + .10 * np.maximum(y, -.03) - .25 * np.maximum(y - .05, 0)
    low = smoothstep(line_z + .001, line_z - .001, z) * smoothstep(-.075, -.045, y)
    c.shade(low, .80)
    c.shade(np.exp(-((z - line_z) / .0014) ** 2) * smoothstep(-.075, -.045, y), .45)
    c.tone(1 + .012 * noise(q, .02, 3))
    soft = np.minimum(K.helmet_soft()(q) - .0006, 1) < np.minimum(K.helmet_shell()(q), K.helmet_clip(q))
    clip = K.helmet_clip(q) < np.minimum(K.helmet_soft()(q), K.helmet_shell()(q))
    deep = smoothstep(-.0022, -.0042, s) * (vents < .002)
    c.fill(deep, BLACK, 0, .12, 0)
    c.shade(np.exp(-(vents / .0012) ** 2) * (s > -.004), .55)
    c.fill(soft * 1.0, CHARCOAL * .85, 0, .10, .6)
    band, clasp = K.chin_strap(q, K.face()(q))
    strap = soft & (np.minimum(band, clasp) < .0007)
    c.fill(strap * 1.0, BLACK * 1.3, 0, .30, WOVEN)
    buckle = soft & (clasp < .0007)
    c.fill(buckle * 1.0, BLACK, 0, .55, PLASTIC)
    c.fill(clip * 1.0, BLACK * 1.4, 0, .45, PLASTIC)
    pad = soft & (z < 1.70) & ~strap
    c.stitches(np.where(pad, iso(lambda v: K.helmet_edge(v) - .020 - v[:, 2], q), 1), y)
    ink = smoothstep(.0004, -.0004, peaks(np.where(x > 0, y, -y) - .042, z - 1.782, .30)) * (ax > .05) * (s > -.002) * (1 - deep)
    c.fill(ink, None, None, .55, None, accent=1)
    return c


def goggle_strap(p, n):
    c = Coat(len(p), smooth=.30, tint=0, weave=.8)
    q = K.head_space(p)
    x, y, z = q.T
    c.fill(np.ones(len(p)), BLACK * 1.5)
    zc = K.GOG_Z + .004 + .085 * np.maximum(y, 0)
    band = z - zc
    along = np.arctan2(x, y) * .12
    c.h += .25 * MM * np.sin(band * 2 * np.pi / .0022)
    slider = (y > .06) & (np.abs(np.abs(x) - .066) < .008)
    ink = (smoothstep(.0008, -.0008, np.abs(np.abs(band) - .0135) - .0016)
           + smoothstep(.0004, -.0004, peaks(-along - np.sign(-along) * .125, band - .0005, .20))) * ~slider
    c.fill(ink, np.array([.93] * 3), 1, .38, .5, accent=1)
    c.fill(slider * 1.0, CHARCOAL * 1.3, 0, .5, PLASTIC)
    return c


def goggle_frame(p, n):
    c = Coat(len(p), smooth=.42, tint=0, weave=PLASTIC)
    q = K.head_space(p)
    a, rho, dz = K.goggle_space(q)
    c.fill(np.ones(len(p)), BLACK * 1.25)
    foam = smoothstep(K.GOG_R - .0142, K.GOG_R - .0150, rho)
    c.fill(foam, CHARCOAL * 1.7, 0, .05, 0)
    c.h += foam * .3 * MM * noise(q, .0022, 2)
    return c


def goggle_lens(p, n):
    c = Coat(len(p), rgb=1, smooth=.94, weave=0)
    a, rho, dz = K.goggle_space(K.head_space(p))
    c.tone(.72 + .28 * smoothstep(-.045, .035, dz))
    o = K.goggle_outline(a, dz, K.LENS_IN)
    c.shade(smoothstep(-.0022, -.0008, o), .15)
    ink = smoothstep(.0003, -.0003, peaks(a - .058, dz + .020, .15))
    c.shade(ink, 1.6)
    return c


def knit(c, u, v, k=1.0, wale=.0042, rows=.0036):
    """stocking stitch: columns of little Vs; u round it, v up it (m)"""
    a = (u / wale) % 1 - .5
    lean = np.abs(a) * 1.35
    b = (v / rows + lean) % 1 - .5
    h = np.cos(np.pi * a * .94) ** .7 * (.45 + .55 * np.cos(np.pi * b) ** 2)
    leg = np.exp(-((np.abs(a) - .24) / .16) ** 2)
    c.h += k * 1.0 * MM * (h * .6 + leg * .5 * (.4 + .6 * np.cos(np.pi * b) ** 2))
    c.shade(k * (1 - np.clip(.25 + leg * (.35 + .65 * np.cos(np.pi * b) ** 2), 0, 1)), .55)


def beanie(p, n):
    c = Coat(len(p), smooth=.10, weave=KNIT)
    q = K.head_space(p)
    x, y, z = q.T
    edge = K.beanie_edge(q)
    cuff = (z < edge + .0555) & (K.ellipsoid(q, K.BEANIE_C, K.BEANIE_R + .0025) > 0)
    ang = np.arctan2(x, -(y - K.BEANIE_C[1]))
    r = np.maximum(np.hypot(x, y - K.BEANIE_C[1]), .02)
    knit(c, ang * .100, z, 1 - cuff * 1.0, wale=2 * np.pi * .100 / 150)
    a = ang / (2 * np.pi) * 96 % 1 - .5
    c.h += cuff * 1.3 * MM * np.cos(np.pi * a) ** 1.0
    c.shade(cuff * (np.abs(a) > .36), .55)
    knit(c, ang * .108, z, cuff * .45, wale=2 * np.pi * .108 / 192, rows=.0032)
    tag = box(np.arctan2(x, -(y - .01)) * .115 - .045, z - edge - .024, .019, .0125, .002)
    k = c.patch(tag, 1.2 * MM, (y < 0) * cuff)
    c.fill(k, None, None, .30, .5, accent=1)
    ink = smoothstep(.0004, -.0004, peaks(np.arctan2(x, -(y - .01)) * .115 - .045, z - edge - .0245, .15)) * (y < 0) * cuff
    c.fill(ink, np.array([.93] * 3), 0, .3, .3, accent=0)
    crown = smoothstep(1.835, 1.850, z)
    c.shade(crown * (np.abs(((ang / (2 * np.pi)) * 6) % 1 - .5) < .03), .6)
    del r
    return c


RAINBOW = [(.62, .085, .075), (.78, .27, .055), (.80, .57, .10), (.12, .40, .15), (.075, .24, .58), (.24, .11, .42)]  # linear


def balaclava(p, n, rainbow=False):
    """stretch knit the outfit colours; or a rainbow of its own, one soft band after another down the face to the collar"""
    c = Coat(len(p), rgb=.95, smooth=.10, weave=KNIT)
    if rainbow:
        at = (1.712 + .012 * np.cos(np.arctan2(p[:, 0], -p[:, 1])) - p[:, 2]) / .0205  # the bands droop a little to the front
        k = np.floor(at).astype(int)
        colour = np.array(RAINBOW)
        blend = smoothstep(.82, 1.0, at - k)[:, None]
        c.own, c.dye = colour[k % 6] * (1 - blend) + colour[(k + 1) % 6] * blend, np.zeros(len(p))
    knit(c, np.arctan2(p[:, 0], p[:, 1]) * .072, p[:, 2], .55, wale=2 * np.pi * .072 / 170, rows=.0025)
    return c


def gaiter(p, n):
    c = Coat(len(p), rgb=CHARCOAL * 1.0, tint=0, smooth=.08, weave=KNIT)
    knit(c, np.arctan2(p[:, 0], p[:, 1]) * .072, p[:, 2], .7, wale=2 * np.pi * .072 / 140, rows=.0030)
    return c


# ---------------------------------------------------------------- hands and feet

def gloves(p, n, mitt=False):
    c = Coat(len(p), smooth=.30)
    q = C.left(p) - K.HAND
    a, y, z = q.T
    worn_cloth(c, q, 9)
    palm = smoothstep(.10, -.25, n[:, 0] * np.sign(p[:, 0])) * (z < -.028)
    c.fill(palm, None, None, .34, LEATHER)
    c.shade(palm, .62)
    c.h += palm * .35 * MM * np.abs(noise(q, .006, 3))
    pad = box(y + .001, z + .064, .033, .021, .006) if not mitt else box(y + .001, z + .066, .034, .026, .010)
    on = (a > .008) * 1.0
    k = c.patch(pad, 1.2 * MM, on)
    c.fill(k, None, None, .42, LEATHER)
    c.shade(k, .80)
    c.stitches(pad + 2.6 * MM, y + z, on)
    if not mitt:
        for y0 in (-.023, .0, .0225):
            c.seam(y - y0, z, on * smoothstep(-.074, -.080, z), stitch=0)
        for zk in (-.103, -.112):
            c.seam(z - zk, y, on * .6, stitch=0)
    c.seam(a + .002, z, (np.abs(y) > .036) * (z < -.03) * 1.0, stitch=1)
    strap = np.abs(z + .0165) - .0095
    k = smoothstep(.0008, -.0008, strap)
    c.fill(k, BLACK * 1.4, 0, .30, .7)
    c.stitches(strap + 2.2 * MM, y + a, k)
    tab = box(y + .010, z + .0165, .015, .0075, .002)
    c.fill(c.patch(tab, 1.0 * MM, (a > 0) * 1.0), CHARCOAL * 1.8, 0, .4, PLASTIC)
    c.seam(z - .002, y + a, stitch=1)
    ink = smoothstep(.0004, -.0004, peaks(-y, z + .062, .22)) * on
    c.fill(ink, np.array([.60] * 3), 0, .5, 0)
    return c


def mitts(p, n):
    return gloves(p, n, True)


def boots(p, n):
    c = Coat(len(p), smooth=.34, weave=LEATHER)
    q = C.left(p)
    x, y, z = q.T
    u, t = K._upper(q), K.tongue_area(q)
    r = K._instep(q)
    c.tone(1 + .05 * noise(q, .02, 5))
    cap = y + .35 * r ** 2 / .05 + .138
    c.seam(cap, x, (z > .02) * (z < .10) * 1.0, stitch=2)
    c.shade(smoothstep(.001, -.001, cap), .72)
    heel = y - .25 * np.maximum(.06 - z, 0) - .046
    c.seam(-heel, z, (z < .183) * (z > .02) * 1.0, stitch=2)
    c.shade(smoothstep(-.001, .001, heel) * (z < .183), .72)
    c.seam(z - .118 - .25 * (y + .02), y, (t > .012) * (heel < 0) * 1.0, stitch=2)
    c.shade(smoothstep(0, .002, z - .118 - .25 * (y + .02)) * (t > .012) * (heel < 0), .88)
    c.seam(z - .226, x + y, (t > 0) * 1.0, stitch=1)
    tongue = smoothstep(.001, -.001, t)
    c.fill(tongue, None, None, .16, .7)
    c.shade(tongue, .66)
    c.stitches(t - 3.0 * MM, z + y, (t > 0) * (z < .225) * 1.0)
    c.fill((z > .228) * (u < .0062) * 1.0, CHARCOAL, 0, .14, .5)
    for yy, zz in K.LACE_ROWS:
        w = .0225 + .06 * max(zz - .10, 0) + .004
        e = np.linalg.norm(np.stack([r - w, y - yy - .004, z - zz + .003], axis=1), axis=1)
        c.fill(smoothstep(.0050, .0044, e), STEEL * .6, 0, .6, 0)
    lace = K.self_laces(q) < .0007
    c.fill(lace * 1.0, BONE * .95, 0, .15, .6)
    c.h += lace * .25 * MM * np.sin((x + y + z) * 2 * np.pi / .0024)
    rand = (np.abs(z - .0040 - .25 * np.maximum(-.170 - y, 0)) < .0117) & (u > -.0015)
    sole = K._sole(q) < .0008
    c.fill(rand * 1.0, BONE * 1.04, 0, .28, RUBBER)
    c.stitches(z - .0105 - .25 * np.maximum(-.170 - y, 0), y + x, rand * 1.0)
    c.fill((sole & ~rand) * 1.0, BONE * .92, 0, .22, RUBBER)
    under = smoothstep(-.0185, -.0205, z) * sole
    c.fill(under, GUM * .8, 0, .25, RUBBER)
    lug = np.maximum(np.cos(2 * np.pi * (y + .35 * r) / .017), 0) ** .5
    c.h += under * 2.0 * MM * lug
    c.fill(((y > .080) & (z > .235)) * 1.0, BLACK * 1.5, 0, .3, WOVEN)
    side = box(y + .010, z - .078, .030, .017, .004)
    ink = smoothstep(.0005, -.0005, peaks(np.where(p[:, 0] > 0, y, -y) + np.where(p[:, 0] > 0, -.012, .012), z - .075,
                                          .33)) * (x > K.BOOT_X) * (t > .01)
    c.fill(ink, None, None, .5, None, accent=1)
    del side
    return c
