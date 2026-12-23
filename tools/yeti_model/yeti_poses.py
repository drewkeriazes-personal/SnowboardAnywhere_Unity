"""The game's poses for the Blender previews: MonsterView's chase, eat and stand, the lodge's, and the faces.

In three.js's frame as MonsterView writes them (x right, y up, z back), so the numbers are the C#'s. A pose is a 4x4 per
bone taking the modelled body to the posed one.
"""
import numpy as np

import yeti_rig as Y

TO_BLENDER = np.array([[-1., 0, 0], [0, 0, 1], [0, 1, 0]])
HIP_H, ANKLE = 1.92, .12


def rx(a):
    c, s = np.cos(a), np.sin(a)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def ry(a):
    c, s = np.cos(a), np.sin(a)
    return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])


def rz(a):
    c, s = np.cos(a), np.sin(a)
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


def euler(x, y, z):
    return rx(x) @ ry(y) @ rz(z)


def unit(v):
    return v / max(np.linalg.norm(v), 1e-9)


class Rig:
    """the bones' local places and turns, solved to the world; identity is standing with the arms hanging, as the game's"""

    def __init__(self):
        joint = {n: TO_BLENDER.T @ at for n, (_, at) in Y.BONES.items()}
        self.model = joint
        self.pos, self.rot, self.scale, self.lift, self.world = {}, {}, {}, {}, {}
        A = TO_BLENDER.T @ Y.arm_frame() @ TO_BLENDER
        F = np.diag([-1., 1, 1])
        for n in Y.NAMES:
            on_arm = n[1:] in ("Arm", "Fore", "Hand", "Fingers", "Tips", "Thumb", "Shoulder")
            self.lift[n] = (A if n[0] == "L" else F @ A @ F) if on_arm else np.eye(3)
        for n, (p, _) in Y.BONES.items():
            self.pos[n] = self.lift[p].T @ (joint[n] - joint[p]) if p else joint[n]
            self.rot[n], self.scale[n] = np.eye(3), np.ones(3)

    def solve(self):
        for n, (p, _) in Y.BONES.items():
            m = np.eye(4)
            m[:3, :3], m[:3, 3] = self.rot[n] @ np.diag(self.scale[n]), self.pos[n]
            self.world[n] = self.world[p] @ m if p else m
        return self

    def at(self, n):
        return self.world[n][:3, 3]

    def set_world(self, n, r):
        q = self.world[Y.BONES[n][0]][:3, :3]
        self.rot[n] = (q / np.linalg.norm(q, axis=0)).T @ r
        self.solve()

    def two_bone(self, up, lo, end, target, pole, facing):
        """RiderIK.Solve"""
        self.solve()
        a, b = np.linalg.norm(self.pos[lo]), np.linalg.norm(self.pos[end])
        H = self.at(up)
        d = np.asarray(target, float) - H
        c = np.clip(np.linalg.norm(d), abs(a - b) + .02, a + b - 1e-4)
        dn = unit(d)
        ca = np.clip((a * a + c * c - b * b) / (2 * a * c), -1, 1)
        p = unit(np.asarray(pole, float) - dn * np.dot(pole, dn))
        K = H + dn * a * ca + p * a * np.sqrt(1 - ca * ca)
        E = H + dn * c

        def frame(y, front):
            return np.stack([np.cross(y, -front), y, -front], 1)
        y = unit(H - K)
        front = facing * unit(p - y * np.dot(p, y))
        self.set_world(up, frame(y, front))
        hinge, yl = np.cross(y, front), unit(K - E)
        self.set_world(lo, frame(yl, np.cross(hinge, yl)))

    def shoulders(self):
        """the helper at each shoulder takes half the arm's swing and none of its twist"""
        for s in "LR":
            chest, arm = self.world["Chest"][:3, :3], self.world[s + "Arm"][:3, :3]
            v0 = np.array([0, -1., 0])
            h = unit(v0 + chest.T @ arm @ v0 + np.array([1e-4, 0, 0]))
            ax, cs = np.cross(v0, h), np.dot(v0, h)
            sn = np.linalg.norm(ax)
            k = ax / max(sn, 1e-9)
            K = np.array([[0, -k[2], k[1]], [k[2], 0, -k[0]], [-k[1], k[0], 0]])
            self.rot[s + "Shoulder"] = np.eye(3) + sn * K + (1 - cs) * K @ K
        self.solve()

    def skin(self):
        """per bone, model to posed, in Blender's frame"""
        self.shoulders()
        C = np.eye(4)
        C[:3, :3] = TO_BLENDER
        out = []
        for n in Y.NAMES:
            m = np.eye(4)
            m[:3, :3], m[:3, 3] = self.lift[n], self.model[n]
            out.append(C @ self.world[n] @ np.linalg.inv(m) @ C.T)
        return np.array(out)


