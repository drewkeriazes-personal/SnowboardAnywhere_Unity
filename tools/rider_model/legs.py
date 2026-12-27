"""
Do the rider's legs read as legs under the pants? volume.py holds how much of its size each ring of cloth keeps; this holds what
the size is a shape of, on the same garments, skinning and poses (volume.py runs it):

    shape    a leg's order of girths: the thigh the largest, the knee well under it
    knee     no cap: a bent knee stands well inside the reach of the thigh and the shin either side of it
    hip      no corner between the jacket's hem and the thigh
    stretch  the cloth over the knees and the seat has slack for a squat in it
    hem      the jacket's lies on the thighs or stands off them: none of it under the pants, none of the pants through it, and in
             front it bends and is not crumpled, and looking up under it meets a lining
    gear     at every lean a boot lets a shin have, the cuff swung and blown: the boot inside the pants, the pants inside the
             highback and off the straps
"""
import math
import os

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

import binding
import gear_shapes
import rider_parts as R
import spread

B = R.B
GEAR_BLEND = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "unity", "Assets", "Game", "Rider", "Model", "Source~",
                          "RiderGear.blend")


def girth(p):
    """round a loop of points as a tape would go: the outline's mean width times pi"""
    a = np.linspace(0, math.pi, 72, endpoint=False)
    return np.ptp(p[:, :2] @ np.array([np.cos(a), np.sin(a)]), axis=0).mean() * math.pi


def section(cloth, z):
    """where the left leg's cloth crosses a height, in the bind pose"""
    a, b = cloth.co[edges(cloth)].transpose(1, 0, 2)
    cut = (a[:, 2] < z) != (b[:, 2] < z)
    a, b = a[cut], b[cut]
    p = a + (b - a) * ((z - a[:, 2]) / (b[:, 2] - a[:, 2]))[:, None]
    return p[(p[:, 0] > 0) & (p[:, 0] < .22)]  # not the hands


def shape(cloth):
    """(thigh, knee, calf) girths of the pants standing (m)"""
    return [girth(section(cloth, z)) for z in (.68, .49, .36)]


def knee_cap(cloth, W, P, p, side):
    """how far a knee's cloth stands in front of the joint, past the thigh's and the shin's own reach in front of their bones (m)"""
    up, low, at = np.array(W[side + "UpLeg"]), np.array(W[side + "Leg"]), np.array(P[side + "Leg"])
    mine = cloth.co[:, 0] * (1 if side == "Left" else -1) > .01
    past, z, q = cloth.w[:, [B[side + "Leg"], B[side + "Foot"]]].sum(1), cloth.co[:, 2], p - at
    knee, thigh = mine & (past > .1) & (past < .9), mine & (cloth.w[:, B[side + "UpLeg"]] > .9) & ~cloth.jacket
    shin = mine & (z > .28) & (z < .36)
    ahead = -(up[:, 1] + low[:, 1])
    ahead /= np.linalg.norm(ahead)
    return float((q[knee] @ ahead).max() - max((q[thigh] @ -up[:, 1]).max(), (q[shin] @ -low[:, 1]).max()))


# where the cloth is measured for stretch, by its bind place
PARTS = {"knee": lambda p: (p[:, 1] < 0) & (np.abs(p[:, 2] - .49) < .11),
         "seat": lambda p: (p[:, 1] > .05) & (np.abs(p[:, 2] - .83) < .11)}


def edges(cloth):
    t = cloth.tris
    return np.unique(np.sort(np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]), axis=1), axis=0)


def stretch(cloth, p):
    """how much longer the tightest twentieth of each part's cloth is than in a stand, where slack hangs in folds"""
    e = edges(cloth)
    size = lambda q: np.linalg.norm(q[e[:, 0]] - q[e[:, 1]], axis=1)
    stand, out = size(cloth.co), {}
    more = size(p) / np.maximum(stand, 1e-5)
    for name, where in PARTS.items():
        out[name] = float(np.percentile(more[where(cloth.co)[e].all(1) & (stand > .004)], 95))
    return out


