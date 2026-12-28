"""
Does the rider keep a person's volume under the clothes? Rings of cloth round the chest, waist, hips, shoulders, arms and
legs, followed from the bind pose through the game's poses and every cloth input at its limits; a ring that keeps less than
its limit of its area or of its thinnest width (RIDING, CRASH) is a flattened body, and fails. The legs' shape and their
room in the boots and the bindings follow (legs.py).

    blender --background <Rider_v4.blend> --python tools/rider_model/volume.py -- [--no-spread] [--all]

The skinning is the game's: linear, the joints spread (spread.py), the cloth chains swung to rest under
the game's largest loads, the wind's push. --no-spread leaves the joints as the file has them. Exits 1 on a failure.
"""
import argparse
import contextlib
import io
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import legs  # noqa: E402
import poses  # noqa: E402
import rider_parts as R  # noqa: E402
import spread  # noqa: E402
import tumble  # noqa: E402

# the shares of its bind-pose area and thinnest width a ring keeps, (near body, far body):
RIDING = (.75, .85), (.65, .80)  # .75 is .87 of its size across: a centimetre in on a limb, the cloth's own ease over it
# the ragdoll folds joints past a body's range, where cloth creases: the width reads as flat. A fall is chaotic, so the areas are
# a little under the least of 48 others (5 to 28 m/s: .52 near, .29 far)
# and a raised shoulder in a tumble is .79 wide for a frame or two
CRASH = (.50, .78), (.28, .70)
# the far body's rings have a few corners each, and from 17 m on, where it is drawn, a sleeve is some 7 pixels across
B, DOWN = R.B, Vector((0, 0, -1))


LEAN = {"handDrag": 62, "carveToeDeep": 62}  # degrees into the turn
LIMBS = [(-1, "R"), (1, "L")]
# the bone each cloth region's chain hangs from (rider_parts.CLOTH_GROUPS, after "none"), as RiderRigModel.BuildChains has them
CHAIN_FROM = ["Hips", "Hips", "Hips", "Hips", "Hips", "LeftLeg", "RightLeg", "Spine2"]
LEVELS = (.25, .5, .75)  # a joint's rings: where the bones past it carry this much of the cloth, so one ring turns as one
ACROSS = {"trunk": (-.05, .05), "L": (.05, .6), "R": (-.6, -.05)}  # a ring's middle in x (Blender's frame)


def cuts():
    """{object: [(ring, the joint and its level or the height it is cut at, its middle's range of x)]}"""
    trunk = [(b.lower(), (b, .5), ACROSS["trunk"]) for b in ("Spine", "Spine1", "Spine2")] + [("hips", .95, ACROSS["trunk"])]
    jacket, pants = list(trunk), [("seat", .90, ACROSS["trunk"])]
    for _, s in LIMBS:
        side = {"L": "Left", "R": "Right"}[s]
        for into, joints, flat in ((jacket, (("shoulder", "Arm"), ("elbow", "ForeArm")), (("upper arm", 1.28), ("forearm", 1.06))),
                                   (pants, (("hip", "UpLeg"), ("knee", "Leg")), (("shin", .30),))):
            into += [(f"{n} {s} {int(100 * v)}", (side + b, v), ACROSS[s]) for n, b in joints for v in LEVELS]
            into += [(f"{n} {s}", z, ACROSS[s]) for n, z in flat]
    return {"Rider_Jacket": jacket, "Rider_Pants": pants, "Rider_LOD1": jacket + pants}


def _past(bone):
    """the bones a joint carries: itself and those under it"""
    out = {B[bone]}
    for i in R.ORDER:
        if R.PARENT[i] in out:
            out.add(i)
    return sorted(out)


def _area(p):
    q = p - p[0]
    return .5 * np.cross(q, np.roll(q, -1, 0)).sum(0)


def section(p):
    """(area, thinnest width) of a closed ring of points, seen square on"""
    n = _area(p)
    area = np.linalg.norm(n)
    n = n / max(area, 1e-12)
    u = np.cross(n, (.3, .5, .8))
    u /= np.linalg.norm(u)
    turns = np.linspace(0, math.pi, 36, endpoint=False)
    across = np.outer(np.cos(turns), u) + np.outer(np.sin(turns), np.cross(n, u))
    return area, np.ptp(p @ across.T, axis=0).min()


