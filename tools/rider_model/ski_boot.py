"""
The ski boot as a distance field and its paint, no bpy: a hard lower shell and a cuff turning on the ankle, two buckles on each,
a power strap, and the flat toe and heel lugs a ski's binding holds. build_gear.py makes the meshes.

It is the rider's left one in the bind pose (kit_shapes.py's frame). The sole is as long as the binding is set for
(SkiShape.HalfSole) and the shaft no wider than the snowboard boot's, which the pants were hung over. The other sizes are
estimated from photos.
"""
import numpy as np

import kit_paint as Q
import kit_shapes as K
import rider_parts as R
from sdf import Loft, rbox, smax, smin, smoothstep

MM = .001
TOE, HEEL = -.215, .095  # the sole's ends: 31 cm
BOX = (.02, -.232, -.045), (.185, .125, .285)
DARK = Q.BLACK * 1.25
PIVOT = .004, .102
LOWER = (-.140, .26), (-.094, .34)  # the shell's buckles: where over the sole's side (y), and how far each leans back
UPPER = (.137, .16), (.222, .06)  # the cuff's: how high at the side, and how far each climbs to the front

_foot = Loft([(-.206, 0, .036, .028, .027, .022, .019), (-.188, 0, .038, .041, .038, .024, .026), (-.150, 0, .046, .0515, .0480, .027, .031),
              (-.108, 0, .052, .0525, .0480, .033, .038), (-.066, 0, .062, .0490, .0460, .043, .054), (-.022, 0, .078, .0480, .0460, .057, .066),
              (.030, 0, .082, .0480, .0465, .062, .066), (.070, 0, .078, .0430, .0420, .055, .060), (.088, 0, .068, .0330, .0320, .043, .045)],
             axis="y", n=2.9, round_r=.012)
_shaft = Loft([(.050, 0, .018, .0500, .0490, .066, .064), (.100, 0, .014, .0530, .0515, .070, .066), (.140, 0, .012, .0545, .0530, .068, .067),
               (.200, 0, .007, .0555, .0540, .063, .066), (.292, 0, .003, .0565, .0550, .061, .064)], n=2.3, round_r=.008)
_liner = Loft([(.20, 0, .006, .0500, .0485, .057, .060), (.304, 0, .003, .0520, .0505, .057, .061)], n=2.2, round_r=.010)


def _own(p):
    """from the middle of the sole's underside below the ankle"""
    return p - np.array([K.BOOT_X, 0, R.SOLE_Z])


def _edge(y):
    """the cuff's lower edge: low at the ankles and the heel, up over the instep"""
    return .078 + .044 * smoothstep(-.005, -.062, y)


def _round_foot(q):
    """how far round the shell, 0 at its outer side to pi at its inner one, over the top"""
    return np.arctan2(q[:, 2] - .040, q[:, 0])


def _round_shin(q):
    """how far round the cuff, 0 at its outer side to pi at its inner one, by the front"""
    return np.arctan2(-(q[:, 1] - .008), q[:, 0])


def _bands(q):
    """each buckle: (across its strap, the angle round, on the cuff)"""
    y, z = q[:, 1], q[:, 2]
    a, b = _round_foot(q), _round_shin(q)
    front = np.sin(np.clip(b, 0, np.pi))
    return [((y - at) * np.cos(lean) - (z - .060) * np.sin(lean), a, False) for at, lean in LOWER] + [
        (z - at - climb * .11 * front, b, True) for at, climb in UPPER]


def _between(a, lo, hi):
    """negative from the angle lo to hi (deg), about in metres on a boot"""
    return (np.abs(a - np.radians((lo + hi) / 2)) - np.radians((hi - lo) / 2)) * .052


def _sole(q):
    x, y, z = q.T
    toe = smax(rbox(q, (0, -.180, .0095), (.0345, .035, .0095), .0025), np.hypot(x, y + .165) - .0500, .003)
    heel = smax(rbox(q, (0, .062, .0150), (.0340, .033, .0150), .0025), np.hypot(x, y - .048) - .0470, .003)
    waist = rbox(q, (0, -.055, .0165), (.0310, .100, .0105), .004)
    return smin(np.minimum(toe, heel), waist, .003)


def plain(p):
    """the boot's outline, for the crowd: the sole, the shell and the cuff"""
    q = _own(p)
    return np.minimum(np.minimum(_sole(q), smin(_foot(q), _shaft(q), .012)), _liner(q))


def _hulls(q):
    foot, shaft, y, z = _foot(q), _shaft(q), q[:, 1], q[:, 2]
    a = _round_foot(q)
    # the shell's outer flap over its inner one, down the instep, and the toe box a step lower
    flap = .0016 * smoothstep(.02, -.02, a - np.radians(101)) * smoothstep(-.176, -.170, y)
    shell = smin(foot, np.maximum(shaft + .0050, z - .19), .012) - flap
    cuff = smax(shaft - .0034, _edge(y) - z, .003)
    lap = .0016 * smoothstep(.02, -.02, _round_shin(q) - np.radians(104))
    return shell, cuff - lap * (y < .01)


