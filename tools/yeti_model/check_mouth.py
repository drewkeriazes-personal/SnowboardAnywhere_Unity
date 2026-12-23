"""
Check the built yeti's face in the game's poses; exits 1 on a fault.

    blender --background --factory-startup --python tools/yeti_model/check_mouth.py

No hair in the mouth or across it, no tooth through a lip, a cheek or another tooth, no tooth at all on the closed head,
the open head's every corner carried by the shared body's bones, and both eyes whole: each face of a ball looks outward.
"""
import os
import sys

import numpy as np
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "rider_model")]
import build_yeti as B  # noqa: E402
import render_yeti as R  # noqa: E402
import yeti_poses as P  # noqa: E402
import yeti_rig as Y  # noqa: E402

SHUT, GAPE = B.SHUT_POSES, B.OPEN_POSES + ("roar_mid",)


def tree(v, f):
    return BVHTree.FromPolygons(v.tolist(), f.tolist(), epsilon=0)


def hair_in_mouth(d, pose):
    """hair corners standing in the mouth or across it, as drawn (R.posed has let them hang)"""
    hair = np.unique(d["faces"][np.asarray(d["mats"]) > 0])
    m = P.skin_of(pose)
    local = []
    for bone in ("Head", "Jaw"):
        back = np.linalg.inv(m[Y.INDEX[bone]])
        local.append(B.drawn(d["v"][hair] @ back[:3, :3].T + back[:3, 3]))
    # the undercoat lies on the chest the open jaw is pressed into, so it is a fault from the crest of the lips inward
    coat, wide = d["mats_of"][hair] == 1, P.gapes(pose)
    bad = np.where(coat, B.M.crossing(*local, wide, .47, .036 if wide else .010), B.M.crossing(*local, wide, .60, .010))
    return int(bad.sum()), int((bad & coat).sum())


def main():
    faults = []
    for lod in (0, 1, 2):
        for pose in SHUT + GAPE:
            d = R.posed(lod, pose)
            mats = np.asarray(d["mats"])
            of = np.zeros(len(d["v"]), int)
            for k in (1, 2):
                of[np.unique(d["faces"][mats == k])] = k
            d["mats_of"] = of
            hair, coat = hair_in_mouth(d, pose)
            skin = d["faces"][mats == 0][:, :3]
            rgb = d["c"][:, :3] ** 2
            tooth = (rgb[:, 1] > .19) & (rgb[:, 0] - rgb[:, 2] > .14) & (d["w"].max(1) > .99) & (d["uv1"][:, 0] > .7)
            of_teeth = tooth[skin].all(1)
            clear = of_teeth & (rgb[skin][:, :, 1] > .525).all(1)  # out of the gum
            through = 0
            if clear.any():
                where = d["v"][skin[clear]].mean(1)
                hits = tree(d["v"], skin[clear]).overlap(tree(d["v"], skin[~of_teeth]))
                upper = d["w"][:, Y.INDEX["Head"]] > .99
                rows = [skin[clear & (upper[skin[:, 0]] == up)] for up in (True, False)]
                through = len({a for a, _ in hits}), len(tree(d["v"], rows[0]).overlap(tree(d["v"], rows[1])))
            if through and through[0]:
                a = np.array(sorted({a for a, _ in hits}))
                print("   teeth at", np.unique(where[a].round(2), axis=0)[:8].tolist())
            n = np.cross(d["v"][skin[:, 1]] - d["v"][skin[:, 0]], d["v"][skin[:, 2]] - d["v"][skin[:, 0]])
            eye = np.zeros(len(skin), bool)
            for bone in ("LEye", "REye"):
                eye |= (d["w"][skin][:, :, Y.INDEX[bone]] > .99).all(1)
            inside_out = int(((n[eye] * d["n"][skin[eye]].sum(1)).sum(1) < -1e-12).sum())
            line = dict(lod=lod, pose=pose, hair=hair, coat=coat, teeth_through=through, teeth=int(of_teeth.sum()), eye_inside_out=inside_out)
            bad = hair or inside_out or (through and any(through)) or (pose in SHUT and of_teeth.any())
            print("@@CHECK@@", "FAULT" if bad else "ok", line, flush=True)
            faults += [line] if bad else []
    sys.exit(1 if faults else 0)


if __name__ == "__main__":
    main()
