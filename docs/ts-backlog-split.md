# TS backlog split (FEAT-516)

Every card open in the TS game repo on Nov 30, 2026 (150, epics included), sorted so the Unity port gets the planned work without losing any of it and without copying cards that would carry nothing new. The rules for new cards are in `BOARD.md` > TS cards and Unity cards. Research documents are sorted in [`research/README.md`](research/README.md).

**How to read it.** `#n` is a TS issue (drewkeriazes-personal/SnowboardAnywhere), `Unity#n` an issue here. Outcomes:

| Outcome | Count | What happens |
| --- | --- | --- |
| **Port** | 84 | A new Unity card with its own id, written for C# and Unity, under the Unity twin of the card's area epic. The TS card stays open, unedited, with the label `ported: unity` and a comment linking the Unity card |
| **Both-engine bug** | 3 | The same, as a Unity BUG card. The C# line that has the bug is in the reason |
| **Already split** | 5 | A Unity card exists. Link both ways where a link is missing, label `ported: unity`. No new card |
| **TS only** | 23 | Stays in the TS repo with the label `ts-only` and a comment giving the reason |
| **MapPacker** | 7 | Pipeline or spot data. Moves to MapPacker-SnowboardAnywhere if Drew agrees; no Unity card |
| **Propose close** | 10 | Done, superseded or obsolete. Drew closes it, or changes the outcome |
| **Twin epic** / **Stays** | 18 | Area epics get a Unity twin (below); the port epics and EPIC-15 stay as they are |

Drew approves by editing the Outcome column in this PR. A Port card's proposed Unity title is a draft; the card body follows the template in the PR description (Story, Unity approach, Notes, Done when), and keeps every constant, source and done-when from the TS card. TS implementation notes stay on the TS card, which the Unity card links.

## Unity twin epics

One per TS area epic that has a Port card, made when its first card is filed, ids in this order from EPIC-20. Each links its TS epic both ways.

