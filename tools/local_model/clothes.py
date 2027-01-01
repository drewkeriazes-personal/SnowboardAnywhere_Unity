"""
What the local wears that the rider has no pattern for: a tee, a long sleeve, a quilted vest and joggers as sheets cut from the
rider's own jacket and pants drawn in (cloth_cut.py), slippers, a cap and headphones as signed distances, and how each is made
and coloured. Colours are linear. No bpy here.
"""
import functools

import numpy as np

import cloth_cut as C
import kit_paint as K
import kit_shapes as S
import rider_parts as R
from kit_paint import KNIT, LEATHER, MM, PLASTIC, RUBBER, Coat, noise
from sdf import Loft, capsule, ellipsoid, rbox, smax, smin, smoothstep

NAVY, BLUE, KHAKI, KNEE = (np.array(c) for c in ((.020, .030, .078), (.008, .150, .360), (.215, .150, .078), (.026, .029, .038)))
LIME, WHITE, PADS = np.array([.40, .58, .070]), np.array([.72, .74, .74]), np.array([.060, .062, .068])
TEE, JOGGERS, CHESTNUT, WOOL = (np.array(c) for c in ((.175, .215, .225), (.062, .066, .078), (.235, .100, .038), (.60, .49, .35)))
SLATE, ORANGE = np.array([.050, .054, .062]), np.array([.520, .120, .022])  # the friend's helmet and trousers
VEST, SLEEVE, TAN, SHOE = (np.array(c) for c in ((.016, .017, .019), (.030, .066, .044), (.395, .262, .132), (.120, .078, .048)))


# ---------------------------------------------------------------- the patterns

def body(p, inset, arms=0.0):
    """the rider's jacket drawn in to a thinner garment, its sleeves by `arms` more"""
    d = C.jacket_solid()(p) + inset
    return d + arms * smoothstep(.35, .85, C.arm_share(C.left(p))) if arms else d


def crew(p):
    """over 0 in the neck's opening: an upright tube round it, so the shoulders beside it stay whole, lower in front"""
    r = np.hypot(p[:, 0], p[:, 1] - .004)
    return np.maximum(np.minimum(p[:, 2] - (1.475 + .25 * p[:, 1]), .081 - r), np.minimum(p[:, 2] - (1.512 + .20 * p[:, 1]), .094 - r))


def tee_sheet(cell=.0100):
    return C._sheet(lambda p: body(p, .020, .004), (-.75, -.24, TEE_HEM - .03), (.75, .24, 1.62), cell,
                    [lambda p: TEE_HEM - p[:, 2], crew, lambda p: past(p, TEE_SLEEVE)])


def past(p, sleeve):
    """over 0 beyond a sleeve's end; the flank lies as far down the arm's line, and is none of it"""
    return np.where(C.arm_share(C.left(p)) > .5, C.on_arm(C.left(p))[:, 0] - sleeve, -1)


VEST_HEM = .915


def armhole(p):
    return (C.arm_share(C.left(p)) - .43) * .13


def vest_sheet(cell=.0100):
    return C._sheet(lambda p: body(p, .006), (-.40, -.24, VEST_HEM - .03), (.40, .24, 1.62), cell,
                    [lambda p: VEST_HEM - p[:, 2], C.neck_cut, armhole])


JOGGER_HEM = .112


def jogger_sheet(cell=.0104):
    def f(p):
        return C.pants_solid()(p) + .010 + .030 * smoothstep(.34, .13, p[:, 2])
    return C._sheet(f, (-.30, -.2, JOGGER_HEM - .03), (.30, .22, 1.06), cell, [lambda p: JOGGER_HEM - p[:, 2], lambda p: p[:, 2] - C.WAIST])


def settled(p):
    """a garment's pattern with its shoulders let down off a padded jacket's onto his own"""
    x = np.abs(p[:, 0])
    return p - np.column_stack([0 * x, 0 * x, .036 * smoothstep(.075, .170, x) * smoothstep(1.36, 1.52, p[:, 2])])


