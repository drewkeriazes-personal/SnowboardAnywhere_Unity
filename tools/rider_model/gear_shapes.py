"""
The gear room's own boots and bindings as distance fields and their paint, no bpy: strapless boots with a dial and the
step-in bindings they click into, and the mini board's little boots and strapped bindings.

A boot is the rider's left one in the bind pose (kit_shapes.py's frame); a binding is in RiderRig's binding frame
(binding.py). build_gear.py makes the meshes.
"""
import numpy as np

import binding as B
import kit_paint as Q
import kit_shapes as K
import rider_parts as R
from sdf import capsule, ellipsoid, rbox, smax, smin, smoothstep

MM = .001
FOOT = R.J[R.B["LeftFoot"]]
GREY, PALE, RED, YELLOW, WHITE = (np.array(c) for c in ((.36, .36, .39), (.68, .68, .60), (.62, .035, .02), (.80, .62, .02), (.72, .73, .74)))
SKY, CORAL, TEAL, CREAM, NAVY = (np.array(c) for c in ((.075, .42, .56), (.80, .13, .025), (.012, .27, .24), (.62, .56, .44), (.012, .024, .045)))
MINI = np.array([.70, .58, .62])  # the little boot and binding against the big ones: chunky, so wider than long


def _turned(p, at, axis):
    """(height along `axis`, distance from it, angle round it) of points from `at`"""
    axis = np.asarray(axis, float) / np.linalg.norm(axis)
    side = np.cross(axis, (0, 0, 1.0))
    side /= np.linalg.norm(side)
    d = p - at
    a, b = d @ side, d @ np.cross(axis, side)
    return d @ axis, np.hypot(a, b), np.arctan2(b, a)


def _surface(f, start, way):
    """where a line from inside a shape comes out of it"""
    t = np.arange(0, .12, .0004)
    p = np.asarray(start) + t[:, None] * (np.asarray(way) / np.linalg.norm(way))
    return p[np.argmax(f(p) > 0)]


def _tube(p):
    """the shaft as if it had no top, for what is open there or stands up out of it"""
    return K._upper(np.stack([p[:, 0], p[:, 1], np.minimum(p[:, 2], .232)], axis=1))


# ---------------------------------------------------------------- the strapless boot

DIAL_WAY = np.array([.86, -.22, .46])
DIAL = _surface(lambda p: K._upper(p) - .005, (K.BOOT_X, -.018, .072), DIAL_WAY)


def _band(p):
    """the wide strap over the instep: across it (m from its middle line), negative toward the toe"""
    return (p[:, 1] + .045) * .77 + (p[:, 2] - .105) * .64


def boot(p):
    u, w, (x, y, z) = K._upper(p), _tube(p), p.T
    r = np.abs(x - K.BOOT_X)
    d = u - .002 * smoothstep(-.1370, -.1390, y + .35 * r ** 2 / .05) - .002 * smoothstep(.045, .047, y - .25 * np.maximum(.06 - z, 0)) * (z < .19)
    d = d - .0065 * smoothstep(.222, .232, z) * smoothstep(.268, .255, z)  # the padded cuff
    d = smin(d, smax(np.abs(w + .003) - .0045, np.maximum(z - .292 + 3 * (y + .066) ** 2, np.maximum(.24 - z, y + .012)), .003), .003)  # the tongue
    d = smin(d, smax(np.abs(w + .001) - .0060, np.maximum(z - .281 + 5 * r ** 2, np.maximum(.24 - z, .030 - y)), .003), .004)  # the high back
    d = smax(d, -smax(w + .0085, .165 - z, .004), .002)  # hollow, for the ones that stand empty
    strap = smax(np.abs(u - .0035) - .0038, np.maximum(np.abs(_band(p)) - .0245, .030 - z), .0025)
    h, rr, a = _turned(p, DIAL, DIAL_WAY)
    seat = smax(rr - .0205, np.abs(h - .001) - .0045, .002)
    dial = smax(rr - .0158 - .0006 * np.cos(a * 20), np.abs(h - .009) - .0060, .002)
    sole = smin(K._sole(p), smax(np.abs(u - .0014) - .0034, np.abs(z - .0035 - .22 * np.maximum(-.165 - y, 0)) - .0120, .002), .002)
    d = np.minimum(smin(np.minimum(d, sole), strap, .0012), np.minimum(smin(seat, strap, .003), dial))
    q = np.stack([r, y, z], axis=1)
    hooks = rbox(q, (.0555, -.118, .008), (.0060, .0150, .0060), .003)  # what the binding's toe hooks take
    heel = rbox(p, (K.BOOT_X, .0985, .082), (.0075, .0060, .036), .002)
    tab = rbox(p, (K.BOOT_X + .0530, .062, .046), (.0045, .0110, .0170), .003)  # the red pull
    loop = smax(np.abs(np.hypot((y - .079) / .7, (z - .238) / 1.7) - .0135) - .0018, r - .008, .001)
    return np.minimum(np.minimum(d, np.minimum(hooks, heel)), np.minimum(tab, loop))


