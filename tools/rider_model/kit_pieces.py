"""
The rider's kit as a list of pieces: what each is cut or modelled from, how it hangs on the 18 bones, which of its cloth
swings, and how the light mesh and the fine one are made of it (build_rider.py joins them; kit_bake.py bakes them).
"""
import bpy
import numpy as np

import binding as B
import cloth_cut as C
import drape as D
import kit_bake as T
import kit_paint as P
import kit_shapes as K
import rider_parts as R
import sdf
import spread
from sdf import smoothstep

QUICK = False


class Piece:
    """
    ob: the mesh it goes in; slot: the outfit colour it takes; shape or sheet; box lo, hi and cell of the fine mesh; tris
    of the light one; density: its texels against the clothes'; mirror: the left one is made and copied over; spread: draped on
    the game's spread joints
    """

    def __init__(self, name, ob, slot, paint, tris, weights, shape=None, lo=None, hi=None, cell=.0015,
                 density=1.0, mirror=False, sway=R.sway_none, cloth=R.no_cloth, static=False, hidden=None, spread=False):
        self.__dict__.update({k: v for k, v in locals().items() if k != "self"})


def mesh_of(v, f):
    me = bpy.data.meshes.new("tmp")
    me.from_pydata(np.asarray(v).tolist(), [], np.asarray(f).tolist())
    return me


def arrays(me):
    me.calc_loop_triangles()
    v = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", v)
    f = np.empty(len(me.loop_triangles) * 3, int)
    me.loop_triangles.foreach_get("vertices", f)
    return v.reshape(-1, 3), f.reshape(-1, 3)


def through(v, f, *mods):
    """a mesh after modifiers: (type, {settings})"""
    me = mesh_of(v, f)
    ob = bpy.data.objects.new("tmp", me)
    bpy.context.scene.collection.objects.link(ob)
    for kind, settings in mods:
        m = ob.modifiers.new("m", kind)
        for k, x in settings.items():
            setattr(m, k, x)
    out = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    r = arrays(out)
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    bpy.data.meshes.remove(out)
    return r


def finer(v, q, levels, simple=False):
    return through(v, q, ("SUBSURF", dict(levels=levels, render_levels=levels, subdivision_type="SIMPLE" if simple else "CATMULL_CLARK",
                                          boundary_smooth="PRESERVE_CORNERS")))


def lighter(v, f, tris):
    for _ in range(4):  # one pass stops short where every collapse left would fold a face over
        if len(f) <= tris:
            break
        v, f = through(v, f, ("DECIMATE", dict(ratio=tris / len(f))))
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    return kept(v, f, np.linalg.norm(np.cross(b - a, c - a), axis=1) > 2e-9)


def kept(v, f, keep):
    """the mesh with only the faces `keep`, its unused vertices gone"""
    f = f[keep]
    used = np.unique(f)
    back = -np.ones(len(v), int)
    back[used] = np.arange(len(used))
    return v[used], back[f]


def nearest_on(v, f, attr, p):
    """an attribute of the mesh at the points nearest to `p`"""
    bvh = T.tree(v, f)
    hit = [bvh.find_nearest(x) for x in p.tolist()]
    tri, at = np.array([h[2] for h in hit]), np.array([h[0][:] for h in hit])
    t = f[tri]
    return T.mix3(T.barycentric(at, v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]), attr[t])


def hem_drop(pattern, bind, share=.7):
    """
    how far the jacket's hem hangs higher than cut once a crouch's drape is stood up straight, as a function of the
    pattern: most of it is taken out, fading up the coat, so the hem runs level on a rider who stands
    """
    turn = lambda p: np.arctan2(p[:, 0], -p[:, 1])
    rim = np.abs(pattern[:, 2] - C.HEM) < .012
    at, up = turn(pattern[rim]), bind[rim, 2] - pattern[rim, 2]
    grid = np.linspace(-np.pi, np.pi, 49)
    near = np.exp(-((np.angle(np.exp(1j * (grid[:, None] - at)))) / .16) ** 2)
    lift = share * (near @ up) / near.sum(1)
    return lambda p: np.interp(turn(p), grid, lift) * smoothstep(C.HEM + .20, C.HEM + .02, p[:, 2])


