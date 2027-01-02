"""
Build the modelled rider from nothing: the clothes cut and draped (cloth_cut.py, drape.py), the hard kit modelled
(kit_shapes.py), each piece's fine mesh baked onto a light one in a single texture set (kit_atlas.py), all of it skinned
to RiderRig's 20 bones with its cloth chain shares, the hands' keys and a far copy, then saved and exported for Unity.

    blender --background --factory-startup --python tools/rider_model/build_rider.py [-- --quick] [--drape file.npz]

`--quick` bakes coarser and leaves the FBX alone; `--drape` keeps the draped cloth in a file (the drape takes minutes).

Outputs (paths from the repo root):
    unity/Assets/Game/Rider/Model/Rider_v4.fbx         the rider for Unity: armature `Rider` (the 20 bones); one mesh per
                                                       garment (Rider_Skin, _Helmet, _Goggles, _Jacket, _Gloves, _Pants,
                                                       _Boots), the variants (Rider_Beanie for the helmet, Rider_Mitts for
                                                       the gloves) and Rider_LOD1, the whole default rider in one mesh;
                                                       Binding, the snowboard binding (unskinned, its frame binding.py's)
    unity/Assets/Game/Rider/Model/RiderKit_*.png       the texture set (kit_bake.py says what each channel is)
    unity/Assets/Game/Rider/Model/Source~/Rider_v4.blend  the editable scene; the `~` folder keeps Unity from importing it
                                                       itself (Unity converts a .blend through Blender when it is installed)

Per vertex, for the game:
    colour R  wind sway mask (0 still, 1 free)          colour G  1 - ambient occlusion (the far copy's, and the crowd's)
    colour B  cloth chain region / 8: 0 none, 1 HemFront, 2 HemBack, 3 HemLeft, 4 HemRight (the larger quadrant; split
              the share between the two nearest quadrant chains by cos^2 and sin^2 of the angle round the hips, as
              RigMesh.Flap does), 5 CuffLeft, 6 CuffRight, 7 Hood
    UV0 "UVMap": the texture set. UV1 "Cloth": u = the share of weight for the chain (scale the bone weights by 1 - u),
              v = how far along the chain (0 the pivot, 1 the free edge). Chain vertices carry at most two of the 20
              bones, so two are left for the chain's segments.
"""
import json
import os
import sys
import time

import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import binding as B  # noqa: E402
import cloth_cut as C  # noqa: E402
import grip  # noqa: E402
import hem  # noqa: E402
import drape as D  # noqa: E402
import kit_atlas  # noqa: E402
import kit_bake as T  # noqa: E402
import kit_paint  # noqa: E402
import kit_pieces as P  # noqa: E402
import kit_shapes as K  # noqa: E402
import rider_parts as R  # noqa: E402
import sdf  # noqa: E402
import spread  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
MODEL_DIR = os.path.join(REPO, "unity", "Assets", "Game", "Rider", "Model")
VERSION = "v4"
BLEND = os.path.join(MODEL_DIR, "Source~", f"Rider_{VERSION}.blend")
FBX = os.path.join(MODEL_DIR, f"Rider_{VERSION}.fbx")
SIZE = 2048
# the jacket as it hangs, kept so a change to the pants or the body does not lay all its folds anew: delete it to drape it again
JACKET = os.path.join(os.path.dirname(os.path.abspath(__file__)), "jacket_drape.npz")


def clear_scene():
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.armatures, bpy.data.cameras,
                 bpy.data.lights, bpy.data.collections):
        for item in list(coll):
            coll.remove(item)