| TS epic | Unity twin |
| --- | --- |
| EPIC-01 Forest and trees (#441) | EPIC-20 Forest and trees (Unity) |
| EPIC-02 Snow, rock and moguls (#442) | EPIC-21 Snow, rock and moguls (Unity) |
| EPIC-03 Sky, light and weather (#443) | EPIC-22 Sky, light and weather (Unity) |
| EPIC-04 Lifts (#444) | EPIC-23 Lifts (Unity) |
| EPIC-05 Riding, tricks and controls (#445) | EPIC-24 Riding, tricks and controls (Unity) |
| EPIC-06 Terrain park (#446) | EPIC-25 Terrain park (Unity) |
| EPIC-07 Resort data and new resorts (#447) | EPIC-26 Resort data and landmarks (Unity) |
| EPIC-08 Menu, ghosts and exploration (#448) | EPIC-27 Menu, ghosts and exploration (Unity) |
| EPIC-09 Game modes and multiplayer (#449) | EPIC-28 Game modes and multiplayer (Unity) |
| EPIC-10 Visual compare and render checks (#450) | EPIC-29 Visual compare and render checks (Unity) |
| EPIC-11 Engineering, performance and tooling (#451) | EPIC-30 Engineering, performance and tooling (Unity) |
| EPIC-12 Board types (#464) | EPIC-31 Board types with stats that change the ride (Unity) |
| EPIC-13 RPG-style rider stats (#465) | EPIC-32 RPG-style rider stats (Unity) |
| EPIC-14 Dressing room (#466) | EPIC-33 Dressing room (Unity) |
| EPIC-18 Backcountry and touring (#879) | EPIC-34 Backcountry and touring (Unity) |

No twin: EPIC-15 (#516, pipeline and hosting: its cards are MapPacker or TS only). EPIC-19 (#882) and its continuation (#906) are the port's own epics and stay. A card with no TS epic, or filed under EPIC-19 only because the port turned it up, gets the twin epic that fits; those are marked *(epic proposed)*.

## EPIC-01 Forest and trees

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #837 FEAT-372 | Port | Forest reverb on the rider's own sounds is audio design; no Unity card | The rider's own sounds in the forest: a short dark reverb tail in the Audio Mixer, hushed on powder, bright on ice | forest-sound.md |
| #836 FEAT-371 | Port | Gust-driven bough creak is audio design | The odd creak in the trees on a windy day: synthesized bough creak in the C# DSP, timed by gusts and stand | forest-sound.md |
| #835 FEAT-370 | Port | Wind clock, ear wind and bough sough are new; Unity#60 ports only today's sounds | Wind you can hear: an always-running wind clock, open-air ear wind and the bough sough in the trees | forest-sound.md |
| #831 FEAT-369 | Port | Snow bombs are visible; Unity#37 ports only today's snow and brush drop | Trees near the rider let go of their snow in gusts (snow bombs): unload, spray puff and thump | canopy-snow.md |
| #828 FEAT-367 | Port | Canopy interception in snow depth is sim design | Less snow under closed stands: canopy interception in the snowpack depth, shrub burial and tree wells | canopy-snow.md |
| #825 FEAT-363 | Port | Tree snow load decaying through the day; Unity#173 ports today's fixed load | Trees shed the storm's snow through the day (wind, cold, warm sun): load decay in the tree snow state and shaders | canopy-snow.md |
| #823 FEAT-360 | Port | Sun and refreeze skipping dense canopy is snow-conditions design | Snow under the trees stays soft: sun and spring refreeze skip dense canopy | canopy-snow.md |
| #821 BUG-174 | Both-engine bug | Same edge in C#: `Trees/TreeStream.cs:20,65` (StemReach 2500 + StemHyst 250), only growth smoothstepped in `TreeKit.hlsl:60`, one `FOREST_DRAWN_FAR` at `Terrain.shader:83` | The stems' 2.5 km edge: double cover in the hysteresis band, hard stem cutoff, one FOREST_DRAWN_FAR for the pack | far-forest-canopy.md |
| #820 FEAT-359 | TS only | Splits TS `world/Vegetation.ts` and `trees/clumps.ts`; a TS refactor | | |
| #815 FEAT-356 | Propose close | Research done (PR #838 closed); its build cards #835 to #837 carry it, and `forest-sound.md` is now in this repo | | forest-sound.md |
| #814 FEAT-355 | Propose close | Research done (PR #822 closed); build cards #825, #831; `canopy-snow.md` now in this repo | | canopy-snow.md |
| #813 FEAT-354 | Propose close | Research done (PR #822 closed); build cards #823, #828 | | canopy-snow.md |
| #581 FEAT-254 | Port | Leafless stands look grey-brown from afar; Unity uses one conifer tone (`Terrain.shader:292`) | Bare hardwood forest from afar: lighter, grey-brown far forest in the terrain shader where stands are leafless | far-forest-canopy.md |
| #878 BUG-182 *(epic proposed)* | Both-engine bug | FEAT-381 pile shaping is ported as is (`sim/Runtime/Terrain/TreeLines.cs:196-231`), so Vail's 45 degree face is in C# too; the fix may be only the check's limit | Tree-line side-hit piles make a 45 degree wall on Vail: pile shaping or the 40 degree limit | |
| #776 FEAT-336 *(epic proposed)* | Port | Small trees buried as the season deepens is general; parked until data has short trees | Snow depth buries small trees, so glades open up through the season | canopy-snow.md |

## EPIC-02 Snow, rock and moguls

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #758 BUG-152 | Both-engine bug | The rock-speck candidate is ported as is (`Audio/Dsp/RideAudio.cs:192-200`, no minimum patch size); never reproduced, so it may stay parked | Stray tick on snow every few seconds: small rock specks fire the ride audio's rock ticks | |
| #186 FEAT-108 | Port | Snowed-over rock riding and sounding like snow is sim, audio and track design | Snowed-over rock rides, tracks and sounds like snow | |
| #106 FEAT-069 | Port | Snow depth by season burying rock is a look both engines show | Winter snow buries most rock: snow depth by season over rock cover, crest-only specks, buried rocks (China Bowl vs the real photo) | compare-findings-roadmap.md |
| #755 FEAT-329 *(epic proposed)* | Port | Unity has the same round rock dome (`Collider.rockDome`, `Ground.cs`) | Ride rocks on their drawn shape, not a round dome: a per-rock heightfield in the collider | |

## EPIC-03 Sky, light and weather

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #639 FEAT-290 | Port | Research card; mountain shadows on far terrain at low sun is a look either engine needs | Research: mountain shadows on far terrain and forest from a baked horizon map, for depth at low sun | far-terrain.md |
| #417 BUG-074 | Propose close | No longer reproduces on TS main; the last comment suggests closing | | |
| #414 FEAT-178 | Port | A physical sun-to-sky ratio is engine neutral; URP tone mapping needs the same check | Midday snow brighter than the sky above the horizon: one physical ratio, measured in linear before URP tone mapping | |
| #93 FEAT-060 | Port | Unity#47 has weather presets but no wind | Wind and blowing snow: a resort wind field, headwind and gusts on the rider, spindrift off ridges, wind audio | feature-opportunities.md |
| #89 FEAT-057 | Port | Unity#46 places the sun from the date and time but has no running clock | Living time of day: a running clock moving sun, sky, shadows and fog, with golden hour, night and pause-menu time controls | lifts-weather-and-sun.md |
| #142 FEAT-080 *(epic proposed)* | Port | Nothing in the port does it yet | Sun shafts through cloud gaps and trees: URP screen-space light shafts masked by depth and cloud cover, off on Low | lifts-weather-and-sun.md |

## EPIC-04 Lifts

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #318 FEAT-145 | Port | Ropes are solid walls in both engines | Squat to duck under lift-line ropes: a duckable rope band in the collider, head height, rope lift and swish | |
| #316 FEAT-144 | Propose close | FEAT-323 built it in TS and Unity has it (`Lifts/LiftNetwork.cs:34,202`, board range in `GameOptions`). Check step 4 ("Load here" on the snow) first | | |
| #112 DATA-009 | Port | Terminals sized and turned from OSM footprints is a visible fix; the footprint matching needs its own MapPacker card | Lift terminals from their real OSM footprints: size, orientation and dark roof, no double-drawn station | compare-findings-roadmap.md |

## EPIC-05 Riding, tricks and controls

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #710 FEAT-316 | Port | `RagdollBody.cs` is the same body; Unity#52 only matched TS | Crash ragdoll polish: slide and tumble motion, joint limits, limb collisions and the get-up blend | |
| #504 FEAT-220 | Port | Controller design and physics for either engine | Dual-stick body control: right stick leans the body and presses the edge, a mismatch slams | dual-stick-body.md |
| #455 FEAT-189 | Port | Trick scoring is game design | Trick score, lines and a trick book: score ledger, line multiplier, HUD line and pause-menu trick list | trick-system-roadmap.md |
| #454 FEAT-188 | Port | Landing mechanic and feedback | Landing absorb and feedback: soak the impact with the legs, judge the rotation left, say why you fell | trick-system-roadmap.md |
| #453 FEAT-187 | Port | Spin physics in the sim | Spins with wind-up and momentum: carve into the lip, pre-wind, keep spinning after letting go, open up to land | trick-system-roadmap.md |
| #452 FEAT-186 | Port | Sim, rig IK and naming | Grab tricks in the air: Indy, Mute, Melon, Method, Nose, Tail, with tweaks and names | trick-system-roadmap.md |
| #338 FEAT-151 | Port | A riding mechanic in the sim | Flat-base slide press: pivot, spin and butter, slingshot on release, catch an edge if done wrong | trick-system-roadmap.md |
| #294 FEAT-136 | Port | Unity has no mouse-look toggle; pointer lock is the TS detail | Mouse look while riding (toggle): orbit the camera on the rider with auto-recenter | |
| #96 FEAT-063 | TS only | Phone browser play; touch is out of scope for the desktop build (`unity-port-plan.md` > Port scope). Port if a mobile build is ever planned | | feature-opportunities.md |
| #790 FEAT-341 *(epic proposed)* | Port | Unity reads triggers as held past a dead zone (`RideControls.cs:43`) and eases the brake by time | Analog triggers: brake and tuck depth from R2 / L2 travel | |

## EPIC-06 Terrain park

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #457 FEAT-191 | Port | Player-placed park features | Session features: drop a kicker, box or rail anywhere on the mountain, saved per resort | trick-system-roadmap.md |
| #198 FEAT-115 | Port | Pipe content and riding | Superpipe and mini pipes: a U-shaped ground overlay the rider follows, lip airs back into the pipe | |
| #197 FEAT-114 | Port | Rails and the grind state; the comment adds rail magnetism and spin carry | Terrain park rails and boxes with grinding: models, grind state, sounds, rail magnetism | trick-system-roadmap.md |
| #196 FEAT-113 | Port | Park jumps as a terrain edit layer | Terrain park jumps: kickers, tables, knuckles and landings as a terrain edit layer | takeoff-physics.md |

## EPIC-07 Resort data and new resorts

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #618 FEAT-282 | Port | Unity draws no water either (`features.water` only reaches the map raster) | Lakes and bodies of water: water surface shader from pack polygons, Fresnel sky blend, shoreline stop | |
| #610 FEAT-276 | Port | Landmark content; `Props/Landmarks.cs` has no Big Sky entry | Lone Peak Tram summit sign: a Big Sky landmark board at 11,166 ft | |
| #563 BUG-091 | Propose close | Measured: the pack matches the real relief; the comment suggests closing | | |
| #436 FEAT-185 | Port | Landmark content; no Breckenridge entry | Imperial Express SuperChair elevation sign at the top of Imperial (Breckenridge landmark) | |
| #434 FEAT-184 | Port | Pack treeline done; a thinning treeline and far forest that follows tree snow are open (fixed tone at `Terrain.shader:292`) | Treeline that thins out instead of a painted band, and distant forest that follows the snow on the trees (Breckenridge) | vegetation-and-landcover.md |
| #138 DATA-014 | MapPacker | Fetching grooming reports is raw-data work | | |
| #16 DATA-003 | MapPacker | Re-fetching NAIP in 2 km chunks is a pipeline fetch | | |

## EPIC-08 Menu, ghosts and exploration

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #677 FEAT-310 | Port | Layout design for the UI Toolkit settings screen | Settings menu cleanup: regroup into tabs (Ride, World, Graphics, Audio, Controls, Account), a less crowded layout | |
| #676 FEAT-309 | Port | Unity has only the people toggle | Nature mode: one setting that hides everything man-made (people, signs, rope, lifts, buildings) | |
| #675 FEAT-308 | Port | Riders on the runs are gameplay content | Ghost riders on the mountain: rare on blacks, common on blues, crowded at base greens | |
| #669 DATA-028 | Port | Unity's music player reads the same station folders, so tracks are shared content | More jazzy lofi hip-hop tracks for the Lofi hip-hop station | |
| #668 DATA-027 | Port | Same shared music folder | Make the Metal station all metal: drop the EDM and orchestral tracks, add real metal | |
| #640 FEAT-291 | Port | Real GPS runs as ghosts, compared with the sim | Ghost rider from my Slopes app runs, compared against the sim rider | shredfinder-ghost-and-gps.md |
| #617 FEAT-280 | TS only | Avoids a browser reload; Unity already swaps resorts in process (`App.cs` SwitchResort) | | |
| #424 FEAT-182 | TS only | three.js draw calls; a Unity perf card if the menu ghosts ever cost too much | | feature-opportunities.md |
| #419 FEAT-179 | Port | Unity plays copies of the TS takes (`UI/Attract.cs:33`), so new takes are shared content | Ghost takes for the Vail menu that ride into and out of the frame (re-record 4 of 5, copy into StreamingAssets) | |
| #88 FEAT-056 | Port | Exploration goals from resort data | Explore the resort: goals and data-made challenges with a pause-menu list and map markers | trick-system-roadmap.md |
| #865 FEAT-383 *(epic proposed)* | Port | Menu backdrop design | Mountain view as the main-menu backdrop: orbit over the 3D mountain view with drop zones | |

## EPIC-09 Game modes and multiplayer

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #498 FEAT-218 | Port | C# has the same weak boost (`Ride.cs:67` drag x0.55, `Outrun.cs:77` BOOST_TIME 4) | Outrun refine: a boost that actually pushes, boost pads on the mountain, and an escapable yeti | outrun-mode.md |
| #458 FEAT-192 | Port | A game mode | Judged park runs: slopestyle and big air scored through the real parks | trick-system-roadmap.md |
| #308 FEAT-142 | TS only | Spotify Web Playback SDK is browser only and private; Spotify doesn't carry over (port plan) | | |
| #307 FEAT-141 | Port | A music-source setting and mix; no Spotify API | Your own music mode: a music source setting, an Open Spotify link, the game mix trimmed for outside music | |
| #292 FEAT-135 | Port | `TrialGates.UpdateGates` keeps the 10 nearest clusters during a run, as TS does | Hide all other time trial gates and map flags while a run is in progress | |
| #82 FEAT-050 | Port | File ghost sharing; Unity saves are already JSON files | Shareable line challenges and ghost files: export, import and race a friend's ghost | trick-system-roadmap.md |
| #19 M6 | Propose close | Old milestone; timed runs are done, the rest is #82 and #37 | | |
| #789 FEAT-340 *(epic proposed)* | Port | `TimeTrial.cs:99` keys bests by jump mode only | Difficulty profile recorded with time trial bests and ghosts | |
| #278 FEAT-131 *(epic proposed)* | Port | Game design; filed under EPIC-19 by mistake | Outrun versus: a player controls the yeti (needs multiplayer) | outrun-mode.md |
| #37 FEAT-021 *(epic proposed)* | Port | Player feature; Unity talks to Firebase over REST (Unity#62); filed under EPIC-19 by mistake | Multiplayer free ride: see other riders on the mountain (rooms per resort, positions over Firebase, name tags on the map) | feature-opportunities.md |

## EPIC-10 Visual compare and render checks

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #881 FEAT-397 | Port | A feel check against Drew's real GoPro run, either engine | GoPro vs game side by side: the helmet camera replays a GoPro track at the same line, speed and lens | shredfinder-ghost-and-gps.md |
| #661 FEAT-300 | Port | Fixed reference views and the cover check apply to Unity's tree work; Unity#66 replaces `compare.mjs` | A standard forest check: compare sliders at Drew's two Vail views, Low and High, with and without new snow, crown cover against the lidar | far-forest-canopy.md |
| #140 DATA-016 | MapPacker | Compare spots now live in MapPacker's `resorts/<pack>/compare/` | | compare-findings-roadmap.md |
| #127 DATA-012 | Propose close | Re-shoots TS stills from before BUG-025; the notes moved to MapPacker (#904), and Unity#66 and Unity#70 re-shoot every spot | | |
| #116 FEAT-072 | Propose close | Umbrella card; every roadmap item has its own card and the plan is in the research doc | | compare-findings-roadmap.md |

## EPIC-11 Engineering, performance and tooling

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #723 BUG-145 | TS only | Browser fill rate on a MacBook Air; the Unity Mac build has its own budgets (Unity#67, Unity#68) | | perf-pass-2026-11.md |
| #716 FEAT-321 | Port | The Unity Mac app hits the same Gatekeeper prompt; Unity#68 ships unsigned | Sign and notarize the macOS app (Apple Developer ID, $99/yr) so riders open it with one click | |
| #715 FEAT-320 | TS only | Picks which browser opens the web game | | |
| #590 FEAT-263 | Port | Self-update matters in either engine; Unity#68 and Unity#71 cover only manual releases | Game updates itself from the latest release on Windows and Mac, without re-approval, never touching packs | |
| #530 FEAT-228 | TS only | A three.js WebGPU spike; Unity already culls trees on the GPU (D5) | | |
| #456 FEAT-190 | Port | The Unity replay has no input log; the driver reads input once per frame | Record inputs on every 1/120 s step with the replay, and re-simulate a run step for step | trick-system-roadmap.md |
| #393 FEAT-170 | Port | C# still steps Outrun and the monsters per frame (`Modes.cs:136,145`) | Lifts, Outrun and the monsters step on the sim's fixed 1/120 s clock, with render interpolation | |
| #368 FEAT-161 | TS only | A TS client ECS refactor; Unity's architecture is Unity#157 and Unity#180 | | |
| #97 FEAT-064 | TS only | Web Workers for browser stalls; Unity streams off the main thread | | |
| #94 FEAT-061 | Already split | Unity#26 replays the golden traces in NUnit; real-run reference rides need #456's input log | Unity#26 | trick-system-roadmap.md |
| #872 FEAT-391 | Already split | Game half G1 to G21 stays on the TS backburner, pipeline half is MapPacker#260, Unity side is FEAT-513 | Unity#180 | |
| #871 FEAT-390 | Already split | Its C# rules are carried by FEAT-513 | Unity#180 | |
| #867 FEAT-384 | TS only | Dedupes the TS `innerHTML` escape helper; Unity uses UI Toolkit | | |
| #874 FEAT-393 | TS only | `npm run get` per TS worktree; Unity reads one packs folder (`SBA_PACKS`) | | |
| #873 FEAT-392 | TS only | The TS launcher; Unity already keeps packs per user under `persistentDataPath` | | |

## EPIC-12, 13 and 14: boards, rider stats, dressing room

All Port: each design is in its research doc and none is built in either engine. The Unity card scales the C# sim's feel constants and dresses the Unity rider rig; the TS file names on the TS cards are the TS side.

| TS card | Outcome | Unity card | Research |
| --- | --- | --- | --- |
| #467 FEAT-195 | Port | Board stats drive the ride feel (default board unchanged) | board-types.md |
| #468 FEAT-196 | Port | Board catalog: 7 real boards with checked specs and a board picker | board-types.md |
| #469 FEAT-197 | Port | The board looks like the board: length, width, nose and tail on the rider rig | board-types.md |
| #470 FEAT-198 | Port | Stance setup: stance width, binding angles and setback with presets | board-types.md |
| #471 FEAT-199 | Port | Wax: glide from wax versus snow temperature | board-types.md |
| #472 FEAT-200 | Port | Alpine hardboot board: steep binding angles, hardboot poses and eurocarves | board-types.md |
| #473 FEAT-201 | Port | Splitboard: split, skin uphill and ride back down | board-types.md |
| #474 FEAT-202 | Port | Ski types on the same system: carving, all-mountain, powder and park skis | board-types.md |
| #462 FEAT-194 | Port | Rider stats v1: score 8 stats from riding quality, run card line and pause menu | rpg-rider-stats.md |
| #475 FEAT-203 | Port | Riding quality events: turn end, landing and run quality as rider events | rpg-rider-stats.md |
| #476 FEAT-204 | Port | Rider page: stat bars, today's change and the season graph | rpg-rider-stats.md |
| #477 FEAT-205 | Port | Rider profiles: several riders on one PC, a save folder each, with their own stats, gear and bests | rpg-rider-stats.md |
| #478 FEAT-206 | Port | Coach tips: your lowest stat suggests a real run and a drill on this mountain | rpg-rider-stats.md |
| #479 FEAT-207 | Port | Real-rider stats from ShredFinder: seed Speed and Air from your GoPro runs | shredfinder-ghost-and-gps.md |
| #480 FEAT-208 | Port | Arcade only: rider stats nudge the physics (+/-15 %) | rpg-rider-stats.md |
| #481 FEAT-209 | Port | Outfit pieces: head and hands (helmet, beanie, hood, bare; gloves, mitts) | dressing-room.md |
| #482 FEAT-210 | Port | Outfit fit: puffy, hoodie, tall tee, baggy and slim, one-piece on the rider rig | dressing-room.md |
| #483 FEAT-211 | Port | Outfit kits and the Aero stat (a small, realistic drag change) | dressing-room.md |
| #484 FEAT-212 | Port | Gear screen: rider on a turntable with board, outfit, stance, wax and lens in one place | dressing-room.md |
| #485 FEAT-213 | Port | Snow sticks to the rider: caked after crashes, dark wet jeans, frosted gear (URP rider material) | dressing-room.md |
| #486 FEAT-214 | Port | Cold and warmth: temperature on the mountain, stiff when underdressed, goggles fog | dressing-room.md |
| #487 FEAT-215 | Port | Your gear in replays, menu ghosts and multiplayer | dressing-room.md |
| #690 FEAT-312 | Port | Custom outfit colors with a color wheel in the gear screen | dressing-room.md |
| #143 FEAT-081 *(epic proposed)* | Port | Downloaded rigged rider body on the existing bone names, keeping leg IK, outfit colours and poles | dressing-room.md |

## EPIC-15 Name a resort, get a pack

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #577 FEAT-253 | MapPacker | d16 height tiles are pack building; if adopted, the Unity reader needs a decoder, tracked by Unity#142 | | indexed-pack-archive.md |
| #576 FEAT-252 | TS only | HTTP Range reads exist only for a hosted web page; the native app reads packs from disk | | indexed-pack-archive.md |
| #538 FEAT-230 | MapPacker | Splitting boot and rest zips is publish work, parked as a small gain; the Unity picker (Unity#58) would need partial packs | | steep-reference.md |

## EPIC-18 Backcountry and touring

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #880 FEAT-395 | Port | A player map layer; Unity#54 and Unity#171 port today's map only | Slope angle shading on the map: bands from the height tiles in the map shader, a toggle and a legend | |

## EPIC-19 (#882, #906): TS-side port cards

| TS card | Outcome | Reason | Unity card | Research |
| --- | --- | --- | --- | --- |
| #905 FEAT-490 | Already split | The TS half of the reads.json format range | Unity#142 (FEAT-491) | |
| #893 BUG-187 | Already split | Unity samples the ghost on the fixed step (`TimeTrial.cs` SAMPLE_STEPS 12); TS still drops the remainder | Unity#27 (fixed there) | |
| #904 FEAT-489 | TS only | TS compare tools moving to MapPacker's folder; Unity already shoots from there | | |
| #896 FEAT-472 | TS only | Plan story T-04, the TS repo's future | | |
| #892 BUG-186 | TS only | A TS repo setting; the Unity repo already deletes merged branches | | |
| #903 BUG-195 | TS only | The bug is in the TS trace recorder (`trace_record.mjs:71`); Unity only reads the traces | | |
| #902 BUG-190 | TS only | C# mogul shading has the corrected frame (`Moguls.hlsl:170`); see the drift bump question below | | |
| #900 BUG-189 | TS only | The TS still tool; Unity#66 replaces it | | |
| #156 BUG-040 | TS only | GPU checks of closed TS cards on the TS build; Unity re-checks in its stills and Unity#70. Close it if T-04 archives TS | | |
| #909 BUG-200 | TS only | Unity already keeps the crosshair on the map (`UI/Map/ResortMap.cs:198-200`) | | |
| #746 BUG-148 | TS only | Flips in the TS `snowcheck.mjs`; when Unity#70 ports snowcheck, start the carve test at the spot | | |
| #137 DATA-013 | MapPacker | Missing catwalk lines in `features.json` | | |
| #123 FEAT-076 | MapPacker | A Python harness over pack trees and spot targets, which live in MapPacker | | compare-findings-roadmap.md |
| #155 DATA-017 | Propose close | History was rewritten on Nov 6; only GitHub Support can drop `refs/pull/1`, which normal clones don't fetch | | |

## Epics

| TS card | Outcome |
| --- | --- |
| #441, #442, #443, #444, #445, #446, #447, #448, #449, #450, #451, #464, #465, #466, #879 | Twin epic (table above). The TS epic stays open with its TS cards |
| #516 EPIC-15 | Stays: pipeline and hosting, no Unity cards |
| #882 EPIC-19, #906 EPIC-19 part 2 | Stay: the port's own epics |

## For Drew to decide

- **Shared content** (#419 attract takes, #668 and #669 music): Unity reads copies of the TS files. Where are they recorded from now on, and how do the copies stay in sync?
- **Native-build extras** (#716 notarizing, #590 self-update): Port, because Unity#68 ships unsigned and by hand. Keep or drop.
- **#758** stray tick: a Unity bug card, or leave it parked until it reproduces?
- **#790, #789** are Ready in TS (split from PR #791). Will TS build them first, or only Unity?
- **#96** touch play: TS only unless a mobile Unity build is planned.
- **#316**: close only once its step 4 ("Load here" patch) is confirmed covered.
- **#112** also needs a MapPacker card for the footprint matching.
- **#902** drift bump: Unity's `Terrain.shader:310` builds the drift bump's tangent frame as `cross(ngW, t)`, which may keep the north-south flip the TS card describes (hidden because it's noise). Unchecked; a one-line Unity bug card if it is real.
- **#723**: add "30 fps on Low on a MacBook Air" to the Unity Mac budgets (Unity#67)?
- **Proposed closes**: #815, #814, #813, #417, #316, #563, #19, #127, #116, #155 (and #156 if T-04 archives TS).
