# Command-line options

Every command-line option and the dev console. Part of the [developer guide](../developer-guide.md).

## Command-line options and the dev console (FEAT-463, U-80)

`unity/Assets/Game/Options/` (`SnowboardAnywhere.Game.Options`, plain C# with no UnityEngine, so `dotnet test dotnet/SnowboardAnywhere.Options.Tests` covers it on CI) is the port of TS `params.ts`: every URL parameter is a command-line option with the same name and meaning, for the player and for batchmode tools alike. `?pack=vail&spot=china-bowl-north-rim/southwest&weather=cirrus&time=16&debug=moguls` is

```
SnowboardAnywhere.exe -pack vail -spot china-bowl-north-rim/southwest -weather cirrus -time 16 -debug moguls
```

- `RunOptions.Current` (`Options/Console/RunOptions.cs`, Unity side, since engine-free code keeps no mutable statics) is the run's options, parsed once from the process's command line and again at the start of every Play session; read the typed properties (`Pack`, `Spot`, `Weather`, `Cover`, `Hour`, `TimeNow`, `Debug`, `DebugHud`, `NoMoguls`, `X`, `Pitch`, ...), never `Environment.GetCommandLineArgs()`. A new option goes in `GameOptions.Specs` and in the table below.
- Spellings: `-name value`, `--name value`, `-name=value`, names in any case. A number takes the next word even when it starts with `-` (`-pitch -9.6`); bare `-debug` does not swallow a following option. The last of a repeated option wins.
- As in TS, a value that does not parse (a word not in the list, a number out of range, a time that is not `now` or 0 to 24) is left out; here each one, and each unknown option, also adds a line to `GameOptions.Warnings`, which the game logs at boot (`GameOptions:` lines in the player log). Unity's own flags (`-batchmode`, `-logFile`, `-screen-*`, `-force-*`, ...) and other tools' flags (`-out`, `-size`, `-month`, `-cloudtime`, `-helmet`, `-notrees`, `-nowells`, `-hidetrees`, `-treedump`, `-density`, the see-through still's `-trace` and `-tsground`, StillCapture's `-compare`, `-noocclusion` and `-midcards`, the tree measurer's `-views` and `-spots`, the perf run's `-vsync`, the Editor stills' and benches' `-t`, `-ride`, `-walk`, `-bench`, `-benchat`, `-speed`, `-seconds`, `-vsync`, SpikeMeasure's) pass through quietly.
- A release player (scripting define `SBA_RELEASE`, for U-93's packaging; no build sets it yet) is TS's hosted build: `-debug` gives no debug HUD (`DebugHud`), and there is no dev console.
- `-spot`: `SpotAt(docs/compare)` resolves `<spot>/<view>` of `-pack` (the TS form), `<pack>/<spot>` with `-view` (StillCapture's form, every view without it), or `<pack>/<spot>/<view>`. StillCapture reads it, so `-pack vail -spot china-bowl-north-rim/southwest` shoots that view; for its comma list (U-91) it resolves each piece the same way with the static `GameOptions.SpotAt(spot, pack, view, isSpot)`, where `isSpot` looks under `-compare` when given. The player does not read it (`-cam eye` takes `-x -y -h`). `App` lays `-rider`, `-lens`, `-stance` and `-lowgfx` over the loaded settings at boot, as TS `Game.ts` does.
- `-x -y -h` are the next ride's start (`RideFlow.LoadSpawn`, `Spawn.Over`), each over the saved map drop-in and then the resort start, `-h` in degrees, as TS `Session.ts` reads `?x= &y= &h=`. `-x` or `-y` makes a custom start (the menu shows Reset to resort start); `-h` alone only turns the resort start. A map drop-in, Reset to resort start and a resort switch clear them, as TS rewrites or drops them in the URL. Set from the console they move the next ride's start (and the held eye camera under `-cam eye`).
- The forest's before / after switches (`-notreelines`, `-evenstems`, `-notrim`, `-noimpostors`, `-noclumps`, `-clumpfar`, `-lod0`) go on `TreeRenderer.knobs` (`Trees/ForestKnobs.cs`) when the ride scene is built; `-notreelines` also takes the worn lines' moguls out of the ground (`TerrainLod.Init`). `-people` picks `PeoplePlan`'s mode. The sun shadow options (`-csm`, `-nocsm`, `-shadowtype`, `-shadowsize`) go through `GraphicsApply` with Settings > Graphics (`SettingsFlow.ApplyGraphics`), again when the console sets `-shadowtype` or `-shadowsize`.
- TS parameters the port leaves out are in `GameOptions.NotPorted` with the reason, which the warning prints when one is given: `headless`, `menuframe`, `account`, `touch`, `treelines`, `shadowahead`.
- Nothing outside `Game/Options/` looks an option up by name (FEAT-488): the App, the stills, the perf run, the Editor tools and benches read `RunOptions.Current` (a `StillStep` reads `scene.Options`; the engine-free `PackStream.DefaultPacksDir` takes `-packs` as a parameter), and `GameOptionsTests.NoOptionIsParsedOutsideOptions` fails on a `CommandArgs` or `GetCommandLineArgs()` lookup of one. A tool's own words (`-out`, `-size`, `-month`, ...) stay with `CommandArgs`. A tool given a bad value for a game option gets the option's warning and its default, where it used to stop; a required one (`StillCapture`'s `-x -y -h` without `-spot`) still stops it.
- `-packs` is read in one place, `PackStream.DefaultPacksDir()`: `-packs` (as a full path), else `SBA_PACKS`, else `packs/` beside the checkout. In a player with neither, a `packs` folder beside the exe or app becomes `SBA_PACKS` (`Boot/PlayerPacks.cs`).
- Live options in the game (`RideScene.OnOption`, `App.OnOption`): `-weather`, `-valleyfog` and `-time` redraw the conditions; `-lens` the goggle lens; `-nodeform` the snow dents; `-debug moguls` the mogul tint (not on a release build, as TS); `-inputView` is read each frame. `-weather` and `-lens` sit over Settings > Weather and Goggle lens until the player picks that setting (or resets the settings), which clears the option, as TS clears its weather override; `-time` always wins over Time of day, as in TS. `-cam fp` starts the ride camera in first person and, set mid-ride, switches it; `reset cam` goes back to Settings > Camera. `-cam eye` holds the menu's eye camera at `-x -y -h -pitch -fov -eye` (default: the resort's start, pitch 0, fov 75, 1.7 m) once the menu is live, the menu away; changing any of them moves it, `reset cam` brings the menu back, and set during a ride it waits for the next menu. TS's eye camera keys are not ported (`docs/port-decisions.md`).

**Dev console** (`Options/Console/DevConsole.cs`, made at boot from code in every scene of the player and the Editor's play mode, not in batchmode or a release player): **F1** opens and closes it (TS has no console; Backquote is free fly). A line is the same words as the command line, the first dash optional: `weather storm`, `time 16.5 -debug moguls`; `help` lists the live options, `show` the options set now, `reset weather` puts one back to its default; Up and Down walk the lines typed before, Escape closes it. Only the options marked live below can change mid-game (the rest are read at boot or when the world is built, and the console says so); whatever reads a live option reads it each frame or listens to `GameOptions.Changed`. `DevConsole.IsOpen` tells input code the keyboard is the console's.

| Option | Takes | Console | What |
| --- | --- | --- | --- |
| `-pack` | a slug | boot | resort pack to load (vail, breckenridge, bigsky, synth); none: the last played. A pack that is not on this PC opens the first-run screen |
| `-debug` | flag, or moguls, pad | live | bare (not on a release build): the HUD's tuning lines, the edge model's and the snow's numbers (`HudText`); on the 2D map an orange under-stroke on the runs scoring 0.3 or more for moguls, wider for a higher score (`BaseMap`, read when the resort's map is built); in the replay viewer I and O mark a span and L saves it as a main menu ghost take (`ReplayFlow.SaveTake`): `take-<n>.json` into the game's `StreamingAssets/attract/<resort>/`, listed in its `index.json` (in the Editor the repo's, in a player the install's), and it rides behind the menu at once. TS's lead tune sliders are `-lead`; its menu shot form is not ported (`docs/port-decisions.md`); moguls: tint the terrain by mogul amplitude (BUG-062); pad: the controller overlay (FEAT-137; `PadDebugOverlay`, read once at start) |
| `-rider` | ski, board | boot | ski or board |
| `-lens` | auto, rose, orange, yellow, green, blue, purple, clear, off | live | goggle lens, over Settings > Camera (FEAT-130) |
| `-stance` | regular, goofy | boot | over Settings > Gameplay > Stance (FEAT-139) |
| `-lowgfx` | flag | boot | the low preset, no shadows, sparse trees |
| `-cam` | eye, fp | live | fp: start in first person; eye: the still camera at eye height over x, y (DATA-008) |
| `-pitch` | number -90 to 90 | live | eye camera degrees up (negative is down); default 0 |
| `-fov` | number 1 to 179 | live | eye camera vertical degrees; default 75 |
| `-eye` | number >= 0 | live | eye camera metres above the ground; default 1.7 (no cap, BUG-126) |
| `-spot` | `<spot>/<view>` | live | the compare spot `<spot>/<view>` under `docs/compare/<pack>/` (TS: where P saves); StillCapture shoots that view's pose. `<pack>/<spot>[/<view>]` works too (StillCapture's form), and StillCapture takes a comma list of them |
| `-time` | now, or 0 to 24 | live | now, or the hour 0 to 24 (16.5 is 4:30 pm): the sun and the snow take it (BUG-084); none: the setting |
| `-weather` | clear, off, cirrus, few, scattered, broken, overcast, flurries, storm | live | the cloud cover, over the setting (FEAT-078) |
| `-bridgeguess` | flag | boot | add the segment-chord bridge detector |
| `-noimpostors` | flag | boot | no tree impostors (LOD2 crossed quads to the far edge instead) |
| `-nodeform` | flag | live | no snow deformation (FEAT-044) |
| `-valleyfog` | flag | live | force valley fog on |
| `-csm` | flag | boot | force cascaded shadows on |
| `-nocsm` | flag | boot | force cascaded shadows off |
| `-nomoguls` | flag | boot | flatten the mogul fields (FEAT-059) |
| `-mogulShape` | knobs | boot | the mogul shape knobs over the default shape, knobs `height`, `variety`, `skew`, `drop`, `wander`, `shelf`, `tight`, e.g. `height=1.4,drop=0.7` (any subset; the rest keep the default's). With no option the field is the default, `shelf=0.7,tight=0.7,variety=0.4,wander=0.15,skew=0.3` (`Sim.MogulShape.Default`: big bumps with hard shelves on the steep). `ported` is TS's field, and `ported,height=1.4` that field taller; left to right, a later knob wins. A knob it does not know, or a bad number, rides the default with a warning |
| `-wind` | knobs | boot | the clothes' flutter knobs over the defaults (`RiderBody.WindTune`, FEAT-756), knobs `amp` (the flap on a tight fit at full speed, m; 0.05), `rate` (the wave's speed, 1 the old quick ripple; 0.5), `from` (no flap below, m/s; 2), `full` (all of it from, m/s; 10, the bottom of cruising) `baggy` (the multiplier on a loose fit: a baggy bottom or a puffy, hoodie or tall-tee top; 1.6) `top` (the share of the flap the whole jacket takes below the collar, 0 to 1; 0.3; read when the rider is built), and `sleeve`, `torso`, `legs` (the most that part's cloth billows off the body, m; 0.03, 0.04, 0.04; read when the rider is built, and cut where another part is closer), e.g. `amp=0.08,rate=0.4` (any subset). The player and the ghost follow the same knobs. A knob it does not know, a bad, negative or infinite number, or `full` not above `from`, or `top` over 1 rides the defaults with a warning |
| `-lead` | knobs | live | the body's lead and the board's lag over the defaults, in seconds (`RiderBody.LeadTune`, TS ?debug's lead sliders): `upper` (the head and shoulders pose for where the rider will be that far ahead; 0.2, to 0.4), `hips` (the hips; 0.12, to 0.3) and `lag` (the board drawn that far behind the physics; 0.08, to 0.3), e.g. `upper=0.3,lag=0.1` (any subset). Only the player's body takes it. Set from the console it applies at once (Up brings back the last line to nudge one number), and `reset lead` goes back to the defaults. A knob it does not know, or a bad number, rides the defaults with a warning |
| `-closeCam` | knobs | live | the close camera's framing knobs over its default (`Cameras.ChaseCamera.Close`), in metres: `dist` back, `height` up, `clear` the least over the snow under it, `ahead` and `up` where it looks (in front of the rider, over the board), `sight` the least over the slope ahead, measured square to it, that it swings up over the rider to keep (0 turns the swing off), e.g. `height=3,ahead=2` (any subset; the default is `dist=3.2,height=2.8,clear=1.6,ahead=2.5,up=0.15,sight=2.4`). Each is clamped to 0 to 30 (`dist` from 0.5); set from the console it moves the camera on the next frame, and `reset closeCam` goes back to the default. A knob it does not know, or a bad number, rides the default with a warning |
| `-notreelines` | flag | boot | no worn tree lines and no glade trim (FEAT-333, FEAT-303) |
| `-notrim` | flag | boot | the glade trees keep their low branches (FEAT-303) |
| `-evenstems` | flag | boot | the generated stems scatter evenly, without clumps (FEAT-337) |
| `-snowdepth` | number >= 0 | boot | one snowpack depth everywhere, metres, for burying the shrubs (FEAT-159) |
| `-noclumps` | flag | boot | no clump impostors in the far forest (FEAT-292) |
| `-clumpfar` | number >= 0 | boot | metres the clump impostors reach at least; default 9000 (FEAT-292) |
| `-lod0` | number >= 0 | boot | metres the LOD0 branch-card trees reach, at least 10 (BUG-107; default 800 High, 400 Medium, 200 Low) |
| `-shadowtype` | basic, pcf, soft, off | live | the sun shadow filter; off: no sun shadows (FEAT-237). basic is URP's hard shadows, pcf soft at Low quality (4 taps), soft (the default) soft at the pipeline's quality |
| `-shadowsize` | number >= 1 | live | the sun shadow map's side in texels; default 4096 High, 2048 otherwise (FEAT-237); URP takes the nearest power of two from 256 to 8192 |
| `-yetiodds` | number 0 to 1 (clamped) | live | the chance a boundary rope crossing wakes the yeti, 0 to 1; default 1/30 (FEAT-305) |
| `-people` | center, sitters, off | boot | center: a skier pair across every static-people spot; sitters: a sitting snowboarder; off: none (FEAT-307) |
| `-boardRange` | number > 0 | boot | the lift boarding zone radius, metres; default 28 (FEAT-323); the gold ring is drawn at it |
| `-x` | number | live | spawn (or eye camera) pack metres east; a drop-in, Reset to resort start or a resort switch clears it |
| `-y` | number | live | spawn (or eye camera) pack metres north |
| `-h` | number | live | spawn (or eye camera) heading, degrees clockwise from north |
| `-view` | a view id | live | the view of a `<pack>/<spot>` given to -spot (StillCapture's spelling) |
| `-packs` | a path | boot | the folder holding the packs; default `SBA_PACKS`, else `packs/` beside the checkout |
| `-debugMoguls` | flag | live | the same as `-debug moguls` (U-43's spelling) |
| `-roadsOnSnow` | flag | boot | the Roads and trails on snow setting on (U-54's StillCapture flag) |
| `-menuStill` | a path | boot | save the main menu's screen to this PNG (U-71) |
| `-menuPicker` | flag | boot | -menuStill shoots the menu with the resort picker open (U-74) |
| `-menuStillAt` | number >= 0 | boot | seconds the menu is live before `-menuStill` saves; default 8 (U-71) |
| `-hudStill` | a path | boot | save a HUD still to this PNG (U-73) |
| `-hudStillAt` | number >= 0 | boot | seconds before `-hudStill` saves (U-73) |
| `-hudStillMode` | free, trial, outrun | boot | the mode -hudStill rides; default free (U-73) |
| `-inputView` | flag | live | the input display on (U-73) |
| `-accounts` | flag | boot | open the menu's account panel once the menu is live |
| `-uiStill` | a path | boot | save the settings and pause stills into this folder (U-72) |
| `-lineAssist` | knobs | live | the line assist through the baked glade lines (`Sim.LineAssistTune`, FEAT-769) over the jump mode's own (Arcade on, Realistic off): `off`, `on` (Arcade's), then knobs `pull` and `speed` (the pull's and the speed check's strength, 0 off, 1 Arcade's), `rate` (the pull's heading rate, rad/s; 0.8), `aim` (how far along the centreline it aims, m; 6), `cone` (degrees off the line past which there is none; 35), `free` (the share of the stick steered against it that lets go of it completely; 0.25), `ahead` (how far ahead the check looks for a turn, m; 18) and `check` (the check's most drag, m/s²; 3), e.g. `pull=0.5,speed=0.3` (any subset; left to right, a later word wins). Set from the console it applies at once, and a time trial run in progress is cancelled. An unknown knob or a bad or negative number rides the mode's assist with a warning |
| `-outrunSeed` | number 0 to 4294967295 | boot | fix every Outrun run's seed (tests); none: a fresh seed each run (U-63) |
| `-perf` | a path | boot | measure the frame cost at the `-perfSpots` views and on a ride, write this JSON and quit (`tools/perf_budgets.mjs`, [Perf budgets](testing.md#perf-budgets-feat-466-u-92)) |
| `-perfSpots` | paths | boot | the `spot.json` files `-perf` holds the eye camera at, `;` between them |
| `-perfPreset` | low, medium, high | boot | the Graphics detail level `-perf` measures, over the default settings |
| `-perfHold` | number >= 0 | boot | seconds `-perf` measures each view; default 10 |
| `-perfRide` | number >= 0 | boot | seconds `-perf` rides standing, then tucking; default 10 |
| `-perfAblate` | flag | boot | at each `-perf` view, also time the frame with each scene group hidden in turn and without the shadow pass (`--ablate`, [Perf budgets](testing.md#perf-budgets-feat-466-u-92)) |
| `-perfTerms` | flag | boot | at each `-perf` view, also time the frame with each term of the terrain shader off in turn, each between two windows of the shipped shader (`--terms`, [Perf budgets](testing.md#perf-budgets-feat-466-u-92)) |
| `-mapStill` | a path | boot | save the map and the mountain view stills into this folder |
| `-dualsenseTest` | flag | boot | the DualSense test panel |
| `-quitAfter` | number >= 0 | boot | quit this many seconds after the menu goes live, or with exit code 1 when it is not live 180 s after start (the player smoke test, `tools/pc-runner/player_smoke.ps1`) |
| `-get` | a slug | boot | on the first-run screen (no pack to load), pick that resort's row once the list is in: it downloads and opens. An unlisted slug logs `FirstRun: -get <slug> is not a resort in the list`. Ignored when a resort loads (the smoke test's `-FreshInstall`) |

Not ported: `headless`, `menuframe`, `account`, `touch`, `treelines` and `shadowahead` (`GameOptions.NotPorted` has each reason). TS `hosted` is not an option: it is the build type.
