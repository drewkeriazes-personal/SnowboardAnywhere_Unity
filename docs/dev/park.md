# The park

Built features in the snow: jumps now, the superpipe (#239) and rails (#240) next. Part of the [developer guide](../developer-guide.md).

## Park jumps (FEAT-556)

**The terrain edit layer.** `TerrainEdits` (`unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/TerrainEdits.cs`) holds shapes built into the snow, each an `ITerrainEdit`: a signed height offset over a box with its exact slope. Two places add them:

- the ridden ground: `DemGround.edits` adds the offset to `terrainHeight`, and `groundNormal` takes the natural snow's central differences (as before) tilted by the edits' analytic slope (`TerrainEdits.Tilt`), so a lip leaves at its built angle instead of a 1 m difference across it. The rider, the snow tracks and the bootprints all read this ground. With `edits` null the arithmetic is the old path, so no trace moves;
- the drawn terrain: `TerrainQuadtree.SetEdits` puts them in every chunk's heights (beside the tree wells, so the exposure terms never take a kicker for a rock ridge), the stitched edges and `GroundNow`, and marks the built chunks under them stale, so they rebuild and keep drawing until the rebuild uploads. It refuses while a batch is building or waiting to upload, since a chunk built across the change could hold either set.

The exposure (`DemGround.height`) leaves the edits out. A pipe is a negative edit, a rail's run-up a positive one: neither needs more than another `ITerrainEdit`.

**The tabletop** (`JumpShape`). On a hill of constant grade, along the jump's line: a run-in curve up to the lip, a short face, a sharp lip, the table, the knuckle's roll, a straight landing and a run-out curve back to the hill, where the snow ends flush. Each piece's grade runs linearly along the line, so heights and slopes are closed form (the same profile `LipCheckTests` rides). The table falls no faster than the hill and no slower than level, as steep as it can while the landing keeps its length; a hill too flat for 75% of the landing, or as steep as the landing, gets no jump (`Build` returns null). Across the line: a flat top of the jump's width, packed-snow sides at 35 deg.

| Size | Table | Lip | Landing | Width | Run-in curve | Knuckle |
| --- | --- | --- | --- | --- | --- | --- |
| Small | 5 m | 22 deg | 28 deg, 8 m | 4 m | 6 m radius | 3 m |
| Medium | 10 m | 27 deg | 31 deg, 14 m | 6 m | 10 m | 5 m |
| Large | 16 m | 32 deg | 34 deg, 20 m | 8 m | 14 m | 7 m |

`ClearSpeed` is the speed over the snow at the lip (what the rider's `Speed` reads) that lands a third of the way down the landing, by projectile physics from the lip at its angle; `LipSpeedTo(s)` gives it for any point, for the speed check marks to come.

**Physics.** Nothing in the rider changed: `Jumps.FollowGround` keeps the ramp's vertical speed off a lip (FEAT-277), and `Tricks.Land` takes the impact as the speed into the snow's normal, so with the exact normal a landing on the slope is soft and one on the table or the top of the knuckle is hard. Realistic and arcade ride the same shape and the same air (the lip's preload is the same in both); arcade's faster spins (`Tuning.JumpPopFor`) fit more rotation into it. `JumpTests` (`dotnet/SnowboardAnywhere.Sim.Tests/JumpTests.cs`) rides each size on a 15 deg hill: at `ClearSpeed` it leaves at the lip and lands clean on the landing; casing (the table's last quarter) and the knuckle's top land harder. The back half of the knuckle's roll is already steep and lands about as soft as the sweet spot, as on the hill.

**The test line** (`ParkTestLine`, `-parkTest [run]`). Until the packs say where the parks are (MapPacker DATA-018, drewkeriazes-personal/MapPacker-SnowboardAnywhere#36), `-parkTest` lays a Small, a Medium and a Large down a run's chained downhill line (`RunStart`), cut to its longest stretch at least 30 m inside the pack's bounds (`RunStart.Inside`), where the map and the 1 m terrain are: a run's OSM line can reach well past them (every synth run starts at y -1400, 376 m south of synth's bounds), and a jump out there sits on the 16 m set, off the map. Bare, it takes the named run with the longest stretch inside. Down that stretch: 60 m of run-in, then each jump where the hill under it fits, the run runs straight (under 10 deg of turn over its length) and the mogul amplitude is under 5 cm, else 5 m further down; 30 m between jumps (`JumpLine.Along`). The ride starts at the stretch's top, 6 m back up its first leg, unless `-x` or `-y` is given (`-h` still turns it), over a saved map drop-in; a map drop-in or Reset to resort start later in the session replaces it. The console logs that drop-in on a line of its own, then each jump; a run that never comes inside the bounds, or has room for fewer than three jumps, logs a warning saying so (`ParkTestLineTests` checks all of it on synth). On synth, bare `-parkTest` picks Fall Line and drops in at about (293, -1000) with the jumps at y -934, -884 and -771.

**Not yet** (on the card): the look (groomed lip, dye lines and decals, S/M/L signs, speed check marks), placement from park data, and nose and tail sampling on the features.
