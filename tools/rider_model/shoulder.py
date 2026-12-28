"""
The collar bones, as RiderRigShoulders.cs turns them: each from the way its upper arm points in the chest's frame, so the
shoulder rises with a raised arm and draws back with a hand behind the back. The arm keeps its direction; only its root moves.
"""
import math

from mathutils import Matrix, Vector

import rider_parts as R

LIFT_FROM, LIFT, LIFT_MOST = 30, .3, 30  # RiderRigShoulders: degrees, and shares of the arm's angle
BACK, BACK_MOST, AHEAD_MOST = .3, 18, 10
SIDES = (("Left", 1), ("Right", -1))


def turn(arm, side):
    """the collar bone's turn from the chest for an upper arm along `arm` (the chest's frame); `side` +1 the left"""
    up = math.degrees(arm.angle(Vector((0, 0, -1))))
    behind = math.degrees(math.asin(min(max(arm.normalized().y, -1), 1)))
    lift = min(LIFT * max(0, up - LIFT_FROM), LIFT_MOST)
    back = min(max(BACK * behind, -AHEAD_MOST), BACK_MOST)
    return Matrix.Rotation(math.radians(side * back), 3, "Z") @ Matrix.Rotation(math.radians(-side * lift), 3, "Y")


def carry(W):
    """the collar bones of the bones' world turns `W` (3x3) put where their arms have them"""
    for name, side in SIDES:
        chest = W["Spine2"]
        W[name + "Shoulder"] = chest @ turn(chest.transposed() @ (W[name + "Arm"] @ Vector((0, 0, -1))), side)


def places(W, hips):
    """each bone's place for the turns `W`, the hips at `hips`"""
    P = {}
    for i in R.ORDER:
        b, up = R.BONES[i], R.PARENT[i]
        P[b] = Vector(hips) if up is None else P[R.BONES[up]] + W[R.BONES[up]] @ Vector(R.J[i] - R.J[up])
    return P
