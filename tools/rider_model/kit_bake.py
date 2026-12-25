"""
The rider's one texture set, baked without Blender's baker: every texel of the light mesh looks straight in at the fine
mesh under it, takes that one's normal and its place on the pattern, the paint for that place (kit_paint.py) with its
relief turned into the normal, and how much sky it sees with all of the rider's kit on (kit in the riding pose).

    RiderKit_Color.png   rgb the cloth's fixed colour, a how much of the outfit's colour it adds to that
    RiderKit_Normal.png  tangent space, y up (OpenGL, which is Unity's)
    RiderKit_Mask.png    r occlusion, g smoothness, b 0 grain .. 0.5 none .. 1 weave, a the accent colour's share
    RiderKit_Detail.png  tiles: rg the weave's normal, ba the grain's
"""
import math
import struct
import zlib

import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree


def write_png(path, img):
    """8 bit PNG from a float (h, w, 3 or 4) array in 0..1, row 0 at the top"""
    a = (np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w, c = a.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), a.reshape(h, w * c)], axis=1).tobytes()

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {3: 2, 4: 6}[c], 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def vertex_normals(v, f):
    n = np.zeros_like(v)
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    fn = np.cross(b - a, c - a)
    for k in range(3):
        np.add.at(n, f[:, k], fn)
    return unit(n)


def triangles(q):
    q = np.asarray(q)
    return np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]) if q.shape[1] == 4 else q