class Made:
    """a piece as built: fine and light meshes in the riding pose, each vertex's place on the pattern, and the light one's bind"""

    def __init__(self, piece, hv, hf, hp, lv, lf, lp, m):
        self.piece, self.hv, self.hf, self.hp, self.lv, self.lf, self.lp = piece, hv, hf, hp, lv, lf, lp
        self.hn, self.ln = T.vertex_normals(hv, hf), T.vertex_normals(lv, lf)
        groups, self.along = piece.cloth(lp)
        self.groups = groups
        self.share = sum(groups.values()) if groups else np.zeros(len(lp))
        self.w = R.limit(piece.weights(lp), np.where(self.share > 0, 2, 4)) if piece.weights else None
        self.bind = D.unmoved(lv, self.hung(), m) if self.w is not None else lv.copy()
        self.drop = hem_drop(lp, self.bind) if piece.name == "jacket" else None
        self.eased, self.stood = np.zeros(len(lp)), np.zeros_like(lv)
        if self.drop:
            self.bind[:, 2] -= self.drop(lp)
            hung, self.bind = self.bind, C.stood_up(self.bind)
            self.stood = self.bind - hung
            self.eased = smoothstep(.001, .008, np.linalg.norm(self.stood, axis=1))
        self.pn = T.vertex_normals(lp, lf)  # which way the pattern looks, for front from back
        self.lining = np.zeros(len(lf), bool)

    def hung(self):
        """the weights it was draped with"""
        return spread.weights(self.w) if self.piece.spread else self.w

    def rest_normals(self, m):
        """the normals as they must be at rest for the skin to bring them to the riding pose's"""
        if self.w is None:
            self.bn = self.ln
            return
        w = self.hung()
        turn = np.einsum("vb,bij->vij", w, m[:w.shape[1]])[:, :3, :3]
        self.bn = T.unit(np.linalg.solve(turn, self.ln[:, :, None])[:, :, 0])
        if self.eased.any():  # the shoulders have a shape of their own at rest: its normals
            e = self.eased[:, None]
            self.bn = T.unit(self.bn * (1 - e) + T.vertex_normals(self.bind, self.lf) * e)


def surface(piece, shape, cell):
    """a distance field as a mesh, without what nobody can see of it"""
    v, q = sdf.surface_nets(shape(), piece.lo, piece.hi, cell, relax=2, lam=.3)
    f = T.triangles(q)
    return kept(v, f, ~piece.hidden(v)[f].all(axis=1)) if piece.hidden else (v, f)


def solid(piece, m):
    """a modelled piece: its fine mesh from the distance field, the light one collapsed from it, both posed"""
    v, f = surface(piece, piece.shape, piece.cell * (1.6 if QUICK else 1))
    lo, lf = lighter(v, f, piece.tris)
    if piece.static:
        return Made(piece, v, f, v, lo, lf, lo, m)
    pose = lambda x: D.moved(x, R.limit(piece.weights(x)), m)
    return Made(piece, pose(v), f, v, pose(lo), lf, lo, m)


def cloth(piece, pattern, quads, riding, relief, m):
    """a draped sheet: smoothed twice for the fine mesh, its pockets raised on both"""
    levels = 1 if QUICK else 2
    hv, hf = finer(riding, quads, levels)
    hp, _ = finer(pattern, quads, levels, True)
    if relief is not None:
        hv = hv + T.vertex_normals(hv, hf) * relief(hp)[:, None]
    lv, lf = lighter(hv, hf, piece.tris)
    return Made(piece, hv, hf, hp, lv, lf, nearest_on(hv, hf, hp, lv), m)


FAR = dict(jacket=800, pants=720, collar=60, hood=160, gaiter=50, head=200, helmet=260, strap=60, frame=90, lens=40, gloves=90, boots=120)


