"""
Real folds for the rider's clothes: a garment cut as a single sheet (cloth_cut.py), draped by Blender's cloth solver on
the reference body while the body moves from the pattern pose (arms out) into a soft riding pose, then taken back into the
bind pose through its own skin weights. The game's skinning puts it back exactly as it hung in that pose, the one the game
shows most.
"""
import math
import time

import bpy
import numpy as np
from mathutils import Matrix

import rider_parts as R
import spread

ARMS_OUT = 50.0  # degrees: the pattern pose's arms, clear of the body
MOVE, SETTLE = 34, 46  # frames: into the riding pose, then hanging there


def _rot(axis, deg):
    return np.array(Matrix.Rotation(math.radians(deg), 3, axis))


def pattern_pose():
    """{bone: turn in the bind frame} of the pose the clothes are cut in"""
    return {"LeftArm": _rot("Y", -ARMS_OUT), "RightArm": _rot("Y", ARMS_OUT)}


def sewn_pose():
    """
    the shape the pants are sewn in, as snow pants are: the knees and the hips a little bent and the legs apart, so the front of
    the knee, the seat and the crotch have the cloth a bend takes up and the back of the knee has less to bag
    """
    out = {}
    for side, s in (("Left", 1), ("Right", -1)):
        out[side + "UpLeg"], out[side + "Leg"] = _rot("Y", -6 * s) @ _rot("X", -28), _rot("X", 35)
    return out


def riding_pose():
    """a soft stance over a board, square to the front: knees and elbows bent, feet wide, arms a little out"""
    out = {"Hips": _rot("X", 12), "Spine": _rot("X", 5), "Spine1": _rot("X", 5), "Spine2": _rot("X", 4), "Neck": _rot("X", -12)}
    for side, s in (("Left", 1), ("Right", -1)):
        out[side + "UpLeg"] = _rot("Y", -17 * s) @ _rot("X", -46)
        out[side + "Leg"] = _rot("X", 56)
        out[side + "Foot"] = _rot("X", -22) @ _rot("Y", 14 * s)
        out[side + "Arm"] = _rot("Y", -30 * s) @ _rot("X", -4)
        out[side + "ForeArm"] = _rot("X", -34)
    return out


def skins(turns):
    """(n, 4, 4): each of the bones' way, then the spread ones' and the laps', from the bind pose into a pose of local turns"""
    world, at, out = {}, {}, np.zeros((len(R.BONES), 4, 4))
    for i in R.ORDER:
        t = turns.get(R.BONES[i], np.eye(3))
        p = R.PARENT[i]
        world[i] = t if p is None else world[p] @ t
        at[i] = R.J[i] if p is None else at[p] + world[p] @ (R.J[i] - R.J[p])
        out[i, :3, :3], out[i, :3, 3], out[i, 3, 3] = world[i], at[i] - world[i] @ R.J[i], 1
    between = spread.matrices({b: Matrix(world[i].tolist()) for i, b in enumerate(R.BONES)}, {b: at[i] for i, b in enumerate(R.BONES)})
    return np.concatenate([out, between])


def moved(v, w, m):
    """points in the pose `m`: on the bones, or with spread.weights as the game skins them, the joints spread"""
    mm = np.einsum("vb,bij->vij", w, m[:w.shape[1]])
    return np.einsum("vij,vj->vi", mm[:, :3, :3], v) + mm[:, :3, 3]


def unmoved(v, w, m):
    """the bind place of points that stand at `v` in the pose `m`"""
    mm = np.einsum("vb,bij->vij", w, m[:w.shape[1]])
    return np.linalg.solve(mm[:, :3, :3], (v - mm[:, :3, 3])[:, :, None])[:, :, 0]


def mesh_object(name, v, f):
    me = bpy.data.meshes.new(name)
    me.from_pydata(v.tolist(), [], np.asarray(f).tolist())
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def _animate(ob, v, w, frames):
    """the object's vertices through the poses as shape keys: [(frame, skin matrices)]"""
    ob.shape_key_add(name="Basis", from_mix=False)
    for n, (_, m) in enumerate(frames):
        sk = ob.shape_key_add(name=str(n), from_mix=False)
        sk.data.foreach_set("co", (w(n / (len(frames) - 1)) if callable(w) else moved(v, w, m)).ravel())
    keys = ob.data.shape_keys
    for n, (fr, _) in enumerate(frames):
        for k in range(len(frames)):
            kb = keys.key_blocks[k + 1]
            kb.value = 1.0 if k == n else 0.0
            kb.keyframe_insert("value", frame=fr)
    for layer in keys.animation_data.action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for fc in bag.fcurves:
                    for kp in fc.keyframe_points:
                        kp.interpolation = "LINEAR"


