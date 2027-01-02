# The local

The man in the gear room, built by script in Blender 5.3 and posed by `unity/Assets/Game/Local/`. No scan, download or photo is in it: his face is a distance field whose numbers were read off photos that stay out of this repo.

```
blender --background --factory-startup --python tools/local_model/build_local.py -- Cheers|Desk|Game|Tune|Friend|Mate [--quick] [--drape dir] [--out dir] [--sheet path]
Unity -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.Local.EditorTools.LocalImport.Collect
```

The first writes `Local_<Scene>.fbx`, its colour, normal and mask maps and `Local_<Scene>.json` (how often the weave repeats) into `unity/Assets/Game/Local/Model/`; the second points `Resources/Local_<Scene>.asset` at them. `--quick` is a rough one in a few minutes, `--sheet` renders him from the fixed views each round is judged by. The hung cloth is kept in `drapes/` (ignored by git): delete a garment's file there to hang it again.

| File | What |
| --- | --- |
| `head_shape.py` | His skull, face, ears and eyes as one distance field, with the measured proportions beside it |
| `face.py` | The bones that smile and move the brows, and the smile he rests in |
| `skin.py` | Skin colour, pores, stubble |
| `hair.py` | Hair, brows, lashes and moustache: locks combed over the head, and the picture they share |
| `body_pose.py` | His four poses and his friends', on the rider's bones plus fingers, eyes and lids, and the grips the game reaches with |
| `flesh.py` | Hands and bare arms |
| `clothes.py` | Patterns, slippers, cap, headphones, and how each garment is sewn and coloured |
| `crossed.py` | Joggers on crossed legs: shape, folds, weights and paint |
| `ease.py` | Hung cloth put right: crumples let out, edges smoothed, a tee held off his arms and lap |
| `build_local.py` | Hangs the cloth on the pose, unwraps and bakes |
| `into_file.py` | Puts the parts on the bones and writes the files |
| `sheet.py`, `look.py` | The review renders |

What it takes from `tools/rider_model/`: the jacket and pants patterns, the cloth solver, the helmet, goggles and boots, the atlas and the bake. So a change there can change him: build a scene and look.

**His friends** (`Friend`, `Mate`) are the same man underneath in other clothes and colours (`friends.py`), one bearded behind his goggles, one smiling with sandy hair in a forest green tee and black joggers, always built at the `--quick` size.

**Riding as them.** `build_heads.py -- Local|Friend|Mate` builds the head each of the three rides with on the modelled rider's body (`docs/dev/rider.md` > The modelled rider): his face from here with the mouth shut, a helmet and goggles fitted to it, his hair or beard and his neck tube, near and far, as `Rider_<Person>.fbx` and `RiderHead_<Person>_*.png` in `unity/Assets/Game/Rider/Model/`. Put the `weaves` it prints in `RiderModelImport.Write` and run that. `people.py` is who they are; `show_people.py` renders one on the rider in the rider's own shots. Hair there is solid, a swollen head under pointed locks, not the cards of `hair.py`'s rooms. His clothes' colours are in `RiderPeople.cs` (`show_people.py` has a copy).

**Not every garment hangs.** A knit sleeve hung by the solver crumples on a bent arm, so the long sleeve is a distance field on the posed arm, its folds placed where a sleeve gathers. So are the joggers of a man sat cross-legged, which the solver left as flat bags: thigh, knee, calf and cuff are drawn round his posed legs, and his tee's hem is let down onto them. The vest stands by itself; a hung tee gets its neck and hems sewn on after (`Scene.bands`), because the cloth's own edge is as coarse as its cells.

**His rest is the pose he is seen in.** The cloth hangs and the folds are baked there, so the game only moves him a little from it. A new scene is a new pose and a new build, not an animation.

**Bones that carry nothing**: `LeftGrip`, `RightGrip` (the middle of each fist), `...GripUp` (a point along what it holds), `Gaze` and `GazeTo` (his eyes, and straight ahead of them). `LocalView.cs` reads them.