def drapes(cache):
    """{garment: (pattern, quads, riding vertices)}, from the file `cache` when it is there"""
    if cache and os.path.exists(cache):
        d = np.load(cache)
        return {k: tuple(d[k + i] for i in "pqr") for k in ("pants", "jacket")}
    body = C.manikin_mesh()
    v, q = sdf.surface_nets(sdf.both_sides(K.boot_worn), (-0.18, -0.24, -0.04), (0.18, 0.12, 0.31), 0.008)
    boots = (v, q, R.limit(R.w_boots(v)))
    pv, pq = C.pants_sheet()
    pw = spread.weights(R.limit(R.w_pants(pv)))
    pin = np.maximum(R.smoothstep(0.98, 1.01, pv[:, 2]), 0.5 * (pv[:, 2] < C.leg_hem(pv) + 0.012))
    pants, pr = D.drape("pants", pv, pq, pw, pin, [body, boots], grow=C.pants_ease(pv), sewn=D.sewn_pose(), weight=0.3, bend=34.0)
    through = C.inside(pr, D.skins(D.riding_pose()))
    assert through < .01, f"the body stands {through * 100:.0f} cm through the pants: they need more ease there"
    jv, jq = C.jacket_sheet()
    if not os.path.exists(JACKET):
        pin = np.maximum(R.smoothstep(-0.022, -0.006, C.neck_cut(jv)), 0.85 * (C.on_arm(C.left(jv))[:, 0] > C.CUFF_AT - 0.012))
        flap = R.smoothstep(0.045, 0.030, np.abs(jv[:, 0] - 0.01)) * (jv[:, 1] < -0.03)
        hems = np.maximum(jv[:, 2] < C.HEM + 0.028, C.on_arm(C.left(jv))[:, 0] > C.CUFF_AT - 0.03)
        _, jr = D.drape("jacket", jv, jq, C.w_jacket(jv), pin, [body, (pants, pq, pw)], grow=0.024, stiff=np.maximum(flap, 0.9 * hems))
        np.savez_compressed(JACKET, riding=jr.astype(np.float32))
    jr = np.load(JACKET)["riding"].astype(float)
    assert len(jr) == len(jv), f"{JACKET} is of another cut: delete it"
    out = {"pants": (pv, pq, pr), "jacket": (jv, jq, jr)}
    if cache:
        np.savez(cache, **{k + i: a for k, t in out.items() for i, a in zip("pqr", t)})
    return out


def make(cache):
    """every piece's fine and light mesh"""
    m, cloths, out = D.skins(D.riding_pose()), drapes(cache), []
    for p in P.pieces():
        t = time.time()
        if p.name in cloths:
            pattern, quads, riding = cloths[p.name]
            if p.name == "pants":
                w = spread.weights(R.limit(p.weights(pattern)))
                bind = D.unmoved(C.calmed(pattern, quads, riding), w, m)
                riding = D.moved(C.stood_legs(pattern, quads, bind), w, m)
            else:
                riding = C.calmed_hem(pattern, quads, riding)
            made = P.cloth(p, pattern, quads, riding, kit_paint.pants_relief if p.name == "pants" else None, m)
            P.turn_in(made, P.edge_pants if p.name == "pants" else P.edge_jacket, m)
        else:
            made = P.solid(p, m)
        made.rest_normals(m)
        print(f"  {p.name}: {len(made.hf)} fine, {len(made.lf)} light ({time.time() - t:.0f}s)", flush=True)
        out.append(made)
    lay_hem(out, m)
    return out


def lay_hem(mades, m):
    by = {x.piece.name: x for x in mades}
    P.tuck_under(by["pants"])
    hem.lay_over(by["jacket"], by["pants"], P.trunk(by["jacket"].lp))
    by["jacket"].rest_normals(m)
    return mades


def material(slot, colour=None):
    m = bpy.data.materials.new(slot)
    c = [((colour or R.COLOURS[slot]) >> s & 255) / 255 for s in (16, 8, 0)]
    m.diffuse_color = (*[x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c], 1.0)
    return m


