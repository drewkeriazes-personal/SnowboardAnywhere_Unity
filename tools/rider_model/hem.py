"""
The jacket's hem over the pants: it hangs on what the pants under it hang on, so a raised thigh takes it along, and it stands off
them in every pose here, so no fold of the one comes through the other.
"""
import numpy as np

import cloth_cut as C
import rider_parts as R
import spread
import volume as V
from sdf import smoothstep

# the poses the hem is fitted in: the stand, and those that raise a thigh or fold the hips the most
UPRIGHT = ("relaxed", "neutral")
FOLDED = ("carveToeDeep", "carveHeelDeep", "tuck", "squat", "land", "grab", "tuckGrab", "skiTuck", "skiSquat", "boardSeated")
GAP, NEAR = .008, .09  # m off the pants, and how near two points were at rest to be the hem and the cloth under it
SPOTS = np.array([(a, b, 2 - a - b) for a in range(3) for b in range(3 - a)]) / 2  # over a triangle


def spots(x, f):
    return np.einsum("kc,ncj->nkj", SPOTS, x[f]).reshape(-1, x.shape[1])


def nearest(p, q, chunk=256):
    """for each point `p` the index of the nearest of `q`"""
    p, q = p.astype(np.float32), q.astype(np.float32)
    qq = (q * q).sum(1)
    return np.concatenate([(qq - 2 * p[i:i + chunk] @ q.T).argmin(1) for i in range(0, len(p), chunk)])


def normals(x, f):
    n, each = np.zeros_like(x), np.cross(x[f[:, 1]] - x[f[:, 0]], x[f[:, 2]] - x[f[:, 0]])
    for k in range(3):
        np.add.at(n, f[:, k], each)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def around(f, n, x, rounds, keep=0.0):
    """values on a mesh's vertices averaged with their neighbours', `keep` of their own held each round"""
    e = np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]])
    e = np.concatenate([e, e[:, ::-1]])
    count = np.maximum(np.bincount(e[:, 0], minlength=n), 1)[:, None]
    for _ in range(rounds):
        s = np.zeros_like(x)
        np.add.at(s, e[:, 0], x[e[:, 1]])
        x = keep * x + (1 - keep) * s / count
    return x


def eased(p, move, over):
    """moves of points shared with those within about `over` m, so what is pushed swells and does not dent"""
    out = np.empty_like(move)
    for i in range(0, len(p), 512):
        near = np.exp(-((p[i:i + 512, None] - p[None]) ** 2).sum(2) / over ** 2)
        out[i:i + 512] = near @ move / near.sum(1, keepdims=True)
    return out


def over_thighs(p):
    """0..1 of the jacket's pattern: the hem in front and at the sides, where a thigh comes up under it"""
    return smoothstep(.09, .03, p[:, 1]) * smoothstep(C.HEM + .15, C.HEM + .05, p[:, 2])


def ride(jacket, pants, on):
    """the hem's weights those of the pants a little under it, less what its chains already hang on the hips. `on`: 0..1 a vertex"""
    own = pants.lf[~pants.lining]
    # a bent hip slides the pants up under the hem and pushes the crotch out, so it goes with cloth 2.5 cm below it, 6.5 in the middle
    lower = .025 + .04 * smoothstep(.14, .05, np.abs(jacket.bind[:, 0]))
    under = spots(pants.w, own)[nearest(jacket.bind - lower[:, None] * (0, 0, 1), spots(pants.bind, own))]
    under = around(jacket.lf, len(under), under, 4, .5)
    under[:, R.B["Hips"]] = np.maximum(under[:, R.B["Hips"]] - jacket.share, 0)
    w = (1 - on)[:, None] * jacket.w + on[:, None] * under / np.maximum(under.sum(1, keepdims=True), 1e-9)
    jacket.w = R.limit(w, np.where(jacket.share > 0, 2, 4))


def stand_off(jacket, pants, band, poses, reach, rounds=10):
    """moves the vertices `band` of the jacket, in the bind pose, off the pants near them in each of `poses`, no further than `reach` m"""
    jw = spread.chained(jacket.w[band], jacket.share[band], "Hips")
    own = pants.lf[~pants.lining]
    own = own[(pants.bind[own][:, :, 2] > .62).all(1)]
    pw, rest = spread.weights(pants.w), spots(pants.bind, own)
    lining = np.isin(band, jacket.lf[jacket.lining])
    posed = [V.posed(name) for name in poses]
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
            q, n = spots(cloth, own), spots(normals(cloth, pants.lf[~pants.lining]), own)
            k = nearest(at, q)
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
    on = over_thighs(jacket.lp) * body
    ride(jacket, pants, on)
    jacket.eased = np.maximum(jacket.eased, on)  # a shape of its own at rest, so its own normals
    band = np.nonzero(body & (jacket.lp[:, 2] < C.HEM + .18))[0]
    # a deep fold presses the thigh into the belly, where nobody sees it: standing the hem clear of that would flare it at rest
    stand_off(jacket, pants, band, FOLDED, .03)
    stand_off(jacket, pants, band, UPRIGHT, .03)
