# Parity audit (FEAT-469, U-98)

What the TS game has, and what the Unity game has of it, as of `main` at 47af70c8 (Dec 21, 2026) against the TS game at a0c2cd9. It was first made at ce6506f8 (Dec 10), refreshed at f3d2fba7 for the 16 PRs merged after its own (#393), in #422, and refreshed again at 47af70c8 in #677: every row of sections 2 to 5 was re-checked against `main` (each path, `file:line`, member and test it names is on `main`), drifted line numbers became member names, and the rows of closed cards were re-judged. The stills in section 6 are a92faf4b and were not re-shot in the refresh, so rocks and shrubs (#83) and the time trial route (#105) are not in them. It was made by reading the Unity code, not the cards: a row is **done** only where the code is in the game (a file and member are named, with the test or the committed still that covers it). Nothing here was judged by eye on the GPU; that part is Drew's, in section 6.

**The port is not at parity yet.** The physics is: the sim checks are ported label for label (section 5) and the ten golden traces replay within 1e-9 (`docs/dev/testing.md`). The world, the menus and the three modes are in. Sections 2 to 4 are done. What is left in section 5 is one TS tool only partly ported, `treeperf` (#102, section 9). Until that closes, `docs/port-decisions.md` > After the port catches up has not started, and TS stays the reference.

| Outcome | Rows | Meaning |
| --- | --- | --- |
| done | 174 | In the Unity game, with the evidence named |
| changed | 29 | Works differently on purpose; the row says how |
| dropped | 7 | Left out on purpose; the row says where that was decided |
| improved | 5 | Better than TS, with evidence |
| open | 0 | Not in the Unity game yet; an open card covers it |
| gap | 0 | Not in the Unity game and no card covered it |

Counts are over sections 2 to 4 (features), where one row can stand for several closely related behaviours. The office's compass (`tools/office/parity.mjs`) counts the unfinished rows of sections 2 to 5 per card in the last cell: in sections 2 to 4 an Outcome of open or gap, in section 5 a Coverage that starts `partly` or `not ported`. Sections: [1 the plan's stories](#1-the-plans-stories), [2 the game, Play and resorts](#2-readme-features-the-game-play-resorts-another-computer), [3 controls](#3-readme-features-controls-and-controllers), [4 features in detail and options](#4-features-in-detail-and-the-url-parameters), [5 checks and tools](#5-every-ts-check-and-tool), [6 compare spots](#6-every-compare-spot), [7 the code](#7-the-code-clean-c-phase-8), [8 the register](#8-the-register-docsport-decisionsmd), [9 gaps and sign-off](#9-gaps-and-sign-off).

**Improved**, so far: five rows. Among them, the time trial ghost has styles with a trail, a marker with its gap, a live time gap and a pass cue (section 2, #506 and #507); the DualSense works over USB and Bluetooth with no browser (section 3); and R2 and L2 set the tuck and brake by how far they are pulled, where TS's triggers are buttons (section 3, #325). Outrun's check is stronger than TS's (frame parity with a TS run, section 5), and the time trial ghost samples on the fixed step where TS drops the remainder (TS BUG-187, `docs/ts-backlog-split.md:239`); neither changes what a player sees today. Since then (#516, #517) the time trial starts at a visible gate line with shared starts forking into sub-gates, and nearby finishes share one sign (section 5).

Paths: `G/` is `unity/Assets/Game/`, `Sim/` is `unity/Packages/com.snowboardanywhere.sim/Runtime/`, stills are under `docs/compare/unity/`, and `#n` is a card in this repo unless it names another.

## 1. The plan's stories

Every story of `docs/unity-port-plan.md`, Phases 0 to 8, with its card. A closed card means its done-when was met in its PR; what is still missing inside a closed story is in sections 2 to 4, and its look against TS is in section 6.

| Story | Card | State | Left over |
| --- | --- | --- | --- |
| U-01 repo copy | #1 | closed | |
| U-02 project skeleton | #2 | closed | |
| U-03 license-free CI | #3 | closed | |
| T-01 trace recorder | SnowboardAnywhere#883 | closed | |
| U-10 PackReader | #4 | closed | |
| U-11 spike terrain | #5 | closed | `Assets/Spike/` deleted by #158 |
| U-12 spike trees | #6 | closed | deleted by #158 |
| U-13 spike physics | #7 | closed | deleted by #158 |
| U-14 measure and decide | #8 | closed | The laptop row was never measured (`docs/unity-port-plan.md:369`) |
| U-20 sim core | #20 | closed | |
| U-21 PackReader complete | #21 | closed | |
| U-22 terrain fields | #22 | closed | |
| U-23 collider | #23 | closed | |
| U-24 rider riding | #24 | closed | |
| U-25 air, crash, on foot | #25 | closed | B / E strap out and in, and walking, climbing and sprinting are reachable (#380); the body is not drawn on foot yet (#485) |
| U-26 golden trace harness | #26 | closed | |
| U-27 gameplay sims | #27 | closed | The replay viewer and rewind are wired in (#381) |
| U-28 saves | #28 | closed | |
| T-02 TS export button | SnowboardAnywhere#894 | closed | |
| U-29 Unity driver | #29 | closed | |
| M-1 shared contract | MapPacker#274 | closed | |
| T-03 TS reads the contract | SnowboardAnywhere#895 | closed | |
| M-2 consumers registry | MapPacker#275 | closed | |
| M-3 format range | MapPacker#276 | closed | Unity's `reads.json`: #142 (done) |
| M-4 PackReader conformance | MapPacker#277 | closed | |
| M-5 attract stills per engine | MapPacker#278 | closed | Generated ghost takes: Unity has `AttractRideTool` (#628); MapPacker calls it in MapPacker#416 |
| M-6 compare spots in MapPacker | MapPacker#279 | closed | |
| M-7 pluggable ride | MapPacker#280 | closed | Unity's side is `RideCheck` (`docs/dev/testing.md`) |
| M-8 interface tests | MapPacker#281 | closed | |
| U-40 world frame, stills | #30 | closed | |
| U-41 production terrain | #31 | closed | #124 (chunks rebuilt in place) |
| U-42 terrain shader | #32 | closed | #114, #216 |
| U-43 moguls | #33 | closed | #107 (legs and camera soak the bumps) |
| U-44 tree generator | #34 | closed | |
| U-45 tree instancing | #35 | closed | #102, #169 |
| U-46 far forest | #36 | closed | #211 |
| U-47 snow on trees | #37 | closed | The day's snow load came with #173 |
| U-48 tree wells | #38 | closed | |
| U-49 snow deformation | #39 | closed | #145 |
| U-50 spray and falling snow | #40 | closed | |
| U-51 bootprints | #41 | closed | Reachable: B unstraps and you walk (#380) |
| U-52 lifts | #42 | closed | #470 done (the rider's own chair and the seated pose) |
| U-53 buildings | #43 | closed | The wait for real ground came with #173 |
| U-54 roads, bridges, piste overlay | #44 | closed | P shows the piste overlay, and the mountain view does too (#380) |
| U-55 signs, rope, landmarks, gates | #45 | closed | Gates on only in the Time trial mode (#378); the landmark toast came with #173; #170 |
| U-56 sky and sun | #46 | closed | |
| U-57 clouds and weather | #47 | closed | |
| U-58 goggle lens | #48 | closed | |
| U-59 cameras | #49 | closed | #176, #177; look speed, invert look Y, reduce motion (#382, done) |
| U-60 see-through trees | #50 | closed | |
| U-61 rider rig | #51 | closed | |
| U-62 ragdoll | #52 | closed | #229 |
| U-63 people and the monster | #53 | closed | #296 |
| U-70 map and mountain view | #54 | closed | Landmarks (#381); the minimap and the piste lines are in (#412, #380); #171 |
| U-71 theme, main menu, ghosts | #55 | closed | |
| U-72 settings and pause | #56 | closed | Settings saved but not applied (#382, done); #147 |
| U-73 HUD | #57 | closed | The press meter and the riding key hints are in (#381); the strap rows of the prompt and hints are in (#380) |
| U-74 resort picker | #58 | closed | |
| U-75 Build it | #59 | closed | The build watch to the toasts has no test (#428) |
| U-76 audio | #60 | closed | #147 |
| U-77 jukebox | #61 | closed | |
| U-78 accounts | #62 | closed | The menu's corner line and panel came with #379 |
| U-79 DualSense | #63 | closed | #117, #119; gyro and touchpad (#382, done) |
| U-80 command line | #64 | closed | Options parsed but not read: section 4; #129 |
| U-90 Unity tests | #65 | closed | |
| U-91 stills tooling | #66 | closed | |
| U-92 perf budgets | #67 | closed | Vail inside the draw call budget since the lift carriers draw instanced, as TS's, and the triangle budget 4 M with its reason (#387; heap over budget #701, held-view spikes #729); per-system cost: `--ablate` (#388); the terrain shader per term (#629); load and tile times (#429) |
| U-93 packaging | #68 | closed | Not run on a Mac (#261) |
| U-94 LAN pack source | #69 | closed | A real second PC is untested |
| U-98 parity audit | #70 | this page | |
| M-9 Unity blocks a format bump | MapPacker#282 | closed | |
| U-99 first release | #71 | closed | |
| T-04 the TS game's future | SnowboardAnywhere#896 | open | |
| U-100 handoff | #72 | closed | |
| FEAT-494 conventions | #152 | closed | |
| FEAT-495 trace name map | #153 | closed | |
| FEAT-496 sim rename | #154 | open | section 7 |
| FEAT-497 DetMath | #155 | closed | |
| FEAT-498 typed JSON | #156 | pack files and claims typed | section 7; the rest is FEAT-766 (#632) |
| FEAT-499 App split | #157 | closed | `App.cs` is 266 lines, over the story's 200 |
| FEAT-500 delete Spike | #158 | done | `Assets/Spike/` deleted; its five pass-through flags are FEAT-782 (#692) |
| FEAT-501 view rename | #160 | open | section 7 |
| FEAT-502 idiom check | #161 | open | section 7 |

## 2. README features: the game, Play, resorts, another computer

The TS `README.md` outside its Controls section, one row per feature.

| Feature (TS README) | Outcome | Evidence | Card |
| --- | --- | --- | --- |
| **Intro** | | | |
| Real mountains from packs: lidar terrain, trees, lifts, runs, buildings | done | `G/Riding/RideScene.cs`; stills under `docs/compare/unity/vail`, `bigsky`, `breckenridge` | #91 |
| Take the chairs back up (ride a lift) | done | `G/Ride/RideSession.cs` (`Lift`, `Tick`), `G/Riding/RideScene.cs` (`BuildLifts`); `LiftRideSessionTests`, `LiftRideTests`. Seated on your own chair: `G/Lifts/RiderChair.cs`, `G/Rider/RiderView.Seated.cs`; `RiderSeatedTests`, `SeatedLiftTests` | #172, #470 |
| Race your own ghost | improved | `G/Riding/TrialWorld.cs`, `G/Rider/GhostRider.cs`; `TrialWorldTests.GhostWithinOneCentimetreOfTs`, `TrialRunTests`; Unity adds ghost styles with a trail, a marker with the gap, a live time gap and a pass cue (`GhostRaceTests`, `TrialWorldGhostTests`) | #105, #506, #507 |
| Outrun the snow monster | done | `G/App/Modes.cs`, `G/Monster/Monsters.cs`; `OutrunRunTests.RunMatchesTs`; stills `docs/compare/unity/people/side-monster-chase.jpg` | #53; #296 open (camera when caught) |
| Skier pairs and a sitting snowboarder on the runs, same people, same places | done | `G/People/PeoplePlan.cs`, `StaticPeople.cs`; `PeoplePlanTests.PlanAndSettleMatchTs`; stills `docs/compare/unity/people/` | #53 |
| Hitting a person crashes you like a tree | done | `StaticPeople` posts go to `G/Ride/ColliderFeed.cs` | #53 |
| Resorts: Vail, Breckenridge, Big Sky | done | From the catalog (`G/Packs/Catalog.cs`); all three shot in section 6 | #58, #357 |
| Modes on the main menu's cards | done | `G/UI/MainMenu.cs`; `MenuRideTests.RideStartsEachMode`; still `vail/menu/unity-main.jpg` | #55 |
| Modes in Esc > Mode | done | `G/UI/Settings/PauseMenu.cs` (`MODES`, courses, Outrun options) | #56 |
| Time trial gates on all the time (Settings > Gameplay) | done | `G/App/RideFlow.cs` (`TrialsOn`, `SyncTrials`); `RideModesTests` (the setting on and off), `TrialRunTests.GhostRunStartsOnCleanSnow` (the setting in the game). Each sign is built as TS's (`PropsVectorTests.TrialSignsBuildAsTs`); where they stand is improved, below | #378 |
| Yellow SLOW signs on green and blue merges and at the base | done, as rows of banners | `G/Props/SlowSignSites.cs`, `SlowSets.cs`, `SlowSigns.cs`; `PropsVectorTests.SignSitesEqualTs`; still `vail/silk-road-slow/` | #45 |
| Orange boundary rope on posts | done | `G/Props/BoundaryRope.cs`; `PropsVectorTests.RopeMatchesTs` | #45 |
| Duck the rope: about 1 time in 30 something notices | done | `G/App/OutOfBoundsYeti.cs` on `Sim/Gameplay/YetiEgg.cs`, `-yetiodds` read; `RideRulesTests.TheCycledCameraIsTheDefaultAndTheRopeWakesTheYeti`, `BoundaryCheckTests`, `YetiEggCheckTests`. Gone in a cloud of snow (`Monsters.PuffAway`, #659) | #378 |
| **Play** | | | |
| PLAY.md, the rider's guide | done | `PLAY.md` (rewritten in #377 for the build as it plays) | #71 |
| Windows zip, double-click the exe | changed | The game is the exe, with no launcher: `tools/release/package.mjs`, `unity/Assets/Editor/Build.cs`; still `docs/compare/unity/release/win-clean-folder.jpg`; the release zip's first start is smoke-tested by `release-build.yml` (`tools/pc-runner/player_smoke.ps1 -FreshInstall`) | #68 |
| First launch downloads Vail in a small window | changed | A first-run screen in the game, Vail's row picked first: `G/UI/Picker/FirstRun.cs`; `FirstRunTests.EmptyFolderToFirstRunToMenu`; stills `docs/compare/unity/firstrun/` | #123 |
| Later launches open the last resort | done | `App.Start` (`lastPack`); `FirstRunTests` | #123 |
| Browser picker (`--pick-browser`, Settings > Launcher) | dropped | `docs/unity-port-plan.md:300` | |
| Unsigned exe: More info > Run anyway | done | `PLAY.md` (step 4 and the troubleshooting table) | #68 |
| Close the small window to quit | changed | No launcher window: Alt+F4, Cmd+Q, or Quit to main menu | |
| Apple Silicon Mac zip, Open Anyway | done, not run on a Mac | `Build.cs` (`.Mac`), `package.mjs`, `PLAY.md` | #68, #261 |
| Build a zip (`npm run package`) | changed | `node tools/release/package.mjs` on Drew's PC (`docs/dev/releases.md`) | #68 |
| Releases by hand from the Actions tab | done | `.github/workflows/release-build.yml` (one run), copied to drewkeriazes/releases | #353, #71, #396 |
| From source: `npm install`, `npm run dev` | changed | Open `unity/` in the Editor or build with `Build.Windows` (`docs/dev/setup.md`, `README.md` > Develop) | #379 |
| `?pack=vail`, `?pack=synth` | changed | Command-line options with the same names (`G/Options/GameOptions.cs`, `docs/dev/command-line.md`); section 4 | #64 |
| "No resorts yet" screen with the resort list | done | `FirstRun.cs`; `FirstRunTests`; still `firstrun/firstrun-online.png` | #123 |
| Sign-in is optional; a guest plays everything | done | `G/Accounts/Accounts.cs`; `AccountTests.UnavailableAccountIsAGuestThatSaysWhy` | #62 |
| Sign in link in the main menu's corner; Account link when signed in | done | `G/Accounts/AccountLine.cs` in `MainMenu.account`, `AccountPanel.cs` over the cards (`App.MountAccount`); `AccountMenuTests.TheCornerLineFollowsTheAccount`, `SignInFromTheCornerWithTheKeys`, `MenuRideTests` (the panel and the picker swap) | #379 |
| Sign in with GitHub | changed | The device flow, a code typed at github.com/login/device: `G/Accounts/Model/GitHubDevice.cs`; `AccountTests.GitHubDeviceFlowSignsIn` | #62 |
| Email and password; Make an account with a verify link; Forgot your password; Sign out | done | `FirebaseAccount` (`SignInPassword`, `HoldForVerification`, `SendPasswordReset`, `SignOut`); `AccountTests` (one test each) | #62 |
| Add the other sign-in method to your account | done | `FirebaseAccount.AddPassword`, `AddGitHub` (REST accounts:update and signInWithIdp with the ID token); `AddMethodTests`, `AccountMenuTests.TheAccountAddsTheMissingMethod` | #379 |
| Sign-in works only on this PC at `localhost:5173` | changed | REST with the project key; the session is kept per OS user (`G/Accounts/Model/TokenStore.cs`, DPAPI on Windows). A build signs in only where `tools/firebase_config.mjs` wrote `firebase.json` | #62 |
| **Getting a resort** | | | |
| Packs published by MapPacker, downloaded from the releases repo | done | `G/Packs/Catalog.cs`, `PackInstall.cs`; `NetworkTests.DownloadsSynthFromTheReleasesRepo` | #357 |
| `npm run get <slug>`, `--list`, `get synth` | changed | No command line: the picker and the first-run screen download, with the sha256 checked (`PackInstall.Install`), into the user folder | #58 |
| Change resort: "Download (size)", downloads and loads | done | `G/UI/Picker/ResortPicker.cs`, `ResortRows.cs`; `PackTests.DownloadThenRide`, `CancelLeavesTheOldPack`; `PickerNavTests`; still `vail/picker/unity-picker.jpg` | #58 |
| The same list when the named pack is missing | done | `FirstRun.cs` ("Resort not found"); `FirstRunTests.PickedResortMissing` | #123 |
| Offline: an empty list that says to run `npm run get vail` | changed | "Could not reach the resort list", with Retry (`FirstRun.cs`, the offline state); still `firstrun/firstrun-offline.png` | #123 |
| "Update (size)" for a newer release or an older format | done | `ResortRows.Rows` (`Update (size)`); `PackTests.UpdateFromANewerRelease`, `UpdateFromAnOlderFormat` | #58 |
| "needs rebuild" | done, one change: a pack built here in an unreadable format has no Load (TS still loads it), since the reader refuses it (#142) | `ResortRows.For`, `OtherFormat`; `PackTests.NeedsRebuild` | #58, #142 |
| A pack you built is replaced only with `--force` | changed | Only from the Replace toast (`PackInstall.Install`); `APackBuiltHereIsReplacedOnlyWhenAsked` | #58 |
| Favorites: the star, listed first, kept | done | `ResortRows.ToggleFavorite`; `PackTests.StaleNoteAndFavorites`. The star by keyboard or pad is wired (`MenuNav`) but no test presses it | #58 |
| Find a resort filter | done | `ResortPicker` (`find`), `ResortRows.NameMatches` | #58 |
| Maintainer search of OpenSkiData, Build it, the "can't build yet" line, build progress on the row | done | `G/Packs/Builds/ResortBuilds.cs` (`SkippedLine`), `G/UI/Picker/ResortPicker.cs`, the `dotnet/SnowboardAnywhere.BuildIt` service a maintainer runs (`docs/dev/app.md`); `ResortBuildsTests`, `PickerNavTests.AMaintainerFindsAResortAndBuildsIt`, `EndToEndTests`. The real `gh`, Firebase key and the rows' look are not checked | #59 |
| A published build downloads itself; the "is ready" toast; "Download and ride"; other format, no change and failed toasts | done | The toasts (`G/Packs/ReleaseToasts.cs`, `ToastTests`) and the build watch (`G/Packs/Builds/BuildWatch.cs`, `BuildWatchTests`), joined in `App` (`ReleaseToasts` and `BuildWatch` made in `App.cs`); `AppHookupTests.APublishedBuildReachesTheToasts` drives App's own watch (a fake maintainer and Build it service) to the toast; the first-run screen has them too (`FirstRunFlow`, `FirstRunTests.APublishedBuildDownloadsWithARideToast`) | #428, #394 |
| The toast never pauses the ride or takes the keys | done | `G/UI/Picker/ToastStack.cs` (buttons take no focus) | #58 |
| Ride on a toast reloads into that resort | done | `App.SwitchResort` | #58 |
| Replace / Keep mine for a pack built here | changed | Checked once at start, not on a build event: `ReleaseToasts.CheckStale`; `ToastTests.APackBuiltHereGetsReplaceOrKeepMine` | #58 |
| Preview badge on the toast and the picker row | done | `ToastStack` and `ResortPicker` (the `badge-preview` label) | #58 |
| Preview badge on the menu's resort card | done | `MenuInfo.preview` from the pack's status on disk (`App`, `MenuFlow`), drawn in `MainMenu`; `AccountMenuTests.ThePreviewBadgeOnTheResortCard` | #379 |
| Each build announced once, also across restarts | done | `ReleaseToasts.Announced`; `ToastTests.StaleCheckOncePerPublishedBuild` | #58 |
| `npm run get -- --from` (ride an unpublished build) | changed | No copy: `SBA_PACKS` or `-packs` names the folder, read and never written (`G/Boot/PlayerPacks.cs`); `PackTests.ADevPackIsShadowedNotTouched` | #58, #69 |
| **Play on another computer** | | | |
| `npm run host`, "Hosted from", `--port`, `--https` | dropped | `docs/unity-port-plan.md:300`; `docs/game-guide.md` > Play on another computer | #69 |
| Packs come from the PC | changed | The other computer runs its own copy with `-packs \\<PC>\packs`: `PlayerPacks.cs`, `docs/game-guide.md` > Play on another computer. Tried only through `\\localhost\C$` | #69 |
| Starts with no packs; downloads through the host | changed | The first-run screen and the picker download on the playing computer | #123 |
| Saves kept per browser; Export writes a file | changed | Saves are files in the user folder; Gameplay > Saves > Import reads a browser export (`G/UI/Settings/SavesIO.cs`) | #28 |
| **How a resort gets built, More** | | | |
| Built in MapPacker; the game downloads and streams the pack | done | `Catalog.cs`, the pack package; the contract copy `unity/Assets/StreamingAssets/pack/contract.json`, `PackContractTests`; the format range `reads.json`, `PackFormatsTests` | #104, #142 |
| `docs/developer-guide.md` | changed | An index of `docs/dev/*.md` | |
| `docs/HANDOFF.md` | changed | Rewritten for the port: the read order, picking up a card, where the port stands, the open Phase 8 cards and register rows; the TS handoff stays in the TS repo | #72 |
| Board and `docs/README.md` links | done | `BOARD.md` still has TS steps | #319 |
| `game/public/music/README.md` | changed | Music comes from the user's music folder (`docs/game-guide.md` > Music); the dead link is gone from `README.md` > More | #379 |

## 3. README features: controls and controllers

The TS `README.md` > Controls and Controllers. Every "done" had its binding or handler read in the code.

| Feature (TS README) | Outcome | Evidence | Card |
| --- | --- | --- | --- |
| **Riding keys** | | | |
| A / D or arrows steer; W / S tuck and brake, flips in the air | done | `G/Ride/Ride.inputactions`; `G/Ride/RideControls.cs` (`Read`) | #29 |
| Space jump (hold and release); W / S while charging for a nollie or ollie | done | `RideControls.Read` | #29 |
| Shift squat, hard carve, grab | done | `Ride.inputactions` (Grab); the sim's checks (section 5) | #29, #24 |
| Q / Z nose and tail press, W / S balance | done | `RideControls.Read` (balance block) | #29 |
| X skate | done | `Ride.inputactions` (Skate) | #29 |
| B (L3) strap in or out anywhere; W / S walk, Space climb, Shift sprint on foot (with no stamina or bars, unlike TS: FEAT-865) | done | `G/App/LiftFlow.cs` (`Strap`), `RideFlow.Keys.cs`, the prompt's strap rows (`G/UI/Hud/ContextPrompt.cs`); `RideKeysTests.BStrapsOutWalksAndStrapsIn`, `LiftKeysTests`, `LiftBoardTests`, `ContextPromptTests`. The body drawn on foot: #485 | #380, #485 |
| E (Triangle) ride a lift, the lift list, skip to the top, the gondola bench | done | E, the list, skip and 5x: `G/App/LiftFlow.cs`, `LiftPick.cs`, `G/UI/Hud/LiftPicker.cs`, `ContextPrompt.cs`; `LiftRideTests`, `LiftPickTests` (dotnet). The gondola bench and rack: `G/Lifts/RiderChair.cs`; `RiderChairTests` | #172, #470 |
| P (D-pad left) piste lines, riding and in the 3D view | done | `G/Roads/RunsOverlay.cs` on the ride scene (`RideScene.PisteLines`), the mountain view's `MapFlow.Overview`; `RideKeysTests.TrackAndPisteKeysRidingOnTheMapAndInReplay` | #380 |
| T go to the nearest time trial | done | `Ride.inputactions` (Trial), `RideFlow.TrialKey`; `RideModesTests.TrialKeyGoesToTheNearestStart`, `TrialRunTests.GhostRunStartsOnCleanSnow` | #378 |
| N (D-pad down) next song | done | `G/Audio/Jukebox/MusicPlayer.cs`, only riding, on the map and in replay as TS (`RideScene.LateFrame`); `RideKeysTests.TrackAndPisteKeysRidingOnTheMapAndInReplay` | #61, #514 |
| R hold 0.6 s to restart, with a fill ring | done | `G/Ride/RestartHold.cs`, `G/UI/Hud/RestartRing.cs`, `RideFlow.Keys.cs`; `RestartHoldTests`, `RideFrameTests.RestartFiresOnceAfterTheHold`, `RideKeysTests.BStrapsOutWalksAndStrapsIn` (R held). The ring's look is Drew's GPU | #380 |
| K / Backspace / Create: replay viewer and rewind; pause > Replay | done | `G/App/ReplayFlow.cs`, `RideFlow.Replay.cs`, sim `ReplayViewer`, `Rewind`; `ReplayViewerTests`, `RewindTests`, `ReplayRideTests`. With `-debug`, I / O / L save a menu take (`TakeFiles`, `TakeFilesTests`, `ReplayRideTests.TheMarkedSpanIsSavedAsAMenuTake`); the bar's look and the photo on the GPU are Drew's | #381 |
| F (L3) boost in Outrun | done | `Ride.inputactions` (Boost), `RideFlow.BoostKey`; the rider's drag and +12 degrees of FOV; the HUD names the bound key; `RideFrameTests.TheBoostReachesTheRiderAndTheCamera`, `RideKeysTests.L3BoostsAChaseNotAStrap` | #378 |
| Esc (Options) pause and settings | done | `RideFlow.Frame`; `SettingsNavTests.PadWalksThePauseMenu` | #56 |
| Two slots per action in Settings > Controls | done | `G/UI/Settings/SettingsSlots.cs`, `Bindings.Apply` (the ride actions), `RideScene.ApplyKeys` (camera, look behind, free look, free fly, next track); `CameraKeyTests.TheCameraKeysRebind`, `RideKeysTests.SettingsRebindTheCameraMapTrackAndSquat`. Pause and the free fly movement keys are fixed, as in TS (`sim/Pad.ts` PAUSE_BUTTONS) | #380 |
| **Cameras** | | | |
| C (D-pad up) changes camera, 7 modes in TS order | done | `CameraControls.cs`; `CameraKeyTests`, `CameraRigTests.CCyclesEveryCameraInTsOrder`; stills `docs/compare/unity/cameras/vail-born-free/` | #49 |
| G (R3) look behind; Alt, right mouse or right stick look around; ` free fly | done | `CameraKeyTests` (one test each) | #49 |
| **Map** | | | |
| M (D-pad right) map; click or Cross to drop in; scroll, + / -, drag, Home / 0; Esc or M closes | done | `G/UI/Map/ResortMap.cs`, `MapScreen.cs`; `MapKeysTests.FlatMapKeys`, `FlatMapControlsTests`; still `vail/map/unity-map2d.jpg` | #54 |
| V / Triangle / the 3D view button: the mountain view and back | done | `MapScreen.Update`, `Toggle3d` | #54 |
| Mountain view: drag, right drag or WASD, scroll or Q / E, arrows, Home, Tab through zones; on a pad both sticks, R2 / L2, L1 / R1 | done | `G/UI/Map/MountainView.cs`, `MapControls.cs`; `MountainControlsTests`, `MapKeysTests.MountainViewKeysAndZones`; still `vail/map/unity-mountain.jpg` | #54 |
| Mountain view in a storm or flurries: the resort drawn as overcast, the storm back on leaving (TS draws it almost blank: 1200 m far plane, 400 m fog) | done, past TS | `Weather.Drawn`, `SkyRig.Overview`; `WeatherDrawnTests`, `MapStormTests` | #453 |
| Drop zones (lift tops, peaks, run tops, trial flags); a flag drop rides the course; fly down and land facing downhill | done | `G/UI/Map/DropZones.cs`; `DropZoneTests`; `MapFlow.OnDrop` | #54 |
| Pause menu > Map | done | `RideFlow.OnPause` opens the map; `MenuRideTests.RideStartsEachMode` | #294 |
| The minimap | done | `G/UI/Map/MiniMap.cs`, `G/App/MapFlow.cs` `MiniFrame`; `MiniMapTests`, `TrialRunTests`; the ghost's dot is new (#508) | #412, #508 |
| The landmarks on the map | done | `G/UI/Map/BaseMap.cs` diamond, `MapDraw.cs` `LabelLayer.PlaceLandmarks` on `ResortMap` and `MiniMap`; `BaseMapTests.ALandmarkIsAGoldDiamondOverTheHillshade`, `MiniMapTests.TheLandmarksNameSitsBesideItsDiamond`, `MapKeysTests.FlatMapKeys` | #381 |
| Touchpad click opens the map; the PS button pauses | done | `Bindings.PausePressed`, `MapPadPressed` (the Input System has `DualSenseGamepadHID.playStationButton`), read by `RideFlow.Frame` and `MapScreen.Update`; `PadButtonsTests` | #382 |
| **Menus** | | | |
| Arrows or D-pad move, Enter / Space / Cross select, Esc / Circle back; the mouse works | done | `G/UI/Settings/MenuNav.cs`; the gold focus ring `G/UI/FocusRing.cs`, `FocusRingTests` | #56, #513 |
| B / Square switches Snowboard and Skis on the main menu | done | `MenuNav`, `MainMenu.SetDiscipline` | #55 |
| The hint bar shows the keys or buttons you used last, PlayStation shapes on a DualSense | done | Menus: `MenuNav.Hints`, `PadGlyph`. Riding: the corner hints (`G/UI/Hud/KeyHints.cs`, `KeyLabels.cs`, `G/App/RideHud.cs`; `KeyHintsTests`, `RideHintsTests`) and the prompt (`ContextPrompt`), with the strap rows of both | #381, #380 |
| Main menu: RIDE with the mode cards, "or drop in from the map", Change resort, Settings, Controls, Credits | done | `MainMenu.cs`; `MenuRideTests`, `PickerNavTests` | #55, #58 |
| Pause: stats, Resume, Restart, Mode, Settings, quick toggles, Quit pressed twice | done | `PauseMenu.cs`; still `vail/settings/unity-pause.jpg`; layout at three window sizes and three UI scales, the course list scroll and close as Esc: `MenuLayoutTests` | #56, #294 |
| Settings: Q / E (L1 / R1) category, left / right change, R / Square twice resets, V / Triangle peeks, search, Apply or Discard | done | `G/UI/Settings/SettingsScreen.cs`; `SettingsNavTests.PadReachesEveryRow` | #56 |
| Every setting exists and is saved | done | `SettingsTests`; a TS export imports (`SavesIO.cs`) | #56 |
| Settings that apply: feel, jump height, stance, press balance, fall line, graphics presets, frame cap, see-through trees, UI scale, units, field of view, camera, lens, weather, time, month, snow, trees, music | done | `RideFlow.ApplySettings` through `RideSettings.From` (`RideSettingsTests`), `GraphicsApply.cs`, `RideScene.ApplySettings` (`RideScene.Settings.cs`) | #56, #91, #577 |
| Settings saved but not applied: reduce motion and speed lines, look speed, invert look Y, cache resort files, keep built resort data, goggle frame | done; cache rows changed | Reduce motion in `RideScene.ApplySettings`, `RideOverlays`, `SettingsFlow.Apply` (the menus) and `MenuFlow.HoldStill`; look speed and invert Y in `CameraControls`; `RideExtrasTests`, `CameraKeyTests`. Cache resort files and Keep built resort data are browser-only and say so (`SettingsScreen.NotNeeded`, register row). `Waiting` is empty; `PadButtonsTests.WaitingListsOnlyRowsNothingReads` | #382 |
| Volumes and mute | done | `RideScene.ApplySettings` to `RideSounds.SetVolume` and `MusicPlayer.Apply` (the mixer's `SfxVolume`, `MusicVolume`), the pause duck from `RideScene.SoundFrame`, the effects off on the main menu too; `RideSoundsTests.VolumesMuteAndPauseDriveTheMixer`, `GameAudioTests.DbMapsGainToTheMixerFloor`, `SettingsTests.VolumesAndMuteSurviveARestart`. Not heard by ear yet | #147 |
| Rocks: Realistic rides over, Arcade kicks | done | `G/Trees/Rocks.cs` feeds each solid rock to `ColliderFeed`, and the jump mode picks the response (`Sim/Rider/Collision.cs`); `RockCheckTests.RealGentleRocks`, `ArcadeKicker`, `RocksTests.EachSolidRockIsACylinderOfItsFit` (dotnet Trees.Tests). Not ridden against TS yet | #83 |
| Touch in menus and touch controls | dropped | `docs/unity-port-plan.md:299` | |
| **Controller** | | | |
| Left stick steer, tuck, brake and balance; Cross jump; Square squat; Circle skate; R1 / L1 presses | done | `Ride.inputactions`; `RideControls.Axis` | #29 |
| R2 / L2 tuck and brake past the dead zone | done, on or off | `RideControls.Held` | #29 |
| R2 / L2 by depth | improved | `RideMapping.Depth` feeds the sim's `Input.TuckDepth` / `BrakeDepth` from the travel past the trigger dead zone; `RideMappingTests.APartTriggerGivesAPartDepth`, `TheDepthStartsAtTheDeadZone`, `KeysAndAFullPullAreFullDepth` (dotnet Input.Tests). TS's triggers are buttons past the dead zone (TS `Controls.ts:179`; TS FEAT-341 unbuilt), so this is beyond TS. Feel not judged on a pad yet | #325 |
| Settings > Controller: stick and trigger dead zones; Test vibration | done | `RideFlow.ApplySettings`; `SettingsScreen.TestRumble` | #56 |
| Vibration on or off and strength; rumble for crashes, landings, checkpoints, the monster; lightbar; adaptive triggers | done | `RideFlow.FeedPad` feeds `PadFeedback` each frame as TS RideFrame does; `PadEventTests`, `PadFeedRideTests`, `TrialRunTests`. Rider's goggles still orange (#446); Test vibration skips the native HID (#447) | #117 |
| Gyro look; touchpad swipes change camera | done; feel not checked on a pad | `Core/PadExtras` (TS `Controls.readPad`), fed by `RideFlow.FeedPadLook` into `CameraControls.Read`; `PadExtrasTests`, `CameraKeyTests`. TS's gyro signs are its own first guess: Drew checks them on a DualSense | #382 |
| Connect button and the browser's device picker | changed | Native HID: `DualSenseService` finds the pad itself (`docs/dev/ride.md`, the DualSense `Core/` line; `WindowsHid.Find`) | #63 |
| USB or Bluetooth | improved | `WindowsHid` and `MacHid` (IOKit HID), the Bluetooth report CRC in `DualSenseReports`: no browser needed. The Mac path is not yet run on a Mac | #63; #119 |
| `?debug=pad` overlay | done | `-debug pad`: `Input/DualSense/PadDebugOverlay.cs` (TS `PadNav.debug`), without TS's per-cause rumble breakdown | #382 |
| Input display | done | `G/UI/Hud/InputDisplay.cs`; `-inputView` | #57 |
| **Riding, as the README describes it** | | | |
| Press toast with time, distance and best | done | `RideFlow.EnsureSession` to `HudText.PressToast` | #57 |
| Press balance meter above the rider | done | `G/UI/Hud/BalanceMeter.cs` over `BalanceMeterState.cs`, placed by `G/App/RideHud.cs`; `BalanceMeterTests`, `HudRideTests.TheBalanceMeterIsOverTheHead`. Its look on the GPU is Drew's | #381 |
| Switch riding, SWITCH on the HUD, spin names | done | `G/UI/Hud/HudText.cs`; `FakieCheckTests` | #57 |
| Snow line on the HUD, units | done | `HudText.Line`; `dotnet/SnowboardAnywhere.Hud.Tests`; still `vail/hud/unity-free.jpg` | #57 |
| Crash tumble and slide; the fall line setting | done | `Sim/Rider/Crash.cs`; `CrashSlideTests` | #25, #52 |
| Goggle lens in first person, helmet cam untinted | done | `G/Lens/`; `RideScene.ApplySettings` (`_lens.Setting`) | #48 |
| Run, top speed, vertical, distance; the run card | done | `Hud.ShowRunCard`; still `vail/hud/unity-card.jpg` | #57 |
| The storm piles up new snow as you ride | done | `DaySnow.Grow`, `RideScene.Settings.cs` (`GrowSnow`, the sim's bumps soften each frame); `DaySnowTests.AStormPilesUpNewSnow`, `RideSceneTests` | #173 |

## 4. Features in detail, and the URL parameters

`docs/dev/ts-game.md` > Features in detail, one row per behaviour a player can see or feel, then its URL parameters against the command-line options. Its bullets on being on foot, the maps and the mountain view, controllers, the input display, touch, SLOW signs, people, the boundary rope and first run are in sections 2 and 3.

| Feature | Outcome | Evidence | Card |
| --- | --- | --- | --- |
| **Terrain** | | | |
| Quadtree LOD out to the far ring, 1 m near the rider | done | `G/Terrain/TerrainQuadtree.cs` (host `TerrainLod.cs`); `Terrain.Tests` `StitchTests`, `ChunkChoiceTests`; stills `vail/terrain-lod` | #31 |
| Snow, rock, scree and groomed material | done | `G/Terrain/Terrain.shader`, `Shaders/TerrainRock.hlsl`; section 6 | #32 |
| Far forest darkening from the cover levels | done | `Terrain/Shaders/TerrainSnow.hlsl` (`coverForest`) | #36 |
| Coarse chunks take forest and rock from the cover levels | changed | Per pixel, not per vertex (`docs/dev/world.md` > Production terrain, the Classes line) | |
| Sun shadow box, 520 m and 200 m ahead | changed | One 4096 URP cascade to 460 m, fitted to the view (`docs/dev/sky.md`, Shadows) | |
| Scoured ridges and talus aprons | done | `G/Terrain/TerrainExposure.cs` (the rider's `Sim.Exposure` formulas per vertex), `Terrain.shader` `TEXCOORD5`; `TerrainExposureTests` (China Bowl rim: each vertex against `exposure.ts`, the drawn rock against the rider's, the wells left out); the stills are in the GPU round | #114 |
| Far canopy lift; far plants through thin snow | done | `G/Terrain/TerrainLift.cs` (`TEXCOORD6`), `Shaders/TerrainLift.hlsl`, `Shaders/TerrainSnowpack.hlsl` (`_TerrainSnowpack` from `RideScene.ApplyConditions`); `TerrainFarLookTests`, `RideSceneTests`. No lift where no cover level has data (the register, section 8); the stills are in the GPU round | #114 |
| Tree shade map (FEAT-171) and the 4 m tree shadows past it (FEAT-168) | done | `G/Trees/TreeShade.cs`, `TreeShadeLayers.cs`, `Resources/TreeShade.shader`, `G/Terrain/Shaders/TerrainTreeShade.hlsl` (`docs/dev/trees.md` > Tree shade map); `TreeShadeLayersTests` (dotnet), `TreeShadeGpuTests`; the handover moves to URP's shadow distance (460 m) where it ends before LOD1's edge. The compare stills are in the GPU round | #716 |
| Old tracks on skied snow (traffic layer, else run axis and fall line), a busy groomer's scrape, chop, spring snow | done | `G/Terrain/TerrainTracks.cs`, `Shaders/TerrainTracks.hlsl`, `Terrain.shader`, `_TerrainSpring` from `RideScene.ApplyDaySnow`; `TerrainTrackTests`, `DaySnowTests`, `RideSceneTests`. A chunk waits for its traffic tiles instead of TS's fallback then rebuild; the stills are in the GPU round | #114 |
| Terrain timber in the clump band (`uClump`, `uTreeEnd`) | done | `Terrain.shader` reads `_TerrainClump` (the clumps carry the canopy past the drawn trees); `_TerrainTreeEnd` fades the shade map's shadows where the trees end; the Low and Medium stills are in the GPU round | #384 |
| New snow buries terrain rock from its edges | done | `RideScene.ApplyDaySnow` sets `_TerrainSnowCover` and the lee (`TerrainLook.SetSnowCover`); `DaySnowTests`, `RideSceneTests` | #384 |
| Light dims under dense canopy | done | `G/Trees/Generation/CanopyFollow.cs`; `RideScene.LateFrame` | #91 |
| **Trees** | | | |
| Ten species, the procedural kit, 4 variants | done | `G/Trees/Generation/Species.cs`; `TreeKitTests`, `TreeVectorTests` | #34 |
| LOD bands by the Trees setting, crossfade, wind sway, baked far atlases, impostors to 9 km, the far ring | done | `TreeRenderer.cs`, `Shaders/TreeNear.shader`, `TreeFar.shader`, `CoverShare.hlsl` | #35, #36 |
| Culling and the shadow-caster subset | changed | Compute culling with `RenderMeshIndirect` (D5): `Shaders/TreeCull.compute` | #35 |
| Generated stand stems, clumps, the Forest setting; crown width by openness | done | `Generation/Stands.cs`, `TreeStream.cs`; `TreeVectorTests`, `ClumpVectorTests` | #36 |
| Pack trees are trunk colliders | done | `G/Ride/TreeColliders.cs`; `ColliderCheckTests` | #29 |
| Generated stems are solid within 150 m | done | `G/Trees/StemColliders.cs`; `StemCollidersTests`, `RideSceneTests` | #384 |
| `lowgfx` trees: LOD1 only | done | `TreeRenderer.lod0`, set off by `RideScene` on `-lowgfx` at Low; `StemCollidersTests.WithoutLod0TheConesRunFromTheCamera`. The Low preset's own tree budget is #427 | #384 |
| Shrubs: drawn, buried by the snowpack, drag and brush sound | done | `G/Trees/Shrubs.cs` (drawn through `TreeRenderer` as its `IInstanceSink`, brush and trunks to `ColliderFeed`), `Kit/ShrubKit.cs`, `RideAudio.ShrubBrush`; `ShrubsTests` (dotnet Trees.Tests, CI), `ShrubVectorTests`, `ShrubCheckTests`. No still shot yet | #83 |
| **Tree wells and snow on the trees** | | | |
| Wells round conifer trunks, ridden and drawn; depth by snowpack; none on groomers | changed | Chunks are rebuilt, not a vertex texture (`docs/dev/snow.md`, tree wells): `G/Terrain/TerrainWells.cs`; `WellCheckTests`, `TerrainWellTests`; stills `vail/tree-well` | #38; #124 open; #146 (roads follow a rebuilt chunk) |
| Snow on the boughs; the snow-ghost band above treeline | done | `TreeNear.shader`, `TreeFar.shader`, `TreeRenderer` (`_TreeSnow`, `_TreeGhostZ`) | #37 |
| The day's snow load (conditions, month, new snow) and sun-side melt | done | `TreeSnowDay.OfDay` (TS `treeSnowState`), set each frame in `RideScene.Settings.cs`; `TreeSnowDayTests` (nine TS vectors), `RideSceneTests` | #173 |
| Each tree's load varies | changed | An integer hash for the TS sin hash (the register, section 8) | #77 |
| Brushing a crown drops snow; bare on the near side, back in 4 minutes; a trunk slam shakes it all off; thump and hiss | done | `G/Trees/Kit/TreeBrush.cs`, `TreeSnowShed.cs`; `TreeSnowTests`; stills `vail/tree-snow` | #37 |
| **Tree lines and glade trim** | | | |
| Baked tree lines ridden as a trench with a berm; mogul lines on them; side-hit piles; tracked snow on a line | done | `Sim/Terrain/TreeLines.cs`, `DemGround.cs`; `TerrainFieldTests`, `MogulCheckTests`; the piles' 45 degree faces fixed in both engines' shape (re-recorded from TS with the fix) | #22; #212 |
| Lines planned from the runs | dropped | The register (section 8) | #79 |
| Trench wall shadow tone and ski tracks on its floor | done | `Terrain.shader` from the depth `TerrainMoguls.Vertex` encodes: the wall tone (#384, `TrenchShadeTests`) and the old tracks along the floor whatever the day | #114 |
| Generated stems moved out of the trench; glade trim; crowns lean over narrow lines; puffs follow the crown | done | `Generation/TreeLineIndex.cs`, `TrimLean.cs`; `TreeVectorTests` | #34, #37 |
| **Riding** | | | |
| Carving on a real edge angle, sidecut, skid | done | `Sim/Rider/EdgeModel.cs`; `CarveCheckTests`; the carve traces; `G/Ride/Tests/TraceRideTests.cs` | #24, #26 |
| Lean and carve poses, body lead, board lag | done | `G/Rider/RiderView.cs`; stills `docs/compare/unity/rider/` | #51 |
| Hard carve: 80 degree edge, washout, toast, hand drag, spray | done | `EdgeModel.cs`; `HardCarveCheckTests`; `G/Vfx/Spray.cs` | #24 |
| A separate squat binding | done | `Ride.inputactions` (Squat), `RideControls.Read`; `RideKeysTests.SettingsRebindTheCameraMapTrackAndSquat` | #380 |
| Tuck, brake, hockey stop, side-slip | done | `Sim/Rider/Brake.cs`; `BrakeCheckTests`; the brake traces | #24 |
| Edge catch: Realistic, Assisted, Off | done | `RideFlow.ApplySettings` (`Rider.FallLine`); `FallCheckTests` | #24 |
| Charged jumps, ollie, nollie, Jump height; lips and side hits | done | `Sim/Rider/Jumps.cs`; `JumpCheckTests`, `LipCheckTests`; the jump traces | #25 |
| Spins and flips in the physics, trick names | done | `Sim/Rider/Tricks.cs`; `HudText` | #25 |
| The flip drawn on the body; skating one-footed with skate prints; skis, poles and ski poses; the board set down in loose snow and snow over a buried board | done | `G/Rider/RiderSnow.cs`, `RiderSkate.cs`, `RiderSki.cs`, `RiderRig.cs`, `Resources/RiderSnow.shader`, `G/Snow/SnowDeform.hlsl` (the hold); `RiderGearTests`, `PowderSetDownTests` | #383 |
| Outfit colours | done | `RiderRig.SetOutfit` from `SettingsFlow.Apply` (`RideScene.ApplyOutfit`); `RiderGearTests` | #383 |
| Grabs, presses (slam or stall), the bent board | done | `Sim/Rider/Press.cs`; `PressCheckTests`; `G/Rider/BoardFlex.cs`; stills `rider/` | #24, #51 |
| Skating on the flat: physics, key, sound | done | `SkateCheckTests` | #25 |
| Trunk and building wall collisions | done | `Sim/Rider/Collision.cs`; `ColliderCheckTests` | #23, #29 |
| Rocks: ridden as domes, faces stop you | done | `G/Trees/Rocks.cs` (`RockShape` fit, kind 1 with its snow height); `RockCheckTests`, `RockVectorTests`, `RocksTests` | #83 |
| Skis: physics, twin tracks, the menu toggle | done | `RideFlow.ApplySettings` (`Rider.Discipline`), `TrackLayer.SetDiscipline`, `MainMenu.SetDiscipline`; `TrackLayerTests.SkiBandsMergeAtOverlapAndSplitAtEightyPercent` | #55 |
| Legs and the chase camera soak up mogul bumps | done | `Sim/Terrain/BumpAbsorb.cs`, `G/Rider/RiderView.cs`, `RideDriver.Absorb`; `BumpAbsorbTests` (legs equal TS to 1e-9), `MogulAbsorbTests` (camera peaks 10 vs 42, 32 vs 44 and 32, 31 vs 111 deg/s; TS 10 vs 42, 32 vs 44 and 32, 31 vs 112) | #107 |
| Crashes: the ragdoll takes over, hits snow, trunks and walls, and blends back on the get-up; slide and get-up timings | done | `G/Rider/RiderRagdoll.cs`; `Sim/Rider/Crash.cs`; `CrashSlideTests`; stills `rider/side-crash-*.jpg` | #52; #229 open (polish) |
| Riding switch, stance regular or goofy | done | `FakieCheckTests`; `RiderView.Facing`; stills `rider/` | #25, #51 |
| **Snow** | | | |
| The snow model (powder, chop, ice and the rest) and its effect on the ride | done | `Sim/SnowConditions.cs`; `ConditionsCheckTests` | #24 |
| The day drives the snow you ride: hour, storm, new snow, the Snow conditions setting | done | `G/Riding/DaySnow.cs`, written each frame by `RideScene.ApplyDaySnow` (the groomers' skied-out look too); `DaySnowTests`, `RideSceneTests` | #384 |
| Spray, rumble, track depth and sound follow the snow | done | `Spray.cs`, `ChaseCamera.Rumble`, `TrackLayer` (the depth from the press and edge); `TrackLayerTests` | #39, #40 |
| 3D tracks, the knife-cut carve line, tracks over the bumps as drawn | done | `SnowTracks.cs` over `TrackLayer.cs`; `DrawnGroundTests`, `TrackLayerTests`, `TrackRingTests`; stills `synth/tracks` | #39 |
| Tracks fill faster while it snows | done | `RideScene.ApplyConditions` sets `SnowTracks.fillRate` (`DaySnow.TrackFillRate`); `DaySnowTests`, `RideSceneTests` | #384 |
| Snow sag under tracks; Snow dents setting | done | `G/Snow/SnowDeform.cs`; `RideScene.ApplySettings` (`_deform.enabled`) | #39 |
| Powder spray, hockey-stop sheet, landing burst, bow wave | done | `Spray.cs`; stills `synth/snow-vfx` | #40 |
| **World** | | | |
| Rocks with snow caps | done | `G/Trees/Shaders/Rocks.shader`, `Terrain/Shaders/TerrainRock.hlsl`, the cap from New snow (`RideScene.cs:449`); `RocksTests.TheSnowCapClampsAndAStillWindKeepsTheLee` (dotnet Trees.Tests, the values `Rocks.Unity.cs` sets). No still shot yet | #83 |
| Buildings, station shelters and their colliders | done | `G/Buildings/Buildings.cs`, `Shelters.cs`; `BuildingsParityTests.MatchesTs` | #43 |
| Buildings, lifts, rocks, people and tree cells wait for real ground | done | `TerrainQuadtree.GroundReady` (TS `groundReady`); `Terrain.Tests` `GroundReadyTests`, `LiftGroundWaitTests`, `TreePagesTests`, `PeopleCheckTests.APersonWaitsForTheGroundUnderIt` | #173 |
| Roads and catwalks; bridges with rideable decks | done | `G/Roads/Roads.cs`, `Bridges.cs`, `BridgeDecks.cs`, `Drape.cs` (`DrapeTests`: on the drawn surface through an in-place rebuild); stills `vail/roads` | #44; #146 |
| Peak and town labels on the horizon | done | `G/UI/Hud/HorizonLabels.cs`, `HorizonPick.cs`, `Pack/SightLine.cs`; `HorizonPickTests`, `HudRideTests.LabelsFollowTheSetting`. Re-projected every frame between TS's 15 Hz picks | #381 |
| Landmarks (the Back Bowls arch) | done | `G/Props/Landmarks.cs`; `PropsVectorTests.LandmarksPlaceAndBuildAsTs` | #45; #170 open |
| Landmark name toast | done | `RideScene.LandmarkPassed`, `RideFlow` (3 s); `PropsVectorTests.ALandmarkIsPassedOnceAndNotByTheMenusCamera`, `RideSceneTests` | #173 |
| Start at the pack's start landmark | done | `G/App/UserProfile.cs` `Resort` (`meta.start`), `MenuInfo.StartLine` (its label); `MenuRideTests.RideStartsEachMode`, `OutrunRunTests.RunMatchesTs` (TS re-recorded from `meta.start`), `MenuInfoTests.TheStartLineIsTsStartLabel` | #431 |
| Lift towers, cables, moving chairs, markers, the boarding ring, lift-line mazes | done | `G/Lifts/LiftNetwork.cs`, `LiftLines.cs`; `LiftTowerTests`, `LiftBendTests`; the name signs over the loading points: `G/UI/Hud/LiftSigns.cs`, `LiftSignLookTests`, `LiftRideTests.TheBoardableLiftsSignPulses` (#472) | #42 |
| Riding a lift, the lift picker, lift sounds, the monster on the cable | done | `G/App/LiftFlow.cs`, `RideScene.Ride` (`RiderSounds.onLift`, `chairPassed`), `OutrunMode` on `RideScene.Lifts`; `LiftRideSessionTests`, `LiftPickTests`, `LiftRideTests`; every lift on the fixed step: `LiftClockTests` | #172, #264 |
| **Modes** | | | |
| Time trial: courses, timing, splits, the HUD panel, the finish arrow, off course cancels, bests per jump mode | improved | `Sim/Gameplay/TimeTrial.cs`, `Courses.cs`; `CourseBoundaryTests`, `ModesTraceTests`, `SaveImportTests`. The clock starts on crossing the gate's line, not on leaving TS's invisible 14 m circle; a shared start forks into a lane and sub-gate per course, and the start shows GO (`TrialStarts.cs`, `UI/Hud/TrialFlash.cs`; `TrialStartTests`, `ModesTraceTests` against TS with the start moved, `TrialRunTests`) | #27, #57, #516 |
| Start and finish gates in the world | improved | On while the Time trial mode rides or Settings > Time trials is on (`G/Riding/TrialWorld.cs`, `RideFlow.SyncTrials`); `TrialWorldTests`, `PropsVectorTests.TrialSignsBuildAsTs`, `TrialRunTests`, `RideModesTests`. Starts stand at their lines and finishes within 120 m share one sign, so no two signs overlap on Vail or Breckenridge (`TrialSigns.cs`; `TrialStartTests.NoTwoSignsOverlap`), where TS stacks them | #105, #378, #516, #517 |
| Route walls, beacons, the ghost of your best | done | `G/Props/TrialRoute.cs`, `G/Rider/GhostRider.cs`; `TrialWorldTests` against TS vectors; the minimap's route line and flag: `MiniMap.cs`, `TrialRunTests` | #105, #412 |
| Outrun: the chase, difficulties, base or Endless, its HUD and end card | done | `G/App/Modes.cs`; `OutrunRunTests.RunMatchesTs` (TS stepped at 1/120 s), `OutrunTraceTests`; the same chase at any frame rate, where TS steps it per frame: `OutrunClockTests` | #53, #264 |
| Outrun chase sounds (gallop, roars, heartbeat); the music ducks and the war drums come in | done | `G/Audio/Chase/ChaseAudio.cs` against TS's recording (`ChaseParityTests`, `fixtures/audio/chase.json`); driven by `OutrunMode` (`OutrunSoundsTests`, `OutrunRunTests`); the yeti by `G/App/YetiSounds.cs`; the record scratch and resume in `MusicPlayer` (`ChaseMusicTests`) | #430 |
| Outrun eat sequence | done | TS's sequence step for step (`G/Monster/EatTimeline.cs`, `MonsterEat.cs`, `G/Rider/RiderView.Split.cs`, `docs/dev/ride.md`): grab, lift, rip with its pop and snow and confetti (and, `outrun.gentle` off, the rider torn in half: the top half in the right hand eaten at bite one, the legs in the left at bite two, copies of the rider as drawn at the catch; `MonsterEatSplitTests`, `RiderSplitTests`, `OutrunCatchTests`), jaw, two bites with their gulps, the board spat out to stick in the snow, the burp's cloud, the sting; its camera is TS's pose after the rig, the 0.3x first half second is in (`EatTimelineTests`, `MonsterPuffsTests`, `OutrunRunTests.RunMatchesTs`). | #296, #659, #669 |
| Replay or rewind shakes trees without taking their snow | done | `RideScene.Replayed` brushes with `live` false; `ReplayRideTests.ReplayShakesTreesWithoutTakingSnow` | #381 |
| Run stats: live run, run card, day totals, bests | done | `Sim/Gameplay/RunStats.cs`; `HudTests` | #57 |
| **Sky, weather, cameras** | | | |
| The real sun for the date and time; resort default, real time, a fixed hour, the month | done | `G/Sky/Model/Sun.cs`; `dotnet/SnowboardAnywhere.Sky.Tests` | #46 |
| Clouds, cirrus, contrails; flurries and storm with falling snow | done | `G/Sky/Model/Weather.cs`; `G/Vfx/FallingSnow.cs`; stills `vail/china-bowl-north-rim/weather` | #47 |
| Speed field of view, snow rumble, landing shake | done | `CameraRig.cs` | #49 |
| First person goggles overlay (frame, frost, drift) | done; look not judged against TS | `G/UI/Hud/GoggleOverlay.cs`, `G/Lens/Model/GoggleArt.cs` and `GoggleFx.cs`; `GoggleTests`, `RideExtrasTests`. Speed lines: `G/UI/Hud/SpeedLines.cs`, `SpeedLinesTests` | #382 |
| First person legs, board and arms | done: the body is never cut by the near plane and the head and torso keep their shadow (#176); the view turning over with a flip is past TS (#177) | `G/Rider/RiderFirstPerson.cs`, `CameraRig.FirstPersonNear`; `FirstPersonViewTests`; flip: `G/Camera/ChaseCamera.Views.cs` FollowFlip, `ChaseCameraTests` | #176, #177 |
| Goggle lenses, Auto by weather | done | `G/Lens/GoggleLens.cs`; `LensVectorTests`; stills `vail/china-bowl-north-rim/lens` | #48 |
| See-through trees | done | `G/Camera/TreeFadeDriver.cs`; `TreeFadeTests`; `docs/compare/unity/seethrough/` | #50 |
| **Sound, music, menus, loading** | | | |
| Board sound by surface, carve, wind, one-shots, rock scrapes | done; the snow, speed wind, jump and landing are now recordings (FEAT-873, `docs/dev/audio.md`), TS's behind `-oldsnow` | `G/Audio/Dsp/RideAudio.cs`; `RideSoundsTests.RideIsNotSilent`; `docs/compare/unity/audio/` | #60 |
| Four playlists, Shuffle all, the jukebox fallback | done | TS's tracks (plus 12 Lofi hip-hop tracks) are the music bundle, repo-root `music/`, downloaded by the game from its own release (`G/Packs/MusicBundle.cs`, `G/App/MusicFlow.cs`); the player's own folder or `SBA_MUSIC` plays instead when it has music, and the jukebox until the bundle is installed: `G/Audio/Jukebox/MusicPlayer.cs`, `Playlists.Pick`; `JukeboxParityTests`, `MusicPlayerTests`, `BundleMusicTests`, `MusicBundleTests`, `MusicFlowTests`, `MusicBundleRideTests` | #61, #245 |
| Spotify | dropped | `docs/unity-port-plan.md:300` | |
| The menu's still shown first, then a crossfade to the live resort; the shot's weather and time held on the menu | done | `G/App/MenuFlow.cs` (`MenuStillKeep`, `AttractContent.StillFor`, `MainMenu.SetStill`), `G/Riding/ShotHold.cs`; `AttractContentTests`, `ShotHoldTests`, `MenuStillTests`. The game's own Vail and Breckenridge entries carry their Unity stills (`StreamingAssets/attract/<slug>/unity/`, `AttractContentTests.TheGameOwnedShotsShowTheirUnityStill`) | #379, #657 |
| Menu ghosts ride the takes | done | Full rider bodies in the takes' outfits and gear, with the in-frame fade, the distance LODs and pose cadence, and the behind-the-terrain skip (`G/UI/AttractGhosts.cs`; `AttractGhostsTests`, `MenuRideTests`); the LODs keep the hands and feet far out, which are submeshes of the limbs here | #510 |
| Course list and Outrun options on the menu cards | changed | Only in the pause menu's Mode (`docs/dev/app.md`, the Ride state) | |
| Loading screen while the world streams; per-frame build budgets | changed | The menu's load bar; worker threads with caps (`TerrainLod.maxBuilds`, `TreeRenderer.uploadBudget`) | |
| Button shapes drawn for the pad in use | changed | Text glyphs (`MenuNav.PadGlyph`) | |

### URL parameters

Every TS parameter is parsed under the same name (`G/Options/GameOptions.cs`, `dotnet/SnowboardAnywhere.Options.Tests/GameOptionsTests.cs`). Every option has a reader in the game (#385): `RideScene` (with the live options, `RideScene.OnOption`), `UserProfile.LoadSettings`, `App` (`-cam eye`, `QuitAfter`, the stills, the spawn), `RideFlow`, `SettingsFlow` (the shadows) and `TreeRenderer.knobs`. The TS parameters the port leaves out are in `GameOptions.NotPorted`.

| Parameter | Outcome | Evidence | Card |
| --- | --- | --- | --- |
| `time` (the sun), `weather`, `valleyfog`, `rider`, `stance`, `lens`, `lowgfx` (the Low preset), `nomoguls`, `nodeform`, `bridgeguess` | done | `RideScene.OnOption` and `ApplyConditions` (`RideScene.Settings.cs`), `_options.BridgeGuess` in `RideScene`; `ResortChoice.WithCommandLine` | #64 |
| `pack` | done | `App` (`RunOptions.Current.Pack`) reads it after the picker's choice and before the last resort; an unknown slug opens the first-run screen, as TS's BUG-105; `AppHookupTests` (`ThePackOptionOpensThatResort`, `AnUnknownPackOpensTheFirstRunScreen`, `ThePickersChoiceBeatsThePackOption`) | #428 |
| `x`, `y`, `h` (spawn) | done | `RideFlow.LoadSpawn` over the drop-in and the start (`Spawn.Over`), cleared by a drop-in, Reset to resort start and a resort switch; `SpawnOverTests`, `SpawnOptionsTests.TheSpawnOptionsPlaceTheRider` | #385 |
| `cam=eye`, `pitch`, `fov`, `eye`, `spot` | done | `-cam eye` holds the menu's eye camera at the pose (`G/App/App.cs` `HoldEyeOption`) and TS's keys walk, look, rise and zoom it (`G/App/EyeFlow.cs`, `G/World/EyeWalk.cs`); P saves the shot, beside `-spot`'s view with its pose recorded in the Editor (`G/App/EyeShotFiles.cs`); the backquote to free fly is a register row; the Editor's `StillCapture` shoots spots; `EyeWalkTests`, `EyeShotFilesTests`, `EyeKeysTests`, `LiveOptionsTests` | #129, #664 |
| `cam=fp`, `debug=moguls`, live changes from the dev console | done | `RideScene.OnOption`, `App.OnOption`; `LiveOptionsTests.TheConsolesLiveOptionsChangeTheScene` | #129 |
| `menuframe`, `headless` | changed | `-menuStill` saves the menu frame; the tests drive `App` directly | |
| `treelines=runs` | dropped | The register | #79 |
| `boardRange` | done | `RideScene.BuildLifts` (the zone and the ring), read at the scene's build as TS reads its params once | #172 |
| `snowdepth` | done | `RideScene.ApplySnowpack` (`Shrubs.SetSnowpack`); `ShrubsTests.TheSnowpackSwitchesTheCollidersInPlace` | #83 |
| `debug` (the HUD's tuning lines), `debug=pad`, `notreelines`, `notrim`, `evenstems`, `csm` / `nocsm`, `noimpostors`, `noclumps`, `clumpfar`, `lod0`, `shadowtype`, `shadowsize`, `people` | done | `HudText.Line` (`HudTests.HudLineWithDebug`, against TS `fixtures/hud/hud-debug.json`); `DualSenseService` (`PadDebugOverlay`); `ForestKnobs` on `TreeRenderer` and `TerrainLod.Init` (`TreeBandsTests`, `ClumpVectorTests.ClumpBand`, `TerrainTreeLinesOffTests`); `GraphicsApply` (`GraphicsApplyTests`); `PeoplePlan` modes (`PeoplePlanTests.PeopleModesKeepTheSpots`) | #385 |
| `debug`: the tuning sliders, the replay's take keys, the map's mogul strokes, the menu shot form | done | The map strokes: `BaseMap` (`BaseMapTests`); the take keys: `ReplayViewer.TakeSpan`, `ReplayFlow.SaveTake` (`ReplayViewerTests`, `TakeFilesTests`, `ReplayRideTests`); the sliders are `-lead` (`LeadTune`, `LeadTuneTests`, `LiveOptionsTests`); the menu shot form is Shift+P in the eye camera (`G/UI/MenuShotForm.cs`, `G/App/MenuShotFiles.cs`; `MenuShotFilesTests`, `EyeKeysTests`), less Keep as a candidate (a register row) | #491, #664 |
| `account`, `shadowahead`, and `headless`, `menuframe`, `touch`, `treelines` out of the parser | dropped | `GameOptions.NotPorted` gives each reason; `account` is in the register | #385 |

## 5. Every TS check and tool

Every entry of the TS repo's `game/tools/` (122), and what became of it. "N of M" counts the check's labels. CI is `dotnet test` in `checks.yml`, which has the synth pack only, so a test that needs Vail is ignored there and runs on Drew's PC; PC is `node tools/unity_tests.mjs` or an Editor tool. `ST/` is `dotnet/SnowboardAnywhere.Sim.Tests/`, `dn/X` is `dotnet/SnowboardAnywhere.X.Tests/`. The sim checks were compared label by label; for the browser checks the coverage is from the TS header against the C# test names.

### Checks

| TS tool | Checks | Unity replacement | Coverage | Runs | Card |
| --- | --- | --- | --- | --- | --- |
| `carvecheck` | carve rates and radii | `ST/CarveCheckTests.cs` | ported, 10 of 10 | CI | |
| `brakecheck` | hockey stop | `ST/BrakeCheckTests.cs` | ported, 21 of 21 | CI | |
| `climbcheck` | uphill on foot | `ST/ClimbCheckTests.cs` | ported, 5 of 5 | CI | |
| `fakiecheck` | switch, trick names | `ST/FakieCheckTests.cs` | ported, 24 of 24 | CI | |
| `fallcheck` | fall line, edge catch | `ST/FallCheckTests.cs` | ported, 42 of 42 | CI | |
| `hardcarvecheck` | hard carve, washout | `ST/HardCarveCheckTests.cs` | ported, 20 of 20 | CI | |
| `jumpcheck` | pop heights | `ST/JumpCheckTests.cs` | ported, 18 of 18 | CI | |
| `lipcheck` | takeoffs | `ST/LipCheckTests.cs` | ported, 9 of 9 | CI | |
| `presscheck` | press balance | `ST/PressCheckTests.cs` | ported, 21 of 21 | CI | |
| `shrubcheck` | brush drag, snowpack | `ST/ShrubCheckTests.cs` | ported, 13 of 13 | CI | |
| `skatecheck` | skating | `ST/SkateCheckTests.cs` | ported, 12 of 12 | CI | |
| `conditionscheck` | HUD snow readout | `ST/ConditionsCheckTests.cs`, `dn/Hud/HudTests.cs` | ported, 31 of 31 | CI | |
| `wellcheck` | tree wells | `ST/WellCheckTests.cs`; `TerrainWellTests` on Vail | ported, 6 of 6 | CI; Vail on the PC | |
| `boundarycheck` | rope, crossings, the 1 in 30 | `ST/BoundaryCheckTests.cs`, `ST/YetiEggCheckTests.cs` | ported, 30 of 30 | CI | |
| `mogulcheck` | bumps, tree line pattern, riding | `ST/MogulCheckTests.cs`, `ST/DrawnGroundTests.cs`, `TerrainMogulTests` | 43 of 43: the legs in `ST/BumpAbsorbTests.cs`, the camera in `MogulAbsorbTests` | CI; the camera and the Vail part on the PC | #107 |
| `rockcheck` | rocks | `ST/RockCheckTests.cs` | ported, 9 of 9 (`CollidersCoverTheDrawnRocks` added) | CI | #83 |
| `collidercheck` | cells unload, fixed colliders stay | `ST/ColliderCheckTests.cs` (made-up cells); `G/Trees/Tests/ColliderStreamCheckTests.cs` (Vail's tree and rock cells streamed out and back twice round one collider) | ported: each rock held once after each return, the rocks still solid at 1.8 km and gone at 4.5 km, the same count back home, the post and fixed cylinders always there | CI; PC on Vail | |
| `crashcheck` | crash slide, ragdoll | `dn/Rider/CrashSlideTests.cs`, `tools/ts_crash_slides.mjs`; `G/Rider/Tests/CrashGetUpTests.cs` | slide and ragdoll match TS numbers; the get-up is ported (the slide ends and the ragdoll lets go, at 22 and 0 degrees); the replay and the ghost wait on the replay viewer | CI; PC | #381 |
| `treepuffcheck`, `standcheck`, `slowsigncheck`, `stationcheck`, `peoplecheck` | snow off boughs; stand stems; SLOW sign sites; shelters; people | `dn/TreeKit/TreePuffCheckTests.cs`, `dn/Trees/StandCheckTests.cs`, `G/Props/Tests/SlowSignCheckTests.cs`, `G/Buildings/Tests/StationCheckTests.cs`, `G/People/Tests/PeopleCheckTests.cs`; the TS vectors in `TreeSnowTests`, `TreeVectorTests`, `PropsVectorTests`, `BuildingsParityTests`, `PeoplePlanTests` | the checks' own rules ported: treepuffcheck 41 of 41 (the day's loads set as TS `treeSnowState` gives them, which `TreeSnowDay.OfDay` ports), standcheck 17 of 17, slowsigncheck on Vail, Big Sky and Breckenridge, stationcheck 11 of 11, peoplecheck's plan and its rides on a 15 degree slope; the `?people=` modes and hiding people are not in the game | CI; PC on Vail, Big Sky and Breckenridge | |
| `treelinecheck` | worn tree lines | `dn/Trees/TreeLineCheckTests.cs` (Vail's baked lines), `dn/Trees/TreeLineRulesTests.cs` (off-pack); TS vectors also in `ST/TerrainFieldTests.cs`, `TreeVectorTests.TreeLineReads`, `TreeSnowTests.TrimAndLeanMatchTs`, `dn/Pack/SynthParityTests.BakedTreeLinesMatchTs` | 26 of 34 rules ported, the pile steepness on since #212 (28 degrees on 99 %, 37 at most on Vail v17); the 6 about the pack's own lines and trunks are MapPacker-SnowboardAnywhere#318, the near index's 2 not needed (Unity has none) | CI for the off-pack rules; PC on Vail | #212 |
| `glancecheck` | look behind | `dn/EngineFree/GlanceCheckTests.cs` (synth, the six cameras, Widen view off and on); `CameraRigTests` | ported: every TS check per camera, 12 of 12 | CI | #750 |
| `treefadecheck` | see-through trees | `G/Camera/Tests/SeeThroughSceneTests.cs` (the scene in the Chase framing, through `TreeFade` and the shader's own `TreeFade.hlsl`); `TreeFadeTests` (the ease); `G/Camera/Editor/SeeThroughStills.cs`, `tools/ts_seethrough.mjs` (TS's run replayed) | ported: solid at 30 m, see-through at 12 m, the same tree 5 m either side solid, a crown over the rider fading, the tree in the board's path solid, the old line faded a quarter second after a 35 degree turn; the frame time with the fade on and off is `perf_budgets.mjs`'s (register) | PC, GPU | #734 |
| `lenscheck` | lens contrast | `dn/Lens/LensVectorTests.cs`, `dn/Lens/LensContrastTests.cs`; `G/Lens/Editor/LensCheck.cs` (`Contrast`, `Bench`) | ported: `LensCheck.Contrast` shoots every lens in a storm and under overcast with TS's contrast measure and rules, `Bench` fails at 1.5 ms; changed: a spot's eye view, not the rider's first person (TS's own note: the arms swung into the measured snow); the rider's goggles taking the lens colour is #446 | CI; PC, GPU | #446 |
| `clumpcheck` | far clumps | `dn/Trees/ForestHandoverTests.cs` (`TreeBands.Handover`), `dn/Trees/ClumpVectorTests.cs`, `G/Editor/Tests/ShaderCompileTests.cs` | ported: the handover with no hole and no double forest at every Trees setting, the terrain's canopy past the clumps, no tree cell past the handover, clumps on Low and past Medium's trees and never on High, `-noclumps`, `-clumpfar` and a pack with no cover levels; placement, cover and the stand mix against TS; the shaders compile. That the clumps change the picture is the forest check's Low sliders; TS's second depth path was a WebGL fallback Unity has no need of | CI; PC on Vail | #734 |
| `canopycheck` | canopy light | `dn/Trees/CanopyWalkTests.cs` (the walk through `CanopyFollow`: glade edges every 20 m, and Vail's Steep And Deep), `dn/Sky/SkyVectorTests.cs` (the light values) | ported: the walk, at most `Rate` a second, no up and down of its own, settled once it stops; its three stills with luma are the compare spots' (register) | CI; PC on Vail | #734 |
| `rockgripcheck` | drawn rock rides as rock | `ST/RockGripCheckTests.cs` (Vail); the sampler bit for bit in `ST/TerrainFieldTests.cs` | ported: TS's 6 m scan 700 m round Vail's start finds the steepest face with no mask rock (57 deg) and an open 18 deg slope, and its three checks pass (the face rides as rock at half grip, the slope as snow with no rock) | CI for the sampler; PC on Vail | #736 |
| `ridecheck` | streaming, same ride twice | `dn/EngineFree/RideCheckTests.cs`; `G/Ride/Tests/TraceRideTests.cs`, `G/Ride/Editor/RideCheck.cs` | ported, plus a cold run: TS's 25 s tuck from the start through `RideSession` on a streaming pack, a cold run on an empty pack and two restarts, the same every frame in TS's 20 fields, no coarse steps, no failed tile (`RideSession.Surround` loads the 3 x 3 tiles under the rider synchronously, so the cold run shows a fresh session rides as a restart, not that tile arrival order is harmless); top speed and tiles loaded logged (tile arrival times: the `-perf` report) | CI on synth; PC on Vail | #736 |
| `liftunloadcheck`, `liftboardcheck`, `gondolacheck` | lifts | `dotnet/SnowboardAnywhere.Lifts.Tests/LiftUnloadTests.cs`, `LiftRideSessionTests.cs`, `dotnet/SnowboardAnywhere.Ride.Tests/LiftKeysTests.cs`, `LiftPickTests.cs`, `G/UI/Settings/Tests/LiftPickerNavTests.cs`, `G/App/Tests/GondolaRideTests.cs`, `ST/LiftRideTraceTests.cs` | ported: the unload rules on every chairlift and gondola (`LiftUnloadTests`: synth in CI, its chair also as a gondola; vail's 21 chairs and 2 gondolas on the PC); the zone, the ring, the corral and `-boardRange` (`LiftRideSessionTests`); the strap key in the zone and E on foot (`LiftKeysTests.TheStrapKeyInTheZoneUnstrapsAndEStrapsInAndBoards`); the picker's Down and Esc (`LiftPickerNavTests`); the gondola's eyes, chase and spray (`GondolaRideTests`); the cabin, bench and rack (`RiderChairTests`, `RiderSeatedTests`, `SeatedLiftTests`) | CI; PC | #732 |
| `mazecheck` | lift-line mazes | `LiftTowerTests` | not determined | PC | |
| `mountaincheck` | 3D map, drop zones | `MapKeysTests`, `DropZoneTests` | ported in substance | PC | |
| `outruncheck` | the chase | `OutrunRunTests`, `StillsTests` | ported, and stronger: frame parity with a TS run | PC | #296 |
| `oobcheck` | rope and yeti in the game | `ST/YetiEggCheckTests.cs`, `PropsVectorTests`, `RideRulesTests.TheCycledCameraIsTheDefaultAndTheRopeWakesTheYeti` | ported: the yeti wakes over the rope in the game | CI; PC | |
| `menucheck` | menus, settings, rebind | `SettingsNavTests`, `MenuLayoutTests`, `dn/Settings/SettingsTests.cs`, `SettingsEditorTests`, `MenuIntentsTests`, `MenuRideTests`, `PickerNavTests`, `RideKeysTests`, `MenuCheckRideTests` | ported label by label (the map is in #733's PR): new `MenuCheckTests` (rebind Esc on a key and a controller slot, a second slot, the Apply / Discard question and its Esc, the keyboard walk); changed: the menu's course list (`docs/port-decisions.md`), `-cam eye`; ported (#749): a pad button held through Resume, RIDE, the map's close or drop in, or a lift pick is no riding press until let go (TS `padMute`: `PadMuteTests`, `RideMappingTests.AButtonHeldThroughAHandBackIsNoJumpUntilPressedAgain`, the hand-backs in `RideFrameTests`, `RideModesTests.TheMapsCloseMutesThePad` and `LiftPickTests.APickAndACloseEachMuteThePad`, one press in `RideKeysTests.TrackAndPisteKeysRidingOnTheMapAndInReplay`); ported (#751): the pad skipping the keyboard key slots and colour rows (`MenuCheckTests.ThePadSkipsTheKeyboardSlots`, `SettingsNavTests.PadReachesEveryRow`), the fps readout live while paused and Options over Settings closing both and cancelling a listening slot (`RideFrameTests.ThePauseMenuTakesTheFrame`, `MenuCheckTests.ClosingThePauseClosesSettingsAndCancelsAListeningSlot`); changed (#751, `docs/port-decisions.md`): no loading screen on Apply, the Weather group following the focus; tested (#753): the 21 labels Unity had with no test, the pause menu's own in `MenuCheckTests` (`DownWalksTheWeatherRows`, `ModeOpensSwitchesAndClosesOntoItsButton`, `OneQuitPressOnlyArmsIt`) and the app's wiring in `G/App/Tests/MenuCheckRideTests.cs` (the menu before live, the live menu, Settings over the pause, Reset all then Quit); not applicable: WebGL warnings, console errors | CI; PC | #733, #749, #751, #753 |
| `padcheck` | DualSense reports, menus on a pad, rumble in a session | `dn/DualSense/TsVectorTests.cs`, `DeviceTests.cs`, `PadEventTests.cs`; `SettingsNavTests`; `PadFeedRideTests` | reports ported as vectors; the ride's feed and Vibration off in play mode; menus partly | CI; PC | #117 |
| `statecheck` | riding, replay, pause, rewind, map | `MenuRideTests`, `MapKeysTests`, `ReplayRideTests` | the replay and rewind checks (open, close on Esc not into pause, R does nothing there, frozen sim, nothing behind the map); the minimap's frame is `MiniMapTests` and `TrialRunTests` | PC | #381 |
| `switchcheck` | switch as drawn | `ST/FakieCheckTests.cs`, `HudTests`, `G/Rider/Tests/SwitchDrawnTests.cs`, `TrialWorldGhostTests` | ported: physics, HUD and trick names; the drawing (turned round with no pop, toe side and edge by stance, the head along the travel) on the 15 degree plane for regular and goofy; the switch ghost | CI; PC | |
| `favoritescheck` | favorites | `dn/Packs/PackTests.cs` (`StaleNoteAndFavorites`: stored, read back, order), `PickerNavTests.TheStarListsAResortFirstAndKeepsTheFocus` | ported: the star by keyboard, the tiers, the focus on the star, the rows walked past the heading, unstarring (the pad's A is the same select, `MenuIntentsTests`); changed: blocked browser storage, as the saves are files | CI; PC | #733 |
| `saveexportcheck` | saves export | `dn/Settings/SettingsTests.cs` (`ExportWritesEverySaveAsStoredAndNothingElse`, `ExportImportRoundTrips`), `MenuCheckTests.ExportWritesTheSavesFile`, `ST/SaveImportTests.cs` | ported: the file named by its date, format, version, date, every save as stored, nothing else, the row's count, pressed through the screen | CI; PC | #733 |
| `releasecheck` | release toast | `dn/Packs/ToastTests.cs` | its cases ported; the browser half not | CI | |
| `getpackcheck` | pack download and swap | `dn/Packs/PackTests.cs`, `NetworkTests.cs` | ported for the install path: `ReleaseZipTests` (BUG-095's swap: retried, given up with the old pack back and the TS message), `PackTests.ACopyIsReplacedOnlyWhenAsked`, `AnOlderLocalBuildIsRefused`, `UpdateFromAnOlderFormat` (BUG-106), `CatalogFallsBackToTheRawFile`; changed: `--from` copies (a dev pack is read in place, `ADevPackIsShadowedNotTouched`); not applicable: the token (a player sends none) and the dev server's `/__packs` routes | CI | #733 |
| `accountcheck` | accounts on fakes | `dn/Accounts/AccountTests.cs`, `ModelTests.cs` | ported in substance | CI | |
| `accountmenucheck` | the menu's account line and panel | `G/Accounts/Tests/AccountMenuTests.cs` | ported: the line in each state, Sign in from the corner, the keys in the fields, refusals, busy, adding a method, Sign out (fakes, as TS) | PC | #379 |
| `aircheck`, `snowcheck`, `powdercheck` | air time on groomers; snow kinds and speeds at Vail spots; the board in loose snow | `dn/Sim/AirCheckTests.cs`, `dn/Sim/SnowCheckTests.cs` (over `VailRide`: the baked lines and detected trunks, no stems, rocks or wells) | `aircheck` ported: TS's seeded spots, at most 1 terrain takeoff per km (0.29 measured) and none on carves, limits set from TS's Vail numbers (SnowboardAnywhere#616); `snowcheck` 16 of 18 rules (the URL hour is `DaySnowTests`; no console errors without a browser); `powdercheck` ported for the board (`G/Rider/Tests/PowderSetDownTests.cs`, on a plane with the sim's own powder and groomer days, so no Vail); its on-foot check (boots down by the boot sink) waits for the body on foot | PC (needs Vail) | powdercheck's on-foot check with #485 |
| `hardposecheck`, `leadcheck`, `leancheck` | rider clearances and body lead | `G/Rider/Tests/RiderPoseCheckTests.cs`; stills in `RiderStills.cs`, `tools/ts_rider_stills.mjs` | ported as numbers: the hard carve clearance, lean, hips and squat; the lead order and yaw. The board-past-the-edge and tap-kink rules fail in TS too (4.30 deg, 0.214); Unity meets them in Realistic, and the Classic case stays ignored (#474). `leancheck` has no pass or fail; these rules cover its numbers | PC | #474 |
| `trailcheck`, `walkcheck` | tracks; foot plants | `G/Snow/Editor/SnowTools.cs`, `BootTools.cs`, `ReplayDressing.cs`; `SnowToolsRideTests`, `BootToolsWalkTests` | ported: stills and plants against TS; the stills render under the sky with TS's tone mapping (no clipped snow) and hold what TS's stills of the game's page hold: the rider at the replayed pose, its spray and powder hold, and the trees (both tests assert each still's rider in frame, spray and hold in the carve, trees round the run). No TS walk log is kept, so `BootToolsWalkTests` replays TS's powder ride; a walk's stills need a log recorded from TS | PC | #682 |
| `buildprogresscheck`, `resortsearchcheck`, `skippedcheck`, `gatecheck` | Build it | `dn/BuildIt/BuildProgressTests.cs`, `SearchAndBuildTests.cs`, `BuildsRouteTests.cs` (`TheGate`), `dn/Packs/ResortBuildsTests.cs` (`SkippedNoteAndSlugName`), `BuildWatchTests.cs` | ported in substance; gatecheck's launcher bundle half is not needed (no launcher) | CI | #59 |
| `origincheck`, `packcachecheck`, `hotcheck` | dev server | none | not needed: the game has no HTTP server and no Vite | | |

### Stills, perf, helpers, recorders

| TS tool | Unity replacement | Coverage | Card |
| --- | --- | --- | --- |
| `shoot_spots` | `tools/unity_spots.mjs`, `G/Editor/StillCapture.cs` | ported | #66 |
| `compare` | `tools/unity_spots.mjs --ts`, `tools/side_stacks.py`; build against build or pack against pack sliders: `tools/forest_check.mjs` (`--a`, `--b`, `--a-packs`, `--b-packs`), with the crown cover round each view | done for the forest check's views (`test_forest_check.py`); another spot's build against build slider is not built | #260 |
| `shoot`, `shoot_features` | `RideCheck.cs` (load and ride), `RideStillsTests.BornFreeCameraStills` (the six cameras), `LiftRideTests.RidesAChairAndSkipsToTheTop`, `MiniMapTests`, `DropZoneTests.EachZoneDropsWhereTsDoes`, `BuildingsParityTests.MatchesTs`, `ST/RockCheckTests.cs`, StillCapture's feature steps | ported, a test per step of TS's two tools | #172 |
| `aerial`, `views`, `views-ao.json`, `views-rock.json`, `views-rock-close.json`, `views-snow.json` | `StillCapture -poses <file>` (`EyePose.FromList`, `EyePoseListTests`); the lists in `fixtures/views/` | ported: both list forms in one run; changed: aerial's JS `eval` variants are `-quality` and `-newsnow`, and its per-still draw calls and GPU time are `perf_budgets.mjs` | |
| `cishot`, `cishot_diff` | `tools/perf_budgets.mjs` for the scene budgets, on the PC; `RidePlayTests` fails on a logged error; `G/Editor/Tests/ShaderCompileTests.cs` (every project shader compiles without an error; 3 warnings printed, #473) | ported; the stills diff is not needed (the compare spots and the GPU round) | #473 |
| `treeshot` (tool and folder) | `G/Trees/Editor/TreeShot.cs` (the stills and the budget table, exit 1 on a break); `TreeKitBudget`: `dn/TreeKit/TreeKitBudgetTests.cs`, `TreeKitAssetTests.TheCommittedKitMeetsItsBudgets`, and the bake (`TreeKitBake.Run` exits 1); `dn/TreeKit/TreeKitTests.cs`, StillCapture's `-treedump` | ported: lineup, LODs, distance row, snow levels and shrubs at three depths, the triangle and texture budgets; the build time budget is changed (the kit is baked in the Editor), the per-LOD snow share table is not ported (register) | #734 |
| `brakeshot`, `carveshot` | `G/Vfx/Editor/SnowVfxStill.cs`, `SnowTools.cs` (`RiderReadout`, `RiderReadoutTests`), `tools/vfx/` | ported: the stills under the sky, and each shot's board angle off the travel, brake, edge and its share of full, radius, skid, slip and hard carve; the track's width is the trench width `SnowTools` measures (carveshot's header named a half width it never printed) | |
| `peopleshot` | `StillsTests` (with `SBA_STILLS`) | stills ported | |
| `rider` | `RiderStills.cs`, `tools/ts_rider_stills.mjs`, `G/Rider/Tests/RiderCloseUpTests.cs` | ported, and stronger: the worst boot gap every frame through TS's ride, failing at 1 cm on the board and 2 cm on skis (TS only printed it) | |
| `shoot_attract`, `attract_look` | none | Unity stills are shot by MapPacker's `pipeline/unity_attract.py` through `StillCapture`; the game's own shots were shot the same way into `StreamingAssets/attract/<slug>/unity/`, and their looks record the `shot`, so a pose or condition edit fails `TheGameOwnedShotsShowTheirUnityStill` until reshot | #657 |
| `canopy_compare`, `canopy-views.json`, `canopy_clip` | `tools/forest_check.mjs` (Drew's two views, Low and High, with and without powder, as sliders; `CrownCover`, `ForestCoverTests`); the frame cost per view and preset: `perf_budgets.mjs`; the trees' share of draw calls: the `treeperf` row | changed for the compare: the forest check; `canopy_clip` ported as `tools/canopy_clip.mjs` and `G/Trees/Editor/CanopyClip.cs` (the ride-in clip under the game's per-frame caps, TS's flicker and pop measure, `--stats`; `tools/test_canopy_clip.py`) | #734 |
| `gpu_ab`, `playperf` | the player's `-perf` run (`G/App/Perf/PerfRun.cs`), `tools/perf_budgets.mjs`; `PerfRunTests`, `FrameStatsTests`, `tools/test_perf_budgets.py`; `--ablate`: `G/App/Perf/PerfAblation.cs` | ported, `--ablate` too (at every view, not one spawn pose) | #67, #388 |
| `treeperf` | `G/Trees/Measure/TreesMeasure.cs` (with and without trees per spot, trees per LOD) | partly: no draw calls or triangles for the trees alone | #102 |
| `terrain-terms.json` | `perf_budgets.mjs --terms` (the player's `-perfTerms`, `G/App/Perf/PerfTerms.cs`); the switches are `Terrain.shader`'s `_TERRAIN_TERMS` keyword and `TERM_` bits (`G/Terrain/Shaders/TerrainTerms.cs`); `TerrainTermsTests`, `PerfRunTests`, `tools/test_perf_budgets.py` | ported, at every view, with four Unity terms beyond TS's list; numbers: the GPU round | #629 |
| `loadperf`, `tileperf` | the `-perf` report's `load` and per-row `tiles` (`G/World/LoadLog.cs`, `TileCost.cs`, `PackStream.Tiles`, `G/App/Perf/PerfRun.cs`), `tools/perf_budgets.mjs --load`, the coarse height fallbacks and the ride's coarse steps per row (`PackReader.CoarseFallbacks`, `OtherFallbacks`); `LoadTests`, `PackStreamTests`, `PerfRunTests`, `CoarseFallbackTests`, `tools/test_perf_budgets.py` | ported; loadperf's `--profile`, `--held`, `--expiry`, `--stale-build` and tileperf's per-requester split, `--emulate-coarse`, `--look4`, `--shots`, `--track` are not (port-decisions) | #429, #631 |
| `probe` | the batchmode log | not needed | |
| `host`, `launcher`, `launcher_browser`, `pack_routes`, `same_origin`, `dev_hot`, `source_hashes`, `paths`, `browser` | the Unity player | not needed | |
| `png` | the pack package's PNG decoder (`dn/Pack/DecodeTests.cs`) | ported | |
| `package` | `tools/release/package.mjs` | ported | #68 |
| `get_pack` | `G/Packs/Catalog.cs`, `PackInstall.cs` | ported in the game, no command line | |
| `sync_contract` | `tools/sync_contract.mjs`; `dn/Pack/PackContractTests.CopyMatchesMapPackerMain` | ported; the format range is `reads.json`, read by `PackFormats` | #104, #142 |
| `resort_build_routes`, `build_progress`, `accounts` (folder) | the `dotnet/SnowboardAnywhere.BuildIt` service (`ResortService.cs`, `BuildProgress.cs`, `TokenVerifier.cs`) | ported | #59 |
| `set_role` | none | not needed: an account admin tool, stays in the TS repo | |
| `prep_textures`, `fetch-music` | partial | `tools/fetch-music.ps1` adds tracks to `music/`, and `tools/release/music.mjs` zips it as the music bundle; where the rock textures come from is not scripted here | #245 |
| `trace_record`, `fixtures` (folder) | stays in TS; read by `ST/TraceStepTests.cs`, `ST/TraceEnvelopeTests.cs`, `TraceRideTests` | ported as the reader | #364 |
| `pack_export` | stays in TS; read by `dn/Pack/SynthParityTests.cs` | ported as the reader | |
| `auto_attract`, `ghost_lines` (tool and folder), `ghost_lines.config.json`, `attract_files`, `trim_take` | `Game/Ride/GhostLines/` and `Game/Ride/Editor/AttractRideTool.cs`: the start-run ride (`auto_attract`'s ride, `page.mjs` `ride`, the config's defaults); the takes are played (`ST/AttractTests.cs`) | ported: generated takes (`dn/EngineFree/AttractRideTests.cs`). Not ported: the stills (MapPacker's `unity_attract.py` shoots them), the menu frames, and the drawn-line steps of `ghost_lines` (shot, lines, cast, straight-liners) | #248 (Vail's) |
| `bodytune` | none | not needed until dual-stick control is built | #230 |

### FEAT-518's question: do `treelinecheck` and `mogulcheck` need Unity ports?

**`mogulcheck`: no more work, it is ported.** `ST/MogulCheckTests.cs` has the same samples and limits (36 labels) and `ST/DrawnGroundTests.cs` the 3 drawn-snow ones; #107 added the legs (`ST/BumpAbsorbTests.cs`) and the camera (`MogulAbsorbTests`). Its Vail part is `MogulCheckTests.VailSteepAndDeep`, built from the pack's `features.json` and `treeLines.json`, ignored without `packs/vail` and so run only on the PC. Run it and `TerrainMogulTests` on each pack refresh: a failure there is the pack moving, not the port. FEAT-389's refresh (MapPacker #443, Vail v15, build 20261221T154637Z-bc6aa7) moved `treeLines.json`, 68 of 144 `traffic/` tiles and 67 of 144 `moguls/` tiles against v14, and left `features.json` byte-identical (the `mogulScore` move FEAT-389 planned went to FEAT-687's traffic-driven mogul strength instead). On v15 `VailSteepAndDeep`, `TerrainMogulTests` and every `TreeLineCheckTests` rule pass, and `RideCheck` loads and rides it (#184).

**`treelinecheck`: yes, port the part that tests game code; leave the pack's part to MapPacker.** Nothing in Unity carries its rules today, only TS-vector parity of the same functions. Unity has no planner (#79), but it does have the code under most of the rules: the trench and its berm, the side-hit piles (`Sim/Terrain/TreeLines.cs`, `linePiles`), stems moved out of the trenches (`TreeLineIndex.PlaceStem`), the snow on a line, the trim and the crown lean. Those rules belong in a Unity `TreeLineCheckTests` on the baked lines, because FEAT-389's new seeds change Unity directly, with no planner to fall back on. The rules about the pack's content (Steep and Deep's 3 or 4 lines, the drop-ins from the cat track, no detected trunk in a corridor, no trim far from runs) are MapPacker's (`pipeline/tests/test_tree_lines.py`), and the planner's own (the same lines every time from the runs, the near index, `--runs`) have no Unity code to test. Ported by #386: `dn/Trees/TreeLineCheckTests.cs` and `TreeLineRulesTests.cs`. MapPacker's `test_tree_lines.py` checks only synthetic terrain, so the pack-content rules on a real pack are MapPacker-SnowboardAnywhere#318; "no trim far from runs" and "the Steep and Deep trees are trimmed" test `TreeLineIndex.TrimAt`, game code, and are in the Unity port.

**BUG-182** ("the piles ease up, never a wall" fails on Vail's 45 degree face) is not ported as an assertion anywhere. It is the same defect as #212 (BUG-204), which says `linePiles` carries the same constants and that no pile-steepness test exists yet; that test is the first rule of the port above. It is ported as `TreeLineCheckTests.ThePilesEaseUpNeverAWall`, which measured 45 at most (limit 40) on Vail build 20261125T165832Z-503a2e, the same as TS. #212 found the shape at fault, not the limit: every face over 30 degrees was a pile pressed against another line's trench rim, or a segment's pile measured round its end over the next segment's wall. With the fix (a pile capped to the room before the next line's trench, and a 1 m handover past a joined end) it passes: 28 at most on that build, 37 on v17 (20261221T213826Z-6ff2fc); the same patch in TS passes `treelinecheck.mjs` with the same numbers.

## 6. Every compare spot

Every `spot.json` under `docs/compare/` (40 spots, 119 views), shot in both games from the same camera at 1280x720. The Unity stills are `main` at a92faf4b (Vail and Big Sky from the PC runner's Unity stills job; Breckenridge from this page's branch, which has the same game code, with the pack in a scratch folder since it is not among the PC's packs); the TS stills are the TS game at a0c2cd9, built the same day. Both games read the same pack folder for a shoot, and each row names the build (`pack.json` beside the stills, copied into `diff.json`), so a pack refresh is not read as a difference between the games: vail/v10 is build 20261125T165832Z-503a2e, bigsky/v6 is 20261125T171011Z-b5534c, breckenridge/v6 is 20261125T044721Z-4c9b5f (`gh release view`). The side stacks are `docs/compare/unity/<pack>/<spot>/side-<view>.jpg`, TS above and Unity below.

The difference is the mean absolute RGB difference of the two stills, 0 to 255. It shows which views moved, not how alike they look (`docs/dev/testing.md`). Outcome for every row: **shot, look not judged**. The look is Drew's on the GPU.

### Vail: 19 spots, 58 views, 58 shot in Unity, 58 side stacks

| Spot | Views | Unity / TS / stacks | Weather | Pack, both games | Mean difference (range) |
| --- | --- | --- | --- | --- | --- |
| `back-bowls-campbells` | 2 | 2 / 2 / 2 | clear | vail/v10 | 4.8 (2 to 8) |
| `back-bowls-sign` | 2 | 2 / 2 / 2 | clear | vail/v10 | 8.1 (8 to 8) |
| `back-bowls-yonder` | 5 | 5 / 5 / 5 | overcast | vail/v10 | 3.4 (3 to 4) |
| `blue-sky-belles-camp` | 4 | 4 / 4 / 4 | clear | vail/v10 | 21.6 (19 to 23) |
| `blue-sky-hornsilver` | 2 | 2 / 2 / 2 | cirrus | vail/v10 | 12.8 (11 to 15) |
| `blue-sky-in-the-wuides` | 4 | 4 / 4 / 4 | cirrus | vail/v10 | 8.1 (4 to 12) |
| `blue-sky-petes-express` | 3 | 3 / 3 / 3 | clear | vail/v10 | 10.6 (9 to 12) |
| `blue-sky-the-divide` | 4 | 4 / 4 / 4 | scattered | vail/v10 | 21.1 (17 to 26) |
| `born-free` | 4 | 4 / 4 / 4 | clear | vail/v10 | 10.0 (8 to 12) |
| `china-bowl-north-rim` | 1 | 1 / 1 / 1 | cirrus | vail/v10 | 5.7 (6 to 6) |
| `china-bowl-poppyfields` | 4 | 4 / 4 / 4 | clear | vail/v10 | 3.6 (2 to 5) |
| `eagles-nest-deck` | 4 | 4 / 4 / 4 | broken | vail/v10 | 14.2 (10 to 20) |
| `mid-vail-wildwood` | 4 | 4 / 4 / 4 | overcast | vail/v10 | 7.3 (6 to 8) |
| `mongolia-bowl` | 4 | 4 / 4 / 4 | flurries | vail/v10 | 4.1 (2 to 6) |
| `prima-browns-face` | 5 | 5 / 5 / 5 | flurries | vail/v10 | 10.6 (7 to 14) |
| `silk-road-slow` | 1 | 1 / 1 / 1 | clear | vail/v10 | 5.3 (5 to 5) |
| `sleepy-time-road` | 3 | 3 / 3 / 3 | cirrus | vail/v10 | 5.1 (4 to 6) |
| `the-slot-corner` | 1 | 1 / 1 / 1 | clear | vail/v10 | 7.1 (7 to 7) |
| `the-slot-lower` | 1 | 1 / 1 / 1 | clear | vail/v10 | 6.3 (6 to 6) |

### Big Sky: 11 spots, 41 views, 41 shot in Unity, 41 side stacks

| Spot | Views | Unity / TS / stacks | Weather | Pack, both games | Mean difference (range) |
| --- | --- | --- | --- | --- | --- |
| `base-of-madison-8` | 4 | 4 / 4 / 4 | default | bigsky/v6 | 18.3 (15 to 23) |
| `base-of-southern-comfort` | 4 | 4 / 4 / 4 | default | bigsky/v6 | 10.3 (8 to 12) |
| `base-of-swift-current-6` | 5 | 5 / 5 / 5 | default | bigsky/v6 | 9.3 (7 to 11) |
| `castle-rock` | 4 | 4 / 4 / 4 | default | bigsky/v6 | 10.2 (6 to 16) |
| `mount-chipperfield` | 2 | 2 / 2 / 2 | default | bigsky/v6 | 8.6 (8 to 10) |
| `top-of-dakota-3` | 3 | 3 / 3 / 3 | default | bigsky/v6 | 13.1 (10 to 15) |
| `top-of-explorer-gondola` | 2 | 2 / 2 / 2 | default | bigsky/v6 | 11.4 (7 to 16) |
| `top-of-headwaters-2` | 3 | 3 / 3 / 3 | default | bigsky/v6 | 15.2 (12 to 17) |
| `top-of-lone-peak-tram` | 7 | 7 / 7 / 7 | default | bigsky/v6 | 13.5 (9 to 19) |
| `top-of-powder-seeker-6` | 3 | 3 / 3 / 3 | default | bigsky/v6 | 7.4 (5 to 11) |
| `top-of-shedhorn-4-high-speed` | 4 | 4 / 4 / 4 | default | bigsky/v6 | 11.6 (8 to 17) |

### Breckenridge: 10 spots, 20 views, 20 shot in Unity, 20 side stacks

| Spot | Views | Unity / TS / stacks | Weather | Pack, both games | Mean difference (range) |
| --- | --- | --- | --- | --- | --- |
| `base-of-colorado-superchair` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 9.9 (8 to 12) |
| `base-of-peak-8-superconnect` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 20.6 (19 to 23) |
| `base-of-quicksilver-superchair` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 14.6 (13 to 17) |
| `crystal-peak` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 17.1 (13 to 21) |
| `peak-10` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 23.7 (21 to 27) |
| `top-of-6-chair` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 8.3 (5 to 11) |
| `top-of-falcon-superchair` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 12.2 (12 to 13) |
| `top-of-horseshoe-bowl-t-bar` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 13.1 (10 to 16) |
| `top-of-imperial-superchair` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 13.9 (10 to 17) |
| `top-of-kensho-superchair` | 2 | 2 / 2 / 2 | default | breckenridge/v6 | 12.3 (10 to 14) |

A builder's read of four stacks, to say where to look first; it is not the sign-off:

- `mid-vail-wildwood/east` (overcast): the terrain, forest edge, lift, rope and shelter line up. Unity's shelter roof is bare grey where TS's carries snow, and the snow is a shade darker.
- `china-bowl-north-rim/southwest` (cirrus): ridgelines, the rock outcrops and the lone trees line up. Unity's far forest across the valley is lighter and thinner than TS's.
- `blue-sky-belles-camp/north` (clear): the same trees in the same places. Unity's near trees are much darker (trunks and crowns nearly black), there are no tree shadows across the snow, and the sky is a deeper blue. This is the register's "forest tone and near-tree shadows" row (section 8) and among the largest differences on Vail.
- Big Sky `base-of-swift-current-6/across`: the base, the maze rope, the lift shelter and the lodges line up. Unity's snow has no old ski tracks (#114), its lodge walls are darker, and the clouds sit in different places.

Not compare spots, but shot the same way and already committed under `docs/compare/unity/`: `cameras/`, `rider/`, `people/`, `seethrough/`, `audio/`, `firstrun/`, `release/`, `synth/` (tracks, bootprints, snow VFX) and Vail's `hud`, `map`, `menu`, `picker`, `settings`, `moguls`, `roads`, `terrain-lod`, `tree-snow`, `tree-well`. They are from their own cards' PRs (Nov 30 on) and were not re-shot here, so their rows in `diff.json` say `not recorded` for the pack.

## 7. The code (Clean C#, Phase 8)

Outcome: **open**. FEAT-502's idiom check is not built (#161 is open), so its four patterns (#161's body) were run by hand over `unity/Assets` and the embedded packages, tests left out. The lowercase count is a regular expression's, so a few lines are false hits (a default parameter, for one).

| Idiom | Left | Where | Reason | Card |
| --- | --- | --- | --- | --- |
| Lowercase public members | about 1,090 lines | the sim package 338; `Game/UI` 186, `Audio` 60, `Props` 52, `Rider` 43, `Packs` 42, `Snow` 41, `Lifts` 34, `Camera` 34, `Terrain` 31, `Roads` 29, `Trees` 27, `People` 27, `Input` 25, `Vfx` 16, `Monster` 13, `App` 11, `Buildings` 10, under 10 each in `Sky`, `World`, `Options`, `Lens`, `Accounts`, `Ride`, the pack package; `Assets/Spike` 49 | The sim rename is in progress and the view rename waits on it; Spike is to be deleted | #154 (sim), #160 (`Game/`), #158 (Spike) |
| `Dictionary<string, object>` outside tests | 133 uses in 31 files (#158 took `Spike/Trees`' 5) | the sim and pack packages 6 files each; `Game/UI` and `Accounts` 3 each; `Trees`, `Packs` 2 each; 1 each in `World`, `Terrain`, `Ride`, `Props`, `People`, `Lens`, `Audio` | The hand-written `Json.cs` is still the parser (`unity/Packages/com.snowboardanywhere.pack/Runtime/Json.cs`) for the settings, saves, `Game/Packs` and tests; #156 moved the pack package's readers, `PackMeta.Raw`'s readers and `Claims` onto typed Newtonsoft classes | #632 |
| `DetMath.` outside the sim, `Game/Trees/Generation` and `Game/People` | 9 uses in 1 file | `Game/Props/SlowSignSites.cs` (9) | Seeded placement that must match TS bit for bit (`PropsVectorTests.SignSitesEqualTs`), which is the rule's own exception; #161's allowed list should name the two folders | #161 |
| `Action<>` with 3 or more type arguments | 7 lines in 5 files | `Game/Packs/PackInstall.cs`, `Game/Trees/TreeSnowShed.cs`, `Game/UI/Map/MapScreen.cs`, `MountainView.cs`, `Game/World/PackStream.cs` | Not yet converted | #160 |
| `Js.` | none | | Done | #155 |

Phase 8 cards: #152, #153, #155 and #157 are closed. #154 (in progress), #156, #160 and #161 are open; #158 deleted `unity/Assets/Spike/`, the spike scenes and `tools/spike_measure/`. `App.cs` is 266 lines against #157's "under 200".

## 8. The register (`docs/port-decisions.md`)

Each row of the register, in its order: closed by its card, or still open with the reason.

| Decision | Status | Why |
| --- | --- | --- |
| Ports kept TS names and structure | open | #153 and #155 are closed; #154, #156, #158 and #160 are open (section 7) |
| `DetMath` in `TerrainWellTests`' grid ground and ride start | open, standing | #323 is closed and left it on purpose: the test still holds the ride to TS at 1e-9 |
| `DetMath` in `Collider`, `Courses`, `Boundary.resample` | open, standing | #155 is closed and left it: `ColliderQueryTests` and `CourseBoundaryTests` still compare bit for bit |
| `DetMath` in `Geom2D.SegDist` | open | #323 is closed but did not give people placement its own copy: `Game/People/PeoplePlan.cs:86` still calls `Geom2D.SegDist`, as do `Boundary` and `LiftLine` |
| Hand-written JSON parser, `Dictionary<string, object>` | partly | #156 typed the pack files and the token claims; the settings, saves and the rest are #632 |
| Canvas emulation (`GreyCanvas`, `Canvas2D`, `MapRaster`) | partly | #169: `GreyCanvas` draws the tree atlas once in the Editor's kit bake, and the player loads the baked kit (`TreeKitAssetTests`); #170 and #171 are open |
| Scenes and objects built from code | open, standing | #157 is closed; its trigger (about 2 parallel agents) has not fired |
| The spike scenes and `Assets/Spike/` stay | done | #158 deleted them; the camera harness draws `TerrainLod` |
| Settings as a JSON object that keeps unknown fields | open | #156 is open |
| Near-tree tone | past TS (#713, #774): a tree takes the shade of what stands between it and the sun but not its own, which left a crown's far side near black (#169), and shaded needles take the snow's light | Not yet judged on Drew's GPU (section 6) |
| No lift riding in the production ride | done | #172; the seated rider #470 |
| Buildings show before the ground under them is real | done | #173 |
| No storm snow growth, a fixed tree snow load, no landmark toast | done | #173 |
| Terrain, trees, roads and bridges stream in their own updates | open, standing | No card; its trigger (trees popping near the rider in a far camera) has not been reported |
| Unity tests and builds only on Drew's PC | open, standing | D7; no Pro seat |
| The TS sin hash replaced by the integer `Hash.position01` | closed by #77 | Different variants by design; Drew has not asked for the TS ones |
| Tree lines planned from the runs not ported | closed by #79 (not planned) | Every current pack bakes its lines |
| Unity pinned to 6000.3.29f1 | open, standing | The pin has not moved |

This audit adds no row: it took no shortcut. The gaps it found are missing features with cards (section 9), not decisions.

## 9. Gaps and sign-off

The gaps, grouped onto nine cards under SnowboardAnywhere#906. The board and `docs/ts-backlog-split.md` (FEAT-516, which sorted TS cards that were planned, not built) were searched first; none covered them.

| Card | What |
| --- | --- |
| #378 FEAT-652 | Modes and rules the sim has but the game never calls: trial gates, T to the nearest trial, the out-of-bounds event, Outrun's boost (the chase sounds and music moved to #430 FEAT-677, the start landmark to #431 FEAT-678) |
| #379 FEAT-653 | Menu and accounts: a sign-in link, linking a second method, the Preview badge on the resort card, the menu still, menu ghost bodies, two README nits |
| #380 FEAT-654 | Ride keys with no handler: strap out and walk, piste lines, the restart hold, rebinding camera and map keys, a squat binding |
| #381 FEAT-655 | The replay viewer and rewind, the minimap, map landmarks, ride prompts, the press meter, horizon labels |
| #382 FEAT-656 | Controller extras (touchpad, PS button, gyro, swipes, the pad overlay) and settings saved but never applied |
| #383 FEAT-657 | Rider body: the flip, one-footed skating, skis and poles, outfit colours, the board set down in loose snow |
| #384 FEAT-658 | Snow and terrain: the day never reaches the snow you ride, new snow does not bury rock, generated stems are not solid |
| #385 FEAT-659 | Command-line options parsed and never read, `-pack` among them |
| #491 FEAT-700 | The rest of `-debug`: tuning sliders, replay take keys, map mogul strokes, menu shot form |
| #386 FEAT-660 | TS checks with no Unity port: the tree line rules, air time, snow at Vail spots, rider pose numbers, the rules behind the vector tests |

The refresh at f3d2fba7 filed two more: #428 (FEAT-675), tests for `App`'s `-pack` and build-watch-to-toast lines, whose rows stay open until a test drives them; and #429 (FEAT-676), load and tile timing (TS `loadperf`, `tileperf`), which #67 did not cover.

The three a player meets first: the Snow conditions, New snow and Time of day settings do not change the snow under the board (#384); B now straps out (#380), but the rider is not drawn on foot yet (#485); and the Outrun chase was silent (#430, now heard).

Not determined by this audit: whether `mazecheck`'s cases are covered by `LiftTowerTests`; whether sign-in works in a release zip (it needs `firebase.json` on the build machine); a real second PC over the LAN (untested) and the Mac build (untested, #261); where the rock textures and music tracks come from (`prep_textures.py`, `fetch-music.ps1`). No test was run for this page: each done row rests on the code path and the test existing, and on `main`'s checks being green.

The refresh at 47af70c8 (#677) found every row of the nine cards above done, and filed five cards for the TS checks and tools that are still partly ported, four of whose rows named a closed card (#470, #294, #169, #260) and thirteen none, so the compass (`tools/office/parity.mjs`) can count them.

**What stands between this page and sign-off**, at 47af70c8 (1 row, on an open card; #716's one, #734's five, #735's six, #733's four, #736's two and #732's one are done):

| Card | Rows | What |
| --- | --- | --- |
| #102 FEAT-479 | 1 | `treeperf`: the trees' own draw calls and triangles |

Then Drew's look at the side stacks in section 6, whose stills are still a92faf4b's.

**Sign-off.** Drew's merge of the PR that adds this page signed the table as an accurate picture of `main` at ce6506f8; the refresh PRs' merges sign it at f3d2fba7 and at 47af70c8. It does not sign parity: that needs sections 2 to 5 with no open or gap row, and Drew's look at the side stacks in section 6.
