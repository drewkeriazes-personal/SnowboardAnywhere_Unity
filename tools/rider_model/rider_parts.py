"""
The rider's skeleton, each garment part's skin weights, wind sway mask and cloth chain share, and the parts table the
build reads (no bpy here). The shapes are in garments.py.

Frame: Blender's, metres, the rider facing -y, x to the rider's left, z up, the body origin between the feet where
RiderRig's `body` transform is. The game's bind pose (RiderRig.Offset, Unity x right, y up, z forward) maps to it as
blender = (-unity.x, -unity.z, unity.y); RiderRig's three.js-frame constants map as blender = (-x, z, y).
"""
import numpy as np

import garments as G
from sdf import Loft, capsule, ellipsoid, smoothstep

BONES = ["Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftArm", "LeftForeArm", "LeftHand", "RightArm",
         "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot"]
PARENT = [None, 0, 1, 2, 3, 4, 3, 6, 7, 3, 9, 10, 0, 12, 13, 0, 15, 16]
# RiderRig.Offset in Unity's frame (x right, y up, z forward)
OFFSET_UNITY = [(0, 1.0, 0), (0, 0.1, 0), (0, 0.13, 0), (0, 0.13, 0), (0, 0.17, 0), (0, 0.08, 0),
                (-0.19, 0.13, 0), (0, -0.28, 0), (0, -0.26, 0), (0.19, 0.13, 0), (0, -0.28, 0), (0, -0.26, 0),
                (-0.1, -0.07, 0), (0, -0.44, 0), (0, -0.42, 0), (0.1, -0.07, 0), (0, -0.44, 0), (0, -0.42, 0)]
ANKLE_H = 0.1  # RiderRig.ANKLE_H: the ankle above the boot sole


def unity_to_blender(v):
    return np.array([-v[0], -v[2], v[1]], dtype=float)


def joint_positions():
    """each bone's head in the bind pose (Blender frame), from RiderRig's offsets"""
    pos = []
    for i, off in enumerate(OFFSET_UNITY):
        base = pos[PARENT[i]] if PARENT[i] is not None else np.zeros(3)
        pos.append(base + unity_to_blender(off))
    return np.array(pos)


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
    """(share, {bone: weights}) pairs into an (n, 18) matrix"""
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


def w_jacket(p):
    """
    the spine down the torso; the dropped shoulders lean on the arms so they follow a raised arm; the hem's front
    quarters lean a little on their own side's thigh so a bent leg lifts the hem instead of poking through it (the hips
    and one thigh: two bones, leaving two for the hem's cloth chains)
    """
    n, x, y, z = len(p), p[:, 0], p[:, 1], p[:, 2]
    w = to_matrix(n, (1.0, chain(z, *SPINE)))
    s = shoulder_share(p)
    lat = smoothstep(-0.05, 0.05, x)
    arm = to_matrix(n, (lat, {"LeftArm": np.ones(n)}), (1 - lat, {"RightArm": np.ones(n)}))
    w = (1 - s)[:, None] * w + s[:, None] * arm
    t = 0.5 * smoothstep(1.0, 0.86, z) * smoothstep(0.06, -0.10, y) * smoothstep(0.0, 0.06, np.abs(x))
    leg = to_matrix(n, ((x > 0) * 1.0, {"LeftUpLeg": np.ones(n)}), ((x <= 0) * 1.0, {"RightUpLeg": np.ones(n)}))
    w = (1 - t)[:, None] * w + t[:, None] * leg
    # the back of the hem leans on the lower back, so a forward bend lifts it off the waistband as in the references
    b = 0.35 * smoothstep(1.0, 0.86, z) * smoothstep(0.06, 0.14, y)
    back = to_matrix(n, (1.0, {"Spine": np.ones(n)}))
    return (1 - b)[:, None] * w + b[:, None] * back


def shoulder_share(p):
    """
    the upper arm's share of the jacket round the shoulder (there is no clavicle bone): the deltoid cap mostly on the
    arm, the side panel under the armpit partly, fading toward the chest, the back and down the side, so a raised arm
    takes the shoulder line with it instead of rising out of the corner of a box
    """
    return 0.85 * smoothstep(0.09, 0.22, np.abs(p[:, 0])) * smoothstep(1.12, 1.42, p[:, 2])


