"""
Build the yeti from nothing: his parts meshed from signed distances (yeti_shape.py), skinned to the game's bones
(yeti_rig.py), his coat grown on them (yeti_fur.py), his textures drawn (yeti_textures.py), at three distances.

    blender --background --factory-startup --python tools/yeti_model/build_yeti.py [-- --quick]

Writes unity/Assets/Game/Monster/Model/Yeti.fbx (armature `Yeti`; Yeti_LOD0 to 2, each with the materials Skin, Coat,
Locks, the coat not on the last), the three PNGs, and Source~/Yeti.blend (Unity skips the folder).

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

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "rider_model")]
import sdf  # noqa: E402
import yeti_fur as F  # noqa: E402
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

    def __init__(self, name, dist, lo, hi, cell, tris, place, turn, scale, hair, weights, bare, mirror):
        self.__dict__.update({k: v for k, v in locals().items() if k != "self"})


ARM = Y.arm_frame()
PARTS = [
    Part("body", S.body, (-2.45, -.75, -.12), (2.45, .75, 3.12), .034, (5200, 2200, 900), lambda p: p, np.eye(3), 1,
         F.body_hair, Y.body_weights, None, False),
    Part("head", S.head, (-.36, -.56, 2.66), (.36, .42, 3.68), .0105, (9000, 2200, 500), Y.head_out, np.eye(3), Y.HEAD_SCALE,
         F.head_hair, Y.head_weights, S.bare_head, False),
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
        turn = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
        inward = (turn * n[f].sum(1)).sum(1) < 0  # every face wound to look the way its normals point
        if mat == "Skin":
            f[inward] = f[inward][:, ::-1]
        self.faces += (f + self.count).tolist()
        self.mats += [MATERIALS.index(mat)] * len(f)
        self.count += len(v)

    def both(self, mirror, mat, v, n, c, uv0, uv1, uv2, w, f):
        self.add(mat, v, n, c, uv0, uv1, uv2, w, f)
        if mirror:
            r = np.array(uv2)
            region = np.floor(r[:, 1])
            r[:, 1] += np.isin(region, (2, 4)) * 1.0
            self.add(mat, v * FLIP, n * FLIP, c, uv0, uv1, r, Y.swap_sides(w), np.asarray(f)[:, ::-1])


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
    m = z - Y.mouth_z(np.minimum(a, .18))
    muzzle = smoothstep(.16, .06, np.hypot(a, z - 3.05)) * front
    rgb = F._mix(rgb, np.array([.165, .168, .185]), muzzle * .7)
    rgb = F._mix(rgb, SLATE_DARK, smoothstep(.075, .035, np.hypot(a - Y.EYE[0], (z - Y.EYE[2]) * 1.2)) * front * .8)
    lip = smoothstep(.040, .022, np.abs(m)) * smoothstep(.19, .16, a) * front
    rgb = F._mix(rgb, LIP, lip * .75)
    smooth = smooth + .16 * lip + .08 * muzzle
    inside = (np.abs(m) < .055) & (S.head(p * [1, 1, 1]) > -.02) & (y > -.415 + .9 * a * a) & (y < -.03) & (a < .165) & (ao < .62)
    rgb[inside], smooth[inside] = MOUTH, .70
    return rgb, smooth


def add_skin(bag, part, v, f, lod):
    """the hide under the fur, the colour of the coat's roots there, and bare where it shows"""
    n = normals(part.dist, v)
    ao = occlusion(part.dist, v, n, .10, 1.0) if part.name == "head" else occlusion(part.dist, v, n, .30)
    hair = part.hair(v, n)
    rgb, smooth = hide(part, v, ao)
    fur = np.clip(hair.length / .06, 0, 1) if part.bare is None else 1 - part.bare(v)
    fur = np.where(hair.length > 0, fur, 0)
    # far off with no undercoat over it, the hide is the coat
    root = hair.grey[:, None] * F.TINT * (.42 if lod < 2 else .80)
    rgb = F._mix(rgb, root, smoothstep(.2, .7, fur))
    m = part.place(v)
    flat_uv = v[:, [0, 2]] if part.name == "head" else v[:, [1, 2]]
    side = np.abs(n[:, 1]) < .55 if part.name == "head" else np.abs(n[:, 0]) < .55
    flat_uv = np.where(side[:, None], v[:, [1, 2]] if part.name == "head" else v[:, [0, 2]], flat_uv)
    bag.both(part.mirror, "Skin", m, n @ part.turn.T, colour(rgb, ao), flat_uv * part.scale / .16,
             np.column_stack([smooth * (1 - fur) + .05 * fur, 1 - fur]),
             np.column_stack([np.zeros(len(v)), hair.region + .99 * hair.snow * (fur > .5)]), part.weights(v), f)