def hull(p):
    """the convex outline of points in a plane, anticlockwise: their indices"""
    order = np.lexsort((p[:, 1], p[:, 0]))
    turn = lambda a, b, c: (p[b, 0] - p[a, 0]) * (p[c, 1] - p[a, 1]) - (p[b, 1] - p[a, 1]) * (p[c, 0] - p[a, 0])

    def half(idx):
        out = []
        for i in idx:
            while len(out) > 1 and turn(out[-2], out[-1], i) <= 0:
                out.pop()
            out.append(i)
        return out[:-1]
    return np.array(half(order) + half(order[::-1]))


HEM_Z = .87  # the pants over this are under the jacket


def hip_corner(cloth, W, p, over=.06):
    """the sharpest the hips' outline turns within `over` m (degrees), seen from the pelvis's front and its side, under the hem"""
    z, turn = np.array(W["Hips"]), 0
    mine = np.nonzero((cloth.co[:, 2] > .66) & (cloth.co[:, 2] < 1.0))[0]
    for a in (0, 1):
        q = p[mine] @ z[:, [a, 2]]
        h = hull(q)
        d = np.diff(q[np.append(h, h[0])], axis=0)
        way, size = np.arctan2(d[:, 1], d[:, 0]), np.linalg.norm(d, axis=1)
        bend = np.degrees((way - np.roll(way, 1) + math.pi) % (2 * math.pi) - math.pi)  # at each corner
        at, high = np.cumsum(size) - size, cloth.co[mine[h], 2]
        bend = np.where((high > .72) & (high < HEM_Z), bend, 0)
        away = np.abs(at[:, None] - at)
        near = np.minimum(away, size.sum() - away) < over / 2
        turn = max(turn, (near @ bend).max())
    return float(turn)


def nearest(p, q, chunk=256):
    """for each point `p` the index of the nearest of `q`"""
    p, q = p.astype(np.float32), q.astype(np.float32)
    qq = (q * q).sum(1)
    return np.concatenate([(qq - 2 * p[i:i + chunk] @ q.T).argmin(1) for i in range(0, len(p), chunk)])


def hem_crossed(jacket, pants, pj, pp):
    """
    the share of the jacket's hem over the thighs that stands more than 3 mm under the pants it lay over at rest, and of its middle
    that stands under any: there the crotch comes out over it in a squat. Last, the share of the front over the hem that a thigh has
    come up through
    """
    coat, x, y, z = jacket.outside(), np.abs(jacket.co[:, 0]), jacket.co[:, 1], jacket.co[:, 2]
    thighs, middle = (z < .91) & (x < .27) & (y < .08), (z < .95) & (x < .12) & (y < 0)
    over = (z > .90) & (z < 1.03) & (x < .27) & (y < .06)
    legs = pants.tris[((pants.co[:, 2] > .62) & (pants.co[:, 2] < 1.03))[pants.tris].all(1)]
    n = np.cross(pp[legs[:, 1]] - pp[legs[:, 0]], pp[legs[:, 2]] - pp[legs[:, 0]])
    n = np.tile(n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12), (len(SPOTS), 1))
    cloth, under, out = surface(pp, legs), surface(pants.co, legs), []
    for part, reach in ((thighs, .10), (middle, 9), (over, .25)):
        hem = coat[part[coat].all(1)]
        at, was = surface(pj, hem), surface(jacket.co, hem)
        k = nearest(at, cloth)
        deep = -((at - cloth[k]) * n[k]).sum(1)
        out.append(float(((deep > .003) & (np.linalg.norm(was - under[k], axis=1) < reach)).mean()))
    return out


