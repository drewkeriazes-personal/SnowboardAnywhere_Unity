"""
Builds the local for one scene of the gear room (Blender 5.3, headless):

    blender --background --factory-startup --python build_local.py -- Cheers|Desk|Tune|Friend|Mate [--quick] [--drape <dir>] [--sheet out.png]

and writes Local_<Scene>.fbx with its three textures and the locks' own into unity/Assets/Game/Local/Model/. README.md has the steps.
"""
import json
import os
import sys
import time
from types import SimpleNamespace

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402

import body_pose as B  # noqa: E402
import head_shape as H  # noqa: E402  (puts rider_model on the path)
import clothes as G  # noqa: E402
import cloth_cut as C  # noqa: E402
import drape as D  # noqa: E402
import flesh as F  # noqa: E402
import friends as M  # noqa: E402
import gear_shapes  # noqa: E402
import hair as A  # noqa: E402
import kit_atlas  # noqa: E402
import kit_bake as T  # noqa: E402
import kit_paint as K  # noqa: E402
import kit_pieces as P  # noqa: E402
import kit_shapes as S  # noqa: E402
import rider_parts as R  # noqa: E402
import sdf  # noqa: E402
import skin  # noqa: E402
import spread  # noqa: E402
from sdf import smoothstep  # noqa: E402

OUT = os.path.normpath(os.path.join(HERE, "..", "..", "unity", "Assets", "Game", "Local", "Model"))
SIZE = 2048
QUICK = False
LIGHT = 1  # the share of its triangles each part keeps


def wide(w):
    """weights on the rider's bones, on all of his"""
    return np.concatenate([w, np.zeros((len(w), len(B.NAMES) - w.shape[1]))], 1)


def on(*names):
    return lambda p: np.stack([np.ones(len(p)) * (n in names) for n in B.NAMES], 1)


class Part:
    """one thing he wears or is, in the pose: its fine and light meshes, where each point lies on its pattern, its paint and weights"""

    def __init__(self, name, paint, hv, hf, hp, tris, weights, density=1.0, panels=None, ob="Kit"):
        self.piece = SimpleNamespace(name=name, ob=ob, density=density, mirror=False, static=False, paint=paint)
        self.hv, self.hf, self.hp = hv, hf, hp
        self.lv, self.lf = P.lighter(hv, hf, round(tris * LIGHT))
        self.lp = P.nearest_on(hv, hf, hp, self.lv)
        self.hn = T.vertex_normals(hv, hf)
        self.ln, self.pn = P.nearest_on(hv, hf, self.hn, self.lv), T.vertex_normals(self.lp, self.lf)
        self.ln = T.unit(self.ln)
        self.w = R.limit(weights(self.lp))
        self.lining = np.zeros(len(self.lf), bool)
        self.panels = panels(self.lp[self.lf].mean(1)) if panels else None

    def lined(self, near, depth=.0035):
        """its inside where it is open, a little in"""
        f = self.lf[near(self.lp)[self.lf].all(1)]
        used = np.unique(f)
        back = -np.ones(len(self.lv), int)
        back[used] = np.arange(len(used)) + len(self.lv)
        e = np.sort(np.concatenate([self.lf[:, [0, 1]], self.lf[:, [1, 2]], self.lf[:, [2, 0]]]), 1)
        u, n = np.unique(e, axis=0, return_counts=True)
        open_ = {tuple(x) for x in u[n == 1].tolist()}
        rim = [t for a, b, c in f.tolist() for i, j in ((a, b), (b, c), (c, a)) if (min(i, j), max(i, j)) in open_
               for t in ((j, i, back[i]), (j, back[i], back[j]))]
        extra = np.concatenate([back[f][:, ::-1], np.array(rim, int).reshape(-1, 3)])
        self.lv = np.concatenate([self.lv, self.lv[used] - self.ln[used] * depth])
        self.ln = np.concatenate([self.ln, -self.ln[used]])
        self.lp, self.pn, self.w = (np.concatenate([a, a[used]]) for a in (self.lp, self.pn, self.w))
        self.lf = np.concatenate([self.lf, extra])
        self.lining = np.concatenate([self.lining, np.ones(len(extra), bool)])
        return self


DARK_BROWN, CLEAR_BLUE = (.115, .050, .020), (.060, .190, .400)  # irises


