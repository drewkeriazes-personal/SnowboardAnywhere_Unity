"""
The local's hair as lock cards, as the yeti's coat is made (tools/yeti_model/yeti_fur.py): short brown hair swept up and
across to his left, brows, lashes and the moustache. Each lock is a strip that leaves the skin, bends to its comb and keeps
off the head; the strands on it are a texture (locks()).
"""
import numpy as np

import head_shape as H
import sdf
from kit_bake import unit, write_png
from sdf import smoothstep

COLUMNS = 8
BROWN, DARK, GINGER = np.array([.105, .056, .030]), np.array([.040, .023, .014]), np.array([.185, .092, .042])


def normals(f, p, e=.0012):
    return unit(np.stack([f(p + e * np.eye(3)[i]) - f(p - e * np.eye(3)[i]) for i in range(3)], 1))


def flat(v, n):
    return unit(v - n * (v * n).sum(1, keepdims=True))


# the hair's edge, from the middle of the forehead round the temple, down the sideburn, over the ear and to the nape:
# by angle about the head's upright axis (deg, 0 the front), the height it starts at
EDGE = [(0, 1.7850), (18, 1.7850), (30, 1.7800), (40, 1.7690), (50, 1.7560), (60, 1.7420), (68, 1.7260), (74, 1.7080), (80, 1.6900), (90,
    1.6880), (96, 1.7050),
        (100, 1.7330), (110, 1.7350), (118, 1.7200), (128, 1.6900), (140, 1.6650), (160, 1.6540), (180, 1.6520)]


def hairline(p):
    """over 0 where the scalp's hair grows: metres above its edge"""
    a = np.degrees(np.arctan2(np.abs(p[:, 0]), -(p[:, 1] - .012)))
    e = np.array(EDGE)
    from kit_paint import noise
    return p[:, 2] - np.interp(a, e[:, 0], e[:, 1]) + .0022 * noise(p, .006, 3) + .0012 * noise(p, .0022, 4)


def scatter(v, f, count, rnd):
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    t = rnd.choice(len(f), count, p=area / area.sum())
    u, w = rnd.uniform(size=(2, count))
    k = u + w > 1
    u, w = np.where(k, 1 - u, u), np.where(k, 1 - w, w)
    return a[t] + (b[t] - a[t]) * u[:, None] + (c[t] - a[t]) * w[:, None]


def thinned(p, r):
    """a pick of the points no two nearer than r (one a point), in order"""
    from mathutils.kdtree import KDTree
    tree = KDTree(len(p))
    for i, x in enumerate(p):
        tree.insert(x, i)
    tree.balance()
    free, out = np.ones(len(p), bool), []
    for i in range(len(p)):
        if free[i]:
            out.append(i)
            for _, j, _ in tree.find_range(p[i], r[i]):
                free[j] = False
    return np.array(out)