def hem_front(jacket):
    """the pairs of the jacket's faces that share an edge over the front of the hem, a hand high"""
    x, y, z = np.abs(jacket.co[:, 0]), jacket.co[:, 1], jacket.co[:, 2]
    coat, arms = jacket.outside(), jacket.w[:, [B["LeftArm"], B["RightArm"]]].sum(1)
    mine = coat[((z < 1.0) & (x < .27) & (y < .02) & (arms < .3))[coat].all(1)]
    e = np.sort(np.stack([mine[:, [0, 1]], mine[:, [1, 2]], mine[:, [2, 0]]], axis=1), axis=2).reshape(-1, 2)
    order = np.lexsort(e.T)
    same = (e[order[1:]] == e[order[:-1]]).all(1)
    return mine[np.stack([order[:-1][same], order[1:][same]], axis=1) // 3]


def hem_crumpled(jacket, pj, bend=50):
    """the share of the front hem's edges the cloth is folded over by more than `bend` degrees past how it hangs in a stand"""
    pairs = hem_front(jacket)

    def fold(p):
        t = p[pairs]
        n = np.cross(t[:, :, 1] - t[:, :, 0], t[:, :, 2] - t[:, :, 0])
        n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-12)
        return np.degrees(np.arccos(np.clip((n[:, 0] * n[:, 1]).sum(1), -1, 1)))
    return float((fold(pj) - fold(jacket.co) > bend).mean())


def holes(cloths, ps, W, hips):
    """the share of rays from in front, past the hem, that leave him through the undrawn inside of his clothes: the game culls it"""
    tris, k = [], 0
    for c in cloths:
        tris.append(c.tris + k)
        k += len(c.co)
    p, tris = np.concatenate(ps), np.concatenate(tris)
    n = np.cross(p[tris[:, 1]] - p[tris[:, 0]], p[tris[:, 2]] - p[tris[:, 0]])
    tree, h, out = BVHTree.FromPolygons(p.tolist(), tris.tolist()), np.array(W["Hips"]), []
    for side, high in ((-1.5, -.5), (0, -.5), (1.5, -.5), (-1, .4), (0, .4), (1, .4)):
        eye = np.array(hips) + h @ (side, -3, 0) + (0, 0, high)
        for x in np.linspace(-.24, .24, 33):
            for z in np.linspace(-.12, .16, 36):
                way = Vector(np.array(hips) + h @ (x, -.1, z) - eye).normalized()
                at, inside = Vector(eye), False
                while (hit := tree.ray_cast(at, way))[0] is not None and n[hit[2]] @ way >= 0:
                    inside = True
                    at = hit[0] + way * 1e-4
                out.append(inside and hit[0] is None)
    return float(np.mean(out))


HEM_POSES = ("relaxed", "neutral", "carveToeDeep", "tuck", "squat", "land", "grab", "carveHeelDeep", "skiTuck", "boardSeated")

# ---------------------------------------------------------------- the boot, the pant leg and the binding

# (toward the toes, to the side): the riding poses' own
LEANS = [(14, -23), (14, 0), (14, 23), (24, -23), (24, 23), (34, -23), (34, 0), (34, 23)]


def standing(forward, side):
    """the turns and places of a left foot flat in its binding, its shin leaned toward the toes and to the side (degrees)"""
    turn = lambda d, axis: Matrix.Rotation(math.radians(d), 3, axis)
    W = {b: Matrix.Identity(3) for b in R.BONES}
    P = {b: Vector(R.J[i]) for i, b in enumerate(R.BONES)}
    W["LeftLeg"] = turn(side, "Y") @ turn(forward, "X")
    P["LeftLeg"] = P["LeftFoot"] + W["LeftLeg"] @ Vector((0, 0, .42))
    W["LeftUpLeg"] = turn(side, "Y") @ turn(-20 - forward, "X")
    P["LeftUpLeg"] = P["LeftLeg"] + W["LeftUpLeg"] @ Vector((0, 0, .44))
    return W, P


def in_binding(p):
    """the binding's own frame (binding.py) for a foot at the left ankle's bind place"""
    q = p - R.J[B["LeftFoot"]]
    return np.stack([-q[:, 1], q[:, 2], q[:, 0]], axis=1) + binding.ANKLE


SPOTS = np.array([(a, b, 4 - a - b) for a in range(5) for b in range(5 - a)]) / 4  # over a triangle


