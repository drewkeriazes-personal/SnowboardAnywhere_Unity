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
  - Typed classes for JSON, not `Dictionary<string, object>`: Newtonsoft with `[JsonProperty]`, as the pack package reads its files (`PackJson.Settings`: an explicit null keeps the default, ISO dates stay strings, an int reads from any number). Where TS checks a value's type itself, check the token type (`Gateway.cs`). The game's own files (settings, saves, the catalog, shot and pose lists) go through `Pack.GameJson`, which leaves a value of the wrong kind at its default and writes numbers as JavaScript does; one that must keep fields it does not know derives from `SavedFields`. Tests that compare a fixture as plain objects read it with `FixtureJson`.
  - `System.Math` in package `Runtime/` code (UnityEngine-free, double, D6); `Mathf` only in `Assets/` code that already uses UnityEngine. `Sim.DetMath` only where a result must match TS bit for bit (RNG, hashes, seeded placement).
  - A serialized MonoBehaviour field that gets renamed carries `[FormerlySerializedAs("old")]`.
  - Numbers formatted for a player, a file name or a log a test reads use `CultureInfo.InvariantCulture` (or `Units.F`, `UI/Hud/HudText.cs`), and the test of such a string runs under `de-DE`, setting `CurrentCulture` and restoring it in `finally` as `dotnet/SnowboardAnywhere.Options.Tests/CommandArgsTests.cs` does. Nothing in the game sets the culture, so `{x:F1}` prints a decimal comma on a German or French Windows.
  - A string from a save, an option or a pack becomes an enum through `Enum.TryParse` plus `Enum.IsDefined`, falling back to a stated default, never `Enum.Parse`: `Enum.Parse` throws on a renamed or hand-edited value, and `TryParse` alone accepts a number string (`"7"`) that is no member.

**What CI checks.** `repo-rules` (`tools/ci/csharp_rules.py`) reads the C# lines a PR adds and prints each hit's path, line and rule:

- A lowercase public or interface member, `Dictionary<string, object>` outside tests, `DetMath.` outside `sim/`, `Game/Trees/Generation/`, `Game/People/` and tests, and an `Action<>` with 3 or more parameters. In a new file these fail. In a file already on `main`, or on a line the PR moved from another file, they warn.
- An `override`, or a name an interface already on `main` asks for (`IGround.groundHeight`), is not a hit: it is renamed where it is declared.
- More than one card id in a comment, and a line over 140 characters (Code architecture, rules 2 and 9), only warn.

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
5. **Files aim under 600 lines; 1,000 is the hard cap.** Over 600 is a lean finding: split the file when you next add to it. No file crosses 1,000 lines in a PR. The largest files today: `git ls-files -z 'unity/*.cs' | xargs -0 wc -l | grep -v ' total$' | sort -rn | head -3`.
6. **Shaders live in their own `.shader` and `.hlsl` files**, not in C# strings (already so).
7. **Folders by area.** Game code goes in the `unity/Assets/Game/<Area>/` that owns it, one asmdef per area; UnityEngine-free code goes in a package's `Runtime/` (already so). A new area is a new folder with its asmdef, not files at the top of `Game/`.
8. **One home per helper.** `System.Math` or `Mathf` (as above) first, then the sim package's shared helpers. Grep before writing a `SmoothStep`, `Clamp01`, segment distance or point-in-polygon: FEAT-390's survey of the port found 4 copies of `SmoothStep`, 4 of `SegDist` and 2 of point in polygon, which FEAT-514 merges.
9. **Lines under 140 characters.** Break long expressions and move trailing comments above the line.
10. FEAT-390's rule 10 is for Python (modules do nothing on import) and has no C# counterpart.

**Proof**

