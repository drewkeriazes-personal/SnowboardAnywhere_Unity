"""
Build the modelled rider from nothing: every part meshed from its signed distance shape (rider_parts.py),
decimated to its triangle budget, skinned to RiderRig's 18 bones, its vertex colour baked (R sway mask, G 1 - AO), then
saved as a .blend and exported to FBX for Unity.

    blender --background --factory-startup --python tools/rider_model/build_rider.py

Outputs (paths from the repo root):
    unity/Assets/Game/Rider/Model/Rider.fbx            the rider for Unity (armature `Rider`, meshes Rider_Head, _Torso, _Limbs)
    unity/Assets/Game/Rider/Model/Source~/Rider.blend  the editable scene; the `~` folder keeps Unity from importing it
                                                       itself (Unity converts a .blend through Blender when it is installed)
"""
import json
import math
import os
import sys
import time

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rider_parts as R  # noqa: E402
import sdf  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
MODEL_DIR = os.path.join(REPO, "unity", "Assets", "Game", "Rider", "Model")
BLEND = os.path.join(MODEL_DIR, "Source~", "Rider.blend")
FBX = os.path.join(MODEL_DIR, "Rider.fbx")
OBJECTS = ["Rider_Head", "Rider_Torso", "Rider_Limbs"]


def clear_scene():
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.armatures, bpy.data.cameras,
                 bpy.data.lights, bpy.data.collections):
        for item in list(coll):
            coll.remove(item)


def mesh_data(me):
    v = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", v)
    faces = [tuple(p.vertices) for p in me.polygons]
    return v.reshape(-1, 3), faces


def decimate(verts, quads, target_tris):
    """collapse-decimate (mirrored in x) to about `target_tris` triangles; returns (verts, faces)"""
    me = bpy.data.meshes.new("tmp")
    me.from_pydata(verts.tolist(), [], quads.tolist())
    me.validate()
    ob = bpy.data.objects.new("tmp", me)
    bpy.context.scene.collection.objects.link(ob)
    tris = 2 * len(me.polygons)
    mod = ob.modifiers.new("decimate", "DECIMATE")
    mod.ratio = min(1.0, target_tris / tris)
    mod.use_symmetry = True
    mod.symmetry_axis = "X"
    out = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    v, f = mesh_data(out)
    bpy.data.meshes.remove(out)
    # rebuilt from the face lists first: the decimator can leave two edges on one vertex pair, which hide a fin
    me = bpy.data.meshes.new("tmp")
    me.from_pydata(v.tolist(), [], f)
    clean(me)
    v, f = mesh_data(me)
    bpy.data.meshes.remove(me)
    return v, f


def clean(me):
    """
    after decimation: drop degenerate faces, collapse the slivers folded back over their neighbours, drop the fins
    (three or more faces on one edge) where a thin rim or the mirror plane collapsed, then make the winding consistent
    """
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges[:])
    for _ in range(4):  # a face turned back over its neighbours (the collapse folded a flat or thin spot): collapse it
        bm.normal_update()
        folded = [f for f in bm.faces if _folded(f)]
        if not folded:
            break
        edges = {min(f.edges, key=lambda e: e.calc_length()) for f in folded if f.is_valid}
        bmesh.ops.collapse(bm, edges=[e for e in edges if e.is_valid], uvs=False)
        bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges[:])
    while True:  # a fin (three or more faces on an edge, from the mirrored collapse): drop its smallest face
        bad = next((e for e in bm.edges if len(e.link_faces) > 2), None)
        if bad is None:
            break
        bmesh.ops.delete(bm, geom=[min(bad.link_faces, key=lambda f: f.calc_area())], context="FACES")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()


def _folded(f):
    around = Vector()
    for e in f.edges:
        for g in e.link_faces:
            if g is not f:
                around += g.normal * g.calc_area()
    return around.length > 0 and f.normal.dot(around.normalized()) < -0.3


def trim(verts, quads, hidden):
    """drop the quads whose corners are all hidden, and the vertices left unused"""
    keep = ~hidden[quads].all(axis=1)
    quads = quads[keep]
    used = np.zeros(len(verts), dtype=bool)
    used[quads.ravel()] = True
    remap = -np.ones(len(verts), dtype=np.int64)
    remap[used] = np.arange(used.sum())
    return verts[used], remap[quads]


