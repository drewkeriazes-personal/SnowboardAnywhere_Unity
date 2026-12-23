"""
Build the yeti from nothing: his parts meshed from signed distances (yeti_shape.py), skinned to the game's bones
(yeti_rig.py), his coat grown on them (yeti_fur.py), his textures drawn (yeti_textures.py), at three distances.

    blender --background --factory-startup --python tools/yeti_model/build_yeti.py [-- --quick]

Writes unity/Assets/Game/Monster/Model/Yeti.fbx (armature `Yeti`, materials Skin, Coat and Locks, the coat not on the
last distance), the three PNGs, and Source~/Yeti.blend (Unity skips the folder). Each distance is three meshes: Yeti_LOD0
(all of him but the face, always drawn), and Yeti_LOD0_Closed or Yeti_LOD0_Open, the head with its mouth shut or gaping
(yeti_mouth.py), one of the two. The locks away from the mouth are in the first, so the swap leaves them alone.

Per vertex, for the game (Monster/Resources/YetiFur.hlsl):
    colour      rgb the square root of the albedo, a the occlusion
    UV0         Locks: the lock atlas. Coat: the undercoat's strands. Skin: the hide's creases
    UV1         hair: x how far up it (0 root, 1 tip), y its length (m). Skin: x smoothness, y how much hide relief
    UV2         x a random share per lock (skin: 0), y the part it hangs on (yeti_rig.REGION) + 0.99 * snow held
Hair is skinned by its root alone, so a lock swings whole and never stretches.
"""
import json
import os
import sys
import time
from types import SimpleNamespace

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "rider_model")]
import sdf  # noqa: E402
import yeti_fur as F  # noqa: E402
import yeti_mouth as M  # noqa: E402
import yeti_poses as P  # noqa: E402
import yeti_rig as Y  # noqa: E402
import yeti_shape as S  # noqa: E402
import yeti_textures as T  # noqa: E402
from sdf import smoothstep  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
MODEL = os.path.join(REPO, "unity", "Assets", "Game", "Monster", "Model")
MATERIALS = ("Skin", "Coat", "Locks")
FLIP = np.array([-1., 1., 1.])


class Part:
    """a piece of him on one side (or the middle): its shape in its own frame, and the way from there into the model"""

    def __init__(self, name, dist, lo, hi, cell, tris, place, turn, scale, hair, weights, bare, mirror, bag=""):
        self.__dict__.update({k: v for k, v in locals().items() if k != "self"})


ARM = Y.arm_frame()
PARTS = [
    Part("body", S.body, (-2.45, -.75, -.12), (2.45, .75, 3.12), .034, (5200, 2200, 900), lambda p: p, np.eye(3), 1,
         F.body_hair, Y.body_weights, None, False),
    Part("head", S.head, (-.36, -.56, 2.66), (.36, .42, 3.68), .0105, (9000, 2200, 500), Y.head_out, np.eye(3), Y.HEAD_SCALE,
         F.head_hair, Y.head_weights, S.bare_head, False, "Closed"),
    Part("head", M.head, (-.36, -.60, 2.56), (.36, .42, 3.68), .0095, (11500, 3000, 700), Y.head_out, np.eye(3), Y.HEAD_SCALE,
         None, M.weights, None, False, "Open"),
    Part("hand", S.hand, (-.18, -.27, -.50), (.13, .17, .10), .010, (2600, 700, 160), lambda p: Y.on_arm(p * Y.HAND_SCALE, Y.WRIST), ARM,
         Y.HAND_SCALE, F.hand_hair, Y.hand_weights, S.bare_hand, True),
    Part("foot", S.foot, (-.20, -.50, -.14), (.20, .25, .24), .013, (1500, 500, 120), lambda p: p + Y.ANKLE, np.eye(3), 1,
         F.foot_hair, Y.foot_weights, S.bare_foot, True),
]


def tri_faces(q):
    return np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]) if q.shape[1] == 4 else q


def simplify(v, quads, target, mirrored):
    """collapse-decimate to about `target` triangles, the same on both sides of him where the part spans the middle"""
    me = bpy.data.meshes.new("tmp")
    me.from_pydata(v.tolist(), [], quads.tolist())
    ob = bpy.data.objects.new("tmp", me)
    bpy.context.scene.collection.objects.link(ob)
    mod = ob.modifiers.new("d", "DECIMATE")
    mod.ratio = min(1, target / (2 * len(quads)))
    mod.use_symmetry, mod.symmetry_axis = mirrored, "X"
    ev = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    ev.calc_loop_triangles()
    f = np.array([t.vertices[:] for t in ev.loop_triangles])
    co = np.array([p.co[:] for p in ev.vertices])
    for m in (me, ev):
        bpy.data.meshes.remove(m)
    a, b, c = co[f[:, 0]], co[f[:, 1]], co[f[:, 2]]
    keep = np.linalg.norm(np.cross(b - a, c - a), axis=1) > 1e-9
    return co, f[keep]