def far(made, m):
    """a much lighter copy of a piece on the same texture set, each face on the chart of the light one's face behind its middle"""
    hv, hf = made.hv, made.hf
    piece = made.piece
    if piece.shape:  # a very fine mesh stops the collapse early, and so do the laces' loops: from a coarser one, without them
        boots = piece.name == "boots"
        hp, hf = surface(piece, (lambda: K.boot_plain) if boots else piece.shape, .004 if boots else piece.cell * 1.6)
        hv = D.moved(hp, R.limit(piece.weights(hp)), m)
    v, f = lighter(hv, hf, FAR[made.piece.name])
    if made.piece.name == "gaiter":  # clear of the collar, whose few faces cut its corners
        v = v - .007 * T.vertex_normals(v, f)
    out = Made(made.piece, made.hv, made.hf, made.hp, v, f, nearest_on(made.hv, made.hf, made.hp, v), m)
    own = made.lf[~made.lining]
    bvh = T.tree(made.lv, own)
    tri = np.array([bvh.find_nearest(x)[2] for x in v[f].mean(axis=1).tolist()])
    uv = made.uv[~made.lining]
    part = _charts(uv)
    out.uv = np.zeros((len(f), 3, 2))
    for k in np.unique(part[tri]):  # each corner at the chart's nearest point, so no face reaches over onto another chart
        of, mine = np.nonzero(part[tri] == k)[0], np.nonzero(part == k)[0]
        t = np.arange(3 * len(mine)).reshape(-1, 3)
        out.uv[of] = nearest_on(made.lv[own[mine]].reshape(-1, 3), t, uv[mine].reshape(-1, 2), v[f[of]].reshape(-1, 3)).reshape(-1, 3, 2)
    out.sky = nearest_on(made.lv, own, made.sky[:, None], v)[:, 0]
    out.rest_normals(m)
    print(f"  far {made.piece.name}: {len(f)}", flush=True)
    return out


def _charts(uv):
    """which chart each face of the map (faces, 3, 2) is on: faces that share a corner of it"""
    _, corner = np.unique(np.round(uv.reshape(-1, 2) * 1e6).astype(int), axis=0, return_inverse=True)
    corner, part = corner.reshape(-1, 3), np.arange(len(uv))
    while True:
        low = np.full(corner.max() + 1, len(uv))
        np.minimum.at(low, corner.ravel(), np.repeat(part, 3))
        new = low[corner].min(axis=1)
        if (new == part).all():
            return part
        part = new


def tuck_under(pants, by=.024):
    """the pants' top drawn in under the jacket: nothing sees it, and close behind the coat it cuts through in a crouch"""
    s = smoothstep(C.HEM - .015, C.HEM + .045, pants.lp[:, 2])[:, None]
    pants.bind = pants.bind - by * s * T.unit(pants.bind * (1, 1, 0) + (0, -.005, 0))


def lay_over(made, inner, top, gap=.007):
    """the jacket's hem (the pattern under `top`) moved off the pants it hangs over, at rest, by at least `gap`"""
    bvh = T.tree(inner.bind, inner.lf[~inner.lining])
    push, inside = np.zeros_like(made.bind), np.isin(np.arange(len(made.bind)), made.lf[made.lining])
    for i in np.nonzero((made.lp[:, 2] < top) & (trunk(made.lp) > .5))[0]:
        at, normal, _, _ = bvh.find_nearest(made.bind[i])
        short = (gap - .0045 * inside[i]) - (made.bind[i] - np.array(at)) @ np.array(normal)
        if short > 0:
            push[i] = np.array(normal) * min(short, .04)
    e = np.concatenate([made.lf[:, [0, 1]], made.lf[:, [1, 2]], made.lf[:, [2, 0]]])
    e = np.concatenate([e, e[:, ::-1]])
    count = np.maximum(np.bincount(e[:, 0], minlength=len(push)), 1)[:, None]
    for _ in range(8):  # spread, so one pushed vertex does not stand out as a spike
        around = np.zeros_like(push)
        np.add.at(around, e[:, 0], push[e[:, 1]])
        around /= count
        push = np.where((np.linalg.norm(around, axis=1) > np.linalg.norm(push, axis=1))[:, None], around, push)
    made.bind = made.bind + push


