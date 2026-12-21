# SnowboardAnywhere

> **Unity port in progress (EPIC-19).** This repo is the C# / Unity 6.3 port of SnowboardAnywhere. The playable game is still the TS version at https://github.com/drewkeriazes-personal/SnowboardAnywhere; the text below describes that game until the port reaches parity. Plan: `docs/unity-port-plan.md`.
>
> In the Unity build so far, `Main.unity` opens on the main menu over Vail's back bowls with the attract ghosts riding through (riders in their takes' outfits, on boards or skis). Enter / Space or a click on RIDE starts the mode on the cards: Free ride drops you at the resort's start, which the menu names (Vail's is just above the Legendary Back Bowls arch) (A / D steer, W tuck, S brake, Space jump, hold R restart (a ring fills for 0.6 s, so a brushed key does not end the run), Esc or Options / Start pauses), Time trial just above the start gate of the course nearest the resort's start (the clock starts as you ride through the start gate's line, with a big GO; where courses share a start, see-through lanes fork to a gate per course and the panel says which way is which; the start and finish gates stand, courses finishing near each other share one finish sign, walls mark the course's 50 m off-course limit, light columns mark the finish and the next checkpoint, and your best run rides alongside as a ghost in the style picked in Settings > Gameplay > Time trial > Ghost style, each leaving a trail that fans out as a cone off its board: Ice (the default) glazes an icy path and throws snow spray; Heavenly stands in a pillar of light with sparkles and a gold trail that fades over 8 s; Fire burns with flames, embers and a flickering light on the snow, its path burning for a second behind it; Shadow trails a pool of darkness, a bank of dark smoke and a dark trail that fades over 8 s (a saved Smoke loads as Shadow). With Settings > Gameplay > Time trial > Ghost abilities on (off by default) the paths change your ride for the run: Ice's path is fast with little grip between 0.5 m snow banks that build behind the ghost, solid snow you ride like a luge run (they turn your board along the run and never launch it; come in hard and you ride over and drop off the far side), Heavenly's gold line pushes you along, and Fire burns its path down to bare soil, rock and grass that lasts the run, slows you and scrapes like rock. Off, the trails are looks only: Fire's burned path lies on unmelted snow, and your bests race the plain mountain, with a marker over its head (pinned to the screen's edge when it is out of view) giving its gap along the course and its speed, the time trial panel's live time gap (green ahead, red behind, the arrow showing whether it is closing or opening), and a whoosh and a flash when one of you passes the other; starting or restarting a course that has a ghost clears your old tracks, so you both start on clean snow, while Free ride keeps them), and Outrun at the resort's start with the Abominable on your tail (normal, reach the base): caught, it eats you. F (L3 on a pad) boosts in Outrun once the adrenaline bar has filled. With Settings > Gameplay > Time trials on, the gates stand in every mode and T takes you to the nearest course start. B (L3 on a pad) straps out when you are nearly stopped and back in standing still, anywhere, and E does too away from the lifts; on foot W / A / S / D walk, Shift sprints and Space climbs, leaving bootprints; the rider unstraps and carries the board at the side (up on the shoulder sprinting, low with a hand on the snow scrambling) or the skis on the shoulder with the poles. P (D-pad left) shows the piste lines. Duck under the orange boundary rope and, about one time in 30, the yeti wakes behind you. The minimap in the bottom right corner shows 900 m round you, north up: the nearest lift names, the lift you can board (a gold ring), a time trial's route and finish flag with the ghost's dot, and in Outrun the monsters and the base, those past the rim pinned to it. The HUD shows speed, height, slope and what the snow is doing ("Powder 12 in · floating"), the run so far, toasts for tricks and presses, the time trial panel with its splits and an arrow to the finish, Outrun's distance and score with its end card, and the run card when a run ends (10 s, or click it). Skier pairs and sitting snowboarders stand on the runs, the same people in the same places as in the browser game; ride into one and you crash. With Settings > Map and world > Other riders on (off by default), skiers and snowboarders ride the runs around you, few on the blacks and crowds on the greens at the base; they give way to you, and touching one brushes you past without a crash. B or the resort card switches Snowboard / Skis (skis and poles on the rider). Settings, Controls and Credits in the menu's corner open the settings screen, and Esc opens the pause menu (Resume, Restart, Mode with a time trial course, nearest start first with how far away each is, or Outrun's options, Settings, the quick toggles, Quit to main menu pressed twice); the keys and the controller move through both as in the browser game below. Every setting the browser game has is there and is saved (in the save folder, under the same `settings` JSON), and Gameplay > Saves > Import reads a browser save export (the Windows file dialog, or a path typed in the row). So far these apply in the Unity version: Gameplay's feel, stance, Ride, invert steer, Rider's model (Original, the built-in rider and the default, with a v1 look tick that draws it as the first modelled snowboarder, or Model v3, the modelled snowboarder; they switch live, and the ghost and the people take it too), outfit colours, pieces (Head: helmet, beanie, hood or bare; Hands: gloves or mitts) and fit (Top: shell, puffy, hoodie or tall tee; Bottom: baggy by default, shell or slim; One-piece puts the pants in the jacket's colour), each row listing only what the picked model can wear (the modelled riders: a helmet, and a beanie and mitts on v3, in one fit), Time trials and Outrun options, the keys and controller buttons (every row of Settings > Controls but pause and the free fly movement keys, which are fixed as in the browser game; the squat-only slot squats without grabbing), the stick and trigger dead zones, the input display, Units, Field of view, UI scale, and Graphics' Shadows, Detail (the shadow map), Cascaded shadows, Resolution and Frame cap; the rest are kept for when their part of the game is ported, and the detail panel says so.
>
> Change resort (the last card) opens the resort list, as in the TS game: the resorts on this PC first (Ride; "needs rebuild" for a pack built here in an older format; "Update (size)" when a newer release of one you downloaded is out), then every published resort you don't have, with "Download (size)". A download shows its progress on its row (pick the row again to cancel) and, when it is unpacked, the game reloads into that resort. Find a resort filters the list by name, and the star beside a row makes that resort a favorite: favorites list first and stay starred (they are saved with your other saves, so a TS save export brings its favorites). Downloaded packs go in your user folder (`%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\packs` on Windows, `~/Library/Application Support/SnowboardAnywhere/SnowboardAnywhere/packs` on a Mac), never in the game's folder; `SBA_PACKS` adds a folder of packs for development. A pack you built yourself that is older than the published one gets a toast on the right at start: Replace downloads the published one, Keep mine leaves yours.
>
> Maintainers: signed in as a maintainer, with the Build it service running on this PC (`dotnet run --project dotnet/SnowboardAnywhere.BuildIt`; setup in [developer guide > Build it](docs/dev/app.md#build-it-the-companion-service-and-the-build-watch-feat-458-u-75)), typing three or more letters in Find a resort also lists ski areas from OpenSkiData that are not packed yet, each with **Build it**, which starts the build in MapPacker's GitHub Actions. The row then follows the build (Queued, Checking data hosts, Building, Publishing, then Published, No change or Failed) with a link to its run or publish PR, also on a rebuilt resort's Ride or Download row; when it is published the game downloads the pack and a toast says it is ready, with Ride. Everyone else gets the name filter only. Environment variables: `SBA_BUILDIT_URL` (the game: where the service is, default `http://127.0.0.1:5246`), and for the service `SBA_BUILDIT_PORT`, `SBA_MAPPACKER`, `SBA_PYTHON` and `SBA_FIREBASE_ADMIN_KEY`.
>
> **Riding (FEAT-478):** RIDE plays in the full resort: the production terrain with its moguls and tree wells, the forest (snow shakes off the trees you brush), the sky and its weather, the lifts and their lift lines, the buildings, roads and bridges (you can ride the bridge decks), SLOW signs, landmarks and the boundary rope, the board's spray and tracks, the rider's body, the ride sounds and the music. The cameras are the browser game's: C (or D-pad up) cycles chase, close, far, cinematic, first person, helmet cam and free fly; ` toggles free fly (the rider waits while the camera flies: W / S / A / D or the arrows, Q / E down / up, Shift fast); G (or R3) looks behind; Alt, the right mouse button or the right stick look around; a click in first person or free fly locks the mouse to look. First person looks through the goggle lens set in Settings; the helmet cam is untinted. Both turn over with you through a front or back flip. Settings > Camera (the start camera, Field of view, See-through trees), the lens, Weather, Time of day, Month, Snow conditions, New snow, Trees, Forest, Snow dents, Roads on snow, Lift lines, markers and Music apply. Each lift's name sign floats over its loading point, seen through the mountain from up to 1.5 km, and the one you can board pulses (Settings > Lift markers). E (Triangle / Y) rides a lift from inside its gold ring or its lift line, as in the browser game: the prompt names the lift, two or more lifts in reach open a list to pick from, E again skips to the top and holding W runs the lift at 5x. On a chair you sit in your own chair, facing up the line with your board hanging from your front foot; in a gondola you sit on the back bench with your board in the rack. Opening the map (M) does not stop a lift: the ride carries on behind it. While riding, the top right corner lists the keys for what you are doing (riding, in the air, by a lift, on a lift, in an Outrun chase; the controller's buttons after you use one), a nose or tail press (Q / Z) shows the balance meter over your head (low in the middle of the view in first person), and the names of peaks and towns stand on the horizon where nothing hides them (Settings > Peak names; hidden in a storm). K (Create on a pad, or the pause menu's Replay) opens the replay viewer on the last 30 s you rode: Space plays and pauses, the arrows scrub and change the speed (0.25x to 2x), C picks the follow, trackside or free camera, H hides the HUD, - / = zoom, , / . move the sun, P saves a shot of the view without the HUD to the `shots` folder in your user folder, and K or Esc closes it. Holding Backspace rewinds along the ride; let go and you carry on from the last moment you were on the snow (not mid-air or crashed). Either stops a time trial run, and a replayed pass shakes the trees without taking their snow. Not yet: the storm piling up new snow as you ride.
>
> The map works as described under Controls below: M (or D-pad right) while riding, or "or drop in from the map" on the menu, opens the map: from the menu it opens in the 3D mountain view, and M while riding reopens the view you last left it in (the 2D map the first time). On the 2D map, click, or Cross under the crosshair, to drop in; scroll, + / - or R2 / L2 zoom; drag or the left stick pans; Home or 0 resets), and V, △ or the gold 3D MOUNTAIN VIEW button in the top corner (2D MAP to go back; it shows the pad's △ / Y once you use a pad) switches to the mountain view with Vail's drop zones (drag, right drag, WASD, arrows, Q / E, scroll, Tab / Shift Tab, Enter, Home; on a pad both sticks, R2 / L2, L1 / R1, Cross, △). Esc, M or ○ closes it, also mid flight. A drop-in is where the next Free ride or Outrun starts (the menu says "Continues at your map drop-in", with "reset to resort start" beside it); a drop at a yellow flag rides that course. The mountain view shows the piste lines. Paused mid time trial, the full map shows the ghost's dot too. Landmarks (Vail's Back Bowls gateway) show as gold diamonds with their names, on the full map and the minimap. Not in the Unity build yet: touch.
>
> First run: with no resort on this PC the game opens on "No resorts yet", the same resort list over a plain background (Vail's row is picked first). Pick one to download it; when it is in, the game opens the menu over it. With no internet it says it could not reach the resort list, with Retry. A resort picked earlier that is no longer on disk opens the same screen as "Resort not found". Later starts open the last resort you rode.
>
> **Music in the Unity port (U-77):** the four stations' tracks (Ska-punk, Melodic house, Metal and Lofi hip-hop, about 166 MB) are a download of their own, so game updates stay small: the main menu offers it once (**Download music**), and Settings > Audio > Music download does the same at any time. Until then each station plays the built-in jukebox. Once installed they are credited in Settings > Credits and in the download's `CREDITS.md`. To install a downloaded music zip instead, set `SBA_MUSIC_BUNDLE` to its path before starting the game, then press Download music. To play your own music instead, put tracks in your music folder: `%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\music` on Windows, `~/Library/Application Support/SnowboardAnywhere/SnowboardAnywhere/music` on a Mac, or any folder named by the `SBA_MUSIC` environment variable. When that folder has music it plays instead of the stations' download; empty or missing, the download plays (or the jukebox, before it is installed). Use a `playlist.json` in the shipped layout, or make one subfolder per playlist (`ska`, `house`, `metal`, `hiphop` or a station's name fill that station; any other name is a playlist of its own). Formats: `.ogg`, `.wav`, `.mp3`, `.aif` / `.aiff`. A station with no files plays the built-in jukebox. **N** (or D-pad down) skips to the next song while riding, on the map or in a replay (on the menus D-pad down only moves), and each song shows its name for 4 s. The playlist, Music source, Music volume and Mute come from Settings (so does the Effects volume; behind the pause menu the effects stop and the music plays quieter) (Lofi hip-hop at half volume by default). No Spotify.

A browser snowboarding game set on real mountains, rebuilt at 1:1 from public data: lidar terrain,
real trees, and the actual lifts, runs and buildings from OpenStreetMap. Ride Vail top to bottom,
take the chairs back up, race your own ghost, or outrun the snow monster.
Here and there on the runs a pair of skiers stands chatting (sometimes right in the middle) or a snowboarder
sits taking in the view: ride round them, since hitting one crashes you like a tree.

Built with Three.js, TypeScript and Vite. Resorts so far: Vail, Breckenridge and Big Sky (Change resort on the main menu).
Modes: free ride, time trials and Outrun, picked on the main menu's cards or in Esc > Mode (time trial gates can also stay on all the time: Settings > Gameplay).
Around the runs: a few yellow SLOW signs stand at the side of green and blue runs where they merge into another run or come into the base area (never on blacks, never up high).
An orange rope on posts marks the resort's outer edge. You can duck it, but now and then (about 1 in 30
times) something notices.

## Play

**Just want to ride the Unity build?** Follow [PLAY.md](PLAY.md): on Windows or an Apple Silicon Mac, download the zip from the [downloads page](https://github.com/drewkeriazes/releases) (Unity version), unzip it and double-click `SnowboardAnywhere.exe` (or `SnowboardAnywhere` on a Mac); nothing to install. Neither is code-signed yet, so Windows asks once (More info > Run anyway) and so does a Mac (`xattr` or Open Anyway, in PLAY.md). Resorts are not in the zip: the first start asks you to pick one to download, and **Change resort** on the main menu gets more (they are kept in your user folder, so an update keeps them). Offline, put a pack in a `packs` folder beside the game (`packs/vail/meta.json`), or start it with `-packs <folder>`. The browser game's own guide is [PLAY.md in the TS repo](https://github.com/drewkeriazes-personal/SnowboardAnywhere/blob/main/PLAY.md).
A release is one run of Actions > Release > Run workflow with the new version: it builds on Drew's PC, checks the zips, publishes them and copies them to [drewkeriazes/releases](https://github.com/drewkeriazes/releases) ([developer guide > Releases](docs/dev/releases.md#releases)).

From the source (the developer version): open `unity/` in the Unity 6000.3.29f1 Editor and press Play, or build a player
with `Build.Windows` ([developer guide > Setup](docs/dev/setup.md)). With no pack yet, the game opens a "No resorts yet"
screen with the resort list: pick one to download it (below).

**The Unity port** takes the URL parameters below as command-line options with the same names: `SnowboardAnywhere.exe -pack vail -spot china-bowl-north-rim/southwest -weather cirrus -time 16 -debug moguls` (every option: [developer guide > Command-line options](docs/dev/command-line.md#command-line-options-and-the-dev-console-feat-463-u-80)). F1 opens the dev console, which sets the live ones mid-game (`weather storm`, `time 16`, `help`). `-cam eye` holds the menu's camera at `-x -y -h -pitch -fov -eye` with TS's eye camera keys (click then mouse to look, W A S D walk, Q / E height, [ ] zoom, Shift faster, the right stick looks); P saves the shot, and with `-debug` Shift+P saves the view as the resort's menu shot ([command-line options](docs/dev/command-line.md#command-line-options-and-the-dev-console-feat-463-u-80)).

Signing in is optional and changes nothing about riding: the game starts as a guest and plays everything. Sign in (in the corner of the main menu) opens the account panel: Sign in with GitHub, or an email and password (Make an account sends a link to verify the address first; Forgot your password? under the form emails a link to set a new one). Signed in, the corner's Account link opens the same panel, where you can add the other method to your account and sign out. Sign-in works on this PC, through the launcher or `npm run dev`, not from another computer, and only at `http://localhost:5173` (another port is refused until it is added to the browser key's website list; see [developer guide > Accounts](docs/dev/ts-game.md#accounts-feat-273)).

In the Unity build the same accounts sign in from the main menu's corner (Sign in, or Account once signed in), which opens the account panel over the cards; `-accounts` opens it once the menu is up. GitHub signs in by a code you type at github.com/login/device (the panel opens it and copies the code), or with an email and password. Signed in, the panel adds the other method to your account (Add GitHub, or Add email and password, which sends a link to verify the address) and signs out. The build stays signed in between runs until Sign out. Setup: [developer guide > Accounts over the Firebase Auth REST API](docs/dev/app.md#accounts-over-the-firebase-auth-rest-api-feat-461-u-78).

### Getting a resort

Resort packs are not in this repo. Published ones (Vail, Breckenridge, Big Sky) are release downloads in
[MapPacker-SnowboardAnywhere](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere):

```
gh release download synth/v5 -R drewkeriazes-personal/MapPacker-SnowboardAnywhere -p synth.zip   # then unzip into packs/synth
gh release list -R drewkeriazes-personal/MapPacker-SnowboardAnywhere                              # what is published
```

Or open **Change resort** on the main menu: a published resort you don't have shows "Download (size)";
pick it and the game downloads it and loads it. The same list shows on the "No resorts yet" screen
when `packs/` is empty, and under the error when `?pack=` names a pack that isn't there. Where the
server can't download (a plain static host, or offline) the list is empty and the screen says to run
`npm run get vail`. A resort you downloaded shows "Update (size)" when a newer
release is out, also when yours is an older format than the game reads. An older-format pack with no current
release, or one you built or copied in yourself, shows "needs rebuild". `npm run get` won't replace a pack you built yourself; `node tools/get_pack.mjs <slug> --force` does (it
deletes the old one; in PowerShell, `npm run get <slug> -- --force` loses the `--force`). The star at the end of a row makes that resort a favorite: favorites list first, under
Favorites, and stay starred after a reload (in this browser). With the keyboard or a controller, press right
on a row to reach its star and Enter or A to star or unstar it. The **Find a resort** box at the top of the list filters it by name. Signed in as a
maintainer on `npm run dev`, typing three or more letters also lists ski areas from OpenSkiData that are not
packed yet, each with its region, runs and lifts and a **Build it** button that starts the build in MapPacker's
GitHub Actions (see [developer guide > Accounts](docs/dev/ts-game.md#accounts-feat-273)
for the setup). Ski areas the search found but can't build yet (no runs or lifts mapped, or no OpenStreetMap or
Skimap.org id) are counted on a line under the matches. The row then follows the build while it runs, also with the panel closed or the game reopened:
Queued, Checking data hosts, Building (resolve, fetch, build, report, publish), Publishing, then Published, No change
or Failed, with a link to the run or its publish PR on GitHub; a rebuilt resort shows the same on its Ride or Download row. When the build is published, the game downloads the pack on its own and a toast on the right says
"<Resort> is ready" with **Ride** and a close button, over the menu or while you ride (it never pauses the ride or
takes the keys or the controller; click it with the mouse). Ride reloads the page into that resort at its start, as
Change resort does; the resort is a Ride row in the picker from then on. A pack in another format says "needs a newer
game" or "needs rebuild" instead, with no Ride, and a build with no change or a failed one gets a toast too (the
failed one links its run). A new release of the resort you are riding is not swapped in under you: its toast offers
**Download and ride**. If you have that resort built on this PC or copied in from MapPacker, the toast asks instead:
**Replace** deletes yours and installs the published pack, **Keep mine** leaves it. A preview pack (it did not pass the resort quality gate) carries a Preview badge on the toast,
its picker row and the menu's resort card. Each build is announced once, also across reloads. Anything already built or published shows Ride or Download there instead. A guest, or the game
served by `npm run host` or the launcher, gets the filter only. To ride a pack you built in MapPacker before it is published, copy it in:

```
npm run get -- --from ../../MapPacker-SnowboardAnywhere/packs/vail   # copies that build into packs/vail
```

Run it again after a rebuild there. `node tools/get_pack.mjs vail --force` swaps the copy back for the published
pack. How packs are built: "How a resort gets built" below.

### Play on another computer

The Unity build has no host server (FEAT-468, U-94, replaces the TS game's `npm run host`): the other computer runs its own copy of the game and reads the packs from a shared folder on the PC that has them.

On the PC with the packs, share the `packs` folder read-only once (an admin PowerShell; `packs` is the share name):

```
New-SmbShare -Name packs -Path C:\Users\Drew\Projects\SA_Unity\packs -ReadAccess Everyone
```

On the other computer, start the game with that share as its pack folder:

- **Windows:** `SnowboardAnywhere.exe -packs \\<PC name>\packs` (a shortcut with that target works too).
- **Mac:** Finder > Go > Connect to Server, `smb://<PC name>/packs`, then `SnowboardAnywhere.app/Contents/MacOS/SnowboardAnywhere -packs /Volumes/packs`.

- The packs stream over the network as you ride, so wired or good wifi helps the first ride of an area; everything else (rendering, settings, saves, best times) is on the other computer.
- The PC's network must be set to **Private** (Windows does not share files on a Public network), and both computers on the main network, not a guest one.
- `-packs` takes any folder, so a pack folder on a NAS or a USB drive works the same way.
- Tested on Nov 30 through `\\localhost\C$` on the PC itself (every Unity test, including the play mode rides on Vail, passed with the packs read over the share); a real second PC is not tested yet.

## Controls

| Key | Action |
| --- | --- |
| A / D (or arrows) | steer; spin in the air, as far as the jump wound one up |
| W / S (or arrows) | tuck / brake (front flip / backflip in the air: you tuck for 0.2 s first, so held on from a nollie / ollie the flip starts at the top of the jump); walk on foot |
| Space (hold, release) | jump (hold W / S while charging for a nollie / ollie, A / D to wind up a spin: the shoulders coil the other way, and with no wind-up the steer spins nothing in the air); climb on foot |
| Shift | squat on the snow (hold while steering: hard carve), grab in the air, sprint on foot |
| Q / Z | nose / tail press (hold); W / S balance it |
| X | skate on the flat (hold): the rider unclips the back foot and pushes with it, and clips back in on letting go (or at about 20 km/h, or on a slope over 20 degrees). One-footed the steer is weak and jump, tuck, brake, squat and presses are off |
| E | ride a lift (anywhere inside the gold ring round the base, about 28 m, or in its lift line; with two or more lifts in reach it opens a list to pick one: up / down, then E or Enter); skip to the top while riding (in a gondola you sit on the bench with your board in the rack outside the door, and strap back in when you step out at the top); strap in or out when stopped away from lifts |
| B | strap in or out, anywhere (by a lift too: it never boards) |
| G (hold) | look behind, in every camera |
| Alt (hold) or right mouse button | look around |
| C | change camera (chase, close, far, cinematic, first person, helmet cam, free) |
| M | map; click to drop in anywhere. V (or the 3D MOUNTAIN VIEW button) switches it to the 3D mountain view and back |
| P | piste lines |
| T | go to the nearest time trial (when on in Settings) |
| N | next song |
| R (hold) | restart |
| K / Backspace (hold) | replay viewer / rewind, let go to carry on from there |
| F | boost (Outrun) |
| ` | free fly |
| Esc | pause and settings |

Every action has two slots in Settings > Controls (click a slot, press a key or the right mouse button; Delete clears it).
The replay viewer lists its own keys on screen.

The mountain view is the map in 3D: the menu's map opens straight into it, and while riding M opens it when you last
left the map in 3D; V, △ (Y) or the 3D MOUNTAIN VIEW button in the map's top corner tilts the 2D map into a 3D view of the whole resort over the real terrain, with the lifts, runs, peaks, mountain lodges and you
(the red dot) marked. Drag to turn round it, right drag or WASD to move, scroll or Q / E to zoom, arrows to turn and
tilt, Home to go back to the whole resort. The dots are drop zones, made from the resort's own data: every lift top
(blue), the named peaks (gold), the top of every named run (purple) and the time trial starts (yellow flags; a drop
there rides that course). Zoom in to see the ones packed close together; hover one (or Tab through them) to see what
it holds. Click one and the camera flies down to it, waits there until the snow and the trees are in, then you land on
the snow facing downhill and ride on. So the top of Blue Sky Basin on Vail is M (or V for the mountain view), then a click on the Skyline
Express Lift dot (it holds Earl's Express top and Battle Mountain too). Esc or M closes the map, also mid flight.

Menus work with the keyboard, a gamepad, the mouse or touch: arrows or the D-pad move, Enter / Space or Cross / A select, Esc or Circle / B go back
(Esc or Circle / B resumes from pause), B on the keyboard or Square / X on the pad switches Snowboard / Skis on the main menu.
The hint bar at the bottom of each menu shows the keys or buttons for whichever you used last.
The main menu's Controls button opens your current bindings.

The main menu sits over the live resort: on Vail, the ridge behind the Legendary Back Bowls gateway, with the
title naming the place and the resort's numbers. RIDE starts the mode picked on the cards along the bottom: Free
ride, Time trial (pick a course: you start just above its start gate) or Outrun (its options), and "or drop in from
the map" picks a spot first. The resort card switches Snowboard / Skis; Change resort lists the built resorts, your starred favorites first.
Settings, Controls and Credits sit in the top corner. The menu shows at once over a still of the view while the
resort loads behind it (a slim bar in the corner), then fades into the live view once it has settled; RIDE pressed
early waits for the load. The menu shows its view in that view's own weather and time of day (on Vail, a bluebird
February morning, like the photo the gateway was built from), whatever you picked: yours apply when you ride, or
straight away if you change one in the menu's Settings. Quit to main menu comes back here without reloading. Sound starts with your first click or key press (browsers don't count a controller).

Esc pauses: the left column names where you are and shows this run's time, distance, vertical and top speed, then
Resume, Restart, Map, Mode, Replay and Settings, and quick toggles for the camera, weather, time of day and music
(left / right change them at once). Weather opens (Enter, A, a click, or right past its last sky) to Snow, New snow
and Valley fog nested under it, the same settings as Settings > Conditions; closed, it lists them under its name.
B / Esc closes the group. Mode picks Free ride, a time trial course (you start just above its gate, the
gates stay on for the session) or Outrun with its options. Quit to main menu sits in the hint bar and takes two presses.

Settings opens full screen: categories on the left (Gameplay, Controls, Camera, Graphics, Conditions, Map and world, Audio,
Rider, Accessibility, Credits), the settings in the middle, and what the focused one does on the right.

| Settings key (pad) | Action |
| --- | --- |
| Q / E (L1 / R1) | previous / next category |
| left / right | change the focused setting |
| Enter / Space (Cross / A) | toggle it, or step to the next choice |
| R (Square / X), twice | reset the category (Reset all is under the categories) |
| V (Triangle / Y), hold | peek at the game (from the pause menu) |
| Esc (Circle / B) | clear the search, then close (with graphics changes waiting, it asks Apply or Discard first) |

Type in the search box to find a setting in any category. Graphics has presets (Low, Medium (the default), High, and Ultra:
High plus cascaded shadows at full resolution; the detailed trees reach 800 m on High, 400 m on Medium and 200 m on Low, simple cones beyond) over its advanced options, and a Frame cap (30, 60 or Uncapped);
the game draws the settings you pick and never lowers them on its own. The preset and the advanced options
(Detail, Shadows, Cascaded shadows, Trees, Forest, Resolution, Snow dents) wait, marked Pending, until you press
**Apply** at the bottom of Graphics: a short loading screen covers the rebuild, so trying an option never stutters
the menu. Leaving Settings with changes waiting asks Apply or Discard. Everything else, the Frame cap included,
applies at once. Graphics > Loading > Cache resort files (on by default) keeps the resort's files in the browser, so
a reload only checks they are current instead of downloading them again (a new version of the resort still loads
fresh); off downloads every file each load, from the next load. Keep built resort data (on by default, with Clear)
keeps what a load builds, so reloading a resort from the same start reaches the menu's live view in a few seconds. Gameplay has Feel presets (Arcade,
Realistic) and Jump height: Realistic (the default; a full charge clears about knee height, a tap is a small hop) or
Arcade (big air, about 2.5 m on a full charge). Kickers, lips and rollers launch you from your speed either way. Time trial best times and ghosts are kept for each Jump height, so Realistic and Arcade runs never race each other; changing it mid-run cancels the run. It also sets what a rock does: on Realistic a rock never launches you: with enough speed and a line that is not too steep you ride up and over it, scraping, otherwise it stops you like a tree; on Arcade a rock is a kicker that sends you from your speed. On Arcade a baked glade line also helps you ride it: a gentle pull along the line while you head down it, and a speed check before a turn too tight for your speed. Steering out of the line is never fought. Realistic rides the line as it is, and Arcade's assisted bests are kept apart from unassisted ones. Accessibility has UI scale and Reduce motion (camera shake, first person shake and speed
lines off together). Camera shake, speed lines, Widen view with speed and first person shake start off, and the goggle frame barely shows (the lens tint stays); turn them on under Camera. Camera has See-through trees (on by default): in the third-person cameras, a tree that hides you or
your line ahead turns see-through (trees off to the side stay solid); a tree you are about to hit stays solid. Opened from the pause menu, changes show at once behind the screen, with the frame rate in the corner.

### Controllers

A PS5 DualSense, an Xbox pad or any controller the browser maps the standard way plays the whole game,
menus included. The hints, prompts and settings show the buttons of the controller in use (PlayStation
shapes on a DualSense or DualShock); press a key and they switch back to the keyboard.

In the Unity build on Windows the game talks to a DualSense directly, over USB or Bluetooth: rumble on its own motors,
the lightbar, the adaptive triggers, the gyro and the touchpad (Unity alone gives only rumble and the lightbar, and only
over USB). Pair it in Windows Settings > Bluetooth or plug it in; the game
finds it within a couple of seconds. Other programs that drive the controller (Steam Input, DSX, DS4Windows) can fight over the lightbar and rumble, so close them
if it misbehaves. `SnowboardAnywhere.exe -dualsenseTest` opens a test panel: each motor, lightbar colours, each trigger
effect, and a live gyro, accelerometer, touch and button readout. On macOS these extras are not built yet (FEAT-486).

| DualSense (Xbox) | Action |
| --- | --- |
| left stick | steer; up / down tuck and brake, and balance a press |
| R2 / L2 (RT / LT) | tuck / brake (analog, past the trigger dead zone) |
| ✕ (A) hold, release | jump (with the stick up / down: nollie / ollie; left / right: wind up a spin) |
| □ (X) | squat (with steer: hard carve), grab in the air, sprint on foot |
| ○ (B) | skate on the flat (hold): unclip the back foot and push, release to clip back in |
| △ (Y) | interact: ride a lift (with two or more in reach, pick one with the D-pad, then ✕ or △), skip, strap in or out away from lifts |
| R1 / L1 (RB / LB) | nose / tail press |
| right stick, R3 | look around, look behind |
| L3 | strap in or out, anywhere; boost while Outrun runs |
| D-pad up / left / down | camera / piste lines / next song |
| D-pad right or touchpad click | map: left stick moves the crosshair, R2 / L2 zoom, ✕ drops in, △ 3D mountain view, ○ closes. In 3D: left stick moves, right stick turns and tilts, R2 / L2 zoom, L1 / R1 step through the drop zones, ✕ drops in at the one picked out, △ back to the 2D map |
| Create (Select) | replay viewer |
| Options (Start) or PS | pause |

In menus the D-pad or left stick moves, ✕ picks, ○ goes back (resumes from the pause menu), L1 / R1 switch
the settings categories, and left / right change a setting. Settings > Controls > Controller has
vibration on / off and its strength, the stick and trigger dead zones, the look speed, invert look Y, and two
slots per action to rebind the buttons (click a slot or press ✕ on it, then press the button).

**Input display:** Settings > Controls > Input display (off by default) shows your input low in the middle of
the view while riding: both sticks (the dashed ring is the stick dead zone), how far each trigger is pressed
(the tick is the trigger dead zone), the buttons, and the steer the rider gets with the actions held. The
steer is analog on the stick (how far you push is how hard the edge goes in) and all or nothing on A / D, and
the display shows the difference. With no controller it shows the keys: steer and W / S as the left stick.

Rumble: crashes, landings (harder the harder you land), time trial checkpoints, and the Outrun
monster's footsteps as it closes in; under that, a light background rumble while riding over bumps,
chop and rock at speed off the groomers (none on groomed snow, softer at a crawl). Holding a nose or tail press hums, then beats faster and harder as the
balance needle nears either end: a heavy rumble when it is about to catch the loaded end (ease off), a
light buzz when the board is about to drop flat (lean in more).

**DualSense extras** (Chrome or Edge, USB or Bluetooth): Settings > Controls > DualSense extras > Connect,
clicked with the mouse, opens the browser's device picker; pick the controller. After that it reconnects
by itself. Chrome on Windows gives a DualSense no rumble on its own, so its rumble comes through the
extras: the main and pause menus show a "Turn on DualSense rumble and lightbar" button while one is
plugged in without them (Settings > Controls > Test vibration says which way rumble goes). It adds the lightbar (the goggle lens colour, pulsing red as the Outrun monster closes in,
flashing green on a time trial best), adaptive triggers (L2 pushes back harder the more the edge digs in
a brake, R2 clicks near the top; off by default), gyro look (tilt the controller to look around; off by
default, with a speed slider) and touchpad swipes to change the camera.

If a controller is not seen, press a button with the game in front (browsers hide controllers until
then), and over the home network use `npm run host -- --https` (see above). `?debug=pad` shows what each
connected controller reports.

Holding a nose or tail press is a balancing act. A small meter shows above the rider with a needle
that drifts toward the nose or the tail, faster the longer you hold, the faster you go and the
bumpier the snow. Keep it in the green with W / S (or the left stick up / down, which is analog).
Off the loaded end (the cross) the board catches and you fall over that end, or stall when slow; off
the other end (the bar) the board drops flat. There is no time limit: a long press only needs quicker,
finer corrections. Let go any time to end it cleanly. Hold the press key through a trick to land
straight into the press ("Backside 360 to nose press"). A toast gives the press time and distance,
with your best for the resort. Settings > Gameplay > Press balance: Easy, Normal, Hard or Off (the Feel presets set it too).

Hold Shift while you steer for a hard carve: the rider drops low, drives the edge in to 80 degrees
and lays over toward the snow with the inside hand dragging, for the tightest turn the board allows
(about 3 to 4 m at 22 mph on a groomer, against about 5 m steering normally). Commit first: roll onto the
edge, then press. Pressed from flat at speed, or on ice, the edge lags behind the turn you are asking
for, so the tail skids out wide and scrubs speed, and badly overdone (pressed from straight at about 45 mph
on a groomer or in tracked-out chop, less on ice) it washes out and you go down on your hip (toeside) or your
butt (heelside). Only in deep powder does the board plane instead, a deep surfy turn. Every hard carve slows you, a skidded one more. Steering without Shift is unchanged.

You can ride switch (the other foot forward, the tail leading). Land a 180, or slide back down the
hill tail first, and you carry on switch until you turn round again with another 180 or by stopping
and sliding off the other way. The HUD shows SWITCH while you do, and spins are named on landing
("Backside 180", "Switch frontside 360"). Pick your normal stance in Settings > Gameplay > Stance:
Regular (left foot forward) or Goofy (right foot forward).

The snow changes how the board rides (FEAT-053). Groomers are fast and grippy. Off the groomers,
north-facing bowls, high ground, the trees and anything under a storm hold powder: the board slows
and floats, turns come round wider, and the nose sinks and digs in when you are slow. In powder the
board sits down in the snow, tail low and nose up, the deeper the snow and the slower you go the
deeper, and the nose floats up out of it as you pick up speed.
A tail press (Z) lifts the nose out and keeps your speed, and is easier to hold; a nose press (Q)
buries the nose, slows you and pulls you over it. Open off-piste
gets tracked out into chop as the day goes on and rattles the board. In the trees beside the black and
gladed runs, riders have worn narrow lines down like bobsled runs, with the snow they scraped off piled up
on the outside of the bends: side hits to bank into or pop off. High exposed ridges are
wind-scoured ice, and spring mornings leave the groomers icy: the edge holds less and skids sooner.
Low sunny faces turn to slush in the afternoon, heavy and slow. Settings > Conditions (Snow conditions:
Fresh, Mid-season or Spring; New snow; Weather; Time of day) all change it. The HUD says
what the snow under you is and what it is doing to you, in plain words: `Powder 14 in · floating`,
`Powder 16 in · bogging down, nose sinking`, `Moguls 4 ft · Ice · edges skittering`, `Chop · bumpy`,
`Slush · heavy and slow`, `Groomed · in the trees`. Depth and mogul size are in inches and feet, or cm
and metres with Settings > Map and world > Units on metric. On foot it shows the snow and how deep the boots sink.

The snow near you moves. Carving in powder cuts a deep, board-wide trench (a groomer keeps its
shallow groove), the snow around your tracks and footprints sags, and a hockey stop piles a ridge of
pushed snow. Hard turns throw spray: light wisps on a groomer, clouds that hang and drift in powder, a
burst when you land. Brush a snow-loaded spruce or fir and the snow drops off its boughs in a puff
(more after a storm, on a snow ghost the most, none in spring), and the boughs you hit are green
until the snow builds back over a few minutes; a tree you just shook has less to drop. Slam into the
trunk and the whole tree shakes off every bit of its snow. Settings > Graphics > Snow dents turns the sag off (the Low preset turns it off
too).
In deep snow the spruce and fir sit in tree wells: the snow dips round the trunk, up to a metre
deep in midwinter, where the low boughs kept it off. Ride close and the board drops in. There are
none on the groomers, and they are shallow in spring.

Crash at speed and you keep it: the body tumbles and slides on down the hill, a long way on a steep
pitch, sooner to a stop on a gentle one or on the flat, further on ice and less in powder or slush. A
trunk or a rock still stops you, and off a cliff band you fall. You get up once the slide has slowed
to a walk (or after about 6 s at most). The Assisted and Off fall line settings shorten the slide.

In first person you look through goggle lenses (Settings > Camera > Goggle lens). In flat light
(a storm, overcast, deep shade) the snow's bumps, rollers and dips are hard to see; a warm lens (Rose,
Orange, Yellow) cuts the blue and brings their shape back, Yellow most of all in a storm. The mirrored
lenses (Green, Blue, Purple) darken the view for sunny days, Clear is for night, and Auto picks one for
the weather and the time of day. Lens strength scales the effect. Your rider wears the same lens, the
outfit presets each come with one, and the helmet cam stays untinted.

While you ride, the HUD shows the run you're on, top speed, vertical and distance. After a real
descent (60 m or more of vertical, ended by boarding a lift, stopping for 4 s or restarting) a run
card shows time, top speed, distance, vertical, longest air, biggest drop, max g, the named runs
ridden, your line on a little map and today's totals. Personal bests are kept per named run. Click
the card to dismiss it; it hides itself after 10 s.

## How a resort gets built

Not in this repo. A Python pipeline in
[MapPacker-SnowboardAnywhere](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere) downloads
public data for a resort (USGS 1 m lidar, NAIP imagery, LANDFIRE vegetation, OpenStreetMap), turns it
into a "pack" of height tiles, masks, trees and features, and publishes it; the game downloads the pack
and streams it. One command there takes a resort's name to a published pack (`add_resort.cmd "<name>"`);
its README has the rest. The pack layout both repos follow is MapPacker's
[`docs/pack-format.md`](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere/blob/main/docs/pack-format.md).

## More

- [docs/developer-guide.md](docs/developer-guide.md): the index of the per-area pages in `docs/dev/` (setup, C# conventions, each system, tests, CI, releases, the TS game reference)
- [docs/HANDOFF.md](docs/HANDOFF.md): start here when picking up the port: what to read, picking up a card, where the port stands
- [Project board](https://github.com/users/drewkeriazes/projects/2): open work, one issue per card ([how it works](docs/BOARD.md))
- [docs/README.md](docs/README.md): index of plans, research and data notes
