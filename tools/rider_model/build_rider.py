"""
Build the modelled rider from nothing: every part meshed from its signed distance shape (garments.py), decimated to its
triangle budget, skinned to RiderRig's 18 bones, its vertex colour baked, its cloth chain shares written, the knee and
hip correctives added, a low detail copy made, then saved as a .blend and exported to FBX for Unity.

    blender --background --factory-startup --python tools/rider_model/build_rider.py

Outputs (paths from the repo root):
    unity/Assets/Game/Rider/Model/Rider_v3.fbx         the rider for Unity: armature `Rider` (the 18 bones); one mesh per
                                                       garment (Rider_Skin, _Helmet, _Goggles, _Jacket, _Gloves, _Pants,
                                                       _Boots), the variants (Rider_Beanie for the helmet, Rider_Mitts for
                                                       the gloves) and Rider_LOD1, the whole default rider in one mesh;
                                                       Binding, the snowboard binding (unskinned, its frame binding.py's)
    unity/Assets/Game/Rider/Model/Source~/Rider_v3.blend  the editable scene; the `~` folder keeps Unity from importing it
                                                       itself (Unity converts a .blend through Blender when it is installed)

Per vertex, for the game:
    colour R  wind sway mask (0 still, 1 free)          colour G  1 - ambient occlusion
    colour B  cloth chain region / 8: 0 none, 1 HemFront, 2 HemBack, 3 HemLeft, 4 HemRight (the larger quadrant; split
              the share between the two nearest quadrant chains by cos^2 and sin^2 of the angle round the hips, as
              RigMesh.Flap does), 5 CuffLeft, 6 CuffRight, 7 Hood
    UV "Cloth" (the only UV set, so Unity's uv0): u = the share of weight for the chain (scale the bone weights by
              1 - u), v = how far along the chain (0 the pivot, 1 the free edge). Chain vertices carry at most two of
              the 18 bones, leaving two slots for the chain's bones.
    shape keys Knee_L, Knee_R, Hip_L, Hip_R: correctives, driven as correctives.py says.
"""
import json
import math
import os
import sys
import time

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import correctives  # noqa: E402
import rider_parts as R  # noqa: E402
import binding as B  # noqa: E402
import sdf  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
MODEL_DIR = os.path.join(REPO, "unity", "Assets", "Game", "Rider", "Model")
VERSION = "v3"  # every model version stays in the game as a setting: README.md says which commit rebuilds the others
BLEND = os.path.join(MODEL_DIR, "Source~", f"Rider_{VERSION}.blend")
FBX = os.path.join(MODEL_DIR, f"Rider_{VERSION}.fbx")
OBJECTS = list(dict.fromkeys(spec[5] for spec in R.PARTS.values()))
DEFAULT = [o for o in OBJECTS if o not in R.VARIANTS]
LOD1 = ("Rider_LOD1", 2800)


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
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    # the small holes a dropped fin leaves (a cut-open edge such as the trimmed neck is a much longer loop)
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=8)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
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
    shape, lo, hi, h, tris, obj, slot, weights, sway, cloth = R.PARTS[name]
    t = time.time()
    v, q = sdf.surface_nets(shape(), lo, hi, h)
    if name == "head_skin":
        v, q = trim(v, q, R.hidden_by_gear(v))
    v, f = decimate(v, q, tris)
    groups, along = cloth(v)
    share = sum(groups.values()) if groups else np.zeros(len(v))
    w = R.limit(weights(v), np.where(share > 0, 2, 4))
    print(f"  {name}: {len(f)} faces after decimation ({time.time() - t:.1f}s)", flush=True)
    slots = np.full(len(f), slot, dtype=object)
    if name in R.ACCENTS:
        slots[R.ACCENTS[name](np.array([v[list(face)].mean(axis=0) for face in f]))] = R.ACCENT_SLOT
    return dict(name=name, verts=v, faces=f, weights=w, sway=sway(v), obj=obj, slots=slots, cloth=groups, share=share,
                along=along, darken=np.full(len(v), R.DARKEN.get(name, 1.0)))


