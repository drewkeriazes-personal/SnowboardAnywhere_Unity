"""The yeti's skeleton in the pose he is modelled in, and the skin weights of each part.

Blender's frame: metres, x to his left, -y to his front, z up. The 18 body bones and their offsets are MonsterView's
(unity/Assets/Game/Monster/MonsterView.cs), so his size, reach and stride are the game's. The arms are modelled lifted
ARMS_OUT from hanging: between the eat's low hands and the chase's raised ones, so neither tears the shoulder. The game
rebinds every bone by name (YetiModel.cs), so only the joints' places matter here.
"""
import numpy as np

from sdf import smoothstep

ARMS_OUT = np.radians(75)
_DOWN = np.array([np.sin(ARMS_OUT), 0, -np.cos(ARMS_OUT)])  # along the left arm, from the shoulder
SHOULDER = np.array([0.46, 0, 2.76])
ELBOW = SHOULDER + 0.98 * _DOWN
WRIST = ELBOW + 0.92 * _DOWN
HIP, KNEE, ANKLE = np.array([0.26, 0, 1.82]), np.array([0.26, 0, 0.90]), np.array([0.26, 0, 0.04])
EYE = np.array([0.098, -0.281, 3.200])
SOLE = 0.12  # the sole under the ankle
# the head and hands are drawn at life size in yeti_shape.py and grown about joints that must not move
HEAD_SCALE, HAND_SCALE = 1.15, 1.22
JAW = np.array([0, -0.16, 3.00])


def head_out(p):
    return JAW + (np.asarray(p) - JAW) * HEAD_SCALE


def arm_frame():
    """the hanging left arm's axes (his left, back, up) turned out with it, as columns"""
    c, s = np.cos(ARMS_OUT), np.sin(ARMS_OUT)
    return np.array([[c, 0, -s], [0, 1, 0], [s, 0, c]])


def on_arm(p, at):
    """points given in the hanging arm's frame at a joint, in the model"""
    return np.asarray(at) + np.asarray(p, dtype=float) @ arm_frame().T


def _sided():
    left = {
        "Shoulder": ("Chest", SHOULDER), "Arm": ("Chest", SHOULDER), "Fore": ("Arm", ELBOW), "Hand": ("Fore", WRIST),
        "Fingers": ("Hand", on_arm(HAND_SCALE * np.array((-0.01, 0, -0.235)), WRIST)), "Tips": ("Fingers", on_arm(HAND_SCALE * np.array((-0.03, 0, -0.335)), WRIST)),
        "Thumb": ("Hand", on_arm(HAND_SCALE * np.array((-0.01, -0.09, -0.09)), WRIST)),
        "Thigh": ("Hips", HIP), "Shin": ("Thigh", KNEE), "Foot": ("Shin", ANKLE), "Toes": ("Foot", ANKLE + (0, -0.27, -0.06)),
        "Brow": ("Head", head_out((0.085, -0.33, 3.29))), "LidUp": ("Head", head_out(EYE)), "LidLow": ("Head", head_out(EYE)),
        "Eye": ("Head", head_out(EYE)), "Corner": ("Head", head_out((0.13, -0.34, 2.985))),
    }
    out = {}
    for side, sx in (("L", 1), ("R", -1)):
        for name, (parent, at) in left.items():
            out[side + name] = (side + parent if parent in left else parent, at * np.array([sx, 1, 1]))
    return out


BONES = {  # name: (parent, joint)
    "Hips": (None, np.array([0, 0, 1.92])), "Spine": ("Hips", np.array([0, 0, 2.22])), "Chest": ("Spine", np.array([0, 0, 2.56])),
    "Neck": ("Chest", np.array([0, 0, 2.86])), "Head": ("Neck", np.array([0, 0, 3.04])), "Jaw": ("Head", JAW),
    "LipUp": ("Head", head_out((0, -0.45, 3.02))), "LipLow": ("Jaw", head_out((0, -0.43, 2.95))),
    **_sided(),
}
NAMES = list(BONES)
INDEX = {n: i for i, n in enumerate(NAMES)}
# which part of him a hair hangs on, for its lag in the game (YetiFur.hlsl)
REGION = {"body": 0, "head": 1, "LArm": 2, "RArm": 3, "LLeg": 4, "RLeg": 5}


def _blend(n, table):
    """weights (n, bones) from {bone: (n,) share}, the four largest kept and normalised"""
    w = np.zeros((n, len(NAMES)))
    for name, v in table.items():
        w[:, INDEX[name]] += v
    drop = np.argsort(w, axis=1)[:, :-4]
    np.put_along_axis(w, drop, 0, axis=1)
    return w / np.maximum(w.sum(axis=1, keepdims=True), 1e-9)


def along_arm(p):
    """metres along the arm on its side from the shoulder"""
    return (np.column_stack([np.abs(p[:, 0]), p[:, 1:]]) - SHOULDER) @ _DOWN


def arm_share(p):
    s = along_arm(p)
    return smoothstep(-0.16, 0.10, s) * smoothstep(2.30, 2.50, p[:, 2] + 0.9 * np.maximum(np.abs(p[:, 0]) - 0.7, 0))