def _between(a, b, t):
    """the turns of pose a eased to pose b's"""
    out = {}
    for k in set(a) | set(b):
        qa, qb = (Matrix(x.get(k, np.eye(3)).tolist()).to_quaternion() for x in (a, b))
        out[k] = np.array(qa.slerp(qb, t).to_matrix())
    return out


def drape(name, v, f, w, pin, colliders, grow=0.03, bend=11.0, tension=25.0, mass=0.25, self_gap=0.004,
          frames=(MOVE, SETTLE), air=1.0, stiff=None, sewn=None, weight=1.0, pose=None):
    """
    the sheet (v in the pattern pose, quads f, weights w, pin 0..1) draped; returns its vertices in the bind pose and in
    the riding pose. `colliders`: [(bind vertices, faces, weights)], a
    function of 0..1 through the move for the weights of one that is no body (a seat). `pose`: the turns to settle in, else the riding pose's. `grow`: the cloth's extra length, which is what folds, one
    number or one a point; `stiff`: 0..1 where doubled cloth (a zip's flap, a hem) bends less; `sewn`:
    the turns of the pose its panels are cut for; `weight`: the share of gravity it hangs under, less for cloth that is also seen
    in poses the fall of it would be wrong for
    """
    t0 = time.time()
    P, D = pattern_pose(), pose or riding_pose()
    steps = 7
    poses = [(1 + round(frames[0] * i / (steps - 1)),
              skins(_between(P, D, float(R.smoothstep(0, 1, i / (steps - 1)))))) for i in range(steps)]
    sc = bpy.context.scene
    sc.frame_start, sc.frame_end = 1, sum(frames)
    bind = unmoved(v, w, poses[0][1])
    ob = mesh_object(name, v, f)
    _animate(ob, bind, w, poses)
    if sewn:
        shape = ob.shape_key_add(name="sewn", from_mix=False)
        shape.data.foreach_set("co", moved(bind, w, skins(sewn)).ravel())
        shape.value = 0
    cols = []
    for cv, cf, cw in colliders:
        c = mesh_object("collider", cv, cf)
        _animate(c, cv, cw, poses)
        c.modifiers.new("Collision", "COLLISION")
        c.collision.thickness_outer, c.collision.thickness_inner = 0.004, 0.02
        c.collision.cloth_friction = 6
        cols.append(c)
    g = ob.vertex_groups.new(name="pin")
    for i in np.nonzero(pin > 0)[0]:
        g.add([int(i)], float(pin[i]), "REPLACE")
    mod = ob.modifiers.new("Cloth", "CLOTH")
    s, c = mod.settings, mod.collision_settings
    if stiff is not None:
        g = ob.vertex_groups.new(name="stiff")
        for i in np.nonzero(stiff > 0)[0]:
            g.add([int(i)], float(stiff[i]), "REPLACE")
        s.vertex_group_bending, s.vertex_group_structural_stiffness = "stiff", "stiff"
        s.bending_stiffness_max, s.tension_stiffness_max, s.compression_stiffness_max = bend * 9, tension * 3, tension * 3
    s.quality, s.mass, s.air_damping = 7, mass, air
    s.tension_stiffness = s.compression_stiffness = tension
    s.shear_stiffness, s.bending_stiffness = tension * 0.4, bend
    s.tension_damping = s.compression_damping = s.shear_damping = 12
    s.bending_damping = 1.0
    s.effector_weights.gravity = weight
    s.vertex_group_mass, s.pin_stiffness = "pin", 1.0
    least, most = float(np.min(grow)), float(np.max(grow))
    s.shrink_min, s.shrink_max = -most, -least
    if most > least:  # Blender holds shrink_max over shrink_min: the group is how little a point grows
        g = ob.vertex_groups.new(name="held")
        for i, x in enumerate(grow):
            g.add([i], (most - float(x)) / (most - least), "REPLACE")
        s.vertex_group_shrink = "held"
    if sewn:
        s.rest_shape_key = shape
    c.collision_quality, c.distance_min = 3, 0.003
    c.use_self_collision, c.self_distance_min, c.self_friction = True, self_gap, 3
    mod.point_cache.frame_start, mod.point_cache.frame_end = 1, sum(frames)
    for fr in range(1, sum(frames) + 1):
        sc.frame_set(fr)
    ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    me = ev.to_mesh()
    out = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", out)
    ev.to_mesh_clear()
    out = out.reshape(-1, 3)
    for o in [ob] + cols:
        bpy.data.objects.remove(o)
    assert np.isfinite(out).all(), f"{name}: the cloth blew up"
    print(f"  draped {name}: {len(v)} points, {time.time() - t0:.0f}s", flush=True)
    return unmoved(out, w, poses[-1][1]), out
