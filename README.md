# SnowboardAnywhere

A snowboarding game set on real mountains, rebuilt at 1:1 from public data: lidar terrain, real trees, and the actual lifts, runs and buildings from OpenStreetMap. Ride Vail top to bottom, take the chairs back up, race your own ghost, or outrun the snow monster.

It started as a web game in TypeScript ([SnowboardAnywhere](https://github.com/drewkeriazes-personal/SnowboardAnywhere)), was ported to Unity, and has moved on from there.

## Play

1. Download the zip for Windows or an Apple Silicon Mac from the [downloads page](https://github.com/drewkeriazes/releases) (Unity version), unzip it and run `SnowboardAnywhere`. Step by step: [PLAY.md](PLAY.md).
2. The first start asks you to pick a resort (Vail, Breckenridge or Big Sky) to download. **Change resort** on the main menu gets more.
3. Pick a mode on the main menu's cards: **Free ride**, **Time trial** (race your best run's ghost) or **Outrun** (reach the base before the Abominable catches you).

Every feature, setting and key in detail: [docs/game-guide.md](docs/game-guide.md).

## Controls

| Keyboard | Controller (DualSense / Xbox) | Action |
| --- | --- | --- |
| A / D | left stick | steer; spin in the air (held while jump charges it winds up the full spin) |
| W / S | R2 + L2 (RT + LT) tuck; left stick up points downhill | tuck / brake; flip in the air, off a nollie / ollie; walk on foot (Classic and Arcade: R2 tuck, L2 brake) |
| 1 / 3 (hold) | L2 / R2 (LT / RT) | Realistic: swing the board left / right on snow; deeper = further across, and the last fifth of the pull is how hard you brake. Check, stop, slide; in the air, spin left / right; on a rail, turn all the way round, deeper = faster (Settings > Feature flags > L2 / R2 on snow: Swing + dig, Swing or Classic) |
| Space (hold, release) | ✕ (A) | jump; with W / S held an ollie / nollie, loaded on the press balance (let go of W / S, then W / S balance it; release near the centre for the full pop). A flat charge held past full fades away |
| Shift | □ (X) | squat, hard carve with steer, grab in the air and soak the landing, sprint on foot |
| Q / Z | R1 / L1 (RB / LB) | nose / tail press (W / S or the stick balance it); add L2 / R2 for a butter. In Realistic they flip: with jump held they load a front / back flip, held in the air it goes round (Classic and Arcade: pressed while jump is held, it cancels the jump into that press) |
| X (hold) | ○ (B) | skate; in Realistic pushing forward does it by itself. With 1 / 3 (L2 / R2) held too, Realistic: spin the board on the snow, stick back (S) to stay on your edge |
| E | △ (Y) | ride a lift, skip to the top; strap in or out away from lifts |
| B | L3 | strap in or out, anywhere |
| C | D-pad up | change camera |
| G (hold) | R3 | look behind |
| Alt or right mouse button | right stick | look around |
| ` | | free fly camera |
| M | D-pad right | map; drop in anywhere (V: 3D mountain view; P or R1 / L1: go to a terrain park) |
| P | D-pad left | piste lines |
| N | D-pad down | next song |
| T | | nearest time trial (when on in Settings) |
| F | L3 | boost (Outrun) |
| K / Backspace (hold) | Create (Select) | replay viewer / rewind |
| R (hold) | | restart |
| Esc | Options (Start) | pause and settings |

Every action can be rebound in Settings > Controls. Menus take the arrows or the D-pad, Enter or ✕ to pick and Esc or ○ to go back. A new game has a quiet HUD: height, snow, run name and keys fade while they have no news (Settings > Map and world > HUD). What's new, on the main and pause menus, lists what every release brought and takes you to the things you can try. Gear, in the corner, opens the gear room: change your outfit, board and goggles on your rider, pick any colour on a wheel and keep outfits of your own. In Realistic the park, all mountain, freestyle and powder boards each ride their own way, and a card beside each says how.

## Time trial

Race the clock and your best run's ghost, in one of two modes (Settings > Gameplay > Time trial mode). **Speed**, the default, is the plain mountain: the ghost's trail is looks only. In **Challenge** the trail changes your ride, by Ghost style:

| Ghost style | In Challenge |
| --- | --- |
| Ice | a fast, slippery path between snow banks you can ride like a luge run |
| Heavenly | a gold line that pushes you along |
| Fire | a path burned to bare ground that slows you |
| Shadow | no ability: looks only |

Each style keeps its own Challenge bests, so they never replace a Speed best.

## Resorts and music

Resort packs are built and published by [MapPacker-SnowboardAnywhere](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere). The game downloads them into your user folder (`%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\packs` on Windows). From the command line:

```
gh release download synth/v5 -R drewkeriazes-personal/MapPacker-SnowboardAnywhere -p synth.zip   # then unzip into packs/synth
```

The music stations are a separate download the main menu offers once. To play your own tracks, put them in the `music` folder beside `packs` ([game guide > Music](docs/game-guide.md#music)).

## Develop

1. Open `unity/` in the Unity 6000.3.29f1 Editor and press Play, or build a player with `Build.Windows`: [docs/dev/setup.md](docs/dev/setup.md).
2. Start with [docs/HANDOFF.md](docs/HANDOFF.md) (what to read, picking up a card), then [docs/developer-guide.md](docs/developer-guide.md) (one page per area).
3. Open work is on the [project board](https://github.com/users/drewkeriazes/projects/2) ([how it works](docs/BOARD.md)). Plans, research and data notes: [docs/README.md](docs/README.md).
