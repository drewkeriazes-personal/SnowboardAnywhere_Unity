"""
The snowboard binding (one mesh for both feet, rigid): a moulded baseplate with a disc and a heel cup, a tall curved
highback leaned forward, and padded ankle and toe straps with ratchets, modelled round the rider's boot.

Frame: RiderRig's binding transform (x across the board, toe edge +x, heel edge -x; y up; z along the board), the boot's
ankle anchor at (-0.04, 0.01 + ANKLE_H, 0), so the game swaps this mesh in for its four boxes with no IK change. The
shapes are symmetric in z (ratchets on both sides), so the same mesh serves the left and the right foot. In Blender the
mesh is stored as (-x, -z, y), which the Unity FBX preset turns back into this frame.

Regions (each its own material slot, so the game colours them as it likes): plate, highback, straps. Vertex colour G
darkens the ratchets and ladders inside the straps' slot.
"""
import numpy as np

import garments as G
import rider_parts as R
from sdf import capsule, ellipsoid, rbox, smax, smin, smoothstep

SLOTS = ["BindingPlate", "BindingHighback", "BindingStraps"]
COLOURS = {  # the black plate, red highback and white straps of Drew's reference 9 (white board)
    "BindingPlate": (0x1b1b1d, 0.55, 0.0), "BindingHighback": (0xb8212a, 0.45, 0.0), "BindingStraps": (0xe6e6e8, 0.7, 0.0),
}
ANKLE = np.array([-0.04, 0.01 + R.ANKLE_H, 0.0])
LEAN = np.radians(16.0)  # the highback's forward lean: a riding shin leans 30 degrees or more over the boot
HIGHBACK_TOP = 0.27
DARK = 0.28  # vertex colour G on the ratchets and ladders


def _boot():
    """the rider's left boot (bind pose) in the binding's frame: x toe, y up, z along the board"""
    boots = G.boot_left()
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
        half = np.radians(100) - np.radians(55) * smoothstep(0.05, HIGHBACK_TOP, y)  # wraps the heel, tapers up
        flare = 0.118 + 0.035 * smoothstep(0.12, HIGHBACK_TOP, y)  # opening out above the boot, round the pant leg
        shell = np.abs(rho - flare) - 0.005  # 1 cm thick
        d = smax(shell, (ang - half) * 0.1, 0.006)
        top = HIGHBACK_TOP - 0.06 * np.clip(ang / np.radians(50), 0, 1)  # the top cut at an angle toward the sides
        d = smax(d, smax(y - top, 0.03 - y, 0.01), 0.008)
        window = smax(np.abs(y - 0.18) - 0.045, (ang - np.radians(16)) * 0.1, 0.01)
        return smax(d, -window, 0.006)
    return f


def _arch(p, base, tilt, span, rise, thick, width):
    """
    a padded strap: a band arching over the boot from one side wall to the other, in a plane through `base` (x, y)
    leaned by `tilt` (radians, + toward the toe); `span` its half-width along the board, `rise` its height over the base
    """
    up = np.array([np.sin(tilt), np.cos(tilt)])
    dx, dy = p[:, 0] - base[0], p[:, 1] - base[1]
    h = dx * up[0] + dy * up[1]  # up the strap's plane
    n = dx * up[1] - dy * up[0]  # across it
    z = p[:, 2]
    k = np.hypot(z / span, np.maximum(h, 0) / rise)
    ring = np.abs(k - 1) * min(span, rise) - thick / 2
    ring = np.maximum(ring, -h)  # the ends stand on the walls (ankle) or the plate (toe)
    return smax(ring, np.abs(n) - width / 2, 0.006)


def straps(boot):
    """the padded ankle strap over the instep and the narrower toe strap over the toe cap, both clear of the boot"""
    def f(p):
        ankle = _arch(p, (-0.035, 0.035), np.radians(42), 0.1, 0.175, 0.02, 0.055)
        toe = _arch(p, (0.112, 0.012), np.radians(10), 0.082, 0.128, 0.014, 0.036)
        return np.minimum(ankle, toe)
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


BOX = ((-0.17, -0.02, -0.13), (0.20, 0.30, 0.13))
CELL, TRIS = 0.0022, 900
