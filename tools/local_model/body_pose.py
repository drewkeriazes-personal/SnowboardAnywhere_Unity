"""
The local's skeleton and how he sits or stands in each scene (no bpy here). His bones are the rider's own twenty
(rider_parts.py) with fingers, a jaw, eyes and lids more, so what fits the rider fits him.

He is built in the pose he is seen in, and that is the model's rest: the cloth is draped there, the folds are baked there, and
the game only moves him a little way from it. Frame: rider_model's, metres, facing -y, x to his left, z up. A pose is worked
out with the hips where the rider's stand; `lift` then sets him on the floor.
"""
import numpy as np
from mathutils import Matrix, Vector

import head_shape as H
import rider_parts as R
import spread

FINGERS = ("Index", "Middle", "Ring", "Pinky")
# the left hand as it hangs, from the wrist: fingers down -z, thumb toward -y, palm toward -x
KNUCKLE = {"Index": (.001, -.0300, -.0920), "Middle": (.0025, -.0095, -.0960), "Ring": (.0015, .0110, -.0910), "Pinky": (-.002, .0295,
    -.0830)}
BONE_LENGTH = {"Index": (.0420, .0250, .0200), "Middle": (.0460, .0290, .0210), "Ring": (.0420, .0270, .0210), "Pinky": (.0330, .0200,
    .0185)}
THUMB_AT, THUMB_LENGTH = (-.0060, -.0230, -.0260), (.0440, .0330, .0260)
HAND_BONES = [s + f + str(k) for s in ("Left", "Right") for f in ("Thumb",) + FINGERS for k in (1, 2, 3)]
FACE_BONES = [side + part for part in ("Eye", "Lid", "Mouth", "Brow") for side in ("Left", "Right")]
NAMES = R.BONES + HAND_BONES + FACE_BONES
AT = {n: i for i, n in enumerate(NAMES)}
SEAT = .105  # m: the seat under the hip joints


def turn(axis, deg):
    return np.array(Matrix.Rotation(np.radians(deg), 3, axis))


def unit(v):
    v = np.asarray(v, float)
    return v / np.linalg.norm(v)


def frame(down, front):
    """the turn that takes a hanging limb (down -z, front -y) to these directions"""
    z = -unit(down)
    y = -np.asarray(front, float)
    y = unit(y - z * (y @ z))
    return np.stack([np.cross(y, z), y, z], 1)