def surface(p, tris):
    """points over a surface, some 5 mm apart on the light mesh's 2 cm faces: its corners alone would leave gaps between them"""
    q = p[tris]
    return np.concatenate([np.einsum("k,nkj->nj", w, q) for w in SPOTS])


def pokes(boot, pants):
    """how far the boot's points stand out of the pants round them (m): past the outermost cloth on their own side of the leg"""
    out = 0
    for z in np.arange(pants[:, 2].min() + .03, boot[:, 2].max() - .005, .012):
        b, c = boot[np.abs(boot[:, 2] - z) < .006], pants[np.abs(pants[:, 2] - z) < .02]
        if len(b) and len(c) > 8:
            mid = (c.min(0) + c.max(0)) / 2
            polar = lambda q: (np.arctan2(q[:, 1] - mid[1], q[:, 0] - mid[0]), np.hypot(q[:, 0] - mid[0], q[:, 1] - mid[1]))
            (ab, rb), (ac, rc) = polar(b), polar(c)
            near = np.abs((ab[:, None] - ac + math.pi) % (2 * math.pi) - math.pi) < .22
            reach = np.where(near, rc, 0).max(1)
            out = max(out, np.where(reach > 0, rb - reach, 0).max())
    return float(out)


def through(shape, p, steps=40):
    """how far points stand past the far side of a shell round the leg (m), each seen from the leg's middle at its height"""
    mid = p.copy()
    mid[:, 0], mid[:, 2] = binding.ANKLE[0] + .25 * (p[:, 1] - .1).clip(0), 0
    t = np.linspace(.35, 1, steps)
    hit = shape((mid[:, None] + (p - mid)[:, None] * t[:, None]).reshape(-1, 3)).reshape(-1, steps) < 0
    first = np.where(hit.any(1), t[hit.argmax(1)], 1)
    return float(((1 - first) * np.linalg.norm(p - mid, axis=1)).max())


def fit(pants, boot, regions, drawn, loads):
    """
    the worst of (boot out of the pants, pants through the highback, pants in the straps), m and the lean it is at. `drawn(cloth, W,
    P, load, wind)` is volume.py's
    """
    worst, near = {}, (pants.co[:, 0] > 0) & (pants.co[:, 2] < .42)
    faces = pants.tris[near[pants.tris].all(1)]
    for lean in LEANS:
        W, P = standing(*lean)
        for load, wind in loads:
            leg = surface(drawn(pants, W, P, load, wind), faces)
            shoe = drawn(boot, W, P, None, None)[boot.co[:, 0] > 0]
            q = in_binding(leg)
            low = q[q[:, 1] < .30]  # as high as a highback reaches
            got = dict(boot=pokes(shoe, leg), highback=through(regions["BindingHighback"], low),
                       straps=float(-regions["BindingStraps"](low).min()))
            for k, x in got.items():
                if x > worst.get(k, (0,))[0]:
                    worst[k] = x, lean, load is not None
    return worst


class Strapless:
    """a boot of the gear file on the rider's left foot, hung on shin and foot as RiderRigGear.HangBoots does"""

    def __init__(self, me):
        self.co = np.array([v.co for v in me.vertices]) + gear_shapes.FOOT
        up = R.smoothstep(R.ANKLE_FROM - R.ANKLE_OVER / 2, R.ANKLE_FROM + R.ANKLE_OVER / 2, self.co[:, 2])
        self.w = R.to_matrix(len(up), (1.0, {"LeftLeg": up, "LeftFoot": 1 - up}))

    def game_weights(self):
        return np.pad(self.w, ((0, 0), (0, len(spread.weights(self.w[:1])[0]) - self.w.shape[1])))


def strapless():
    """[(the board they come with, the left boot, its binding's regions as binding.regions() has them)]"""
    names = ["Boot_L", "MiniBoot_L"]
    with bpy.data.libraries.load(GEAR_BLEND) as (_, take):
        take.meshes = list(names)  # Blender puts the meshes in the list it is given
    step, mini = gear_shapes.step_regions(), gear_shapes.mini_regions()
    return [(what, Strapless(bpy.data.meshes[n]), r) for what, n, r in zip(("step-in", "mini board"), names, (step, mini))]


