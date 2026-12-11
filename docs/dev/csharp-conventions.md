# C# conventions

How ported and new C# is written: the style (FEAT-494) and the code architecture rules (FEAT-513). Part of the [developer guide](../developer-guide.md).

## C# conventions (FEAT-494)

Port the behaviour exactly and write clean C#. A port carries every constant, the update order, edge cases, clamps and the why a C# reader needs. It does not carry TS idioms. The TS game and its history are always there to read (the TS checkout named at the top of `CLAUDE.md`, or `git show 01077ed:game/src/...` in this repo), so the C# never mirrors TS to stay traceable. Each ported type's summary names its TS source once (`Port of game/src/sim/Rider.ts`); the longer TS history stays in the TS file. A later TS fix ports by reading its TS diff and matching the behaviour under the tests, not by matching lines. The golden traces (`fixtures/traces/`) and the parity tests prove fidelity, so names and structure are free to be idiomatic. The first ports (`sim/`, seeded placement in `Game/Trees/Generation/` and `Game/People/`, the accounts JSON) kept TS names. The Phase 8 cards (`docs/unity-port-plan.md`, #152 to #158) convert them; until a file's card lands, a small fix there keeps that file's style.

**Don't port browser constraints (Drew, Nov 30).** TS was shaped by running in a browser, and the port doesn't have to keep those limits. Match what a player can see or feel, plus what the golden traces check; nothing else about TS's way of doing it is binding. Concretely:
- string keys standing in for JS objects become tuples or structs;
- JS number semantics apply only to RNG, hashes and seeded placement;
- canvas emulation can give way to Unity textures or compute;
- single-threaded workarounds can give way to jobs or worker threads where they fit.

Stable, deterministic ordering is still good on its own merits.