def material(slot, spec=None):
    hexv, rough, metal = spec or R.COLOURS[slot]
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
    """one skinned mesh from `parts`; returns it with its per-vertex data for the colour bake"""
    slots = [s for s in R.SLOTS if any(s in p["slots"] for p in parts)]
    faces, mat_idx, base = [], [], 0
    for p in parts:
        faces += [tuple(i + base for i in f) for f in p["faces"]]
        mat_idx += [slots.index(s) for s in p["slots"]]
        base += len(p["verts"])
    cat = lambda key: np.concatenate([p[key] for p in parts])
    verts, weights = cat("verts"), cat("weights")
    n = len(verts)
    cloth = {g: np.concatenate([p["cloth"].get(g, np.zeros(len(p["verts"]))) for p in parts]) for g in R.CLOTH_GROUPS}
    cloth = {g: v for g, v in cloth.items() if v.any()}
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
        _group(ob, bone, weights[:, b])
    for g, v in cloth.items():  # not bones: the FBX leaves them out; they are for reading and painting in Blender
        _group(ob, g, v)
    share, along = cat("share"), cat("along")
    uv = me.uv_layers.new(name="Cloth")
    vi = np.empty(len(me.loops), dtype=np.int64)
    me.loops.foreach_get("vertex_index", vi)
    uv.data.foreach_set("uv", np.stack([share[vi], along[vi]], axis=1).ravel())
    region = np.zeros(n)
    if cloth:
        stack = np.stack([cloth.get(g, np.zeros(n)) for g in R.CLOTH_GROUPS], axis=1)
        region = np.where(stack.max(axis=1) > 0, stack.argmax(axis=1) + 1, 0)
    return ob, dict(sway=cat("sway"), darken=cat("darken"), region=region)


def _group(ob, name, values):
    idx = np.nonzero(values > 0)[0]
    if len(idx) == 0:
        return
    vg = ob.vertex_groups.new(name=name)
    for i in idx:
        vg.add([int(i)], float(values[i]), "REPLACE")


def _bvh(objs):
    all_v, all_f, base = [], [], 0
    for ob in objs:
        me = ob.data
        all_v += [tuple(v.co) for v in me.vertices]
        all_f += [tuple(i + base for i in p.vertices) for p in me.polygons]
        base += len(me.vertices)
    return BVHTree.FromPolygons(all_v, all_f)


def bake_colours(built, rays=48, reach=0.25):
    """
    R = the sway mask, G = 1 - ambient occlusion from rays against the default rider in the bind pose (a variant
    against the default rider with it in place of the piece it replaces), times the part's darkening; B = cloth region
    """
    default = [ob for ob, _ in built if ob.name not in R.VARIANTS]
    trees = {None: _bvh(default)}
    for var, replaced in R.VARIANTS.items():
        trees[var] = _bvh([o for o in default if o.name != replaced] + [ob for ob, _ in built if ob.name == var])
    k = np.arange(rays) + 0.5
    phi = k * math.pi * (3 - math.sqrt(5))
    cz = np.sqrt(1 - k / rays)  # cosine-weighted hemisphere
    rr = np.sqrt(k / rays)
    local = np.stack([rr * np.cos(phi), rr * np.sin(phi), cz], axis=1)
    for ob, data in built:
        bvh = trees.get(ob.name, trees[None])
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
        ao = np.clip(1 - 1.1 * occ, 0.15, 1.0) * data["darken"]
        col = np.stack([data["sway"], ao, data["region"] / 8.0, np.ones_like(ao)], axis=1)
        attr = me.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
        attr.data.foreach_set("color", col.ravel())
        me.color_attributes.active_color = attr
        me.color_attributes.render_color_index = 0


