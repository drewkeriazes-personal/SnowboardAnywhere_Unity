"""
The rider's skeleton, the material slots, and the skin weights, wind sway mask and cloth chain share every piece of the
kit is built from (no bpy here). The pieces themselves are kit_pieces.py's.

Frame: Blender's, metres, the rider facing -y, x to the rider's left, z up, the body origin between the feet where
RiderRig's `body` transform is. The game's bind pose (RiderRig.Offset, Unity x right, y up, z forward) maps to it as
blender = (-unity.x, -unity.z, unity.y); RiderRig's three.js-frame constants map as blender = (-x, z, y).
"""
import numpy as np

from sdf import smoothstep

BONES = ["Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftArm", "LeftForeArm", "LeftHand", "RightArm",
         "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
         "LeftShoulder", "RightShoulder"]
PARENT = [None, 0, 1, 2, 3, 4, 18, 6, 7, 19, 9, 10, 0, 12, 13, 0, 15, 16, 3, 3]
ORDER = [0, 1, 2, 3, 18, 19, *range(4, 18)]  # each bone after its parent
# RiderRig.Offset in Unity's frame (x right, y up, z forward)
OFFSET_UNITY = [(0, 1.0, 0), (0, 0.1, 0), (0, 0.13, 0), (0, 0.13, 0), (0, 0.17, 0), (0, 0.08, 0),
                (-0.16, 0.015, -0.03), (0, -0.28, 0), (0, -0.26, 0), (0.16, 0.015, -0.03), (0, -0.28, 0), (0, -0.26, 0),
                (-0.1, -0.07, 0), (0, -0.44, 0), (0, -0.42, 0), (0.1, -0.07, 0), (0, -0.44, 0), (0, -0.42, 0),
                (-0.03, 0.115, 0.03), (0.03, 0.115, 0.03)]
ANKLE_H = 0.1  # RiderRig.ANKLE_H: the ankle above the boot sole


def unity_to_blender(v):
    return np.array([-v[0], -v[2], v[1]], dtype=float)


def joint_positions():
    """each bone's head in the bind pose (Blender frame), from RiderRig's offsets"""
    pos = np.zeros((len(BONES), 3))
    for i in ORDER:
        pos[i] = unity_to_blender(OFFSET_UNITY[i]) + (pos[PARENT[i]] if PARENT[i] is not None else 0)
    return pos


J = joint_positions()
SOLE_Z = J[14][2] - ANKLE_H  # -0.03: the boot sole under the body origin
B = {n: i for i, n in enumerate(BONES)}


# ---------------------------------------------------------------- weights

def chain(z, bones, bounds, widths):
    """
    Weights down a chain of bones hanging along z (the bind pose has every limb and the spine straight): bone k gives
    way to bone k+1 at height bounds[k], blended over widths[k]. Returns {bone: weights}, summing to 1.
    """
    cum = [smoothstep(-0.5, 0.5, (b - z) / w) for b, w in zip(bounds, widths)]
    out = {bones[0]: 1 - cum[0]}
    for k in range(1, len(bones) - 1):
        out[bones[k]] = cum[k - 1] - cum[k]
    out[bones[-1]] = cum[-1]
    return out


def to_matrix(n, *parts):
    """(share, {bone: weights}) pairs into an (n, bones) matrix"""
    w = np.zeros((n, len(BONES)))
    for share, d in parts:
        for bone, v in d.items():
            w[:, B[bone]] += share * v
    return w


def side_chain(p, left_bones, right_bones, bounds, widths, blend=0.03):
    """a chain for each side, blended across x = 0 over `blend` (m, a number or one per vertex)"""
    b = np.maximum(blend, 1e-4)
    lat = smoothstep(-b, b, p[:, 0])
    return to_matrix(len(p), (lat, chain(p[:, 2], left_bones, bounds, widths)),
                     (1 - lat, chain(p[:, 2], right_bones, bounds, widths)))


def rigid(bone):
    return lambda p: to_matrix(len(p), (1.0, {bone: np.ones(len(p))}))


def w_head_skin(p):
    return to_matrix(len(p), (1.0, chain(p[:, 2], ["Head", "Neck", "Spine2"], [1.60, 1.52], [0.06, 0.06])))


SPINE = (["Neck", "Spine2", "Spine1", "Spine", "Hips"], [1.55, 1.36, 1.23, 1.08], [0.08, 0.12, 0.12, 0.12])


def w_gloves(p):
    return side_chain(p, ["LeftForeArm", "LeftHand"], ["RightForeArm", "RightHand"], [0.97], [0.05])


def groin(p):
    """the height of the fold between the trunk and a thigh, through the hip joint: high in front, low behind under the seat"""
    return 0.865 - 0.42 * np.clip(p[:, 1], -0.11, 0.14)


ANKLE_FROM, ANKLE_OVER = 0.15, 0.12  # where a shin gives way to its foot, for a boot and the pants over it alike