def paint_boot(p, n):
    c = Q.Coat(len(p), smooth=.36, tint=0, weave=Q.LEATHER)
    x, y, z = p.T
    u, w, r, b = K._upper(p), _tube(p), np.abs(x - K.BOOT_X), _band(p)
    on = lambda k: k * 1.0
    c.fill(np.ones(len(p)), GREY)
    c.tone(1 + .05 * Q.noise(p, .02, 5))
    cap, heel = y + .35 * r ** 2 / .05 + .138, y - .25 * np.maximum(.06 - z, 0) - .046
    # the dark vamp and shin, fine lines sweeping across them
    dark = smoothstep(.001, -.001, np.maximum(np.maximum(-cap, heel), z - .186 - .25 * (y + .02)))
    c.fill(dark, Q.BLACK * 1.2, 0, .42, Q.RUBBER)
    wave = z + .35 * y + .012 * np.sin(y * 40)
    lines = np.exp(-((((wave / .0052) % 1) - .5) / .13) ** 2) * smoothstep(.105, .135, z) * smoothstep(.186, .170, z)
    c.fill(dark * lines, Q.CHARCOAL * 2.6, 0, .3)
    c.h += dark * lines * .4 * MM
    c.seam(cap, x, on((z > .02) & (z < .10)), stitch=2)
    c.seam(-heel, z, on((z < .19) & (z > .02)), stitch=2)
    c.seam(z - .186 - .25 * (y + .02), y + x, on(heel < 0), stitch=1)
    tongue = smoothstep(.001, -.001, np.maximum(r - .021, y + .02)) * (z > .186)
    c.fill(tongue, GREY * .72, 0, .3)
    c.seam(z - .224, x + y, on(z < .3), stitch=1)
    cuff = smoothstep(.223, .226, z)
    c.fill(cuff, Q.BLACK * 1.1, 0, .16, .7)
    inside = (w < -.0035) & (z > .15)
    c.fill(on(inside), Q.BLACK, 0, .1, .9)
    mesh = .5 + .5 * np.sin(x * 2 * np.pi / .005) * np.sin(z * 2 * np.pi / .005)
    c.fill(on(inside & (y < -.005) | (z > .272) & (y < 0)) * (.45 + .55 * mesh), RED * .75, 0, .15, .8)
    strap = (np.abs(b) < .0255) & (z > .029) & (u > .0025)
    c.fill(on(strap), GREY * 1.12, 0, .40, Q.LEATHER)
    c.stitches(np.abs(b) - .0205, x + z, on(strap))
    c.shade(on(np.abs(np.abs(b) - .0252) < .0012) * (z > .029), .6)
    h, rr, a = _turned(p, DIAL, DIAL_WAY)
    round_ = (rr < .0215) & (h > -.004)
    c.fill(on(round_), Q.CHARCOAL, 0, .4, Q.PLASTIC)
    c.fill(on(round_ & (rr < .0168) & (h > .002)), Q.BLACK * 1.2, 0, .5, Q.PLASTIC)
    c.fill(on(round_ & (rr < .0098) & (h > .012)), Q.STEEL * .25, 0, .55)
    c.h -= on(round_ & (np.abs(rr - .0104) < .0008) & (h > .012)) * .8 * MM
    # the white midsole over the black lugs
    mid = (np.abs(z - .0035 - .22 * np.maximum(-.165 - y, 0)) < .0132) & (u > .0005)
    sole = K._sole(p) < .0010
    c.fill(on(mid | sole), WHITE, 0, .34, Q.RUBBER)
    c.stitches(z - .0125 - .22 * np.maximum(-.165 - y, 0), y + x, on(mid & (u > .003)))
    under = smoothstep(-.0100, -.0118, z) * sole
    c.fill(under, Q.BLACK, 0, .3, Q.RUBBER)
    c.h += under * 2.2 * MM * smoothstep(-.2, .3, np.cos(2 * np.pi * (y + r) / .024) * np.cos(2 * np.pi * (y - r) / .024))
    badge = (np.hypot((x - K.BOOT_X) / .8, y - .045) < .011) & (z < -.02)
    c.fill(on(badge), YELLOW, 0, .4)
    c.fill(on((np.abs(r - .0555) < .0068) & (np.abs(y + .118) < .0156) & (np.abs(z - .008) < .0066)), Q.CHARCOAL * 1.6, 0, .5, Q.PLASTIC)
    strip = (r < .0082) & (y > .0920) & (z > .045) & (z < .119)
    c.fill(on(strip), Q.BLACK * 1.3, 0, .5, Q.PLASTIC)
    c.fill(on(strip) * smoothstep(.0036, .0030, np.hypot(r, ((z / .0095) % 1 - .5) * .0095)), WHITE, 0, .4)
    c.fill(on((np.abs(x - K.BOOT_X - .0545) < .0062) & (np.abs(y - .062) < .0115) & (np.abs(z - .046) < .0175) & (u > .002)), RED, 0, .5, Q.PLASTIC)
    c.fill(on((r < .0092) & (np.abs(np.hypot((y - .079) / .7, (z - .238) / 1.7) - .0135) < .0026) & (u > .0072)), PALE, 0, .2, .8)
    return c