def build_lod(objs, coll, name, target):
    """the default rider joined into one mesh and collapsed to about `target` triangles, its weights limited again"""
    copies = []
    for ob in objs:
        c = ob.copy()
        c.data = ob.data.copy()
        coll.objects.link(c)
        copies.append(c)
    with bpy.context.temp_override(active_object=copies[0], selected_editable_objects=copies, object=copies[0]):
        bpy.ops.object.join()
    lod = copies[0]
    lod.name = lod.data.name = name
    tris = sum(len(p.vertices) - 2 for p in lod.data.polygons)
    arm = next(m for m in lod.modifiers if m.type == "ARMATURE")
    mod = lod.modifiers.new("decimate", "DECIMATE")
    mod.ratio, mod.use_symmetry, mod.symmetry_axis = target / tris, True, "X"
    with bpy.context.temp_override(object=lod, active_object=lod):
        bpy.ops.object.modifier_move_to_index(modifier=mod.name, index=0)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    clean(lod.data)
    _sink(lod.data, "Goggles", 0.002)  # collapsed this far the lens can meet its rim: set it a little further back
    bones = {g.index: R.B[g.name] for g in lod.vertex_groups if g.name in R.B}
    w = np.zeros((len(lod.data.vertices), len(R.BONES)))
    for v in lod.data.vertices:
        for g in v.groups:
            if g.group in bones:
                w[v.index, bones[g.group]] = g.weight
    uv = np.empty(len(lod.data.loops) * 2)
    lod.data.uv_layers["Cloth"].data.foreach_get("uv", uv)
    vi = np.empty(len(lod.data.loops), dtype=np.int64)
    lod.data.loops.foreach_get("vertex_index", vi)
    share = np.zeros(len(w))
    share[vi] = uv.reshape(-1, 2)[:, 0]
    w = R.limit(w, np.where(share > 0, 2, 4))
    for g in [g for g in lod.vertex_groups if g.name in R.B]:
        lod.vertex_groups.remove(g)
    for b, bone in enumerate(R.BONES):
        _group(lod, bone, w[:, b])
    assert arm.object is not None
    return lod


def _sink(me, slot, depth):
    """move the vertices of one material slot `depth` (m) in along their normals"""
    k = [m.name for m in me.materials].index(slot)
    idx = {i for p in me.polygons if p.material_index == k for i in p.vertices}
    for i in idx:
        v = me.vertices[i]
        v.co = v.co - v.normal * depth


def goggle_clearance(rig, skin):
    """R.goggles_on_face on the skinned face, at rest and with the head turned and tipped (the goggles ride the head)"""
    out = {}
    for name, turn in (("rest", None), ("head_turned", ("Z", 55.0, "X", -25.0))):
        correctives._rest_pose(rig)
        if turn:
            correctives._bend(rig, "Neck", turn[0], turn[1] * 0.4)
            pb = rig.pose.bones["Head"]
            rest = pb.bone.matrix_local.to_3x3()
            world = Matrix.Rotation(math.radians(turn[1] * 0.6), 3, turn[0]) @ Matrix.Rotation(math.radians(turn[3]), 3, turn[2])
            pb.rotation_quaternion = (rest.transposed() @ world @ rest).to_quaternion()
        co = correctives._evaluated(skin)
        head = rig.pose.bones["Head"]
        back = np.array((head.matrix @ head.bone.matrix_local.inverted()).inverted())
        co = co @ back[:3, :3].T + back[:3, 3]
        out[name] = R.goggles_on_face(co)
    correctives._rest_pose(rig)
    return out


def build_body(coll, rig, mats):
    v, q = sdf.surface_nets(R.G.body(R.J), (-0.27, -0.24, -0.05), (0.27, 0.16, 1.86), 0.008)
    v, f = decimate(v, q, 5000)
    zero = np.zeros(len(v))
    ob, _ = build_object("Body", [dict(verts=v, faces=f, weights=R.limit(R.w_body(v)), sway=zero, slots=["Skin"] * len(f), cloth={},
                                       share=zero, along=zero, darken=zero + 1)], rig, coll, mats)
    ob.hide_render = True
    ob.hide_set(True)
    return ob


