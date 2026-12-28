"""
Joints spread over a few bones, as RiderRigSpread.cs builds them: linear skinning averages two bones' matrices, so where a
limb bends or twists by a the cloth halfway between them shrinks to cos(a / 2) of its size (a knee at 140 degrees to a
third) and reads as a flat, empty bag. Between a joint's two bones stand a few more at the same pivot, each turned an equal
part of the way, and a vertex hangs on the two nearest its share, so no two that meet are more than one step apart.

The jacket's hem goes with a thigh on a bone of its own (LAPS): turned as the thigh is, but about a line on the coat's own front.
About the hip joint, 12 cm behind it, a raised thigh would carry the hem up past the cloth over it and crumple it into points.
"""
import numpy as np

import rider_parts as R

TRUNK = ["Hips", "Spine", "Spine1", "Spine2", "Neck"]
JOINTS = {  # joint: the steps from its parent to it: a limb's turns far, the trunk's and the wrist share a turn already
    **{s + b: 4 for b in ("ForeArm", "Leg", "Arm", "UpLeg") for s in ("Left", "Right")},
    **{b: 2 for b in ("LeftHand", "RightHand", "Neck", "Spine2", "Spine1", "Spine")},
}
DRAWN_IN = {"LeftArm": .15, "RightArm": .15}  # how much of linear skinning's shrink a shoulder keeps, so a raised arm's cap is no balloon
# a raised arm turns the outside of its sleeve up over the joint, higher than the yoke beside it: how far (m) each of the bones between
# goes up with it to fill the step, and the raise (degrees, from the collar bone) that starts it, over the ride's hanging arms
FILL, FILL_FROM = (.03, .03, .015), 30
COUNT = sum(JOINTS.values()) - len(JOINTS)
LAPS = ["LeftUpLeg", "RightUpLeg"]  # the thighs whose laps the jacket's hem lies on
LAP_AT = np.array([0, -.12, .025])  # where its bone turns, from the hip joint (m): on the coat's front
LAP_TURN = .75  # of the thigh's turn: the hem falls onto a raised thigh
LAP_REACH = .145  # how far over the thigh's bone the hem lies (m): the leg, its pants and a little air
# past level a thigh would push the hem back through the belly: the share of that taken out, and of the way over the thigh it
# loses by it made up straight up, no more than so many times what was taken out
LAP_BELLY, LAP_LIFT, LAP_STEEP = .8, .5, 2


def weights(w, jacket=False):
    """
    (n, bones) weights as (n, bones + COUNT + 2), each joint's bones after the last one's in JOINTS' order, then the laps'. `jacket`: the
    vertices whose share of a thigh is its lap's, all or one a vertex
    """
    out, first = np.concatenate([w, np.zeros((len(w), COUNT + len(LAPS)))], axis=1), len(R.BONES)
    for k, name in enumerate(LAPS):
        out[:, first + COUNT + k] = out[:, R.B[name]] * jacket
        out[:, R.B[name]] *= ~np.broadcast_to(jacket, len(w))
    for name, steps in JOINTS.items():
        child = R.B[name]
        # a shoulder's or a hip's cloth hangs on any of the trunk, a shoulder's on its collar bone too; the others' on the one over them
        near = [R.PARENT[child]]
        if name.endswith(("Arm", "UpLeg")) and "Fore" not in name:
            near = sorted({R.B[b] for b in TRUNK} | set(near))
        rest, own = out[:, near].sum(1), out[:, child]
        on = (rest > 0) & (own > 0)
        both = rest + own
        at = own / np.maximum(both, 1e-9) * steps
        step = np.minimum(at.astype(int), steps - 1)
        up = both * (at - step)
        for k in range(steps):
            rows = np.nonzero(on & (step == k))[0]
            keep = both[rows] - up[rows]
            out[rows, child] = 0
            if k == 0:
                out[np.ix_(rows, near)] *= (keep / rest[rows])[:, None]
            else:
                out[np.ix_(rows, near)] = 0
                out[rows, first + k - 1] = keep
            out[rows, child if k == steps - 1 else first + k] = up[rows]
        first += steps - 1
    return out


def chained(w, share, parent, jacket=False):
    """
    weights() as RiderRigModel.Clothed hangs them: `share` of each vertex on its cloth chain, which at rest goes with the bone
    `parent` (one name, or an index a vertex), the rest on the body's bones, and the four largest kept
    """
    out = weights(w, jacket) * (1 - share)[:, None]
    out[np.arange(len(w)), R.B[parent] if isinstance(parent, str) else parent] += share
    return R.limit(out, floor=0)


