# Tests and checks

Unity tests, compare stills, side stacks and the golden physics traces. Part of the [developer guide](../developer-guide.md).

## Unity tests and the CI license (FEAT-464, U-90; decision D7)

**Run them on Drew's PC:** with the Editor closed on this checkout (`unity close unity`) and a license active (`unity license status`), from the repo root:

```
set SBA_PACKS=C:\Users\Drew\Projects\SA_Unity\packs
node tools/unity_tests.mjs
```

It finds every test assembly itself (each `.asmdef` under `unity/Assets` and `unity/Packages` that references `UnityEngine.TestRunner`; one whose `includePlatforms` is only `Editor` is EditMode, any other PlayMode), runs Unity once per platform (`-batchmode -runTests -testPlatform EditMode|PlayMode -assemblyNames <found> -testResults <xml>`, graphics on because some tests build textures), then prints each assembly's passed and total, every failure with its message, and exits 1 on a failed test, an assembly with no results, or a Unity error (a compile error, the project open in the Editor). The XML and the Editor log are in `unity/Logs/TestResults/` (gitignored). `--platform EditMode` or `PlayMode` runs one. `UNITY_EDITOR` overrides the Editor path (default: the version in `ProjectSettings/ProjectVersion.txt` under Unity Hub's folder). Tests that need a pack read `SBA_PACKS` (else `packs/` beside the checkout's folder) and are skipped, not failed, without it. A new test assembly needs no edit to the tool. The first PlayMode tests (`unity/Assets/Game/PlayModeTests/`) load `Main` and ride the synth pack's Fall Line through `RideDriver` for 120 frames.

**What CI does:** `checks.yml` runs only license-free work (`dotnet test`, repo rules). **CI may not activate Unity Personal; the repo has no Unity secrets and never will for Personal.** Unity tests and builds run on Drew's PC with the command above. `.github/workflows/unity.yml` (GameCI test runner and Windows and macOS builds) exists for a future paid seat: it is manual only (`workflow_dispatch`), and its first job fails unless `UNITY_SERIAL`, `UNITY_EMAIL` and `UNITY_PASSWORD` are set, so nothing activates Personal by accident. It is off; turning it on means buying a Pro seat and adding those secrets (Drew's call).

Why, from Unity's [Editor Software Terms](https://unity.com/legal/editor-terms-of-service/software) (last updated November 16, 2026, read for this card):

- 2.8: "you (and your Authorized Users) may install the Unity Editor on both a primary and a secondary computer or operating system, solely for your convenience, but only for use by a single person." And: "you (or your Authorized User) may only use the Unity Editor on one computer at any given time per seat". A fresh GitHub runner per job is neither of Drew's two computers.
- 2.8: "in no event may third party service providers directly or indirectly distribute, run or use the Unity Editor so that it is executed on or simulated by the cloud or a remote server and transmitted over the Internet or other network except where they are acting on your behalf as an Authorized User in accordance with this Section."
- 2.5, Unity Build Server (the licensed way to run "automated processes on your Projects, including builds, testing"): "Your Unity Build Server subscription tier (e.g., Unity Pro Build Server) must match the Unity Software subscription tier used to create your Projects (e.g., Unity Pro). You may not use Unity Build Server with the Unity Personal tier of the Unity Software."
- The terms do not mention CI or ephemeral runners by name, so nothing explicitly allows Personal there.

[GameCI's activation guide](https://game.ci/docs/github/activation) activates Personal with three secrets, `UNITY_LICENSE` (the `.ulf` file's contents), `UNITY_EMAIL` and `UNITY_PASSWORD`, and a paid seat with `UNITY_SERIAL` in place of the `.ulf`. It does not say Unity endorses Personal on CI. GameCI works, but the terms do not cover it, so the repo does not use that route.

## Spot stills, side stacks and the ride check (FEAT-465, U-91)

One command shoots every compare spot of a resort in Unity, on the GPU, with the project closed in the Editor:

```
node tools/unity_spots.mjs vail [spot ...] [--size 1919x910] [--ts-shoot] [--ts <dir>]
```