class Cloth:
    """one garment as the game draws it: its vertices, weights on the bones, cloth chains, wind and rings"""

    def __init__(self, ob, cuts):
        me = ob.data
        self.name, self.co = ob.name, np.array([v.co for v in me.vertices])
        self.w = np.zeros((len(self.co), len(R.BONES)))
        for v in me.vertices:
            for g in v.groups:
                name = ob.vertex_groups[g.group].name
                if name in B:
                    self.w[v.index, B[name]] = g.weight
        self.w /= self.w.sum(1, keepdims=True)
        self.tris = self._triangles(me)
        self.rings = [r for r in (self._ring(*c) for c in cuts) if r]
        self._read_cloth(me)
        self.jacket = np.zeros(len(self.co), bool)
        for p in me.polygons:
            self.jacket[list(p.vertices)] |= me.materials[p.material_index].name.startswith("Jacket")

    def _triangles(self, me):
        me.calc_loop_triangles()
        first, at = {}, []
        for i, p in enumerate(np.round(self.co, 4)):
            at.append(first.setdefault(tuple(p), i))
        return np.array(at)[np.array([t.vertices for t in me.loop_triangles])]

    def _read_cloth(self, me):
        n, vi = len(self.co), np.array([lo.vertex_index for lo in me.loops])
        col, uv = np.empty(n * 4), np.zeros(len(vi) * 2)
        me.color_attributes["Color"].data.foreach_get("color", col)
        col = col.reshape(-1, 4)
        me.uv_layers["Cloth"].data.foreach_get("uv", uv)
        self.share, self.along = np.zeros(n), np.zeros(n)
        self.share[vi], self.along[vi] = uv[0::2], uv[1::2]
        self.sway, self.region = col[:, 0], np.round(col[:, 2] * 8).astype(int)
        self.normal = np.zeros((n, 3))
        np.add.at(self.normal, vi, np.array([c.vector for c in me.corner_normals]))
        self.normal /= np.maximum(np.linalg.norm(self.normal, axis=1, keepdims=True), 1e-9)

    def outside(self):
        """the faces of its outer side, without the lining"""
        return self.tris[(facing(self) >= 0)[self.tris].all(1)]

    def game_weights(self):
        """on the bones, the joints' spread ones and, for the free cloth, the bone its chain hangs from"""
        if not hasattr(self, "_game"):
            self._game = spread.chained(self.w, self.share, np.array([B[b] for b in CHAIN_FROM])[self.region], self.jacket)
        return self._game

    def _ring(self, name, at, x):
        """the biggest closed loop of the cut with its middle in `x`: (name, edge starts, ends, how far along)"""
        s = self.co[:, 2] - at if isinstance(at, float) else self.w[:, _past(at[0])].sum(1) - at[1]
        nexts = {}
        for t in self.tris[np.ptp(np.sign(s[self.tris]), axis=1) > 0]:
            cut = [(min(a, b), max(a, b)) for a, b in zip(t, np.roll(t, -1)) if (s[a] < 0) != (s[b] < 0)]
            if len(cut) == 2 and cut[0] != cut[1]:
                nexts.setdefault(cut[0], []).append(cut[1])
                nexts.setdefault(cut[1], []).append(cut[0])
        best, seen = None, set()
        for start in nexts:
            if start in seen:
                continue
            loop = [start]
            seen.add(start)
            while True:
                go = next((e for e in nexts[loop[-1]] if e not in seen), None)
                if go is None:
                    break
                loop.append(go)
                seen.add(go)
            a, b = np.array(loop).T
            if name.startswith("hip "):  # the crotch hangs on both legs: a leg's section is its own cloth, closed straight across
                other = _past("RightUpLeg" if name[4] == "L" else "LeftUpLeg")
                own = np.maximum(self.w[a][:, other].sum(1), self.w[b][:, other].sum(1)) < .1
                if not own.any():
                    continue
                a, b = a[own], b[own]
            t = s[a] / (s[a] - s[b])
            p = self.co[a] + (self.co[b] - self.co[a]) * t[:, None]
            size = np.linalg.norm(_area(p))
            if len(loop) > 7 and x[0] < p[:, 0].mean() < x[1] and (best is None or size > best[0]):
                best = (size, a, b, t)
        if best is None:
            print("  no ring:", self.name, name)
        return best and (name, *best[1:])

    def ring_points(self, p, ring):
        _, a, b, t = ring
        return p[a] + (p[b] - p[a]) * t[:, None]