11. **A move PR only moves and renames.** A behaviour change gets its own PR and card. The move proves nothing changed: `dotnet test` on every test project, `node tools/unity_tests.mjs`, and the golden traces (`fixtures/traces/`). Code moved verbatim may leave a method past rule 4's 150 lines or a file past rule 5's 600; the PR lists them and the split is the next PR, proved the same way. The 1,000-line cap still holds. When logic moves out of a Unity-side class into an engine-free core, the same PR deletes the Unity tests the new `dotnet` tests now cover, or cuts them to one wiring check, and its body gives the seconds saved (each `<test-case>`'s `duration` in the last `unity/Logs/TestResults/*.xml`): a PlayMode test that boots Main costs about 10 s whatever it checks, so a move that keeps the Unity test saves no Unity time. Unity's manual says to use `[Test]` over `[UnityTest]` unless the test must yield a frame ([Edit mode vs Play mode tests](https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/test-framework-introduction/getting-started/edit-mode-vs-play-mode-tests)).
12. **No performance loss.** Frame cost by the perf budgets (`node tools/perf_budgets.mjs <pack> --against <the report from before>`, `docs/dev/testing.md` > Perf budgets), at the compare spots and on the ride, before and after. A change that moves the cost says why in the PR.
13. **A comment or wrap pass proves it changed no code.** For code a `dotnet/` project compiles, build it from `main` and from the branch with no PDB and compare the DLLs; they must be byte-identical:

    ```
    dotnet build dotnet/<Project>/<Project>.csproj -p:DebugType=none
    sha256sum dotnet/<Project>/bin/Debug/netstandard2.1/<Project>.dll
    ```

    Checked on `SnowboardAnywhere.Sim` (Nov 30, .NET SDK 11.0.100). The projects build with `Deterministic` on (the SDK default), `DebugType` portable and no `PathMap`. With `-p:DebugType=none` the DLL was byte-identical across a rebuild, a comment reworded on the same line, comment lines added and removed so every later line moved, and a copy of the tree in another folder; changing one constant (`0.1` to `0.11`) changed it. Release with `DebugType=none` behaved the same. With a PDB (the default portable, or embedded) every one of those edits changed the DLL, even a same-line rewording, and so did building from another folder: the DLL's debug directory holds the PDB's id, a hash over the PDB, which carries each source file's checksum, the line numbers and the build path. `-p:ContinuousIntegrationBuild=true` did not remove the path difference outside a git checkout. So the proof always builds with `DebugType=none`, and both sides use the same configuration. Two limits: a `[CallerLineNumber]` or `[CallerFilePath]` parameter puts line numbers or paths into the IL (none in the repo today), and code only Unity compiles (most of `unity/Assets/`, everything outside the `<Compile Include>` lists in `dotnet/*/*.csproj`) is not covered; for it the proof is rule 11's tests and traces plus a clean Unity compile.

**Engine boundary**

Rules 14 to 16 are this repo's own; FEAT-390 stops at 13. They say when logic must leave a Unity-side class; `docs/dev/testing.md` > Unity partials over an engine-free core says how to split it.

14. **The shell reads the engine; the core decides.** A MonoBehaviour or other Unity-side class reads the engine (`Time`, Input System devices, `Transform`, `Camera`), passes plain values to an engine-free core and writes the core's results back. A game rule in a Unity-side class (a branch on game state, a tuning number, a timer) is a lean finding: move it to the core, where `dotnet test` reaches it. Ordering Unity components each frame, null checks on engine objects and other plumbing stay in the shell; a strict humble object for every branch costs more than it saves. Source: [Fowler, Humble Object](https://martinfowler.com/bliki/HumbleObject.html); [Unity blog, Unit testing part 2](https://unity.com/blog/technology/unit-testing-part-2-unit-testing-monobehaviours) (the MonoBehaviour as "a very thin layer" over a plain controller); [SS3D code design patterns](https://ss3d.gitbook.io/dev-guide/guidelines/code-design-patterns) for the limit. Which branches count as game rules is this repo's line, not the sources'.
15. **Time and frames are passed in.** Engine-free code reads no game clock: `Time.deltaTime`, `Time.frameCount`, `Time.realtimeSinceStartup` and a wall clock that drives a rule (a timer, a day roll) are read in the shell and passed as arguments, as `RideKeys.FrameCount` is, or as a `Func<DateTime>` a test can set, as `Packs/ReleaseToasts.cs` takes `now`. Three wall-clock uses are not rules and stay: a timestamp written into a record or file, a perf counter (`Stopwatch` ticks), and a timeout or throttle on I/O or logging. Source: the Unity blog above (pass `Time` as an argument); [Nystrom, Singleton](https://gameprogrammingpatterns.com/singleton.html) ("pass it in"); [Fiedler, Fix Your Timestep](https://gafferongames.com/post/fix_your_timestep/) (a sim fed measured frame time changes with frame rate).
16. **No mutable statics or static events in engine-free code.** Engine-free code holds no `static` field that is not `readonly` or `const`, no static property with a setter and no `static event`. Constants, immutable `static readonly` data and pure static functions are fine, and so are `[ThreadStatic]` scratch buffers that are written before each read (`Terrain/ChunkMesh.cs`) and a process-wide resource that carries no game state, such as the worker threads (`World/Workers.cs` over a `WorkerPool` a test makes its own of). Shared state is passed in, or owned by an instance the shell creates. The run's options are the model: `GameOptions` is a plain instance, the shell holds it in `RunOptions.Current` (`Options/Console/`, cleared at the start of every Play session), and the engine-free `PackStream.DefaultPacksDir` takes `-packs` as a parameter. With domain reload off, static fields keep their values between Play mode sessions and static events keep their subscribers, and Unity 6.6 makes that the default ahead of CoreCLR; NUnit also runs many tests in one process, so a static leaks from one test into the next (an inference). `tools/test_engine_free.py` scans every engine-free file for these and lists the known exceptions with their card. Source: [Unity 6.3 Manual, domain reloading](https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/code-reload-serialization/code-reloading-editor/domain-reloading); [Unity 6.6 Manual, configurable Enter Play mode](https://docs.unity.com/en-us/engine/6000.6/manual/programming-environment/code-reload-serialization/code-reload/code-reloading-editor/configurable-enter-play-mode); [Nystrom, Singleton](https://gameprogrammingpatterns.com/singleton.html).