class Scene:
    def __init__(self, name, cache):
        self.name, self.pose, self.cache = name, B.SCENES[name](), cache
        self.m = self.pose.skins()
        self.parts, self.locks, self.worn = [], [], []
        v, q, w = C.manikin_mesh()
        n = T.vertex_normals(v, T.triangles(q))
        self.body = (v - n * .010, q, w)

    def add(self, part):
        self.parts.append(part)
        print(f"  {part.piece.name}: {len(part.hf)} fine, {len(part.lf)} light", flush=True)
        return part

    # ---------------------------------------------------------------- the two ways a thing is made

    def solid(self, name, shape, paint, lo, hi, cell, tris, weights, density=1.0, posed=False, hidden=None, flat=False):
        """a distance field, in the bind pose and carried into his own unless it is `posed` already"""
        v, q = sdf.surface_nets(H.near(shape, lo, hi), lo, hi, cell * (1.7 if QUICK and name != "cap" else 1), relax=2, lam=.3)
        f = T.triangles(q)
        if hidden is not None:
            v, f = P.kept(v, f, ~hidden(v)[f].all(1))
        place = v if posed else self.place(v, weights(v))
        return self.add(Part(name, paint, place, f, v, tris, weights, density))

    def place(self, v, w):
        own = w[:, :len(R.BONES)].copy()
        own[:, R.B["Head"]] += w[:, [B.AT[n] for n in B.FACE_BONES]].sum(1)
        return D.moved(v, R.limit(own), self.m)

    def cloth(self, name, sheet, weights, paint, tris, pin, relief=None, calm=None, panels=None, over=(), lined=None, stiff=None, **hang):
        """a sheet hung on him in his pose, its folds kept in a file. `stiff`: one that stands on its own goes
        with his trunk unhung, from this shape of its pattern"""
        pattern, quads = sheet
        file = os.path.join(self.cache, f"{self.name}_{name}.npy")
        w = spread.weights(R.limit(weights(pattern)))
        if stiff:
            hung = even_rim(quads, self.place(stiff(pattern), wide(weights(pattern))))
        elif os.path.exists(file) and len(np.load(file)) == len(pattern):
            hung = np.load(file)
        else:
            _, hung = D.drape(name, pattern, quads, w, pin(pattern), [self.body, *over], pose=self.pose.turns(), **hang)
            np.save(file, hung)
        if calm:
            hung = calm(pattern, quads, hung)
        levels = 1 if QUICK else 2
        hv, hf = P.finer(hung, quads, levels)
        hp, _ = P.finer(pattern, quads, levels, True)
        if relief is not None:
            hv = hv + T.vertex_normals(hv, hf) * relief(hp)[:, None]
        self.worn.append((pattern, quads, w))
        self.sewn = (pattern, quads, hung)
        part = Part(name, paint, hv, hf, hp, tris, lambda p: wide(R.limit(weights(p))), panels=panels)
        return self.add(part.lined(lined) if lined else part)

    def bands(self, paint, high=.0165):
        """the doubled knit sewn round each open edge of the cloth hung last: its neck's rib and its hems"""
        pattern, quads, hung = self.sewn
        lift = T.vertex_normals(hung, T.triangles(quads))
        for loop in rims(quads):
            near = quads[np.isin(quads, loop).any(1)]
            middle = hung[np.setdiff1d(near, loop)]
            n = max(24, round(np.linalg.norm(np.diff(hung[loop], axis=0), axis=1).sum() / .006))
            on_him, flat, up = (even_loop(a[loop], hung[loop], n) for a in (hung, pattern, lift))
            along = np.roll(on_him, -1, 0) - np.roll(on_him, 1, 0)
            into = T.unit(np.cross(along, up))
            inner = np.array([middle[np.linalg.norm(middle - x, axis=1).argmin()] for x in on_him])
            into *= np.sign(((inner - on_him) * into).sum())
            up = T.unit(up)
            # across it: over the cloth, round the edge, and back inside
            rows = [(high, .0006), (high - .002, .0026), (high * .5, .0030), (0, .0028), (-.0042, .0016), (-.0046, -.0008), (-.002,
                -.0032), (high * .6, -.0036)]
            v = np.concatenate([on_him + into * s + up * t for s, t in rows])
            p = np.concatenate([flat + [0, 0, .0001 * k] for k in range(len(rows))])
            i, j = np.arange(n), (np.arange(n) + 1) % n
            q = np.concatenate([np.column_stack([r * n + i, r * n + j, (r + 1) * n + j, (r + 1) * n + i]) for r in range(len(rows) - 1)])
            f = T.triangles(q)
            if (T.vertex_normals(v, f)[2 * n:3 * n] * up).sum() < 0:
                f = f[:, ::-1]
            self.add(Part("band", paint, v, f, p, len(f), lambda p: wide(R.limit(C.w_jacket(p)))))

    def yoke(self, inset, outer, inner, paint, laid=True):
        """a knit's neck (clothes.yoke), carried into his pose and `laid` at its foot on the cloth hung last"""
        v, q = G.yoke(inset, outer, inner)
        v, f = P.finer(v, q, 1, True)
        w = lambda p: wide(R.limit(C.w_jacket(p)))
        at = self.place(v, w(v))
        if laid:
            cloth = self.parts[-1]
            bvh, n = T.tree(cloth.hv, cloth.hf), T.vertex_normals(cloth.hv, cloth.hf)
            hit = [bvh.find_nearest(x) for x in at.tolist()]
            on_it = np.array([h[0][:] for h in hit]) + n[cloth.hf[[h[2] for h in hit]]].mean(1) * .0022
            up = (outer - np.hypot(v[:, 0], v[:, 1] - .004)) / (outer - inner[0])
            at += (on_it - at) * smoothstep(.62, .36, up)[:, None]
        part = Part("yoke", paint, at, f, v, 2400, w)
        return self.add(part.lined(lambda p: np.hypot(p[:, 0], p[:, 1] - inner[1]) < inner[0] + .016, .0025))

    def chest(self):
        """the skin in a tee's neck: his neck's foot and the tops of his shoulders"""
        v, q, w = self.body
        v, f = P.finer(v, q[((np.abs(v[:, 0]) < .100) & (v[:, 2] > 1.38))[q].all(1)], 1)
        w = lambda p: wide(R.limit(C.w_jacket(p)))
        self.add(Part("chest", G.fleshed(lambda p: skin.head(p, 0)), self.place(v, w(v)), f, v, 900, w))

    def seat(self):
        """what he sits on, slid in under him from behind as he sits down: a collider for drape()"""
        top = .93 - B.SEAT
        lo, hi = np.array([-.5, -.16, top - .25]), np.array([.5, .45, top])
        v = np.array([[x, y, z] for x in (lo[0], hi[0]) for y in (lo[1], hi[1]) for z in (lo[2], hi[2])], float)
        q = np.array([[0, 1, 3, 2], [4, 6, 7, 5], [0, 4, 5, 1], [2, 3, 7, 6], [0, 2, 6, 4], [1, 5, 7, 3]])
        return v, q, lambda t: v + [0, .7 * (1 - smoothstep(.45, .95, t)), -.06 * (1 - smoothstep(.9, 1.0, t))]

    # ---------------------------------------------------------------- himself

    def head(self, stubble, hidden=None, beard=False, rest=lambda p: p, iris=DARK_BROWN):
        """`rest`: the points of another look on his face, taken back to this one"""
        def w(p):
            out = wide(R.w_head_skin(p))
            q = np.column_stack([np.abs(p[:, 0]), p[:, 1:]]) - H.EYE
            r = np.linalg.norm(q, axis=1)
            lid = smoothstep(.0175, .0146, r) * smoothstep(-.0012, .0012, q[:, 2] - .05 * q[:, 0]) * (q[:, 1] < .002) * smoothstep(.0125,
                .0060, q[:, 2])
            out *= (1 - lid)[:, None]
            out[:, B.AT["LeftLid"]], out[:, B.AT["RightLid"]] = lid * (p[:, 0] > 0), lid * (p[:, 0] <= 0)
            return out
        def paint(p):
            p = rest(p)
            c, smooth, h = skin.head(p, stubble, (A.hairline, A.BROWN))
            return skin.mix(c, A.DARK, .88 * skin.full(p)) if beard else c, smooth, h
        self.solid("head", lambda p: H.head(rest(p)), G.fleshed(paint), (-.11, -.135, 1.46), (.11, .13, 1.85), .0011, 11000, w, 2.7,
                   hidden=hidden)
        both = lambda p: H.eyes(np.column_stack([np.abs(p[:, 0]), p[:, 1:]]))
        eye = lambda p: np.where((p[:, 0] > 0)[:, None], on("LeftEye")(p), on("RightEye")(p))
        v, q = sdf.surface_nets(both, H.EYE * [-1, 1, 1] - .016, H.EYE + .016, .0006 if not QUICK else .001, relax=2)
        f = T.triangles(q)
        v, f = P.kept(v, f, (v[f][:, :, 1] < H.EYE[1] + .002).any(1))
        self.add(Part("eyes", lambda p, n: eye_paint(p, n, iris), self.pose.carry("Head", v), f, v, 900, eye, 2.6))

    def hair(self, rnd, kind, under=None, stache=False, beard=False):
        v, q = sdf.surface_nets(H.near(H.head, (-.11, -.135, 1.56), (.11, .13, 1.85)), (-.11, -.135, 1.56), (.11, .13, 1.85), .0025)
        f = T.triangles(q)
        near = H.near(H.head, (-.15, -.18, 1.48), (.15, .18, 1.92), .004)
        sets = [(A.scalp(v, f, rnd, under=under), 3, 2, .10)] if kind else []
        sets += [(x, 2, 2, 0) for x in A.brows(rnd)] + [(x, 1, 2, 0) for x in A.lashes(rnd)]
        if stache:
            sets += [(x, 2, 2, .1) for x in A.moustache(rnd)]
        if beard:
            sets.append((A.full_beard(v, f, rnd, skin.full), 2, 2, .2))
        for locks, segs, cols, fall in sets:
            self.locks.append(locks.grow(near, segs, .0006, fall, cols))

    def hands(self, bare=False):
        for side in ("Left", "Right"):
            pts = np.array([x for n, x in self.pose.P.items() if n.startswith(side) and (n[-1].isdigit() or n == side + "Hand")])
            if bare:
                pts = np.concatenate([pts, [self.pose.P[side + "ForeArm"], self.pose.P[side + "Arm"]]])
                shape = F.arm(self.pose, side)
            else:
                shape = F.hand(self.pose, side)
                pts = np.concatenate([pts, [self.pose.carry(side + "Hand", R.J[R.B[side + "Hand"]] + [0, 0, .03])]])
            lo, hi = pts.min(0) - .05, pts.max(0) + .05
            self.solid("arm" if bare else "hand", shape, G.fleshed(F.paint(self.pose, side)), lo, hi, .0013, 4200 if bare else 3400,
                F.weights(self.pose, side), 1.7, posed=True)