def add_coat(bag, part, v, f, layers):
    """the undercoat: copies of the hide pushed out along the combed hair, each knowing its height"""
    n = normals(part.dist, v)
    hair = part.hair(v, n)
    grown = (hair.length > 0)[f].all(1) & (hair.under[f].max(1) > .004)
    f = f[grown]
    # the strands' texture laid from the side each face looks at, so it is one size all over
    fn = F.unit(np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]))
    axis = np.abs(fn).argmax(1)
    key = f.ravel() * 3 + np.repeat(axis, 3)
    keys, inv = np.unique(key, return_inverse=True)
    i, ax = keys // 3, keys % 3
    pick = np.array([[1, 2], [0, 2], [0, 1]])[ax]
    uv = np.take_along_axis(v[i], pick, 1) * part.scale / .34
    ao = occlusion(part.dist, v, n, .30)[i]
    m, nn, comb = part.place(v)[i], n[i] @ part.turn.T, hair.comb[i] @ part.turn.T
    w, under = part.weights(v)[i], hair.under[i][:, None]
    grey = hair.grey[i][:, None] * F.TINT
    faces = inv.reshape(-1, 3)
    snow = np.column_stack([np.zeros(len(i)), hair.region[i] + .99 * hair.snow[i]])
    for k in range(layers):
        t = (k + 1) / layers
        lean = t * t * .9
        pos = m + (nn * (t * (1 - .25 * lean)) + comb * lean) * under * part.scale
        bag.both(part.mirror, "Coat", pos, nn, colour(grey, ao), uv - 0 * t, np.column_stack([np.full(len(i), t), under[:, 0]]), snow, w, faces)


def whole(p):
    """him in one distance, near enough, for the locks to lie on: body and head"""
    q = Y.JAW + (p - Y.JAW) / Y.HEAD_SCALE
    d = S.body(p)
    near = (p[:, 2] > 2.5) & (np.abs(p[:, 0]) < .6)
    if near.any():
        d[near] = np.minimum(d[near], S.head(q[near]) * Y.HEAD_SCALE)
    return d


LOCK_LODS = ((3, 3, 1.0), (3, 2, 1.62), (2, 2, 2.45))  # segments, columns, width
SPACING = .62  # a lock's share of its own width between it and the next


def add_locks(bags, part, v, f, rnd):
    count = {"body": 90000, "head": 26000, "hand": 3500, "foot": 3500}[part.name]
    p, _ = F.scatter(v, f, count, rnd)
    p = sdf._project(part.dist, p, .02, 2)
    n = normals(part.dist, p, .012)
    hair = part.hair(p, n)
    grown = hair.length > .02
    if part.name == "body":  # nothing grows inside the head or the hands
        grown &= (S.head(Y.JAW + (p - Y.JAW) / Y.HEAD_SCALE) > .01) & (Y.along_arm(p) < 1.88) & (p[:, 2] > .06)
    if part.name == "head":
        grown &= S.body(part.place(p)) > -.02
    if part.name == "foot":
        grown &= p[:, 2] < .10
    if part.name == "hand":
        grown &= p[:, 2] < .03
    width = F.lock_width(hair.length)
    radius = np.where(grown, width * SPACING * (1.0 if part.name == "body" else .92), 0)
    where, level = F.spread(part.place(p), radius)
    for lod, bag in enumerate(bags):
        i = where[level <= 2 - lod]
        segs, columns, wide = LOCK_LODS[lod]
        sub = F.Hair(*(getattr(hair, k)[i] for k in ("length", "comb", "lift", "grey", "snow", "region", "under")))
        sub.comb = sub.comb @ part.turn.T
        local = np.random.default_rng(100 + lod * 0)
        root, nn = part.place(p[i]), n[i] @ part.turn.T
        dist = whole if part.name in ("body", "head") else (lambda q: np.full(len(q), 1.0))
        co, no, uv, t, L = F.grow(root, nn, sub, dist, segs, wide, local, columns)
        k = len(i)
        own = local.uniform(0, 1, k)
        ao = np.maximum(occlusion(whole, root, nn, .35, 1.1), .38) if part.name in ("body", "head") else np.full(k, .8)
        grey = sub.grey * np.exp(local.normal(0, .16, k))
        warm = local.normal(0, .018, k)[:, None] * np.array([1, .2, -1])
        rgb = grey[:, None] * (F.TINT + warm)
        rep = lambda a: np.repeat(a, (segs + 1) * columns, axis=0)
        w = part.weights(p[i])
        bag.both(part.mirror, "Locks", co.reshape(-1, 3), no.reshape(-1, 3), rep(colour(rgb, ao)), uv.reshape(-1, 2),
                 np.column_stack([t.ravel(), rep(L)]), np.column_stack([rep(own), rep(sub.region + .99 * np.clip(sub.snow, 0, 1))]),
                 rep(w), F.card_faces(k, segs, columns))