def baffles(p):
    """how far the vest's down stands off its lining (m): rows of it between level seams"""
    row = ((p[:, 2] - 1.02) / .062) % 1
    puff = np.sin(np.pi * np.clip(row, 0, 1)) ** .55
    plain = smoothstep(.030, .018, np.abs(p[:, 0])) * (p[:, 1] < -.04)
    edge = smoothstep(.0, .016, np.minimum(-armhole(p), p[:, 2] - VEST_HEM))
    return .0125 * puff * (1 - plain) * edge * smoothstep(.0, .030, -C.neck_cut(p))


# ---------------------------------------------------------------- the modelled pieces

def slipper(p):
    """the left one: a low suede moccasin on a rubber sole, sheepskin rolled over its collar"""
    x, y, z = p[:, 0] - .100, p[:, 1], p[:, 2]
    line = -.055
    mid = .006 * smoothstep(line, -.20, y) * -1
    wide = np.interp(y, [-.215, -.19, -.15, -.09, -.02, .04, .075], [.022, .039, .050, .050, .041, .038, .030])
    top = np.interp(y, [-.215, -.18, -.12, -.06, -.02, .03, .08], [.030, .046, .060, .083, .100, .100, .098])
    side = (np.abs(x - mid) / wide) ** 2.4 + np.maximum(0, (z + .002) / (top + .002)) ** 2.6
    round_ = np.maximum(np.abs(y + .068) - .1420, 0)
    d = (side ** (1 / 2.4) - 1) * .040 + round_ * .4
    upper = smax(smax(d, -z - .006, .006), np.abs(y + .068) - .1455, .016)
    sole = smax(np.hypot(np.maximum(np.abs(x - mid) - wide + .018, 0), np.maximum(np.abs(y + .068) - .126, 0)) - .0235, np.abs(z + .006)
        - .0085, .004)
    return upper, sole, collar(p)


def collar(p):
    q = p - [.100, .018, .1000]
    ring = np.hypot(q[:, 0] / .038, q[:, 1] / .050)
    return np.hypot((ring - 1) * .042, q[:, 2] + .10 * q[:, 1]) - .0135 - .0022 * noise(p, .0065, 3)


def slippers(p):
    a, b, c = slipper(C.left(p))
    return smin(np.minimum(a, b), c, .002)


CAP_FRONT, CAP_SLOPE = 1.7560, -.17


def cap_edge(p):
    """over 0 above the cap's edge: worn backwards, higher on the brow than on the nape"""
    return (p[:, 2] - (CAP_FRONT + CAP_SLOPE * (p[:, 1] + .09))) / 1.014


def _crown(p):
    d = ellipsoid(p, (0, .013, 1.7420), (.0850, .1135, .1060))
    return smin(d, ellipsoid(p, (0, -.030, 1.790), (.064, .066, .048)), .03)


def cap(p):
    """a six-panel cap back to front: the crown, the gap and its strap over the brow, the bill down the nape"""
    d, e = _crown(p), cap_edge(p)
    shell = smax(np.abs(d + .0012) - .0012, -e, .0015)
    gap = np.maximum(np.hypot(p[:, 0], (e - .016) * (e > .016)) - .031, .0155 - e)
    shell = smax(shell, -np.where(p[:, 1] < 0, gap, 1), .0012)
    x, y = p[:, 0], p[:, 1]
    bill_z = CAP_FRONT + CAP_SLOPE * .2 - .004 - .30 * (y - .115) - 3.4 * x * x
    shape = (np.hypot(x / .079, np.maximum(y - .085, 0) / .098) - 1) * .078
    bill = smax(smax(np.abs(p[:, 2] - bill_z) / 1.08 - .0018, shape, .0016), .095 - y - 6 * x * x, .003)
    button = ellipsoid(p, (0, .006, 1.8485), (.0075, .0075, .0042))
    return np.minimum(smin(shell, bill, .003), button)


EAR = np.array([.0800, .0100, 1.7010])


