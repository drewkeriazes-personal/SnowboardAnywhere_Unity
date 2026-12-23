"""The yeti's open mouth: a head of its own, drawn instead of the closed one while he snarls, roars or eats.

It is modelled gaping by OPEN, with its own lips, gums, teeth, tongue and throat, and shares every shape above the mouth
with the closed head (yeti_shape.skull), so the swap changes nothing but the mouth. Points marked "jaw's frame" are where
they would be with the jaw shut. The mesh is stored turned back to the shut jaw (`to_bind`), so the Jaw bone's turn means
the same on both heads.
"""
import numpy as np

import yeti_rig as Y
import yeti_shape as S
from sdf import capsule, ellipsoid, smax, smin, smoothstep

OPEN = .50  # rad the jaw is dropped by in the model
SHUT, WIDE = .34, .65  # the turns the game shows this head between


def turn(p, by):
    """p turned about the jaw's hinge, down at the front for a positive `by`"""
    c, s = np.cos(by), np.sin(by)
    y, z = p[:, 1] - Y.JAW[1], p[:, 2] - Y.JAW[2]
    return np.column_stack([p[:, 0], Y.JAW[1] + c * y - s * z, Y.JAW[2] + s * y + c * z])


def _arc(rx, y0, ry, z, n=9, to=90):
    """an arch round the front of the mouth, as points"""
    u = np.radians(np.linspace(-to, to, n))
    return np.column_stack([rx * np.sin(u), y0 - ry * np.cos(u), z(np.cos(u))])


def _tube(p, line, r):
    d = np.full(len(p), 9.)
    for i in range(len(line) - 1):
        d = np.minimum(d, capsule(p, line[i], line[i + 1], r[i], r[i + 1]))
    return d


def _bow(c):
    return np.maximum(c, 0) ** .6


_CORNER = .125 * np.tan(OPEN / 2)
_LIP_R = .013 + .007 * np.cos(np.radians(np.linspace(-90, 90, 13)))
LIP_UP = _arc(.150, -.285, .183, lambda c: 3.0 - _CORNER + (.034 + _CORNER) * _bow(c), 13)
LIP_LOW = _arc(.150, -.285, .165, lambda c: 3.0 + _CORNER - (.040 + _CORNER) * _bow(c), 13)  # jaw's frame
GUM_RX, GUM_Y, GUM_RY, GUM_R, GUM_UP, GUM_LOW = .110, -.262, .148, .018, 3.026, 2.962
_GUMS = [_arc(GUM_RX, GUM_Y, GUM_RY, lambda c, z=z: z + 0 * c, 13, 80) for z in (GUM_UP, GUM_LOW)]


def lips(p):
    return np.minimum(_tube(p, LIP_UP, _LIP_R), _tube(turn(p, -OPEN), LIP_LOW, _LIP_R))


def gums(p):
    r = np.full(13, GUM_R)
    return np.minimum(_tube(p, _GUMS[0], r), _tube(turn(p, -OPEN), _GUMS[1], r))


def cavity(p):
    """the inside of the open mouth, before the gums and lips stand in it"""
    j, mid = turn(p, -OPEN), turn(p, -OPEN / 2)
    d = smin(ellipsoid(mid, (0, -.360, 3.0), (.126, .270, .096)), ellipsoid(p, (0, -.270, 3.022), (.116, .155, .046)), .03)
    return smin(d, ellipsoid(j, (0, -.270, 2.964), (.114, .150, .046)), .03)


def head(p):
    q = np.column_stack([np.abs(p[:, 0]), p[:, 1:]])
    j = turn(q, -OPEN)
    jaw = smin(ellipsoid(j, (0, -.235, 2.895), (.188, .200, .108)), ellipsoid(j, (0, -.335, 2.865), (.110, .100, .070)), .055)
    d = smin(S.skull(q, ellipsoid(q, (0, -.295, 3.045), (.186, .185, .092))), jaw, .05)
    d = _snarl(d, q)
    d = smin(d, capsule(q, (.150, -.190, 3.06), (.154, -.225, 2.94), .042, .040), .05)  # the cheek stretched between them
    d = smax(d, -cavity(q), .014)
    d = smin(d, gums(q), .010)
    d = smin(d, lips(q), .018)
    return S.with_neck(d, q, p)