def normals(dist, v, eps=.004):
    g = np.stack([dist(v + eps * np.eye(3)[i]) - dist(v - eps * np.eye(3)[i]) for i in range(3)], 1)
    return F.unit(g)


def occlusion(dist, v, n, reach, k=1.5):
    """from the distance field: how much less room there is off the surface than on open ground"""
    ao = np.zeros(len(v))
    for i in range(1, 6):
        h = reach * i / 5
        ao += (h - dist(v + n * h)) / h * .62 ** i
    return np.clip(1 - k * ao / 1.45, .08, 1)


class Bag:
    """one level of detail being filled: vertices with everything they carry, and faces per material"""

    def __init__(self):
        self.cols = {k: [] for k in ("v", "n", "c", "uv0", "uv1", "uv2", "w")}
        self.faces, self.mats, self.count = [], [], 0

    def add(self, mat, v, n, c, uv0, uv1, uv2, w, f):
        for k, a in zip(self.cols, (v, n, c, uv0, uv1, uv2, w)):
            self.cols[k].append(np.asarray(a, dtype=np.float32))
        f = np.array(f)
        self.faces += (f + self.count).tolist()
        self.mats += [MATERIALS.index(mat)] * len(f)
        self.count += len(v)

    def tidy(self):
        """the points no face uses let go"""
        used = np.unique(np.concatenate([np.asarray(f) for f in self.faces]))
        to = np.zeros(self.count, int)
        to[used] = np.arange(len(used))
        self.cols = {k: [np.concatenate(v)[used]] for k, v in self.cols.items()}
        self.faces, self.count = [to[f].tolist() for f in self.faces], len(used)

    def both(self, mirror, mat, v, n, c, uv0, uv1, uv2, w, f):
        self.add(mat, v, n, c, uv0, uv1, uv2, w, f)
        if mirror:
            r = np.array(uv2)
            region = np.floor(r[:, 1])
            r[:, 1] += np.isin(region, (2, 4)) * 1.0
            self.add(mat, v * FLIP, n * FLIP, c, uv0, uv1, r, Y.swap_sides(w), np.asarray(f)[:, ::-1])


def outward(v, n, f):
    """the faces wound to look the way their normals point"""
    f = np.array(f)
    turn = np.cross(v[f[:, 2]] - v[f[:, 0]], v[f[:, -1]] - v[f[:, 1]])  # the diagonals: two corners may be one point
    inward = (turn * n[f].sum(1)).sum(1) < 0
    f[inward] = f[inward][:, ::-1]
    return f


def colour(rgb, ao):
    return np.column_stack([np.sqrt(np.clip(rgb, 0, 1)), ao])


SLATE, SLATE_DARK, LIP = np.array([.105, .112, .130]), np.array([.045, .048, .058]), np.array([.150, .105, .110])
MOUTH, GUM = np.array([.100, .022, .022]), np.array([.17, .045, .045])


def hide(part, p, ao):
    """the bare skin's albedo and smoothness"""
    n = len(p)
    rgb = np.tile(SLATE, (n, 1))
    smooth = np.full(n, .42)
    if part.name != "head":
        return rgb * .72, smooth
    a, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]
    front = smoothstep(-.15, -.25, y)
    gape = part.bag == "Open"
    muzzle = smoothstep(.16, .06, np.hypot(a, z - 3.05)) * front
    rgb = F._mix(rgb, np.array([.165, .168, .185]), muzzle * .7)
    rgb = F._mix(rgb, SLATE_DARK, smoothstep(.085, .035, np.hypot(a - Y.EYE[0], (z - Y.EYE[2]) * 1.2)) * front * LID_DARK)
    lip = smoothstep(.030, .018, M.lips(p)) if gape else smoothstep(.040, .022, np.abs(z - Y.mouth_z(np.minimum(a, .18)))) * smoothstep(.19, .16, a) * front
    if gape:
        inside = smoothstep(.016, .004, M.cavity(p)) * smoothstep(.0, .012, M.lips(p) - .004)
        deep = smoothstep(-.34, -.16, y)
        rgb = F._mix(rgb, F._mix(np.tile(MOUTH, (n, 1)), MOUTH * .12, deep), inside)
        gum = smoothstep(.014, .005, M.gums(p)) * smoothstep(.0, .010, M.lips(p))
        rgb, smooth = F._mix(rgb, GUM, gum), smooth + .30 * np.maximum(inside, gum)
        lip = lip * (1 - gum)
    rgb = F._mix(rgb, LIP, lip * .75)
    return rgb, smooth + (.16 * lip + .08 * muzzle) * (1 if not gape else 1 - inside)


