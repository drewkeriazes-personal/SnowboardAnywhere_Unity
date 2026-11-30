# C# conventions

How ported and new C# is written. FEAT-513 extends this page. Part of the [developer guide](../developer-guide.md).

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
  - `System.Math` in package `Runtime/` code (UnityEngine-free, double, D6); `Mathf` only in `Assets/` code that already uses UnityEngine. `Sim.Js` only where a result must match TS bit for bit (RNG, hashes, seeded placement).
  - A serialized MonoBehaviour field that gets renamed carries `[FormerlySerializedAs("old")]`.

**Fold-in rule.** A card converts TS-style code it finds only when all of these hold. Otherwise it leaves the code for the Phase 8 card that lists the file.

1. The card already edits that file.
2. The renamed members' callers are in files the card already edits, or there are about 10 call sites or fewer in the same assembly.
3. A test already covers the behaviour.
4. No member the golden traces read by name is renamed before #153 lands (`Traces.cs` reads fields by reflection: `Rider` and the gameplay types in `fixtures/`).
5. No other open card owns that file's conversion. The card's "Clean C#" section says which card does.
6. The conversion goes in its own commit, under about 300 changed lines.

When a card folds a conversion in, the PR ticks that file on the Phase 8 card's checklist. Many files will be converted this way as cards touch them anyway; the Phase 8 cards sweep up what's left.