def matrices(W, P):
    """the spread bones' skin matrices for the bones' world turns `W` (mathutils 3x3) and places `P`"""
    out = []
    for name, steps in JOINTS.items():
        child = R.B[name]
        a, b = W[R.BONES[R.PARENT[child]]].to_quaternion(), W[name].to_quaternion()
        half = a.rotation_difference(b).angle / 2
        up = _fill(W[R.BONES[R.PARENT[child]]], W[name]) if name in DRAWN_IN else np.zeros((steps - 1, 3))
        for k in range(1, steps):
            m, t = np.eye(4), k / steps
            size = 1 - DRAWN_IN.get(name, 0) * (1 - np.sqrt(1 - 4 * t * (1 - t) * np.sin(half) ** 2))
            m[:3, :3] = np.array(a.slerp(b, t).to_matrix()) * size
            m[:3, 3] = np.array(P[name]) + up[k - 1] - m[:3, :3] @ R.J[child]
            out.append(m)
    for name in LAPS:
        out.append(_lap(name, W, P))
    return np.array(out)


def _fill(collar, arm):
    """how far the bones between a collar bone and its arm go up for the arm's raise from it"""
    collar = np.array(collar)
    raised = np.degrees(np.arccos(np.clip(collar[:, 2] @ np.array(arm)[:, 2], -1, 1)))
    share = np.sin(np.radians(90 * np.clip((raised - FILL_FROM) / (90 - FILL_FROM), 0, 1)))
    return np.array(FILL)[:, None] * share * collar[:, 2]


def _lap(name, W, P):
    """a lap bone's skin matrix: most of the thigh's turn, about LAP_AT, and pushed off the thigh to LAP_REACH over it"""
    m, hips, thigh = np.eye(4), np.array(W["Hips"]), np.array(W[name])
    out, back, up, from_hip = -thigh[:, 1], hips[:, 1], hips[:, 2], hips @ LAP_AT
    behind = max(0, -out @ up)  # how far the thigh is behind him, where it leaves the hem to hang
    share = LAP_TURN * max(0, 1 - 2 * behind)
    turn = np.array(W["Hips"].to_quaternion().slerp(W[name].to_quaternion(), share).to_matrix())
    out = (out + up * behind) / np.linalg.norm(out + up * behind)
    push = out * max(0, LAP_REACH - from_hip @ out)
    belly = LAP_BELLY * max(0, push @ back)
    push += belly * (up * LAP_LIFT * min(LAP_STEEP, max(0, out @ back) / max(out @ up, .1)) - back)
    push += back * (LAP_REACH + LAP_AT[1])  # so there is none in a stand
    m[:3, :3] = turn
    m[:3, 3] = np.array(P[name]) + from_hip + push - turn @ (R.J[R.B[name]] + LAP_AT)
    return m


def _names():
    """the bones weights() and matrices() have after R.BONES"""
    return [f"{name} {k}" for name, steps in JOINTS.items() for k in range(1, steps)] + [f"{name} lap" for name in LAPS]


def build(rig, objects):
    """the spread bones in a Blender rig and the garments' weights on them, for the previews (the file in the game has neither)"""
    import bpy
    from volume import Cloth
    names = _names()
    if names[0] in rig.data.bones:
        return
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for n in names:
        b = rig.data.edit_bones.new(n)
        at = R.J[R.B[n.split()[0]]]
        b.head, b.tail = at, at + np.array([0, 0, .05])
    bpy.ops.object.mode_set(mode="OBJECT")
    for ob in objects:
        w = Cloth(ob, []).game_weights()
        for j, name in enumerate([*R.BONES, *names]):
            group = ob.vertex_groups.get(name) or ob.vertex_groups.new(name=name)
            group.remove(range(len(w)))
            for i in np.nonzero(w[:, j] > 0)[0]:
                group.add([int(i)], float(w[i, j]), "REPLACE")


def pose(rig):
    """the spread bones put where matrices() has them, after the armature is posed"""
    import bpy
    from mathutils import Matrix
    bpy.context.view_layer.update()
    P = {b: rig.pose.bones[b].head.copy() for b in R.BONES}
    W = {b: (rig.pose.bones[b].matrix @ rig.data.bones[b].matrix_local.inverted()).to_3x3() for b in R.BONES}
    names = _names()
    for n, m in zip(names, matrices(W, P)):
        rig.pose.bones[n].matrix = Matrix(m.tolist()) @ rig.data.bones[n].matrix_local
    bpy.context.view_layer.update()