def _snarl(d, q):
    """the face drawn up round the roar: the nose wrinkled, a fold from it down each cheek, the cheeks pushed up at the eyes"""
    a, y, z = q.T
    front = smoothstep(-.12, -.24, y)
    d = smin(d, ellipsoid(q, (.112, -.325, 3.128), (.056, .034, .024)), .030)
    for i in range(4):  # chevrons over the bridge
        d = d + .0065 * np.exp(-((z - (3.142 + .027 * i) - .55 * a) / .0075) ** 2) * smoothstep(.066, .036, a) * front
    fold = ((z - 3.100) + 1.05 * (a - .088)) / 1.45
    d = d + .0075 * np.exp(-(fold / .017) ** 2) * smoothstep(.070, .092, a) * smoothstep(.185, .145, a) * front
    return d - .009 * np.exp(-((fold - .028) / .020) ** 2) * smoothstep(.070, .092, a) * smoothstep(.175, .140, a) * front


UPPER = ((6, .030, .0130), (19, .032, .0130), (38, .070, .0185), (54, .036, .0140), (68, .030, .0135))  # deg, length, radius
LOWER = ((5, .025, .0110), (14.5, .026, .0110), (26, .060, .0170), (43, .030, .0135), (58, .026, .0135))


def teeth():
    """(root, tip, radius): the upper row on the head, the lower in the jaw's frame. The low fangs pass before the high"""
    out = []
    for rows, z, way in ((UPPER, GUM_UP, -1), (LOWER, GUM_LOW, 1)):
        row = []
        for deg, n, r in rows:
            for s in (-1, 1):
                u = np.radians(deg) * s
                at = np.array([GUM_RX * np.sin(u), GUM_Y - GUM_RY * np.cos(u), z])
                row.append((at, at * (.97, 1, 1) + (0, .004, way * (GUM_R + n)), r))
        out.append(row)
    return out


def weights(p):
    """the open head's skin weights: the jaw by the angle under the hinge, soft over the cheeks"""
    y, z = p[:, 1], p[:, 2]
    neck = smoothstep(2.90, 2.76, z) * smoothstep(-.20, 0, y)
    angle = np.arctan2(Y.JAW[2] - z, np.maximum(Y.JAW[1] - y, 1e-4))
    front = smoothstep(.06, .40, angle)
    back = smoothstep(.055, -.055, z - 2.965 + .5 * (y + .16))
    jaw = (back + (front - back) * smoothstep(-.13, -.21, y)) * smoothstep(.12, -.12, y) * (1 - neck)
    return Y.face_weights(p, turn(p, -OPEN), neck, jaw, 0)


def _jaw(by):
    m = {n: np.eye(4) for n in Y.NAMES}
    c, s = np.cos(by), np.sin(by)
    r = np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
    for n in ("Jaw", "LipLow"):
        m[n][:3, :3], m[n][:3, 3] = r, Y.JAW - r @ Y.JAW
    return np.array([m[n] for n in Y.NAMES])


def to_bind(p, w):
    """drawn points of the open head with the jaw turned shut, as its mesh is stored, and the turn that opens each"""
    m = np.einsum("vb,bij->vij", w, _jaw(OPEN))
    back = np.linalg.inv(m[:, :3, :3])
    return np.einsum("vij,vj->vi", back, p - m[:, :3, 3]), m[:, :3, :3]


def bare(p, bind):
    """1 on the open head's face, lips and mouth"""
    inside = np.maximum(smoothstep(.022, .010, cavity(p)), smoothstep(.022, .010, lips(p)))
    return np.maximum(S.bare_head(bind), inside)


# ---- keeping hair out of it ----

def crossing(head_at, jaw_at, wide, ahead, slack=0):
    """
    which points stand in the mouth or in front of it: `head_at` and `jaw_at` are a point's place in the head's and the
    jaw's drawing frames in some pose, `wide` whether that pose shows the open head, `ahead` how far out in front to look,
    `slack` how much nearer the lips than the build keeps clear
    """
    ax, y = np.abs(head_at[..., 0]), head_at[..., 1]
    x = np.minimum(ax, .17)
    top, low = (3.046, 2.944) if wide else (Y.mouth_z(x) + .040, Y.mouth_z(x) - .044)
    near = (ax < (.158 if wide else .150) - slack) & (y < (-.07 if wide else -.25)) & (y > -ahead)
    return near & (head_at[..., 2] < top - slack) & (jaw_at[..., 2] > low + slack)
