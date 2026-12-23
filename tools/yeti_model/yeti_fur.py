"""The yeti's coat: where each hair grows, how long, which way and what grey, and the lock cards and shells made from it.

His coat is a musk ox's in a yeti's greys: a pale saddle and mane, a long dark skirt off the flanks, forearms and shins
fringed like highland cattle, and a pale ruff round the bare slate face. Two layers: a short undercoat of shells close to
the hide, and long locks (cards) over it.
"""
from dataclasses import dataclass, field

import numpy as np

import yeti_rig as Y
import yeti_shape as S
from sdf import smoothstep


@dataclass
class Hair:
    """the coat at each of n points (or None where bare): length m, comb direction, how far it stands off, colour, snow held"""
    length: np.ndarray
    comb: np.ndarray
    lift: np.ndarray
    grey: np.ndarray
    snow: np.ndarray
    region: np.ndarray
    under: np.ndarray = field(default=None)  # the undercoat's own length


SADDLE, MID, SKIRT, POINTS, RUFF = .60, .34, .155, .20, .56
TINT = np.array([.965, .995, 1.055])  # a cold grey


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


def flat(v, n):
    """v laid on the surface of normal n"""
    return unit(v - n * (v * n).sum(1, keepdims=True))


def _mix(a, b, t):
    t = np.asarray(t)
    return a + (b - a) * (t[:, None] if np.ndim(a) == 2 or np.ndim(b) == 2 else t)


def body_hair(p, n):
    x, y, z = p.T
    ax, sx = np.abs(x), np.sign(x)
    m = len(p)
    arm, leg, s = Y.arm_share(p), Y.leg_share(p), Y.along_arm(p)
    down = np.tile([0., 0., -1.], (m, 1))
    # the mane falls away from the neck and turns down over the shoulders; the chest parts down the middle
    away = np.column_stack([x, y - .02, np.zeros(m)])
    comb = _mix(unit(away) * .9 + down * .6, down + np.column_stack([.25 * sx * smoothstep(0, .2, ax), 0 * x, 0 * x]), smoothstep(2.95, 2.60, z))
    comb[:, 1] += .25 * smoothstep(.0, .2, y)
    length = .21 + .12 * smoothstep(2.35, 2.75, z)                               # the mane over the shoulders
    flank = smoothstep(2.35, 1.90, z)
    belly = smoothstep(-.25, -.42, y) * smoothstep(2.55, 2.35, z)
    length = length + .27 * flank * (1 - .35 * belly) - .02 * belly
    chin = smoothstep(.34, .20, ax) * smoothstep(-.08, -.20, y) * smoothstep(2.66, 2.80, z)
    length = _mix(length, .10, chin)                                             # his jaw drops onto it
    lift = .20 + .12 * smoothstep(2.5, 2.8, z)
    grey = _mix(np.full(m, MID), SADDLE, smoothstep(2.30, 2.70, z + .35 * smoothstep(-.05, .30, y)))
    grey = _mix(grey, SKIRT, smoothstep(2.18, 1.78, z) * (1 - .5 * belly))
    grey = _mix(grey, .42, belly * .6)
    # arms: down the arm, and off the back of it (the elbow's side) a long fringe that hangs
    back = Y.arm_frame()[:, 1]
    behind = smoothstep(-.02, .14, y) * smoothstep(.25, .55, s)
    side = np.column_stack([sx * Y._DOWN[0], 0 * x, np.full(m, Y._DOWN[2])])
    acomb = side * (1 - .35 * behind[:, None]) + back * (.75 * behind[:, None])
    fore = smoothstep(.85, 1.15, s) * smoothstep(1.92, 1.75, s)
    alen = .21 + .10 * behind + .10 * behind * fore - .07 * smoothstep(1.70, 1.92, s) + .06 * smoothstep(.25, .0, s)
    agrey = _mix(_mix(np.full(m, SADDLE), MID, smoothstep(.10, .55, s)), POINTS, smoothstep(.95, 1.55, s))
    comb, length = _mix(comb, acomb, arm), _mix(length, alen, arm)
    grey, lift = _mix(grey, agrey, arm), _mix(lift, .22 + .30 * behind, arm)
    # legs: shaggy trousers, flaring over the feet
    lcomb = down + np.column_stack([.10 * sx, .10 * np.sign(y), 0 * x]) * smoothstep(.75, .3, z)[:, None]
    llen = .27 + .12 * smoothstep(.95, .45, z)
    lgrey = _mix(np.full(m, SKIRT * 1.25), POINTS * 1.05, smoothstep(1.2, .6, z))
    comb, length = _mix(comb, lcomb, leg), _mix(length, llen, leg)
    grey, lift = _mix(grey, lgrey, leg), _mix(lift, .20 + .16 * smoothstep(.75, .25, z), leg)
    region = np.where(arm > .5, np.where(x > 0, 2, 3), np.where(leg > .6, np.where(x > 0, 4, 5), 0))
    snow = smoothstep(2.0, 2.7, z) * (.55 + .45 * smoothstep(-.1, .25, y)) * (1 - .55 * arm * smoothstep(.3, .9, s))
    snow = np.maximum(snow, .75 * leg * smoothstep(.75, .25, z))                  # kicked up over the shins
    return Hair(length, flat(comb, n), lift, grey, snow, region, np.full(m, .055))