def eye_paint(p, n, iris=DARK_BROWN):
    """an iris with its darker rim and pupil in a white that reddens at the corners"""
    c = K.Coat(len(p), tint=0, smooth=.93, weave=0)
    q = np.column_stack([np.abs(p[:, 0]), p[:, 1:]]) - H.EYE
    r, a, front = np.hypot(q[:, 0], q[:, 2]), np.arctan2(q[:, 2], q[:, 0]), q[:, 1] < 0
    c.own[:] = np.array([.60, .55, .51])
    c.fill(smoothstep(.007, .013, np.abs(q[:, 0])), np.array([.56, .44, .39]))
    fibre = .75 + .25 * np.sin(a * 46 + 3 * np.sin(a * 7)) * smoothstep(.002, .004, r)
    iris = np.array(iris) * (fibre * (1.25 - .75 * smoothstep(.0038, .0062, r)))[:, None]
    k = (smoothstep(.0063, .0058, r) * front)[:, None]
    c.own = c.own * (1 - k) + iris * k
    c.fill(smoothstep(.0026, .0022, r) * front, np.array([.004, .004, .004]))
    return c


HEAD = on("Head")


def cheers(s):
    seat = [s.seat()]
    boots(s, lambda p, n: gear_shapes.paint_boot(C.left(p), n), lambda p: gear_shapes.boot(C.left(p)))
    s.cloth("trousers", C.pants_sheet(), R.w_pants, G.dyed(G.trousers, G.trouser_colour), 7000,
            lambda p: np.maximum(smoothstep(.98, 1.01, p[:, 2]), .5
                * (p[:, 2] < C.leg_hem(p) + .012)), K.pants_relief, panels=legs, over=seat, grow=.03,
            bend=26, weight=.8, lined=P.edge_pants)
    s.cloth("shell", C.jacket_sheet(), C.w_jacket, G.dyed(G.shell, G.shell_colour), 9000, jacket_pin, panels=trunk_and_arms, over=seat
        + s.worn[-1:], grow=.014,
            bend=20, lined=P.edge_jacket)
    s.solid("collar", G.open_collar, G.open_collar_paint, (-.15, -.17, 1.44), (.15, .16, 1.65), .0020, 1100, lambda p: wide(P.w_collar(p)))
    s.solid("hood", S.hood(), G.dyed(K.hood, G.NAVY), (-.20, -.12, 1.30), (.20, .26, 1.64), .0026, 1800, lambda p: wide(P.w_hood(p)))
    s.solid("gaiter", G.loose_gaiter, G.gaiter, (-.1, -.12, 1.47), (.1, .11, 1.63), .0022, 800, lambda p: wide(P.w_collar(p)))
    edge = lambda p: p[:, 2] - S.helmet_edge(S.head_space(p))
    s.solid("helmet", G.helmet, G.helmet_paint, (-.13, -.15, 1.53), (.13, .19, 1.89), .0014, 4200, HEAD, 1.1)
    up = tipped(34, .0155, .012)
    s.solid("frame", lambda p: S.goggle_frame()(up(p)), lambda p, n: G.dyed(K.goggle_frame, (1, 1, 1))(up(p), n), (-.15, -.19, 1.68),
        (.15, .07, 1.92), .0013, 1400, HEAD, 1.1)
    s.solid("lens", lambda p: S.goggle_lens()(up(p)), lambda p, n: G.lens(up(p), n), (-.15, -.19, 1.68), (.15, .07, 1.92), .0013, 600,
        HEAD, 1.4)
    s.head(.42, hidden=lambda p: (edge(p) > .02) | (p[:, 2] < 1.50))
    s.hair(np.random.default_rng(1), True, under=lambda p: edge(p) < -.003, stache=True)
    s.hands()