def w_sleeves(p):
    """the arm's chain, the sleeve's top blended onto Spine2 exactly as the jacket's body is where the two meet"""
    n = len(p)
    arm = side_chain(p, ["LeftArm", "LeftForeArm", "LeftHand"], ["RightArm", "RightForeArm", "RightHand"],
                     [1.21, 0.93], [0.12, 0.08])
    s = np.maximum(shoulder_share(p), smoothstep(1.42, 1.30, p[:, 2]))
    return (1 - s)[:, None] * to_matrix(n, (1.0, {"Spine2": np.ones(n)})) + s[:, None] * arm


def w_gloves(p):
    return side_chain(p, ["LeftForeArm", "LeftHand"], ["RightForeArm", "RightHand"], [0.97], [0.05])


def w_pants(p):
    """
    the volume on the thigh and shin with a wide, soft falloff over the hip and the knee, the stacked hem on the foot,
    the crotch on the hips. Below the crotch each leg is its own side: a blend across x = 0 there would hang the inside
    of one leg on the other.
    """
    z = p[:, 2]
    w = side_chain(p, ["Hips", "LeftUpLeg", "LeftLeg", "LeftFoot"], ["Hips", "RightUpLeg", "RightLeg", "RightFoot"],
                   [0.81, 0.49, 0.11], [0.22, 0.22, 0.10], blend=0.03 * smoothstep(0.70, 0.80, z))
    c = 0.5 * (1 - smoothstep(0.0, 0.07, np.abs(p[:, 0]))) * smoothstep(0.72, 0.82, z)
    hips = to_matrix(len(p), (1.0, {"Hips": np.ones(len(p))}))
    return (1 - c)[:, None] * w + c[:, None] * hips


def w_boots(p):
    return side_chain(p, ["LeftLeg", "LeftFoot"], ["RightLeg", "RightFoot"], [0.16], [0.10])


def w_body(p):
    """the reference body under the clothes: by nearest bone segment, blended over a few cm (inverse distance)"""
    heads = J
    tails = J.copy()
    for i, par in enumerate(PARENT):
        if par is not None:
            tails[par] = J[i] if BONES[i] not in ("LeftArm", "RightArm", "LeftUpLeg", "RightUpLeg") else tails[par]
    tails[B["Head"]] = J[B["Head"]] + (0, 0, 0.2)
    tails[B["Spine2"]] = J[B["Neck"]]
    tails[B["Hips"]] = J[B["Spine"]]
    for hand in ("LeftHand", "RightHand"):
        tails[B[hand]] = J[B[hand]] + (0, 0, -0.12)
    for foot in ("LeftFoot", "RightFoot"):
        tails[B[foot]] = J[B[foot]] + (0, -0.18, -0.07)
    d = np.stack([capsule(p, heads[i], tails[i], 0.0) for i in range(len(BONES))], axis=1)
    w = 1.0 / np.maximum(d, 0.01) ** 6
    return w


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


def sway_jacket(p):
    hood = smoothstep(0.08, 0.12, p[:, 1]) * smoothstep(1.40, 1.46, p[:, 2]) * (1 - smoothstep(1.60, 1.66, p[:, 2]))
    return np.maximum(smoothstep(1.06, G.JACKET_HEM, p[:, 2]), 0.35 * hood)


def sway_sleeves(p):
    return smoothstep(1.12, 0.88, p[:, 2])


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
CUFF_FREE_Z = 0.17
HOOD_PIVOT_Z, HOOD_FREE_Z = 1.60, 1.38
HEM_SHARE, CUFF_SHARE, HOOD_SHARE = 0.6, 0.5, 0.6


def no_cloth(p):
    return {}, np.zeros(len(p))


def cloth_jacket(p):
    """the hem's four quadrant chains (each vertex split between its two nearest by cos^2 and sin^2, as RigMesh.Flap
    does) and the hood"""
    x, y, z = p[:, 0], p[:, 1] - 0.005, p[:, 2]
    along = np.clip((HEM_PIVOT_Z - z) / (HEM_PIVOT_Z - G.JACKET_HEM), 0, 1)
    share = HEM_SHARE * along
    r2 = np.maximum(x * x + y * y, 1e-9)
    groups = {"HemLeft": share * (x > 0) * x * x / r2, "HemRight": share * (x < 0) * x * x / r2,
              "HemFront": share * (y < 0) * y * y / r2, "HemBack": share * (y > 0) * y * y / r2}
    # the hood lies between the shoulder blades: 14 cm either side, so the shoulder line's back, which runs out under the
    # hood's sides, sways with the sleeve beside it and not on the hood's chain
    hood = (ellipsoid(p, (0, 0.142, 1.47), (0.14, 0.08, 0.15)) < 0) & (p[:, 1] > 0.09)
    hood_along = np.clip((HOOD_PIVOT_Z - z) / (HOOD_PIVOT_Z - HOOD_FREE_Z), 0, 1) * hood
    groups["Hood"] = HOOD_SHARE * hood_along
    return groups, np.maximum(along, hood_along)


