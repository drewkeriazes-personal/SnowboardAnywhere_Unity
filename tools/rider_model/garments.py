"""
The rider's garments as signed distance shapes (no bpy here). One function per garment; a garment variant (the beanie
for the helmet, mitts for the gloves) is one more function and one more row in rider_parts.PARTS, built as its own mesh
on the same bones.

Frame: Blender's, metres, the rider facing -y, x to the rider's left, z up, the body origin between the feet.

Look (Drew's references, Dec 15): baggy park kit. A long boxy shell jacket to the top of the thigh with a hood lying
behind, long sleeves narrowing to the gloves; wide straight pants falling from a full seat to break over the boots; a
helmet with big goggles (rounded white frame, a curved mirrored lens). An adult of about 1.78 m on RiderRig's joints.
"""
import numpy as np

from sdf import Loft, both_sides, capsule, ellipsoid, rbox, smax, smin, smoothstep

# The head and everything on it is drawn at this scale about the head joint: the round-1 head read toy-like (Drew)
HEAD_PIVOT, HEAD_SCALE = np.array([0, 0, 1.61]), 0.9


def _on_head(f):
    """a head shape drawn at HEAD_SCALE about the head joint (a uniform scale keeps it a distance)"""
    return lambda p: f(HEAD_PIVOT + (p - HEAD_PIVOT) / HEAD_SCALE) * HEAD_SCALE


# ---------------------------------------------------------------- head

def head_skin():
    return _on_head(_face())


def _face():
    """the head at full size, before HEAD_SCALE"""
    skull = lambda p: ellipsoid(p, (0, 0.008, 1.715), (0.076, 0.098, 0.108))
    jaw = lambda p: ellipsoid(p, (0, -0.035, 1.655), (0.062, 0.068, 0.058))
    chin = lambda p: ellipsoid(p, (0, -0.072, 1.615), (0.03, 0.025, 0.022))
    cheek = both_sides(lambda p: ellipsoid(p, (0.042, -0.058, 1.673), (0.03, 0.035, 0.028)))  # under the goggles
    nose = lambda p: capsule(p, (0, -0.094, 1.706), (0, -0.113, 1.672), 0.011, 0.014)
    nostrils = both_sides(lambda p: ellipsoid(p, (0.012, -0.104, 1.668), (0.011, 0.012, 0.009)))
    lip_u = lambda p: ellipsoid(p, (0, -0.091, 1.645), (0.025, 0.013, 0.008))
    lip_l = lambda p: ellipsoid(p, (0, -0.088, 1.631), (0.022, 0.012, 0.008))
    mouth = lambda p: ellipsoid(p, (0, -0.101, 1.6385), (0.023, 0.012, 0.0022))
    neck = lambda p: capsule(p, (0, 0.012, 1.47), (0, 0.004, 1.66), 0.056)

    def f(p):
        d = smin(skull(p), jaw(p), 0.03)
        d = smin(d, cheek(p), 0.02)
        d = smin(d, chin(p), 0.015)
        d = smin(d, nose(p), 0.01)
        d = smin(d, nostrils(p), 0.006)
        d = smin(d, smin(lip_u(p), lip_l(p), 0.004), 0.006)
        d = smax(d, -mouth(p), 0.002)
        return smin(d, neck(p), 0.03)
    return f


HELMET_C, HELMET_R = np.array([0, 0.012, 1.738]), np.array([0.103, 0.124, 0.12])


def helmet():
    def edge(p):
        """the helmet's lower edge: above the goggles at the front, over the ears at the sides, low at the back"""
        z_edge = np.interp(p[:, 1], [-0.14, -0.07, -0.03, 0.05, 0.15], [1.768, 1.768, 1.675, 1.64, 1.638])
        return z_edge - p[:, 2]

    def f(p):
        d = smax(ellipsoid(p, HELMET_C, HELMET_R), edge(p), 0.012)
        for x in (-0.034, 0.0, 0.034):  # vents along the top
            d = smax(d, -capsule(p, (x, -0.035, 1.862), (x, 0.085, 1.85), 0.007), 0.004)
        return d
    return _on_head(f)