# brow (in, up, forward m), its tilt (inner end down), upper lid shut, lower lid shut (rad), upper lip (up, forward),
# corners (out, up), lower lip down, jaw (rad, added)
FACES = {
    "rest": dict(brow=(0, 0, 0), tilt=.05, up=.20, low=.02, lip=(0, 0), corner=(0, 0), lower=0, jaw=-.07),
    "snarl": dict(brow=(.018, -.031, .014), tilt=.52, up=.12, low=.30, lip=(.004, 0), corner=(0, 0), lower=0, jaw=0),
    "content": dict(brow=(-.004, .014, 0), tilt=-.20, up=.27, low=.20, lip=(.002, 0), corner=(.012, .026), lower=0, jaw=-.075),
}


def face(r, name, jaw):
    f, S = FACES[name], Y.HEAD_SCALE
    for s, sx in (("L", -1), ("R", 1)):
        r.pos[s + "Brow"] = r.pos[s + "Brow"] + np.array([-sx * f["brow"][0], f["brow"][1], -f["brow"][2]]) * S
        r.rot[s + "Brow"] = rz(sx * f["tilt"])
        r.rot[s + "LidUp"], r.rot[s + "LidLow"] = rx(-f["up"]), rx(f["low"])
        r.pos[s + "Corner"] = r.pos[s + "Corner"] + np.array([sx * f["corner"][0], f["corner"][1], 0]) * S
    r.pos["LipUp"] = r.pos["LipUp"] + np.array([0, f["lip"][0], -f["lip"][1]]) * S
    r.pos["LipLow"] = r.pos["LipLow"] + np.array([0, -f["lower"], 0]) * S
    r.rot["Jaw"] = rx(-(jaw + f["jaw"]))


def fingers(r, side, curl, tips, thumb=0.0):
    s = 1 if side == "L" else -1
    r.rot[side + "Fingers"], r.rot[side + "Tips"], r.rot[side + "Thumb"] = rz(s * curl), rz(s * tips), rz(s * thumb)


def hold(r, side, along, front):
    """turn the hand: its fingers along `along`, its thumb's side toward `front` (up, for a mug)"""
    y = -unit(np.asarray(along, float))
    f = np.asarray(front, float)
    f = unit(f - y * np.dot(f, y))
    r.set_world(side + "Hand", np.stack([np.cross(y, -f), y, -f], 1))


def trunk(r, hips, hr, sr, cr, nr, dr):
    r.pos["Hips"] = np.asarray(hips, float)
    for n, e in (("Hips", hr), ("Spine", sr), ("Chest", cr), ("Neck", nr), ("Head", dr)):
        r.rot[n] = euler(*e)
    r.solve()


def limb(r, s, arm, target, pole):
    r.two_bone(*(s + n for n in (("Arm", "Fore", "Hand") if arm else ("Thigh", "Shin", "Foot"))), target, pole, -1 if arm else 1)


def chase(phase=.12, L=1.0, idle=.6):
    r = Rig()
    ph = phase * 2 * np.pi
    sp = np.sin(ph)
    trunk(r, (0, HIP_H - .2 * L + L * .12 * abs(sp), 0), (-.22 * L, .12 * L * sp, .05 * L * sp), (-.08 * L, -.1 * L * sp, 0),
          (-.04 * L, -.1 * L * sp, 0), (.2 * L + .02, 0, .08 * L * np.sin(ph + 1)), (.1 * L, 0, 0))
    for i, s in enumerate("LR"):
        lat, a = (-.3, .3)[i], ((phase + (0, .5)[i]) % 1) * 2 * np.pi
        limb(r, s, False, (lat, ANKLE + max(0, np.sin(a)) * .5 * L, .85 * L * np.cos(a)), (lat, 0, -2))
        r.set_world(s + "Foot", np.eye(3))
        lat, a, w = (-1, 1)[i], ((phase + (.25, .75)[i]) % 1) * 2 * np.pi, idle * 2.3 + 1.5 * i
        up = HIP_H + .84 - .4 + 2 * (.55 + .45 * L)
        limb(r, s, True, (lat * (.75 + .35 * np.sin(a) * L + .12 * np.sin(w) * (1 - L)), up + .3 * np.cos(a) * L,
                          -.25 - .2 * np.sin(a + 1) * L), (lat * 3, .2, .6))
        fingers(r, s, .35, .55, .1)
    face(r, "snarl", .35 + .25 * L)
    return r.solve()


def stand():
    r = Rig()
    trunk(r, (0, HIP_H - .03, 0), (0, 0, 0), (0, 0, 0), (-.05, 0, 0), (0, 0, 0), (0, 0, 0))
    for s, lat in (("L", -.42), ("R", .42)):
        limb(r, s, False, (lat, ANKLE, .05), (lat, 0, -2))
        r.set_world(s + "Foot", np.eye(3))
        limb(r, s, True, (lat * 2.05, 1.02, -.10), (lat * 2.5, .5, 1.6))
        fingers(r, s, .25, .35)
    face(r, "rest", 0)
    return r.solve()