def headphones(p):
    """closed cups over the ears on a sprung band"""
    q = C.left(p) - EAR
    a = np.radians(8)
    x, y, z = q[:, 0] * np.cos(a) + q[:, 2] * np.sin(a), q[:, 1], q[:, 2] * np.cos(a) - q[:, 0] * np.sin(a)
    r = np.hypot(y / .92, z)
    pad = np.hypot(np.maximum(np.abs(r - .0315) - .0035, 0), np.maximum(np.abs(x - .0005) - .0035, 0)) - .0075
    cup = smax(r - .0385, np.abs(x - .0190) - .0100, .006)
    dome = smax(r - .0300, np.abs(x - .0285) - .0035, .003)
    yoke = np.maximum(np.abs(np.hypot(y / .92, z) - .0425) - .0020, np.maximum(np.abs(x - .0190) - .0045, -z - .004))
    b = C.left(p) - [0, .006, 1.7180]
    arc = np.hypot(b[:, 0] / .1010, b[:, 2] / .1310)
    band = np.maximum(np.maximum(np.abs(arc - 1) * .118 - np.where(b[:, 2] > .080, .0062, .0022), np.abs(b[:, 1])
        - np.where(b[:, 2] > .080, .0155, .0075)), -b[:, 2] + .018)
    return np.minimum(np.minimum(smin(smin(pad, cup, .002), dome, .002), yoke), band - .0015)


STRAP = [(.0650, -.018, 1.668), (.0700, -.022, 1.640), (.0800, -.030, 1.616), (.0960, -.040, 1.594), (.1085, -.045, 1.572), (.1100, -.047,
    1.548)]  # the left one's middle


def loose_strap(p):
    """(the chin strap's two ends hanging undone from the ear pads, their buckle's halves), over the open collar"""
    q, flat = C.left(p), np.array([1, .22, 1])  # squeezed across, a round cord is webbing
    line = np.array(STRAP) * flat
    band = np.min([capsule(q * flat, a, b, .0019) for a, b in zip(line[:-1], line[1:])], 0)
    return band, rbox(q, np.array(STRAP[-1]) - [0, 0, .006], (.0036, .0105, .0125), .0025)


def helmet(p):
    """the rider's, its strap undone"""
    shell, pads = _helmet_parts()
    q = S.head_space(p)
    return np.minimum(np.minimum(np.minimum(shell(q), pads(q)), S.helmet_clip(q)), np.minimum(*loose_strap(q)))


@functools.lru_cache(maxsize=None)
def _helmet_parts():
    return S.helmet_shell(), S.helmet_pads()


OPEN = [(1.455, 0, .010, .094, .094, .088, .096), (1.50, 0, .008, .100, .100, .105, .102), (1.540, 0, .004, .099, .099, .108, .098),
        (1.575, 0, .002, .104, .104, .116, .097), (1.620, 0, .000, .116, .116, .128, .098)]


def _open_slack(z, th):
    return S._slack(z, th) * 1.25


_OPEN_OUT = Loft(OPEN, n=2.1, cap=(False, False), disp=_open_slack)
_OPEN_IN = Loft(OPEN, n=2.1, cap=(False, False), disp=lambda z, th: _open_slack(z, th) - .0065)


def open_collar(p):
    """the jacket's collar unzipped: it falls open to both sides and stands off the neck"""
    d = smax(_OPEN_OUT(p), -_OPEN_IN(p), .003)
    d = smax(d, np.maximum(p[:, 2] - S.collar_top(p) + .004, -.040 - C.neck_line(p)), .006)
    gap = (.004 + .62 * np.maximum(p[:, 2] - 1.497, 0) - np.abs(p[:, 0] - .003)) / 1.18
    return smax(d, np.where(p[:, 1] < 0, gap, -1), .004)


def open_collar_paint(p, n):
    """navy, its lining blue"""
    c = Coat(len(p), tint=0, smooth=.20, weave=.8)
    lining = smoothstep(-.0025, -.0040, _OPEN_OUT(p))
    c.own[:] = NAVY
    c.fill(lining, BLUE * .9, 0, .18, .5)
    c.tone(1 + .05 * noise(p, .012, 4))
    edge = S.collar_top(p) - .004 - p[:, 2]
    c.stitches(edge - .010, np.arctan2(p[:, 0], p[:, 1]) * .1, 1 - lining)
    front = (.004 + .62 * np.maximum(p[:, 2] - 1.497, 0) - np.abs(p[:, 0] - .003)) / 1.18
    zipper = smoothstep(-.0085, -.0075, front) * (p[:, 1] < 0)
    c.fill(zipper, NAVY * .55, 0, .35, .6)
    c.h += zipper * .5 * MM * (np.sin(p[:, 2] * 2 * np.pi / .0032) > 0) * smoothstep(-.005, -.004, front)
    return c