- Spots: every `<spot>/spot.json` under `--compare <dir>`, else MapPacker's `resorts/<pack>/compare/` when `SBA_MAPPACKER` names the MapPacker checkout and that folder exists (M-6), else `docs/compare/<pack>/`. Packs: `--packs`, else `SBA_PACKS`, else `packs/` beside the checkout.
- It starts the Editor once: `StillCapture.Run` takes the whole list (`-spot vail/a,vail/b,...`, each spot in a fresh scene, one after another) and `-compare <dir>` for where the `spot.json` files are. Stills land in `docs/compare/unity/<pack>/<spot>/eye-<view>.jpg` (and the gitignored `.png`). The console gets the `StillCapture:` lines and the time per spot; the whole Editor log is `unity/Logs/unity_spots-<pack>.log`.
- `--ts-shoot` also runs the TS game's `game/tools/shoot_spots.mjs <pack> <spots> --gpu --size <same>` in the TS checkout (`--ts-repo` or `SBA_TS_REPO`; `--ts-build` runs `npx vite build` there first, else it prints how old `dist/` is), with `SHOT_PACKS` at the same packs and this run's `spot.json` files copied in. Its stills come back as `ts-eye-<view>.jpg` (and the gitignored `.png`) beside the Unity ones, and every file it overwrote in the TS checkout is put back; the run fails if the TS `git status` differs from before.
- `--ts <dir>` (or `--ts-shoot`) then runs `python tools/side_stacks.py docs/compare/unity/<pack> <dir>` (Pillow): `side-<view>.jpg` per view, TS above and Unity below, each at half the TS size, and `diff.json` with the mean absolute RGB difference (0 to 255) of the two half-size stills. It is a number to see which views moved between runs, not a likeness score. `--no-unity` re-stacks without shooting.
- Commit stills at milestones, as with the TS ones: a whole vail re-shoot is about 60 views of JPEGs.

The ride check is the Unity side of MapPacker's ride stage. It needs no GPU:

```
"C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -projectPath unity -executeMethod SnowboardAnywhere.Game.EditorTools.RideCheck.Run -logFile - -pack vail -out <raw>/shots/ride-unity.json [-packs <dir>] [-trace fixtures/traces/carve-synth.json]
```

`Game/Ride/Editor/RideCheck.cs` rides the pack from `meta.start` through `RideSession` (the production ride's frame loop) on `shoot.mjs`'s inputs (settle, tuck 4 s, carve right, carve left, charge, jump, ride on, at 60 fps), or on a FEAT-398 trace's per-frame dt and input (and its start, when the trace was recorded on that pack). It logs a `RideCheck:` line per stage, as `shoot.mjs` logs its stills, and passes when the pack loads, every pose is finite and the rider moves 5 m or more. On a pass it writes `-out` in the shape of MapPacker's `ride.json` (`build`, `at`) plus `engine: "unity"`, the Unity version, the input, the start, frame and step counts, timings and the stages, and exits 0; on a failure it writes nothing and exits 1. Not in it yet, against `shoot.mjs`: stills (main draws no rider and has no chase camera: U-59, U-61), the camera modes and free fly views, and a page error count (an exception in the log is the nearest thing).

For MapPacker (M-5, M-7), call the game checkout's commands, never its classes:
- M-7 `--engine unity`: run the ride check above from the Unity checkout's root with `-pack <slug> -packs <dir holding the pack> -out <raw>/shots/ride-unity.json`. Exit 0 and the file mean a pass; its `build` is the pack build ridden (skip a re-run while it matches, as `ride.json` does). No Unity checkout or no `Unity.exe`: skip with that reason.
- M-5 (stills per engine): `node tools/unity_spots.mjs <slug> --packs <dir> --compare <dir with the spot folders> --size <WxH>`, then read `docs/compare/unity/<slug>/<spot>/eye-<view>.jpg`. For one menu camera, StillCapture's pose form (`-pack <slug> -x -y -h -pitch -fov -eye -size <WxH> -out <dir>`) writes `eye-<x>_<y>_<h>.jpg` into `-out`.

## Physics traces (FEAT-398)

(Unity repo: the traces live in `fixtures/traces/`; the recorder below is in the TS repo.) `node tools/trace_record.mjs [case ...]` (needs `packs/synth`: `npm run get synth`, or `SHOT_PACKS` at a folder holding it) rides the `Rider` from scripted inputs with no browser and writes the golden traces the Unity port's C# rider is replayed against (EPIC-19, `docs/unity-port-plan.md` U-26): `game/tools/fixtures/traces/<case>-<ground>.json` for the cases carve, brake, jump, moguls and crash, each on `plane` and `synth`. It takes about 3 s; two runs give the same bytes, so after a physics change rerun it and commit the files that changed. A new physics feature gets a case here. It loads the synthetic mountain in Node: `Pack.load` with `fetch`, `createImageBitmap` and `OffscreenCanvas` replaced by file reads and `tools/png.mjs` (8-bit grey, RGB and RGBA tiles, the bytes as the game's WebGL decode returns them).