def beanie():
    """the helmet's variant: a knit cap over the skull to the ears, a folded cuff and a small pompom"""
    c, r = np.array([0, 0.008, 1.722]), np.array([0.088, 0.108, 0.116])

    def f(p):
        z_edge = np.interp(p[:, 1], [-0.14, -0.06, -0.01, 0.06, 0.15], [1.775, 1.772, 1.69, 1.655, 1.655])
        shell = ellipsoid(p, c, r)
        rib = 0.0018 * np.sin(np.arctan2(p[:, 0], -(p[:, 1] - c[1])) * 36)  # knit ribs round the crown
        d = smax(shell + rib * smoothstep(1.80, 1.74, p[:, 2]), z_edge - p[:, 2], 0.006)
        cuff = smax(ellipsoid(p, c, r + 0.007), np.abs(p[:, 2] - z_edge - 0.024) - 0.024, 0.006)
        d = smin(d, smax(cuff, z_edge - p[:, 2], 0.004), 0.004)
        return smin(d, ellipsoid(p, c + (0, 0.004, r[2] + 0.018), (0.03, 0.03, 0.026)), 0.012)
    return _on_head(f)


# The goggles wrap round a vertical axis behind the face: (arc length from the front, radius, height). The frame's
# front is at GOG_FRONT; its back follows the face GOG_GAP off the skin (the foam on the brow, cheekbones and nose
# bridge), so the face never shows through it, and the nose comes out under the bridge cut-out.
GOG_AXIS, GOG_Z, GOG_FRONT, GOG_GAP = np.array([0.0, 0.025]), 1.727, 0.142, 0.0055


def _goggle_space(p):
    x, y = p[:, 0] - GOG_AXIS[0], p[:, 1] - GOG_AXIS[1]
    return 0.112 * np.arctan2(x, -y), np.hypot(x, y), p[:, 2] - GOG_Z


def _goggle_outline(a, dz, inset=0.0):
    """the goggles' outline seen from the front, in (arc, height): a rounded oblong with the nose bridge cut up into it"""
    half, r = np.array([0.100 - inset, 0.040 - inset]), 0.03 - inset
    q = np.stack([np.abs(a), np.abs(dz)], axis=1) - (half - r)
    box = np.linalg.norm(np.maximum(q, 0), axis=1) + np.minimum(q.max(axis=1), 0) - r
    nose = np.hypot(a / 0.026, (dz + 0.046) / 0.036) - 1.0
    return smax(box, -nose * 0.026 - inset, 0.008)


def goggle_frame():
    """the frame: a ring 9 mm wide round the lens, rounded on its edges, its back shaped to the face"""
    face = _face()

    def f(p):
        a, rho, dz = _goggle_space(p)
        d = smax(np.abs(rho - (GOG_FRONT + 0.09) / 2) - (GOG_FRONT - 0.09) / 2, _goggle_outline(a, dz), 0.006)
        d = smax(d, GOG_GAP - face(p), 0.003)
        return smax(d, -_goggle_outline(a, dz, 0.009), 0.003)  # a ring: open behind the lens down to the face
    return _on_head(f)


def goggle_lens():
    """the lens: curved round the face, and top to bottom (a toric lens), set 2 mm behind the rim's face"""
    def f(p):
        a, rho, dz = _goggle_space(p)
        rho = rho + 0.8 * dz ** 2
        return smax(np.abs(rho - (GOG_FRONT - 0.0065)) - 0.0045, _goggle_outline(a, dz, 0.004), 0.003)
    return _on_head(f)


def goggle_strap():
    def f(p):
        outer = ellipsoid(p, HELMET_C, HELMET_R + 0.009)
        inner = ellipsoid(p, HELMET_C, HELMET_R - 0.003)
        zc = GOG_Z + 0.24 * np.maximum(p[:, 1], 0)
        band = np.abs(p[:, 2] - zc) - 0.021
        d = smax(smax(outer, -inner, 0.002), band, 0.004)
        return smax(d, -p[:, 1] - 0.004, 0.004)
    return _on_head(f)


# ---------------------------------------------------------------- jacket

JACKET_HEM = 0.88
# The shell's body: (z, cx, cy, +x, -x, front, back); boxy panels from the hem at the hip bone (the top of the seat) to
# the yoke, a little wider at the hem than at the chest
JACKET_KEYS = [
    (JACKET_HEM, 0, 0.005, 0.250, 0.250, 0.172, 0.190),
    (0.94, 0, 0.005, 0.244, 0.244, 0.168, 0.184),
    (1.00, 0, 0.005, 0.236, 0.236, 0.164, 0.178),
    (1.10, 0, 0.005, 0.226, 0.226, 0.160, 0.166),
    (1.20, 0, 0.005, 0.220, 0.220, 0.158, 0.155),
    (1.30, 0, 0.005, 0.222, 0.222, 0.155, 0.148),
    (1.40, 0, 0.005, 0.226, 0.226, 0.145, 0.140),
    (1.45, 0, 0.005, 0.214, 0.214, 0.126, 0.126),
    (1.50, 0, 0.005, 0.165, 0.165, 0.104, 0.104),
    (1.55, 0, 0.005, 0.100, 0.100, 0.088, 0.088),
]
JACKET_N = 3.0  # superellipse sections: flat panels, rounded corners (a puffer is rounder)
HOOD_RIM = ((-0.095, 0.13, 1.585), (0.095, 0.13, 1.585), 0.027)  # the hood's rolled rim: an accent (rider_parts.ACCENTS)
PLACKET_HALF = 0.016  # the zip's storm flap, half its width: an accent