# ---- eyes, lids, teeth, tongue, claws ----

def ball(r, rings, sides, fr=0.0, to=1.0):
    """a sphere's rings about -y (the front pole first): verts, normals, faces, angle from the pole"""
    a = np.linspace(fr, to, rings + 1) * np.pi
    s = np.linspace(0, 2 * np.pi, sides, endpoint=False)
    A, B = np.meshgrid(a, s, indexing="ij")
    n = np.stack([np.sin(A) * np.cos(B), -np.cos(A), np.sin(A) * np.sin(B)], -1).reshape(-1, 3)
    f = [(i * sides + j, i * sides + (j + 1) % sides, (i + 1) * sides + (j + 1) % sides, (i + 1) * sides + j) for i in range(rings) for j in range(sides)]
    return n * r, n, np.array(f), A.ravel()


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
        rr = r * (1 - (1 - blunt) * t ** 1.7) if i < rings else r * .02
        ring = np.cos(s)[:, None] * u + np.sin(s)[:, None] * w
        v.append(a + (b - a) * min(t, 1) + ring * rr)
        n.append(F.unit(ring + d * (.4 + .6 * t)))
    f = [(i * sides + j, i * sides + (j + 1) % sides, (i + 1) * sides + (j + 1) % sides, (i + 1) * sides + j) for i in range(rings) for j in range(sides)]
    return np.concatenate(v), np.concatenate(n), np.array(f)


EYE_R = .0405


def plain(bag, mirror, v, n, rgb, smooth, relief, w, f, ao=None, region=1):
    k = len(v)
    rgb = np.broadcast_to(rgb, (k, 3))
    bag.both(mirror, "Skin", v, n, colour(rgb, np.ones(k) if ao is None else ao), v[:, [0, 2]] / .16,
             np.column_stack([np.broadcast_to(smooth, k), np.full(k, relief)]), np.column_stack([np.zeros(k), np.full(k, float(region))]), w, f)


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
    plain(bag, True, at + v * (r * cornea)[:, None], n, rgb, .93, 0, Y.rigid(len(v), "LEye"), f)
    # lids: caps of a slightly larger ball, turned about the eye by their own bones; modelled half open
    for bone, up in (("LLidUp", 1), ("LLidLow", -1)):
        rings, sides = ((8, 18), (4, 8))[lod]
        e = np.linspace(0, 1, rings + 1)
        s = np.linspace(-1, 1, sides + 1)
        E_, S_ = np.meshgrid(e, s, indexing="ij")
        yaw = S_ * np.radians(80)
        edge = np.radians(24 if up > 0 else 26) * (1 - .55 * S_ ** 2) - np.radians(5) * S_ * up
        pitch = edge + E_ * np.radians(95)
        thick = 1.060 + .035 * np.exp(-(E_ / .10) ** 2)
        d = np.stack([np.sin(yaw) * np.cos(pitch * .9), -np.cos(yaw) * np.cos(pitch), up * np.sin(pitch)], -1).reshape(-1, 3)
        d = F.unit(d)
        ff = np.array([(i * (sides + 1) + j, i * (sides + 1) + j + 1, (i + 1) * (sides + 1) + j + 1, (i + 1) * (sides + 1) + j)
                       for i in range(rings) for j in range(sides)])
        ff = ff if up > 0 else ff[:, ::-1]
        crease = 1 - .5 * np.exp(-((E_.ravel() - .30) / .06) ** 2)
        plain(bag, True, at + d * (r * thick.ravel())[:, None], d, SLATE * .62, .45, .6, Y.rigid(len(d), bone), ff[:, ::-1], ao=crease)