def desk(s):
    seat = [s.seat()]
    s.cloth("joggers", G.jogger_sheet(), R.w_pants, G.joggers, 6500,
            lambda p: np.maximum(smoothstep(.98, 1.01, p[:, 2]), .8
                * (p[:, 2] < G.JOGGER_HEM + .05)), panels=legs, over=seat, grow=.035, bend=7, weight=.9)
    s.cloth("tee", G.tee_sheet(), C.w_jacket, G.tee, 7000, lambda p: smoothstep(-.022, -.004, G.crew(p)), panels=trunk_and_arms,
            over=s.worn[-1:], calm=soft, grow=.012, bend=9, mass=.2,
            lined=lambda p: (G.crew(p) > -.03) | (C.on_arm(C.left(p))[:, 0] > G.TEE_SLEEVE - .05) & (P.trunk(p) < .5) | (p[:,
                2] < G.TEE_HEM + .04))
    s.bands(G.band_paint)
    s.chest()
    s.solid("slippers", G.slippers, G.slipper_paint, (-.17, -.235, -.03), (.17, .10, .14), .0016, 2600, lambda p: wide(R.w_boots(p)), 1.1)
    s.head(.60, hidden=lambda p: p[:, 2] < 1.47)
    s.hair(np.random.default_rng(1), True)
    s.solid("headphones", G.headphones, G.headphone_paint, (-.13, -.05, 1.64), (.13, .06, 1.88), .0012, 2600, HEAD, 1.2)
    s.hands(bare=True)


