"""
The local's bare hands and forearms as signed distances, built round the bones where a pose has them, so a fist is modelled as a
fist and not bent into one; their weights; and the skin of his hands. No bpy here.
"""
import numpy as np

import body_pose as B
import rider_parts as R
import skin
from kit_paint import noise
from sdf import Loft, capsule, ellipsoid, smax, smin, smoothstep

GIRTH = {"Index": (.0098, .0088, .0080, .0070), "Middle": (.0101, .0091, .0082, .0072), "Ring": (.0096, .0086, .0078, .0068),
         "Pinky": (.0084, .0075, .0068, .0060)}
THUMB_GIRTH = (.0150, .0112, .0104, .0084)
# the forearm down its bone: (up from the wrist, off its outer side, back, out, in, front, back)
FOREARM = [(-.012, 0, 0, .0200, .0200, .0275, .0270), (.015, 0, 0, .0195, .0195, .0280, .0275), (.05, 0, 0, .0220, .0220, .0300, .0290),
           (.11, 0, .001, .0300, .0290, .0350, .0340), (.17, 0, .002, .0390, .0360, .0400, .0400), (.22, 0, .002, .0420, .0380, .0410,
               .0420),
           (.27, 0, .002, .0390, .0370, .0390, .0400)]


def _own(pose, side, bone, p):
    return pose.own(bone, p) * ([1, 1, 1] if side == "Left" else [-1, 1, 1])


def hand(pose, side):
    """one hand and its wrist"""
    P = pose.P

    def shape(p):
        q = _own(pose, side, side + "Hand", p)
        d = Loft([(-.062, 0, .000, .0125, .0125, .0385, .0365), (-.045, 0, 0, .0135, .0145, .0390, .0370), (-.020, 0, 0, .0150, .0150,
            .0325, .0315),
                  (.006, 0, 0, .0185, .0185, .0270, .0265), (.030, 0, 0, .0195, .0195, .0280,
                      .0275)], n=2.3, cap=(True, True), round_r=.008)(q)
        for f in B.FINGERS:
            k = np.array(B.KNUCKLE[f])
            d = smin(d, capsule(q, (k[0] * .6, k[1] * .72, -.035), k + [-.0015, 0, .003], .0125, GIRTH[f][0] * 1.13), .008)
        d = smin(d, ellipsoid(q, (-.0115, -.0215, -.040), (.0135, .0170, .0300)), .009)   # the ball of the thumb
        d = smin(d, ellipsoid(q, (-.0095, .0215, -.046), (.0115, .0140, .0330)), .009)
        d = smax(d, -ellipsoid(q, (-.0270, .0020, -.058), (.0120, .0170, .0260)), .008)  # the hollow of the palm
        for f in B.FINGERS:
            g, one = GIRTH[f], np.full(len(p), 1.0)
            for k in range(3):
                one = smin(one, capsule(p, P[f"{side}{f}{k + 1}"], P[f"{side}{f}{k + 2}"], g[k], g[k + 1]), .0015)
                if k:  # the joint's bony width
                    j = _own(pose, side, f"{side}{f}{k + 1}", p)
                    one = smin(one, ellipsoid(j, (.0012, 0, 0), (g[k] * .98, g[k] * 1.09, g[k] * 1.05)), .002)
            d = smin(d, smax(one, -nail(_own(pose, side, f"{side}{f}3", p), B.BONE_LENGTH[f][2], g[3]), .0003), .0042)
        t, g = np.full(len(p), 1.0), THUMB_GIRTH
        for k in range(3):
            t = smin(t, capsule(p, P[f"{side}Thumb{k + 1}"], P[f"{side}Thumb{k + 2}"], g[k], g[k + 1]), .003)
        t = smax(t, -nail(_own(pose, side, side + "Thumb3", p), B.THUMB_LENGTH[2], g[3]), .0003)
        d = smin(d, t, .0075)
        web = capsule(q, (-.004, -.030, -.060), (-.010, -.034, -.050), .006)
        return smin(d, web, .012)
    return shape


def nail(q, length, girth):
    """a groove round the nail on a last bone's back: under 0 in it"""
    x, y, z = q[:, 0], q[:, 1], q[:, 2] + length - girth * .15
    edge = ((np.abs(y) / (girth * .74)) ** 3 + (np.abs(z) / (girth * .86)) ** 3) ** (1 / 3) - 1
    return np.maximum(np.abs(edge) * girth * .8 - .00035, girth * .45 - x)


def on_nail(q, length, girth):
    y, z = q[:, 1], q[:, 2] + length - girth * .15
    return (((np.abs(y) / (girth * .74)) ** 3 + (np.abs(z) / (girth * .86)) ** 3) ** (1 / 3) < 1) & (q[:, 0] > girth * .35)