def build_part(name):
    shape, lo, hi, h, tris, obj, slot, weights, sway = R.PARTS[name]
    t = time.time()
    v, q = sdf.surface_nets(shape(), lo, hi, h)
    if name == "head_skin":
        v, q = trim(v, q, R.hidden_by_gear(v))
    v, f = decimate(v, q, tris)
    w = R.limit(weights(v))
    print(f"  {name}: {len(f)} faces after decimation ({time.time() - t:.1f}s)", flush=True)
    return dict(name=name, verts=v, faces=f, weights=w, sway=sway(v), obj=obj, slot=slot)


def material(slot):
    hexv, rough, metal = R.COLOURS[slot]
    m = bpy.data.materials.new(slot)
    srgb = [((hexv >> s) & 255) / 255 for s in (16, 8, 0)]
    lin = [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in srgb]
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*lin, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*lin, 1.0)
    return m


def build_armature(coll):
    arm = bpy.data.armatures.new("Rider")
    ob = bpy.data.objects.new("Rider", arm)
    coll.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob]):
        assert bpy.ops.object.mode_set(mode="EDIT") == {"FINISHED"}
        ebs = []
        for i, name in enumerate(R.BONES):
            eb = arm.edit_bones.new(name)
            eb.head = Vector(R.J[i])
            eb.tail = Vector(R.J[i] + bone_tail(i))
            eb.roll = 0.0
            if R.PARENT[i] is not None:
                eb.parent = ebs[R.PARENT[i]]
            eb.use_connect = False
            ebs.append(eb)
        bpy.ops.object.mode_set(mode="OBJECT")
    return ob


def bone_tail(i):
    """each bone points at its child joint (the spine, limbs), the head up, the hands down, the feet to the toes"""
    name = R.BONES[i]
    child = {"Hips": "Spine", "Spine": "Spine1", "Spine1": "Spine2", "Spine2": "Neck", "Neck": "Head",
             "LeftArm": "LeftForeArm", "LeftForeArm": "LeftHand", "RightArm": "RightForeArm",
             "RightForeArm": "RightHand", "LeftUpLeg": "LeftLeg", "LeftLeg": "LeftFoot", "RightUpLeg": "RightLeg",
             "RightLeg": "RightFoot"}.get(name)
    if child:
        return R.J[R.B[child]] - R.J[i]
    return {"Head": np.array([0, 0, 0.2]), "LeftHand": np.array([0, 0, -0.12]), "RightHand": np.array([0, 0, -0.12]),
            "LeftFoot": np.array([0, -0.16, -0.07]), "RightFoot": np.array([0, -0.16, -0.07])}[name]


def build_object(name, parts, rig, coll, mats):
    slots = [s for s in R.SLOTS if any(p["slot"] == s for p in parts)]
    verts, faces, mat_idx, weights, sway = [], [], [], [], []
    base = 0
    for p in parts:
        verts.append(p["verts"])
        faces += [tuple(i + base for i in f) for f in p["faces"]]
        mat_idx += [slots.index(p["slot"])] * len(p["faces"])
        weights.append(p["weights"])
        sway.append(p["sway"])
        base += len(p["verts"])
    verts, weights, sway = np.concatenate(verts), np.concatenate(weights), np.concatenate(sway)
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts.tolist(), [], faces)
    me.validate()
    me.polygons.foreach_set("material_index", mat_idx)
    for s in slots:
        me.materials.append(mats[s])
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(62))
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    ob.parent = rig
    ob.modifiers.new("Armature", "ARMATURE").object = rig
    for b, bone in enumerate(R.BONES):
        idx = np.nonzero(weights[:, b] > 0)[0]
        if len(idx) == 0:
            continue
        vg = ob.vertex_groups.new(name=bone)
        for i in idx:
            vg.add([int(i)], float(weights[i, b]), "REPLACE")
    return ob, sway