LOOSE = [(1.47, 0, .010, .090, .090, .098, .092), (1.525, 0, .006, .085, .085, .094, .086), (1.552, 0, .005, .080, .080, .089, .078),
         (1.572, 0, .007, .071, .071, .079, .069), (1.588, 0, .012, .059, .059, .062, .060)]
_LOOSE = Loft(LOOSE, n=2.0, cap=(True, True), round_r=.008,
              disp=lambda z, th: .0042 * np.sin(2 * np.pi * z / .024 + 2.1 * np.sin(th + .7) + .9 * np.sin(3 * th)) + .0016 * np.sin(2
                  * np.pi * z / .011 + 4 * np.sin(2 * th)))


def loose_gaiter(p):
    """a neck tube pushed down off the chin, slack in the open collar"""
    return smax(smax(_LOOSE(p), _OPEN_IN(p) + .0010, .003), p[:, 2] - (1.572 + .10 * p[:, 1]), .010)


def yoke(inset, outer, inner, rows=10, turns=96):
    """
    a knit's neck as a sheet of its own, from over the garment's cut edge (`outer` m round the neck) up to the neck's foot: a
    smooth collar where the cloth's own edge is as coarse as its cells. `inner`: (radius, how far back its middle is, height,
    how much higher behind). Quads over (turn, row), closed
    """
    a = np.linspace(-np.pi, np.pi, turns, endpoint=False)
    z = np.arange(1.40, 1.58, .001)
    lie = []
    for t in a:
        under = np.nonzero(body(np.column_stack([np.sin(t) * outer + 0 * z, .004 + np.cos(t) * outer + 0 * z, z]), inset) < 0)[0]
        lie.append(z[under[-1]] if len(under) else 1.46)
    lie = np.real(np.fft.ifft(np.fft.fft(lie) * (np.abs(np.fft.fftfreq(turns) * turns) < 7)))
    radius, back, high, rise = inner
    foot = np.column_stack([np.sin(a) * outer, .004 + np.cos(a) * outer, lie + .0015])
    top = np.column_stack([np.sin(a) * radius, back + np.cos(a) * radius, high + rise * np.cos(a) * radius])
    v = []
    for t in np.linspace(0, 1, rows + 1):
        bow = np.array([0, 0, .0035]) * np.sin(np.pi * t)
        v.append(foot + (top - foot) * t + bow)
    f = [(r * turns + i, (r + 1) * turns + i, (r + 1) * turns + (i + 1) % turns, r * turns
        + (i + 1) % turns) for r in range(rows) for i in range(turns)]
    return np.concatenate(v), np.array(f)


TEE_NECK, VEST_NECK = (.0640, .0165, 1.532, .30), (.0790, .0100, 1.557, .22)


# ---------------------------------------------------------------- how each is made

def dyed(paint, colour, accent=(.55, .58, .60)):
    """one of the rider's paints in fixed colours: `colour` one, or a function of the pattern"""
    def f(p, n):
        c = paint(p, n)
        tint = colour(p) if callable(colour) else np.asarray(colour)[None]
        a = np.clip(c.accent, 0, 1)[:, None]
        c.own = c.own + c.dye[:, None] * (tint * (1 - a) + np.asarray(accent) * a)
        c.dye, c.accent = np.zeros(len(p)), np.zeros(len(p))
        return c
    return f


def fleshed(paint):
    """skin as a coat: the accent channel, which cloth leaves at 0, says it is skin"""
    def f(p, n):
        c = Coat(len(p), tint=0, weave=0)
        c.own, c.smooth, c.h = paint(p)
        c.accent[:] = 1
        return c
    return f