def eat(jaw=.45):
    r = Rig()
    trunk(r, (0, HIP_H - .1, 0), (-.11, 0, 0), (-.04, 0, 0), (-.02, 0, 0), (.26, 0, 0), (.29, 0, 0))
    for s, lat in (("L", -.42), ("R", .42)):
        limb(r, s, False, (lat, ANKLE, .1), (lat, 0, -2))
        r.set_world(s + "Foot", np.eye(3))
        limb(r, s, True, (lat, 2.75, -1.2), (lat * 4.5, .5, .8))
        fingers(r, s, .6, .8, .4)
    face(r, "snarl", np.clip(.15 + .7 * min(1, jaw * 2), .34, .65))
    st = max(0, jaw * 2 - 1)
    r.scale["Jaw"] = np.array([1 + .4 * st, 1 + 3.2 * st, 1 + .5 * st])
    return r.solve()


def seated(seat=.42, sip=0.0):
    r = Rig()
    trunk(r, (0, seat + .40, 0), (.20, 0, 0), (.06, 0, .02), (-.06, .06, 0), (-.10, 0, 0), (-.05 + .16 * sip, -.12 * (1 - sip), .05 * (1 - sip)))
    for s, lat in (("L", -.40), ("R", .40)):
        limb(r, s, False, (lat * 1.25, ANKLE, -.86 - (.12 if s == "L" else 0)), (lat * 1.6, 2, -1))
        r.set_world(s + "Foot", ry(-.25 * np.sign(lat)))
    limb(r, "R", True, np.array([.46, seat + .86, -.98]) * (1 - sip) + np.array([0.24, seat + 1.3, -0.16]) * sip, (2.2, -1.6, .6))
    hold(r, "R", GRIP + LIFT * sip, (0, 1, 0))
    limb(r, "L", True, (-.52, seat + .42, -.62), (-2.2, .2, 1.0))
    fingers(r, "R", *FIST)
    fingers(r, "L", .35, .45)
    face(r, "content", 0)
    return r.solve()


def leaning(sip=0.0):
    r = Rig()
    trunk(r, (0, HIP_H - .10, -.16), (.14, 0, .03), (.04, 0, -.03), (-.02, .05, 0), (-.10, 0, 0),
          (-.06 + .16 * sip, .22 * (1 - sip), -.05 * (1 - sip)))
    for s, lat, z in (("L", -.30, -.42), ("R", .24, -.10)):
        limb(r, s, False, (lat, ANKLE, z), (lat * 1.4, 0, -2))
        r.set_world(s + "Foot", ry(-.2 * np.sign(lat)))
    limb(r, "R", True, np.array([.54, 1.95, -.80]) * (1 - sip) + np.array([0.24, 2.71, -0.39]) * sip, (2.4, -1.6, .5))
    hold(r, "R", GRIP + LIFT * sip, (0, 1, 0))
    limb(r, "L", True, (-.60, 1.62, -.36), (-2.4, .2, 1.4))
    fingers(r, "R", *FIST)
    fingers(r, "L", .5, .5)
    face(r, "content", 0)
    return r.solve()


def mug(r):
    """where the mug sits in his right hand: its middle and its axis, in Blender's frame"""
    m = r.world["RHand"]
    c = m @ np.array([-MUG[0], MUG[1], MUG[2], 1])
    return TO_BLENDER @ c[:3], TO_BLENDER @ -m[:3, 2]


# round a mug's handle his fingers point at you and his palm in, so the mug is beside his fist, not behind it; a sip tips them up
GRIP, LIFT = np.array([.2, .05, -.98]), np.array([.1, .5, 0])
FIST = (1.05, 1.25, .75)
# its middle, a handle away from the fist, in the hand's frame: toward the palm, down the fingers, toward the thumb
MUG = (.325, -.200, -.045)
POSES = {"chase": chase, "chase2": lambda: chase(.62), "stand": stand, "eat": eat, "eatwide": lambda: eat(.8), "seated": seated,
         "sip": lambda: seated(sip=1.0), "leaning": leaning,
         "roar": lambda: roar(.65), "roar_low": lambda: roar(.34),
         "roar_mid": lambda: roar(.50)}


def roar(jaw):
    """standing with his jaw at a turn, for the checks: the least and the most the open head is shown at"""
    r = stand()
    face(r, "snarl", jaw)
    return r.solve()


def gapes(pose):
    """whether the pose shows the open head"""
    return pose in ("chase", "chase2", "eat", "eatwide", "roar", "roar_low", "roar_mid")


def skin_of(pose, _kept={}):
    if pose not in _kept:
        _kept[pose] = POSES[pose]().skin()
    return _kept[pose]