# ---------------------------------------------------------------- the step-in binding

BACK_TOP = .245
TIP = -32  # degrees its sides draw in toward the top, where a leaned calf goes past them


def _back(p, top, wide, windows, tip=10):
    """a highback: a leaned shell round the calf, its top cut level, `tip` degrees wider there, with the holes `windows`(angle, height)"""
    x, y, z = p.T
    ax = B.ANKLE[0] + np.tan(B.LEAN) * np.maximum(y - .13, 0)
    rho, ang = np.hypot(x - ax, z), np.arctan2(z, -(x - ax))
    half = np.radians(wide) - np.radians(14) * smoothstep(.09, .13, y) + np.radians(tip) * smoothstep(.13, top, y)
    d = smax(np.abs(rho - (.118 + .035 * smoothstep(.12, .27, y))) - .0045, (np.abs(ang) - half) * .11, .006)
    d = smax(d, np.maximum(y - top - .010 * ang ** 2, .055 - y), .007)
    return smax(d, -windows(ang, y), .004), ang


def _corner(a, y, points):
    """distance (m) to a triangle in (angle * 0.12, height), its corners a little round"""
    q, t = np.stack([a * .12, y], axis=1), np.asarray(points, float)
    if np.cross(t[1] - t[0], t[2] - t[0]) < 0:
        t = t[::-1]
    d = np.full(len(q), -1.0)
    for i in range(3):
        e = t[(i + 1) % 3] - t[i]
        d = smax(d, ((q[:, 0] - t[i, 0]) * e[1] - (q[:, 1] - t[i, 1]) * e[0]) / np.linalg.norm(e), .004)
    return d


def _two_windows(a, y):
    return _corner(np.abs(a), y, ((.026, .220), (.055, .210), (.090, .135)))


def _v_windows(a, y):
    return np.minimum(_corner(np.abs(a), y, ((.036, .206), (.090, .200), (.074, .105))), _corner(np.abs(a), y, ((-.022, .198), (.022, .198), (0, .128))))


def _bed(p):
    """the footbed's outline: the sole's, a little larger"""
    x, _, z = p.T
    return K._sole(np.stack([FOOT[0] + z, -(x - B.ANKLE[0]), np.full(len(p), -.017)], axis=1)) - .004


def _step_parts(p):
    boot, (x, y, z) = B._boot()(p), p.T
    bed = _bed(p)
    base = smax(bed - .009, np.abs(y - .001) - .011, .004)
    foot = smax(bed + .004, np.abs(y - .009) - .008, .003)
    side = smax(np.abs(boot - .012) - .0045, np.maximum(y - .046 + .05 * np.maximum(x, 0), np.maximum(np.maximum(x - .085, -y), -.010 - bed)), .004)
    loop = smax(np.abs(boot - .015) - .0055, np.maximum(np.abs(y - .040 + .19 * x) - .0125, x - .035), .004)  # the heel loop, higher at the front
    hinge = ellipsoid(np.stack([x, y, np.abs(z)], axis=1), (-.030, .070, .078), (.020, .016, .010))
    q = np.stack([x, y, np.abs(z)], axis=1)
    hooks = smin(rbox(q, (.082, .030, .074), (.024, .026, .0055), .004), capsule(q, (.070, .054, .073), (.098, .046, .069), .0065), .004)
    catch = rbox(p, (-.128, .055, 0), (.012, .020, .013), .003)
    back, _ = _back(p, BACK_TOP, 74, _two_windows, TIP)
    return smin(smin(base, side, .006), loop, .004), foot, back, np.minimum(np.minimum(hooks, hinge), catch)