def bone_matrices(W, P):
    """each bone's skin matrix (the rest frames are the world's axes)"""
    m = np.zeros((len(R.BONES), 4, 4))
    for i, b in enumerate(R.BONES):
        m[i, :3, :3] = np.array(W[b])
        m[i, :3, 3] = np.array(P[b]) - m[i, :3, :3] @ R.J[i]
        m[i, 3, 3] = 1
    return m


def drawn(cloth, W, P, spreading, load=None, wind=None):
    """the garment's vertices in the world for the bones' turns `W` and places `P`"""
    w, m = cloth.w, bone_matrices(W, P)
    if spreading:
        w, m = cloth.game_weights(), np.concatenate([m, spread.matrices(W, P)])
    skin = np.einsum("nb,bij->nij", w, m)
    out = np.einsum("nij,nj->ni", skin[:, :3, :3], cloth.co) + skin[:, :3, 3]
    if load is not None:
        out += swing(cloth, W, load)
    if wind is not None:
        n = np.einsum("nij,nj->ni", skin[:, :3, :3], cloth.normal)
        out += blow(cloth, n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9), wind)
    return out


# RiderCloth.cs and ClothChain.cs: the largest loads on the cloth (m/s^2) and the chain's pull to rest (1/s^2)
TURN_LOAD, DRAG_LOAD, STIFFNESS = 3.0 * 9.81 * 0.6, 6.0, 0.0247 * 120 ** 2


def swing(cloth, W, load):
    """
    how far a steady load (world, m/s^2) carries the hem, the cuffs and the hood: each of a chain's two joints hangs load /
    STIFFNESS further than the one over it. A vertex on the first segment moves half the first joint's way, near enough
    """
    lag = np.array(load) / STIFFNESS
    return (cloth.share * np.where(cloth.along < .5, .5, 1.5))[:, None] * lag


# WindTune.Default at full flap on a loose fit, and its reach on a sleeve
FLAP, REACH = 0.05 * 1.6, 0.04


def blow(cloth, n, wind):
    """RiderWindOffset at the top of its wave: out along the normal on the lee side, never down"""
    amp = np.minimum(FLAP * cloth.sway, REACH * np.abs(facing(cloth)))
    n = n * np.sign(facing(cloth))[:, None]
    off = (amp * (.5 + .5 * n @ np.array(wind)))[:, None] * n
    off[:, 2] = np.maximum(off[:, 2], 0)
    return off


def facing(cloth):
    """RiderRigWind.Reach: +1 the outside of the cloth, -1 its lining, near 0 where an armpit's cloth hangs half on the arm"""
    if not hasattr(cloth, "_facing"):
        parent, out = R.PARENT, np.zeros(len(cloth.co))
        onarm = cloth.w[:, _past("LeftArm") + _past("RightArm")].sum(1)
        for i, (p, bone) in enumerate(zip(cloth.co, cloth.w.argmax(1))):
            best = R.J[bone]
            for j, up in enumerate(parent):
                if up is not None and bone in (j, up):
                    d = R.J[j] - R.J[up]
                    q = R.J[up] + np.clip((p - R.J[up]) @ d / max(d @ d, 1e-8), 0, 1) * d
                    if np.linalg.norm(p - q) < np.linalg.norm(p - best):
                        best = q
            cos = cloth.normal[i] @ (p - best) / max(np.linalg.norm(p - best), 1e-6)
            out[i] = math.copysign((2 * onarm[i] - 1) ** 2, cos)
        cloth._facing = out
    return cloth._facing


