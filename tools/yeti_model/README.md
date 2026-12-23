# Yeti model (Blender, headless)

Builds the yeti (the Outrun monster, the out of bounds yeti, the lodge's guest) and renders it for review. Everything is
code: no sculpt, no photo and no downloaded asset is in him.

```
blender --background --factory-startup --python tools/yeti_model/build_yeti.py
blender --background --factory-startup --python tools/yeti_model/check_mouth.py
blender --background --factory-startup --python tools/yeti_model/render_yeti.py [-- --only name,name --tag r1-]
```

| File | What |
| --- | --- |
| `yeti_shape.py`, `yeti_mouth.py` | his body and his two heads as distance fields: shut (lips sealed, no teeth) and open (its own lips, gums, teeth, tongue) |
| `yeti_rig.py` | the skeleton, whose 18 body bones are where TS's were, and the skin weights |
| `yeti_fur.py`, `yeti_textures.py` | where hair grows, how long, which way and how grey; the lock atlas, the undercoat's strands and the hide's creases |
| `yeti_poses.py` | the game's poses and faces, for the renders. `YetiFace.cs` and `MonsterView.Lodge.cs` carry the same numbers: change both |
| `check_mouth.py` | no hair in the mouth, no tooth through a lip, both eyes whole, at each distance in each pose; exits 1 on a fault |

`build_yeti.py` writes `unity/Assets/Game/Monster/Model/`: `Yeti.fbx`, three textures and `Source~/Yeti.blend` (Unity
skips it). Its docstring says what each vertex carries. The FBX has nine meshes: `Yeti_LOD0` to `2` (always drawn at their
distance) and for each `_Closed` and `_Open`, the head of which the game draws one.

| Triangles | Hide | Undercoat | Locks | Head shut | Head open |
| --- | --- | --- | --- | --- | --- |
| LOD0, to 14 m | 17,900 | 28,000 | 58,200 | 21,000 | 24,300 |
| LOD1, to 45 m | 5,900 | 5,400 | 13,100 | 4,000 | 5,000 |
| LOD2 | 1,600 | 0 | 3,600 | 700 | 800 |

Renders go to `docs/compare/yeti-model/` (gitignored). The asset check's standing findings are by design: hair cards and
shells lie over each other and share their atlas, so it reports overlapping faces and UVs.