def boot(p):
    q = _own(p)
    x, y, z = q.T
    shell, cuff = _hulls(q)
    d = np.minimum(np.minimum(shell, cuff), _liner(q))
    spine = smax(np.abs(cuff - .0015) - .0025, np.maximum(np.abs(x) - .017 - .05 * (z - .1), np.maximum(-y, np.abs(z - .175) - .080)), .003)
    d = smin(d, spine, .002)
    for s in (1, -1):  # the bolts the cuff turns on
        side = np.where(x * s > 0, np.hypot(y - PIVOT[0], z - PIVOT[1]), 1)
        d = np.minimum(d, smax(np.abs(cuff - .001) - .0030, side - .0105, .0015))
    for across, a, on_cuff in _bands(q):
        hull = cuff if on_cuff else shell
        reach = np.where(q[:, 1] < .03, 0, 1)
        strap = smax(np.abs(hull - .001) - .0020, np.maximum(np.abs(across) - .0085, _between(a, 8, 128)) + reach, .001)
        base = smax(np.abs(hull - .002) - .0030, np.maximum(np.abs(across) - .0105, _between(a, 6, 30)) + reach, .0015)
        edge = np.maximum(np.abs(across) - .0085 + .003 * smoothstep(.4, 1.1, a), _between(a, 14, 58))
        lever = smax(np.abs(hull - .0055) - .0022, edge + reach, .0015)
        rack = smax(np.abs(hull - .0025) - .0028, np.maximum(np.abs(across) - .0072, _between(a, 84, 124)) + reach, .001)
        d = np.minimum(d, np.minimum(np.minimum(strap, base), np.minimum(lever, rack)))
    power = smax(np.abs(_shaft(q) - .003) - .0022, np.abs(z - .268) - .0175, .0015)
    return smin(np.minimum(d, power), _sole(q), .004)


def paint(p, n):
    c = Q.Coat(len(p), rgb=.93, smooth=.58, tint=1, weave=Q.PLASTIC)
    q = _own(p)
    x, y, z = q.T
    shell, cuff = _hulls(q)
    on = lambda k: k * 1.0
    on_cuff = cuff < shell + .0004
    c.tone(1 + .03 * Q.noise(p, .03, 5))
    c.shade(on(~on_cuff), .80)
    # the accent: a stripe low on the shell's sides, and the cuff's lower rim
    rim = on_cuff & (z - _edge(y) < .0095) & (z - _edge(y) > .0015)
    c.fill(on(rim), None, None, .55, None, accent=1)
    line = np.abs(z - .034 - .16 * np.maximum(y + .05, 0)) - .0045
    c.fill(on(~on_cuff & (line < 0) & (np.abs(y + .055) < .115)), None, None, .55, None, accent=1)
    # the joins: the cuff's edge over the shell, the flap down the instep, the toe box
    c.shade(np.exp(-((z - _edge(y) + .0020) / .0022) ** 2) * ~on_cuff, .35)
    a, b = _round_foot(q), _round_shin(q)
    c.shade(np.exp(-((a - np.radians(102.5)) * .05 / .0011) ** 2) * (~on_cuff & (y > -.172) & (y < .0)), .35)
    c.shade(np.exp(-((b - np.radians(105.5)) * .06 / .0011) ** 2) * (on_cuff & (y < .0)), .35)
    c.shade(np.exp(-((y + .1735) / .0012) ** 2) * (~on_cuff & (z > .022)), .45)
    spine = on_cuff & (y > 0) & (np.abs(x) < .0165 + .05 * (z - .1)) & (cuff > .0016)
    c.fill(on(spine), DARK, 0, .45)
    bolt = (np.hypot(y - PIVOT[0], z - PIVOT[1]) < .0108) & (cuff > .0016)
    c.fill(on(bolt), Q.STEEL * 1.2, 0, .6)
    c.h -= on(bolt & (np.hypot(y - PIVOT[0], z - PIVOT[1]) < .0042)) * .9 * MM
    for across, a, cuffs in _bands(q):
        hull = cuff if cuffs else shell
        out = (hull > .0014) & (y < .03) & (np.abs(across) < .0108) & (on_cuff == cuffs)
        turn = np.degrees(a)
        c.fill(on(out & (turn > 5) & (turn < 129)), DARK, 0, .45)
        lever = out & (turn > 13) & (turn < 59) & (hull > .0046)
        c.fill(on(lever), Q.STEEL * 1.9, 0, .72)
        c.shade(on(lever & (np.abs(across) < .0028) & (turn < 50)), .45)  # its slot
        teeth = out & (turn > 83) & (turn < 125) & (np.abs(across) < .0074) & (hull > .0036)
        c.fill(on(teeth), Q.STEEL * 1.5, 0, .65)
        step = .5 + .5 * np.cos(turn * 2 * np.pi / 6)
        c.shade(on(teeth) * step, .45)
        c.h -= on(teeth) * step * .7 * MM
    liner = (z > .2885) | ((np.minimum(shell, cuff) > .0008) & (z > .284))
    c.fill(on(liner), DARK, 0, .12, .7)
    power = (np.abs(z - .268) < .0185) & (_shaft(q) > .0022)
    c.fill(on(power), DARK, 0, .20, .9)
    c.fill(on(power & (np.abs(z - .268) < .0045)), None, None, .3, .5, accent=1)
    sole = _sole(q) < np.minimum(shell, .0030)
    c.fill(on(sole), DARK, 0, .32, Q.RUBBER)
    # tread under the toe and the heel
    under = on(sole & (z < .0015))
    c.h += under * 1.8 * MM * smoothstep(-.2, .3, np.cos(2 * np.pi * y / .012))
    return c
