"""The colour, smoothness and fine relief of the local's skin at points of his head (head_shape.py's frame). Linear colour."""
import numpy as np

import hair as A
import head_shape as H
from kit_paint import noise
from sdf import smoothstep

BASE = np.array([.500, .290, .205])
RED, PALE, LIP, SHADOW = np.array([.48, .200, .140]), np.array([.560, .345, .255]), np.array([.40, .150,
    .120]), np.array([.215, .135, .095])
MOLES = [(-.0440, 1.6560, .0014), (-.0405, 1.6240, .0015), (-.0180, 1.6120, .0008)]  # (x, z, radius) on his right


def blob(p, c, r):
    return np.exp(-(((p - np.asarray(c)) / np.asarray(r)) ** 2).sum(1))


def mix(a, b, k):
    return a + (b - a) * np.clip(k, 0, 1)[:, None]


def full(p):
    """0..1: where a full beard stands: as stubble, the lip's joined to the cheeks' round the corners of the mouth"""
    x, z = np.abs(p[:, 0]), p[:, 2]
    joined = smoothstep(.048, .040, x) * smoothstep(1.668, 1.660, z) * smoothstep(1.60, 1.62, z) * (p[:, 1] < -.03)
    mouth = np.maximum(x / .0215, np.abs(z - H.MOUTH_Z + .0005) / .0048)
    return np.maximum(beard(p), joined * smoothstep(.85, 1.15, mouth))


def beard(p):
    """0..1: where stubble grows: jaw, chin, cheeks' lower part, lip, and down onto the neck"""
    x, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]
    line = 1.650 + .9 * np.maximum(x - .030, 0) + .55 * np.maximum(y + .045, 0)  # the cheek's line, up into the sideburn
    k = smoothstep(line + .008, line - .010, z) * smoothstep(1.545, 1.580, z - .25 * np.maximum(y, -.05)) * smoothstep(.030, .012, y)
    lip = smoothstep(.0300, .0240, x) * smoothstep(1.670, 1.664, z) * smoothstep(1.6475, 1.6500, z)
    mouth = np.maximum(x / .0275, np.abs(z - H.MOUTH_Z + .0005) / .0062)
    k = np.maximum(k, lip) * smoothstep(.85, 1.15, mouth)
    return k * (1 - .5 * blob(p * [1, 0, 1], (0, 0, 1.6290), (.020, 1, .004)))


def brow(s):
    """0..1: the skin's shade under the left brow's hairs, soft at its edges"""
    line = np.array(A.BROW)
    off = np.abs(s[:, 2] - np.interp(s[:, 0], line[:, 0], line[:, 1]))
    half = np.interp(s[:, 0], [.007, .014, .030, .044, .053], [.0022, .0042, .0040, .0028, .0008])
    along = smoothstep(.0055, .0105, s[:, 0]) * smoothstep(.0535, .0470, s[:, 0])
    return smoothstep(1.25, .35, off / half) * along * (s[:, 1] < -.03)


def head(p, stubble=.55, scalp=None):
    """(linear colour, smoothness, relief in metres) of the bare skin; `scalp` over 0 where hair stands on it, and its colour"""
    n = len(p)
    s = np.column_stack([np.abs(p[:, 0]), p[:, 1:]])
    c = np.tile(BASE, (n, 1))
    c = mix(c, RED, .55 * blob(s, (.040, -.065, 1.682), (.022, .04, .018)))           # cheeks
    c = mix(c, RED, .70 * blob(p, (0, -.112, 1.678), (.015, .018, .014)))             # the nose's tip
    c = mix(c, RED, .75 * smoothstep(.066, .082, s[:, 0]) * smoothstep(-.02, .0, p[:, 1]))  # ears
    c = mix(c, PALE, .55 * blob(p, (0, -.085, 1.775), (.05, .04, .028)))              # forehead
    c = mix(c, RED * .80, .38 * blob(s, (.030, -.080, 1.7080), (.014, .02, .0065)))    # under the eyes
    c = mix(c, RED * .85, .30 * blob(s, (.032, -.080, 1.7270), (.015, .02, .0050)))
    c *= (1 + .055 * noise(p, .010, 1) + .045 * noise(p, .0032, 2) + .03 * noise(p, .0013, 3))[:, None]
    c = mix(c, c * (1.12, .90, .86), .5 * np.clip(noise(p, .018, 4), 0, 1))
    grow = beard(p)
    dots = np.clip(noise(p, .00085, 5) * 1.5 + .35, 0, 1) * (.65 + .35 * noise(p, .006, 6))
    c = mix(c, SHADOW * .62, grow * stubble * (.24 + .76 * dots))
    m = np.maximum(s[:, 0] / .0262, 1e-6)
    edge = np.where(p[:, 2] > H.MOUTH_Z, .0078 - .0010 * np.exp(-(p[:, 0] / .0035) ** 2), .0098)  # a dip in the bow's middle
    tall = np.maximum(edge * (1 - np.clip(m, 0, 1) ** 2.4) ** .8, .0006)
    lips = smoothstep(1.12, .78, np.abs(p[:, 2] - H.MOUTH_Z) / tall) * smoothstep(1.02, .90, m) * (p[:, 1] < -.07)
    c = mix(c, LIP, .62 * lips)
    c = mix(c, LIP * .35, .70 * np.exp(-((p[:, 2] - H.MOUTH_Z - .6 * p[:, 0] ** 2) / .0009) ** 2) * (s[:, 0] < .026) * (p[:, 1] < -.07))
    c = mix(c, A.BROW_COLOUR * 1.6, .62 * brow(s) * (.55 + .45 * dots))
    for x, z, r in MOLES:
        c = mix(c, np.array([.10, .040, .025]), .88 * smoothstep(1.25, .75, np.hypot(p[:, 0] - x, p[:, 2] - z) / r) * (p[:, 1] < 0))
    if scalp is not None:
        above, colour = scalp
        thick = smoothstep(-.004, .012, above(p) + .004 * (dots - .5))
        c = mix(c, colour * .55, .97 * thick * smoothstep(.002, .006, H.ear(s)))
    rough = .40 + .10 * blob(p, (0, -.10, 1.70), (.018, .03, .04)) + .06 * blob(p, (0, -.09, 1.77), (.05, .04,
        .03)) + .16 * lips - .10 * grow * stubble
    relief = .00010 * noise(p, .0011, 7) + .00006 * noise(p, .0006, 8) + .00005 * grow * stubble * dots
    return np.clip(c, 0, 1), rough + .05 * noise(p, .004, 9), relief