def w_pants(p):
    """
    the volume on the thigh and shin with a wide, soft falloff over the hip and the knee, the hem on the foot, the crotch on the
    hips; behind it one cloth lies over both sides of the seat. Below the crotch each leg is its own side: a blend across x = 0
    there would hang the inside of one leg on the other.
    """
    z, behind = p[:, 2], smoothstep(0, 0.06, p[:, 1])
    w = side_chain(p, ["Hips", "LeftUpLeg", "LeftLeg", "LeftFoot"], ["Hips", "RightUpLeg", "RightLeg", "RightFoot"],
                   [groin(p), 0.49, ANKLE_FROM], [0.20 + 0.25 * smoothstep(0, 0.10, p[:, 1]), 0.26, ANKLE_OVER],
                   blend=0.03 * smoothstep(0.74, 0.82, z) + 0.05 * behind * smoothstep(0.78, 0.88, z))
    c = (0.80 - 0.15 * behind) * (1 - smoothstep(0.0, 0.11, np.abs(p[:, 0]))) * smoothstep(0.71 - 0.15 * behind, 0.84 + 0.04 * behind, z)
    hips = to_matrix(len(p), (1.0, {"Hips": np.ones(len(p))}))
    return (1 - c)[:, None] * w + c[:, None] * hips


def w_boots(p):
    return side_chain(p, ["LeftLeg", "LeftFoot"], ["RightLeg", "RightFoot"], [ANKLE_FROM], [ANKLE_OVER])


def limit(w, k=4, floor=0.01):
    """keep each vertex's k largest weights (k a number or one per vertex), drop those under `floor`, normalise"""
    w = w.copy()
    order = np.sort(w, axis=1)[:, ::-1]
    kk = np.broadcast_to(np.asarray(k), (len(w),))
    cut = order[np.arange(len(w)), np.minimum(kk, w.shape[1]) - 1][:, None]
    w[w < cut] = 0
    w[w < floor] = 0
    return w / np.maximum(w.sum(axis=1, keepdims=True), 1e-9)


# ---------------------------------------------------------------- sway mask (vertex colour R)

def sway_none(p):
    return np.zeros(len(p))


def sway_pants(p):
    """free down the leg; the stack over the boot moves a little less"""
    return smoothstep(0.66, 0.26, p[:, 2]) * (1 - 0.3 * smoothstep(0.16, 0.09, p[:, 2]))


# ---------------------------------------------------------------- cloth chains (exported as UV "Cloth" and colour B)
# RiderRigCloth.cs hangs the free cloth on code-driven spring chains: the hem on four quadrant chains from the ring at
# the hips (Hips + 0.04) down, each cuff on one chain down the shin from 9 cm under the knee, the hood on one down the
# back of the neck. Each vertex here carries its share of weight for the chain (0 where the cloth is attached, rising
# to the game's share at the free edge: HemShare 0.6, CuffShare 0.5, the hood's 0.3 (f + f^2) = 0.6) and how far along
# the chain it is (0 at the pivot, 1 at the free edge), so the Unity step gives it to the chain's segments.
CLOTH_GROUPS = ["HemFront", "HemBack", "HemLeft", "HemRight", "CuffLeft", "CuffRight", "Hood"]
HEM_PIVOT_Z = J[0][2] + 0.04
CUFF_PIVOT_Z = J[B["LeftLeg"]][2] - 0.09
CUFF_FREE_Z = 0.17  # the cuff swings most over the boot's top and least at the hem, close inside the binding
HOOD_PIVOT_Z, HOOD_FREE_Z = 1.60, 1.38
THIGH_HEM_SHARE = 0.06  # in front and at the sides the hem lies on the thighs and goes with them
HEM_SHARE, CUFF_SHARE, HEM_OF_CUFF_SHARE, HOOD_SHARE = 0.6, 0.62, 0.18, 0.6


def no_cloth(p):
    return {}, np.zeros(len(p))


def cloth_pants(p):
    x, z = p[:, 0], p[:, 2]
    along = np.clip((CUFF_PIVOT_Z - z) / (CUFF_PIVOT_Z - CUFF_FREE_Z), 0, 1)
    share = HEM_OF_CUFF_SHARE * along + (CUFF_SHARE - HEM_OF_CUFF_SHARE) * smoothstep(0, 0.40, along) * smoothstep(0.25, 0.31, z)
    return {"CuffLeft": share * (x > 0), "CuffRight": share * (x <= 0)}, along


# ---------------------------------------------------------------- slots

VARIANTS = {  # variant: the default piece it replaces
    "Rider_Beanie": "Rider_Helmet", "Rider_Mitts": "Rider_Gloves", "Rider_Balaclava": "Rider_Skin", "Rider_Rainbow": "Rider_Skin"}
SLOTS = ["Jacket", "Pants", "Helmet", "Gloves", "Boots", "Skin", "Goggles"]
COLOURS = {  # RiderRig.DefaultMaterials; an outfit sets the first four
    "Jacket": 0xef4444, "Pants": 0x1f2937, "Helmet": 0x111111, "Gloves": 0x111111, "Boots": 0x22262e, "Skin": 0xd9b08c,
    "Goggles": 0xff8a00,
}