def collar_top(y):
    """the collar's top: just under the chin at the front, meeting the helmet's edge at the nape"""
    return 1.595 + 0.25 * y


def _jacket_disp(z, th):
    """a shell's few long drape folds below the chest, and the drawcord channel just above the hem"""
    drape = 0.004 * np.sin(4 * th + 3 * z + 0.5) * smoothstep(1.15, 0.92, z)
    cord = 0.003 * np.exp(-((z - (JACKET_HEM + 0.035)) / 0.012) ** 2) - 0.002 * smoothstep(JACKET_HEM + 0.02, JACKET_HEM + 0.01, z)
    return drape + cord


def jacket_body():
    return Loft(JACKET_KEYS, n=JACKET_N, round_r=0.015, disp=_jacket_disp)


# the shoulder line, from the collar's base down over each sleeve's top (ends and radii, m), blended wide: the torso
# tapers in steeply above the chest, so without it the sleeve's end stood out beside it like a pad, and a ball cap there
# still read as a separate round piece; a real jacket's shoulder is one slope from the neck into the sleeve, about 28 deg
SHOULDER_LINE = ((0.09, 0.0, 1.50), (0.205, 0.0, 1.425), 0.06, 0.055)
SHOULDER_BLEND = 0.06
shoulder_lines = both_sides(lambda p: capsule(p, *SHOULDER_LINE))


def jacket():
    body = jacket_body()
    hem_hollow = Loft(JACKET_KEYS, n=JACKET_N, cap=(False, False), disp=lambda z, th: _jacket_disp(z, th) - 0.016)
    collar_keys = [(1.47, 0, 0.008, 0.10, 0.10, 0.095, 0.10), (1.55, 0, 0.008, 0.088, 0.088, 0.082, 0.087),
                   (1.65, 0, 0.008, 0.092, 0.092, 0.088, 0.09)]  # flaring out a little at the top: a soft roll
    collar = Loft(collar_keys, round_r=0.018)
    collar_hollow = Loft(collar_keys, cap=(False, False), disp=lambda z, th: -0.013)
    hood = lambda p: ellipsoid(p, (0, 0.142, 1.47), (0.16, 0.05, 0.125))  # lying flat on the back, big enough to read
    hood_roll = lambda p: capsule(p, HOOD_RIM[0], HOOD_RIM[1], HOOD_RIM[2])  # from above
    hood_dip = lambda p: ellipsoid(p, (0, 0.18, 1.50), (0.09, 0.03, 0.06))  # the hood's opening

    def f(p):
        z, y = p[:, 2], p[:, 1]
        core = body(p)
        c = smax(collar(p), z - collar_top(y), 0.012)
        d = smin(core, c, 0.025)
        d = smin(d, shoulder_lines(p), SHOULDER_BLEND)
        h = smax(smin(hood(p), hood_roll(p), 0.03), -hood_dip(p), 0.02)
        d = smin(d, h, 0.03)
        placket = np.maximum(np.maximum(np.abs(p[:, 0]) - PLACKET_HALF, core - 0.006), y)
        d = smin(d, np.maximum(placket, z - 1.60), 0.004)
        for side in (-1, 1):  # the chest pockets' zips: flat strips, no bulge (a bulge read as a chest)
            zip_ = np.maximum(np.maximum(np.abs(p[:, 0] - side * 0.105) - 0.004, np.abs(z - 1.25) - 0.065), core - 0.0025)
            d = smin(d, np.maximum(zip_, y), 0.002)
        dome = z - (1.06 - 2.0 * (p[:, 0] ** 2 + y ** 2))  # a domed ceiling: a flat one folds when decimated
        d = smax(d, -smax(hem_hollow(p), dome, 0.04), 0.004)
        return smax(d, -smax(collar_hollow(p), 1.53 - z, 0.02), 0.004)
    return f