def one_side(v, f):
    """the vertices split where the faces round them look different ways: (vertex, axis) of each, and the faces on them"""
    fn = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    key, faces = np.unique(f.ravel() * 3 + np.repeat(np.abs(fn).argmax(1), 3), return_inverse=True)
    return key // 3, key % 3, faces.reshape(-1, 3)


def laid(v, axis, size):
    """a texture laid on from the side each vertex's faces look at, `size` metres to a repeat"""
    return np.take_along_axis(v, np.array([[1, 2], [0, 2], [0, 1]])[axis], 1) / size


def on_him(part, v):
    """a part's surface points as they are stored: place, weights, the hair there, how bare, and the turn of directions"""
    n, w = normals(part.dist, v), part.weights(v)
    if part.bag != "Open":
        hair = part.hair(v, n)
        bare = np.zeros(len(v)) if part.bare is None else part.bare(v)
        return part.place(v), n, w, hair, bare, np.tile(part.turn, (len(v), 1, 1))
    # the open head is stored with its jaw turned shut; its hair is the closed head's there, off the mouth
    bind, opened = M.to_bind(part.place(v), w)
    p = Y.JAW + (bind - Y.JAW) / Y.HEAD_SCALE
    bare = M.bare(v, p)
    shut = np.linalg.inv(opened)
    hair = F.head_hair(p, F.unit(np.einsum("vij,vj->vi", shut, n)), bare)
    hair.comb = F.flat(np.einsum("vij,vj->vi", opened, hair.comb), n)
    return bind, n, w, hair, bare, shut


def turned(m, v):
    return F.unit(np.einsum("vij,vj->vi", m, v))


def add_skin(bag, part, v, f, lod):
    """the hide under the fur, the colour of the coat's roots there, and bare where it shows"""
    at, n, w, hair, bare, turn = on_him(part, v)
    ao = occlusion(part.dist, v, n, .10, 1.0) if part.name == "head" else occlusion(part.dist, v, n, .30)
    rgb, smooth = hide(part, v, ao)
    fur = np.clip(hair.length / .06, 0, 1) if part.bare is None and part.bag != "Open" else 1 - bare
    fur = np.where(hair.length > 0, fur, 0)
    # far off with no undercoat over it, the hide is the coat
    root = hair.grey[:, None] * F.TINT * (.42 if lod < 2 else .80)
    rgb = F._mix(rgb, root, smoothstep(.2, .7, fur))
    i, axis, faces = one_side(v, outward(v, n, f))  # as drawn: turned shut, the corners of the open mouth fold over
    bag.both(part.mirror, "Skin", at[i], turned(turn, n)[i], colour(rgb, ao)[i], laid(v[i], axis, .16 / part.scale),
             np.column_stack([smooth * (1 - fur) + .05 * fur, 1 - fur])[i],
             np.column_stack([np.zeros(len(v)), hair.region + .99 * hair.snow * (fur > .5)])[i], w[i], faces)


def add_coat(bag, part, v, f, layers):
    """the undercoat: copies of the hide pushed out along the combed hair, each knowing its height."""
    at, n, w, hair, _, turn = on_him(part, v)
    f = f[(hair.length > 0)[f].all(1) & (hair.under[f].max(1) > .004)]
    i, axis, faces = one_side(v, f)
    uv = laid(v[i], axis, .34 / part.scale)
    ao = occlusion(part.dist, v, n, .30)[i]
    nn, comb, under = turned(turn, n)[i], turned(turn, hair.comb)[i], hair.under[i][:, None]
    shade = colour(hair.grey[i][:, None] * F.TINT, ao)
    snow = np.column_stack([np.zeros(len(i)), hair.region[i] + .99 * hair.snow[i]])
    def shell(t):
        lean = t * t * .9
        return at[i] + (nn * (t * (1 - .25 * lean)) + comb * lean) * under * part.scale

    if part.name in ("body", "head"):  # none of it over the lips
        ends = np.concatenate([shell(1 / layers)[faces], shell(1)[faces]], 1)
        share = w[i][faces].mean(1)
        share /= share.sum(1, keepdims=True)
        blocked = np.zeros(len(faces), bool)
        if part.bag != "Open":
            blocked |= in_mouth(ends, share, 0, SHUT_POSES, False, slack=-.010)
        if part.bag == "Open":
            blocked |= in_mouth(ends, share, 0, OPEN_POSES, True, slack=-.010)
        faces = faces[~blocked]
    for k in range(layers):
        t = (k + 1) / layers
        pos = shell(t)
        bag.both(part.mirror, "Coat", pos, nn, shade, uv, np.column_stack([np.full(len(i), t), under[:, 0]]), snow, w[i], faces)