def build_armature(coll):
    arm = bpy.data.armatures.new("Rider")
    ob = bpy.data.objects.new("Rider", arm)
    coll.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    with bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob]):
        assert bpy.ops.object.mode_set(mode="EDIT") == {"FINISHED"}
        ebs = {}
        for i in R.ORDER:
            name = R.BONES[i]
            eb = arm.edit_bones.new(name)
            eb.head = Vector(R.J[i])
            eb.tail = Vector(R.J[i] + bone_tail(i))
            eb.roll = 0.0
            if R.PARENT[i] is not None:
                eb.parent = ebs[R.PARENT[i]]
            eb.use_connect = False
            ebs[i] = eb
        bpy.ops.object.mode_set(mode="OBJECT")
    return ob


def bone_tail(i):
    """each bone points at its child joint (the spine, limbs), the head up, the hands down, the feet to the toes"""
    name = R.BONES[i]
    child = {"Hips": "Spine", "Spine": "Spine1", "Spine1": "Spine2", "Spine2": "Neck", "Neck": "Head", "LeftShoulder": "LeftArm", "RightShoulder": "RightArm",
             "LeftArm": "LeftForeArm", "LeftForeArm": "LeftHand", "RightArm": "RightForeArm",
             "RightForeArm": "RightHand", "LeftUpLeg": "LeftLeg", "LeftLeg": "LeftFoot", "RightUpLeg": "RightLeg",
             "RightLeg": "RightFoot"}.get(name)
    if child:
        return R.J[R.B[child]] - R.J[i]
    return {"Head": np.array([0, 0, 0.2]), "LeftHand": np.array([0, 0, -0.12]), "RightHand": np.array([0, 0, -0.12]),
            "LeftFoot": np.array([0, -0.16, -0.07]), "RightFoot": np.array([0, -0.16, -0.07])}[name]


def sides(made):
    """a piece's arrays for the game: (vertices, normals, faces, uv, weights, pattern) for it and its mirror image"""
    yield made.bind, made.bn, made.lf, made.uv, made.w, made.lp
    if made.piece.mirror:
        flip = np.array([-1.0, 1, 1])
        w = made.lp * flip
        yield made.bind * flip, made.bn * flip, made.lf[:, ::-1], made.uv[:, ::-1], R.limit(made.piece.weights(w)), w


def build_object(name, mades, rig, coll, mats):
    """one skinned mesh from its pieces, with the game's vertex colours and cloth UVs"""
    slots = [s for s in R.SLOTS if any(m.piece.slot == s for m in mades)]
    keys = ("v", "n", "f", "uv", "w", "col", "cloth", "slot")
    got, base = {k: [] for k in keys}, 0
    for m in mades:
        for v, n, f, uv, w, p in sides(m):
            groups, along = m.piece.cloth(p)
            stack = np.stack([groups.get(g, np.zeros(len(p))) for g in R.CLOTH_GROUPS], axis=1)
            region = np.where(stack.max(axis=1) > 0, stack.argmax(axis=1) + 1, 0)
            col = np.stack([m.piece.sway(p), m.sky, region / 8.0, np.ones(len(p))], axis=1)
            for k, a in zip(keys, (v, n, f + base, uv, w, col, np.stack([stack.sum(axis=1), along], axis=1),
                                   np.full(len(f), slots.index(m.piece.slot)))):
                got[k].append(a)
            base += len(v)
    a = {k: np.concatenate(x) for k, x in got.items()}
    me = bpy.data.meshes.new(name)
    me.from_pydata(a["v"].tolist(), [], a["f"].tolist())
    for s in slots:
        me.materials.append(mats[s])
    me.polygons.foreach_set("material_index", a["slot"])
    finish(me, a["n"], a["uv"], a["col"], a["cloth"])
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    ob.parent = rig
    ob.modifiers.new("Armature", "ARMATURE").object = rig
    for b, bone in enumerate(R.BONES):
        _group(ob, bone, a["w"][:, b])
    return ob


