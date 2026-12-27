# Wiki map: where things live

Pointers only: a path, and after `#` a symbol that must appear in that file. How something behaves is in the code and its tests, so open the file before you answer. CI (`tools/ci/repo_rules.py`) fails when a path here is gone or its symbol has left the file. A broken pointer gets fixed in the same PR; never guess the new home. The agent team (`docs/dev/agent-team.md`) reads this first. Rules for working here are in `CLAUDE.md`, and area pages are in `docs/developer-guide.md`.

## Starting on the repo
- What to read, in order: `docs/HANDOFF.md#Read order`
- Picking up a card with this repo's commands: `docs/HANDOFF.md#Picking up a card`
- Where the port stands, the open Phase 8 cards and register rows: `docs/HANDOFF.md#Where the port stands`
- What the game does for a player, every key and setting (the README is the one-page summary): `docs/game-guide.md#Settings`

## Sim (physics, plain C#, double precision)
- Package root: `unity/Packages/com.snowboardanywhere.sim/Runtime/`, built outside Unity by `dotnet/SnowboardAnywhere.Sim/SnowboardAnywhere.Sim.csproj`
- Rider state and the per-step entry point: `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider.cs#Update`
- One physics step: `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Ride.cs#RideStep`
- Tuning constants: `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Tuning.cs#Tuning`
- L2 / R2 on the snow (swing, dig, tuck, air spin): `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Swing.cs#Swing`, what a pull means `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Pull.cs#Pull`, R1 / L1 flips `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Flips.cs#Flips`, the input log `unity/Assets/Game/Ride/InputLog.cs#InputLog`, the air `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/AirSwing.cs#AirSwing`, the stick's way down `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Downhill.cs#Downhill`, butters `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Butter.cs#Butter`, the forces `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Brake.cs#Brake`; how they work: `docs/dev/ride.md#The triggers on the snow`
- Crashes: `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Crash.cs#Crash`
- Riding quality events (turn ends, landings, falls): `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/TurnTracker.cs#TurnTracker`, `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Types.cs#TurnEnded`
- Ground and colliders: `unity/Packages/com.snowboardanywhere.sim/Runtime/Ground.cs#IGround`, `unity/Packages/com.snowboardanywhere.sim/Runtime/Collider.cs#Collider`
- Terrain from a pack's DEM: `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/DemGround.cs#DemGround`
- The mountains past the resort in finer detail than their ground (which way they face, how much is rock; baked from the pack's `mid` and `far` heights): `unity/Assets/Game/Terrain/ReliefMap.cs#ReliefMap`, handed to the shader by `unity/Assets/Game/Terrain/Shaders/TerrainRelief.cs#TerrainRelief`, drawn by `unity/Assets/Game/Terrain/Shaders/TerrainRelief.hlsl`
- The rock satellites saw on them in winter (optional pack layer; mixed with that map's rock and drawn with it, `-farRock` picks how): the image `unity/Packages/com.snowboardanywhere.pack/Runtime/WinterRock.cs#WinterRock`, the mix and its debug switch `unity/Assets/Game/Terrain/WinterRockMap.cs#WinterRockMap`
- Busy groomers bumping up through the day: the snow `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/AfternoonBumps.cs#AfternoonBumps`, the clock's share `unity/Assets/Game/Riding/DaySnow.cs#DaySnow`, drawn by `unity/Assets/Game/Terrain/TerrainMoguls.cs#TerrainMoguls`
- Park shapes built into the snow (the terrain edit layer, tabletop jumps, the `-parkTest` line): `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/TerrainEdits.cs#TerrainEdits`, the lanes' groomed snow `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/LaneSnow.cs#LaneSnow` and `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/SmoothSnow.cs#SmoothSnow`, `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/JumpShape.cs#JumpShape`, `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/JumpLine.cs#JumpLine`, `unity/Assets/Game/Ride/ParkTestLine.cs#ParkTestLine`, the pack's parks placed: `unity/Assets/Game/Ride/PackParks.cs#PackParks`, `unity/Assets/Game/Riding/RideScene.Park.cs#BuildParks`; how they shade and their dye lines: `unity/Assets/Game/Terrain/Shaders/TerrainPark.hlsl`; how they work: `docs/dev/park.md#Park jumps`; the command line check of a pack's or a proposed park: `dotnet/SnowboardAnywhere.ParkCheck/Checker.cs#Checker`, `docs/dev/park.md#The park check`
- Park signs, fences and entrances: where the fence runs `unity/Assets/Game/Props/ParkEdge.cs#ParkEdge`, what stands there `unity/Assets/Game/Props/ParkFurniture.cs#ParkFurniture`, its paint `unity/Assets/Game/Props/ParkPaintwork.cs#ParkPaintwork`, the net `unity/Assets/Game/Props/Resources/ParkNet.shader`; how they work: `docs/dev/park.md#Signs, edges and the entrance (FEAT-556)`
- Park rails and boxes and grinding: the shape `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/JibShape.cs#JibShape`, the grind `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Grind.cs#Grind`, its balance, presses and what tipping off costs (`-grind`) `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/GrindTune.cs#GrindTune`, his weight on the stick and how hard a balance is `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/BalanceTask.cs#BalanceTask`, the help onto one and the held boardslide `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/RailAim.cs#RailAim`, its camera and slow motion `unity/Assets/Game/Camera/ChaseCamera.Grind.cs#FollowGrind`, drawn by `unity/Assets/Game/Props/ParkJibs.cs#ParkJibs`, heard in `unity/Assets/Game/Audio/Dsp/RideAudio.cs#Grind`; how they work: `docs/dev/park.md#Rails and boxes (FEAT-555)`
- The superpipe (`-pipeTest`): the shape and its unrolled sheet `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/PipeShape.cs#PipeShape`, riding it `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/PipeRide.cs#PipeRide`, its air `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/PipeAir.cs#PipeAir`, dropping in off its deck `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/PipeDrop.cs#PipeDrop`, a crash in it `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/PipeSlide.cs#PipeSlide`, the snow round it `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/PipeSnow.cs#PipeSnow`, a pack's pipes `unity/Assets/Game/Ride/PackParks.Pipes.cs#LayPipes`, the test pipe `unity/Assets/Game/Ride/PipeTestLine.cs#PipeTestLine`, its cameras `unity/Assets/Game/Camera/ChaseCamera.Pipe.cs#FollowPipe`, a scripted run shot in the player `unity/Assets/Game/App/PipeStills.cs#PipeStills`, drawn by `unity/Assets/Game/Props/PipeMesh.cs#PipeMesh`; how it works: `docs/dev/park.md#The superpipe (FEAT-554)`
- Drawn terrain LOD (chunk choice, stitching, drawn heights), engine-free: `unity/Assets/Game/Terrain/TerrainQuadtree.cs#TerrainQuadtree`; its Unity host: `unity/Assets/Game/Terrain/TerrainLod.cs#TerrainLod`
- The mountains' shade at low sun (a horizon map; `docs/dev/sky.md` > The mountains' shade): the sweep `unity/Assets/Game/Terrain/HorizonSweep.cs#HorizonSweep`, its heights `unity/Assets/Game/Terrain/HorizonGrid.cs#HorizonGrid`, when it is baked and what is lit `unity/Assets/Game/Terrain/HorizonMap.cs#HorizonMap`, on the GPU `unity/Assets/Game/Terrain/MountainShade.Unity.cs#MountainShade` and `unity/Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl`
- JS number semantics for bit-exact parity: `unity/Packages/com.snowboardanywhere.sim/Runtime/DetMath.cs#DetMath`
- Seeded random numbers: `unity/Packages/com.snowboardanywhere.sim/Runtime/Rng.cs#Rng`
- Shared SmoothStep, segment distance and point in polygon: `unity/Packages/com.snowboardanywhere.sim/Runtime/Geom2D.cs#Geom2D`
- Modes (time trial, Outrun, replays, saves): `unity/Packages/com.snowboardanywhere.sim/Runtime/Gameplay/`
- The modelled rider (Settings > Rider model): `unity/Assets/Game/Rider/RiderRigModel.cs#RiderRig`, the import and its list `unity/Assets/Game/Rider/Editor/RiderModelImport.cs#RiderModelImport`, `unity/Assets/Game/Rider/RiderModels.cs#RiderModels`; the Blender build `tools/rider_model/`
- Time trial walls, beacons and ghost: `unity/Assets/Game/Riding/TrialWorld.cs#TrialWorld`, `unity/Assets/Game/Props/TrialRoute.cs#TrialRoute`, `unity/Assets/Game/Rider/GhostRider.cs#GhostRider`
- Ghost styles, aura, wake and trail: `unity/Assets/Game/Rider/GhostLook.cs#GhostLook`, `unity/Assets/Game/Rider/GhostAura.cs#GhostAura`, `unity/Assets/Game/Rider/GhostWake.cs#GhostWake`, `unity/Assets/Game/Rider/GhostTrail.cs#GhostTrail`, `unity/Assets/Game/Rider/GhostFire.cs#GhostFire`
- Ghost abilities (the path under the player's board): `unity/Assets/Game/Rider/GhostPatch.cs#GhostPatch`, `unity/Assets/Game/Rider/GhostBanks.cs#GhostBanks`, `unity/Assets/Game/Rider/GhostMelt.cs#GhostMelt`, `unity/Packages/com.snowboardanywhere.sim/Runtime/SnowConditions.cs#ISnowPatch`, `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Jumps.cs#BermTurn`
- The lift name signs over the loading points: `unity/Assets/Game/UI/Hud/LiftSigns.cs#LiftSigns`, `unity/Assets/Game/UI/Hud/LiftSignLook.cs#LiftSignLook`
- The race against the ghost (gaps, pass) and its HUD marker: `unity/Packages/com.snowboardanywhere.sim/Runtime/Gameplay/GhostRace.cs#GhostRace`, `unity/Assets/Game/UI/Hud/GhostMarker.cs#GhostMarker`
- The minimap: `unity/Assets/Game/UI/Map/MiniMap.cs#MiniMap`
- Terrain parks: the pack's `parks` block `unity/Packages/com.snowboardanywhere.pack/Runtime/Parks.cs#ParksBlock` (read as `unity/Packages/com.snowboardanywhere.pack/Runtime/Features.cs#Parks`, for the map and the snow alike), on the 2D map `unity/Assets/Game/UI/Map/ParkLayer.cs#ParkLayer`, painted by `unity/Assets/Game/UI/Map/ParkPaint.cs#ParkPaint`
- The map's engine-free cores (2D view, base image, mountain view orbit, flight and marks): `unity/Assets/Game/UI/Map/MapViewport.cs#MapViewport`, `unity/Assets/Game/UI/Map/BaseMap.cs#BaseMap`, `unity/Assets/Game/UI/Map/MountainOrbit.cs#MountainOrbit`, `unity/Assets/Game/UI/Map/MountainMarks.cs#MountainMarks`, the map's text `unity/Assets/Game/UI/Map/MapText.cs#MapText`, their input rules over a `MapInput` snapshot `unity/Assets/Game/UI/Map/MapControls.cs#MapControls` (read in `unity/Assets/Game/UI/Map/MapScreen.cs#ReadInput`); tests in `dotnet/SnowboardAnywhere.Map.Tests/`
- The menu's ghosts: `unity/Assets/Game/UI/AttractGhosts.cs#AttractGhosts`
- The menu's generated ghost takes (the start-run bot): `unity/Assets/Game/Ride/GhostLines/AttractRide.cs#AttractRide`, `unity/Assets/Game/Ride/GhostLines/GhostLineBot.cs#GhostLineBot`, `unity/Assets/Game/Ride/Editor/AttractRideTool.cs#AttractRideTool`
- The main menu's title facts and resort card line: `unity/Assets/Game/UI/MenuInfo.cs#MenuInfo`

## Sim tests and golden traces
- Tests: `dotnet/SnowboardAnywhere.Sim.Tests/`, run with `dotnet test dotnet/SnowboardAnywhere.Sim.Tests`
- Trace loader: `dotnet/SnowboardAnywhere.Sim.Tests/Traces.cs#Trace`
- TS trace names to C# members: `dotnet/SnowboardAnywhere.Sim.Tests/TraceNames.cs#TraceNames`
- Step-by-step trace comparison: `dotnet/SnowboardAnywhere.Sim.Tests/TraceStepTests.cs#TraceStepTests`
- Golden traces, recorded in the TS repo: `fixtures/traces/` (the `*-preset` pair from the C# sim on the default mogul shape: `TraceRecordTests`)
- Format and how to re-record: `docs/dev/testing.md#Physics traces`

## Performance
- The measured run in the player (`-perf`): `unity/Assets/Game/App/Perf/PerfRun.cs#PerfRun`
- The report's rows and statistics: `unity/Assets/Game/App/Perf/PerfReport.cs#FrameStats`
- What each scene group and the shadow pass cost (`--ablate`): `unity/Assets/Game/App/Perf/PerfAblation.cs#PerfAblation`
- What each term of the terrain shader costs (`--terms`): `unity/Assets/Game/App/Perf/PerfTerms.cs#PerfTerms`, switches `unity/Assets/Game/Terrain/Shaders/TerrainTerms.cs#TerrainTerms`
- Load step timing (each load's `App: load:` line, the report's `load`): `unity/Assets/Game/World/LoadLog.cs#LoadLog`
- Tile timing per set (the report's `tiles`): `unity/Assets/Game/App/Perf/PerfReport.cs#TileRow`
- Budgets and the tool that checks them: `tools/perf_budgets.json`, `tools/perf_budgets.mjs#check`
- How to run it: `docs/dev/testing.md#Perf budgets`
- The GPU round (pending GPU checks of merged PRs, one run, one page): `tools/gpu_round.mjs#planRound`, `.github/workflows/unity-stills.yml`, `.github/workflows/gpu-round.yml`, `docs/pc-runner.md#The GPU round`

## Where the sim meets Unity
- Pack and Unity coordinates: `unity/Assets/Game/World/WorldFrame.cs#WorldFrame`
- Values a pack and the game share (MapPacker's contract copy, `node tools/sync_contract.mjs`): `unity/Packages/com.snowboardanywhere.pack/Runtime/PackContract.cs#PackContract`, the game's one instance `unity/Assets/Game/World/ShippedContract.cs#ShippedContract`
- Pack formats the game reads (MapPacker's Readable formats): `unity/Packages/com.snowboardanywhere.pack/Runtime/PackFormats.cs#PackFormats`, shipped as `unity/Assets/StreamingAssets/pack/reads.json`, checked in `unity/Packages/com.snowboardanywhere.pack/Runtime/PackReader.cs#PackFormats`
- The ride loop that steps the sim: `unity/Assets/Game/Ride/RideDriver.cs#RideDriver`
- The production ride scene: `unity/Assets/Game/Riding/RideScene.cs#RideScene`
- Riding a lift (E, the picker, the prompt): `unity/Assets/Game/Ride/RideSession.cs#RideSession`, `unity/Assets/Game/App/LiftFlow.cs#LiftFlow`, `unity/Assets/Game/App/LiftPick.cs#LiftPick`; the rider's own chair and cabin: `unity/Assets/Game/Lifts/RiderChair.cs#RiderChair`, placed by `unity/Assets/Game/Riding/RideScene.Lifts.cs#RideScene`; the other riders seated on the lifts: `unity/Assets/Game/People/LiftRiders.cs#LiftRiders`, drawn by `unity/Assets/Game/People/CrowdView.cs#CrowdView`
- The rider on foot and seated: `unity/Assets/Game/Rider/RiderView.Foot.cs#RiderView`, `unity/Assets/Game/Rider/GearCarry.cs#GearCarry`, `unity/Assets/Game/Rider/RiderView.Seated.cs#RiderView`
- Where a lift bends, and what follows the bend: `unity/Packages/com.snowboardanywhere.sim/Runtime/Gameplay/LiftBends.cs#LiftBends`, `unity/Assets/Game/Lifts/LiftRuntime.Bends.cs#LiftRuntime`
- Lift rules without Unity (maze plans and rope walls, rebuilds, reveal, boarding): `unity/Assets/Game/Lifts/LiftLines.cs#LiftLines`, `unity/Assets/Game/Lifts/LiftNetwork.cs#LiftNetwork`; their meshes `unity/Assets/Game/Lifts/LiftLines.Unity.cs`, `unity/Assets/Game/Lifts/LiftNetwork.Unity.cs`
- Real materials for buildings, lifts, park features and bridges (textures, shader): `unity/Assets/Game/World/Built/BuiltLook.Unity.cs#BuiltLook`, `unity/Assets/Game/World/Built/BuiltSurface.cs#BuiltSurfaces`, `unity/Assets/Game/World/Shaders/Surface.hlsl`, a wall's windows `unity/Assets/Game/World/Shaders/Facade.hlsl`; the pieces `unity/Assets/Game/Buildings/BuildingKit.cs#BuildingKit` (colours `unity/Assets/Game/Buildings/BuildingDress.cs#BuildingDress`), `unity/Assets/Game/Lifts/LiftKit.cs#LiftKit` (cabins `unity/Assets/Game/Lifts/LiftKit.Cabin.cs`, stations and their name panels `unity/Assets/Game/Lifts/LiftKit.Station.cs`, surface lifts `unity/Assets/Game/Lifts/LiftKit.Surface.cs`; all lifts drawn together by `unity/Assets/Game/Lifts/LiftCarriers.cs#LiftCarriers`), `unity/Assets/Game/Props/JibKit.cs#JibKit`, `unity/Assets/Game/Roads/BridgeKit.cs#BridgeKit`
- The ride's modes, keys and frame order (pick, restart, pause, map, trial, Outrun): `unity/Assets/Game/App/RideModes.cs#RideModes`, its Unity side `unity/Assets/Game/App/RideFlow.Host.cs#RideFlow`, E and the strap `unity/Assets/Game/App/LiftKeys.cs#LiftKeys`
- The replay viewer and the rewind (K, Backspace): `unity/Assets/Game/App/ReplayFlow.cs#ReplayFlow`, `unity/Packages/com.snowboardanywhere.sim/Runtime/Gameplay/ReplayViewer.cs#ReplayViewer`
- The eye camera's keys, P and the menu shot form: `unity/Assets/Game/App/EyeFlow.cs#EyeFlow`, the walk `unity/Assets/Game/World/EyeWalk.cs#EyeWalk`, the files `unity/Assets/Game/App/EyeShotFiles.cs#EyeShotFiles` and `unity/Assets/Game/App/MenuShotFiles.cs#MenuShotFiles`, the form `unity/Assets/Game/UI/MenuShotForm.cs#MenuShotForm`
- The `-debug` menu take (I / O / L in the replay viewer): `unity/Assets/Game/App/ReplayFlow.cs#SaveTake`, the file and its index.json `unity/Assets/Game/App/TakeFiles.cs#TakeFiles`; the `-lead` knobs `unity/Assets/Game/Rider/LeadTune.cs#LeadTune`
- What the settings make of the ride scene's look (fov, lens, trees, flakes, sky clock, weather, new snow): `unity/Assets/Game/Riding/SceneLook.cs#SceneLook`
- The line assist through the baked glade lines (pull, speed check, `-lineAssist`): `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/LineAssist.cs#LineAssist`, its walk ahead `unity/Packages/com.snowboardanywhere.sim/Runtime/Terrain/TreeLines.cs#TreeLines`
- What holding jump costs (the loaded ollie on the press balance, the flat charge's bleed, the press button's cancel, `-jumpHold`): `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/JumpHold.cs#JumpHold`
- Spins, flips and pops started late, ramp speed and the kicker's launch (`-airTrick`): `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/AirTune.cs#AirTune`, used in `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Jumps.cs#Jumps`
- Skating, on the button and on his own (`-autoSkate`): `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/Skater.cs#Skater`, its numbers `unity/Packages/com.snowboardanywhere.sim/Runtime/Rider/SkateTune.cs#SkateTune`; how it is drawn: the boot `unity/Assets/Game/Rider/SkateStride.cs#SkateStride`, the body `unity/Assets/Game/Rider/RiderSkate.cs#RiderView`
- What the settings make of the rider, the controller and Outrun (press balance, stance, fall line, jump height, pad, dead zones): `unity/Assets/Game/App/RideSettings.cs#RideSettings`
- The settings screen's draft, resets and search, and the step rules it shares with the pause menu: `unity/Assets/Game/UI/Settings/SettingsEditor.cs#SettingsEditor`, `unity/Assets/Game/UI/Settings/RowStep.cs#StepRule`
- The Feature flags page and how to add one: `docs/dev/app.md#Settings, the pause menu and menu navigation`, `unity/Assets/Game/UI/Settings/SettingsRows.cs#Flag`, what each named choice stands for `unity/Assets/Game/UI/Settings/FlagOptions.cs#FlagOptions`
- The gear room: `docs/dev/app.md#The gear room`, `unity/Assets/Game/App/GearRoom.cs#GearRoom`, its rows `unity/Assets/Game/UI/Settings/GearRows.cs#GearRows`, the boards and boots on its walls `unity/Assets/Game/App/GearWall.cs#GearWall`, the yeti in it `unity/Assets/Game/App/GearYeti.cs#GearYeti`, when he sips and looks `unity/Assets/Game/Monster/LodgeManners.cs#LodgeManners`
- The boards you can ride and the strapless boots: `docs/dev/rider.md#The boards and the strapless boots`, on the rig `unity/Assets/Game/Rider/RiderRigGear.cs#RiderRig`, their art `tools/gear_art/README.md`
- The colour wheel and the outfits you keep: `docs/dev/app.md#The gear room`, `unity/Assets/Game/UI/Settings/ColourSheet.cs#ColourSheet`, `unity/Assets/Game/UI/Settings/OwnOutfits.cs#OwnOutfits`
- The pause menu's words: `unity/Assets/Game/UI/Settings/PauseText.cs#PauseText`
- Input rules on plain snapshots (tested in `dotnet/SnowboardAnywhere.Input.Tests`): the ride `unity/Assets/Game/Ride/RideMapping.cs#RideMapping`, the camera `unity/Assets/Game/Camera/CameraMapping.cs#CameraMapping`, the menus `unity/Assets/Game/UI/Settings/MenuIntents.cs#MenuIntents`, focus `unity/Assets/Game/UI/Settings/MenuIntents.cs#NavFocus`, binding paths `unity/Assets/Game/UI/Settings/BindingPaths.cs#KeyPath`, replay keys `unity/Assets/Game/App/ReplayKeyMap.cs#ReplayKeyMap`; the Input System adapters fill them (`RideControls`, `CameraControls`, `MenuNav`, `unity/Assets/Game/UI/Settings/Bindings.cs#ReadDevices`)
- The camera and spray math without Unity, and their goldens: `unity/Assets/Game/Camera/ChaseCamera.cs#ChaseCamera`, the room it keeps for the gauge `unity/Assets/Game/Camera/ChaseCamera.Room.cs#StandBack`, `unity/Assets/Game/Vfx/SprayEmitter.cs#SprayEmitter`, `unity/Assets/Game/App/TracksideCamera.cs#TracksideCamera`, `unity/Assets/Game/World/Float3.cs#Float3`, `unity/Assets/Game/Camera/Editor/CameraGolden.cs#CameraGolden`, `unity/Assets/Game/Vfx/Editor/SprayGolden.cs#SprayGolden`
- The yeti's model, distances, faces and fur: `unity/Assets/Game/Monster/YetiBody.cs#YetiBody`, `unity/Assets/Game/Monster/YetiFace.cs#YetiFace`, `unity/Assets/Game/Monster/YetiHair.cs#YetiHair`, `unity/Assets/Game/Monster/Resources/YetiFur.hlsl`, his lodge poses `unity/Assets/Game/Monster/MonsterView.Lodge.cs`, the Blender scripts `tools/yeti_model/README.md`
- The Outrun monsters drawn, their snow puffs and the eat sequence: `unity/Assets/Game/Monster/Monsters.cs#Monsters`, `unity/Assets/Game/Monster/MonsterEat.cs#MonsterEat`, its engine-free timeline `unity/Assets/Game/Monster/EatTimeline.cs#EatTimeline`, the bursts `unity/Assets/Game/Vfx/PuffRing.cs#PuffRing` and `unity/Assets/Game/Vfx/Puffs.cs#Puffs`
- The UI root and its sRGB blending (translucent fills as the browser draws them): `unity/Assets/Game/App/AppScreens.cs#UiPanel`, `unity/Assets/Game/UI/SrgbPanel.cs#SrgbPanelPass`

## Sound
- The board's sounds and the rider's voice (a folder of recordings a slot): the slots `unity/Assets/Game/Audio/Dsp/SoundTakes.cs#FolderOf`, the levels `unity/Assets/Game/Audio/Dsp/BoardMix.cs#Of`, landings `unity/Assets/Game/Audio/Dsp/BoardSound.cs#Lands`, what the rider says `unity/Assets/Game/Audio/Dsp/RiderVoice.cs#Maybe`
- Hearing them outside the game: `tools/ride_sounds/listen.py#measure`, the clips in `docs/compare/unity/audio/ride/`

## Build it (the maintainer's resort search and builds)
- The companion service's routes and gate: `dotnet/SnowboardAnywhere.BuildIt/ResortService.cs#ResortService`
- A build's state from gh's JSON: `dotnet/SnowboardAnywhere.BuildIt/BuildProgress.cs#RunState`
- The game's watcher: `unity/Assets/Game/Packs/Builds/BuildWatch.cs#BuildWatch`
- The picker's search and build rows: `unity/Assets/Game/Packs/Builds/ResortBuilds.cs#ResortBuilds`
- The shared typed HTTP helper: `unity/Assets/Game/Accounts/Model/Rest.cs#Send`

## Forest streaming
- Instance pages, the upload budget and the wait for the ground: `unity/Assets/Game/Trees/TreePages.cs#Upload`
- Indirect draw indices (LOD, extra kit, shadow, capacity): `unity/Assets/Game/Trees/TreeDrawMap.cs#DrawCap`
- LOD band edges for the Trees setting: `unity/Assets/Game/Trees/TreeBands.cs#Edges`
- Where the trees hand the far forest on (clumps or the terrain's timber, the stream's reach): `unity/Assets/Game/Trees/TreeBands.cs#Handover`
- How leafless a pack's far forest reads (the hardwood packs' grey-brown far forest): `unity/Assets/Game/Trees/Generation/Clumps.cs#BareStand`, `unity/Assets/Game/Trees/Shaders/ForestBare.hlsl`
- The tree kit's budgets, its stills and the ride-in clip: `unity/Assets/Game/Trees/Kit/Bake/TreeKitBudget.cs#Breaks`, `unity/Assets/Game/Trees/Editor/TreeShot.cs#Shoot`, `tools/canopy_clip.mjs`
- The forest check's crown cover and its chase views: `unity/Assets/Game/Trees/Generation/CrownCover.cs#Around`, `unity/Assets/Game/Camera/ChaseStill.cs#Eye`, `tools/forest_check.mjs`
- The GPU side (cull, draws, buffer growth): `unity/Assets/Game/Trees/TreeRenderer.cs#Draw`