def drawn(p):
    """a point of the model in the head's drawing frame"""
    return Y.JAW + (p - Y.JAW) / Y.HEAD_SCALE


def whole(head):
    """him in one distance, near enough, for the locks to lie on: body and head"""
    def dist(p):
        d = S.body(p)
        near = (p[:, 2] > 2.4) & (np.abs(p[:, 0]) < .6)
        if near.any():
            d[near] = np.minimum(d[near], head(drawn(p[near])) * Y.HEAD_SCALE)
        return d
    return dist


SHUT_POSES = ("stand", "seated", "sip", "leaning")
OPEN_POSES = ("chase", "chase2", "roar_low", "roar", "eat", "eatwide")


def in_mouth(points, weights, sag, poses, wide, ahead=.66, slack=0):
    """which of (k, m, 3) points, k rigid pieces with their weights, stand in his mouth or across it in any of the poses"""
    out = np.zeros(len(points), bool)
    for name in poses:
        m = P.skin_of(name)
        way = np.einsum("kb,bij->kij", weights, m)
        q = np.einsum("kij,kmj->kmi", way[:, :3, :3], points) + way[:, None, :3, 3]
        for s in (0, sag):  # as grown, and hanging
            local = []
            for bone in ("Head", "Jaw"):
                back = np.linalg.inv(m[Y.INDEX[bone]])
                local.append(drawn((q - np.array([0, 0, 1.]) * s) @ back[:3, :3].T + back[:3, 3]))
            out |= M.crossing(*local, wide, ahead, slack).any(1)
    return out


LOCK_LODS = ((3, 3, 1.0), (3, 2, 1.62), (2, 2, 2.45))  # segments, columns, width
SPACING = .62  # a lock's share of its own width between it and the next
TRIMS = (1, .72, .5, .34)  # how far a lock in the way of the mouth is cut back before it goes


def add_locks(bags, part, v, f, rnd):
    count = {"body": 90000, "head": 26000, "hand": 3500, "foot": 3500}[part.name]
    p, _ = F.scatter(v, f, count, rnd)
    p = sdf._project(part.dist, p, .02, 2)
    at, _, w, hair, _, turn = on_him(part, p)
    n = normals(part.dist, p, .012)
    grown = hair.length > .02
    if part.name == "body":  # nothing grows inside the head or the hands
        grown &= (S.head(drawn(p)) > .01) & (Y.along_arm(p) < 1.88) & (p[:, 2] > .06)
    if part.name == "head":
        grown &= S.body(part.place(p)) > -.02
    if part.name == "foot":
        grown &= p[:, 2] < .10
    if part.name == "hand":
        grown &= p[:, 2] < .03
    # what the two heads share grows once, on the closed one, and is always drawn
    moves = w[:, [Y.INDEX[b] for b in ("Jaw", "LipLow", "LipUp", "LCorner", "RCorner")]].sum(1) > .01
    other = {"Closed": M.head, "Open": S.head}.get(part.bag)
    own = moves | (np.abs(other(p)) > .003) if other else np.zeros(len(p), bool)
    if part.bag == "Open":
        grown &= own
    width = F.lock_width(hair.length)
    radius = np.where(grown, width * SPACING * (1.0 if part.name == "body" else .92), 0)
    where, level = F.spread(part.place(p), radius)
    dist = whole(part.dist if part.name == "head" else S.head) if part.name in ("body", "head") else (lambda q: np.full(len(q), 1.0))
    for lod, sets in enumerate(bags):
        i = where[level <= 2 - lod]
        segs, columns, wide = LOCK_LODS[lod]
        sub = F.Hair(*(getattr(hair, k)[i] for k in ("length", "comb", "lift", "grey", "snow", "region", "under")))
        root, nn, back = part.place(p[i]), n[i], turn[i]
        if part.bag != "Open":
            nn, sub.comb = nn @ part.turn.T, sub.comb @ part.turn.T
        k = len(i)

        def lock(trim):
            """every lock grown at a share of its length, as it is stored"""
            local = np.random.default_rng(100)
            cut = F.Hair(**{**sub.__dict__, "length": sub.length * trim})
            co, no, uv, t, L = F.grow(root, nn, cut, dist, segs, wide, local, columns, F.lock_width(sub.length))
            if part.bag == "Open":
                co = np.einsum("kij,kscj->ksci", back, co - root[:, None, None]) + at[i][:, None, None]
                no = np.einsum("kij,kscj->ksci", back, no)
            return co, no, uv, t, L

        local = np.random.default_rng(200)
        one = local.uniform(0, 1, k)
        ao = np.maximum(occlusion(dist, root, nn, .35, 1.1), .38) if part.name in ("body", "head") else np.full(k, .8)
        grey = sub.grey * np.exp(local.normal(0, .16, k))
        warm = local.normal(0, .018, k)[:, None] * np.array([1, .2, -1])
        shade = colour(grey[:, None] * (F.TINT + warm), ao)
        held = np.column_stack([one, sub.region + .99 * np.clip(sub.snow, 0, 1)])

        def put(bag, pick, made):
            co, no, uv, t, L = (a[pick] for a in made)
            m = int(pick.sum())
            if m:
                rep = lambda a: np.repeat(a, (segs + 1) * columns, axis=0)
                bag.both(part.mirror, "Locks", co.reshape(-1, 3), no.reshape(-1, 3), rep(shade[pick]), uv.reshape(-1, 2),
                         np.column_stack([t.ravel(), rep(L)]), rep(held[pick]), rep(w[i][pick]), F.card_faces(m, segs, columns))

        full = lock(1)
        if part.name not in ("body", "head"):
            put(sets[""], np.ones(k, bool), full)
            continue
        hits = lambda made, poses, gape: in_mouth(made[0].reshape(k, -1, 3), w[i], (made[3] ** 2 * made[4][:, None, None] * .42).reshape(k, -1, 1), poses, gape)
        shut, gape = hits(full, SHUT_POSES, False), hits(full, OPEN_POSES, True)
        apart = shut | gape | own[i]
        if part.bag != "Open":
            put(sets[""], ~apart, full)
        for name, poses, wide_open in (("Closed", SHUT_POSES, False), ("Open", OPEN_POSES, True)):
            if part.bag not in ("", name) and not (part.bag == "Closed" and name == "Open"):
                continue
            left = apart & ~own[i] if part.bag == "Closed" and name == "Open" else apart.copy()
            for trim in TRIMS:
                made = lock(trim)
                fits = left & ~hits(made, poses, wide_open)
                put(sets[name], fits, made)
                left &= ~fits