def tune(s):
    boots(s, G.dyed(K.boots, G.shoe_colour))
    s.cloth("trousers", C.pants_sheet(), R.w_pants, G.dyed(K.pants, G.TAN), 7000,
            lambda p: np.maximum(smoothstep(.98, 1.01, p[:, 2]), .5
                * (p[:, 2] < C.leg_hem(p) + .012)), K.pants_relief, panels=legs, grow=.03, bend=16,
            weight=.8, lined=P.edge_pants)
    for side in ("Left", "Right"):
        line = np.array([s.pose.P[n] for n in (side + "Arm", side + "ForeArm", side + "Hand", "Neck", "Spine1")])
        s.solid("sleeve", G.sleeve(s.pose, side), G.sleeve_paint(s.pose, side), line.min(0) - .08, line.max(0) + .08, .0018, 4200,
                G.sleeve_weights(s.pose, side, F.weights(s.pose, side)), posed=True)
    s.yoke(.022, .106, G.TEE_NECK, G.yoke_paint(G.SLEEVE, G.TEE_NECK), laid=False)
    s.cloth("vest", G.vest_sheet(), on_trunk, G.vest, 7000, lambda p: smoothstep(-.022, -.006, C.neck_cut(p)), G.baffles,
            panels=lambda c: (c[:, 1] > 0) * 1, stiff=G.settled,
            lined=lambda p: (G.armhole(p) > -.05) | (p[:, 2] < G.VEST_HEM + .05))
    s.yoke(.001, .128, G.VEST_NECK, G.vest_yoke)
    s.solid("collar", G.low_collar, G.vest_collar, (-.13, -.14, 1.44), (.13, .14, 1.65), .0022, 900, lambda p: wide(P.w_collar(p)))
    s.solid("cap", G.cap, G.cap_paint, (-.11, -.14, 1.66), (.11, .22, 1.87), .0012, 3400, HEAD, 1.2)
    s.head(.60, hidden=lambda p: (G.cap_edge(p) > .045) | (p[:, 2] < 1.47))
    s.hair(np.random.default_rng(1), True, under=lambda p: (G.cap_edge(p) < -.002) | (np.hypot(p[:, 0], (G.cap_edge(p) - .016)) < .026)
        & (p[:, 1] < 0))
    s.hands()