SLEEVE_KEYS = [  # left sleeve: (z, cx, cy, out, in, front, back); long, a flat-sided shell narrowing to the wrist over
    # the glove's gauntlet (4.6 cm at most, the hollow 1.8 cm in: 3 mm clear), never belling out past the forearm
    (0.875, 0.198, 0, 0.066, 0.064, 0.065, 0.065),
    (0.92, 0.199, 0, 0.068, 0.066, 0.067, 0.067),
    (1.00, 0.199, 0, 0.072, 0.068, 0.070, 0.070),
    (1.08, 0.197, 0, 0.070, 0.066, 0.068, 0.069),
    (1.18, 0.196, 0, 0.071, 0.067, 0.069, 0.070),
    (1.27, 0.195, 0, 0.072, 0.068, 0.070, 0.071),
    (1.38, 0.193, 0, 0.073, 0.069, 0.071, 0.071),
    (1.46, 0.191, 0, 0.068, 0.064, 0.066, 0.066),
]
SLEEVE_N = 2.4


def _sleeve_disp(z, th):
    """one or two broad skewed folds where the sleeve stacks on the glove, as a shell's cuff does, and a soft elbow fold"""
    wave = 2 * np.pi * (z - 0.875) / 0.09 + 1.4 * np.sin(th + 0.6) + 0.7 * np.sin(2 * th)  # skewed, not rings
    bunch = 0.0035 * np.sin(wave) * smoothstep(1.04, 0.96, z)
    elbow = 0.003 * np.sin(2 * np.pi * (z - 1.14) / 0.07 + th) * np.exp(-((z - 1.19) / 0.05) ** 2)
    return bunch + elbow


def sleeve_outer():
    return both_sides(Loft(SLEEVE_KEYS, n=SLEEVE_N, round_r=0.02, disp=_sleeve_disp))


def sleeves():
    s = Loft(SLEEVE_KEYS, n=SLEEVE_N, round_r=0.02, disp=_sleeve_disp)
    hollow = Loft(SLEEVE_KEYS, n=SLEEVE_N, cap=(False, False), disp=lambda z, th: -0.018)  # smooth inside: the cuff stays clear
    return both_sides(lambda p: smax(s(p), -smax(hollow(p), p[:, 2] - 1.0, 0.03), 0.003))


# ---------------------------------------------------------------- hands

HAND = np.array([0.19, 0.0, 0.95])  # the left hand joint; the fist hangs below it, the thumb forward (-y)
CUFF_KEYS = [(0.91, 0.19, 0, 0.040, 0.040, 0.046, 0.044), (0.95, 0.192, 0, 0.043, 0.043, 0.045, 0.045),
             (0.975, 0.193, 0, 0.040, 0.040, 0.040, 0.040)]  # under the sleeve's hollow ceiling (which rounds off by 1.0)


def gloves():
    """
    a closed fist: the back of the hand, the fingers rolled under it into the palm, the thumb across the front.
    RiderRig's ski pole hangs along the hand bone from 3.5 cm under the wrist, so the fist is solid round that line.
    """
    cuff = Loft(CUFF_KEYS, n=2.2, round_r=0.02)
    back = lambda p: rbox(p, HAND + (0, -0.004, -0.055), (0.033, 0.05, 0.045), 0.02)
    roll = lambda p: capsule(p, HAND + (-0.002, -0.040, -0.097), HAND + (-0.002, 0.036, -0.092), 0.023, 0.019)
    tips = lambda p: np.min(np.stack([ellipsoid(p, HAND + (-0.03, y, -0.072), (0.011, 0.011, 0.017))
                                      for y in (-0.034, -0.012, 0.010, 0.030)], axis=1), axis=1)
    thumb = lambda p: capsule(p, HAND + (-0.012, -0.038, -0.068), HAND + (-0.028, -0.046, -0.098), 0.015, 0.014)

    def left(p):
        d = smin(cuff(p), back(p), 0.02)
        d = smin(d, roll(p), 0.012)
        d = smin(d, tips(p), 0.006)
        return smin(d, thumb(p), 0.008)
    return both_sides(left)


