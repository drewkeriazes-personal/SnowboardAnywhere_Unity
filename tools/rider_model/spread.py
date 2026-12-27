"""
Joints spread over a few bones, as RiderRigSpread.cs builds them: linear skinning averages two bones' matrices, so where a
limb bends or twists by a the cloth halfway between them shrinks to cos(a / 2) of its size (a knee at 140 degrees to a
third) and reads as a flat, empty bag. Between a joint's two bones stand a few more at the same pivot, each turned an equal
part of the way, and a vertex hangs on the two nearest its share, so no two that meet are more than one step apart.
"""
import numpy as np

import rider_parts as R

TRUNK = ["Hips", "Spine", "Spine1", "Spine2", "Neck"]
JOINTS = {  # joint: the steps from its parent to it: a limb's turns far, the trunk's and the wrist share a turn already
    **{s + b: 4 for b in ("ForeArm", "Leg", "Arm", "UpLeg") for s in ("Left", "Right")},
    **{b: 2 for b in ("LeftHand", "RightHand", "Neck", "Spine2", "Spine1", "Spine")},
}
DRAWN_IN = {"LeftArm": .15, "RightArm": .15}  # how much of linear skinning's shrink a shoulder keeps, so a raised arm's cap is no balloon
COUNT = sum(JOINTS.values()) - len(JOINTS)


def weights(w):
    """(n, 18) weights as (n, 18 + COUNT), each joint's bones after the last one's in JOINTS' order"""
    out, first = np.concatenate([w, np.zeros((len(w), COUNT))], axis=1), len(R.BONES)
    for name, steps in JOINTS.items():
        child = R.B[name]
        # a shoulder's or a hip's cloth hangs on any of the trunk; the other joints' on the one bone over them
        near = [R.B[b] for b in TRUNK] if name.endswith(("Arm", "UpLeg")) and "Fore" not in name else [R.PARENT[child]]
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


def chained(w, share, parent):
    """
    weights() as RiderRigModel.Clothed hangs them: `share` of each vertex on its cloth chain, which at rest goes with the bone
    `parent` (one name, or an index a vertex), the rest on the body's bones, and the four largest kept
    """
    out = weights(w) * (1 - share)[:, None]
    out[np.arange(len(w)), R.B[parent] if isinstance(parent, str) else parent] += share
    return R.limit(out, floor=0)


def matrices(W, P):
    """the spread bones' skin matrices for the bones' world turns `W` (mathutils 3x3) and places `P`"""
    out = []
    for name, steps in JOINTS.items():
        child = R.B[name]
        a, b = W[R.BONES[R.PARENT[child]]].to_quaternion(), W[name].to_quaternion()
        half = a.rotation_difference(b).angle / 2
        for k in range(1, steps):
            m, t = np.eye(4), k / steps
            size = 1 - DRAWN_IN.get(name, 0) * (1 - np.sqrt(1 - 4 * t * (1 - t) * np.sin(half) ** 2))
            m[:3, :3] = np.array(a.slerp(b, t).to_matrix()) * size
            m[:3, 3] = np.array(P[name]) - m[:3, :3] @ R.J[child]
            out.append(m)
    return np.array(out)


def build(rig, objects):
    """the spread bones in a Blender rig and the garments' weights on them, for the previews (the file in the game has neither)"""
    import bpy
    from volume import Cloth
    names = [f"{name} {k}" for name, steps in JOINTS.items() for k in range(1, steps)]
    if names[0] in rig.data.bones:
        return
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for n in names:
        b = rig.data.edit_bones.new(n)
        at = R.J[R.B[n[:-2]]]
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
    names = [f"{name} {k}" for name, steps in JOINTS.items() for k in range(1, steps)]
    for n, m in zip(names, matrices(W, P)):
        rig.pose.bones[n].matrix = Matrix(m.tolist()) @ rig.data.bones[n].matrix_local
    bpy.context.view_layer.update()