def turn_in(made, near_edge, m, depth=.0045):
    """the cloth's inside at its openings: the faces with every corner in `near_edge` (of the pattern), again, a little in"""
    lp, lf = made.lp, made.lf
    pick = near_edge(lp)[lf].all(axis=1)
    f = lf[pick]
    used = np.unique(f)
    back = -np.ones(len(lp), int)
    back[used] = np.arange(len(used)) + len(lp)
    inner = made.lv[used] - made.ln[used] * depth
    e = np.sort(np.concatenate([lf[:, [0, 1]], lf[:, [1, 2]], lf[:, [2, 0]]]), axis=1)
    u, n = np.unique(e, axis=0, return_counts=True)
    open_ = {tuple(x) for x in u[n == 1].tolist()}
    rim = []
    for a, b, c in f.tolist():
        for i, j in ((a, b), (b, c), (c, a)):
            if (min(i, j), max(i, j)) in open_:
                rim += [(j, i, back[i]), (j, back[i], back[j])]
    extra = np.concatenate([back[f][:, ::-1], np.array(rim, int).reshape(-1, 3)])
    take = lambda a: np.concatenate([a, a[used]])
    made.lv = np.concatenate([made.lv, inner])
    made.ln = np.concatenate([made.ln, -made.ln[used]])
    made.lp, made.pn, made.w, made.share, made.along = (take(a) for a in (made.lp, made.pn, made.w, made.share, made.along))
    made.groups = {k: take(a) for k, a in made.groups.items()}
    under = D.unmoved(inner, made.hung()[len(lp):], m)
    if made.drop:
        under[:, 2] -= made.drop(lp[used])
        ease = made.eased[used][:, None]  # where the cloth outside was moved to stand, the inside follows its new face
        inside = made.bind[used] - depth * T.vertex_normals(made.bind, lf)[used]
        under = (under + made.stood[used]) * (1 - ease) + inside * ease
    made.bind = np.concatenate([made.bind, under])
    made.eased = take(made.eased)
    made.lf = np.concatenate([lf, extra])
    made.lining = np.concatenate([np.zeros(len(lf), bool), np.ones(len(extra), bool)])


# ---------------------------------------------------------------- weights and cloth regions on the pattern

def w_collar(p):
    return R.to_matrix(len(p), (1.0, R.chain(p[:, 2], ["Neck", "Spine2"], [1.575], [0.10])))


def w_knit(p):
    """on the face the head's, on the neck the gaiter's, so it stretches between the two"""
    t = smoothstep(1.625, 1.585, p[:, 2] - .25 * p[:, 1])[:, None]
    return (1 - t) * R.w_head_skin(p) + t * w_collar(p)


def w_hood(p):
    return R.to_matrix(len(p), (1.0, R.chain(p[:, 2] + .3 * np.minimum(p[:, 1] - .06, 0), ["Neck", "Spine2"], [1.60], [0.10])))


def trunk(p):
    return 1 - smoothstep(.35, .65, C.arm_share(C.left(p)))


def sway_jacket(p):
    along = C.on_arm(C.left(p))[:, 0]
    return np.maximum(smoothstep(1.06, C.HEM, p[:, 2]) * trunk(p), smoothstep(.36, .52, along) * (1 - trunk(p)))


def cloth_jacket(p):
    """the hem's four quadrant chains, each vertex split between its two nearest by cos^2 and sin^2 (as RigMesh.Flap does)"""
    x, y = p[:, 0], p[:, 1] - .005
    along = np.clip((R.HEM_PIVOT_Z - p[:, 2]) / (R.HEM_PIVOT_Z - C.HEM), 0, 1) * (trunk(p) > .5)
    share, r2 = R.HEM_SHARE * along, np.maximum(x * x + y * y, 1e-9)
    return {"HemLeft": share * (x > 0) * x * x / r2, "HemRight": share * (x < 0) * x * x / r2,
            "HemFront": share * (y < 0) * y * y / r2, "HemBack": share * (y > 0) * y * y / r2}, along


def cloth_hood(p):
    along = np.clip((R.HOOD_PIVOT_Z - p[:, 2]) / (R.HOOD_PIVOT_Z - R.HOOD_FREE_Z), 0, 1) * smoothstep(.08, .11, p[:, 1])
    return {"Hood": R.HOOD_SHARE * along}, along


def sway_hood(p):
    return .35 * smoothstep(.08, .12, p[:, 1]) * smoothstep(1.60, 1.42, p[:, 2])