The ground is pinned for the whole run. `plane` is a plane falling toward +y at `deg` (z = -tan(deg) y, the analytic normal, no mask, groomed 1); `mogulPlane` is `mogulcheck`'s bump run (falling toward -y, `mogulHeight` bumps of `amp` starting 10 to 15 m below the start, normals by central differences 0.25 m apart, an all-zero mask); `cylinders` on a plane lists the colliders as `[x, y, radius, zBase, zTop]`. `pack` is synth at the given `build`, every height and mask tile loaded before the first step, the tree lines as `Pack.load` makes them, `mogulScale` and `mogulCreep` as given, and a collider holding every tree of `treeCells` the way `Vegetation` adds them (radius max(0.15, 0.02 h), from z - 1 to z + h) and nothing else: no shrubs, rocks, generated stems or tree wells, and nothing added or removed while riding (`cylinders` is the count).

A trace is one JSON object: `format` (1), `name`, `seed` (passed to `rider.reset`), `step` (1/120), `ground`, `start` (`x`, `y`, `heading`, `v`: the speed set along the heading after the reset, with `vz` along the snow), `fields` (the state's names), `initial` (the state after the reset and the start speed) and `frames`, one per line: `{ dt, input, steps }`. `input` is the `Input` the frame passed to `rider.update(dt, input)` (the rider clears `jumpReleased` after the frame's first step), and `steps` holds the state after each 1/120 s step that frame ran (none when the accumulator was short; frame lengths cycle 1/60, 1/72, 1/50, 1/60 s). Before each frame the recorder clears `lastHit` and `hitSpeed`, as `RideFrame` does. A state is an array in `fields` order: every own field of the `Rider` (private ones too, such as `accum`, `prev`, `end`) except the pack, the collider and scratch buffers, nested objects flattened with dots (`surface.rock`, `snow.kind`, `normal.0`) and the rng as `rng.s`, its mulberry32 state word. Numbers are JSON's shortest round-trip doubles; `Infinity`, `-Infinity` and `NaN` are strings. Seeds: the rider's is `reset`'s fourth argument; Outrun's is `Outrun.seed` and the out-of-bounds dice take one in the `OutOfBounds` constructor (both fall back to `Math.random` only when none is given).


**The C# harness (U-26, FEAT-415).** `dotnet test dotnet/SnowboardAnywhere.Sim.Tests` replays all ten traces two ways (the synth ones need `packs/synth` at the trace's build, or `SBA_SYNTH_PACK`, and are ignored without it). `TraceStepTests` loads the TS state before each step into the C# rider by field name, runs one step and compares every field with the TS state after it: worst relative error under 1e-9 (it is about 1e-15). `TraceEnvelopeTests` rides each case freely for 30 s from the trace's start with the recorder's inputs and frame lengths, and checks the C# path stays within a per-case envelope (`ENVELOPE` in the test) of the TS path ridden the same way. `Traces.cs` builds each trace's ground as the recorder does: the plane, the mogul plane, or synth through `DemGround` with every tree in the `Collider` (radius max(0.15, 0.02 h), from z - 1 to z + h), loaded once per run. The 30 s TS paths are `fixtures/envelope/<case>-<ground>.json` (10 Hz samples of x, y, z, speed, heading, onGround, crashed), printed by `node tools/trace_envelope.mjs <TS game dir> <packs dir> fixtures/traces fixtures/envelope <TS commit>`: the recorder's cases ridden 30 s from the TS checkout, each step it shares with the golden trace checked against it. Rerun it whenever the traces are copied over.
Typecheck before committing: `cd game && npx tsc --noEmit`.
