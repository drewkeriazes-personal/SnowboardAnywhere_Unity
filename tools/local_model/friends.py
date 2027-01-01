"""
The local's two friends, seen across the room: what they wear in other colours, and how the second one's face differs.
"""
import numpy as np

import clothes as G
import cloth_cut as C
import head_shape as H
import kit_paint as K
import kit_shapes as S
from sdf import smoothstep

SLATE, ORANGE = np.array([.050, .054, .062]), np.array([.520, .120, .022])  # the first one's helmet and trousers
OLIVE, COAL, SANDY = np.array([.070, .066, .036]), np.array([.022, .023, .026]), np.array([.235, .135, .070])  # the second's


def slate_helmet(p, n):
    return G.dyed(K.helmet, SLATE, (.03, .03, .03))(p, n)


def orange_trousers(p):
    """orange, black from the shin down inside"""
    q = C.left(p)
    guard = K.box(q[:, 0] - .070, p[:, 2] - .120, .050, .110, .012)
    k = smoothstep(.0008, -.0008, guard)
    return ORANGE + (G.VEST - ORANGE) * k[:, None]


def red_lens(p, n):
    """a fire mirror: red, going to amber where it looks up"""
    c = K.goggle_lens(p, n)
    up = smoothstep(1.700, 1.760, S.head_space(p)[:, 2])[:, None]
    c.own = c.own + c.dye[:, None] * (np.array([.62, .045, .012]) * (1 - up) + np.array([.72, .24, .020]) * up)
    c.dye = np.zeros(len(p))
    return c


def olive_collar(p, n):
    c = G.vest_yoke(p, n)
    c.own[:] = OLIVE
    return c


def smoke_lens(p, n):
    """a clear brown lens, pushed up on a dark helmet"""
    return G.dyed(K.goggle_lens, (.085, .060, .052))(p, n)


def smile(p):
    """points of a smiling face, taken back to the face at rest: the corners of the mouth up and out, the cheeks with them"""
    x = np.abs(p[:, 0])
    near = smoothstep(.030, .010, np.abs(p[:, 2] - H.MOUTH_Z - .004)) * (p[:, 1] < -.03)
    corner = smoothstep(.004, .024, x) * smoothstep(.060, .034, x) * near
    q = p.copy()
    q[:, 2] -= .0075 * corner
    q[:, 0] *= 1 - .20 * smoothstep(.0, .020, x) * smoothstep(.060, .034, x) * near
    return q