def finish(me, normals, uv, col, cloth=None):
    me.uv_layers.new(name="UVMap").data.foreach_set("uv", uv.ravel())
    if cloth is not None:
        vi = np.empty(len(me.loops), dtype=np.int64)
        me.loops.foreach_get("vertex_index", vi)
        me.uv_layers.new(name="Cloth").data.foreach_set("uv", cloth[vi].ravel())
    me.shade_smooth()
    me.normals_split_custom_set_from_vertices(normals.tolist())
    attr = me.color_attributes.new("Color", "FLOAT_COLOR", "POINT")
    attr.data.foreach_set("color", col.ravel())
    me.color_attributes.active_color = attr
    me.color_attributes.render_color_index = 0


def _group(ob, name, values):
    idx = np.nonzero(values > 0)[0]
    if len(idx) == 0:
        return
    vg = ob.vertex_groups.new(name=name)
    for i in idx:
        vg.add([int(i)], float(values[i]), "REPLACE")


def shown(inner, outer, k, turns):
    """how many of the points `k` of a layer have none of the layer over it in front of them, in a pose of `turns`"""
    m = D.skins(turns)
    tree = T.tree(D.moved(outer.bind, spread.weights(outer.w), m), outer.lf)
    v = D.moved(inner.bind, spread.weights(inner.w), m)
    n = T.vertex_normals(v, inner.lf)
    return sum(tree.ray_cast(Vector(v[i]), Vector(n[i]), .12)[0] is None for i in np.nonzero(k)[0])


def checks(mades):
    """layers that show through each other, at rest and in the riding pose: (points not covered, tested)"""
    by, out = {m.piece.name: m for m in mades}, {}
    for inner, outer, lo, hi in (("pants", "jacket", C.HEM + .03, .98), ("boots", "pants", C.LEG_HEM + .02, 9),
                                 ("gloves", "jacket", .972, 9),
                                 ("mitts", "jacket", .972, 9)):
        i, o = by[inner], by[outer]
        k = (i.lp[:, 2] > lo) & (i.lp[:, 2] < hi)
        k[np.unique(i.lf[i.lining])] = False
        out[f"{inner}_in_{outer}"] = [shown(i, o, k, t) for t in ({}, D.riding_pose())] + [int(k.sum())]
    head = by["head"]
    q = K.head_space(head.lp)
    a, _, dz = K.goggle_space(q)
    front = (K.goggle_outline(a, dz) < 0) & (q[:, 1] < 0)
    out["skin_in_goggles"] = int((front & (K.goggle_lens()(head.lp) < 0.0015)).sum())
    out["pole"] = {n: pole_grip(getattr(K, n)()) for n in ("gloves", "mitts")}
    return out


def pole_grip(f, radius=0.0125):
    """
    RiderRig.Pole hangs a 2.5 cm shaft along the hand bone from 3.5 cm under the wrist: the points of its surface that show
    through the hand before it leaves the fist's bottom, how many were tested, and the height where it comes out
    """
    hand = R.J[R.B["LeftHand"]]
    zs = np.arange(hand[2] - 0.035, 0.70, -0.001)
    axis = np.stack([np.full_like(zs, hand[0]), np.zeros_like(zs), zs], axis=1)
    inside = f(axis) < 0
    exit_z = float(zs[np.argmin(inside)]) if not inside.all() else float(zs[-1])
    axis = axis[zs > exit_z + 0.01]  # the last centimetre is where it comes out of the rounded bottom
    a = np.linspace(0, 2 * np.pi, 24, endpoint=False)
    ring = np.stack([radius * np.cos(a), radius * np.sin(a), np.zeros_like(a)], axis=1)
    pts = (axis[:, None] + ring).reshape(-1, 3)
    return int((f(pts) > -0.0005).sum()), len(pts), round(exit_z, 3)


def build_body(coll, rig, mats):
    v, q, w = C.manikin_mesh()
    ob = bpy.data.objects.new("Body", P.mesh_of(v, q))
    coll.objects.link(ob)
    ob.parent = rig
    ob.modifiers.new("Armature", "ARMATURE").object = rig
    for b, bone in enumerate(R.BONES):
        _group(ob, bone, w[:, b])
    ob.hide_render = True
    ob.hide_set(True)


