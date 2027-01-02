"""
The parts of the local's face that move, and the look it is made with: which bone each point goes with (the lids, the corners
of the mouth with the cheeks over them, and the brows), and a smile. head_shape.py's frame; no bpy here.
"""
import numpy as np

import body_pose as B
import head_shape as H
import rider_parts as R
from sdf import smoothstep


def _bump(p, at, size):
    """1 at `at` (x, z), down to 0 smoothly at `size` from it"""
    r = np.hypot((p[:, 0] - at[0]) / size[0], (p[:, 2] - at[1]) / size[1])
    return smoothstep(1, 0, r)


def weights(p):
    """the skin's and the hair's, by where it is rooted: on all of his bones"""
    out = np.concatenate([R.w_head_skin(p), np.zeros((len(p), len(B.NAMES) - len(R.BONES)))], 1)
    s = np.column_stack([np.abs(p[:, 0]), p[:, 1:]])
    q, front = s - H.EYE, smoothstep(-.035, -.060, p[:, 1])
    lid = smoothstep(.0175, .0146, np.linalg.norm(q, axis=1)) * smoothstep(-.0012, .0012, q[:, 2] - .05 * q[:, 0]) \
        * (q[:, 1] < .002) * smoothstep(.0125, .0060, q[:, 2])
    mouth = np.maximum(_bump(s, (.0265, H.MOUTH_Z), (.027, .020)), .42 * _bump(s, (.0400, 1.6690), (.026, .024))) * front
    brow = _bump(s, (.0280, 1.7345), (.034, .016)) * front * (1 - lid)
    left = p[:, 0] > 0
    for name, w in (("Lid", lid), ("Mouth", mouth), ("Brow", brow)):
        out *= (1 - w)[:, None]
        out[:, B.AT["Left" + name]], out[:, B.AT["Right" + name]] = w * left, w * ~left
    return out


def smiling(k):
    """points of a face smiling by `k`, taken back to the face at rest: the corners of the mouth up and out, the cheeks with them"""
    def rest(p):
        x = np.abs(p[:, 0])
        near = smoothstep(.030, .010, np.abs(p[:, 2] - H.MOUTH_Z - .004)) * (p[:, 1] < -.03)
        corner = smoothstep(.004, .024, x) * smoothstep(.060, .034, x) * near
        q = p.copy()
        q[:, 2] -= .0075 * k * corner
        q[:, 0] *= 1 - .20 * k * smoothstep(.0, .020, x) * smoothstep(.060, .034, x) * near
        return q
    return rest