def leg_share(p):
    return smoothstep(1.98, 1.62, p[:, 2]) * smoothstep(0.0, 0.10, np.abs(p[:, 0])) * (1 - arm_share(p))


def body_weights(p):
    x, z = p[:, 0], p[:, 2]
    a, b, c = smoothstep(1.90, 2.26, z), smoothstep(2.28, 2.66, z), smoothstep(2.82, 3.05, z)
    trunk = {"Hips": 1 - a, "Spine": a * (1 - b), "Chest": b * (1 - c), "Neck": c}
    s, arm, legs = along_arm(p), arm_share(p), leg_share(p)
    out = {k: v * (1 - arm) * (1 - legs) for k, v in trunk.items()}
    up = smoothstep(0.02, 0.40, s)  # the shoulder's helper bone takes half the turn (YetiFace.cs)
    fore, hand = smoothstep(0.86, 1.10, s), smoothstep(1.80, 1.94, s)
    shin, foot = smoothstep(1.04, 0.76, z), smoothstep(0.16, 0.02, z)
    for side, on in (("L", x >= 0), ("R", x < 0)):
        ar, lg = arm * on, legs * on
        out[side + "Shoulder"] = ar * (1 - up)
        out[side + "Arm"] = ar * up * (1 - fore)
        out[side + "Fore"] = ar * fore * (1 - hand)
        out[side + "Hand"] = ar * hand
        out[side + "Thigh"] = lg * (1 - shin)
        out[side + "Shin"] = lg * shin * (1 - foot)
        out[side + "Foot"] = lg * foot
    return _blend(len(p), out)


def mouth_z(x):
    """the line the lips meet on, seen from the front: turned down a little at the corners"""
    return 2.992 - 1.1 * x * x


def head_weights(p):
    x, y, z = p.T
    ax = np.abs(x)
    neck = smoothstep(2.90, 2.76, z) * smoothstep(-0.20, 0.0, y)
    # the jaw: under the mouth's line in front of the hinge, its edge soft over the cheeks and sharp at the lips
    lip = smoothstep(0.19, 0.14, ax) * smoothstep(-0.20, -0.28, y)
    soft = 0.055 * (1 - lip) + 0.002
    line = np.where(y < -0.16, mouth_z(np.minimum(ax, 0.17)), 2.965 - 0.5 * (y + 0.16))
    jaw = smoothstep(soft, -soft, z - line) * smoothstep(0.12, -0.12, y) * (1 - neck)

    return face_weights(p, p, neck, jaw, .8)


def face_weights(p, in_jaw, neck, jaw, corners):
    """the head's weights with the face's small bones given their share; `in_jaw` is p where the shut jaw has it"""
    x = p[:, 0]

    def near(c, r, at=p):
        return np.exp(-(((np.abs(at) * [1, 0, 0] + at * [0, 1, 1] - np.asarray(c)) / r) ** 2).sum(axis=1))

    head = (1 - neck) * (1 - jaw)
    left = smoothstep(-0.03, 0.03, x)
    brow = head * np.minimum(1, 1.15 * near((0.09, -0.34, 3.292), (0.095, 0.11, 0.045)))
    corner = near((0.150, -0.33, 2.975), (0.045, 0.08, 0.045)) * corners
    lipup = near((0, -0.46, 3.022), (0.085, 0.09, 0.034)) * 0.9 * head
    liplow = near((0, -0.44, 2.945), (0.09, 0.09, 0.034), in_jaw) * 0.9 * jaw
    return _blend(len(p), {
        "Neck": neck, "LBrow": brow * left, "RBrow": brow * (1 - left), "LCorner": corner * left, "RCorner": corner * (1 - left),
        "LipUp": lipup, "LipLow": liplow, "Jaw": np.maximum(jaw * (1 - corner) - liplow, 0),
        "Head": np.maximum(head * (1 - corner) - brow - lipup, 0),
    })


def hand_weights(q):
    """q in the hanging left hand's frame at the wrist"""
    y, z = q[:, 1], q[:, 2]
    thumb = smoothstep(-0.095, -0.135, y + 0.25 * (z + 0.09)) * smoothstep(-0.31, -0.27, z)
    f, t = smoothstep(-0.215, -0.255, z) * (1 - thumb), smoothstep(-0.318, -0.352, z)
    return _blend(len(q), {"LThumb": thumb, "LFingers": f * (1 - t), "LTips": f * t, "LHand": 1 - thumb - f})


def foot_weights(q):
    t = smoothstep(-0.24, -0.31, q[:, 1])
    return _blend(len(q), {"LToes": t, "LFoot": 1 - t})


def rigid(n, bone):
    return _blend(n, {bone: np.ones(n)})


def swap_sides(w):
    """the same weights with the left and right bones exchanged"""
    twin = lambda n: ("R" if n[0] == "L" else "L") + n[1:]
    return w[:, [INDEX.get(twin(n), i) if n[0] in "LR" else i for i, n in enumerate(NAMES)]]