def raster(uv, size):
    """(texel index, triangle, barycentrics) for every texel centre inside the triangles (T, 3, 2) of the unit square"""
    px = uv * size - 0.5
    out_i, out_t, out_b = [], [], []
    for t, (a, b, c) in enumerate(px):
        x0, y0 = np.floor(np.minimum(np.minimum(a, b), c)).astype(int)
        x1, y1 = np.ceil(np.maximum(np.maximum(a, b), c)).astype(int)
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, size - 1), min(y1, size - 1)
        det = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
        if x1 < x0 or y1 < y0 or abs(det) < 1e-12:
            continue
        X, Y = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        X, Y = X.ravel(), Y.ravel()
        w1 = ((X - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (Y - a[1])) / det
        w2 = ((b[0] - a[0]) * (Y - a[1]) - (X - a[0]) * (b[1] - a[1])) / det
        w0 = 1 - w1 - w2
        e = -0.02
        ok = (w0 >= e) & (w1 >= e) & (w2 >= e)
        out_i.append(Y[ok] * size + X[ok])
        out_t.append(np.full(int(ok.sum()), t))
        out_b.append(np.stack([w0[ok], w1[ok], w2[ok]], axis=1))
    i, t, b = np.concatenate(out_i), np.concatenate(out_t), np.concatenate(out_b)
    _, first = np.unique(i, return_index=True)
    return i[first], t[first], b[first]


def tree(v, f):
    return BVHTree.FromPolygons(v.tolist(), f.tolist())


def look_in(bvh, p, n, reach):
    """for each point: the fine mesh's triangle and place straight in along -n, from `reach` over it; else the nearest"""
    tri, at = np.zeros(len(p), int), np.zeros((len(p), 3))
    start = p + n * reach
    cast, near = bvh.ray_cast, bvh.find_nearest
    missed = 0
    for k, (o, d) in enumerate(zip(start.tolist(), (-n).tolist())):
        loc, _, i, _ = cast(o, d, 2 * reach)
        if i is None:
            loc, _, i, _ = near(p[k])
            missed += 1
        tri[k], at[k] = i, loc
    return tri, at, missed


def barycentric(p, a, b, c):
    v0, v1, v2 = b - a, c - a, p - a
    d00, d01, d11 = (v0 * v0).sum(1), (v0 * v1).sum(1), (v1 * v1).sum(1)
    d20, d21 = (v2 * v0).sum(1), (v2 * v1).sum(1)
    den = np.where(np.abs(d00 * d11 - d01 * d01) < 1e-20, 1e-20, d00 * d11 - d01 * d01)
    v, w = (d11 * d20 - d01 * d21) / den, (d00 * d21 - d01 * d20) / den
    return np.clip(np.stack([1 - v - w, v, w], axis=1), 0, 1)


def mix3(bary, a):
    """a (n, 3, k) by barycentrics (n, 3)"""
    return np.einsum("ni,nik->nk", bary, a)


def sky(bvh, p, n, rays, reach):
    """1 - occlusion at each point: cosine-weighted rays"""
    k = np.arange(rays) + 0.5
    phi = k * math.pi * (3 - math.sqrt(5))
    r, z = np.sqrt(k / rays), np.sqrt(1 - k / rays)
    local = np.stack([r * np.cos(phi), r * np.sin(phi), z], axis=1)
    t = unit(np.cross(n, np.where(np.abs(n[:, 2:3]) < 0.9, [[0, 0, 1.0]], [[1.0, 0, 0]])))
    b = np.cross(n, t)
    d = np.einsum("rk,nkj->nrj", local, np.stack([t, b, n], axis=1))
    o = p + n * 0.0015
    out = np.ones(len(p))
    cast = bvh.ray_cast
    for i in range(len(p)):
        hit, at = 0.0, Vector(o[i])
        for dd in d[i].tolist():
            loc, _, _, dist = cast(at, dd, reach)
            if loc is not None:
                hit += 1 - 0.6 * dist / reach
        out[i] = 1 - hit / rays
    return out


def slope(h, index, size, step):
    """dh/du and dh/dv per texel of a sparse height map, one-sided at a chart's edge; heights over `step` m apart count as an edge"""
    img = np.full(size * size + 2 * size, np.nan)
    img[index + size] = h
    c = index + size

    def d(o):
        a, b, m = img[c + o], img[c - o], img[c]
        a = np.where(np.isfinite(a) & (np.abs(a - m) < step), a, np.nan)
        b = np.where(np.isfinite(b) & (np.abs(b - m) < step), b, np.nan)
        two = (a - b) / 2
        one = np.where(np.isfinite(a), a - m, np.where(np.isfinite(b), m - b, 0))
        return np.where(np.isfinite(two), two, one) * size
    return d(1), d(size)


def bent(n, h, index, size, pu, pv, step=0.004):
    """the normals `n` tilted by a height map's slope over the surface; pu and pv are dP/du and dP/dv at each texel"""
    hu, hv = slope(h, index, size, step)
    r1, r2 = np.cross(pv, n), np.cross(n, pu)
    det = (pu * r1).sum(1)
    det = np.where(np.abs(det) < 1e-9, 1e-9, det)
    return unit(n - (r1 * hu[:, None] + r2 * hv[:, None]) / det[:, None])


def spread(img, filled, rounds=24):
    """colours grown out of the charts into the gaps, so the mips do not bleed"""
    img, filled = img.copy(), filled.copy()
    for _ in range(rounds):
        total, count = np.zeros_like(img), np.zeros(filled.shape)
        for ax, s in ((0, 1), (0, -1), (1, 1), (1, -1)):
            f = np.roll(filled, s, ax)
            total += np.roll(img, s, ax) * f[..., None]
            count += f
        new = ~filled & (count > 0)
        img[new] = total[new] / count[new][:, None]
        filled |= new
    img[~filled] = img[filled].mean(axis=0)
    return img


def smooth_coarse(values, coarse, index, size, step=4):
    """values at the texels `coarse` (of a grid every `step`) spread to all of `index` by a tent over the filled neighbours"""
    v, w = np.zeros(size * size), np.zeros(size * size)
    v[index[coarse]], w[index[coarse]] = values, 1
    v, w = v.reshape(size, size), w.reshape(size, size)
    tent = {o: 1 - abs(o) / (1.5 * step) for o in range(1 - 3 * step // 2, 3 * step // 2)}
    for ax in (0, 1):
        v = sum(np.roll(v, o, ax) * k for o, k in tent.items())
        w = sum(np.roll(w, o, ax) * k for o, k in tent.items())
    v, w = v.ravel()[index], w.ravel()[index]
    return np.where(w > 0.05, v / np.maximum(w, 1e-6), np.nan)


# ---------------------------------------------------------------- the tiled detail

def _height_normal(h, strength):
    hx, hy = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / 2 * strength, (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / 2 * strength
    n = unit(np.stack([-hx, -hy, np.ones_like(h)], axis=-1))
    return n[..., :2] * 0.5 + 0.5


def _tile_noise(size, cells, rnd):
    g = rnd.uniform(-1, 1, (cells, cells))
    u = (np.arange(size) + 0.5) / size * cells
    i = np.floor(u).astype(int)
    f = u - i
    f = f * f * (3 - 2 * f)
    at = lambda a, b: g[(i + a) % cells][:, (i + b) % cells]
    top = at(0, 0) * (1 - f) + at(0, 1) * f
    low = at(1, 0) * (1 - f) + at(1, 1) * f
    return top * (1 - f[:, None]) + low * f[:, None]


def detail(size=512, threads=64, rip=8):
    """5 cm of cloth: a plain weave with a ripstop grid; and a pebbled grain for leather, rubber and moulded plastic"""
    rnd = np.random.default_rng(11)
    u = (np.arange(size) + 0.5) / size
    X, Y = np.meshgrid(u, u)
    tx, ty = X * threads, Y * threads
    over = (np.floor(tx) + np.floor(ty)) % 2 == 0
    warp, weft = np.sin(np.pi * (tx % 1)), np.sin(np.pi * (ty % 1))
    h = np.where(over, warp * (0.6 + 0.4 * weft), weft * (0.6 + 0.4 * warp))
    grid = np.maximum(np.exp(-(((X * rip) % 1 - 0.5) / 0.055) ** 2), np.exp(-(((Y * rip) % 1 - 0.5) / 0.055) ** 2))
    h = h + 1.5 * grid + 0.5 * _tile_noise(size, 14, rnd)
    weave = _height_normal(h, 0.42)
    pts = rnd.uniform(0, 1, (900, 2))
    d1, d2 = np.full((size, size), 9.0), np.full((size, size), 9.0)
    for x, y in pts:
        dx, dy = np.abs(X - x), np.abs(Y - y)
        d = np.hypot(np.minimum(dx, 1 - dx), np.minimum(dy, 1 - dy))
        d2 = np.where(d < d1, d1, np.minimum(d2, d))
        d1 = np.minimum(d1, d)
    pebble = np.clip((d2 - d1) * 60, 0, 1) ** 0.6 * 3.0
    grain = _height_normal(pebble + 0.4 * _tile_noise(size, 40, rnd), 0.42)
    return np.concatenate([weave, grain], axis=-1)