class Locks:
    """cards: where each grows, its length, width, comb, lift off the skin (0..1), colour"""

    def __init__(self, root, n, length, width, comb, lift, colour, rnd, curl=.20, spread=.14, shape=(.6, 1, .1)):
        k = len(root)
        self.shape = shape  # its width at the root, half way and the tip: a fine one is pointed, or from afar it is a block
        self.root, self.n, self.width = root, n, width * rnd.uniform(.8, 1.25, k)
        self.length = length * rnd.uniform(.78, 1.18, k)
        self.comb, self.lift = flat(comb + rnd.normal(0, spread, (k, 3)), n), np.clip(lift + rnd.normal(0, .07, k), .03, .95)
        self.colour = colour * np.exp(rnd.normal(0, .17, (k, 1)))
        self.curl, self.roll = rnd.normal(0, curl, k), rnd.normal(0, .30, k)
        self.col, self.flip = rnd.integers(0, COLUMNS, k), rnd.uniform(size=k) < .5

    def kept(self, pick):
        """these locks with only the ones picked, by place or as a mask"""
        for k in ("root", "n", "width", "length", "comb", "lift", "colour", "curl", "roll", "col", "flip"):
            setattr(self, k, getattr(self, k)[pick])
        return self

    def grow(self, dist, segs, clear=.0010, fall=0.0, columns=2):
        """(verts, normals, uv, height up it, colour, faces, root of each vert)"""
        k = len(self.root)
        lift = self.lift[:, None]
        out = unit(self.n * lift + self.comb * (1 - lift))
        side0 = unit(np.cross(out, self.n))
        pts, dirs, up = [self.root - self.n * .0008], [out], [self.n]
        for i in range(segs):
            t = (i + 1) / segs
            d = unit(out * (1 - .7 * t) + self.comb * .75 * t + side0 * (self.curl * t)[:, None] - np.array([0, 0, 1.]) * fall * t)
            q = pts[-1] + d * (self.length / segs)[:, None]
            g = normals(dist, q, .002)
            q = q + g * np.maximum(clear * (1 + 2 * t) - dist(q), 0)[:, None]
            pts.append(q)
            dirs.append(unit(q - pts[-2]))
            up.append(g)
        V, N, UV, T = [], [], [], []
        for i, (q, d, g) in enumerate(zip(pts, dirs, up)):
            t = i / segs
            face = unit(g - d * (g * d).sum(1, keepdims=True))
            side = np.cross(d, face)
            side = unit(side * np.cos(self.roll)[:, None] + face * np.sin(self.roll)[:, None])
            w = (self.width * np.interp(t, [0, .5, 1], self.shape))[:, None]
            for c in range(columns):
                a = c / (columns - 1) * 2 - 1
                V.append(q + side * w * .5 * a + face * w * .16 * (1 - a * a) * (columns > 2))
                N.append(unit(g * .9 + side * .40 * a))
                u = np.where(self.flip, .5 - a / 2, .5 + a / 2)
                UV.append(np.column_stack([(self.col + .03 + .94 * u) / COLUMNS, np.full(k, t)]))
                T.append(np.full(k, t))
        o = lambda a: np.stack(a, 1).reshape(k * (segs + 1) * columns, -1)
        f = []
        for i in range(segs):
            for c in range(columns - 1):
                a = i * columns + c
                f.append((a, a + 1, a + columns + 1, a + columns))
        f = (np.array(f)[None] + (np.arange(k) * (segs + 1) * columns)[:, None, None]).reshape(-1, 4)
        rep = lambda a: np.repeat(a, (segs + 1) * columns, axis=0)
        return o(V), o(N), o(UV), o(T)[:, 0], rep(self.colour), f, rep(self.root)


def top_comb(p):
    """which way the hair lies: up off the forehead and over to his left, back over the crown, down at the sides and nape"""
    x, y, z = p.T
    high = smoothstep(1.765, 1.800, z)
    swirl = np.column_stack([.95 - 2 * x, .45 + 0 * x, -.10 - 6 * np.maximum(x - .02, 0)])
    down = np.column_stack([0 * x, .42 + 0 * x, -1 + 0 * x])
    nape = smoothstep(.05, .09, y)[:, None]
    return swirl * high[:, None] + (1 - high[:, None]) * (down * (1 - nape) + np.array([0, .05, -1.]) * nape)


def scalp(v, f, rnd, count=26000, under=None):
    """the head of hair; `under` keeps only what shows under a hat (points to keep)"""
    p = scatter(v, f, count, rnd)
    d = hairline(p)
    k = (d > 0) & (H.ear(np.column_stack([np.abs(p[:, 0]), p[:, 1:]])) > .003)
    if under is not None:
        k &= under(p)
    p, d = p[k], d[k]
    n = normals(H.head, p, .003)
    high = smoothstep(1.760, 1.805, p[:, 2])
    front = smoothstep(-.035, -.072, p[:, 1]) * high
    length = .0115 + .0265 * high + .0050 * front
    length *= .45 + .55 * smoothstep(0, .012, d)
    width = .0038 + .0044 * high
    pick = thinned(p, width * .66)
    p, n, d, high, front, length, width = (a[pick] for a in (p, n, d, high, front, length, width))
    lift = .08 + .05 * high + .20 * front
    c = BROWN + (DARK - BROWN) * (.55 * (1 - high))[:, None]
    return Locks(p, n, length, width, top_comb(p), lift, c, rnd, shape=(1, .95, .45))