def step_regions():
    """the parts a pant leg comes near, named as binding.regions() names its own, in the binding's frame"""
    return {"BindingHighback": lambda q: _step_parts(q)[2], "BindingStraps": lambda q: np.minimum(_step_parts(q)[0], _step_parts(q)[3])}


def step_in(p):
    q = B.own(p)
    return np.min(_step_parts(q), axis=0)


def paint_step_in(p, n):
    q = B.own(p)
    x, y, z = q.T
    c = Q.Coat(len(p), smooth=.46, tint=0, weave=Q.PLASTIC)
    near = np.stack(_step_parts(q), axis=1).argmin(axis=1)
    on = lambda k: k * 1.0
    c.fill(np.ones(len(p)), WHITE)
    c.fill(on(near == 1), Q.BLACK * 1.2, 0, .25, Q.RUBBER)
    rib = np.exp(-(((z / .0125) % 1 - .5) / .10) ** 2) * (near == 1) * (y > .012)
    c.h -= rib * 1.2 * MM
    c.shade(rib, .45)
    c.fill(on(near == 3), Q.BLACK * 1.5, 0, .42)
    # the highback: a burst of colour from the bottom, black at the top
    ang = np.arctan2(z, -(x - B.ANKLE[0] - np.tan(B.LEAN) * np.maximum(y - .13, 0)))
    up = (y - .065) / (BACK_TOP - .065)
    ray = .10 * np.sin(ang * 9 + .6) + .06 * np.sin(ang * 17)
    t = np.clip(up * .95 + .42 * np.abs(ang) ** 1.3 - ray, 0, 1.2)
    stops = np.array([0, .20, .38, .54, .70, .88, 1.2])
    warm = np.array([(.80, .74, .48), (.72, .74, .22), (.16, .55, .28), (.03, .34, .58), (.16, .06, .36), (.02, .018, .03), (.012, .012, .015)])
    burst = np.stack([np.interp(t, stops, warm[:, i]) for i in range(3)], axis=1)
    pink = np.exp(-((np.abs(ang) - 1.05) / .26) ** 2) * smoothstep(.75, .25, up)
    burst += (np.array((.78, .13, .24)) - burst) * (pink * .9)[:, None]
    k = on(near == 2)
    c.own += (burst - c.own) * k[:, None]
    c.smooth += (.58 - c.smooth) * k
    c.shade(k * smoothstep(.985, 1.0, up), .6)
    return c


# ---------------------------------------------------------------- the mini board's

def _mini(p, centre):
    return centre + (p - centre) / MINI


MINI_AT = np.array([K.BOOT_X, 0, -.03])  # it stands where the big one does


def _mini_straps(q):
    """across each of its two wide straps"""
    y, z = q[:, 1], q[:, 2]
    return (y + .058) * .80 + (z - .085) * .60, (y + .030) * .15 + (z - .190) * .99


def _mini_boot(q):
    u, (x, y, z) = K._upper(q), q.T
    r = np.abs(x - K.BOOT_X)
    d = u - .003 * smoothstep(-.135, -.139, y + .35 * r ** 2 / .05)
    w = _tube(q)
    liner = smax(w - .002, np.maximum(.215 - z, z - .275 - .010 * np.cos(y * 60)), .010)
    d = smin(d, liner, .003)
    d = smax(d, -smax(w + .012, .180 - z, .006), .004)
    straps = np.minimum(*[smax(np.abs(u - .0035) - .0065, np.maximum(np.abs(b) - w, .035 - z), .003) for b, w in zip(_mini_straps(q), (.025, .021))])
    sole = smin(K._sole(q) - .005, smax(np.abs(u - .003) - .006, np.abs(z - .004) - .017, .004), .004)
    loops = np.full(len(q), 1.0)
    for yy, t in ((-.050, -.4), (.052, .4)):
        loops = np.minimum(loops, smax(np.abs(np.hypot((y - yy) / .8, (z - .278) / 1.5) - .017) - .0028, r - .013, .001))
    return np.minimum(np.minimum(d, sole), np.minimum(straps, loops))