def clear_of_mouth(v, f, ahead):
    """
    the body's points, and its faces by where they may be drawn: (always, only with the closed head). What lies inside the
    skull is never seen, and the chest where the dropped jaw goes would stand in the open mouth
    """
    for _ in range(3):  # finer round the mouth, so no more goes than is in the way
        near = _in_way(v, f, ahead)[1]
        a, b, c = f[near].T
        k = len(v) + np.arange(len(a) * 3).reshape(3, -1)
        v = np.concatenate([v, (v[a] + v[b]) / 2, (v[b] + v[c]) / 2, (v[c] + v[a]) / 2])
        f = np.concatenate([f[~near], *(np.stack(t, 1) for t in ((a, k[0], k[2]), (k[0], b, k[1]), (k[2], k[1], c), (k[0], k[1], k[2])))])
    buried, gape = _in_way(v, f, ahead)
    return v, f[~buried & ~gape], f[~buried & gape]


def _in_way(v, f, ahead):
    share = np.array([[1, 0, 0], [0, 1, 0], [0, 0, 1], [.5, .5, 0], [0, .5, .5], [.5, 0, .5], [1 / 3] * 3])
    pts = np.einsum("sk,fkj->fsj", share, v[f])
    buried = (S.head(drawn(pts.reshape(-1, 3))).reshape(len(f), -1) < -.012).all(1)
    w = Y.body_weights(v)[f].mean(1)
    gape = in_mouth(pts, w / w.sum(1, keepdims=True), 0, OPEN_POSES, True, ahead)
    return buried, gape & ~buried


# ---- eyes, lids, teeth, tongue, claws ----

def ball(r, rings, sides, fr=0.0, to=1.0):
    """a sphere's rings about -y (the front pole first): verts, normals, faces, angle from the pole"""
    a = np.linspace(fr, to, rings + 1) * np.pi
    s = np.linspace(0, 2 * np.pi, sides, endpoint=False)
    A, B = np.meshgrid(a, s, indexing="ij")
    n = np.stack([np.sin(A) * np.cos(B), -np.cos(A), np.sin(A) * np.sin(B)], -1).reshape(-1, 3)
    f = [(i * sides + j, i * sides + (j + 1) % sides, (i + 1) * sides + (j + 1) % sides, (i + 1) * sides + j) for i in range(rings) for j in range(sides)]
    f = np.array(f)[:, [0, 1, 2, 0, 2, 3]].reshape(-1, 3)
    pole = A.ravel()
    for end, first in ((0, 0), (np.pi, rings * sides)):  # a pole is one point
        f = np.where(np.isclose(pole[f], end), first, f)
    f = f[(f[:, 0] != f[:, 1]) & (f[:, 1] != f[:, 2]) & (f[:, 2] != f[:, 0])]
    return n * r, n, f, pole


