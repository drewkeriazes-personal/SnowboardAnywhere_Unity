"""
One atlas for everything the rider wears (bpy): each piece's light mesh unwrapped, all of them packed at their densities,
then every texel baked from the piece's fine mesh and its paint (kit_bake.py has the maths, kit_paint.py the paint).
"""
import math
import os
import time

import bpy
import numpy as np

import cloth_cut as C
import kit_bake as T
import kit_paint
import kit_pieces as P
import rider_parts as R

LINING = .04  # m: a square of plain dark cloth every garment's inside shares


def _edit(ob, *steps):
    with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob], selected_editable_objects=[ob]):
        bpy.context.view_layer.objects.active = ob
        ob.select_set(True)
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.select_all(action="SELECT")
        for op, kw in steps:
            r = op(**kw)
            assert r == {"FINISHED"}, (ob.name, op, r)
        bpy.ops.object.mode_set(mode="OBJECT")


def _uv(ob):
    uv = np.empty(len(ob.data.loops) * 2)
    ob.data.uv_layers[0].data.foreach_get("uv", uv)
    return uv.reshape(-1, 3, 2)


def _linked(v, f, name="unwrap"):
    ob = bpy.data.objects.new(name, P.mesh_of(v, f))
    bpy.context.scene.collection.objects.link(ob)
    ob.data.uv_layers.new(name="UVMap")
    return ob


def charts(v, f, small=.012):
    """
    an id per face for a modelled piece's charts: the faces that look one of six ways, the borders smoothed, and every
    patch under `small` of the surface given to the neighbour it shares the most edge with
    """
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    n = np.cross(b - a, c - a)
    area = np.linalg.norm(n, axis=1) / 2
    n = n / np.maximum(area * 2, 1e-12)[:, None]
    e = np.sort(np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]]), axis=1)
    face = np.tile(np.arange(len(f)), 3)
    order = np.lexsort((e[:, 1], e[:, 0]))
    e, face = e[order], face[order]
    same = np.nonzero((e[1:] == e[:-1]).all(axis=1))[0]
    x, y, long = face[same], face[same + 1], np.linalg.norm(v[e[same, 0]] - v[e[same, 1]], axis=1)
    around = np.bincount(np.concatenate([x, y]), np.tile(long, 2), len(f))
    score = np.concatenate([n, -n], axis=1)
    label = score.argmax(axis=1)
    for _ in range(12):
        votes = np.zeros((len(f), 6))
        np.add.at(votes, (x, label[y]), long)
        np.add.at(votes, (y, label[x]), long)
        label = (score + 1.1 * votes / np.maximum(around, 1e-9)[:, None]).argmax(axis=1)
    part = np.arange(len(f))
    joined = label[x] == label[y]
    while True:  # connected patches of one label: the smallest face number spreads through each
        lo = np.minimum(part[x[joined]], part[y[joined]])
        new = part.copy()
        np.minimum.at(new, x[joined], lo)
        np.minimum.at(new, y[joined], lo)
        if (new == part).all():
            break
        part = new
    while True:
        ids, part = np.unique(part, return_inverse=True)
        size = np.bincount(part, area)
        cut = part[x] != part[y]
        border = np.zeros((len(ids), len(ids)))
        np.add.at(border, (part[x[cut]], part[y[cut]]), long[cut])
        border += border.T
        under = [k for k in np.argsort(size) if size[k] < small * area.sum() and border[k].any()]
        if not under:
            return part
        part = np.where(part == under[0], border[under[0]].argmax(), part)


def unwrap(made):
    """the piece's own charts, (faces, 3, 2), at no scale yet"""
    f = made.lf[~made.lining]
    ob = _linked(made.lv, f)
    ids = made.panels if hasattr(made, "panels") else P.charts(made)
    if ids is None:
        ids = charts(made.lp, f)
    side = {}
    for k, t in enumerate(f.tolist()):
        for a, b in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
            side.setdefault((min(a, b), max(a, b)), []).append(ids[k])
    for e in ob.data.edges:
        e.use_seam = len(set(side.get(tuple(sorted(e.vertices)), [0]))) > 1
    _edit(ob, (bpy.ops.uv.unwrap, dict(method="ANGLE_BASED", margin=0.0)), (bpy.ops.uv.minimize_stretch, dict(iterations=60, blend=0.0)))
    uv = _uv(ob)
    bpy.data.objects.remove(ob)
    return flattened(made.lv[f], ids, uv)