class Pose:
    """W[bone] the world turn from the bind frame, P[bone] where it is"""

    def __init__(self, trunk, lift, sunk=.027):
        """`sunk`: how much nearer his shoulders his head sits than the rider's, whose neck is drawn long for his collar. The arms
        hang lower too: the rider's shoulders are a padded jacket's"""
        self.W, self.P, self.lift = {}, {}, lift
        own = {"Head": np.array([0, 0, sunk]), "LeftArm": np.array([.010, 0, .020]), "RightArm": np.array([-.010, 0, .020])}
        for i in R.ORDER:
            n, p = R.BONES[i], R.PARENT[i]
            t = trunk.get(n, np.eye(3))
            self.W[n] = t if p is None else self.W[R.BONES[p]] @ t
            self.P[n] = R.J[i].copy() if p is None else self._from(R.BONES[p], R.J[i] - R.J[p] - own.get(n, np.zeros(3)))
        self.fingers = {}

    def _from(self, parent, offset):
        return self.P[parent] + self.W[parent] @ np.asarray(offset)

    def limb(self, side, upper, lower, end, to, bend, back=False):
        """two bones to `to`, the middle joint out toward `bend`; a knee folds `back`, an elbow forward"""
        u, l, e = side + upper, side + lower, side + end
        a = self.P[u]
        r0, r1 = (np.linalg.norm(R.J[R.B[x]] - R.J[R.B[y]]) for x, y in ((l, u), (e, l)))
        to = np.asarray(to, float)
        d = np.linalg.norm(to - a)
        if d > (r0 + r1) * .998:
            to = a + (to - a) * (r0 + r1) * .998 / d
            d = (r0 + r1) * .998
        way = (to - a) / d
        out = np.asarray(bend, float)
        out = unit(out - way * (out @ way))
        k = (r0 * r0 - r1 * r1 + d * d) / (2 * d)
        mid = a + way * k + out * np.sqrt(max(r0 * r0 - k * k, 0))
        front = out if back else -out  # a knee points forward, an elbow back
        self.W[u], self.W[l] = frame(mid - a, front), frame(to - mid, front)
        self.P[l], self.P[e] = mid, to
        return self

    def hand(self, side, fingers, palm, curls, thumb):
        """
        the hand's turn from where its fingers point and its palm looks; `curls` degrees at each finger's three joints (one
        triple, or one a finger), `thumb` its three bones' ways in the left hand's own frame
        """
        s = 1 if side == "Left" else -1
        f, p = unit(fingers), np.asarray(palm, float)
        p = unit(p - f * (p @ f))
        t = np.cross(p, f) * s
        W = self.W[side + "Hand"] = np.stack([-p * s, -t, -f], 1)
        at, flip = self.P[side + "Hand"], np.array([s, 1, 1])
        for name in FINGERS:
            c = curls[name] if isinstance(curls, dict) else curls
            fan = {"Index": -3, "Middle": 0, "Ring": 3, "Pinky": 7}[name] * (1 - min(c[0], 60) / 60)
            pos, a = at + W @ (np.array(KNUCKLE[name]) * flip), 0
            for k in range(3):
                a += c[k]
                w = W @ turn("X", -fan) @ turn("Y", a * s)
                self.W[f"{side}{name}{k + 1}"], self.P[f"{side}{name}{k + 1}"] = w, pos
                pos = pos - w[:, 2] * BONE_LENGTH[name][k]
            self.P[f"{side}{name}4"] = pos
        pos = at + W @ (np.array(THUMB_AT) * flip)
        for k in range(3):
            w = W @ frame(np.array(thumb[k]) * flip, np.array([-.5, -.3, .8]) * flip)
            self.W[f"{side}Thumb{k + 1}"], self.P[f"{side}Thumb{k + 1}"] = w, pos
            pos = pos - w[:, 2] * THUMB_LENGTH[k]
        self.P[side + "Thumb4"] = pos
        self.fingers[side] = curls
        return self

    def foot(self, side, out, pitch=0.0):
        s = 1 if side == "Left" else -1
        self.W[side + "Foot"] = turn("Z", out * s) @ turn("X", pitch)
        return self

    def face(self):
        """the eyes and their lids, on the head"""
        for n in FACE_BONES:
            at = H.EYE * [1 if n.startswith("Left") else -1, 1, 1]
            self.W[n], self.P[n] = self.W["Head"], self._from("Head", at - R.J[R.B["Head"]])
        return self

    def marks(self):
        """
        places the game reads, as bones that carry nothing (name: parent, where): the middle of what each fist holds and a
        point along it past the thumb, and the middle of his eyes and a point he looks at
        """
        out = {}
        for side, s in (("Left", 1), ("Right", -1)):
            at, W = self.P[side + "Hand"], self.W[side + "Hand"]
            grip = at + W @ np.array([-.025 * s, 0, -.077])
            out[side + "Grip"], out[side + "GripUp"] = (side + "Hand", grip), (side + "Hand", grip - W[:, 1] * .05)
        eyes = self._from("Head", H.EYE * [0, 1, 1] - R.J[R.B["Head"]])
        out["Gaze"], out["GazeTo"] = ("Head", eyes), ("Head", eyes - self.W["Head"][:, 1] * .3)
        return out

    def skins(self):
        """the rider's bones' and the spread ones' matrices, as drape.py has them"""
        m = np.tile(np.eye(4), (len(R.BONES), 1, 1))
        for i, n in enumerate(R.BONES):
            m[i, :3, :3], m[i, :3, 3] = self.W[n], self.P[n] - self.W[n] @ R.J[i]
        return np.concatenate([m, spread.matrices({n: Matrix(self.W[n].tolist()) for n in R.BONES}, {n: self.P[n] for n in R.BONES})])

    def turns(self):
        """each of the rider's bones' turn from its parent's"""
        return {n: self.W[n] if R.PARENT[i] is None else self.W[R.BONES[R.PARENT[i]]].T @ self.W[n] for i, n in enumerate(R.BONES)}

    def own(self, bone, p):
        """points in a bone's bind frame, from its joint"""
        return (p - self.P[bone]) @ self.W[bone]

    def carry(self, bone, p):
        """bind points gone with a bone"""
        return (p - R.J[R.B[bone]]) @ self.W[bone].T + self.P[bone]


