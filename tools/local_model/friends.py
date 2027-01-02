"""
The local's two friends, one at the bar and one on the floor at a game: what they wear, in other colours.
"""
import numpy as np

import clothes as G
import cloth_cut as C
import kit_paint as K
import kit_shapes as S
from sdf import smax, smin, smoothstep

SLATE, ORANGE = np.array([.050, .054, .062]), np.array([.520, .120, .022])  # the first one's helmet and trousers
RUST, COAL, SANDY = np.array([.300, .085, .035]), np.array([.022, .023, .026]), np.array([.235, .135, .070])  # the second's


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


def rust(paint):
    """one of the local's own knits in another colour"""
    def f(p, n):
        c = paint(p, n)
        c.own *= RUST / G.TEE
        return c
    return f


def black_joggers(p, n):
    c = G.joggers(p, n)
    c.own *= COAL / G.JOGGERS
    return c


def socks(p):
    """thick wool socks, up under the cuffs of his joggers"""
    q = C.left(p)
    foot, _, _ = G.slipper(q + [0, 0, .004])
    leg = smax(np.hypot(q[:, 0] - .100, q[:, 1] - .018) - .043, np.abs(q[:, 2] - .105) - .055, .01)
    return smin(foot + .004, leg, .025)


def sock_paint(p, n):
    """cream wool, ribbed up the leg, grey at the toe"""
    c = G.Coat(len(p), tint=0, smooth=.10, weave=G.KNIT)
    q = C.left(p)
    c.own[:] = G.WOOL * (1 + .06 * G.noise(p, .005, 4))[:, None]
    c.fill(smoothstep(-.150, -.154, q[:, 1]), SLATE * 2.2)
    G._rib(c, smoothstep(.070, .076, q[:, 2]), np.arctan2(q[:, 0] - .1, q[:, 1] - .018) * .043)
    return c
