"""The yeti's body as signed distance shapes, in the pose yeti_rig.py describes (metres, x his left, -y front, z up).

His build is a silverback's (a crested skull set low between huge traps, a brow like a shelf, long heavy arms) on
MonsterView's skeleton, with a pot belly. Each part is meshed by itself and overlaps the next under the fur.
"""
import numpy as np

import yeti_rig as Y
from sdf import Loft, both_sides, capsule, ellipsoid, rbox, smax, smin, smoothstep


def union(k, *ds):
    d = ds[0]
    for e in ds[1:]:
        d = smin(d, e, k)
    return d


# ---- trunk, arms to the wrist, legs to the ankle ----

_trunk = Loft([  # z, centre x, centre y, reach +x, -x, front, back
    (1.48, 0, .03, .26, .26, .20, .22), (1.62, 0, .03, .40, .40, .33, .33), (1.84, 0, .02, .49, .49, .46, .40),
    (2.04, 0, .00, .53, .53, .53, .38), (2.24, 0, .00, .57, .57, .52, .40), (2.44, 0, .02, .61, .61, .47, .44),
    (2.62, 0, .03, .64, .64, .45, .47), (2.78, 0, .05, .57, .57, .38, .46), (2.92, 0, .06, .42, .42, .30, .39),
    (3.06, 0, .06, .25, .25, .20, .26)], axis="z", n=2.2, cap=(True, True), round_r=0.12)


def _arm(p):
    """the left arm, from the shoulder to the wrist"""
    q = (p - Y.SHOULDER) @ Y.arm_frame()  # hanging: x his left, y back, z up
    e, w = np.array([0, 0, -0.98]), np.array([0, 0, -1.90])
    d = capsule(q, (0, 0, 0), e, .235, .185)
    d = union(.07, d, ellipsoid(q, (.02, .0, -.10), (.27, .29, .30)),                 # deltoid
              ellipsoid(q, (-.01, -.090, -.52), (.165, .155, .32)),                    # biceps
              ellipsoid(q, (.02, .100, -.48), (.175, .155, .36)),                       # triceps
              capsule(q, e, w, .195, .125),
              ellipsoid(q, (.050, -.035, -1.20), (.180, .180, .32)), ellipsoid(q, (-.04, .03, -1.26), (.165, .170, .33)))
    return union(.03, d, ellipsoid(q, (0, .150, -.985), (.07, .06, .09)))              # the elbow's point


def _leg(p):
    d = capsule(p, (.27, .01, 1.84), Y.KNEE + (0, -.01, 0), .290, .205)
    d = union(.08, d, ellipsoid(p, (.28, -.10, 1.42), (.225, .20, .38)), ellipsoid(p, (.28, .11, 1.45), (.215, .19, .38)),
              capsule(p, Y.KNEE, Y.ANKLE + (0, .01, .02), .195, .150), ellipsoid(p, (.27, .085, .62), (.180, .175, .28)))
    return union(.03, d, ellipsoid(p, (.26, -.165, .93), (.095, .065, .11)))


def body(p):
    side = both_sides(lambda q: union(.10, ellipsoid(q, (.22, -.27, 2.60), (.26, .16, .17)),    # chest
                                      ellipsoid(q, (.33, .20, 2.42), (.24, .22, .36)),           # lats
                                      ellipsoid(q, (.21, .23, 1.80), (.25, .24, .24)),           # seat
                                      capsule(q, (.05, .16, 3.02), (.46, .06, 2.86), .19, .21)), .06)
    d = union(.09, _trunk(p), side(p), ellipsoid(p, (0, .25, 2.74), (.50, .30, .30)))            # the hump of the traps
    d = smin(d, both_sides(_leg, .02)(p), .09)
    d = smin(d, both_sides(_arm)(p), .11)
    return smax(d, p[:, 2] - 3.02, .06)  # the head covers the rest


# ---- head ----

def _gauss(v, s):
    return np.exp(-(v / s) ** 2)