FIST = {"Index": (72, 92, 52), "Middle": (76, 92, 52), "Ring": (80, 92, 52), "Pinky": (84, 90, 50)}  # round a bar 2.5 cm thick
ROUND = [(-.62, -.52, -.60), (-.80, -.05, -.60), (-.62, .62, -.48)]  # its thumb, over the fingers
REST = {"Index": (18, 24, 14), "Middle": (22, 28, 16), "Ring": (26, 30, 18), "Pinky": (28, 30, 18)}
ALONG = [(-.45, -.60, -.66), (-.28, -.35, -.89), (-.20, -.12, -.97)]
KEYS = {"Index": (20, 34, 22), "Middle": (24, 38, 24), "Ring": (26, 38, 24), "Pinky": (24, 32, 20)}
ROUND_PAD = {"Index": (34, 62, 40), "Middle": (48, 74, 44), "Ring": (54, 78, 46), "Pinky": (58, 78, 46)}  # a game pad's prongs
ON_PAD = [(-.55, -.62, -.56), (-.52, -.34, -.78), (-.48, -.10, -.87)]  # its thumbs, over the top
UNDER = [(-.50, -.58, -.64), (-.42, -.20, -.88), (-.35, .05, -.93)]


def cheers():
    """sat forward on the boot bench, a forearm on his thigh, the mug in his left hand, toward the yeti"""
    t = {"Hips": turn("X", -4), "Spine": turn("X", 9), "Spine1": turn("Z", 5) @ turn("X", 9), "Spine2": turn("Z", 7) @ turn("X", 5),
         "Neck": turn("Z", 8) @ turn("X", -4), "Head": turn("Z", 9) @ turn("X", -9)}
    p = Pose(t, .44 - (.93 - SEAT), .018)
    floor = -p.lift
    for side, s in (("Left", 1), ("Right", -1)):
        p.limb(side, "UpLeg", "Leg", "Foot", (.20 * s, -.43 - .05 * s, floor + .10), (.25 * s, -.5, 1), True).foot(side, 14)
    p.limb("Left", "Arm", "ForeArm", "Hand", (.265, -.335, 1.150), (.55, .55, -.6)).hand("Left", (-.22, -1, .10), (-1, .22, 0), FIST, ROUND)
    p.limb("Right", "Arm", "ForeArm", "Hand", (-.155, -.300, 1.068), (-.75, .45, -.2)).hand("Right", (.42, -1, -.34), (.25, -.15, -1),
        REST, ALONG)
    return p.face()


def desk():
    """sat at the desk, a hand on the keys and one on the mouse, leaning in a little"""
    t = {"Hips": turn("X", -2), "Spine": turn("X", 6), "Spine1": turn("X", 7), "Spine2": turn("X", 5), "Neck": turn("X", 2),
        "Head": turn("X", -12)}
    p = Pose(t, .47 - (.93 - SEAT))
    floor, top = -p.lift, .735 - p.lift
    for side, s in (("Left", 1), ("Right", -1)):
        p.limb(side, "UpLeg", "Leg", "Foot", (.15 * s, -.40 + .06 * s, floor + .10), (.15 * s, -.5, 1), True).foot(side, 9)
    p.limb("Left", "Arm", "ForeArm", "Hand", (.135, -.375, top + .048), (.55, .6, -.6)).hand("Left", (-.16, -1, -.03), (-.10, 0, -1),
        KEYS, UNDER)
    p.limb("Right", "Arm", "ForeArm", "Hand", (-.265, -.385, top + .038), (-.55, .6, -.6)).hand("Right", (.06, -1, .06), (.06, 0, -1),
        REST, ALONG)
    return p.face()