def flattened(t, ids, uv, most=3.0):
    """
    a chart the unwrap blew up (a finger's tube it found no flat for: some of it over `most` times the size of the rest) laid flat
    as it looks from its front instead, which every chart nearly faces
    """
    n, e, g = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]), uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
    scale = np.sqrt(np.abs(e[:, 0] * g[:, 1] - e[:, 1] * g[:, 0]) / np.maximum(np.linalg.norm(n, axis=1), 1e-12))
    for k in np.unique(ids):
        own = ids == k
        if np.percentile(scale[own], 98) < most * np.median(scale[own]):
            continue
        front = T.unit(n[own].sum(0)[None])[0]
        across = T.unit(np.cross(np.eye(3)[np.abs(front).argmin()], front)[None])[0]
        uv[own] = np.stack([t[own] @ across, t[own] @ np.cross(front, across)], axis=-1)
    return uv


def pack(mades, size):
    """every piece's charts in one square; sets made.uv and returns the clothes' texels per metre and the lining's corner"""
    uvs = [unwrap(m) for m in mades]
    v = np.concatenate([m.lv for m in mades] + [np.array([[0, 0, 0], [LINING, 0, 0], [0, LINING, 0], [LINING, LINING, 0]], float)])
    base, faces = 0, []
    for m in mades:
        faces.append(m.lf[~m.lining] + base)
        base += len(m.lv)
    faces.append(np.array([[0, 1, 2], [2, 1, 3]]) + base)
    uvs.append(np.array([[[0, 0], [1, 0], [0, 1]], [[0, 1], [1, 0], [1, 1]]], float) * LINING)
    ob = _linked(v, np.concatenate(faces), "atlas")
    ob.data.uv_layers[0].data.foreach_set("uv", np.concatenate(uvs).ravel())
    _edit(ob, (bpy.ops.uv.average_islands_scale, {}))
    uv = _uv(ob)
    at = 0
    for m, u in zip(mades + [None], uvs):
        uv[at:at + len(u)] *= m.piece.density if m else 1.0
        at += len(u)
    ob.data.uv_layers[0].data.foreach_set("uv", uv.ravel())
    _edit(ob, (bpy.ops.uv.pack_islands, dict(rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=5.0 / size,
                                             shape_method="CONCAVE")))
    uv = _uv(ob)
    bpy.data.objects.remove(ob)
    at = 0
    for m, u in zip(mades, uvs):
        m.uv = np.zeros((len(m.lf), 3, 2))
        m.uv[~m.lining] = uv[at:at + len(u)]
        at += len(u)
    lining = uv[at:at + 2]
    lo, hi = lining.reshape(-1, 2).min(0), lining.reshape(-1, 2).max(0)
    for m in mades:
        if m.lining.any():
            p = m.lp[m.lf[m.lining]][:, :, [0, 2]]
            k = (p - p.reshape(-1, 2).min(0)) / np.ptp(p.reshape(-1, 2), axis=0)
            m.uv[m.lining] = lo + (hi - lo) * (.2 + .6 * k)
    j = mades[0]
    t = j.lv[j.lf[~j.lining]]
    area = np.linalg.norm(np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]), axis=1).sum()
    a = j.uv[~j.lining]
    e, g = a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]
    return size * math.sqrt(np.abs(e[:, 0] * g[:, 1] - e[:, 1] * g[:, 0]).sum() / area), (lo, hi)


def tangents(v, n, f, uv):
    """Mikk tangents of the light mesh, (faces, 3, 4): what Unity makes from the same normals and UVs"""
    me = P.mesh_of(v, f)
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", uv.ravel())
    me.shade_smooth()
    me.normals_split_custom_set_from_vertices(n.tolist())
    me.calc_tangents()
    t, s = np.empty(len(me.loops) * 3), np.empty(len(me.loops))
    me.loops.foreach_get("tangent", t)
    me.loops.foreach_get("bitangent_sign", s)
    out = np.concatenate([t.reshape(-1, 3), s[:, None]], axis=1).reshape(-1, 3, 4)
    bpy.data.meshes.remove(me)
    return out