def friend(s):
    """the local's friend, seen across the room: dark helmet, goggles down, a full beard, black jacket and orange trousers"""
    boots(s, G.dyed(K.boots, (.42, .43, .45)))
    s.cloth("trousers", C.pants_sheet(), R.w_pants, G.dyed(K.pants, M.orange_trousers), 7000,
            lambda p: np.maximum(smoothstep(.98, 1.01, p[:, 2]), .5
                * (p[:, 2] < C.leg_hem(p) + .012)), K.pants_relief, panels=legs, grow=.03, bend=20,
            weight=.8, lined=P.edge_pants)
    s.cloth("shell", C.jacket_sheet(), C.w_jacket, G.dyed(K.jacket, G.VEST * 1.2), 9000, jacket_pin, panels=trunk_and_arms,
        over=s.worn[-1:], grow=.014,
            bend=20, lined=P.edge_jacket)
    s.solid("collar", G.open_collar, G.vest_yoke, (-.15, -.17, 1.44), (.15, .16, 1.65), .0020, 1100, lambda p: wide(P.w_collar(p)))
    s.solid("hood", S.hood(), G.dyed(K.hood, G.VEST * 1.2), (-.20, -.12, 1.30), (.20, .26, 1.64), .0026, 1800, lambda p: wide(P.w_hood(p)))
    s.solid("gaiter", G.loose_gaiter, G.gaiter, (-.1, -.12, 1.47), (.1, .11, 1.63), .0022, 800, lambda p: wide(P.w_collar(p)))
    edge = lambda p: p[:, 2] - S.helmet_edge(S.head_space(p))
    s.solid("helmet", S.helmet(), M.slate_helmet, (-.13, -.15, 1.53), (.13, .19, 1.89), .0014, 4200, HEAD, 1.1)
    s.solid("strap", S.goggle_strap(), G.dyed(K.goggle_strap, (.02, .02, .022)), (-.14, -.04, 1.68), (.14, .19, 1.80), .0013, 500, HEAD)
    s.solid("frame", S.goggle_frame(), G.dyed(K.goggle_frame, (.02, .02, .022)), (-.15, -.15, 1.65), (.15, .07, 1.80), .0013, 1300, HEAD,
        1.1)
    s.solid("lens", S.goggle_lens(), M.red_lens, (-.15, -.15, 1.66), (.15, .05, 1.79), .0013, 420, HEAD, 1.4)
    s.head(.95, hidden=lambda p: (edge(p) > .02) | (p[:, 2] < 1.50), beard=True)
    s.hair(np.random.default_rng(5), True, under=lambda p: edge(p) < -.003, beard=True)
    s.hands()


def mate(s):
    """another friend, warming himself at the stove: black helmet, goggles pushed up, sandy stubble and a smile, olive parka"""
    A.BROWN, A.BROW_COLOUR = M.SANDY, M.SANDY * .75  # his colours, in this build alone
    skin.MOLES = []
    boots(s, G.dyed(K.boots, (.05, .05, .055)))
    s.cloth("trousers", C.pants_sheet(), R.w_pants, G.dyed(K.pants, M.COAL), 7000,
            lambda p: np.maximum(smoothstep(.98, 1.01, p[:, 2]), .5 * (p[:, 2] < C.leg_hem(p) + .012)), K.pants_relief,
            panels=legs, grow=.03, bend=20, weight=.8, lined=P.edge_pants)
    s.cloth("shell", C.jacket_sheet(), C.w_jacket, G.dyed(K.jacket, M.OLIVE), 9000, jacket_pin, panels=trunk_and_arms,
            over=s.worn[-1:], grow=.014, bend=20, lined=P.edge_jacket)
    s.solid("collar", G.open_collar, M.olive_collar, (-.15, -.17, 1.44), (.15, .16, 1.65), .0020, 1100,
            lambda p: wide(P.w_collar(p)))
    s.solid("hood", S.hood(), G.dyed(K.hood, M.OLIVE), (-.20, -.12, 1.30), (.20, .26, 1.64), .0026, 1800, lambda p: wide(P.w_hood(p)))
    edge, up = lambda p: p[:, 2] - S.helmet_edge(S.head_space(p)), tipped(34, .0155, .012)
    s.solid("helmet", S.helmet(), G.dyed(K.helmet, M.COAL, (.03, .03, .03)), (-.13, -.15, 1.53), (.13, .19, 1.89), .0014, 4200, HEAD, 1.1)
    s.solid("frame", lambda p: S.goggle_frame()(up(p)), lambda p, n: G.dyed(K.goggle_frame, (.02, .02, .022))(up(p), n),
            (-.15, -.19, 1.68), (.15, .07, 1.92), .0013, 1300, HEAD, 1.1)
    s.solid("lens", lambda p: S.goggle_lens()(up(p)), lambda p, n: M.smoke_lens(up(p), n), (-.15, -.19, 1.68), (.15, .07, 1.92),
            .0013, 420, HEAD, 1.4)
    s.head(.5, hidden=lambda p: (edge(p) > .02) | (p[:, 2] < 1.44), rest=M.smile, iris=CLEAR_BLUE)
    s.hair(np.random.default_rng(9), True, under=lambda p: edge(p) < -.003)
    s.hands()


def _eased(v, a, b, held, rounds):
    """points drawn toward the middle of their neighbours (edges a to b and back), the `held` ones left"""
    a, b = np.concatenate([a, b]), np.concatenate([b, a])
    n = np.bincount(a, minlength=len(v))[:, None]
    for _ in range(rounds):
        near = np.stack([np.bincount(a, v[b, k], len(v)) for k in range(3)], 1) / np.maximum(n, 1)
        v = np.where(held[:, None] | (n == 0), v, v + .6 * (near - v))
    return v