def shell_colour(p):
    """navy over the chest and the upper arms, blue below"""
    q = C.left(p)
    along = C.on_arm(q)[:, 0]
    arm = smoothstep(.45, .55, C.arm_share(q))
    line = np.where(p[:, 1] < 0, 1.262, 1.285)
    k = smoothstep(-.0008, .0008, p[:, 2] - line) * (1 - arm) + smoothstep(.0008, -.0008, along - .215) * arm
    return BLUE + (NAVY - BLUE) * k[:, None]


def shell(p, n):
    c = K.jacket(p, n)
    q = C.left(p)
    arm = smoothstep(.45, .55, C.arm_share(q))
    c.seam(p[:, 2] - np.where(p[:, 1] < 0, 1.262, 1.285), p[:, 0], 1 - arm, stitch=2)
    c.seam(C.on_arm(q)[:, 0] - .215, p[:, 1], arm, stitch=2)
    return c


def trouser_colour(p):
    q = C.left(p)
    knee = K.box(q[:, 0] - .100, p[:, 2] - .470, .060, .105, .030)
    k = smoothstep(.0008, -.0008, knee) * (p[:, 1] < -.01)
    return KHAKI + (KNEE - KHAKI) * k[:, None]


def trousers(p, n):
    c = K.pants(p, n)
    q = C.left(p)
    knee = K.box(q[:, 0] - .100, p[:, 2] - .470, .060, .105, .030)
    on = (p[:, 1] < -.01) * 1.0
    c.patch(knee, .9 * MM, on)
    c.stitches(knee + 3 * MM, p[:, 2] + q[:, 0], on)
    return c


def helmet_colour(p):
    """lime, white over the crown"""
    q = S.head_space(p)
    k = smoothstep(1.800, 1.803, q[:, 2] + .25 * q[:, 1])
    return LIME + (WHITE - LIME) * k[:, None]


def helmet_paint(p, n):
    c = dyed(K.helmet, helmet_colour, (.03, .03, .03))(p, n)
    q = S.head_space(p)
    shell, pads = _helmet_parts()
    soft = pads(q) < np.minimum(shell(q), S.helmet_clip(q))
    c.fill(soft * 1.0, PADS, 0, .12, .6)
    band, clip = loose_strap(q)
    c.fill((band < .0009) * 1.0, np.array([.075, .085, .105]), 0, .25, .9)
    c.fill((clip < .0009) * 1.0, np.array([.020, .020, .022]), 0, .5, PLASTIC)
    return c


def friend_helmet_paint(p, n):
    return dyed(K.helmet, SLATE, (.03, .03, .03))(p, n)


def friend_trousers(p):
    """orange, black from the shin down inside"""
    q = C.left(p)
    guard = K.box(q[:, 0] - .070, p[:, 2] - .120, .050, .110, .012)
    k = smoothstep(.0008, -.0008, guard)
    return ORANGE + (VEST - ORANGE) * k[:, None]


def red_lens(p, n):
    """a fire mirror: red, going to amber where it looks up"""
    c = K.goggle_lens(p, n)
    up = smoothstep(1.700, 1.760, S.head_space(p)[:, 2])[:, None]
    c.own = c.own + c.dye[:, None] * (np.array([.62, .045, .012]) * (1 - up) + np.array([.72, .24, .020]) * up)
    c.dye = np.zeros(len(p))
    return c


def band_paint(p, n):
    """the tee's neck in a rib, its hems plain"""
    c = _jersey(len(p), TEE, p, 3)
    _rib(c, (p[:, 2] > 1.42) * (np.abs(p[:, 0]) < .14), np.arctan2(p[:, 0], p[:, 1]) * .09)
    return c


def yoke_paint(colour, inner):
    """a knit, its last two centimetres a rib"""
    def f(p, n):
        c = _jersey(len(p), colour, p, 3)
        r = np.hypot(p[:, 0], p[:, 1] - inner[1]) - inner[0]
        rib = smoothstep(.0190, .0180, r)
        _rib(c, rib, np.arctan2(p[:, 0], p[:, 1] - inner[1]) * .075)
        c.h += .5 * MM * rib
        c.stitches(r - .0220, np.arctan2(p[:, 0], p[:, 1]) * .09, 1)
        return c
    return f


