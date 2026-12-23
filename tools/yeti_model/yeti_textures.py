"""The yeti's three textures, drawn with numpy so they rebuild with him and carry no one else's work.

    YetiLocks.png   2048 x 1024, 8 locks of hair side by side, root at the bottom.   R a strand's shade, G how buried it is
                    under the strands in front (1 on top), B a strand's own random, A coverage
    YetiStrands.png 512, tiles: the short undercoat seen end on.   R how tall the strand here stands, G its shade
    YetiSkin.png    512, tiles: creased hide.   R height, G mottling
"""
import struct
import zlib

import numpy as np


def write_png(path, img):
    """8 bit PNG from a float (h, w, c) array in 0..1, row 0 at the top"""
    a = (np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w, c = a.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), a.reshape(h, w * c)], axis=1).tobytes()

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {3: 2, 4: 6}[c], 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


LOCKS = 8
# each lock: strands, points it gathers to, how tightly, how far its middle bends (share of its width), loose hairs
_LOCK = [(210, 5, .72, .10, 26), (220, 4, .80, -.12, 24), (200, 7, .60, .06, 30), (215, 5, .74, -.05, 26),
         (180, 8, .52, .12, 34), (200, 4, .82, .14, 28), (130, 5, .62, -.10, 36), (105, 4, .74, .08, 36)]


def locks(w=256, h=1024, seed=7):
    out = np.zeros((h, w * LOCKS, 4), np.float32)
    v = (np.arange(h) + 0.5) / h  # 0 root, 1 tip
    for k, (n, tips, tight, bend, loose) in enumerate(_LOCK):
        rnd = np.random.default_rng(seed + k)
        img = np.zeros((h, w, 4), np.float32)
        img[..., :3] = (.5, .45, .5)
        tip_x = np.sort(rnd.uniform(.26, .74, tips))
        tip_v = rnd.uniform(.66, .99, tips)
        order = np.linspace(0, 1, n + loose)  # drawn back to front
        for i, front in enumerate(order):
            free = i % ((n + loose) // loose) == 1
            x0 = rnd.uniform(.10, .90)
            j = int(np.argmin(np.abs(tip_x - x0 + rnd.normal(0, .12))))
            x1 = rnd.uniform(.08, .92) if free else tip_x[j] + rnd.normal(0, .035)
            end = rnd.uniform(.55, .98) if free else tip_v[j] * rnd.uniform(.58, 1.0)
            t = np.clip(v / end, 0, 1)
            pull = t ** 1.5 * (0.6 if free else tight + (1 - tight) * t)
            wave = rnd.uniform(.004, .016) * np.sin(v * rnd.uniform(5, 12) + rnd.uniform(0, 6.3))
            x = (x0 + (x1 - x0) * pull + bend * np.sin(np.pi * .9 * v) + wave) * w
            half = (rnd.uniform(1.0, 2.1) if not free else .95) * (1 - .72 * t ** 1.4) * (v < end)
            shade = np.clip(rnd.normal(.62, .17), .15, 1) * (0.86 + .14 * np.sin(v * 9 + rnd.uniform(0, 6)))
            own = rnd.uniform()
            x = np.clip(x, 4, w - 5)
            lo = np.floor(x - 4).astype(int)
            for d in range(9):
                px = np.clip(lo + d, 0, w - 1)
                cov = np.clip(half + .5 - np.abs(px + .5 - x), 0, 1) * np.minimum(1, half * 2)
                round_ = np.sqrt(np.clip(1 - ((px + .5 - x) / np.maximum(half + .5, .6)) ** 2, 0, 1))
                r = np.arange(h)
                old = img[r, px]
                new = np.stack([shade * (.62 + .38 * round_), np.full(h, .25 + .75 * front), np.full(h, own), np.ones(h)], 1)
                c = cov[:, None]
                img[r, px] = np.where(np.arange(4) < 3, old + (new - old) * c, old + (1 - old) * c)
        side = np.minimum(np.arange(w), np.arange(w)[::-1])
        img[..., 3] *= np.clip(side / 5 - .4, 0, 1)
        out[:, k * w:(k + 1) * w] = img
    return out[::-1]  # the root at the bottom


def _points(n, seed):
    rnd = np.random.default_rng(seed)
    g = np.stack(np.meshgrid(np.arange(n), np.arange(n), indexing="ij"), -1) + rnd.uniform(.12, .88, (n, n, 2))
    return g / n, rnd


def _near(size, n, seed, stretch=1.0):
    """per texel of a tiling square: distances to the nearest and second nearest jittered points (cells), and the nearest's index"""
    pts, rnd = _points(n, seed)
    u = (np.arange(size) + .5) / size
    U, V = np.meshgrid(u, u, indexing="xy")
    c = np.stack([np.floor(V * n), np.floor(U * n)], -1).astype(int)
    d1 = np.full((size, size), 9.0)
    d2 = d1.copy()
    idx = np.zeros((size, size), int)
    for a in (-1, 0, 1):
        for b in (-1, 0, 1):
            i, j = c[..., 0] + a, c[..., 1] + b
            q = pts[i % n, j % n] + np.stack([(i - i % n) / n, (j - j % n) / n], -1)
            d = np.hypot((q[..., 0] - V) * n, (q[..., 1] - U) * n * stretch)
            closer = d < d1
            d2 = np.where(closer, d1, np.minimum(d2, d))
            idx = np.where(closer, (i % n) * n + j % n, idx)
            d1 = np.minimum(d1, d)
    return d1, d2, idx, rnd


def _noise(size, n, seed):
    """a smooth tiling noise of n cells, 0..1"""
    g = np.random.default_rng(seed).uniform(0, 1, (n, n))
    u = (np.arange(size) + .5) / size * n
    i = np.floor(u).astype(int)
    f = u - i
    f = f * f * (3 - 2 * f)
    A = g[i % n][:, i % n] * (1 - f) + g[i % n][:, (i + 1) % n] * f
    B = g[(i + 1) % n][:, i % n] * (1 - f) + g[(i + 1) % n][:, (i + 1) % n] * f
    return A * (1 - f[:, None]) + B * f[:, None]


def strands(size=512, n=72):
    d1, _, idx, rnd = _near(size, n, 3)
    tall, shade = rnd.uniform(.45, 1, n * n), rnd.uniform(.35, 1, n * n)
    clump = .55 + .45 * _noise(size, 14, 5) + .15 * (_noise(size, 6, 6) - .5)
    r = tall[idx] * clump * np.clip(1.25 - d1 / .62, 0, 1)
    return np.stack([r, shade[idx], clump], -1)


def skin(size=512):
    h = np.zeros((size, size))
    for n, k, s in ((26, .55, 11), (58, .30, 12)):
        d1, d2, _, _ = _near(size, n, s, 1.3)
        h += k * np.clip((d2 - d1) / .28, 0, 1) ** .7
    h += .12 * _noise(size, 90, 13) + .10 * _noise(size, 12, 15)
    m = .55 * _noise(size, 7, 16) + .30 * _noise(size, 17, 17) + .15 * _noise(size, 60, 18)
    return np.stack([h / h.max(), m, np.zeros_like(h)], -1)


def write_all(folder):
    for name, img in (("YetiLocks", locks()), ("YetiStrands", strands()), ("YetiSkin", skin())):
        write_png(f"{folder}/{name}.png", img)