def head(p):
    x, y, z = p.T
    a = np.abs(x)
    q = np.column_stack([a, y, z])
    d = union(.07, ellipsoid(q, (0, .0, 3.27), (.255, .300, .250)), ellipsoid(q, (0, .07, 3.45), (.095, .25, .135)),
              ellipsoid(q, (0, -.17, 3.10), (.205, .215, .190)))
    d = union(.055, d, ellipsoid(q, (0, -.295, 3.010), (.188, .185, .118)),           # muzzle
              ellipsoid(q, (0, -.235, 2.895), (.190, .200, .115)),                     # lower jaw
              ellipsoid(q, (0, -.335, 2.865), (.110, .100, .070)),                     # chin
              ellipsoid(q, (.150, -.245, 3.115), (.075, .085, .070)))                  # cheekbone
    d = union(.045, d, capsule(q, (0, -.345, 3.262), (.095, -.335, 3.292), .046, .050),
              capsule(q, (.095, -.335, 3.292), (.200, -.215, 3.240), .050, .030))      # the brow's shelf
    # eye sockets: a hollow the lids just fill, opening out to the front
    d = smax(d, -(np.linalg.norm(q - (Y.EYE + (.002, -.052, -.004)), axis=1) - .048), .020)
    d = smax(d, -(np.linalg.norm(q - Y.EYE, axis=1) - .0455), .006)
    d = union(.035, d, capsule(q, (0, -.335, 3.225), (0, -.425, 3.115), .030, .048),   # nose
              ellipsoid(q, (.050, -.425, 3.088), (.047, .048, .037)))
    d = smax(d, -ellipsoid(q, (.036, -.475, 3.078), (.021, .034, .016)), .012)
    # creases: (depth m, distance to the line m, width m, mask)
    front = smoothstep(-.10, -.22, y)
    for depth, dist, w, m in (
            (.009, z - (3.375 + .10 * a), .012, smoothstep(.17, .10, a)), (.007, z - (3.415 + .06 * a), .011, smoothstep(.15, .07, a)),
            (.008, a - .024, .010, smoothstep(.045, .015, np.abs(z - 3.285))),                                   # frown
            (.007, ((z - 3.075) + 1.25 * (a - .105)) / 1.6, .016, smoothstep(.09, .12, a) * smoothstep(.19, .15, a)),   # nose to mouth
            (.005, (z - 3.138) + .30 * (a - .10), .009, smoothstep(.05, .08, a) * smoothstep(.16, .12, a)),     # under the eye
            (.004, (z - 3.118) + .45 * (a - .10), .009, smoothstep(.06, .09, a) * smoothstep(.17, .13, a)),
            (.008, z - 2.905 + .5 * a * a, .013, smoothstep(.12, .08, a))):                                    # over the chin
        d = d + depth * _gauss(dist, w) * m * front
    m = (z - Y.mouth_z(np.minimum(a, .18)))
    lips = smoothstep(.185, .13, a) * front
    d = d - (.017 * _gauss(m - .028, .019) + .021 * _gauss(m + .031, .022)) * lips
    # the mouth: a parted slit at the lips opening into a hollow, which the jaw bone closes or gapes
    slit = np.maximum(np.maximum(np.abs(m) - .0105, a - .172 + .25 * np.maximum(y + .30, 0)), y + .20)
    d = smax(d, -slit, .006)
    d = smax(d, -np.maximum(ellipsoid(q, (0, -.245, 2.990), (.140, .165, .058)), -(y + .42)), .012)
    ear = smax(ellipsoid(q, (.285, .045, 3.175), (.030, .060, .080)), -ellipsoid(q, (.315, .028, 3.180), (.024, .034, .050)), .012)
    d = smin(d, ear, .02)
    return smin(d, capsule(p, (0, .10, 2.72), (0, .03, 3.10), .20, .19), .08)


# ---- the left hand, in the hanging arm's frame at the wrist: palm to his right (-x), thumb to the front (-y) ----

FINGERS = [(-.088, .205, .0335), (-.030, .235, .0355), (.030, .225, .0345), (.086, .180, .0305)]  # y, length, radius


def hand(p):
    d = union(.05, rbox(p, (0, -.002, -.135), (.052, .118, .115), .048), capsule(p, (0, 0, .06), (0, 0, -.08), .098, .085),
              ellipsoid(p, (-.03, -.07, -.10), (.055, .06, .085)))
    for y, n, r in FINGERS:
        k, m = np.array([0, y, -.225]), np.array([-.022, y * 1.10, -.225 - .52 * n])
        t = np.array([-.080, y * 1.10, -.225 - .93 * n])
        f = smin(capsule(p, k, m, r * 1.12, r), capsule(p, m, t, r * 1.02, r * .86), .010)
        f = smin(f, ellipsoid(p, m + (.012, 0, 0), (r * 1.02, r * 1.06, r * .8)), .012)  # knuckle
        d = smin(d, f, .022)
    t = smin(capsule(p, (-.025, -.095, -.07), (-.050, -.165, -.150), .046, .040), capsule(p, (-.050, -.165, -.150), (-.075, -.190, -.235), .040, .032), .012)
    return smin(d, t, .03)