def even_rim(quads, v, rounds=12):
    """a garment's cut edges run smooth, as sewn ones do"""
    a, b = quads.ravel(), np.roll(quads, -1, 1).ravel()
    key = np.minimum(a, b).astype(np.int64) * len(v) + np.maximum(a, b)
    _, at, times = np.unique(key, return_index=True, return_counts=True)
    at = at[times == 1]
    return _eased(v, a[at], b[at], np.zeros(len(v), bool), rounds)


def rims(quads):
    """a sheet's open edges, each as its points in order"""
    a, b = quads.ravel(), np.roll(quads, -1, 1).ravel()
    edges = set(zip(a.tolist(), b.tolist()))
    after = {i: j for i, j in edges if (j, i) not in edges}
    loops = []
    while after:
        at, loop = next(iter(after)), []
        while at in after:
            loop.append(at)
            at = after.pop(at)
        loops.append(np.array(loop))
    return loops


def even_loop(a, along, n, waves=7):
    """`n` values round a closed line, evenly by its length, with only its broad bends kept"""
    step = np.linalg.norm(np.roll(along, -1, 0) - along, axis=1)
    s = np.concatenate([[0], np.cumsum(step)])
    t = np.arange(n) * s[-1] / n
    v = np.column_stack([np.interp(t, s, np.append(a[:, k], a[0, k])) for k in range(3)])
    return np.real(np.fft.ifft(np.fft.fft(v, axis=0) * (np.abs(np.fft.fftfreq(n) * n) < waves)[:, None], axis=0))


def soft(p, quads, hung):
    """a worn knit: its finest creases fallen out, and its shoulders let down onto his"""
    rim = np.bincount(quads.ravel(), minlength=len(hung)) < 4
    hung = _eased(even_rim(quads, hung), quads.ravel(), np.roll(quads, -1, 1).ravel(), rim, 7)
    return hung + G.settled(p) - p


def on_trunk(p):
    """a jacket's weights with its arms' given to the chest"""
    w = C.w_jacket(p).copy()
    arms = [i for n, i in R.B.items() if "Arm" in n or "Hand" in n or "Shoulder" in n]
    w[:, R.B["Spine2"]] += w[:, arms].sum(1)
    w[:, arms] = 0
    return w


def boots(s, paint, shape=None):
    s.solid("boots", shape or S.boots(), paint, (-.18, -.24, -.05), (.18, .13, .31), .0018, 4400, lambda p: wide(R.w_boots(p)), .9)


def jacket_pin(p):
    return np.maximum(smoothstep(-.022, -.006, C.neck_cut(p)), .85 * (C.on_arm(C.left(p))[:, 0] > C.CUFF_AT - .012))


def trunk_and_arms(c):
    return np.where(P.trunk(c) > .5, 0, np.where(c[:, 0] > 0, 1, 2)) * 2 + (c[:, 1] > 0)


def legs(c):
    """front and back of each leg, the seat with its own leg"""
    return (c[:, 0] > 0) * 2 + (c[:, 1] > 0)


def tipped(deg, up, out):
    """goggles pushed up on a helmet: points taken back to where the goggles are worn"""
    turn, at = B.turn("X", -deg), np.array([0, .012, 1.735])
    return lambda p: (p - at - turn @ np.array([0, -out, up])) @ turn + at


# ---------------------------------------------------------------- into the file

def armature(s):
    arm = bpy.data.armatures.new("Local")
    ob = bpy.data.objects.new("Local", arm)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    parent = {R.BONES[i]: None if R.PARENT[i] is None else R.BONES[R.PARENT[i]] for i in R.ORDER}
    for n in B.HAND_BONES:
        parent[n] = n[:-1] + str(int(n[-1]) - 1) if n[-1] != "1" else ("Left" if n.startswith("Left") else "Right") + "Hand"
    parent.update({n: "Head" for n in B.FACE_BONES})
    parent.update({n: up for n, (up, _) in s.pose.marks().items()})
    made = {}
    for n, up in parent.items():
        b = made[n] = arm.edit_bones.new(n)
        at, down = (s.pose.P[n], -s.pose.W[n][:, 2]) if n in s.pose.P else (s.pose.marks()[n][1], np.array([0, 0, -1.0]))
        b.head = at + [0, 0, s.pose.lift]
        b.tail = b.head + Vector(down * .03)
        b.roll = 0
        b.parent = made[up] if up else None
    bpy.ops.object.mode_set(mode="OBJECT")
    return ob