def cloth_pants(p):
    x, z = p[:, 0], p[:, 2]
    along = np.clip((CUFF_PIVOT_Z - z) / (CUFF_PIVOT_Z - CUFF_FREE_Z), 0, 1)
    share = CUFF_SHARE * along
    return {"CuffLeft": share * (x > 0), "CuffRight": share * (x <= 0)}, along


# ---------------------------------------------------------------- parts

# name: (shape, box lo, box hi, cell, triangles after decimation, object, material slot, weights, sway, cloth)
PARTS = {
    "head_skin": (G.head_skin, (-0.1, -0.14, 1.45), (0.1, 0.12, 1.85), 0.0026, 950,
                  "Rider_Skin", "Skin", w_head_skin, sway_none, no_cloth),
    "helmet": (G.helmet, (-0.13, -0.15, 1.6), (0.13, 0.16, 1.88), 0.003, 800,
                  "Rider_Helmet", "Helmet", rigid("Head"), sway_none, no_cloth),
    "goggle_strap": (G.goggle_strap, (-0.13, -0.03, 1.68), (0.13, 0.16, 1.82), 0.003, 170,
                  "Rider_Helmet", "Helmet", rigid("Head"), sway_none, no_cloth),
    "goggle_frame": (G.goggle_frame, (-0.14, -0.14, 1.66), (0.14, 0.06, 1.8), 0.0022, 520,
                  "Rider_Goggles", "Jacket", rigid("Head"), sway_none, no_cloth),
    "goggle_lens": (G.goggle_lens, (-0.14, -0.15, 1.67), (0.14, 0.04, 1.79), 0.0022, 280,
                  "Rider_Goggles", "Goggles", rigid("Head"), sway_none, no_cloth),
    "jacket": (G.jacket, (-0.3, -0.2, 0.85), (0.3, 0.26, 1.73), 0.0045, 3500,
                  "Rider_Jacket", "Jacket", w_jacket, sway_jacket, cloth_jacket),
    "sleeves": (G.sleeves, (-0.3, -0.11, 0.84), (0.3, 0.11, 1.53), 0.0045, 1400,
                  "Rider_Jacket", "Jacket", w_sleeves, sway_sleeves, no_cloth),
    "gloves": (G.gloves, (-0.26, -0.1, 0.8), (0.26, 0.08, 1.03), 0.0028, 760,
                  "Rider_Gloves", "Gloves", w_gloves, sway_none, no_cloth),
    "pants": (G.pants, (-0.27, -0.17, 0.05), (0.27, 0.18, 1.13), 0.0045, 4700,
                  "Rider_Pants", "Pants", w_pants, sway_pants, cloth_pants),
    "waistband": (G.waistband, (-0.25, -0.18, 0.86), (0.25, 0.19, 0.93), 0.003, 260,
                  "Rider_Pants", "Pants", w_pants, sway_none, no_cloth),
    "boots": (G.boots, (-0.18, -0.24, -0.04), (0.18, 0.12, 0.3), 0.004, 900,
                  "Rider_Boots", "Boots", w_boots, sway_none, no_cloth),
    # variants, each its own mesh on the same bones, swapped for the default piece by the look (RiderLook)
    "beanie": (G.beanie, (-0.12, -0.13, 1.6), (0.12, 0.14, 1.9), 0.0034, 560,
                  "Rider_Beanie", "Helmet", rigid("Head"), sway_none, no_cloth),
    "mitts": (G.mitts, (-0.26, -0.1, 0.8), (0.26, 0.08, 1.03), 0.0028, 560,
                  "Rider_Mitts", "Gloves", w_gloves, sway_none, no_cloth),
}
VARIANTS = {"Rider_Beanie": "Rider_Helmet", "Rider_Mitts": "Rider_Gloves"}  # variant: the default piece it replaces
DARKEN = {"waistband": 0.45}  # the occlusion channel darkens the waistband whatever colour an outfit gives the pants
# Accents (a game-art contrast on the main colours): faces of a piece that take the Gloves slot, so an outfit's gloves
# colour paints them and every preset still works; tested on each face's centre in the bind pose
ACCENT_SLOT = "Gloves"
ACCENTS = {
    "pants": lambda c: (G.knee_panel(c) < 0.004) & (np.abs(c[:, 0]) > 0.03),
    "jacket": lambda c: ((np.abs(c[:, 0]) < G.PLACKET_HALF + 0.002) & (c[:, 1] < -0.1) & (c[:, 2] < 1.6)) |
                        (capsule(c, *G.HOOD_RIM) < 0.008),
}
SLOTS = ["Jacket", "Pants", "Helmet", "Gloves", "Boots", "Skin", "Goggles"]
COLOURS = {  # Drew's default (references 6 to 8 and the video): off-white jacket, khaki pants, matte black helmet
    "Jacket": (0xe4e5e8, 0.85, 0.0), "Pants": (0x8a7454, 0.9, 0.0), "Helmet": (0x141414, 0.65, 0.0),
    "Gloves": (0x121212, 0.8, 0.0), "Boots": (0xcdbd9c, 0.75, 0.0), "Skin": (0xd9b08c, 0.8, 0.0),
    "Goggles": (0x2b3050, 0.06, 1.0),  # a dark mirror with a blue-violet cast
}
# Slot sharing, because the game recolours by these seven slots only and an outfit sets jacket, pants, helmet and
# gloves (boots, skin and goggles stay fixed): the goggle frame takes the jacket's colour (white on the default), the
# strap the helmet's, the waistband the pants' (darkened by DARKEN, so a neon outfit never paints a neon waistband).


