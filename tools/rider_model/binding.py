"""
The snowboard binding (one mesh for both feet, rigid): a moulded baseplate with a disc and a heel cup, a tall curved
highback leaned forward, and padded ankle and toe straps with ratchets, modelled round the rider's boot.

Frame: RiderRig's binding transform (x across the board, toe edge +x, heel edge -x; y up; z along the board), the boot's
ankle anchor at (-0.04, 0.01 + ANKLE_H, 0), so the game swaps this mesh in for its four boxes with no IK change. The
shapes are symmetric in z (ratchets on both sides), so the same mesh serves the left and the right foot. In Blender the
mesh is stored as (-x, -z, y), which the Unity FBX preset turns back into this frame.

Regions (each its own material slot, so the game colours them as it likes): plate, highback, straps. paint() is their
texture (kit_atlas.py).
"""
import numpy as np

import kit_paint as Q
import kit_shapes as K
import rider_parts as R
from sdf import capsule, ellipsoid, rbox, smax, smin, smoothstep

SLOTS = ["BindingPlate", "BindingHighback", "BindingStraps"]
COLOURS = {  # shown in Blender only; the game's come from the outfit
    "BindingPlate": 0x1b1b1d, "BindingHighback": 0xb8212a, "BindingStraps": 0xe6e6e8,
}
ANKLE = np.array([-0.04, 0.01 + R.ANKLE_H, 0.0])
LEAN = np.radians(16.0)  # the highback's forward lean: a riding shin leans 30 degrees or more over the boot
HIGHBACK_TOP = 0.27


def _boot():
    """the rider's left boot (bind pose), without its laces and rand, in the binding's frame: x toe, y up, z along the board"""
    boots = K._upper
    foot = R.J[R.B["LeftFoot"]]

    def f(p):
        q = np.stack([foot[0] + p[:, 2], -(p[:, 0] - ANKLE[0]), foot[2] + p[:, 1] - ANKLE[1]], axis=1)
        return boots(q)
    return f


def _plan_rect(p, hx, hz, r):
    """a rounded rectangle in the x-z plan, centred on the origin (negative inside)"""
    qx = np.abs(p[:, 0]) - (hx - r)
    qz = np.abs(p[:, 2]) - (hz - r)
    return np.hypot(np.maximum(qx, 0), np.maximum(qz, 0)) + np.minimum(np.maximum(qx, qz), 0) - r


def plate(boot):
    """the tray: a rounded baseplate, the raised disc with four screw holes, the heel cup and side walls round the boot"""
    def f(p):
        x, y, z = p[:, 0], p[:, 1], p[:, 2]
        base = smax(_plan_rect(p, 0.15, 0.10, 0.045), np.abs(y) - 0.01, 0.004)
        groove = smax(np.abs(np.hypot(x, z) - 0.075) - 0.0025, 0.007 - y, 0.001)  # round the disc, flush with the bed
        d = smax(base, -groove, 0.0015)
        for sx, sz in ((0.03, 0.03), (-0.03, 0.03), (0.03, -0.03), (-0.03, -0.03)):
            hole = np.maximum(np.hypot(x - sx, z - sz) - 0.006, 0.0105 - y)
            d = smax(d, -hole, 0.002)
        wall_h = 0.085 - 0.04 * smoothstep(-0.08, 0.07, x)  # high round the heel, low along the instep
        wall = smax(np.abs(boot(p) - 0.013) - 0.005, smax(y - wall_h, x - 0.085, 0.01), 0.004)
        d = smin(d, smax(wall, -y, 0.004), 0.006)
        q = np.stack([x, y, np.abs(z)], axis=1)
        return smin(d, ellipsoid(q, (-0.075, 0.07, 0.102), (0.018, 0.018, 0.008)), 0.004)  # the highback's hinges
    return f


def highback():
    """a curved fin round the back of the calf: tapering toward the top, leaned forward, with a window cut through"""
    def f(p):
        x, y, z = p[:, 0], p[:, 1], p[:, 2]
        ax = ANKLE[0] + np.tan(LEAN) * np.maximum(y - 0.13, 0)  # the axis it curves round, leaned above the heel
        rho = np.hypot(x - ax, z)
        ang = np.abs(np.arctan2(z, -(x - ax)))  # 0 straight behind the heel
        half = np.radians(98) - np.radians(52) * smoothstep(0.06, 0.20, y)  # wraps the heel; a calf leans past its top's sides
        flare = 0.120 + 0.045 * smoothstep(0.10, HIGHBACK_TOP, y)  # opening out above the boot, round the pant leg
        shell = np.abs(rho - flare) - 0.005  # 1 cm thick
        d = smax(shell, (ang - half) * 0.1, 0.006)
        top = HIGHBACK_TOP - 0.045 * np.clip(ang / np.radians(50), 0, 1)  # the top cut at an angle toward the sides
        d = smax(d, smax(y - top, 0.03 - y, 0.01), 0.008)
        window = smax(np.abs(y - 0.135) - 0.026, np.abs(ang - np.radians(24)) * 0.1 - 0.010, 0.008)  # two slots
        return smax(d, -window, 0.006)
    return f