def pieces():
    head = R.rigid("Head")
    return [
        Piece("jacket", "Rider_Jacket", "Jacket", P.jacket, 6500, C.w_jacket, sway=sway_jacket, cloth=cloth_jacket),
        Piece("pants", "Rider_Pants", "Pants", P.pants, 6500, R.w_pants, sway=R.sway_pants, cloth=R.cloth_pants, spread=True),
        Piece("collar", "Rider_Jacket", "Jacket", P.collar, 700, w_collar, K.collar, (-.13, -.14, 1.44), (.13, .14, 1.65), .0020),
        Piece("hood", "Rider_Jacket", "Jacket", P.hood, 1800, w_hood, K.hood, (-.20, -.12, 1.30), (.20, .26, 1.64), .0024, 1.0,
              sway=sway_hood, cloth=cloth_hood),
        Piece("gaiter", "Rider_Skin", "Skin", P.gaiter, 700, w_collar, K.gaiter, (-.1, -.12, 1.47), (.1, .11, 1.63), .0020, .9),
        Piece("head", "Rider_Skin", "Skin", P.head, 3200, R.w_head_skin, K.head_skin, (-.1, -.14, 1.50), (.1, .13, 1.85), .0011, 1.7,
              hidden=K.covered),
        Piece("balaclava", "Rider_Balaclava", "Skin", P.balaclava, 1500, w_knit, K.balaclava, (-.11, -.14, 1.48), (.11, .13, 1.85),
              .0016, 1.0, hidden=K.under_knit),
        Piece("rainbow", "Rider_Rainbow", "Skin", lambda p, n: P.balaclava(p, n, True), 1500, w_knit, K.balaclava,
              (-.11, -.14, 1.48), (.11, .13, 1.85), .0016, 1.0, hidden=K.under_knit),
        Piece("helmet", "Rider_Helmet", "Helmet", P.helmet, 4200, head, K.helmet, (-.13, -.15, 1.55), (.13, .19, 1.89), .0013, 1.1),
        Piece("strap", "Rider_Helmet", "Helmet", P.goggle_strap, 500, head, K.goggle_strap, (-.14, -.04, 1.68), (.14, .19, 1.80), .0013,
              1.2),
        Piece("beanie", "Rider_Beanie", "Helmet", P.beanie, 1500, head, K.beanie, (-.12, -.14, 1.6), (.12, .16, 1.91), .0014, 1.2),
        Piece("beanie_strap", "Rider_Beanie", "Helmet", P.goggle_strap, 400, head, K.beanie_strap, (-.14, -.04, 1.68), (.14, .19, 1.80),
              .0013, .8),
        Piece("frame", "Rider_Goggles", "Goggles", P.goggle_frame, 1300, head, K.goggle_frame, (-.15, -.15, 1.65), (.15, .07, 1.80),
              .0011, 1.2),
        Piece("lens", "Rider_Goggles", "Goggles", P.goggle_lens, 420, head, K.goggle_lens, (-.15, -.15, 1.66), (.15, .05, 1.79), .0013,
              1.7),
        Piece("gloves", "Rider_Gloves", "Gloves", P.gloves, 1700, R.w_gloves, K.gloves, (.11, -.09, .78), (.26, .08, 1.0), .0011, 1.5,
              mirror=True),
        Piece("mitts", "Rider_Mitts", "Gloves", P.mitts, 1000, R.w_gloves, K.mitts, (.11, -.10, .78), (.26, .08, 1.0), .0013, 1.2,
              mirror=True),
        Piece("boots", "Rider_Boots", "Boots", P.boots, 2200, R.w_boots, K.boots, (.01, -.24, -.05), (.18, .13, .31), .0014, 1.25,
              mirror=True),
        Piece("binding", "Binding", None, B.paint, 2400, None, B.shape_blender, (-.21, -.14, -.03), (.18, .14, .31), .0015, .8,
              static=True),
    ]


def edge_jacket(p):
    along = C.on_arm(C.left(p))[:, 0]
    return np.where(trunk(p) > .5, p[:, 2] < C.HEM + .07, along > C.CUFF_AT - .035)


def edge_pants(p):
    return p[:, 2] < C.LEG_HEM + .075


def charts(made):
    """the garment's panels, front and back of the trunk and of each limb, as an id per face; None for a modelled piece"""
    c = made.lp[made.lf[~made.lining]].mean(axis=1)
    if made.piece.name == "jacket":
        limb = np.where(trunk(c) > .5, 0, np.where(c[:, 0] > 0, 1, 2))
        return limb * 2 + (c[:, 1] > 0)
    if made.piece.name == "pants":
        return (c[:, 0] > 0) * 2 + (c[:, 1] > np.where(np.abs(c[:, 0]) > .11, .008, 0))
    return None