def mitts():
    """the gloves' variant: a closed mitten, the fingers in one, the thumb apart; as solid round the pole's line"""
    cuff = Loft(CUFF_KEYS, n=2.2, round_r=0.02)
    mitt = Loft([(0.835, 0.186, -0.004, 0.030, 0.030, 0.046, 0.040), (0.86, 0.187, -0.004, 0.037, 0.035, 0.056, 0.050),
                 (0.90, 0.189, -0.004, 0.040, 0.037, 0.060, 0.054), (0.94, 0.191, 0, 0.043, 0.041, 0.052, 0.050)],
                n=2.2, round_r=0.025)
    thumb = lambda p: capsule(p, HAND + (-0.012, -0.040, -0.068), HAND + (-0.022, -0.058, -0.094), 0.016, 0.016)
    return both_sides(lambda p: smin(smin(cuff(p), mitt(p), 0.02), thumb(p), 0.01))


# ---------------------------------------------------------------- pants

LEG_KEYS = [  # left leg: (z, cx, cy, out, in, front, back); wide from a low-hung seat, a slight taper to mid-shin,
    # then a soft stack over the boot. The legs nearly touch under the crotch but stay 1 cm apart at the least: legs
    # that touched would weld into one at x = 0
    (0.15, 0.104, 0.000, 0.100, 0.082, 0.104, 0.108),  # the hem above the binding's ankle strap, clear of the boot
    (0.18, 0.104, -0.001, 0.106, 0.084, 0.111, 0.115),
    (0.23, 0.105, -0.003, 0.112, 0.086, 0.118, 0.122),
    (0.28, 0.106, -0.004, 0.118, 0.087, 0.124, 0.128),
    (0.32, 0.108, -0.004, 0.126, 0.090, 0.130, 0.134),
    (0.45, 0.111, -0.004, 0.131, 0.094, 0.134, 0.138),
    (0.60, 0.114, -0.002, 0.135, 0.100, 0.137, 0.140),
    (0.70, 0.116, 0.000, 0.132, 0.104, 0.137, 0.141),
    (0.80, 0.114, 0.004, 0.120, 0.104, 0.136, 0.143),
    (0.88, 0.110, 0.008, 0.106, 0.098, 0.130, 0.140),
    (0.95, 0.106, 0.010, 0.098, 0.092, 0.127, 0.136),
    (1.02, 0.104, 0.010, 0.094, 0.090, 0.124, 0.134),
]


def _leg_disp(z, th):
    """a few long vertical drape folds down the leg, fewer behind the knee; one or two soft breaks over the boot"""
    leg = smoothstep(0.78, 0.55, z) * smoothstep(0.20, 0.32, z) * (1 - 0.6 * np.exp(-((z - 0.49) / 0.08) ** 2))
    drape = 0.012 * np.sin(3 * th + 0.6 * np.sin(5 * z) + 0.4) * (0.6 + 0.4 * np.sin(2 * th + 7 * z)) * leg
    tilt = 2 * np.pi * (z - 0.15) / 0.1 + 0.9 * np.sin(2 * th + 0.7) + 0.5 * np.sin(3 * th)
    stack = 0.004 * np.sin(tilt) * smoothstep(0.30, 0.21, z) * smoothstep(0.15, 0.18, z) * (0.6 + 0.4 * np.cos(th - 0.5))
    return drape + stack


def pants_legs():
    return both_sides(Loft(LEG_KEYS, n=2.2, round_r=0.012, disp=_leg_disp))


def pants_seat():
    """the full seat, the inseam hung low; above the jacket's hem it narrows to sit inside it"""
    return Loft([(0.715, 0, 0.01, 0.05, 0.05, 0.07, 0.07), (0.75, 0, 0.01, 0.14, 0.14, 0.11, 0.115),
                 (0.82, 0, 0.01, 0.195, 0.195, 0.142, 0.148), (0.87, 0, 0.01, 0.203, 0.203, 0.145, 0.150),
                 (0.93, 0, 0.01, 0.200, 0.200, 0.143, 0.148), (1.00, 0, 0.01, 0.195, 0.195, 0.14, 0.145),
                 (1.10, 0, 0.01, 0.19, 0.19, 0.135, 0.14)], n=2.4, round_r=0.05)


def pants():
    hollow = Loft(LEG_KEYS, n=2.2, cap=(False, False), disp=lambda z, th: _leg_disp(z, th) - 0.017)
    seat = pants_seat()
    legs = pants_legs()
    holes = both_sides(lambda p: smax(hollow(p), p[:, 2] - 0.32, 0.05))

    def f(p):
        d = smin(seat(p), legs(p), 0.04)
        d = smin(d, smax(d - 0.003, knee_panel(p), 0.006), 0.002)  # the knee panels, 3 mm proud: an accent
        d = smax(d, p[:, 2] - (1.12 - 2.0 * (p[:, 0] ** 2 + p[:, 1] ** 2)), 0.03)  # domed top, inside the jacket
        return smax(d, -holes(p), 0.003)
    return f