def posed(name, lean=0, **change):
    """(turns, places) of a pose of poses.py, with parts of its row in the table replaced"""
    with contextlib.redirect_stdout(io.StringIO()):
        if change:
            row = list(poses.BOARD[name])
            for part, value in change.items():
                row[("hipsY", "hips", "torso").index(part)] = value
            poses.BOARD["changed"], name = tuple(row), "changed"
        hips, L, _ = poses.solve(name, lean)
    return poses._world(hips, L)


def cases():
    """(what, turns, places, the cloth's load, the wind) at the game's extremes"""
    for name in [*poses.BOARD, *poses.STANDING, *poses.ARM_CHECKS]:
        yield (name, *posed(name, LEAN.get(name, 0)), None, None)
    for hips in (.3, .24, .2):  # a squat as deep as the deck lets the hips go, and a landing's knees taking all of it
        yield (f"squat, hips at {hips}", *posed("squat", hipsY=hips), None, None)
    # RiderTwist.BodyLayer: the table's 35 to 50 degrees, the slip's 60, the leads' 29 and the wind-up's 29
    for name in ("neutral", "squat", "carveToeDeep", "tuck"):
        for turn in (-70, 80, 110, 140, 165):
            row = poses.BOARD[name][2]
            yield (f"{name}, chest at {turn}", *posed(name, torso=(row[0], turn, row[2])), None, None)
    for name in ("neutral", "carveToeDeep", "tuck"):
        W, P = posed(name)
        for a in range(0, 360, 45):
            d = np.array([math.cos(math.radians(a)), math.sin(math.radians(a)), 0])
            yield f"{name}, swung at {a}", W, P, d * math.hypot(TURN_LOAD, DRAG_LOAD), None
            yield f"{name}, wind at {a}", W, P, None, d
            yield f"{name}, both at {a}", W, P, d * math.hypot(TURN_LOAD, DRAG_LOAD), d
    for what, W, P in tumble.falls():
        yield what, W, P, None, None


def check(spreading, show_all=False):
    """prints each group's worst rings and returns how many cases flatten a ring"""
    cloths = [Cloth(bpy.data.objects[n], c) for n, c in cuts().items()]
    rest = {(c.name, r[0]): section(c.ring_points(c.co, r)) for c in cloths for r in c.rings}
    failed, worst = 0, ({}, {})
    for what, W, P, load, wind in cases():
        low, crash = [], what.startswith("crash")
        for c in cloths:
            p = drawn(c, W, P, spreading, load, wind)
            for r in c.rings:
                key = c.name, r[0]
                area, width = (a / b for a, b in zip(section(c.ring_points(p, r)), rest[key]))
                if area < worst[crash].get(key, (9,))[0]:
                    worst[crash][key] = area, width, what
                least = (CRASH if crash else RIDING)[c.name == "Rider_LOD1"]
                if area < least[0] or width < least[1]:
                    low.append((area, f"{c.name[6:]} {r[0]} {area:.2f}/{width:.2f}"))
        failed += bool(low)
        if low or show_all:
            print(f"{what:30s}", ", ".join(t for _, t in sorted(low)[:6]))
    for kind, rings in zip(("riding", "crashing"), worst):
        print(f"{kind}, the rings with the least area, their width there and the pose:")
        for (ob, ring), (area, width, what) in sorted(rings.items(), key=lambda e: e[1][0])[:16]:
            print(f"  {ob[6:]:7s} {ring:14s} {area:.2f} {width:.2f}  {what}")
    print(f"VOLUME {'FAILED in ' + str(failed) + ' cases' if failed else 'kept'}")
    swung = [np.array([math.cos(a), math.sin(a), 0]) * math.hypot(TURN_LOAD, DRAG_LOAD) for a in np.arange(8) * math.pi / 4]
    riding = [(what, W, P) for what, W, P, load, wind in cases() if load is None and wind is None and not what.startswith("crash")]
    failed += legs.check(cloths + [Cloth(bpy.data.objects["Rider_Boots"], [])], riding,
                         lambda c, W, P, load, wind: drawn(c, W, P, spreading, load, wind),
                         [(None, None), *((d, None) for d in swung)])
    return failed


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--no-spread", action="store_true")
    ap.add_argument("--all", action="store_true")
    args = ap.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    sys.exit(1 if check(not args.no_spread, args.all) else 0)