def skinned(s, rig, name, v, n, f, uv, w, col, uv2=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata((v + [0, 0, s.pose.lift]).tolist(), [], np.asarray(f).tolist())
    me.materials.append(bpy.data.materials.get(name) or bpy.data.materials.new(name))
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", uv.ravel())
    me.shade_smooth()
    me.normals_split_custom_set_from_vertices(n.tolist())
    a = me.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
    a.data.foreach_set("color", col.ravel())
    me.color_attributes.active_color = a
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = rig
    ob.modifiers.new("Armature", "ARMATURE").object = rig
    for b, bone in enumerate(B.NAMES):
        P_group(ob, bone, w[:, b])
    return ob


def P_group(ob, name, values):
    idx = np.nonzero(values > 0)[0]
    if len(idx):
        g = ob.vertex_groups.new(name=name)
        for i in idx:
            g.add([int(i)], float(values[i]), "REPLACE")


def joined(s, rig, name, parts):
    base, got = 0, {k: [] for k in "vnfuwc"}
    for m in parts:
        for k, a in zip("vnfuwc", (m.lv, m.ln, m.lf + base, m.uv, m.w, np.stack([m.sky, m.sky, m.sky, np.ones(len(m.lv))], 1))):
            got[k].append(a)
        base += len(m.lv)
    return skinned(s, rig, name, *(np.concatenate(got[k]) for k in "vnfuwc"))


def hair_object(s, rig):
    base, got = 0, {k: [] for k in "vnfuwc"}
    for v, n, uv, up, colour, f, root in s.locks:
        gap = np.maximum(H.head(v), 0)
        shade = np.clip(.40 + gap / .016, .40, 1) * (.72 + .28 * up)
        head = s.pose.carry("Head", v)
        for k, a in zip("vnfuwc", (head, n @ s.pose.W["Head"].T, f + base, uv[f], on("Head")(v),
            np.column_stack([np.sqrt(np.clip(colour, 0, 1)), shade]))):
            got[k].append(a)
        base += len(v)
    return skinned(s, rig, "Hair", *(np.concatenate(got[k]) for k in "vnfuwc"))


def export(path, rig, meshes):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [rig] + meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE",
            "MESH"}, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=False, use_mesh_modifiers=False, mesh_smooth_type="FACE", use_triangles=True, use_tspace=False, colors_type="LINEAR",
        add_leaf_bones=False, use_armature_deform_only=False, armature_nodetype="NULL", primary_bone_axis="Y", secondary_bone_axis="X", bake_anim=False,
        use_custom_props=False, path_mode="AUTO")


WEAVE = .05  # m, one repeat of the rider's weave (RiderKit_Detail)


def main():
    global QUICK, LIGHT
    args = sys.argv[sys.argv.index("--") + 1:]
    name, t0 = args[0], time.time()
    far = name in ("Friend", "Mate")  # they stand at the back of the room
    QUICK = "--quick" in args or far
    LIGHT = .55 if far else 1
    cache = args[args.index("--drape") + 1] if "--drape" in args else os.path.join(HERE, "drapes")
    os.makedirs(cache, exist_ok=True)
    out = args[args.index("--out") + 1] if "--out" in args else OUT
    os.makedirs(out, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = Scene(name, cache)
    {"Cheers": cheers, "Desk": desk, "Tune": tune, "Friend": friend, "Mate": mate}[name](s)
    print(f"made in {time.time() - t0:.0f}s", flush=True)
    size = SIZE // 2 if QUICK else SIZE
    texels, lining = kit_atlas.pack(s.parts, size)
    print(f"packed: {texels:.0f} texels a metre ({time.time() - t0:.0f}s)", flush=True)
    kit_atlas.bake(s.parts, lining, size, out, over=1 if QUICK else 2, rays=20 if QUICK else 40, name=f"Local_{name}")
    A.locks_png(os.path.join(out, "Local_Locks.png"))
    rig = armature(s)
    meshes = [joined(s, rig, "Kit", [p for p in s.parts if p.piece.name != "lens"]), hair_object(s, rig)]
    if any(p.piece.name == "lens" for p in s.parts):
        meshes.append(joined(s, rig, "Lens", [p for p in s.parts if p.piece.name == "lens"]))
    export(os.path.join(out, f"Local_{name}.fbx"), rig, meshes)
    with open(os.path.join(out, f"Local_{name}.json"), "w", newline="\n") as f:
        json.dump(dict(weaves=round(size / texels / WEAVE, 2)), f)
    count = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes}
    print(json.dumps(dict(scene=name, triangles=count, total=sum(count.values()), seconds=round(time.time() - t0))), flush=True)
    if "--sheet" in args:
        import sheet
        sheet.shoot(s, meshes, out, args[args.index("--sheet") + 1])


main()
