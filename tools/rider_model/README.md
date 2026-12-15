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
binding's frame. Renders, comparison sheets and the reference images stay local, out of git: `docs/compare/rider-model/` (gitignored) and Drew's copy at `C:\Users\Drew\Projects\SA_Unity\rider-model-renders\` (`reference/` holds the references).

References: Drew's photos and two turnaround videos of paid Sketchfab assets (look only, never copied, traced or
imported), board and binding pictures (look only), and "Snowboarder Onirix" (https://skfb.ly/oYyrt) by onirix, licensed
under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/), used for comparison renders only:
none of its geometry is in this model.

Corrective shape keys (v3; `correctives.py` has the full formulas, the Unity step drives them each frame):

| Key | On | Value |
| --- | --- | --- |
| Knee_L, Knee_R | Rider_Pants | clamp01(angle(thigh, shin) / 110°) |
| Hip_L, Hip_R | Rider_Pants, Rider_Jacket | clamp01(flex / 90°), flex = atan2(t.forward, -t.up), t the thigh in the Hips frame |
| Shoulder_L, Shoulder_R | Rider_Jacket | clamp01((elevation - 20°) / 110°), elevation = the angle between the upper arm (shoulder to elbow) in the Spine2 frame and straight down |
