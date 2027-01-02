"""
Build the heads the gear room's people ride with (Blender 5.3, headless), on the modelled rider's bones at his own rest:

    blender --background --factory-startup --python tools/local_model/build_heads.py -- <Local|Friend|Mate> [--quick] [--out dir]

and write Rider_<Person>.fbx (`Head`, and `Head_LOD1` for far riders) with RiderHead_<Person>_{Color,Normal,Mask}.png into
unity/Assets/Game/Rider/Model/. The maps are the rider's own kind (kit_bake.py says what each channel is), so RiderKit.hlsl
draws them; the materials name the rig's slots. people.py says what each of them looks like. `--out` also keeps a .blend there.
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

import people as W  # noqa: E402  (puts rider_model on the path)
import build_rider  # noqa: E402
import drape as D  # noqa: E402
import kit_atlas  # noqa: E402
import kit_bake as T  # noqa: E402
import kit_paint as K  # noqa: E402
import kit_pieces as P  # noqa: E402
import kit_shapes as S  # noqa: E402
import rider_parts as R  # noqa: E402

SIZE = 1024
WEAVE = .05  # m, one repeat of the rider's weave
FAR = dict(head=330, helmet=260, strap=60, frame=90, lens=40, gaiter=50)


def pieces(who):
    """his head's pieces, as the rider's own are listed (kit_pieces.pieces)"""
    head, skin, lo, hi = R.rigid("Head"), who.skin, (-.15, -.15, 1.65), (.15, .07, 1.80)
    return [
        P.Piece("gaiter", "Head", "Skin", who.tube, 800, P.w_collar, S.gaiter, (-.1, -.12, 1.47), (.1, .11, 1.63), .0018, .9),
        P.Piece("head", "Head", "Skin", who.face_paint, 4200, R.w_head_skin, lambda: skin, (-.11, -.14, 1.50), (.11, .13, 1.85), .0011,
                1.9, hidden=W.hidden()),
        P.Piece("helmet", "Head", "Helmet", W.plain(K.helmet), 3800, head, lambda: S.helmet(skin), (-.13, -.15, 1.55), (.13, .19, 1.89),
                .0013, 1.0),
        P.Piece("strap", "Head", "Helmet", W.plain(K.goggle_strap, .80), 500, head, S.goggle_strap, (-.15, -.08, 1.66),
                (.15, .19, 1.86), .0013, 1.0),
        P.Piece("frame", "Head", "Goggles", K.goggle_frame, 1300, head, lambda: S.goggle_frame(skin), lo, hi, .0011, 1.1),
        P.Piece("lens", "Head", "Goggles", K.goggle_lens, 420, head, S.goggle_lens, lo, hi, .0013, 1.5),
    ]


def swatches(who, rest):
    """the strands his locks are cut from, as pieces of the atlas that no mesh shows"""
    out = []
    for name, (colour, tips) in who.strands().items():
        v, f = W.flat_swatch()
        m = P.Made(P.Piece(name, "Strands", "Skin", W.swatch(colour, tips), 2, R.rigid("Head"), density=5), v, f, v, v, f, v, rest)
        m.rest_normals(rest)
        m.piece.static = True  # it sees only itself, so nothing shades it
        out.append(m)
    return out


def locks(who, head, cuts, rest):
    """his hair as one more piece of the mesh, its strands cut from the swatches"""
    rnd, near = np.random.default_rng(7), W.clear_of(who)
    got, base = {k: [] for k in ("v", "n", "uv", "f", "root")}, 0
    for set_, segs, fall, which in who.locks(head.hv, head.hf, rnd):
        v, n, uv, f, root = W.grown(W.not_pressed(who, set_), near, segs, fall)
        for k, a in zip(("v", "n", "uv", "f", "root"), (v, n, on_swatch(cuts[which], uv)[f], f + base, root)):
            got[k].append(a)
        base += len(v)
    a = {k: np.concatenate(x) for k, x in got.items()}
    v, n = a["v"], a["n"]
    piece = SimpleNamespace(name="locks", ob="Head", slot="Skin", mirror=False, static=False, sway=R.sway_none, cloth=R.no_cloth)
    print(f"  locks: {len(a['f'])}", flush=True)
    return SimpleNamespace(piece=piece, bind=v, bn=n, lf=a["f"], uv=a["uv"], w=R.limit(R.w_head_skin(a["root"])), lp=v, sky=np.full(len(v), .9))


def on_swatch(cut, uv):
    """(across, up) a swatch as the atlas has it, by its two triangles' corners"""
    o, u, up = cut.uv[0, 0], cut.uv[0, 1] - cut.uv[0, 0], cut.uv[1, 2] - cut.uv[1, 0]
    return o + np.clip(uv[:, :1], .02, .98) * u + (.03 + .94 * uv[:, 1:]) * up


def through_goggles(mades):
    """how many points of his skin stand out of the lens"""
    p = next(m for m in mades if m.piece.name == "head").lp
    a, _, dz = S.goggle_space(p)
    return int(((S.goggle_outline(a, dz) < 0) & (p[:, 1] < 0) & (S.goggle_lens()(p) < .0015)).sum())


def main():
    args, t0 = sys.argv[sys.argv.index("--") + 1:], time.time()
    name, P.QUICK = args[0], "--quick" in args
    keep = args[args.index("--out") + 1] if "--out" in args else None
    out = keep or build_rider.MODEL_DIR
    os.makedirs(out, exist_ok=True)
    build_rider.clear_scene()
    who, rest = W.PEOPLE[name](), D.skins({})
    mades = []
    for p in pieces(who):
        m = P.solid(p, rest)
        m.rest_normals(rest)
        print(f"  {p.name}: {len(m.hf)} fine, {len(m.lf)} light ({time.time() - t0:.0f}s)", flush=True)
        mades.append(m)
    cuts = swatches(who, rest)
    texels, lining = kit_atlas.pack(mades + cuts, SIZE)
    kit_atlas.bake(mades + cuts, lining, SIZE, out, over=1 if P.QUICK else 2, rays=20 if P.QUICK else 40, name=f"RiderHead_{name}")
    hair = locks(who, next(m for m in mades if m.piece.name == "head"), cuts, rest)
    P.FAR.update(FAR)
    coll = bpy.context.scene.collection
    mats = {s: build_rider.material(s) for s in R.SLOTS}
    rig = build_rider.build_armature(coll)
    near = build_rider.build_object("Head", mades + [hair], rig, coll, mats)
    far = build_rider.build_object("Head_LOD1", [P.far(m, rest) for m in mades], rig, coll, mats)
    path = os.path.join(out, f"Rider_{name}.fbx")
    assert build_rider.export_fbx(rig, [near, far], path) == {"FINISHED"}
    if keep:
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(keep, f"Rider_{name}.blend"))
    print("@@JSON@@" + json.dumps(dict(person=name, near=len(near.data.polygons), far=len(far.data.polygons),
                                       weaves=round(SIZE / texels / WEAVE, 2), skin_in_goggles=through_goggles(mades),
                                       seconds=round(time.time() - t0))), flush=True)


if __name__ == "__main__":
    main()