def knee_panel(p):
    """the knee panels' outline, negative inside: over the front of each knee, a reinforced patch in a contrast colour"""
    lateral = np.abs(np.abs(p[:, 0]) - 0.111) - 0.075
    return smax(smax(np.abs(p[:, 2] - 0.50) - 0.065, p[:, 1] + 0.085, 0.02), lateral, 0.02)


def waistband():
    """the waistband, in the pants' slot and darkened through the occlusion channel: a band 8 mm proud of the pants"""
    body = pants()
    return lambda p: smax(body(p) - 0.008, np.abs(p[:, 2] - 0.895) - 0.025, 0.004)  # 1 cm shows under the hem


# ---------------------------------------------------------------- boots

def boots():
    return both_sides(boot_left())


def boot_left():
    sole = Loft([(-0.215, 0.10, -0.010, 0.045, 0.045, 0.019, 0.017), (-0.17, 0.10, -0.012, 0.063, 0.063, 0.018, 0.018),
                 (-0.08, 0.10, -0.012, 0.066, 0.066, 0.018, 0.018), (0.06, 0.10, -0.012, 0.062, 0.062, 0.018, 0.018),
                 (0.098, 0.10, -0.012, 0.055, 0.055, 0.018, 0.018)], axis="y", n=4, round_r=0.02)
    upper = Loft([(-0.212, 0.10, 0.03, 0.035, 0.035, 0.025, 0.03), (-0.19, 0.10, 0.03, 0.05, 0.05, 0.03, 0.04),
                  (-0.12, 0.10, 0.04, 0.058, 0.058, 0.04, 0.045), (-0.04, 0.10, 0.06, 0.06, 0.06, 0.06, 0.07),
                  (0.03, 0.10, 0.07, 0.058, 0.058, 0.07, 0.07), (0.09, 0.10, 0.05, 0.05, 0.05, 0.05, 0.05)],
                 axis="y", n=2.5, round_r=0.03)
    shaft = Loft([(0.02, 0.10, 0.015, 0.06, 0.06, 0.075, 0.075), (0.15, 0.10, 0.01, 0.062, 0.062, 0.07, 0.068),
                  (0.25, 0.10, 0.005, 0.066, 0.066, 0.075, 0.07), (0.27, 0.10, 0.005, 0.066, 0.066, 0.075, 0.07)],
                 round_r=0.02)
    return lambda p: smin(smin(sole(p), upper(p), 0.012), shaft(p), 0.03)


# ---------------------------------------------------------------- reference body (not exported)

def body(J):
    """the body under the clothes: an adult on RiderRig's joints `J`, the clothes sized round it"""
    torso = Loft([(0.80, 0, 0.01, 0.15, 0.15, 0.09, 0.11), (0.92, 0, 0.01, 0.17, 0.17, 0.10, 0.12),
                  (1.02, 0, 0.0, 0.145, 0.145, 0.095, 0.095), (1.15, 0, 0.0, 0.15, 0.15, 0.105, 0.095),
                  (1.28, 0, 0.0, 0.165, 0.165, 0.12, 0.105), (1.40, 0, 0.0, 0.175, 0.175, 0.11, 0.10),
                  (1.47, 0, 0.0, 0.17, 0.17, 0.08, 0.08), (1.53, 0, 0.0, 0.07, 0.07, 0.06, 0.06)], n=2.2, round_r=0.04)
    arm = lambda p: smin(capsule(p, J[6], J[7], 0.05, 0.042),
                         smin(capsule(p, J[7], J[8], 0.04, 0.03),
                              rbox(p, J[8] + (0, -0.005, -0.06), (0.014, 0.045, 0.06), 0.012), 0.015), 0.02)
    leg = lambda p: smin(capsule(p, J[12], J[13], 0.085, 0.056),
                         smin(capsule(p, J[13], J[14], 0.054, 0.035),
                              rbox(p, J[14] + (0, -0.07, -0.06), (0.045, 0.12, 0.035), 0.03), 0.03), 0.03)
    head = head_skin()

    def f(p):
        d = smin(torso(p), both_sides(arm)(p), 0.04)
        d = smin(d, both_sides(leg)(p), 0.05)
        return smin(d, head(p), 0.02)
    return f