def head_hair(p, n, bare=None):
    """p in the head's own drawing space (yeti_shape.head), and how bare it is there if not as the closed head"""
    x, y, z = p.T
    ax, sx = np.abs(x), np.sign(x)
    m = len(p)
    grown = 1 - (S.bare_head(p) if bare is None else bare)
    out = np.column_stack([x, y + .22, z - 3.14])                                # away from the face
    comb = flat(out + [0, .22, -.05], n)
    low = smoothstep(3.10, 2.92, z)
    comb = _mix(comb, flat(np.column_stack([.5 * x, y * 0 - .1, 0 * x - 1]), n), low)
    top = smoothstep(3.30, 3.46, z)
    beard = low * smoothstep(-.02, -.18, y)
    cheek = smoothstep(.13, .19, ax) * smoothstep(3.36, 3.22, z) * smoothstep(.10, -.05, y)
    length = .11 + .13 * top * smoothstep(.20, .02, ax) + .11 * cheek + .10 * beard + .07 * smoothstep(.0, .2, y)
    edge = smoothstep(.15, .75, grown)
    brow = smoothstep(3.40, 3.33, z) * smoothstep(3.27, 3.31, z) * smoothstep(-.18, -.26, y)
    length = _mix(length, .085, brow) * (.40 + .60 * edge)
    lift = .26 + .30 * top * smoothstep(.16, .03, ax) + .12 * cheek
    grey = _mix(np.full(m, .47), RUFF, np.maximum(cheek, beard * .7))
    grey = _mix(grey, .30, top * smoothstep(.10, .03, ax) * .7)
    grey = _mix(grey, .38, brow)
    snow = np.maximum(smoothstep(3.32, 3.50, z), .6 * brow) + .35 * beard
    under = .030 * edge
    length = np.where(grown < .45, 0, length)
    return Hair(length, comb, lift, grey, np.minimum(snow, 1), np.ones(m, int), under)


def hand_hair(q, n):
    """q in the hanging left hand's frame"""
    m = len(q)
    grown = (1 - S.bare_hand(q)) * smoothstep(-.235, -.17, q[:, 2]) * smoothstep(-.135, -.105, q[:, 1])
    length = np.where(grown < .2, 0, .075 + .10 * smoothstep(-.14, .0, q[:, 2]))
    comb = flat(np.tile([.0, .10, -1.], (m, 1)), n)
    return Hair(length, comb, np.full(m, .26), np.full(m, POINTS * .9), np.full(m, .15), np.full(m, 2), .022 * grown)


def foot_hair(q, n):
    m = len(q)
    grown = (1 - S.bare_foot(q)) * smoothstep(-.30, -.20, q[:, 1])
    length = np.where(grown < .2, 0, .10 + .06 * smoothstep(-.03, .08, q[:, 2]))
    comb = flat(np.column_stack([q[:, 0] * 1.5, q[:, 1] * .8, np.full(m, -.35)]), n)
    return Hair(length, comb, np.full(m, .30), np.full(m, POINTS), np.full(m, .8), np.full(m, 4), .028 * grown)


def lock_width(length):
    return np.clip(.31 * length, .020, .098)


# ---- placing the locks ----

