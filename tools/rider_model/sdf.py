"""Signed distance shapes and a surface-nets mesher in numpy, for the rider build (build_rider.py).

Every shape is a function of an (N, 3) array of points in Blender's frame (metres, x to the rider's left, -y to the
front, z up) returning N signed distances, negative inside. The distances are approximate (lofts and smooth unions are
not exact), which is all the mesher needs: it finds the zero set, then relaxes the mesh and projects it back onto it.
"""
import numpy as np


def smoothstep(a, b, x):
    t = np.clip((np.asarray(x, dtype=float) - a) / (b - a), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def smin(a, b, k):
    """polynomial smooth union, blend radius k (m)"""
    if k <= 0:
        return np.minimum(a, b)
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b + (a - b) * h - k * h * (1 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def ellipsoid(p, c, r):
    """Inigo Quilez's ellipsoid bound: exact on the surface, close near it"""
    r = np.asarray(r, dtype=float)
    q = (p - np.asarray(c, dtype=float)) / r
    k0 = np.linalg.norm(q, axis=1)
    k1 = np.linalg.norm(q / r, axis=1)
    return np.where(k1 > 1e-9, k0 * (k0 - 1.0) / np.maximum(k1, 1e-9), -r.min())


def capsule(p, a, b, ra, rb=None):
    """a round cone from a (radius ra) to b (radius rb), radius linear along the axis"""
    a, b = np.asarray(a, dtype=float), np.asarray(b, dtype=float)
    rb = ra if rb is None else rb
    pa, ba = p - a, b - a
    t = np.clip(pa @ ba / ba.dot(ba), 0.0, 1.0)
    return np.linalg.norm(pa - t[:, None] * ba, axis=1) - (ra + (rb - ra) * t)


def rbox(p, c, half, r, rot=None):
    """a box of half extents `half` with edges rounded by r; `rot` (3x3, columns = the box's axes) turns it"""
    q = p - np.asarray(c, dtype=float)
    if rot is not None:
        q = q @ np.asarray(rot, dtype=float)
    q = np.abs(q) - (np.asarray(half, dtype=float) - r)
    return np.linalg.norm(np.maximum(q, 0), axis=1) + np.minimum(q.max(axis=1), 0) - r


def _catmull(u, v, samples=240):
    """a dense (u, v) table through the keys, Catmull-Rom between them, so np.interp reads a smooth profile"""
    u, v = np.asarray(u, dtype=float), np.asarray(v, dtype=float)
    if len(u) < 3:
        return u, v
    uu, vv = [], []
    n = len(u)
    for i in range(n - 1):
        p0, p1, p2, p3 = v[max(i - 1, 0)], v[i], v[i + 1], v[min(i + 2, n - 1)]
        t = np.linspace(0, 1, max(2, samples // (n - 1)), endpoint=(i == n - 2))
        t2, t3 = t * t, t * t * t
        vv.append(0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
        uu.append(u[i] + (u[i + 1] - u[i]) * t)
    uu, vv = np.concatenate(uu), np.concatenate(vv)
    order = np.argsort(uu)
    return uu[order], vv[order]


class Loft:
    """
    A tube along a coordinate axis with a cross-section that changes along it. Each key row is
    (u, cx, cy, xp, xn, yn, yp): the position along the axis, the section's centre in the two other axes, and its reach
    toward +x, -x, -y (the front) and +y (the back), or for an axis 'y' loft toward +x, -x, -z and +z. The section is a
    superellipse of exponent n (2 an ellipse, higher boxier). `disp(u, theta)` adds to the section's radius (folds);
    theta is the angle from the +x reach toward +y. Capped ends are rounded by `round_r`; an open end runs on forever, for
    the hollows that cut a garment's openings.
    """

    def __init__(self, keys, axis="z", n=2.0, cap=(True, True), round_r=0.02, disp=None):
        keys = np.asarray(sorted(keys, key=lambda k: k[0]), dtype=float)
        self.axis = {"x": 0, "y": 1, "z": 2}[axis]
        self.a, self.b = [i for i in range(3) if i != self.axis]
        self.u0, self.u1 = keys[0, 0], keys[-1, 0]
        self.tab = [_catmull(keys[:, 0], keys[:, c]) for c in range(1, 7)]
        self.n, self.cap, self.round_r, self.disp = n, cap, round_r, disp

    def _at(self, c, u):
        uu, vv = self.tab[c]
        return np.interp(u, uu, vv)

    def __call__(self, p):
        u = p[:, self.axis]
        a = p[:, self.a] - self._at(0, u)
        b = p[:, self.b] - self._at(1, u)
        rx = np.where(a >= 0, self._at(2, u), self._at(3, u))
        ry = np.where(b >= 0, self._at(5, u), self._at(4, u))
        n = self.n
        k = (np.abs(a / rx) ** n + np.abs(b / ry) ** n) ** (1 / n)
        r = np.hypot(a, b)
        R = np.where(k > 1e-9, r / np.maximum(k, 1e-9), np.minimum(rx, ry))
        if self.disp is not None:
            R = R + self.disp(u, np.arctan2(b, a))
        d = r - R
        e = np.full_like(d, -np.inf)
        if self.cap[0]:
            e = np.maximum(e, self.u0 - u)
        if self.cap[1]:
            e = np.maximum(e, u - self.u1)
        if not (self.cap[0] or self.cap[1]):
            return d
        rr = self.round_r
        d2, e2 = d + rr, e + rr
        return np.hypot(np.maximum(d2, 0), np.maximum(e2, 0)) + np.minimum(np.maximum(d2, e2), 0) - rr


def mirror_x(f):
    """the shape mirrored across x = 0"""
    return lambda p: f(p * np.array([-1.0, 1.0, 1.0]))


def both_sides(f, k=0.0):
    """a left-side shape and its mirror image together"""
    g = mirror_x(f)
    return lambda p: smin(f(p), g(p), k) if k > 0 else np.minimum(f(p), g(p))


def evaluate(f, pts, chunk=300000):
    out = np.empty(len(pts), dtype=np.float32)
    for i in range(0, len(pts), chunk):
        out[i:i + chunk] = f(pts[i:i + chunk])
    return out


# the 12 cell edges as (corner a, corner b), corners numbered by (dx, dy, dz) bits
_CORNERS = np.array([(x, y, z) for x in (0, 1) for y in (0, 1) for z in (0, 1)])
_EDGES = [(a, b) for a in range(8) for b in range(a + 1, 8) if np.abs(_CORNERS[a] - _CORNERS[b]).sum() == 1]


def surface_nets(f, lo, hi, h, relax=6, lam=0.5):
    """
    Mesh the zero set of `f` inside the box lo..hi with cells of size h (naive surface nets: one vertex per cell the
    surface crosses, one quad per grid edge it crosses), then relax the quads and project each vertex back onto the
    surface. Returns (verts (V, 3), quads (F, 4)), quads wound with outward normals.
    """
    lo, hi = np.asarray(lo, dtype=float), np.asarray(hi, dtype=float)
    n = np.ceil((hi - lo) / h).astype(int) + 1
    axes = [lo[i] + h * np.arange(n[i]) for i in range(3)]
    g = np.stack(np.meshgrid(*axes, indexing="ij"), axis=-1).reshape(-1, 3)
    vals = evaluate(f, g).reshape(n)
    inside = vals < 0
    cs = tuple(n - 1)
    corner = [vals[x:x + cs[0], y:y + cs[1], z:z + cs[2]] for x, y, z in _CORNERS]
    cnt = sum((c < 0).astype(np.int8) for c in corner)
    act = (cnt > 0) & (cnt < 8)
    idx = -np.ones(cs, dtype=np.int64)
    ci = np.argwhere(act)
    idx[act] = np.arange(len(ci))
    acc = np.zeros((len(ci), 3))
    num = np.zeros(len(ci))
    for a, b in _EDGES:
        va, vb = corner[a][act], corner[b][act]
        cross = (va < 0) != (vb < 0)
        t = np.where(cross, va / np.where(cross, va - vb, 1.0), 0.0)
        pos = _CORNERS[a] + t[:, None] * (_CORNERS[b] - _CORNERS[a])
        acc += np.where(cross[:, None], pos, 0.0)
        num += cross
    verts = lo + h * (ci + acc / np.maximum(num, 1)[:, None])

    quads = []
    for ax in range(3):
        b1, b2 = [(1, 2), (2, 0), (0, 1)][ax]
        sl_a = [slice(None)] * 3
        sl_b = [slice(None)] * 3
        sl_a[ax] = slice(0, n[ax] - 1)
        sl_b[ax] = slice(1, n[ax])
        ia, ib = inside[tuple(sl_a)], inside[tuple(sl_b)]
        ch = ia != ib
        e = np.argwhere(ch)
        e = e[(e[:, b1] >= 1) & (e[:, b2] >= 1) & (e[:, b1] < n[b1] - 1) & (e[:, b2] < n[b2] - 1)]
        flip = ib[tuple(e.T)]  # inside at the far end: the outward normal points down the axis
        cells = []
        for d1, d2 in ((-1, -1), (0, -1), (0, 0), (-1, 0)):
            c = e.copy()
            c[:, b1] += d1
            c[:, b2] += d2
            cells.append(idx[tuple(c.T)])
        q = np.stack(cells, axis=1)
        q[flip] = q[flip][:, ::-1]
        quads.append(q)
    quads = np.concatenate(quads)
    quads = quads[(quads >= 0).all(axis=1)]
    verts, quads = _drop_specks(verts, quads)
    verts = _relax_project(f, verts, quads, h, relax, lam)
    return verts, quads


def _drop_specks(v, quads, min_verts=30):
    """remove the tiny closed bubbles surface nets makes where a shape's distance only touches zero"""
    par = np.arange(len(v))

    def root(a):
        while par[a] != a:
            par[a] = par[par[a]]
            a = par[a]
        return a

    for a, b in np.concatenate([quads[:, [0, 1]], quads[:, [1, 2]], quads[:, [2, 3]]]):
        ra, rb = root(a), root(b)
        if ra != rb:
            par[ra] = rb
    roots = np.array([root(i) for i in range(len(v))])
    ids, counts = np.unique(roots, return_counts=True)
    keep = np.isin(roots, ids[counts >= min_verts])
    remap = -np.ones(len(v), dtype=np.int64)
    remap[keep] = np.arange(keep.sum())
    quads = remap[quads]
    return v[keep], quads[(quads >= 0).all(axis=1)]


def _project(f, v, h, steps=3):
    eps = h * 0.25
    for _ in range(steps):
        d = f(v)
        gr = np.stack([(f(v + eps * np.eye(3)[i]) - f(v - eps * np.eye(3)[i])) / (2 * eps) for i in range(3)], axis=1)
        g2 = np.maximum((gr * gr).sum(axis=1), 1e-9)
        step = np.clip(d / g2, -h, h)[:, None] * gr
        v = v - step
    return v


def _relax_project(f, v, quads, h, iters, lam):
    e = np.concatenate([quads[:, [0, 1]], quads[:, [1, 2]], quads[:, [2, 3]], quads[:, [3, 0]]])
    e = np.unique(np.sort(e, axis=1), axis=0)
    deg = np.bincount(e.ravel(), minlength=len(v)).astype(float)
    for _ in range(iters):
        s = np.zeros_like(v)
        np.add.at(s, e[:, 0], v[e[:, 1]])
        np.add.at(s, e[:, 1], v[e[:, 0]])
        avg = s / np.maximum(deg, 1)[:, None]
        v = v + lam * (avg - v)
        v = _project(f, v, h, steps=2)
    return v
