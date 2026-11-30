# Setup

Machine setup, opening the project, editors and the command-line builds. Part of the [developer guide](../developer-guide.md).


The Unity project is `unity/` (Unity 6000.3.29f1, URP Forward+, Mono, Force Text). [The TS game](ts-game.md) page still describes the TS game until its parts are ported. Once per machine:

1. Unity CLI: `winget install Unity.CLI` (or `irm https://unity.com/install.ps1 | iex`), then `unity --version`.
2. Editor: `unity install 6000.3.29f1` (add the Mac Build Support (Mono) module for Mac players). `unity editors` lists what is installed.
3. Sign in and license (Drew, once): `unity auth login`, then `unity license activate --personal --accept-eula`. `unity license status` checks it.
4. VS Code with the Unity extension: `code --install-extension visualstudiotoolsforunity.vstuc` (it pulls in C# Dev Kit and C#; VS Code also offers it from `.vscode/extensions.json`). Plus the .NET 8 SDK (`winget install Microsoft.DotNet.SDK.8`) and Git LFS (`git lfs install`).
5. Smart Merge for Unity YAML conflicts: the three `git config --global` lines in `CLAUDE.md` > Merging Unity YAML; then resolve conflicts with `git mergetool`.

Open and build:

- Open: `unity open unity --until-ready` from the repo root (or add `unity/` in Unity Hub).
- VS Code (the default editor): in the Editor, Edit > Preferences > External Tools > External Script Editor: Visual Studio Code (a per-user preference, set once), then Regenerate project files. Assets > Open C# Project (or double-clicking a script) opens the `unity/` folder in VS Code with IntelliSense from the generated `unity/unity.slnx`. To debug, press F5 in VS Code ("Attach to Unity") while the Editor runs. `dotnet build unity/unity.slnx` builds the generated projects without the Editor.
- Visual Studio 2026 (supported second option, for heavy debugging and refactors): install the "Game development with Unity" workload, set External Script Editor to Visual Studio 2026, Regenerate project files, then Assets > Open C# Project. The same `com.unity.ide.visualstudio` package serves both editors; switch back to VS Code the same way.
- Windows player from the command line (Editor closed; exit 0 and `unity/Builds/Windows/SnowboardAnywhere.exe` on success, `Build.Mac` for `unity/Builds/Mac/SnowboardAnywhere.app`):
  ```
  "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.EditorTools.Build.Windows -logFile -
  ```
- Plain C# tests (no Unity): `dotnet test dotnet/<Project>.Tests`.
- Unity tests (EditMode and PlayMode, Editor closed): `node tools/unity_tests.mjs` ([Tests and checks > Unity tests and the CI license](testing.md#unity-tests-and-the-ci-license-feat-464-u-90-decision-d7)).
- Spike terrain (FEAT-403, U-11): `unity/Assets/Spike/Terrain/` is a chunked LOD terrain over the pack's four height sets. `-executeMethod SnowboardAnywhere.Spike.Terrain.Editor.SpikeTerrainTools.Capture` (batchmode without `-quit` or `-nographics`, so the real GPU draws) shoots a compare spot's eye camera (`-spot vail/china-bowl-north-rim -view southwest -size 1280x720`) and a far-ring view into `docs/compare/unity/<spot>/` and logs build and frame times; `...BuildScene` rewrites `Assets/Scenes/SpikeTerrain.unity`. Packs come from `-packs`, `SBA_PACKS` or `../packs` beside the repo.
- Tree spike (U-12, FEAT-404; `unity/Assets/Spike/Trees/`, scene `Assets/Scenes/SpikeTrees.unity`): every tree of a pack drawn with `Graphics.RenderMeshIndirect` after per-1 km-cell compute culling. Packs come from `SBA_PACKS` (else the repo's `packs/`). Compare stills of a spot, on the GPU (no `-nographics`; add `-spot <slug>` for another spot), written to `docs/compare/unity/<pack>/<spot>/` with `stats.json` (frame ms, instances drawn, buffer MB):
  ```
  set SBA_PACKS=C:\Users\Drew\Projects\SA_Unity\packs
  "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Spike.Trees.EditorTools.SpikeTreesCapture.Run -logFile -
  ```
- Unity's Claude Code plugin: `claude plugin install unity@claude-plugins-official --scope local`; its skills need the Editor open. See `CLAUDE.md` > Setup, Editor, builds.