def hidden_by_gear(p):
    """head skin under every head piece (helmet and beanie), the goggles or the collar: trimmed (never seen, z-fights)"""
    under_cap = np.maximum(G.helmet()(p), G.beanie()(p))
    collar = Loft([(1.40, 0, 0.008, 0.09, 0.09, 0.08, 0.088), (1.65, 0, 0.008, 0.075, 0.075, 0.069, 0.075)], cap=(False, False))
    under_collar = np.maximum(collar(p), p[:, 2] - 1.505)  # kept down to where the jacket's collar is solid
    return (under_cap < -0.003) | (G.goggle_frame()(p) < -0.003) | (under_collar < -0.004)


def poke_through(parts):
    """
    vertices of an inner layer that stand outside the layer meant to cover them (within 2 mm counts): the pants under
    the jacket, the boots under the pants, the gloves' and mitts' cuffs in the sleeves
    """
    def count(inner, z_min, outer):
        v = parts[inner]
        v = v[v[:, 2] > z_min]
        return int((outer(v) > -0.002).sum()), len(v)
    return {"pants_in_jacket": count("pants", G.JACKET_HEM + 0.02, G.jacket_body()),
            "boots_in_pants": count("boots", G.LEG_KEYS[0][0] + 0.02, G.pants_legs()),  # above the hem
            "gloves_in_sleeves": count("gloves", 0.92, G.sleeve_outer()),
            "mitts_in_sleeves": count("mitts", 0.92, G.sleeve_outer())}


def goggles_on_face(skin):
    """
    skin vertices (in the head's bind frame) inside the goggles' outline as seen from the front that come within 3 mm
    of the frame or lens, or through them: should be none
    """
    q = G.HEAD_PIVOT + (skin - G.HEAD_PIVOT) / G.HEAD_SCALE
    a, _, dz = G._goggle_space(q)
    inside = G._goggle_outline(a, dz) < 0
    near = np.minimum(G.goggle_frame()(skin), G.goggle_lens()(skin)) < 0.003
    return int((inside & near).sum())


def pole_grip(shape, radius=0.0125):
    """
    RiderRig.Pole hangs the shaft along the hand bone from 3.5 cm under the wrist. In the bind pose that is the line
    down through the left hand joint. Returns the points on a 2.5 cm shaft's surface that show through the hand piece
    before the shaft leaves its bottom, how many were tested, and the height where the shaft comes out.
    """
    f = shape()
    zs = np.arange(J[B["LeftHand"]][2] - 0.035, 0.70, -0.001)
    axis = np.stack([np.full_like(zs, J[B["LeftHand"]][0]), np.zeros_like(zs), zs], axis=1)
    inside = f(axis) < 0
    exit_z = float(zs[np.argmin(inside)]) if not inside.all() else float(zs[-1])
    zs = zs[zs > exit_z + 0.01]  # the last centimetre is where it comes out of the rounded bottom
    a = np.linspace(0, 2 * np.pi, 24, endpoint=False)
    ring = np.stack([radius * np.cos(a), radius * np.sin(a), np.zeros_like(a)], axis=1)
    pts = (np.stack([np.full_like(zs, J[B["LeftHand"]][0]), np.zeros_like(zs), zs], axis=1)[:, None] + ring).reshape(-1, 3)
    return int((f(pts) > -0.0005).sum()), len(pts), round(exit_z, 3)
