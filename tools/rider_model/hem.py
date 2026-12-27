"""
The jacket's hem over the pants: its front hangs on the laps' bones (spread.py), so a raised thigh takes it along without crumpling
it, and it stands off the pants in every pose here, so no fold of the one comes through the other.
"""
import numpy as np

import cloth_cut as C
import legs
import rider_parts as R
import spread
import volume as V
from sdf import smoothstep

# the poses the hem is fitted in: the stand, and those that raise a thigh or fold the hips the most
UPRIGHT = ("relaxed", "neutral")
FOLDED = ("carveToeDeep", "carveHeelDeep", "tuck", "squat", "land", "grab", "tuckGrab", "skiTuck", "skiSquat", "boardSeated")
GAP, NEAR = .008, .09  # m off the pants, and how near two points were at rest to be the hem and the cloth under it
OFF = .04  # the furthest a fold's poses may stand the hem off where it hangs (m)
MIDDLE = .09  # m either side of the zip where the hem hangs on both laps
FRONT, FOLD = (.10, -.02), (1.12, .99)  # m: the pattern's y and z the hem's hang on the laps grows over


def normals(x, f):
    n, each = np.zeros_like(x), np.cross(x[f[:, 1]] - x[f[:, 0]], x[f[:, 2]] - x[f[:, 0]])
    for k in range(3):
        np.add.at(n, f[:, k], each)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def eased(p, move, over):
    """moves of points shared with those within about `over` m, so what is pushed swells and does not dent"""
    out = np.empty_like(move)
    for i in range(0, len(p), 512):
        near = np.exp(-((p[i:i + 512, None] - p[None]) ** 2).sum(2) / over ** 2)
        out[i:i + 512] = near @ move / near.sum(1, keepdims=True)
    return out


def over_laps(p):
    """0..1 of the jacket's pattern: how far its front goes with the thighs under it, none over the fold at the hips or behind"""
    return smoothstep(FRONT[0], FRONT[1], p[:, 1]) * smoothstep(FOLD[0], FOLD[1], p[:, 2])


def ride(jacket, on):
    """the hem's front hung on the laps' bones (spread.py), each side on its own and the middle on both, the rest on the trunk"""
    left = smoothstep(-MIDDLE, MIDDLE, jacket.bind[:, 0])
    w = jacket.w.copy()
    w[:, [R.B[b] for b in spread.LAPS]] = 0
    w *= (1 - on)[:, None] / w.sum(1, keepdims=True)
    for bone, share in zip(spread.LAPS, (left, 1 - left)):
        w[:, R.B[bone]] = on * share
    jacket.w = R.limit(w)


def stand_off(jacket, pants, band, poses, reach, rounds=10):
    """moves the vertices `band` of the jacket, in the bind pose, off the pants near them in each of `poses`, no further than `reach` m"""
    jw = spread.chained(jacket.w[band], jacket.share[band], "Hips", True)
    own = pants.lf[~pants.lining]
    own = own[(pants.bind[own][:, :, 2] > .62).all(1)]
    pw, rest = spread.weights(pants.w), legs.surface(pants.bind, own)
    lining = np.isin(band, jacket.lf[jacket.lining])
    posed = [V.posed(name, V.LEAN.get(name, 0)) for name in poses]
    high = jacket.lp[band, 2] - C.HEM
    # over that the thigh and the belly do press on each other; between the thighs nothing does
    top = np.where(np.abs(jacket.lp[band, 0]) < .12, .12, .06)
    share, start = smoothstep(.18, .07, high)[:, None], jacket.bind[band]
    for _ in range(rounds):
        push, most = np.zeros_like(jacket.bind), np.zeros(len(jacket.bind))
        for W, P in posed:
            m = np.concatenate([V.bone_matrices(W, P), spread.matrices(W, P)])
            jm, pm = np.einsum("vb,bij->vij", jw, m), np.einsum("vb,bij->vij", pw, m)
            at = np.einsum("vij,vj->vi", jm[:, :3, :3], jacket.bind[band]) + jm[:, :3, 3]
            cloth = np.einsum("vij,vj->vi", pm[:, :3, :3], pants.bind) + pm[:, :3, 3]
            q, n = legs.surface(cloth, own), legs.surface(normals(cloth, pants.lf[~pants.lining]), own)
            k = legs.nearest(at, q)
            short = GAP - .0045 * lining - ((at - q[k]) * n[k]).sum(1)
            short *= np.linalg.norm(jacket.bind[band] - rest[k], axis=1) < NEAR
            short *= high < top
            worse = np.nonzero(short > most[band])[0]
            way = np.linalg.solve(jm[worse, :3, :3], (n[k[worse]] * np.minimum(short[worse], .03)[:, None])[:, :, None])[:, :, 0]
            way[:, 2] = 0  # the hem's line stays level
            push[band[worse]], most[band[worse]] = way, short[worse]
        if most.max() < .001:
            break
        moved = jacket.bind[band] + 1.6 * share * eased(jacket.bind[band], push[band], .035) - start
        size = np.linalg.norm(moved, axis=1, keepdims=True)
        jacket.bind[band] = start + moved * np.minimum(1, reach / np.maximum(size, 1e-9))
    print(f"  the hem over the pants: {most.max() * 1000:.0f} mm short of its gap at worst", flush=True)


def lay_over(jacket, pants, trunk):
    """`trunk`: 1 on the jacket's body, 0 on its sleeves, a vertex"""
    body = trunk > .5
    on = over_laps(jacket.lp) * body
    ride(jacket, on)
    jacket.eased = np.maximum(jacket.eased, on)  # a shape of its own at rest, so its own normals
    band = np.nonzero(body & (jacket.lp[:, 2] < C.HEM + .18))[0]
    # a deep fold presses the thigh into the belly, where nobody sees it: standing the hem clear of that would flare it at rest
    stand_off(jacket, pants, band, FOLDED, OFF)
    stand_off(jacket, pants, band, UPRIGHT, .03)