def claws():
    """(root, tip, radius) of each nail of the left hand and thumb"""
    out = [((-.082 + .014, y * 1.10, -.225 - .93 * n - .012), (-.128, y * 1.12, -.225 - .93 * n - .078), r * .62) for y, n, r in FINGERS]
    return out + [((-.070, -.192, -.250), (-.105, -.208, -.312), .021)]


# ---- the left foot, from the ankle ----

TOES = [(-.098, -.365, .050), (-.030, -.400, .041), (.026, -.392, .037), (.078, -.368, .034), (.124, -.332, .031)]


def foot(p):
    d = Loft([  # y, centre x, centre z, reach +x, -x, down, up
        (-.36, .010, -.075, .135, .125, .043, .045), (-.24, .006, -.070, .150, .138, .050, .070), (-.08, .004, -.055, .125, .118, .065, .100),
        (.08, 0, -.045, .110, .110, .075, .110), (.17, 0, -.055, .080, .080, .065, .070)], axis="y", n=2.3, round_r=.04)(p)
    d = smin(d, capsule(p, (0, 0, .10), (0, .01, -.03), .118, .112), .05)
    for x, y, r in TOES:
        d = smin(d, capsule(p, (x, y + .10, -.075), (x, y, -.082), r, r * .92), .018)
    return smax(d, -(p[:, 2] + Y.SOLE), .015)


def toenails():
    return [((x, y - r * .55, -.074), (x, y - r - .040, -.100), r * .62) for x, y, r in TOES]


# ---- teeth: (root, tip, radius) ----

def teeth():
    """the upper row on the head, the lower on the jaw, both sides; canines longest"""
    up, low = [], []
    for i, (deg, n, r) in enumerate(((7, .030, .0135), (20, .032, .0130), (35, .078, .0190), (50, .036, .0150), (64, .032, .0150))):
        for s in (-1, 1):
            t = np.radians(deg) * s
            at = np.array([.138 * np.sin(t), -.235 - .185 * np.cos(t), 0])
            zm = Y.mouth_z(at[0])
            up.append((at + (0, 0, zm + .030), at * (.98, .99, 1) + (0, 0, zm + .012 - n), r))
    for i, (deg, n, r) in enumerate(((6, .026, .0120), (17, .028, .0120), (29, .080, .0190), (43, .030, .0145), (57, .028, .0145))):
        for s in (-1, 1):
            t = np.radians(deg) * s
            tusk = i == 2  # they stand outside the upper lip, so he shows them with his mouth shut
            at = np.array([(.158 if tusk else .128) * np.sin(t), -.225 - (.272 if tusk else .180) * np.cos(t), 0])
            zm = Y.mouth_z(at[0])
            low.append((at + (0, 0, zm - .032), at * ((1.04, 1.05, 1) if tusk else (.98, .99, 1)) + (0, 0, zm - .014 + n), r))
    return up, low


# ---- which skin is bare: 1 on the face, palms and soles, 0 under fur ----

def bare_head(p):
    a, y, z = np.abs(p[:, 0]), p[:, 1], p[:, 2]
    face = smoothstep(1.06, .90, np.sqrt((a / .200) ** 2 + ((z - 3.135) / np.where(z > 3.135, .205, .235)) ** 2))
    chin = smoothstep(2.855, 2.900, z)
    ear = smoothstep(.275, .290, a) * smoothstep(.10, .06, np.abs(z - 3.175))
    return np.maximum(face * smoothstep(-.10, -.17, y) * chin, ear)


def bare_hand(q):
    palm = smoothstep(-.005, -.040, q[:, 0])
    return np.maximum(palm, smoothstep(-.20, -.27, q[:, 2])) * smoothstep(.02, -.05, q[:, 2])


def bare_foot(q):
    return np.maximum(smoothstep(-.095, -.110, q[:, 2]), smoothstep(-.28, -.35, q[:, 1]))
