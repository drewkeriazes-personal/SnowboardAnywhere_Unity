# The local

The man in the gear room, built by script in Blender 5.3 and posed by `unity/Assets/Game/Local/`. No scan, download or photo is in it: his face is a distance field whose numbers were read off photos that stay out of this repo.

```
blender --background --factory-startup --python tools/local_model/build_local.py -- Cheers|Desk|Tune [--quick] [--drape dir] [--out dir] [--sheet path]
Unity -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.Local.EditorTools.LocalImport.Collect
```

The first writes `Local_<Scene>.fbx`, its colour, normal and mask maps and `Local_<Scene>.json` (how often the weave repeats) into `unity/Assets/Game/Local/Model/`; the second points `Resources/Local_<Scene>.asset` at them. `--quick` is a rough one in a few minutes, `--sheet` renders him from the fixed views each round is judged by. The hung cloth is kept in `drapes/` (ignored by git): delete a garment's file there to hang it again.

| File | What |
| --- | --- |
| `head_shape.py` | His skull, face, ears and eyes as one distance field, with the measured proportions beside it |
| `skin.py` | Skin colour, pores, stubble |
| `hair.py` | Hair, brows, lashes and moustache: locks combed over the head, and the picture they share |
| `body_pose.py` | The three poses, on the rider's bones plus fingers, eyes and lids, and the grips the game reaches with |
| `flesh.py` | Hands and bare arms |
| `clothes.py` | Patterns, slippers, cap, headphones, and how each garment is sewn and coloured |
| `build_local.py` | Hangs the cloth on the pose, unwraps, bakes and exports |
| `sheet.py`, `look.py` | The review renders |

What it takes from `tools/rider_model/`: the jacket and pants patterns, the cloth solver, the helmet, goggles and boots, the atlas and the bake. So a change there can change him: build a scene and look.

**His rest is the pose he is seen in.** The cloth hangs and the folds are baked there, so the game only moves him a little from it. A new scene is a new pose and a new build, not an animation.

**Bones that carry nothing**: `LeftGrip`, `RightGrip` (the middle of each fist), `...GripUp` (a point along what it holds), `Gaze` and `GazeTo` (his eyes, and straight ahead of them). `LocalView.cs` reads them.