def long_scalp(v, f, rnd, count=26000):
    """a longer head of hair: back off the forehead from a parting on his left, over the tops of his ears and down to his collar"""
    p = scatter(v, f, count, rnd)
    d = hairline(p)
    k = (d > 0) & (H.ear(np.column_stack([np.abs(p[:, 0]), p[:, 1:]])) > .002)
    p, d = p[k], d[k]
    n = normals(H.head, p, .003)
    x, y, z = p.T
    high, back = smoothstep(1.760, 1.805, z), smoothstep(-.02, .07, y)
    length = (.064 + .030 * high + .006 * back) * (.55 + .45 * smoothstep(0, .016, d))
    width = .0085 + .0025 * high
    pick = thinned(p, width * .62)
    p, n, high, back, length, width, x = (a[pick] for a in (p, n, high, back, length, width, x))
    part = np.clip((x - .028) / .022, -1, 1)  # none at the parting itself: hair straight back covers it
    top = np.column_stack([.55 * part, .80 + 0 * x, .05 + 0 * x])
    side = np.column_stack([0 * x, .62 - .50 * back, -1 + 0 * x])
    comb = top * high[:, None] + side * (1 - high[:, None])
    front = smoothstep(-.040, -.075, p[:, 1]) * high
    return Locks(p, n, length, width, comb, .07 + .05 * high + .26 * front, np.tile(BROWN, (len(p), 1)), rnd, .16, .12, shape=(1, 1, .35))


def fringe(v, f, rnd, count=60000, under=None):
    """the short fine hairs along the edge, sparser the further out: it has no line of its own"""
    p = scatter(v, f, count, rnd)
    d = hairline(p)
    k = (d > -.0035) & (d < .011) & (rnd.uniform(size=count) < smoothstep(-.0045, .003, d)) \
        & (H.ear(np.column_stack([np.abs(p[:, 0]), p[:, 1:]])) > .003)
    if under is not None:
        k &= under(p)
    p, d = p[k], d[k]
    pick = thinned(p, np.full(len(p), .0021))
    p, d = p[pick], d[pick]
    high = smoothstep(1.760, 1.800, p[:, 2])
    length = .0042 + (.0030 + .0060 * high) * smoothstep(-.003, .008, d)
    return Locks(p, normals(H.head, p, .003), length, np.full(len(p), .0021), top_comb(p), .10 + .14 * high,
                 np.tile(BROWN * .85, (len(p), 1)), rnd, .15, .22)


BROW = [(.0090, 1.7306), (.0160, 1.7320), (.0270, 1.7341), (.0380, 1.7349), (.0460, 1.7325), (.0515,
    1.7285)]  # the left one's middle, (x, z)


def on_face(x, z):
    """the points of the face before (x, z)"""
    y = np.full(len(x), -.14)
    for _ in range(60):
        d = H.head(np.column_stack([x, y, z]))
        y = y + np.clip(d, -.01, .01) * .8
    return np.column_stack([x, y, z])


BROW_COLOUR = np.array([.082, .046, .027])


def brows(rnd, count=420):
    out = []
    b = np.array(BROW)
    for s in (1, -1):
        t = rnd.uniform(0, 1, count) ** .9
        x = np.interp(t, np.linspace(0, 1, len(b)), b[:, 0])
        half = np.interp(t, [0, .12, .5, .8, 1], [.0022, .0036, .0034, .0025, .0009])
        off = np.clip(rnd.normal(0, .55, count), -1.35, 1.35)
        z = np.interp(x, b[:, 0], b[:, 1]) + off * half
        p = on_face(x * s, z)
        n = normals(H.head, p)
        up = np.interp(t, [0, .25, .6, 1], [1.1, .35, -.05, -.30]) - off * .25
        comb = np.column_stack([np.full(count, s * 1.0), .5 * x / .05, up])
        out.append(Locks(p, n, np.full(count, .0068), np.full(count, .0009), comb, np.full(count, .10), np.tile(BROW_COLOUR, (count, 1)),
            rnd, .15, .12))
    return out


def lashes(rnd, count=54):
    out = []
    for s in (1, -1):
        for upper in (True, False):
            u = np.linspace(-.0135, .0140, count)
            w = np.clip(1 - np.abs(u / .0146) ** 2.1, 0, 1)
            z = (.0044 * w ** .62 if upper else -.0045 * w ** .80) + .05 * u - .0004
            y = -np.sqrt(np.maximum(.0136 ** 2 - u ** 2 - z ** 2, 1e-8))
            p = H.EYE + np.column_stack([u, y, z])
            n = unit(p - H.EYE)
            comb = np.column_stack([u * 40, 0 * u - .25, np.full(count, .9 if upper else -.9)])
            p, n, comb = (a * [s, 1, 1] for a in (p, n, comb))
            out.append(Locks(p, n, np.full(count, .0042 if upper else .0018), np.full(count, .0007 if upper else .0005), comb,
                np.full(count, .62),
                             np.tile(DARK * .6, (count, 1)), rnd, .1, .1))
    return out