def _hug(p, boot, base, tilt, width, thick, floor):
    """
    a strap laid over the boot: the layer `thick` over it, in a band `width` wide round a plane through `base` (x, y) leaned
    by `tilt` (radians, + toward the toe), down to the height `floor` on both sides
    """
    across = (p[:, 0] - base[0]) * np.cos(tilt) - (p[:, 1] - base[1]) * np.sin(tilt)
    over = np.abs(boot - 0.005 - thick / 2) - thick / 2
    return smax(smax(over, np.abs(across) - width / 2, 0.004), floor - p[:, 1], 0.004)


def straps(boot):
    """the padded ankle strap over the instep and the narrower cap strap round the toe"""
    def f(p):
        b = boot(p)
        return np.minimum(_hug(p, b, (0.022, 0.085), np.radians(48), 0.054, 0.013, 0.045),
                          _hug(p, b, (0.118, 0.035), np.radians(14), 0.034, 0.010, 0.012))
    return f


def ratchets(p):
    """the buckles and ladders on both sides of each strap (mirrored in z)"""
    q = p.copy()
    q[:, 2] = np.abs(q[:, 2])
    buckle = rbox(q, (-0.03, 0.05, 0.094), (0.018, 0.012, 0.007), 0.004)  # on the side wall
    ladder = capsule(q, (-0.03, 0.055, 0.093), (0.005, 0.10, 0.086), 0.0055)  # rigid, from the buckle up the pad
    toe_buckle = rbox(q, (0.112, 0.03, 0.082), (0.013, 0.009, 0.006), 0.003)  # on the toe strap's side
    toe_ladder = capsule(q, (0.112, 0.035, 0.08), (0.13, 0.07, 0.07), 0.0045)
    return np.minimum(np.minimum(buckle, ladder), np.minimum(toe_buckle, toe_ladder))


def regions():
    boot = _boot()
    s = straps(boot)
    return {"BindingPlate": plate(boot), "BindingHighback": highback(), "BindingStraps": lambda p: np.minimum(s(p), ratchets(p))}


def shape():
    r = regions()
    return lambda p: np.minimum(smin(r["BindingPlate"](p), r["BindingHighback"](p), 0.008), r["BindingStraps"](p))


def shape_blender():
    """the same in Blender's frame, as the mesh is stored: (-x, -z, y)"""
    f = shape()
    return lambda p: f(own(p))


def own(p):
    return np.stack([-p[:, 0], p[:, 2], -p[:, 1]], axis=1)


def paint(p, n):
    """moulded black plate, a ribbed highback the outfit tints, padded straps in dark leather, their ratchets and ladders"""
    c = Q.Coat(len(p), smooth=.40, tint=0, weave=Q.PLASTIC)
    q = own(p)
    x, y, z = q.T
    r = regions()
    near = np.stack([r[s](q) for s in SLOTS], axis=1).argmin(axis=1)
    c.fill(np.ones(len(p)), Q.BLACK * 1.35)
    up, ang = y, np.arctan2(z, -(x - ANKLE[0]))
    back = near == 1
    c.fill(back * 1.0, np.array([.9] * 3), 1, .44)
    c.h += back * 1.4 * Q.MM * smoothstep(.35, .75, np.abs(((up - .3 * np.abs(ang) * .12) / .021) % 1 - .5) * 2) * (up > .065) * (up < .235)
    c.shade(back * smoothstep(.232, .236, up), .35)  # the soft top edge
    strap = near == 2
    c.fill(strap * 1.0, Q.CHARCOAL * .9, 0, .34, Q.LEATHER)
    ribs = np.abs((z / .017) % 1 - .5)
    c.h += strap * (-1.3 * Q.MM) * np.exp(-((ribs) / .10) ** 2) * (np.abs(z) < .07)
    c.shade(strap * np.exp(-((ribs) / .10) ** 2) * (np.abs(z) < .07), .6)
    c.fill(strap * (np.abs(z) < .0062) * 1.0, None, None, .5, Q.PLASTIC, accent=0)
    rat = ratchets(q)
    metal = strap & (rat < .0008)
    c.fill(metal * 1.0, Q.STEEL * .8, 0, .62, 0)
    c.h += metal * .9 * Q.MM * np.sin(up * 2 * np.pi / .0036)
    disc = (near == 0) & (np.hypot(x, z) < .073) & (y > .006)
    c.fill(disc * 1.0, Q.CHARCOAL * 1.5, 0, .4)
    c.h += disc * .5 * Q.MM * np.sin(np.arctan2(z, x) * 40)
    return c