def vest_yoke(p, n):
    c = Coat(len(p), tint=0, smooth=.44, weave=.8)
    c.own[:] = VEST
    return c


def low_collar(p):
    """the vest's stand collar, a short one"""
    return smax(S.collar()(p), p[:, 2] - (1.573 + .30 * p[:, 1]), .005)


def gaiter(p, n):
    c = K.gaiter(p, n)
    c.own[:], c.dye[:] = np.array([.030, .060, .062]), 0
    blot = smoothstep(.12, .22, noise(p, .016, 4) + .5 * noise(p, .007, 5))
    c.fill(blot, np.array([.085, .135, .115]))
    return c


def _jersey(n, colour, p, seed):
    c = Coat(n, tint=0, smooth=.13, weave=KNIT)
    c.own[:] = colour
    c.tone(1 + .05 * noise(p, .006, seed) + .05 * noise(p * [1, 1, .2], .0016, seed + 1))  # a heather
    return c


def _rib(c, k, s, pitch=2.6 * MM):
    wave = np.sin(s * 2 * np.pi / pitch)
    c.h += k * .35 * MM * wave
    c.shade(k * (wave < -.3), .84)


def tee(p, n):
    c, hem, sleeve = _jersey(len(p), TEE, p, 3), TEE_HEM, TEE_SLEEVE
    q = C.left(p)
    along, across, behind = C.on_arm(q).T
    hole = K.iso(lambda v: C.arm_share(C.left(v)) - .55, p)
    arm = smoothstep(-.01, .01, C.arm_share(q) - .55)
    c.seam(hole, p[:, 2], stitch=0, width=.7)
    c.stitches(p[:, 2] - hem - .020, p[:, 0] + p[:, 1], 1 - arm)
    c.stitches(p[:, 2] - hem - .024, p[:, 0] + p[:, 1], 1 - arm)
    c.stitches(along - sleeve + .020, behind + across, arm)
    c.stitches(along - sleeve + .024, behind + across, arm)
    return c


TEE_HEM, TEE_SLEEVE = .845, .225


def along_arm(pose, side, p):
    """
    points of the pose by his arm: (m past the elbow, negative above it; the turn round it, 0 on the inside of the bend; 0..1
    how far on its underside). The turn is measured from the line the elbow hinges on, so it runs on unbroken across the bend
    """
    shoulder, elbow, wrist = (pose.P[side + b] for b in ("Arm", "ForeArm", "Hand"))
    up, fore = (v / np.linalg.norm(v) for v in (elbow - shoulder, wrist - elbow))
    hinge = np.cross(up, fore)
    hinge /= np.linalg.norm(hinge)
    past = (p - elbow) @ (up + fore) > 0
    way = np.where(past[:, None], fore, up)
    s = ((p - elbow) * way).sum(1)
    out = p - elbow - way * s[:, None]
    low = -out[:, 2] / np.maximum(np.linalg.norm(out, axis=1), 1e-6)
    inside = np.cross(hinge, way)
    return s, np.arctan2(out @ hinge, (out * inside).sum(1)), np.clip(low, 0, 1)


CUFF_FROM, CUFF_TO = .205, .246  # m past the elbow


def creases(s, a, low, p):
    """how far a soft knit stands off a bent arm (m): pinched inside the elbow, slack under the arm and stacked over the cuff"""
    fold = lambda phase: np.abs(np.sin(phase / 2)) ** .8 - .62  # round crests, tight valleys
    near = lambda at, wide: np.exp(-((s - at) / wide) ** 2)
    stray = 2.6 * K.noise(p, .050, 21)
    some = np.clip(.65 + .9 * K.noise(p, .038, 23), .1, 1.3)
    inside = .5 + .5 * np.cos(a)
    h = .0052 * inside ** 1.5 * near(0, .060) * fold(np.abs(s) * 2 * np.pi / .030 + 2 * np.abs(a) + stray)
    h += .0030 * some * near(-.235, .060) * fold(s * 2 * np.pi / .070 + 3 * a + stray)
    h += .0017 * some * near(-.110, .070) * fold(s * 2 * np.pi / .130 - 3 * a + 1.4 * stray)
    h += .0026 * some * near(.165, .040) * fold(s * 2 * np.pi / .030 + 2 * a + 1.3 * stray)
    return h + .0070 * low * near(-.130, .085) + .0035 * near(.180, .022)