def stick(a, b, r, sides, rings, blunt=.15):
    """a tapering cone curved from a to b (a tooth, a claw)"""
    a, b = np.asarray(a, float), np.asarray(b, float)
    d = F.unit(b - a)
    u = F.unit(np.cross(d, [0.3, .1, 1] if abs(d[2]) < .9 else [1, 0, 0]))
    w = np.cross(d, u)
    s = np.linspace(0, 2 * np.pi, sides, endpoint=False)
    v, n = [], []
    for i in range(rings + 1):
        t = i / rings
        rr = r * (1 - (1 - blunt) * t ** 1.7) if i < rings else r * .06
        ring = np.cos(s)[:, None] * u + np.sin(s)[:, None] * w
        v.append(a + (b - a) * min(t, 1) + ring * rr)
        n.append(F.unit(ring + d * (.4 + .6 * t)))
    f = [(i * sides + j, i * sides + (j + 1) % sides, (i + 1) * sides + (j + 1) % sides, (i + 1) * sides + j) for i in range(rings) for j in range(sides)]
    return np.concatenate(v), np.concatenate(n), np.array(f)


EYE_R = .0405
LID_DARK = .35  # how far the hide round the eyes goes to the dark slate


def plain(bag, mirror, v, n, rgb, smooth, relief, w, f, ao=None, region=1):
    k, f = len(v), outward(v, n, f)
    rgb = np.broadcast_to(rgb, (k, 3))
    bag.both(mirror, "Skin", v, n, colour(rgb, np.ones(k) if ao is None else ao), v[:, [0, 2]] / .16,
             np.column_stack([np.broadcast_to(smooth, k), np.full(k, relief)]), np.column_stack([np.zeros(k), np.full(k, float(region))]), w, f)


def lid_colour(p, e):
    """a lid's hide at life size, `e` the way up it from its edge: the face's own round the eye, and a dark rim at the edge"""
    rgb, _ = hide(SimpleNamespace(name="head", bag="Closed"), np.column_stack([p[:, 0], np.full(len(p), -.30), p[:, 2]]), None)
    return F._mix(rgb, SLATE_DARK * .6, np.exp(-(e / .05) ** 2))


def add_eyes(bag, lod):
    at, r = Y.head_out(Y.EYE), EYE_R * Y.HEAD_SCALE
    if lod == 2:
        return
    v, n, f, a = ball(1, (16, 7)[lod], (24, 12)[lod], 0, .62)
    deg = np.degrees(a)
    amber = F._mix(np.tile([.62, .235, .030], (len(v), 1)), np.array([.30, .085, .012]), smoothstep(16, 27, deg))
    rgb = np.where((deg < 9.5)[:, None], .004, amber)
    rgb = F._mix(rgb, np.array([.030, .016, .010]), smoothstep(26.5, 30, deg))     # the ring round the iris
    rgb = F._mix(rgb, np.array([.36, .27, .20]), smoothstep(31, 37, deg))          # not white: a gorilla's is brown
    rgb = F._mix(rgb, np.array([.10, .06, .05]), smoothstep(45, 70, deg))
    cornea = 1 + .055 * smoothstep(34, 10, deg)
    plain(bag, True, at + v * (r * cornea)[:, None], n, rgb, .55, 0, Y.rigid(len(v), "LEye"), f)
    # one light in both eyes, on the same side of each high in what the lids leave of the
    # iris, clear of the pupil; the hide's own gloss gives none
    k = 8
    s = np.linspace(0, 2 * np.pi, k, endpoint=False)
    for sx, bone in ((1, "LEye"), (-1, "REye")):
        c = F.unit(np.array([[-np.sin(np.radians(12)), -1, np.sin(np.radians(6))]]))[0]
        u = F.unit(np.cross(c, [0, 0, 1.]))
        disc = c + .050 * (np.cos(s)[:, None] * u + np.sin(s)[:, None] * np.cross(u, c))
        disc = np.concatenate([c[None], disc]) * r * 1.058
        plain(bag, False, at * [sx, 1, 1] + disc, np.tile(c, (k + 1, 1)), np.array([.95, .95, .92]), .3, 0, Y.rigid(k + 1, bone),
              [(0, 1 + i, 1 + (i + 1) % k) for i in range(k)])
    # lids: caps of a slightly larger ball, turned about the eye by their own bones; modelled half open
    for bone, up in (("LLidUp", 1), ("LLidLow", -1)):
        rings, sides = ((8, 18), (4, 8))[lod]
        e = np.linspace(0, 1, rings + 1)
        s = np.linspace(-1, 1, sides + 1)
        E_, S_ = np.meshgrid(e, s, indexing="ij")
        yaw = S_ * np.radians(80)
        edge = np.radians(30 if up > 0 else 22) * np.maximum(1 - (S_ / .86) ** 2, -.12) - np.radians(4) * S_ * up  # an almond once turned
        pitch = edge + E_ * np.radians(95)
        thick = 1.060 + .035 * np.exp(-(E_ / .10) ** 2)
        d = np.stack([np.sin(yaw) * np.cos(pitch * .9), -np.cos(yaw) * np.cos(pitch), up * np.sin(pitch)], -1).reshape(-1, 3)
        d = F.unit(d)
        # it swells into the hide round it, so the two meet at a slant instead of a step
        off = np.degrees(np.arccos(np.clip(-d[:, 1], -1, 1)))
        swell = .17 * smoothstep(22, 62, off)
        # and is lit as the face is, not as a ball
        lit = F.unit(F._mix(d, np.array([.15, -1, .25]), .7 * smoothstep(0, .25, E_.ravel()) * smoothstep(80, 55, off)))
        ff = np.array([(i * (sides + 1) + j, i * (sides + 1) + j + 1, (i + 1) * (sides + 1) + j + 1, (i + 1) * (sides + 1) + j)
                       for i in range(rings) for j in range(sides)])
        ff = ff if up > 0 else ff[:, ::-1]
        crease = 1 - .25 * np.exp(-((E_.ravel() - .30) / .06) ** 2)
        plain(bag, True, at + d * (r * (thick.ravel() + swell))[:, None], lit, lid_colour(Y.EYE + d * EYE_R, E_.ravel()), .42, 1, Y.rigid(len(d), bone), ff[:, ::-1], ao=crease)