def add_extras(bag, lod):
    add_eyes(bag, lod)
    sides, rings = ((8, 5), (5, 3), (4, 1))[lod]
    up, low = S.teeth()
    ivory, root = np.array([.62, .53, .37]), np.array([.30, .20, .11])
    for side, (rows, bone) in enumerate(((up, "Head"), (low, "Jaw"))):
        for i, (a, b, r) in enumerate(rows):
            if lod == 2 and i not in (4, 5):
                continue
            v, n, f = stick(Y.head_out(a), Y.head_out(b), r * Y.HEAD_SCALE, sides, rings, .35)
            t = np.repeat(np.linspace(0, 1, rings + 1), sides)
            plain(bag, False, v, n, F._mix(np.tile(root, (len(v), 1)), ivory, smoothstep(0, .45, t)), .72, 0, Y.rigid(len(v), bone), f)
    if lod < 2:  # tongue: a flattened ball on the jaw
        v, n, f, _ = ball(1, (12, 6)[lod], (16, 8)[lod])
        v = v * [.070, .145, .024]
        v[:, 2] += .012 * np.cos(v[:, 0] / .07 * 3.1) * -.6 - .02 * (v[:, 1] / .145) ** 2
        n = F.unit(n / [.070, .145, .024])
        plain(bag, False, Y.head_out(v + [0, -.245, 2.962]), n, np.array([.26, .075, .075]), .62, .5, Y.rigid(len(v), "Jaw"), f)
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
    for i, b in enumerate(bags):
        f = np.array([list(x) + [x[-1]] * (4 - len(x)) for x in b.faces])
        np.savez(os.path.join(folder, f"lod{i}.npz"), faces=f, mats=b.mats, **{k: np.concatenate(v) for k, v in b.cols.items()})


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
    bags = [Bag() for _ in range(3)]
    for part in PARTS:
        v, q = sdf.surface_nets(part.dist, part.lo, part.hi, part.cell * (1.3 if quick else 1), relax=3)
        dense = tri_faces(q)
        for lod, bag in enumerate(bags):
            sv, sf = simplify(v, q, part.tris[lod], not part.mirror)
            add_skin(bag, part, sv, sf, lod)
            if COAT_LAYERS[lod]:
                cv, cf = simplify(v, q, part.tris[lod] * (.42 if part.name != "head" else .22), not part.mirror)
                add_coat(bag, part, cv, cf, COAT_LAYERS[lod])
        add_locks(bags, part, v, dense, np.random.default_rng(5))
        print(f"{part.name} {time.time() - t0:.0f}s", flush=True)
    for lod, bag in enumerate(bags):
        add_extras(bag, lod)
    rig, mats = armature(), materials()
    obs = [to_object(f"Yeti_LOD{i}", b, rig, mats) for i, b in enumerate(bags)]
    fbx = export(rig, obs)
    keep_arrays(bags)
    for o in obs[1:]:
        o.hide_render = True
        o.hide_set(True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(MODEL, "Source~", "Yeti.blend"), compress=True)
    tris = {o.name: {m: int(sum(len(p.vertices) - 2 for p in o.data.polygons if p.material_index == i)) for i, m in enumerate(MATERIALS)} for o in obs}
    print("@@JSON@@" + json.dumps(dict(tris=tris, verts={o.name: len(o.data.vertices) for o in obs},
                                       fbx_mb=round(os.path.getsize(fbx) / 1e6, 1), seconds=round(time.time() - t0))))


if __name__ == "__main__":
    main()