def arm(pose, side, above=.16):
    """the bare arm from `above` the elbow (m) to the wrist, its hand with it"""
    h = hand(pose, side)
    fore, up = side + "ForeArm", side + "Arm"
    loft = Loft(FOREARM, n=2.1, cap=(True, True), round_r=.012)
    half = pose.P[fore] + (pose.P[up] - pose.P[fore]) * above / .28

    def shape(p):
        q = _own(pose, side, fore, p) + [0, 0, .26]
        d = loft(q)
        d = smin(d, capsule(p, pose.P[fore], half, .0410, .0500), .020)
        d = smin(d, ellipsoid(_own(pose, side, fore, p), (0, .0250, .004), (.0200, .0165, .0260)), .014)  # the point of the elbow
        return smin(d, h(p), .008)
    return shape


def weights(pose, side):
    """on the hand's bones by how near each is, along each finger only its own"""
    chain = [(side + "ForeArm", pose.P[side + "ForeArm"], pose.P[side + "Hand"], .034), (side + "Arm", pose.P[side + "Arm"],
        pose.P[side + "ForeArm"], .046)]
    fingers = {f: [(f"{side}{f}{k}", pose.P[f"{side}{f}{k}"], pose.P[f"{side}{f}{k + 1}"],
        (GIRTH.get(f) or THUMB_GIRTH)[k - 1]) for k in (1, 2, 3)]
               for f in ("Thumb",) + B.FINGERS}

    def w(p):
        out = np.zeros((len(p), len(B.NAMES)))
        q = _own(pose, side, side + "Hand", p)
        d = {n: capsule(p, a, b, r) for n, a, b, r in chain}
        palm = np.min([capsule(q, (0, B.KNUCKLE[f][1] * .6, -.01), np.array(B.KNUCKLE[f]) + [0, 0, .006], .0125) for f in B.FINGERS], 0)
        near = np.stack([np.min([capsule(p, a, b, r) for _, a, b, r in fingers[f]], 0) for f in fingers], 1)
        who, list_ = near.argmin(1), list(fingers)
        finger = smoothstep(-.005, .005, palm - near.min(1))
        for i, f in enumerate(list_):
            mine = (who == i) * finger
            v = np.stack([np.exp(-np.maximum(capsule(p, a, b, r) + .004, 0) / .0022) for _, a, b, r in fingers[f]], 1)
            v /= np.maximum(v.sum(1, keepdims=True), 1e-9)
            for k, (n, *_r) in enumerate(fingers[f]):
                out[:, B.AT[n]] += mine * v[:, k]
        wrist = smoothstep(.022, -.016, q[:, 2])
        elbow = smoothstep(.006, -.006, d[side + "ForeArm"] - d[side + "Arm"])
        out[:, B.AT[side + "Hand"]] = (1 - finger) * wrist
        rest = (1 - finger) * (1 - wrist)
        out[:, B.AT[side + "ForeArm"]], out[:, B.AT[side + "Arm"]] = rest * elbow, rest * (1 - elbow)
        return out
    return w


def paint(pose, side):
    """(linear colour, smoothness, relief) at points of a hand or an arm in the pose"""
    def f(p):
        n = len(p)
        c = np.tile(skin.BASE * [1.0, .97, .95], (n, 1))
        q = _own(pose, side, side + "Hand", p)
        c *= (1 + .05 * noise(q, .012, 11) + .04 * noise(q, .0035, 12))[:, None]
        relief = .00009 * noise(q, .0010, 13)
        arm_ = q[:, 2] > .02
        vein = np.exp(-((q[:, 1] - .010 * np.sin(q[:, 2] * 45) - .004) / .0016) ** 2) * (q[:, 0] > .006) * (q[:,
            2] > -.075) * smoothstep(.10, .0, q[:, 2])
        relief += .00035 * vein
        c = skin.mix(c, c * [.90, .97, 1.02], .5 * vein)
        for f_ in ("Thumb",) + B.FINGERS:
            length, g = (B.THUMB_LENGTH, THUMB_GIRTH) if f_ == "Thumb" else (B.BONE_LENGTH[f_], GIRTH[f_])
            for k in (1, 2, 3):
                at = pose.P[f"{side}{f_}{k}"]
                near = np.exp(-(np.linalg.norm(p - at, axis=1) / (g[k - 1] * 1.25)) ** 2)
                c = skin.mix(c, skin.RED, .42 * near)
                j = _own(pose, side, f"{side}{f_}{k}", p)
                if k > 1:
                    relief -= .00030 * near * (j[:, 0] > 0) * np.cos(j[:, 2] / .0016) ** 8
            j = _own(pose, side, f"{side}{f_}3", p)
            tip = np.linalg.norm(p - pose.P[f"{side}{f_}4"], axis=1) < .018
            on = on_nail(j, length[2], g[3]) & tip
            c[on] = np.array([.62, .38, .30]) * (1 + .03 * noise(p[on], .004, 2))[:, None]
            relief[on] += .00015
        hairs = arm_ * (q[:, 0] > -.01) * np.clip(noise(q * [1, 1, .25], .0011, 15) - .45, 0, 1)
        c = skin.mix(c, np.array([.20, .11, .07]), .55 * hairs)
        return np.clip(c, 0, 1), np.full(n, .38) + .04 * noise(q, .004, 14), relief
    return f
