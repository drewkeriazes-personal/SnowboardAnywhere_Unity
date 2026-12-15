# Rider model (Blender, headless)

Builds the modelled rider and renders it for review. Every model version stays in the game as a setting, so each is
its own file in `unity/Assets/Game/Rider/Model/` (with its `.blend` in `Source~/`, which Unity skips):

| Version | Files | Rebuilt by |
| --- | --- | --- |
| v1 | `Rider_v1.fbx`, `Source~/Rider_v1.blend` | `tools/rider_model/` at commit 2e999fb9 (it writes `Rider.fbx`; rename it) |
| v2 | `Rider_v2.fbx`, `Source~/Rider_v2.blend` | `tools/rider_model/` at commit 1bd3630b (it writes `Rider.fbx`; rename it) |
| v3 | `Rider_v3.fbx`, `Source~/Rider_v3.blend` | this folder as it stands (`VERSION` in `build_rider.py`) |

```
blender --background --factory-startup --python tools/rider_model/build_rider.py
blender --background --factory-startup --python tools/rider_model/render_rider.py [-- --only name,name]
```

`build_rider.py` says what the FBX carries per vertex; `correctives.py` how the shape keys are driven; `binding.py` the
binding's frame. Renders and comparison sheets go to `docs/compare/rider-model/`.

References: Drew's photos and two turnaround videos of paid Sketchfab assets (look only, never copied, traced or
imported), board and binding pictures (look only), and "Snowboarder Onirix" (https://skfb.ly/oYyrt) by onirix, licensed
under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/), used for comparison renders only:
none of its geometry is in this model.