def worn(mades, instead=None, on=None):
    """
    the light meshes a piece sits among, right sides too: `instead` (a variant's object) takes its default's place. The jacket and
    the pants (`on` the object baked) go without the other: the hem moves over the thighs, so its shade on them, or theirs in it,
    would lie bare as a black band. The game's own light shades the one under the other
    """
    vs, fs, base = [], [], 0
    gone = R.VARIANTS
    for m in mades:
        ob = m.piece.ob
        if m.piece.static or (ob in gone and ob != instead) or ob == gone.get(instead):
            continue
        z = m.lp[:, 2]
        beside = {("pants", "Rider_Jacket"): z < C.HEM - .06, ("jacket", "Rider_Pants"): z > C.HEM + .14}.get(
            (m.piece.name, on), np.ones(len(z), bool))
        for flip in ((1, -1) if m.piece.mirror else (1,)):
            f = m.lf[beside[m.lf].all(1)]
            vs.append(m.lv * [flip, 1, 1])
            fs.append((f if flip > 0 else f[:, ::-1]) + base)
            base += len(m.lv)
    return T.tree(np.concatenate(vs), np.concatenate(fs)) if vs else None  # a set of single pieces has none


def bake(mades, lining, size, out, over=1, rays=40, name="RiderKit"):
    """the set `name` of three textures, and the detail every set shares, into the folder `out`; `lining` the corners of its square; `over` texels a side for each one kept"""
    big = size * over
    colour, normal, mask = np.zeros((big * big, 4), np.float32), np.zeros((big * big, 3), np.float32), np.zeros((big * big, 4), np.float32)
    normal[:] = (.5, .5, 1)
    filled = np.zeros(big * big, bool)
    trees = {k: worn(mades, k) for k in {m.piece.ob for m in mades} & set(R.VARIANTS)}
    trees.update({None: worn(mades)}, **{k: worn(mades, on=k) for k in ("Rider_Jacket", "Rider_Pants")})
    for m in mades:
        t0 = time.time()
        own = ~m.lining
        lf, uv = m.lf[own], m.uv[own]
        tan = tangents(m.lv, m.ln, lf, uv)
        index, tri, bary = T.raster(uv, big)
        e, g = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
        folded = np.abs(e[:, 0] * g[:, 1] - e[:, 1] * g[:, 0]).sum() / 2 * big * big / len(index)
        corner = lf[tri]
        p, n = T.mix3(bary, m.lv[corner]), T.unit(T.mix3(bary, m.ln[corner]))
        bvh = T.tree(m.hv, m.hf)
        hit, at, missed = T.look_in(bvh, p, n, .010 if m.piece.name in ("jacket", "pants") else .006)
        ht = m.hf[hit]
        hb = T.barycentric(at, m.hv[ht[:, 0]], m.hv[ht[:, 1]], m.hv[ht[:, 2]])
        hn, p0 = T.unit(T.mix3(hb, m.hn[ht])), T.mix3(hb, m.hp[ht])
        near = T.mix3(bary, m.lp[corner])  # a deep fold's other wall can lie nearer than its own: keep to the place on the pattern
        stray = np.linalg.norm(p0 - near, axis=1) > .013
        p0[stray], hn[stray] = near[stray], n[stray]
        c = m.piece.paint(p0, T.unit(T.mix3(bary, m.pn[corner])))
        e1, e2 = m.lv[lf[:, 1]] - m.lv[lf[:, 0]], m.lv[lf[:, 2]] - m.lv[lf[:, 0]]
        d1, d2 = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
        det = d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]
        det = np.where(np.abs(det) < 1e-12, 1e-12, det)[:, None]
        pu, pv = (e1 * d2[:, 1:] - e2 * d1[:, 1:]) / det, (e2 * d1[:, :1] - e1 * d2[:, :1]) / det
        hn = T.bent(hn, c.h, index, big, pu[tri], pv[tri])
        tt = T.mix3(bary, tan[tri])
        tn = n  # Mikk: the interpolated normal and tangent, the bitangent from them
        tx = tt[:, :3]
        ty = np.where(tt[:, 3:] < 0, -1, 1) * np.cross(tn, tx)
        local = T.unit(np.stack([(hn * T.unit(tx)).sum(1), (hn * T.unit(ty)).sum(1), np.maximum((hn * tn).sum(1), .08)], axis=1))
        step = 4 * over
        coarse = np.nonzero((index % big % step == 0) & (index // big % step == 0))[0]
        see = T.sky(trees.get(m.piece.ob, trees[None]) if not m.piece.static else bvh, at[coarse], hn[coarse], rays, .16)
        ao = T.smooth_coarse(see, coarse, index, big, step)
        miss = ~np.isfinite(ao)
        ao[miss] = np.nanmean(ao)
        ao = np.clip(1.06 - 1.12 * (1 - ao), .12, 1)
        if m.piece.name == "jacket":
            dark = (ao[(near[:, 2] < C.HEM + .12) & (near[:, 1] > .03)] < .35).mean()
            assert dark < .02, f"{dark:.0%} of the jacket's back hem bakes black: something lies over it"
        crease = np.clip(1 + (c.h - blurred(c.h, index, big, 3 * over)) * 260, .55, 1)
        colour[index, :3], colour[index, 3] = c.own, np.clip(c.dye, 0, 1)
        normal[index] = local * .5 + .5
        mask[index] = np.stack([ao * crease, np.clip(c.smooth, 0, 1), c.weave * .5 + .5, np.clip(c.accent, 0, 1)], axis=1)
        filled[index] = True
        # each vertex's own occlusion, for the far copy
        m.sky = np.clip(1.06 - 1.12 * (1 - T.sky(trees.get(m.piece.ob, trees[None]) if not m.piece.static else bvh, m.lv, m.ln, 24, .16)),
                        .15, 1)
        m.sky[np.unique(m.lf[m.lining])] *= .5
        print(f"  baked {m.piece.name}: {len(index)} texels, {missed} looked aside, {stray.sum()} strayed, {folded:.2f} deep, "
              f"{time.time() - t0:.0f}s", flush=True)
    lo, hi = (np.array(x) * big for x in lining)
    y, x = np.mgrid[int(lo[1]):int(hi[1]) + 1, int(lo[0]):int(hi[0]) + 1]
    k = (y * big + x).ravel()
    colour[k], mask[k], filled[k] = (*(kit_paint.CHARCOAL * 1.1), .10), (.45, .15, .9, 0), True
    os.makedirs(out, exist_ok=True)
    full = filled.reshape(big, big)
    for kind, img in (("Color", colour), ("Normal", normal), ("Mask", mask)):
        a = T.spread(img.reshape(big, big, -1), full, 12 * over)
        if over > 1:
            a = a.reshape(size, over, size, over, -1).mean(axis=(1, 3))
        if kind == "Normal":
            a = T.unit(a * 2 - 1) * .5 + .5
        if kind == "Color":
            a[..., :3] = srgb(a[..., :3])
        T.write_png(os.path.join(out, f"{name}_{kind}.png"), a[::-1])
    if name == "RiderKit":
        T.write_png(os.path.join(out, "RiderKit_Detail.png"), T.detail()[::-1])
    return float(filled.mean())


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def blurred(h, index, size, r):
    """a height map's mean over (2r + 1) texels, over the filled ones"""
    a, w = np.zeros(size * size, np.float32), np.zeros(size * size, np.float32)
    a[index], w[index] = h, 1
    out = []
    for x in (a.reshape(size, size), w.reshape(size, size)):
        for ax in (0, 1):
            c = np.cumsum(np.pad(x, [(r + 1, r) if i == ax else (0, 0) for i in (0, 1)]), axis=ax, dtype=np.float64)
            x = (c[2 * r + 1:] - c[:-2 * r - 1]) if ax == 0 else (c[:, 2 * r + 1:] - c[:, :-2 * r - 1])
        out.append(x.ravel()[index])
    return out[0] / np.maximum(out[1], 1e-6)