def sleeve(pose, side):
    """one side of a knit shirt drawn on him as he stands: from the shoulder and ribs under his vest down a close sleeve to its cuff"""
    P = pose.P
    shoulder, elbow, wrist = (P[side + b] for b in ("Arm", "ForeArm", "Hand"))
    toward = lambda a, b, t: P[a] + (P[b] - P[a]) * t
    neck, ribs, flank = toward(side + "Arm", "Neck", .32) + [0, .034, .006], toward(side + "Arm", "Spine2", .38), toward(side + "Arm",
        "Spine1", .42)
    back = np.array([0, .065, -.01])

    def shape(p):
        s, a, low = along_arm(pose, side, p)
        d = smin(capsule(p, shoulder, elbow, .0560, .0465), capsule(p, elbow, wrist, .0465, .0345), .016)
        d = smin(d, capsule(p, neck, shoulder, .0540, .0560), .030)
        d = smin(d, smin(capsule(p, ribs, flank, .0720, .0800), capsule(p, ribs + back, flank + back, .0700, .0820), .03),
            .040) - creases(s, a, low, p)
        cuff = capsule(p, elbow, wrist, .0400, .0300)
        return smax(np.where(s > CUFF_FROM - .004, smin(smax(d, s - CUFF_FROM, .008), cuff, .004), d), s - CUFF_TO, .003)
    return shape


def sleeve_weights(pose, side, arm):
    """the arm's own (`arm`), given over to the chest in from its joint"""
    def w(p):
        out = arm(p)
        chest = smoothstep(-.030, .045, pose.own(side + "Arm", p)[:, 2])[:, None]
        out = out * (1 - chest)
        out[:, R.B["Spine2"]] += chest[:, 0]
        return out
    return w


def sleeve_paint(pose, side):
    def f(p, n):
        c = _jersey(len(p), SLEEVE, p, 6)
        s, a, low = along_arm(pose, side, p)
        cuff = smoothstep(CUFF_FROM - .001, CUFF_FROM + .001, s)
        c.tone(1 + np.clip(70 * creases(s, a, low, p), -.22, .10) * (1 - cuff))
        _rib(c, cuff, a * .034)
        c.seam(s - CUFF_FROM, a * .035, stitch=0)
        c.seam(s + .238, a * .055, stitch=1)
        return c
    return f


def vest(p, n):
    c = Coat(len(p), tint=0, smooth=.44, weave=.8)
    c.own[:] = VEST
    row = ((p[:, 2] - 1.02) / .062) % 1
    d = (np.minimum(row, 1 - row)) * .062
    front = p[:, 1] < -.04
    plain = smoothstep(.030, .018, np.abs(p[:, 0])) * front
    c.seam(d, p[:, 0] + p[:, 1], 1 - plain, stitch=0, width=1.2)
    c.h += .55 * MM * noise(p * [1, 1, 2.2], .011, 5) * (1 - plain) * smoothstep(.0, .012, d)
    c.zip(p[:, 0], p[:, 2] - 1.19, .34, front * 1.0, tape=7.5 * MM)
    c.stitches(armhole(p) + .006, p[:, 2], 1)
    ink = smoothstep(.4 * MM, -.4 * MM, K.peaks(p[:, 0] - .085, p[:, 2] - 1.372, .34)) * front
    c.fill(ink, np.array([.42, .44, .45]), 0, .4)
    return c


def vest_collar(p, n):
    c = K.collar(p, n)
    c.own[:], c.dye[:], c.smooth[:] = VEST, 0, .44
    return c


