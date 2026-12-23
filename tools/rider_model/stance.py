"""
How a snowboarder gets low, as the game's RiderView.Stance.cs has it: no shin leans further than its boot lets it, so the
hips go back over the heel edge (and up where that is not enough) and the back folds forward to keep his weight over the
board. The numbers and their sources are in that file.
"""
import math

import numpy as np
from mathutils import Matrix, Vector

FORWARD, SIDE = 34, 20
SIT_BACK, RISE_MOST, SEAT_LEAST, SEAT_CARVING = .26, .4, .38, .6
WEIGHT_OFF, BACK_MOST, PELVIS_SHARE = .04, 68, .55
THIGH, SHIN = .44, .42
TOE, UP = Vector((-1, 0, 0)), Vector((0, 0, 1))
SEGMENTS = [("Hips", "Neck", .5, .497), ("Neck", "Head", 1, .081)] + [
    (s + a, s + b, at, m) for a, b, at, m in (("Arm", "ForeArm", .436, .028), ("ForeArm", "Hand", .682, .022),
                                              ("UpLeg", "Leg", .433, .1), ("Leg", "Foot", .433, .061)) for s in ("Left", "Right")]
FOLDED = 6


def over_boot(hip, ankle, boot, pole):
    """(which way the knee goes off the line from the ankle to the hip, the shin's lean toward the toes in degrees)"""
    d = hip - ankle
    c = min(max(d.length, abs(THIGH - SHIN) + .02), THIGH + SHIN - 1e-4)
    d.normalize()
    cos_a = min(max((SHIN ** 2 + c * c - THIGH ** 2) / (2 * SHIN * c), -1), 1)
    sin_a = math.sqrt(1 - cos_a ** 2)
    side, toe = boot @ Vector((1, 0, 0)), boot @ Vector((0, -1, 0))
    across = side - d * side.dot(d)
    width = across.length
    across /= width
    front = d.cross(across)
    if front.dot(toe) < 0:
        front = -front
    turn = math.degrees(math.atan2(pole.dot(side), pole.dot(toe)))
    want = math.sin(math.radians(min(max(turn, -SIDE), SIDE)))
    x = min(max((want - cos_a * side.dot(d)) / max(sin_a * width, 1e-4), -1), 1)
    knee = across * x + front * math.sqrt(1 - x * x)
    leg = d * cos_a + knee * sin_a
    return knee, math.degrees(math.atan2(leg.dot(toe), leg.dot(UP)))


def sit(P, feet, carving):
    """how far the hips move for both shins to stand in their boots; `feet`: (hip bone, ankle, the boot's turn, pole)"""
    def fits(by):
        return all(over_boot(P[hip] + by, ankle, boot, pole)[1] <= FORWARD for hip, ankle, boot, pole in feet)
    low = max(0, (SEAT_CARVING if carving else SEAT_LEAST) - P["Hips"].z)
    rise = next((low + r for r in np.linspace(0, RISE_MOST, 81) if fits(UP * (low + r) - TOE * SIT_BACK)), low + RISE_MOST)
    back = next((s for s in np.linspace(0, SIT_BACK, 53) if fits(UP * rise - TOE * s)), SIT_BACK)
    return UP * rise - TOE * back


def _weight(P, segments):
    mass = sum(s[3] for s in segments)
    return sum((P[a].lerp(P[b], at) * m for a, b, at, m in segments), Vector()) / mass, mass


def fold(P):
    """how far the back folds forward about the hip joints (degrees), the legs solved"""
    pivot = (P["LeftUpLeg"] + P["RightUpLeg"]) / 2
    at, mass = _weight(P, SEGMENTS[:FOLDED])
    arm, spine = at - pivot, P["Neck"] - P["Hips"]
    x, y = arm.dot(TOE), arm.dot(UP)
    short = max(0, -WEIGHT_OFF - _weight(P, SEGMENTS)[0].dot(TOE))
    to = math.asin(min(max((x + short / mass) / math.hypot(x, y), -1), 1)) - math.atan2(x, y)
    return min(max(math.degrees(to), 0), max(0, BACK_MOST - math.degrees(math.atan2(spine.dot(TOE), spine.dot(UP)))))


def turn(deg):
    """`deg` forward over the toe edge"""
    return Matrix.Rotation(-math.radians(deg), 3, "Y")
