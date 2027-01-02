"""Hung cloth put right after the solver: its crumples let out, its edges run smooth, and a tee held clear of what is under it."""
import numpy as np

import body_pose as B
import clothes as G
import flesh as F
import kit_bake as T
from sdf import smoothstep


def _eased(v, a, b, held, rounds, back=0.0):
    """
    points drawn toward the middle of their neighbours (edges a to b and back), the `held` ones left; `back`: and out again by
    this after each round, which takes out the small lumps without drawing the whole in (Taubin 1995)
    """
    a, b = np.concatenate([a, b]), np.concatenate([b, a])
    n = np.bincount(a, minlength=len(v))[:, None]
    for _ in range(rounds):
        for by in (.6, -back) if back else (.6,):
            near = np.stack([np.bincount(a, v[b, k], len(v)) for k in range(3)], 1) / np.maximum(n, 1)
            v = np.where(held[:, None] | (n == 0), v, v + by * (near - v))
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
    hung = _eased(even_rim(quads, hung), quads.ravel(), np.roll(quads, -1, 1).ravel(), rim, 90, .62)
    return hung + G.settled(p) - p


def eased(quads, v, rounds):
    """a cloth's folds let out, its edges held"""
    rim = np.bincount(quads.ravel(), minlength=len(v)) < 4
    return _eased(v, quads.ravel(), np.roll(quads, -1, 1).ravel(), rim, rounds, .62)


ARM_GAP, LAP_GAP = .0080, .0110  # m a tee keeps off his arm, for the doubled hem inside it, and its hem off his joggers
TURN = .925  # the pattern's height a tee's front hem turns up under itself from, when he sits on the floor


def clear_of(s, laid=False):
    """
    a tee held off his own arms and the joggers made last: it is draped on a manikin, whose arms are thinner than his. What is
    moved takes its neighbours with it, so no dent shows. `laid`: and the front of its hem let down onto his lap, where it juts out
    """
    arms, lap = [F.arm(s.pose, side) for side in ("Left", "Right")], s.parts[-1]
    tree, lift = T.tree(lap.hv, lap.hf), T.vertex_normals(lap.hv, lap.hf)

    def off_arms(v):
        out = np.zeros_like(v)
        for arm in arms:
            d = arm(v)
            at = np.nonzero(d < ARM_GAP)[0]
            if len(at):
                way = np.stack([arm(v[at] + e) - arm(v[at] - e) for e in np.eye(3) * .001], 1)
                out[at] += T.unit(way) * (ARM_GAP - d[at])[:, None]
        return out

    def off_lap(v, low):
        out = np.zeros_like(v)
        for i in np.nonzero(low)[0]:
            hit, _, face, far = tree.find_nearest(v[i].tolist())
            n = T.unit(lift[lap.hf[face]].mean(0)[None])[0]
            inside = LAP_GAP - (v[i] - np.array(hit[:])) @ n
            if far < .045 and inside > 0:
                out[i] = n * inside
        return out

    def down(p, v):
        front = smoothstep(.01, -.05, p[:, 1])
        for i in np.nonzero(front * (p[:, 2] < G.TEE_HEM + .11))[0]:
            hit, _, _, far = tree.find_nearest(v[i].tolist())
            v[i] += (np.array(hit[:]) - v[i]) * front[i] * smoothstep(.11, .01, p[i, 2] - G.TEE_HEM) * max(far - LAP_GAP, 0) / far
        # between his thighs its last centimetres turn up under it: they run on down the lap from a line above the turn instead
        round_ = np.arctan2(p[:, 0], -p[:, 1])
        line = np.nonzero((np.abs(p[:, 2] - TURN) < .006) & (np.abs(round_) < 1.4))[0]
        line = line[np.argsort(round_[line])]
        for i in np.nonzero((p[:, 2] < TURN) & (np.abs(round_) < 1.1))[0]:
            at = np.array([np.interp(round_[i], round_[line], v[line, k]) for k in range(3)])
            _, n, _, _ = tree.find_nearest(at.tolist())
            way = np.array([0, -.5, -1.0]) - np.array(n[:]) * (n[1] * -.5 - n[2])
            v[i] += (at + B.unit(way) * (TURN - p[i, 2]) * .6 - v[i]) * smoothstep(1.1, .7, abs(round_[i]))
        return v

    def f(p, quads, hung):
        a, b = quads.ravel(), np.roll(quads, -1, 1).ravel()
        low, v = p[:, 2] < G.TEE_HEM + .12, hung.copy()
        if laid:
            v = _eased(even_rim(quads, down(p, v)), a, b, p[:, 2] > G.TEE_HEM + .14, 40)
        for _ in range(8):
            push = off_arms(v) + off_lap(v, low)
            far = np.linalg.norm(push, axis=1)
            near = push.copy()
            for _ in range(6):
                total, n = np.zeros_like(v), np.zeros(len(v))
                for i, j in ((a, b), (b, a)):
                    np.add.at(total, i, near[j])
                    np.add.at(n, i, 1)
                near = np.where((far > 0)[:, None], push, .9 * total / n[:, None])
            v += near
        print(f"  tee moved {np.linalg.norm(v - hung, axis=1).max() * 1000:.0f} mm at most; within his arms now "
              f"{sum((arm(v) < .004).sum() for arm in arms)} points", flush=True)
        return v
    return f
