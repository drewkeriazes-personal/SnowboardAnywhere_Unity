"""
Joggers on a man sat cross-legged. Hung by the solver they fall in on themselves, so here they are a distance field drawn round
his posed legs, as the long sleeve is round an arm: a thigh, a knee, a calf and a closed cuff, with the folds where a knit
gathers. No bpy here.
"""
import numpy as np

import body_pose as B
import clothes as G
import kit_paint as K
import rider_parts as R
from sdf import Loft, capsule, ellipsoid, smax, smin, smoothstep

SIDES = (("Left", 1), ("Right", -1))
# (m from the joint up the bone, its middle across and back, then how far out, in, to the front and behind)
THIGH = [(-.480, 0, 0, .038, .038, .042, .036), (-.440, 0, 0, .056, .055, .062, .052), (-.370, 0, 0, .064, .061, .073, .066),
         (-.260, 0, 0, .081, .075, .093, .088), (-.150, 0, 0, .094, .088, .102, .104), (-.050, 0, 0, .097, .094, .098, .110),
         (.060, 0, 0, .078, .080, .078, .090)]
SHIN = [(-.345, 0, 0, .043, .042, .043, .045), (-.315, 0, 0, .054, .053, .053, .060), (-.250, 0, 0, .051, .049, .048, .065),
        (-.170, 0, 0, .057, .055, .050, .079), (-.100, 0, 0, .059, .057, .054, .079), (-.030, 0, 0, .054, .053, .060, .054),
        (.040, 0, 0, .038, .038, .044, .038)]
SEAT = [(.760, 0, .020, .070, .070, .060, .080), (.810, 0, .020, .135, .135, .085, .125), (.870, 0, .014, .158, .158, .100, .138),
        (.940, 0, .008, .156, .156, .104, .118), (1.02, 0, .004, .152, .152, .102, .104)]  # by height, as the rider stands
CUFF_TOP = -.325  # from the knee
CUFF = (.0400, .0410, .0405, .0385, .0340)  # its girth, down into the sock or the slipper