def add_extras(sets, lod):
    bag, gape = sets[""], sets["Open"]
    add_eyes(bag, lod)
    sides, rings = ((8, 5), (5, 3), (4, 1))[lod]
    up, low = M.teeth()
    ivory, root = np.array([.62, .53, .37]), np.array([.30, .20, .11])
    for side, (rows, bone) in enumerate(((up, "Head"), (low, "Jaw"))):
        for i, (a, b, r) in enumerate(rows):
            if lod == 2 and i not in (4, 5):
                continue
            v, n, f = stick(Y.head_out(a), Y.head_out(b), r * Y.HEAD_SCALE, sides, rings, .35)
            t = np.repeat(np.linspace(0, 1, rings + 1), sides)
            plain(gape, False, v, n, F._mix(np.tile(root, (len(v), 1)), ivory, smoothstep(0, .45, t)), .72, 0, Y.rigid(len(v), bone), f)
    if lod < 2:  # tongue: a flattened ball on the jaw, grooved, its tip lifted
        size = np.array([.066, .118, .022])
        v, n, f, _ = ball(1, (12, 6)[lod], (16, 8)[lod])
        n = F.unit(n / size)
        v = v * size
        v[:, 2] += .010 * smoothstep(-.02, -.118, v[:, 1]) - .007 * np.exp(-(v[:, 0] / .014) ** 2) * (n[:, 2] > 0)
        rgb = F._mix(np.tile([.27, .075, .078], (len(v), 1)), np.array([.05, .012, .012]), smoothstep(-.02, .095, v[:, 1]))
        plain(gape, False, Y.head_out(v + [0, -.245, 2.958]), n, rgb, .62, .5, Y.rigid(len(v), "Jaw"), f)
        for a, b, r in S.claws():
            v, n, f = stick(np.array(a) * Y.HAND_SCALE, np.array(b) * Y.HAND_SCALE, r * Y.HAND_SCALE, sides, rings, .25)
            bone = "LThumb" if a[1] < -.15 else "LTips"
            plain(bag, True, Y.on_arm(v, Y.WRIST), n @ ARM.T, np.array([.032, .030, .032]), .68, 0, Y.rigid(len(v), bone), f, region=2)
        for a, b, r in S.toenails():
            v, n, f = stick(a, b, r, sides, rings, .35)
            plain(bag, True, v + Y.ANKLE, n, np.array([.032, .030, .032]), .62, 0, Y.rigid(len(v), "LToes"), f, region=4)


# ---- into Blender and out to Unity ----

def materials():
    return [bpy.data.materials.new(n) for n in MATERIALS]