def joggers(p, n):
    c = _jersey(len(p), JOGGERS, p, 9)
    q = C.left(p)
    c.smooth[:] = .10
    c.seam(q[:, 1] - .004, p[:, 2], (q[:, 0] > .12) * 1.0, stitch=1)
    c.seam(p[:, 0], p[:, 2] + p[:, 1], (p[:, 2] > .76) * 1.0, stitch=1)
    d, s, half = K.segment(q[:, 1], p[:, 2], (-.020, .955), (.016, .815))
    c.seam(d, s, (q[:, 0] > .10) * (np.abs(s) < half) * 1.0, stitch=1, width=1.5)
    cuff = smoothstep(JOGGER_HEM + .056, JOGGER_HEM + .055, p[:, 2])
    c.seam(p[:, 2] - JOGGER_HEM - .055, q[:, 0] + q[:, 1], stitch=0)
    _rib(c, cuff, np.arctan2(q[:, 0] - .101, q[:, 1]) * .065)
    return c


def slipper_paint(p, n):
    c = Coat(len(p), tint=0, smooth=.12, weave=LEATHER * .4)
    q = C.left(p)
    a, b, w = slipper(q)
    c.own[:] = CHESTNUT * (1 + .10 * noise(p, .012, 2) + .07 * noise(p, .003, 3))[:, None]
    wool = smoothstep(.0012, -.0004, w - np.minimum(a, b))
    c.fill(wool, WOOL, 0, .05, 0)
    c.h += wool * 1.1 * MM * noise(p, .0035, 6)
    c.shade(wool * (noise(p, .0045, 7) < -.25), .78)
    c.fill((b < np.minimum(a, w)) * 1.0, np.array([.16, .115, .075]), 0, .25, RUBBER)
    x = q[:, 0] - .100
    apron = np.hypot(x / .034, (q[:, 1] + .120) / .060) - 1
    c.seam(apron * .036, np.arctan2(x, q[:, 1] + .12) * .045, (q[:, 1] < -.05) * (q[:, 2] > .03) * 1.0, stitch=-1, width=1.6)
    return c


def shoe_colour(p):
    return SHOE


def cap_paint(p, n):
    c = Coat(len(p), tint=0, smooth=.17)
    c.own[:] = VEST * 1.05
    a = np.arctan2(p[:, 0], p[:, 1] - .012)
    e, top = cap_edge(p), smoothstep(.0, .004, cap_edge(p))
    panel = ((a / (np.pi / 3) + .5) % 1 - .5) * (np.pi / 3) * np.hypot(p[:, 0], p[:, 1] - .012)
    c.seam(panel, p[:, 2], top * (p[:, 2] > 1.775), stitch=-1, gap=3.2 * MM)
    c.stitches(e - .004, a * .1, 1)
    bill = smoothstep(.100, .104, p[:, 1]) * (_crown(p) > .002)
    for k in range(5):
        c.stitches((np.hypot(p[:, 0] / .079, np.maximum(p[:, 1] - .085, 0) / .098) - .94 + .11 * k) * .078, p[:, 0], bill)
    c.shade(smoothstep(.0, -.0016, _crown(p) + .0012) * top, .6)
    return c


def headphone_paint(p, n):
    c = Coat(len(p), tint=0, smooth=.42, weave=PLASTIC)
    c.own[:] = np.array([.022, .023, .026])
    q = C.left(p) - EAR
    r = np.hypot(q[:, 1] / .92, q[:, 2])
    pad = smoothstep(.0105, .0095, q[:, 0]) * (r < .046)
    c.fill(pad, np.array([.030, .030, .031]), 0, .28, LEATHER)
    c.h += pad * .5 * MM * noise(p, .006, 3)
    ring = np.exp(-((r - .0310) / .0009) ** 2) * (q[:, 0] > .024)
    c.fill(ring, np.array([.36, .37, .38]), 0, .7, 0)
    top = (p[:, 2] > 1.800) * 1.0
    c.fill(top, np.array([.028, .028, .029]), 0, .26, LEATHER)
    c.stitches(np.abs(p[:, 1] - .006) - .0125, p[:, 0], top)
    return c


def lens(p, n):
    """a gold mirror: amber low, paler where it looks up"""
    c = K.goggle_lens(p, n)
    tone = c.dye.copy()
    c.own, c.dye, c.accent = np.array([.95, .50, .10]) * tone[:, None], np.zeros(len(p)), np.zeros(len(p))
    return c