def _blend(a, b, k):
    """smin with a reach of its own at each point"""
    h = np.clip(.5 + .5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


class Joggers:
    def __init__(self, pose, place):
        """`place`: points of the standing pattern and their weights into the pose, as the socks or slippers go"""
        self.pose, self.floor = pose, -pose.lift
        self.thigh, self.shin = Loft(THIGH, n=2.1, round_r=.030), Loft(SHIN, n=2.05, round_r=.012)
        self.seat = Loft(SEAT, n=2.2, round_r=.03)
        z = np.array([.170, .150, .130, .112, .098])
        self.cuff = {}
        for side, s in SIDES:  # a foot turned at the ankle carries the end of the leg with it: the cuff runs on down to it
            line = np.column_stack([.100 * s + 0 * z, .002 + .016 * smoothstep(.17, .10, z), z])
            self.cuff[side] = place(line, R.w_boots(line))

    def leg(self, side, s, p):
        """(how far outside the cloth of a leg, m past its knee and negative above it, the turn round it: 0 in front, + outward)"""
        t, c = self.pose.own(side + "UpLeg", p) * [s, 1, 1], self.pose.own(side + "Leg", p) * [s, 1, 1]
        past, line = self._past(side, p), self.cuff[side]
        knee = ellipsoid(c, (0, -.020, -.008), (.046, .052, .056))  # the cap, under cloth drawn tight on it
        cuff = np.min([capsule(p, a, b, r0, r1) for a, b, r0, r1 in zip(line, line[1:], CUFF, CUFF[1:])], 0)
        shin = smin(smax(smin(self.shin(c), knee, .020), CUFF_TOP - c[:, 2], .008), cuff, .004)
        along = np.where(past, -c[:, 2], -(t[:, 2] + .44))
        turn = np.where(past, np.arctan2(c[:, 0], -c[:, 1]), np.arctan2(t[:, 0], -t[:, 1]))
        return smin(self.thigh(t), shin, .016), along, turn

    def _past(self, side, p):
        knee, hip, foot = (self.pose.P[side + b] for b in ("Leg", "UpLeg", "Foot"))
        return (p - knee) @ (B.unit(foot - knee) + B.unit(knee - hip)) > 0

    def seat_at(self, p):
        return self.pose.own("Hips", p) + R.J[R.B["Hips"]]

    def parts(self, p):
        """(0 the left leg or 1 the right, m past its knee, the turn round it, how far outside that leg, and the seat)"""
        d, along, turn = (np.stack(x, 1) for x in zip(*(self.leg(side, s, p) for side, s in SIDES)))
        who = d.argmin(1)
        at = np.arange(len(p)), who
        return who, along[at], turn[at], d, self.seat(self.seat_at(p))

    def __call__(self, p):
        who, along, turn, d, seat = self.parts(p)
        near = smoothstep(.12, .02, seat)
        legs = _blend(d[:, 0], d[:, 1], .004 + .050 * near)
        d = smin(legs, seat, .050) - self.creases(p, along, turn, seat) * smoothstep(0, .025, np.abs(d[:, 0] - d[:, 1]))
        return smax(d, self.floor + .002 - p[:, 2], .012)

    def creases(self, p, s, a, seat):
        """how far the knit stands off him (m): folded into the lap and behind the knee, gathered over the cuff"""
        fold = lambda phase: np.abs(np.sin(phase / 2)) ** .8 - .62  # round crests, tight valleys
        near = lambda at, wide: np.exp(-((s - at) / wide) ** 2)
        stray = 2.4 * K.noise(p, .060, 31)
        some = np.clip(.7 + .9 * K.noise(p, .050, 33), .15, 1.3)
        behind, front = .5 - .5 * np.cos(a), .5 + .5 * np.cos(a)
        h = .0100 * behind ** 1.5 * near(0, .080) * fold(np.abs(s) * 2 * np.pi / .042 + 2 * np.abs(a) + stray)
        h += .0085 * some * near(-.390, .075) * fold(s * 2 * np.pi / .060 + 2 * a + stray)
        h += .0070 * some * near(-.210, .110) * fold(s * 2 * np.pi / .170 - 3 * a + 1.5 * stray)  # drawn slantwise to the knee
        h += .0040 * some * front * near(-.055, .045) * fold(4 * a + s * 2 * np.pi / .110 + stray)
        h += .0050 * some * near(.160, .080) * fold(s * 2 * np.pi / .085 + 2 * a + 1.4 * stray)
        h += .0070 * some * near(.290, .032) * fold(s * 2 * np.pi / .027 + 2 * a + 1.3 * stray)
        return h * smoothstep(-CUFF_TOP, -CUFF_TOP - .012, s) * smoothstep(-.015, .050, seat)

    def weights(self, p):
        """the seat on his hips, a thigh, a shin and a cuff each on its own bone, run together over the joints"""
        who, s, _, d, seat = self.parts(p)
        w = np.zeros((len(p), len(B.NAMES)))
        hips = smoothstep(-.040, .050, d.min(1) - seat) * smoothstep(-.20, -.32, s)
        knee, foot = smoothstep(-.055, .055, s), smoothstep(.300, .400, s)
        for k, (side, _) in enumerate(SIDES):
            on = (who == k) * (1 - hips)
            for bone, share in (("UpLeg", 1 - knee), ("Leg", knee * (1 - foot)), ("Foot", knee * foot)):
                w[:, B.AT[side + bone]] = on * share
        w[:, B.AT["Hips"]] = hips
        return w

    def paint(self, colour=G.JOGGERS):
        def f(p, n):
            c = G._jersey(len(p), colour, p, 9)
            c.smooth[:] = .10
            who, s, a, d, seat = self.parts(p)
            cuff = smoothstep(-CUFF_TOP - .001, -CUFF_TOP + .001, s)
            c.tone(1 + np.clip(45 * self.creases(p, s, a, seat), -.20, .10) * (1 - cuff))
            G._rib(c, cuff, a * .043)
            c.seam(s + CUFF_TOP, a * .045, stitch=0)
            leg = (s > -.40) * (1 - cuff)
            c.seam((a - np.pi / 2) * np.interp(s, [-.4, 0, .3], [.095, .060, .054]), s, leg, stitch=1)
            return c
        return f

    def under_tee(self, p):
        """what no one sees of it"""
        _, _, _, legs, seat = self.parts(p)
        return (self.seat_at(p)[:, 2] > .955) & (legs.min(1) > .040) & (seat < .02)

    def box(self):
        at = np.array([self.pose.P[n] for n in ("Hips", "Spine", *(s + b for s, _ in SIDES for b in ("UpLeg", "Leg", "Foot")))])
        return np.append(at.min(0)[:2] - .14, self.floor - .01), at.max(0) + .14
