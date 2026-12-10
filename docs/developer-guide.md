# Developer guide

The detail behind the top-level README, one page per area under [dev/](dev/): setup, the C# conventions,
each system's code and tools, tests, CI, releases, and the TS game's reference. The pipeline that builds resort packs is in
[MapPacker-SnowboardAnywhere](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere) (EPIC-16). Process docs: [HANDOFF.md](HANDOFF.md)
(current state), [BOARD.md](BOARD.md) (kanban), [workspace-and-sessions.md](workspace-and-sessions.md)
(where things live, multi-session rules). Plan of record: [bonvo-teardown-and-build-plan.md](bonvo-teardown-and-build-plan.md).

## Pages

Each area has its own page under `dev/`, so changes to one area don't collide in one file. A new section goes on its area's page; a new area gets a page and a row here.

| Page | Sections |
| --- | --- |
| [Setup](dev/setup.md) | Machine setup, opening the project, editors and the command-line builds. |
| [C# conventions](dev/csharp-conventions.md) | [C# conventions](dev/csharp-conventions.md#c-conventions-feat-494) |
| [Tests and checks](dev/testing.md) | [Unity tests and the CI license](dev/testing.md#unity-tests-and-the-ci-license-feat-464-u-90-decision-d7); [Spot stills, side stacks and the ride check](dev/testing.md#spot-stills-side-stacks-and-the-ride-check-feat-465-u-91); [Physics traces](dev/testing.md#physics-traces-feat-398) |
| [CI](dev/ci.md) | [Checks in CI](dev/ci.md#checks-in-ci); [README update](dev/ci.md#readme-update-readme-updateyml) |
| [Releases](dev/releases.md) | [Releases](dev/releases.md#releases) |
| [Unity jobs on Drew's PC](pc-runner.md) | Unity verify, Player build, Unity stills and Release build from the Actions tab, on the self-hosted runner `sba-pc-unity` (FEAT-512): setup, the tray, the safety model, dispatching, taking it offline |
| [World](dev/world.md) | [World frame, pack streaming and still capture](dev/world.md#world-frame-pack-streaming-and-still-capture-feat-429-u-40); [Production terrain](dev/world.md#production-terrain-feat-430-u-41); [Terrain look](dev/world.md#terrain-look-feat-431-u-42); [Moguls](dev/world.md#moguls-feat-432-u-43); [Roads, bridges and the piste overlay](dev/world.md#roads-bridges-and-the-piste-overlay-feat-443-u-54); [Lifts](dev/world.md#lifts-feat-441-u-52); [Buildings and station shelters](dev/world.md#buildings-and-station-shelters-feat-442-u-53); [SLOW signs, boundary rope, landmarks and trial gates](dev/world.md#slow-signs-boundary-rope-landmarks-and-trial-gates-feat-444-u-55) |
| [Snow](dev/snow.md) | [Snow tracks and deformation](dev/snow.md#snow-tracks-and-deformation-feat-438-u-49); [Tree wells](dev/snow.md#tree-wells-feat-437-u-48); [Bootprints and the board step-off](dev/snow.md#bootprints-and-the-board-step-off-feat-440-u-51); [Snow spray, landing burst and falling snow](dev/snow.md#snow-spray-landing-burst-and-falling-snow-feat-439-u-50) |
| [Trees](dev/trees.md) | [Tree generator](dev/trees.md#tree-generator-feat-433-u-44); [Tree instancing, LOD and impostors](dev/trees.md#tree-instancing-lod-and-impostors-feat-434-u-45); [Far forest: cover share, clumps, canopy](dev/trees.md#far-forest-cover-share-clumps-canopy-feat-435-u-46); [Snow off the trees](dev/trees.md#snow-off-the-trees-feat-436-u-47) |
| [Sky, weather and the lens](dev/sky.md) | [Sky, sun and atmosphere](dev/sky.md#sky-sun-and-atmosphere-feat-445-u-56); [Clouds and weather presets](dev/sky.md#clouds-and-weather-presets-feat-446-u-57); [Goggle lens](dev/sky.md#goggle-lens-feat-447-u-58) |
| [The ride](dev/ride.md) | [The spike ride](dev/ride.md#the-spike-ride-feat-405-u-13); [The whole spike and its baseline](dev/ride.md#the-whole-spike-and-its-baseline-feat-406-u-14); [The ride driver and collider feed](dev/ride.md#the-ride-driver-and-collider-feed-feat-419-u-29); [The production ride scene](dev/ride.md#the-production-ride-scene-feat-478-91); [Cameras](dev/ride.md#cameras-feat-448-u-59); [DualSense extras](dev/ride.md#dualsense-extras-feat-462-u-79); [Static people and the Outrun monster](dev/ride.md#static-people-and-the-outrun-monster-feat-452-u-63) |
| [The rider](dev/rider.md) | [The rider rig, pose and IK](dev/rider.md#the-rider-rig-pose-and-ik-feat-450-u-61); [The crash ragdoll](dev/rider.md#the-crash-ragdoll-feat-451-u-62); [See-through trees and the first person body](dev/rider.md#see-through-trees-and-the-first-person-body-feat-449-u-60) |
| [Audio](dev/audio.md) | [Ride sounds](dev/audio.md#ride-sounds-feat-459-u-76); [Music: jukebox and playlists](dev/audio.md#music-jukebox-and-playlists-feat-460-u-77) |
| [App and UI](dev/app.md) | [Saves and the menu ghosts](dev/app.md#saves-and-the-menu-ghosts-feat-418-u-28); [The app, the main menu and the UI theme](dev/app.md#the-app-the-main-menu-and-the-ui-theme-feat-454-u-71); [Resort picker, pack downloads and release toasts](dev/app.md#resort-picker-pack-downloads-and-release-toasts-feat-457-u-74); [The HUD](dev/app.md#the-hud-feat-456-u-73); [Settings, the pause menu and menu navigation](dev/app.md#settings-the-pause-menu-and-menu-navigation-feat-455-u-72); [The map, the mountain view and the drop zones](dev/app.md#the-map-the-mountain-view-and-the-drop-zones-feat-453-u-70); [Accounts over the Firebase Auth REST API](dev/app.md#accounts-over-the-firebase-auth-rest-api-feat-461-u-78) |
| [The agent team](dev/agent-team.md) | Lead, author and gatekeeper on `agent-ok` sim cards, and the curator for rule changes: running it, the gates, the files, the [wiki map](wiki-map.md) (FEAT-609, FEAT-612) |
| [Command-line options](dev/command-line.md) | [Command-line options and the dev console](dev/command-line.md#command-line-options-and-the-dev-console-feat-463-u-80) |
| [The TS game](dev/ts-game.md) | [Features in detail](dev/ts-game.md#features-in-detail); [Code layout](dev/ts-game.md#code-layout); [Dev server hot reload](dev/ts-game.md#dev-server-hot-reload-feat-376); [Test tools](dev/ts-game.md#test-tools-gametools); [Pipeline scripts](dev/ts-game.md#pipeline-scripts-in-mappacker); [URL parameters](dev/ts-game.md#url-parameters); [Accounts](dev/ts-game.md#accounts-feat-273); [Milestones](dev/ts-game.md#milestones) |
