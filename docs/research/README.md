# Research index

Most of these documents came over from the TS game with the history and were written for it: their code facts name `game/src/` files, three.js and browser numbers. This index says which ones the Unity port still follows (FEAT-516). **Follows** means the findings and design hold for Unity, and a Unity card that builds the work points here; read the TS code facts as a description of the behaviour, not of the C# layout. **TS only** means the document is about the browser build and stays as history. The copies here match the TS repo's (`C:\Users\Drew\git\SnowboardAnywhere\docs\research\`); only `unity-spike-measure.md` is Unity's own, and `canopy-snow.md` and `forest-sound.md` were only on closed TS PR branches.

| Document | Port | What the port uses it for |
| --- | --- | --- |
| [board-types.md](board-types.md) | Follows | Board catalog and stats design (EPIC-12) |
| [canopy-snow.md](canopy-snow.md) | Follows | Snow under the canopy and trees unloading (FEAT-354, FEAT-355); recovered from the closed TS PR #822's branch |
| [cheap-visual-quality.md](cheap-visual-quality.md) | Follows | Unity-only: ranked cheap lighting, depth and atmosphere ideas against the current URP setup (Dec 21) |
| [cheap-visual-quality-cards.md](cheap-visual-quality-cards.md) | Follows | Unity-only: draft cards for the 38 new-work items, with board fit and epic, for Drew to review before filing (Dec 21) |
| [claude-code-tooling.md](claude-code-tooling.md) | TS only | Browser tooling (Chrome DevTools, three.js DevTools MCP, Playwright); Unity tooling is in `CLAUDE.md` |
| [compare-findings-roadmap.md](compare-findings-roadmap.md) | Follows | Realism roadmap from the Vail photo pairs; the compare spots are the port's yardstick |
| [deformable-snow-and-spray.md](deformable-snow-and-spray.md) | Follows | Snow trails and spray behaviour; the three.js implementation notes are TS only |
| [dressing-room.md](dressing-room.md) | Follows | Outfits design (EPIC-14) |
| [dual-stick-body.md](dual-stick-body.md) | Follows | Right-stick body control (FEAT-220) |
| [far-forest-canopy.md](far-forest-canopy.md) | Follows | Far forest look targets and measured trade-offs; the draw method is D5's (`unity-port-plan.md`) |
| [far-terrain.md](far-terrain.md) | Follows | Far terrain accuracy targets; the mesh is D4's custom chunked terrain |
| [feature-opportunities.md](feature-opportunities.md) | Follows | Ranked feature ideas; the cards it made are sorted in `docs/ts-backlog-split.md` |
| [forest-sound.md](forest-sound.md) | Follows | Forest sound: quiet under snowy canopy, wind in the boughs (FEAT-356); recovered from the closed TS PR #838's branch |
| [ghost-lines-prototype/](ghost-lines-prototype/) | Follows | Ghost line extraction prototype (scripts and sample data) |
| [indexed-pack-archive.md](indexed-pack-archive.md) | TS only | HTTP Range reads for a hosted web page; a native build reads packs from disk |
| [licensing-and-attribution.md](licensing-and-attribution.md) | Follows | Credits text every build must ship |
| [lifts-weather-and-sun.md](lifts-weather-and-sun.md) | Follows | Lift mechanics, weather and sun position |
| [load-profile.md](load-profile.md) | TS only | Browser load timings; Unity load work measures its own |
| [outrun-mode.md](outrun-mode.md) | Follows | Outrun mode design |
| [perf-log.md](perf-log.md) | TS only | TS frame times, the baseline Unity must beat (`unity-spike-measure.md` compares the two) |
| [perf-pass-2026-11.md](perf-pass-2026-11.md) | TS only | Browser profile of the TS game |
| [real-structures.md](real-structures.md) | Follows | Unity-only: what real village buildings, lift towers, chairs and park rails look like, with sources (FEAT-854) |
| [resort-auto-pipeline.md](resort-auto-pipeline.md) | TS only | Pipeline and hosting design, now MapPacker's (EPIC-16) |
| [rider-physics.md](rider-physics.md) | Follows | The carving model the sim ports (D6) |
| [rpg-rider-stats.md](rpg-rider-stats.md) | Follows | Rider stats design (EPIC-13) |
| [shredfinder-ghost-and-gps.md](shredfinder-ghost-and-gps.md) | Follows | GoPro run ghosts and GPS |
| [steep-reference.md](steep-reference.md) | Follows | Steep's streamed terrain, as a reference for chunk and LOD work |
| [takeoff-physics.md](takeoff-physics.md) | Follows | Lips, side hits and kickers |
| [threejs-rendering-stack.md](threejs-rendering-stack.md) | TS only | three.js and WebGL2 choices; the Unity choices are D3 to D5 |
| [trick-system-roadmap.md](trick-system-roadmap.md) | Follows | Tricks, animation and scoring roadmap |
| [unity-spike-measure.md](unity-spike-measure.md) | Unity | Unity spike baseline against TS at the same views |
| [vail-resort-facts.md](vail-resort-facts.md) | Follows | Vail figures for checks and labels |
| [vegetation-and-landcover.md](vegetation-and-landcover.md) | Follows | Tree and landcover inputs; the pipeline half is MapPacker's |

A new research document for the port goes here and gets a row. A document that only the TS game needs goes in the TS repo.