def armature():
    arm = bpy.data.armatures.new("Yeti")
    rig = bpy.data.objects.new("Yeti", arm)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, (parent, at) in Y.BONES.items():
        b = arm.edit_bones.new(name)
        b.head, b.tail = at, at + np.array([0, 0, .08])
        b.parent = arm.edit_bones[parent] if parent else None
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def to_object(name, bag, rig, mats):
    c = {k: np.concatenate(v) for k, v in bag.cols.items()}
    me = bpy.data.meshes.new(name)
    me.from_pydata(c["v"].tolist(), [], bag.faces)
    for m in mats:
        me.materials.append(m)
    me.polygons.foreach_set("material_index", bag.mats)
    me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    loops = np.empty(len(me.loops), int)
    me.loops.foreach_get("vertex_index", loops)
    for k in ("uv0", "uv1", "uv2"):
        me.uv_layers.new(name=k.upper()).data.foreach_set("uv", c[k][loops].ravel())
    col = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    col.data.foreach_set("color", c["c"].ravel())
    me.normals_split_custom_set_from_vertices(c["n"].tolist())
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = rig
    ob.modifiers.new("Armature", "ARMATURE").object = rig
    for i, bone in enumerate(Y.NAMES):
        w = c["w"][:, i]
        on = np.nonzero(w > .002)[0]
        g = ob.vertex_groups.new(name=bone)
        for j in on:
            g.add([int(j)], float(w[j]), "REPLACE")
    return ob


def keep_arrays(bags):
    """what render_yeti.py poses and draws, out of git"""
    folder = os.path.join(REPO, "docs", "compare", "yeti-model")
    os.makedirs(folder, exist_ok=True)
    for name, b in bags.items():
        f = np.array([list(x) + [x[-1]] * (4 - len(x)) for x in b.faces])
        np.savez(os.path.join(folder, f"{name}.npz"), faces=f, mats=b.mats, **{k: np.concatenate(v) for k, v in b.cols.items()})


def export(rig, meshes):
    for o in bpy.context.scene.objects:
        o.select_set(o is rig or o in meshes)
    bpy.context.view_layer.objects.active = rig
    path = os.path.join(MODEL, "Yeti.fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False, mesh_smooth_type="OFF", use_triangles=True, use_tspace=False,
        colors_type="LINEAR", add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X", bake_anim=False, path_mode="STRIP")
    return path


COAT_LAYERS = (8, 4, 0)


def main():
    t0 = time.time()
    quick = "--quick" in sys.argv
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.armatures):
        for item in list(coll):
            coll.remove(item)
    os.makedirs(os.path.join(MODEL, "Source~"), exist_ok=True)
    if not quick:
        T.write_all(MODEL)
    bags = [{k: Bag() for k in ("", "Closed", "Open")} for _ in range(3)]
    for part in PARTS:
        v, q = sdf.surface_nets(part.dist, part.lo, part.hi, part.cell * (1.3 if quick else 1), relax=3)
        dense = tri_faces(q)
        for lod, sets in enumerate(bags):
            for add, share in ((add_skin, 1), (add_coat, .42 if part.name != "head" else .22)):
                if add is add_coat and not COAT_LAYERS[lod]:
                    continue
                sv, sf = simplify(v, q, part.tris[lod] * share, not part.mirror)
                last = lod if add is add_skin else COAT_LAYERS[lod]
                if part.name == "body":
                    sv, sf, shut_only = clear_of_mouth(sv, sf, .47 if add is add_skin else .50)
                    if len(shut_only):
                        add(sets["Closed"], part, sv, shut_only, last)
                add(sets[part.bag], part, sv, sf, last)
        add_locks(bags, part, v, dense, np.random.default_rng(5))
        print(f"{part.name} {part.bag} {time.time() - t0:.0f}s", flush=True)
    for lod, sets in enumerate(bags):
        add_extras(sets, lod)
        for b in sets.values():
            b.tidy()
    rig, mats = armature(), materials()
    made = {f"Yeti_LOD{i}" + (f"_{k}" if k else ""): b for i, sets in enumerate(bags) for k, b in sets.items()}
    obs = [to_object(name, b, rig, mats) for name, b in made.items()]
    fbx = export(rig, obs)
    keep_arrays(made)
    for o in obs[2:]:
        o.hide_render = True
        o.hide_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(MODEL, "Source~", "Yeti.blend"), compress=True)
    tris = {o.name: {m: int(sum(len(p.vertices) - 2 for p in o.data.polygons if p.material_index == i)) for i, m in enumerate(MATERIALS)} for o in obs}
    print("@@JSON@@" + json.dumps(dict(tris=tris, verts={o.name: len(o.data.vertices) for o in obs},
                                       fbx_mb=round(os.path.getsize(fbx) / 1e6, 1), seconds=round(time.time() - t0))))


if __name__ == "__main__":
    main()