def build_binding(coll, made):
    me = P.mesh_of(made.lv, made.lf)
    me.name = "Binding"
    q = B.own(made.lv[made.lf].mean(axis=1))
    r = B.regions()
    for s in B.SLOTS:
        me.materials.append(material(s, B.COLOURS[s]))
    me.polygons.foreach_set("material_index", np.stack([r[s](q) for s in B.SLOTS], axis=1).argmin(axis=1))
    g = made.sky
    finish(me, made.ln, made.uv, np.stack([0 * g, g, 0 * g, 0 * g + 1], axis=1))
    ob = bpy.data.objects.new("Binding", me)
    coll.objects.link(ob)
    return ob


def export_fbx(rig, meshes, path=FBX):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in [rig] + meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    res = bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=False, use_mesh_modifiers=False, mesh_smooth_type="FACE",
        use_triangles=True, use_tspace=False, colors_type="LINEAR", add_leaf_bones=False,
        use_armature_deform_only=True, armature_nodetype="NULL", primary_bone_axis="Y", secondary_bone_axis="X",
        bake_anim=False, use_custom_props=False, path_mode="AUTO")
    return res


def main():
    t0 = time.time()
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    P.QUICK = "--quick" in args
    cache = args[args.index("--drape") + 1] if "--drape" in args else None
    clear_scene()
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    mades = make(cache)
    density, lining = kit_atlas.pack(mades, SIZE)
    print(f"packed: {density:.0f} texels a metre on the clothes ({time.time() - t0:.0f}s)", flush=True)
    filled = kit_atlas.bake(mades, lining, SIZE, MODEL_DIR, over=1 if P.QUICK else 2, rays=24 if P.QUICK else 48)
    rider_coll, ref_coll = bpy.data.collections.new("Rider"), bpy.data.collections.new("Reference")
    scene.collection.children.link(rider_coll)
    scene.collection.children.link(ref_coll)
    mats = {s: material(s) for s in R.SLOTS}
    rig = build_armature(rider_coll)
    skinned = [m for m in mades if not m.piece.static]
    names = list(dict.fromkeys(m.piece.ob for m in skinned))
    meshes = [build_object(n, [m for m in skinned if m.piece.ob == n], rig, rider_coll, mats) for n in names]
    default = [o for o in meshes if o.name not in R.VARIANTS]
    m = D.skins(D.riding_pose())
    lod = build_object("Rider_LOD1", lay_hem([P.far(x, m) for x in skinned if x.piece.ob not in R.VARIANTS], m), rig, rider_coll, mats)
    grip.add_keys([o for o in meshes if o.name in ("Rider_Gloves", "Rider_Mitts")])
    build_body(ref_coll, rig, mats)
    binding = build_binding(rider_coll, next(m for m in mades if m.piece.static))
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    if not P.QUICK:
        assert export_fbx(rig, meshes + [lod, binding]) == {"FINISHED"}
    for o in meshes + [lod, binding]:  # the .blend opens on the default rider; the variants, LOD and binding a click away
        if o.name in R.VARIANTS or o is lod or o is binding:
            o.hide_render = True
            o.hide_set(True)
    bpy.context.preferences.filepaths.save_version = 0  # no .blend1 backup beside it
    scene["detail_tiles"] = round(SIZE / density / 0.05)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    tri = {o.name: len(o.data.polygons) for o in meshes + [lod, binding]}
    print("@@JSON@@" + json.dumps(dict(tris=tri, default_total=sum(tri[o.name] for o in default), filled=round(filled, 3),
                                       texels_per_m=round(density), detail_tiles=scene["detail_tiles"], checks=checks(mades),
                                       seconds=round(time.time() - t0))))


if __name__ == "__main__":
    main()