def build_binding(coll):
    """the binding: meshed in (z, x, y) so the decimator's x mirror is the binding's symmetry along the board"""
    f = B.shape()
    lo, hi = B.BOX
    v, q = sdf.surface_nets(lambda p: f(p[:, [1, 2, 0]]), (lo[2], lo[0], lo[1]), (hi[2], hi[0], hi[1]), B.CELL)
    v, faces = decimate(v, q, B.TRIS)
    u = v[:, [1, 2, 0]]
    centre = np.array([u[list(f)].mean(axis=0) for f in faces])
    near = np.stack([B.regions()[s](centre) for s in B.SLOTS], axis=1).argmin(axis=1)
    blender = np.stack([-u[:, 0], -u[:, 2], u[:, 1]], axis=1).tolist()
    me = bpy.data.meshes.new("Binding")
    me.from_pydata(blender, [], [tuple(f) for f in faces])
    clean(me)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    tree = BVHTree.FromPolygons(blender, [tuple(f) for f in faces])
    for face in bm.faces:  # clean() may renumber faces: each takes the region of the original face it lies on
        face.material_index = int(near[tree.find_nearest(face.calc_center_median())[2]])
    bm.to_mesh(me)
    bm.free()
    for s in B.SLOTS:
        hexv, rough, metal = B.COLOURS[s]
        me.materials.append(material(s, (hexv, rough, metal)))
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(50))
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    straps = np.zeros(len(co), dtype=bool)  # only the straps' slot darkens: the highback's hinges sit by the buckles
    for poly in me.polygons:
        if poly.material_index == B.SLOTS.index("BindingStraps"):
            straps[list(poly.vertices)] = True
    near = B.ratchets(np.stack([-co[:, 0], co[:, 2], -co[:, 1]], axis=1)) < 0.003
    g = np.where(near & straps, B.DARK, 1.0)
    attr = me.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
    attr.data.foreach_set("color", np.stack([np.zeros_like(g), g, np.zeros_like(g), np.ones_like(g)], axis=1).ravel())
    me.color_attributes.active_color = attr
    ob = bpy.data.objects.new("Binding", me)
    coll.objects.link(ob)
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
    built = [build_object(name, [p for p in parts if p["obj"] == name], rig, rider_coll, mats) for name in OBJECTS]
    print(f"baking colours ({time.time() - t0:.0f}s)", flush=True)
    bake_colours(built)
    meshes = [o for o, _ in built]
    lod = build_lod([o for o in meshes if o.name in DEFAULT], rider_coll, *LOD1)
    print(f"correctives ({time.time() - t0:.0f}s)", flush=True)
    keys = correctives.add(rig, meshes)
    face = goggle_clearance(rig, next(o for o in meshes if o.name == "Rider_Skin"))
    build_body(ref_coll, rig, mats)
    binding = build_binding(rider_coll)
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    fbx = export_fbx(rig, meshes + [lod, binding])
    for o in meshes + [lod, binding]:  # the .blend opens on the default rider; the variants, LOD and binding a click away
        if o.name in R.VARIANTS or o is lod or o is binding:
            o.hide_render = True
            o.hide_set(True)
    bpy.context.preferences.filepaths.save_version = 0  # no .blend1 backup beside it
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    tri = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes + [lod, binding]}
    per_part = {p["name"]: sum(len(f) - 2 for f in p["faces"]) for p in parts}
    print("@@JSON@@" + json.dumps(dict(
        ok=True, fbx=str(fbx), tris=tri, default_total=sum(tri[o] for o in DEFAULT), parts=per_part, keys=keys,
        poke_through=R.poke_through({p["name"]: p["verts"] for p in parts}), skin_in_goggles=face,
        pole_grip={n: R.pole_grip(getattr(R.G, n)) for n in ("gloves", "mitts")}, seconds=round(time.time() - t0))))


main()