def moustache(rnd, count=2100):
    """a full one, wider than the mouth and turning down a little at its ends, parted under the nose, ginger in the brown"""
    x = rnd.uniform(-1, 1, count)
    a = np.abs(x)
    top = np.interp(a, [0, .15, .5, .8, 1], [1.6600, 1.6630, 1.6615, 1.6570, 1.6500])
    low = np.interp(a, [0, .5, .8, 1], [1.6530, 1.6510, 1.6480, 1.6465])
    v = rnd.uniform(0, 1, count)
    p = on_face(x * .0330, low + (top - low) * v)
    n = normals(H.head, p)
    comb = np.column_stack([np.sign(x) * (.20 + 1.25 * a), 0 * x, -1 + .45 * a])
    c = DARK + (GINGER - DARK) * rnd.uniform(.25, 1, count)[:, None] ** 1.3
    # the ones that grow lowest are short, so it thins out over the lip and at its ends
    length = (.0042 + .0050 * v) * (1 - .35 * smoothstep(.75, 1, a))
    return [Locks(p, n, length, np.full(count, .0019), comb, .16 + .12 * v, c, rnd, .20, .16)]


def full_beard(v, f, rnd, grows, count=14000):
    """a short full one, cheeks to throat and over the lip, longest at the chin; `grows`: 0..1 where (skin.beard)"""
    p = scatter(v, f, count, rnd)
    k = (grows(p) > .2) & (H.ear(np.column_stack([np.abs(p[:, 0]), p[:, 1:]])) > .003)
    p = p[k]
    p = p[thinned(p, np.full(len(p), .0017))]
    n = normals(H.head, p)
    chin = np.exp(-(p[:, 0] / .032) ** 2) * smoothstep(1.640, 1.615, p[:, 2])
    comb = np.column_stack([p[:, 0] * 2, np.full(len(p), -.15), np.full(len(p), -1.0)])
    c = DARK * 1.15 + (GINGER * .6 - DARK) * rnd.uniform(0, .5, len(p))[:, None] ** 2
    return Locks(p, n, .0105 + .0085 * chin, np.full(len(p), .0044), comb, .26 + .14 * chin, c, rnd, .22, .22)


def locks_png(path, w=1024, h=256, strands=15, seed=3):
    """the strands on a lock, eight across: grey in rgb, cover in alpha; the root at the bottom"""
    rnd = np.random.default_rng(seed)
    img = np.zeros((h, w, 4))
    cw = w // COLUMNS
    t = (np.arange(h) + .5) / h
    X = np.arange(cw) + .5
    for c in range(COLUMNS):
        shade, cover = np.full((h, cw), .25), np.zeros((h, cw))
        for _ in range(strands * 2):
            x0 = rnd.uniform(.12, .88)
            x1 = .5 + (x0 - .5) * rnd.uniform(.35, .9) + rnd.normal(0, .05)
            end, wave, g = rnd.uniform(.70, 1.0), rnd.normal(0, .035), rnd.uniform(.55, 1)
            at = (x0 + (x1 - x0) * t ** 1.4 + wave * np.sin(t * 3.1 + rnd.uniform(0, 6))) * cw
            half = rnd.uniform(1.6, 3.4) * cw / 128 * np.clip((end - t) / .30, 0, 1) ** .7
            d = np.abs(X[None] - at[:, None])
            a = np.clip(half[:, None] - d + .5, 0, 1) * (half[:, None] > .05)
            round_ = g * (.70 + .30 * np.clip(1 - d / np.maximum(half[:, None], .3), 0, 1))
            shade = shade * (1 - a) + round_ * a
            cover = np.maximum(cover, a)
        img[:, c * cw:(c + 1) * cw, :3], img[:, c * cw:(c + 1) * cw, 3] = shade[..., None], cover
    write_png(path, img[::-1])