**Parity is a floor, not a ceiling.** Matching the TS game is how we make sure nothing regresses. Improvements that use what Unity offers are welcome when they fit the game and the compare stills show them as at least as good: baking in the Editor, GPU work, real lighting, shipped fonts. The canvas emulators are being replaced on that basis:
- the tree atlas becomes an Editor bake with normal and translucency maps (#169);
- sign and landmark text moves to TextMeshPro with a shipped font (#170);
- the map base image becomes a GPU hillshade (#171).

Every new or converted file:
  - PascalCase types, methods, properties, public fields and constants (`SampleSteps`, not `SAMPLE_STEPS`); `_camelCase` private fields; camelCase locals and parameters.
  - Properties over public mutable fields on types other code holds; `[SerializeField] private` over public fields on MonoBehaviours.
  - An event or a small args struct over an `Action<>` with more than two parameters.
  - An enum over a string for any closed set (modes, trick names, end reasons).
  - Typed classes for JSON, not `Dictionary<string, object>`; `Pack.Json` serves existing callers until FEAT-498.
  - `System.Math` in package `Runtime/` code (UnityEngine-free, double, D6); `Mathf` only in `Assets/` code that already uses UnityEngine. `Sim.DetMath` only where a result must match TS bit for bit (RNG, hashes, seeded placement).
  - A serialized MonoBehaviour field that gets renamed carries `[FormerlySerializedAs("old")]`.

**Fold-in rule.** A card converts TS-style code it finds only when all of these hold. Otherwise it leaves the code for the Phase 8 card that lists the file.

1. The card already edits that file.
2. The renamed members' callers are in files the card already edits, or there are about 10 call sites or fewer in the same assembly.
3. A test already covers the behaviour.
4. Renaming a member the golden traces read also changes its entry in `dotnet/SnowboardAnywhere.Sim.Tests/TraceNames.cs`, never a trace (`TraceNamesTests` fails until it does).
5. No other open card owns that file's conversion. The card's "Clean C#" section says which card does.
6. The conversion goes in its own commit, under about 300 changed lines.

When a card folds a conversion in, the PR ticks that file on the Phase 8 card's checklist. Many files will be converted this way as cards touch them anyway; the Phase 8 cards sweep up what's left.

## Code architecture (FEAT-513)

FEAT-390's rules for readable code, carried from the TS game to the C# (TS repo, `docs/research/code-architecture.md`). They keep FEAT-390's numbers, so a rule cited on either side means the same thing. Each is something the `lean` pass (`.claude/skills/lean/`) checks on a diff. They hold for new and changed code; a file's existing comments are cleaned by the comment pass cards (FEAT-496, FEAT-501), not by every PR that touches it.

**Comments**

1. **A comment says why, a constraint or a unit**, never what the next lines do. An XML `<summary>` is at most a third of its member's length. A file's header comment is at most 6 lines and says what the file is for and what it is not; design longer than that belongs in `docs/dev/`.
2. **No card ids and no history in comments.** No `FEAT-139:` prefixes on summaries, no dates, "Drew picked", rejected variants, before and after numbers or tuning logs. The why a reader needs stays; the history lives in git and the cards. A ported type still names its TS source once (`Port of game/src/sim/Rider.ts`, above), and the TS history stays in the TS file.
3. **Before a long comment is cut, its reasoning has a home**: the card, the PR, `docs/`, or the TS file at `01077ed`. The PR that cuts it checks, and moves the reasoning there if it is missing.

**Size and shape**

4. **One job per file, class and method.** The file name says the job; a file holding two unrelated jobs splits. A method past about 80 lines (shader source excepted) is a finding; one past 150 splits.
5. **Files aim under 600 lines; 1,000 is the hard cap.** Over 600 is a lean finding: split the file when you next add to it. No file crosses 1,000 lines in a PR. Over 600 on `main` today: `Terrain/TerrainLod.cs` 754, `App/App.cs` 737 (FEAT-499 splits it), `UI/Settings/SettingsScreen.cs` 690, all under `unity/Assets/Game/`.
6. **Shaders live in their own `.shader` and `.hlsl` files**, not in C# strings (already so).
7. **Folders by area.** Game code goes in the `unity/Assets/Game/<Area>/` that owns it, one asmdef per area; UnityEngine-free code goes in a package's `Runtime/` (already so). A new area is a new folder with its asmdef, not files at the top of `Game/`.
8. **One home per helper.** `System.Math` or `Mathf` (as above) first, then the sim package's shared helpers. Grep before writing a `SmoothStep`, `Clamp01`, segment distance or point-in-polygon: FEAT-390's survey of the port found 4 copies of `SmoothStep`, 4 of `SegDist` and 2 of point in polygon, which FEAT-514 merges.
9. **Lines under 140 characters.** Break long expressions and move trailing comments above the line.
10. FEAT-390's rule 10 is for Python (modules do nothing on import) and has no C# counterpart.

**Proof**

11. **A move PR only moves and renames.** A behaviour change gets its own PR and card. The move proves nothing changed: `dotnet test` on every test project, `node tools/unity_tests.mjs`, and the golden traces (`fixtures/traces/`). Code moved verbatim may leave a method past rule 4's 150 lines or a file past rule 5's 600; the PR lists them and the split is the next PR, proved the same way. The 1,000-line cap still holds.
12. **No performance loss.** Frame cost by the perf budgets (`node tools/perf_budgets.mjs <pack> --against <the report from before>`, `docs/dev/testing.md` > Perf budgets), at the compare spots and on the ride, before and after. A change that moves the cost says why in the PR.
13. **A comment or wrap pass proves it changed no code.** For code a `dotnet/` project compiles, build it from `main` and from the branch with no PDB and compare the DLLs; they must be byte-identical:

    ```
    dotnet build dotnet/<Project>/<Project>.csproj -p:DebugType=none
    sha256sum dotnet/<Project>/bin/Debug/netstandard2.1/<Project>.dll
    ```

    Checked on `SnowboardAnywhere.Sim` (Nov 30, .NET SDK 11.0.100). The projects build with `Deterministic` on (the SDK default), `DebugType` portable and no `PathMap`. With `-p:DebugType=none` the DLL was byte-identical across a rebuild, a comment reworded on the same line, comment lines added and removed so every later line moved, and a copy of the tree in another folder; changing one constant (`0.1` to `0.11`) changed it. Release with `DebugType=none` behaved the same. With a PDB (the default portable, or embedded) every one of those edits changed the DLL, even a same-line rewording, and so did building from another folder: the DLL's debug directory holds the PDB's id, a hash over the PDB, which carries each source file's checksum, the line numbers and the build path. `-p:ContinuousIntegrationBuild=true` did not remove the path difference outside a git checkout. So the proof always builds with `DebugType=none`, and both sides use the same configuration. Two limits: a `[CallerLineNumber]` or `[CallerFilePath]` parameter puts line numbers or paths into the IL (none in the repo today), and code only Unity compiles (most of `unity/Assets/`, everything outside the `<Compile Include>` lists in `dotnet/*/*.csproj`) is not covered; for it the proof is rule 11's tests and traces plus a clean Unity compile.