def scatter(verts, tris, count, rnd):
    """`count` points spread evenly by area: (points, triangle of each)"""
    a, b, c = verts[tris[:, 0]], verts[tris[:, 1]], verts[tris[:, 2]]
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
    t = rnd.choice(len(tris), count, p=area / area.sum())
    u, v = rnd.uniform(size=(2, count))
    over = u + v > 1
    u, v = np.where(over, 1 - u, u), np.where(over, 1 - v, v)
    return a[t] + (b[t] - a[t]) * u[:, None] + (c[t] - a[t]) * v[:, None], t


def spread(points, radius, scales=(2.45, 1.55, 1.0)):
    """
    poisson picks from coarse to fine: returns (picked indices, level of each). A level's picks are kept by the finer
    ones, so the far locks are the near ones thinned, and a change of distance does not reshuffle his coat
    """
    from mathutils.kdtree import KDTree
    taken, level = [], []
    alive = np.ones(len(points), bool)
    tree = KDTree(len(points))
    for i, p in enumerate(points):
        tree.insert(p, i)
    tree.balance()
    for lv, s in enumerate(scales):
        free = np.ones(len(points), bool)
        for i in taken:
            for _, j, _ in tree.find_range(points[i], radius[i] * s):
                free[j] = False
        for i in range(len(points)):
            if free[i] and alive[i] and radius[i] > 0:
                taken.append(i)
                level.append(lv)
                for _, j, _ in tree.find_range(points[i], radius[i] * s):
                    free[j] = False
    return np.array(taken), np.array(level)


def grow(root, n, hair, dist, segs, wide, rnd, columns, width):
    """
    a card per root: verts (k, segs + 1, columns, 3), normals, uv, t. Each leaves the hide between its normal and the
    comb, bends over to the comb and down, and is pushed out where it would sink into him (`dist`, his distance). `width` is
    each lock's own (m), so one cut short keeps it
    """
    k = len(root)
    L = hair.length * rnd.uniform(.80, 1.22, k)
    w = width * wide * rnd.uniform(.85, 1.2, k)
    comb = unit(hair.comb + rnd.normal(0, .17, (k, 3)))
    lift = np.clip(hair.lift + rnd.normal(0, .09, k), .10, .85)[:, None]
    out = unit(n * lift + comb * (1 - lift))
    side0 = unit(np.cross(out, n))
    roll = rnd.normal(0, .42, k)[:, None]
    pts, dirs = [root - n * .012], [out]
    curl = side0 * rnd.normal(0, .28, k)[:, None]
    for i in range(segs):
        t = (i + 1) / segs
        d = unit(out * (1 - .75 * t) + comb * (.80 * t) + curl * t + n * .02)
        q = pts[-1] + d * (L / segs)[:, None]
        gap = dist(q)
        want = .012 + .020 * t
        q = q + n * np.maximum(want - gap, 0)[:, None] * 1.0
        pts.append(q)
        dirs.append(d)
    verts, norms, uvs, ts = [], [], [], []
    col = rnd.integers(0, 8, k)
    flip = rnd.uniform(size=k) < .5
    for i, (q, d) in enumerate(zip(pts, dirs)):
        t = i / segs
        face = unit(n - d * (n * d).sum(1, keepdims=True))
        side = unit(np.cross(d, face))
        side = unit(side * np.cos(roll) + face * np.sin(roll))
        up = np.cross(side, d)
        up = up * np.sign((up * n).sum(1, keepdims=True) + 1e-6)
        ww = (w * (.80 + .35 * np.sin(np.pi * min(t * .9 + .1, 1))))[:, None]
        for c in range(columns):
            a = c / (columns - 1) * 2 - 1
            verts.append(q + side * ww * .5 * a + up * ww * .14 * (1 - a * a) * (columns > 2))
            norms.append(unit(n * .85 + face * .35 + side * .42 * a))
            u = np.where(flip, 1 - (a * .5 + .5), a * .5 + .5)
            uvs.append(np.column_stack([(col + .02 + .96 * u) / 8, np.full(k, t)]))
            ts.append(np.full(k, t))
    order = lambda v: np.stack(v, 1).reshape(k, segs + 1, columns, -1)
    return order(verts), order(norms), order(uvs), order(ts)[..., 0], L


def card_faces(k, segs, columns):
    f = []
    for i in range(segs):
        for c in range(columns - 1):
            a = i * columns + c
            f.append((a, a + 1, a + columns + 1, a + columns))
    f = np.array(f)
    return (f[None] + (np.arange(k) * (segs + 1) * columns)[:, None, None]).reshape(-1, 4)