# ---------------------------------------------------------------- the limits

KNEE_SHARE, CALF_SHARE = .93, .93  # of the thigh's girth: a baggy leg still narrows to its knee
CAP, DENT, CORNER = -.02, .08, 62  # m, m, degrees: a knee this far inside the leg's own reach has caved in
STRETCH = {"knee": 2.0, "seat": 4.3}
HEM = .03  # of the hem: a few of its folds
BURST = .12  # of the front over the hem, down in the fold at the hips: from .14 it showed as patches of pants on the belly
CRUMPLED = .06  # of the front hem's edges: a jacket that hangs from the hips alone has .05 in a squat, where its belly bends
HOLES = .01  # of the rays that look under the hem: a few slip past its corners in any coat
GEAR = {"boot": .012, "highback": .008, "straps": .003}  # m: the cloth's own thickness, and the reach's coarse angles on a boot


def check(cloths, cases, drawn, loads):
    """prints the worst of each measure of the legs and returns how many are past their limits"""
    worst, by = {}, {c.name: c for c in cloths}
    pants, boots, far = by["Rider_Pants"], by["Rider_Boots"], by["Rider_LOD1"]
    jacket = by["Rider_Jacket"]

    def seen(what, value, limit, where):
        if what not in worst or value > worst[what][0]:
            worst[what] = value, limit, where
    for c in (pants, far):
        thigh, knee, calf = shape(c)
        print(f"{c.name[6:]}: the thigh {thigh * 100:.0f} cm round, the knee {knee * 100:.0f}, the calf {calf * 100:.0f}")
        seen(f"{c.name[6:]} knee's share of the thigh", knee / thigh, KNEE_SHARE, "standing")
        seen(f"{c.name[6:]} calf's share of the thigh", calf / thigh, CALF_SHARE, "standing")
    for what, W, P in cases:
        if what in HEM_POSES:
            on, under = (drawn(c, W, P, None, None) for c in (jacket, pants))
            for part, share in zip(("crossed", "middle under", "burst"), hem_crossed(jacket, pants, on, under)):
                if part != "burst" or what != "skiTuck":  # folded that far his belly lies on his thighs, where nobody sees it
                    seen(f"hem {part}, {what}", share, BURST if part == "burst" else HEM, what)
            seen(f"hem crumpled, {what}", hem_crumpled(jacket, on), CRUMPLED, what)
            seen("seen through the hem", holes((jacket, pants), (on, under), W, P["Hips"]), HOLES, what)
        for c in (pants, far):
            p = drawn(c, W, P, None, None)
            bent = [s for s in ("Left", "Right") if (np.array(W[s + "UpLeg"])[:, 2] @ np.array(W[s + "Leg"])[:, 2]) < .87]
            for side in bent:
                past = knee_cap(c, W, P, p, side)
                seen(f"{c.name[6:]} knee past the leg", past, CAP, what)
                seen(f"{c.name[6:]} knee inside the leg", -past, DENT, what)
            if c is pants:
                seen("hip's corner", hip_corner(c, W, p), CORNER, what)
                for part, value in stretch(c, p).items():
                    seen(f"{part}'s stretch", value, STRETCH[part], what)
    for on, boot, regions in [("", boots, binding.regions()), *strapless()]:
        for what, limit in GEAR.items():
            seen(f"{what} {on}", 0, limit, "")
        for what, (value, *where) in fit(pants, boot, regions, drawn, loads).items():
            seen(f"{what} {on}", value, GEAR[what], where)
    for what, (value, limit, where) in worst.items():
        print(f"  {'over' if value > limit else 'kept':5s}{what:32s} {value:6.3f} of {limit:6.3f}  {where}")
    over = sum(value > limit for value, limit, _ in worst.values())
    print(f"LEGS {'FAILED in ' + str(over) if over else 'kept'}")
    return over