def mini_boot(p):
    return _mini_boot(_mini(p, MINI_AT)) * MINI.min()


def paint_mini_boot(p, n):
    q = _mini(p, MINI_AT)
    x, y, z = q.T
    u, r = K._upper(q), np.abs(x - K.BOOT_X)
    on = lambda k: k * 1.0
    c = Q.Coat(len(p), smooth=.34, tint=0, weave=Q.LEATHER)
    c.fill(np.ones(len(p)), WHITE * np.array((1.02, .99, .97)))
    c.seam(y + .35 * r ** 2 / .05 + .138, x, on((z > .03) & (z < .10)), stitch=1)
    c.seam(.046 - y, z, on((z < .2) & (z > .03)), stitch=2)
    c.seam(z - .150, y + x, on(y < .045), stitch=1)
    c.fill(on(((z > .217) & (u > -.02)) | (_tube(q) < -.006) & (z > .17)), NAVY, 0, .14, .7)
    for b, w in zip(_mini_straps(q), (.025, .021)):
        k = (np.abs(b) < w + .001) & (u > .003) & (z > .034)
        c.fill(on(k), CREAM, 0, .26, .45)
        c.stitches(np.abs(b) - w + .005, x + z, on(k))
        c.shade(on(np.abs(np.abs(b) - w) < .0014) * (z > .034), .65)
    c.fill(on((np.abs(np.hypot((y - .052) / .8, (z - .278) / 1.5) - .017) < .004) | (np.abs(np.hypot((y + .050) / .8, (z - .278) / 1.5) - .017) < .004)) * (r < .015) * (z > .272), TEAL, 0, .2, .8)
    k = ((K._sole(q) < .0075) | (np.abs(z - .004) < .0185) & (u > .001)) & (z < .024)
    splash = smoothstep(.12, .20, Q.noise(q, .021, 3) + .4 * Q.noise(q, .009, 4))
    c.fill(on(k), TEAL, 0, .3, Q.RUBBER)
    c.fill(k * splash, CORAL, 0, .3, Q.RUBBER)
    c.h += k * (z < -.004) * 3 * MM * smoothstep(-.3, .3, np.cos(2 * np.pi * y / .030))
    return c


def _mini_binding(q):
    boot, (x, y, z) = B._boot()(q), q.T
    base = B.plate(B._boot())(q)
    back, _ = _back(q, .230, 62, _v_windows, 4)  # its top ends under the pants' hem, which would swing through a higher one
    return base, back, np.minimum(B.straps(B._boot())(q), smax(np.abs(boot - .0105) - .004, np.maximum(np.abs(y - .050) - .018, x + .02), .003)), B.ratchets(q)


MINI_BED = np.array([MINI[1], MINI[2], MINI[0]])


def mini_binding(p):
    return np.min(_mini_binding(B.own(p) / MINI_BED), axis=0) * MINI_BED.min()


def mini_regions():
    part = lambda *k: lambda q: np.min([_mini_binding(q / MINI_BED)[i] for i in k], axis=0) * MINI_BED.min()
    return {"BindingHighback": part(1), "BindingStraps": part(2, 3)}


def paint_mini_binding(p, n):
    q = B.own(p) / MINI_BED
    x, y, z = q.T
    c = Q.Coat(len(p), smooth=.48, tint=0, weave=Q.PLASTIC)
    near = np.stack(_mini_binding(q), axis=1).argmin(axis=1)
    on = lambda k: k * 1.0
    c.fill(np.ones(len(p)), Q.BLACK * 1.4)
    c.fill(on(near == 1), SKY, 0, .55)
    c.fill(on(near == 2), SKY * .8, 0, .3, Q.LEATHER)
    across = (x - .022) * np.cos(np.radians(48)) - (y - .085) * np.sin(np.radians(48))  # the ankle strap's
    c.fill(on((near == 2) & (np.abs(np.abs(across) - .027) < .0055) & (x < .09)), CORAL, 0, .3, Q.LEATHER)
    c.fill(on((near == 2) & (x > .09)), CREAM, 0, .3, Q.LEATHER)
    c.fill(on(near == 3), CREAM, 0, .4)
    c.h += on(near == 3) * .9 * MM * np.sin(y * 2 * np.pi / .006)
    return c
