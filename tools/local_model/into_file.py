"""What build_local.py made, as an FBX: the bones in his pose, the skinned meshes and the hair's cards."""
import bpy
import numpy as np
from mathutils import Vector

import body_pose as B
import face
import head_shape as H
import rider_parts as R


def armature(s):
    arm = bpy.data.armatures.new("Local")
    ob = bpy.data.objects.new("Local", arm)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    parent = {R.BONES[i]: None if R.PARENT[i] is None else R.BONES[R.PARENT[i]] for i in R.ORDER}
    for n in B.HAND_BONES:
        parent[n] = n[:-1] + str(int(n[-1]) - 1) if n[-1] != "1" else ("Left" if n.startswith("Left") else "Right") + "Hand"
    parent.update({n: "Head" for n in B.FACE_BONES})
    parent.update({n: up for n, (up, _) in s.pose.marks().items()})
    made = {}
    for n, up in parent.items():
        b = made[n] = arm.edit_bones.new(n)
        at, down = (s.pose.P[n], -s.pose.W[n][:, 2]) if n in s.pose.P else (s.pose.marks()[n][1], np.array([0, 0, -1.0]))
        b.head = at + [0, 0, s.pose.lift]
        b.tail = b.head + Vector(down * .03)
        b.roll = 0
        b.parent = made[up] if up else None
    bpy.ops.object.mode_set(mode="OBJECT")
    return ob


def skinned(s, rig, name, v, n, f, uv, w, col, uv2=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata((v + [0, 0, s.pose.lift]).tolist(), [], np.asarray(f).tolist())
    me.materials.append(bpy.data.materials.get(name) or bpy.data.materials.new(name))
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", uv.ravel())
    me.shade_smooth()
    me.normals_split_custom_set_from_vertices(n.tolist())
    a = me.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
    a.data.foreach_set("color", col.ravel())
    me.color_attributes.active_color = a
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.parent = rig
    ob.modifiers.new("Armature", "ARMATURE").object = rig
    for b, bone in enumerate(B.NAMES):
        P_group(ob, bone, w[:, b])
    return ob


def P_group(ob, name, values):
    idx = np.nonzero(values > 0)[0]
    if len(idx):
        g = ob.vertex_groups.new(name=name)
        for i in idx:
            g.add([int(i)], float(values[i]), "REPLACE")


def joined(s, rig, name, parts):
    base, got = 0, {k: [] for k in "vnfuwc"}
    for m in parts:
        for k, a in zip("vnfuwc", (m.lv, m.ln, m.lf + base, m.uv, m.w, np.stack([m.sky, m.sky, m.sky, np.ones(len(m.lv))], 1))):
            got[k].append(a)
        base += len(m.lv)
    return skinned(s, rig, name, *(np.concatenate(got[k]) for k in "vnfuwc"))


def hair_object(s, rig):
    base, got = 0, {k: [] for k in "vnfuwc"}
    for v, n, uv, up, colour, f, root in s.locks:
        gap = np.maximum(H.head(v), 0)
        shade = np.clip(.58 + gap / .020, .58, 1) * (.78 + .22 * up)
        head = s.pose.carry("Head", v)
        for k, a in zip("vnfuwc", (head, n @ s.pose.W["Head"].T, f + base, uv[f], face.weights(root),
            np.column_stack([np.sqrt(np.clip(colour, 0, 1)), shade]))):
            got[k].append(a)
        base += len(v)
    return skinned(s, rig, "Hair", *(np.concatenate(got[k]) for k in "vnfuwc"))


def export(path, rig, meshes):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [rig] + meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE",
            "MESH"}, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=False, use_mesh_modifiers=False, mesh_smooth_type="FACE", use_triangles=True, use_tspace=False,
        colors_type="LINEAR",
        add_leaf_bones=False, use_armature_deform_only=False, armature_nodetype="NULL",
        primary_bone_axis="Y", secondary_bone_axis="X", bake_anim=False,
        use_custom_props=False, path_mode="AUTO")