def tune():
    """stood at the bench over a board, his right hand round a tool and his left flat on the base"""
    t = {"Hips": turn("X", 14), "Spine": turn("X", 7), "Spine1": turn("X", 7), "Spine2": turn("X", 5), "Neck": turn("X", 2),
        "Head": turn("X", 2)}
    p = Pose(t, -.035)
    top = .985 - p.lift  # the board's base, up
    for side, s in (("Left", 1), ("Right", -1)):
        p.limb(side, "UpLeg", "Leg", "Foot", (.17 * s, .02 - .10 * s, .10 - p.lift), (.25 * s, -1, .1), True).foot(side, 16)
    p.limb("Left", "Arm", "ForeArm", "Hand", (.290, -.400, top + .052), (.8, .5, -.1)).hand("Left", (-.25, -1, -.34), (-.10, .25, -1), (4,
        10, 8), ALONG)
    p.limb("Right", "Arm", "ForeArm", "Hand", (-.150, -.395, top + .118), (-.8, .5, .1)).hand("Right", (.06, -1, -.25), (0, .25, -1),
        FIST, ROUND)
    return p.face()


def friend():
    """stood easy with his weight on one leg, a mug held up before his chest in his left hand and the other at his side"""
    t = {"Hips": turn("Z", 4) @ turn("Y", 2), "Spine": turn("X", 1), "Spine1": turn("Y", -2), "Spine2": turn("X", 3), "Neck": turn("X",
        2), "Head": turn("X", -4)}
    p = Pose(t, -.012)
    for side, s in (("Left", 1), ("Right", -1)):
        p.limb(side, "UpLeg", "Leg", "Foot", (.13 * s + .01, -.03 - .05 * s, .10 - p.lift), (.2 * s, -1, .1), True).foot(side, 15)
    p.limb("Left", "Arm", "ForeArm", "Hand", (.215, -.335, 1.215), (.6, .5, -.7)).hand("Left", (-.30, -1, .10), (-1, .30, 0), FIST, ROUND)
    p.limb("Right", "Arm", "ForeArm", "Hand", (-.315, -.060, .905), (-.5, .9, 0)).hand("Right", (.06, -.30, -1), (1, .25, 0), REST, ALONG)
    return p.face()


def at_a_game(lean=0.0):
    """cross-legged on the floor at a game, leaning in to it, the pad in both hands over his lap and his eyes on the screen"""
    t = {"Hips": turn("X", -8), "Spine": turn("X", 12 + lean), "Spine1": turn("X", 13 + lean), "Spine2": turn("X", 8),
        "Neck": turn("X", -4), "Head": turn("X", -14 - 2 * lean)}
    p = Pose(t, .02 - (.93 - SEAT))
    floor = -p.lift
    # his knees fall wide and his shins cross at the ankles, the left one in front, each foot by the other knee
    for side, s, ankle, toes, sole in (("Left", 1, (-.065, -.462, floor + .068), (-.58, -.81, -.05), (-.81, .58, -.10)),
                                       ("Right", -1, (.078, -.300, floor + .058), (.74, -.66, -.06), (.68, .70, .06))):
        p.limb(side, "UpLeg", "Leg", "Foot", ankle, (s, -.50, .26), True)
        p.W[side + "Foot"] = frame(sole, toes)
    for side, s in (("Left", 1), ("Right", -1)):
        p.limb(side, "Arm", "ForeArm", "Hand", (.096 * s, -.300, floor + .345), (.75 * s, .35, -.55)).hand(side, (-.34 * s, -1, .16),
            (-.95 * s, .25, -.25), ROUND_PAD, ON_PAD)
    return p.face()


SCENES = {"Cheers": cheers, "Desk": desk, "Tune": tune, "Friend": friend, "Mate": at_a_game, "Game": lambda: at_a_game(-3)}