def bake_colours(objs_sway, rays=48, reach=0.25):
    """R = the sway mask, G = 1 - ambient occlusion from rays against the whole rider in the bind pose"""
    all_v, all_f, base = [], [], 0
    for ob, _ in objs_sway:
        me = ob.data
        all_v += [tuple(v.co) for v in me.vertices]
        all_f += [tuple(i + base for i in p.vertices) for p in me.polygons]
        base += len(me.vertices)
    bvh = BVHTree.FromPolygons(all_v, all_f)
    k = np.arange(rays) + 0.5
    phi = k * math.pi * (3 - math.sqrt(5))
    cz = np.sqrt(1 - k / rays)  # cosine-weighted hemisphere
    rr = np.sqrt(k / rays)
    local = np.stack([rr * np.cos(phi), rr * np.sin(phi), cz], axis=1)
    for ob, sway in objs_sway:
        me = ob.data
        nrm = np.empty(len(me.vertices) * 3)
        me.vertices.foreach_get("normal", nrm)
        nrm = nrm.reshape(-1, 3)
        occ = np.zeros(len(me.vertices))
        for i, v in enumerate(me.vertices):
            n = Vector(nrm[i])
            t = n.orthogonal().normalized()
            bt = n.cross(t)
            o = v.co + n * 0.002
            hit = 0.0
            for lx, ly, lz in local:
                d = t * lx + bt * ly + n * lz
                loc, _, _, dist = bvh.ray_cast(o, d, reach)
                if loc is not None:
                    hit += 1 - dist / reach * 0.5
            occ[i] = hit / rays
        ao = np.clip(1 - 1.1 * occ, 0.15, 1.0)
        col = np.stack([sway, ao, np.zeros_like(ao), np.ones_like(ao)], axis=1)
        attr = me.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
        attr.data.foreach_set("color", col.ravel())
        me.color_attributes.active_color = attr
        me.color_attributes.render_color_index = 0


def build_body(coll, rig, mats):
    v, q = sdf.surface_nets(R.body(), (-0.27, -0.24, -0.05), (0.27, 0.16, 1.86), 0.008)
    v, f = decimate(v, q, 5000)
    w = R.limit(R.w_body(v))
    ob, _ = build_object("Body", [dict(verts=v, faces=f, weights=w, sway=np.zeros(len(v)), slot="Skin")],
                         rig, coll, mats)
    ob.hide_render = True
    ob.hide_set(True)
    return ob


def export_fbx(rig, meshes):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in [rig] + meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    res = bpy.ops.export_scene.fbx(
        filepath=FBX, use_selection=True, object_types={"ARMATURE", "MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=False, use_mesh_modifiers=False, mesh_smooth_type="FACE",
        use_triangles=True, use_tspace=False, colors_type="LINEAR", add_leaf_bones=False,
        use_armature_deform_only=True, armature_nodetype="NULL", primary_bone_axis="Y", secondary_bone_axis="X",
        bake_anim=False, use_custom_props=False, path_mode="AUTO")
    return res


def main():
    t0 = time.time()
    clear_scene()
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    rider_coll = bpy.data.collections.new("Rider")
    ref_coll = bpy.data.collections.new("Reference")
    scene.collection.children.link(rider_coll)
    scene.collection.children.link(ref_coll)
    mats = {s: material(s) for s in R.SLOTS}
    rig = build_armature(rider_coll)
    print("meshing parts", flush=True)
    parts = [build_part(n) for n in R.PARTS]
    objs = []
    for name in OBJECTS:
        objs.append(build_object(name, [p for p in parts if p["obj"] == name], rig, rider_coll, mats))
    print(f"baking colours ({time.time() - t0:.0f}s)", flush=True)
    bake_colours(objs)
    build_body(ref_coll, rig, mats)
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    meshes = [o for o, _ in objs]
    fbx = export_fbx(rig, meshes)
    bpy.context.preferences.filepaths.save_version = 0  # no Rider.blend1 backup beside it
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    poke = R.poke_through({p["name"]: p["verts"] for p in parts})
    tri = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes}
    per_part = {p["name"]: sum(len(f) - 2 for f in p["faces"]) for p in parts}
    print("@@JSON@@" + json.dumps(dict(ok=True, fbx=str(fbx), tris=tri, total=sum(tri.values()), parts=per_part, poke_through=poke,
                                       seconds=round(time.time() - t0))))


main()
