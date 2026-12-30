---
name: sound-toolbox
description: The proper names of proven game sound techniques (snow under the board, landings, wind, space, the mix, music), each with what Snowboard Anywhere does today, whether it fits and why, its cost and a source, plus the steps, Drew's corrections and the budgets. Load it when a card adds or changes anything you hear, before the plan is written.
---

# Sound toolbox

**Notices first:** what the sound tells the rider.
**Always asks:** what should be quiet?

Name the two or three rows that matter in `Decisions:` and say why. Do not use them all. A sound earns its place by telling the rider something: what snow this is, how fast, whether the edge is holding, how hard that was. Done right is seamless; mistakes are heard. Look, feel and particles belong to `gamedev-toolbox` (its Juice row covers how sound, shake and spray share one hit).

Paths: `A/` is `unity/Assets/Game/Audio/`, on `main` at 9dcbe5f8 (Dec 23). How it all works is in `docs/dev/audio.md`; the forest's reasons are in `docs/research/forest-sound.md`. **Nobody can hear the game from the cloud.** Nothing here says how it sounds. "Measured" means numbers taken from code or saved WAV files.

## 1. Start from what sounds wrong

| What you hear | Usually means | Look up |
| --- | --- | --- |
| It repeats; you notice a pattern on a long run | A short loop is read the same way each time | Loop break-up |
| "Sounds very generated" | Steady filtered noise with nothing small and uneven in it | Loop break-up; Recorded grains |
| Every landing sounds the same | One recipe, small changes only | Variation; Transient, body, tail |
| A big landing or crash feels weak | No sharp front, or the sounds around it are as loud | Transient, body, tail; Ducking |
| Powder and ice feel alike | The layer changes but the hit does not, or music hides it | Layers by parameter; Loudness |
| You fall without hearing it coming | The game knows the edge is going and the sound does not | Edge cue |
| Everything is loud, so nothing is | No quiet to compare with | Silence in the air; Loudness |
| A bird, a whistle or a ring that should not be there | A narrow band of noise that swells or glides | Filtered noise |
| Clicks or ticks | A gain or filter jumps, or a loop's ends do not meet | Layers by parameter (the easing) |
| Harsh crackle when a lot happens | The sum passes full level | Limiter and headroom |
| It vanishes on a phone or laptop | It lives below what the speaker plays | Small-speaker check |
| It sticks to your head, not to the thing | No place in the world | Placed sound |
| Sound stops and stays gone | A bad number (NaN) got into the filters | `docs/dev/audio.md` > Ride sounds (`Faults`); #786 |

## 2. The steps that worked

Used on the rock scrape (#505, PR #509: the one sound Drew asked to change, then approved by ear) or the forest sound (PRs #765, #767).

| # | Step | Used in | How to check it |
| --- | --- | --- | --- |
| 1 | Write down his words about what is wrong, then find the cause in code | #505: "repetitive" was a 2 s loop at a fixed pitch | The cause explains every word he used |
| 2 | Say what the sound tells the rider, and what goes quiet for it | proposed here (guess) | One sentence in the plan |
| 3 | Pick the source. **A new sound: a recording first.** It is Drew's call, and he prefers CC0 samples or his own recordings to synthesis (`docs/port-decisions.md:56`) | #767: two CC0 wind recordings, in a folder where his own can replace them | Credit in `tools/release/asset-credits.json` |
| 4 | Write the mix as a pure function: ride numbers in, levels out | `A/Dsp/ForestMix.cs:100` | A dotnet test on the numbers |
| 5 | Prove the fault by number, then prove it gone | #509: match with itself 2 s later was 1.000 before the fix | The test fails on the old code |
| 6 | Render WAVs, before and after, at the same level | `docs/compare/unity/audio/rock-*.wav` | Louder nearly always wins a comparison (guess), so match levels first |
| 7 | Offer two to four versions, not one | #509: four rock characters | Drew picks by ear |
| 8 | Listen on headphones and on a small speaker, music on and off | not done yet | Can you still name the snow? |
| 9 | Ride it, with an off switch | `-noforestsound` | Drew's ride. For the forest sound I found no note of one |

## 3. The terms

**Cost** is what a row adds in the game. A source marked (summary only) was read as a search summary, not opened.

### Snow under the board

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Layers by parameter (often "RTPC" and "blend container") | Several steady sounds play at once; speed, edge and snow type set how loud and bright each is | 11 noise layers (`A/Dsp/Synth.cs:22`). Groomed, powder, hard and crust follow the snow mix (`A/Dsp/RideAudio.cs:350-361`), carve follows edge and side (`:363-370`), skid (`:371-373`). Values are eased so they do not step (`:341`) | **use (done):** the right base. Keep the mapping in one place and curve it so slow riding is quiet | Tiny per layer | [SNOW, a ski game, drove its sound by player speed, wind speed and turning](https://www.asoundeffect.com/recording-and-designing-the-winter-sound-effects-for-snow/) (summary only) |
| Loop break-up (granular read) | Instead of one loop, play short pieces from random spots, faded into each other | Rock only: a new spot every 60 to 240 ms (`Synth.cs:188-254`). **All 11 snow, wind and breath layers still read one 2 s noise loop, at the same spot** (`:142-147`). Measured in `born-free-unity.wav`: the carve matches itself 2.0 s later at 0.96, and at 1.9 s at 0.00 | **use, first:** the same fault Drew heard on rock, still under everything else. Fresh random noise per layer would also do it. Tell the parity tests it is meant | Near zero | [Guttman and Julesz 1963: repeating noise is easy to notice at 1 s, hard past 2 s](https://scilit.com/publications/7645df55077c60a8a4af9a465aae98b4) (summary only), so 2 s is borderline and needs ears |
| Recorded grains | The same trick on real recordings of a board on snow, picked by speed and snow | not used; no snow recording in the game | **measure:** render one snow type both ways and let Drew pick. It suits his preference and gives the small uneven detail noise lacks. A powder, a groomed and an ice take each, 20 to 30 s steady (guess) | Memory for the clips (guess: a few MB); same thread | [Granular pairs well with a physics engine's live numbers (AES)](https://www.aes.org/e-lib/browse.cfm?elib=15760) (summary only) |
| Filtered noise (procedural sound) | Noise through filters, shaped live | Everything but the wind beds and the station music | **use for what exists; no new ones without asking.** It answers speed and edge at once and never needs a download. Two lessons from #509: a narrow gliding band turned into a bird, and too much top on rock turned into snow | Small | [Procedural audio review](https://www.eecs.qmul.ac.uk/~josh/documents/2023/Procedural%20audio%20review.pdf): flexible, realism is the worry (summary only) |
| Edge cue (clean, slipping, gone) | A carve, a skid and an edge about to let go are three different sounds | Carve sits near 1.7 to 2.6 kHz and up, skid at 4.5 to 6.5 kHz (`RideAudio.cs:369-373`). Lost balance creaks faster as it nears (`:407-409`). **The hard carve's washout, which ends in a fall when full, is not in what the sound reads** (`A/Dsp/IRideSounds.cs`); you hear only the skid it causes | **use:** the "mistakes are heard" row. A clean carve should be the calm one; the slip should start before the fall. Same number drives sound and rumble | None | [Live sound feedback helped racers understand their carving](https://sponet.de/sponet/Record/3042494?lng=en) (added beeps, not snow sound; summary only) |

### Hits and air

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Transient, body, tail | Build a hit from a sharp front, a weighty middle and a short end, each its own layer | A low thump picked by how hard, plus a spray whoosh (`RideAudio.cs:110-124`). No sharp front. Only the whoosh hears powder: **the thump is the same on ice and in powder** (`:122`). Rebuilt from the code, the first tenth of a second is about -36 dB for a light landing, -27 for a hard one, -28 for a crash. A full brake skid is -17 | **use:** front from the snow (crack on ice, soft on powder), body from how hard, tail from spray. A big hit should not sit 10 dB under a brake. A clean landing stays small and tight; a bad one is rough | None; a few short voices | [Impact layers](https://sfxengine.com/blog/impact-sound-effect) (summary only) |
| Variation (round robin) | Several versions of each hit, never the same twice running, with small pitch and level changes | Three versions, pitch within 8% (`RideAudio.cs:54-55`). The pick is plain random, so the same one can come twice, and level never varies | **use:** shuffle instead of random, plus 1 to 2 dB of level (guess). Different takes beat shifting pitch | None | [Unity: Audio Random Container](https://docs.unity3d.com/Manual/AudioRandomContainer.html) (summary only); copy its idea, our voices are not clips |
| Silence in the air | The board goes quiet off the lip, so the landing has something to break | The snow layers stop when off the ground (`RideAudio.cs:342`). Measured on one hop at 10 m/s: about 14 dB drop | **use (done), protect it.** Wind may stay, by speed. Add nothing else to the air, and no music swell on every small hop | None | [Bridgett: dynamic range, subtlety and silence](https://www.taylorfrancis.com/chapters/edit/10.4324/9781351217743-9/dynamic-range-subtlety-silence-video-game-sound-rob-bridgett) (summary only) |

### Wind and space

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Wind by speed | Louder and brighter the faster you go | Starts at 6 m/s, a whistle from 20, more in a tuck (`RideAudio.cs:376-380`). From 10 to 20 m/s it gains about 13 dB (worked out) | **use (done):** the main speed cue. Real helmets gave 15.5 dB per doubling at higher speeds, so the slope is believable. Watch that it does not cover the edge | None | [Motorcycle helmet noise](https://www.ioa.org.uk/system/files/proceedings/mc_lower_dw_hurst_ar_claughton_a_thomas_sources_and_levels_of_noise_under_motorcyclists_helmets.pdf) (not skiers; summary only) |
| Wind by place | A ridge roars, a gully is calm, and it comes from a side | Weather sets one wind, and trees shut it out (`A/Dsp/ForestMix.cs:100-112`). Not ridges, not direction | **measure, inside #219:** its wind field gives the numbers. Do not invent a second one for sound | One lookup a frame | `docs/research/forest-sound.md` section 3 |
| Reverb by surroundings | The echo tells you where you are | Dry in the open, a 0.6 s tail in the trees, less on powder (`A/Dsp/ForestBus.cs`, `ForestMix.cs:67-75`) | **use (done).** An open slope gives almost nothing back, so keep it dry. Next places only if ridden often: a tunnel or under a bridge | About 2.2% of a core in .NET, not measured in Unity | [Trunks over thick snow](https://discovery.ucl.ac.uk/id/eprint/10172662/1/ICA_2022_template_final_ABS-0152.pdf), from our forest research |
| Placed sound (distance, delay, dulling) | A thing in the world has a side, gets quieter and duller with distance, and arrives late | Tree snow drops fade and dull with distance and arrive late, but always from the middle (`RideAudio.cs:179-188`). The Outrun monster is panned (`A/Chase/ChasePanner.cs:27`). Lifts are placed (`A/Dsp/WorldSound.cs`, which takes any other thing with a place: `docs/dev/audio.md`), and so are birds, lodges and the two nearest riders | **use:** a rider coming up beside you is useful to hear. First pan the tree drops: `TreePuff` already takes a pan (`:163`) | Small; cap how many riders sound at once | [Unity: audio spatializer](https://docs.unity.com/en-us/engine/6000.3/manual/audio/mixer-native-audio-plugin/spatializer-sdk) (summary only) |
| Occlusion | Dull a sound when something solid is in the way | not used | **skip:** almost everything you hear is you. Distance dulling and the tree tail cover the rest. Revisit if lifts or a village get sounds you ride behind | Rays every few frames | [Steam Audio: Unity guide](https://valvesoftware.github.io/steam-audio/doc/unity/guide.html) (summary only) |
| Head-shaped 3D sound (HRTF) | Filters that let headphones place a sound behind or above | not used; the chase uses left and right only (`docs/port-decisions.md:86`) | **skip for now:** it needs a plugin on each platform, and our rider sounds sit at the ears. Revisit when Drew can't tell a monster behind from one ahead, as the register says | A plugin; cost not measured | same |

### The mix

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Buses | Sounds grouped so a group can be turned up, down or shaped together | Master, SFX, Music in `A/Resources/GameAudio.mixer`. Board, hits, wind and forest all share SFX | **use:** split SFX into Board, Hits and World before any ducking. Ride sounds leave one synth already summed, so the split starts in `Synth.Quantum` (`Synth.cs:126-160`) | None to speak of | [Unity: Audio Mixer](https://docs.unity.com/en-us/engine/6000.3/manual/audio/mixer/overview) (summary only) |
| Loudness targets (LUFS) | One number for how loud something seems, so parts can be set against each other | Only the music has one: -11 (`music/README.md:7`). At default volumes music lands near **-17** and the 27 s test ride near **-23**; its carve is near -28 | **use:** the carve sits about 11 dB under the music, so the snow may be hard to read (needs ears). Common console advice is -24 for the whole game, within 2 | None; `ffmpeg` with `ebur128` measures a WAV | [Audiokinetic: mastering a game](https://audiokinetic.com/en/mastering-a-game-with-wwise-part1) (summary only) |
| Ducking (sidechain) | One sound turns another down for a moment | Music drops to 0.3 behind the pause menu (`A/Jukebox/MusicPlayer.cs:211`). Nothing ducks while riding | **measure:** fix the levels first. Then try music down 2 to 3 dB for a hard landing or crash, back over half a second (guess). Never on every small hop: pumping breaks flow | None | [Unity: Duck Volume](https://docs.unity.com/en-us/engine/6000.3/manual/audio/mixer/inspectors) (summary only) |
| Limiter and headroom | Leave room at the top, and catch the rare peak | None on Master. The test ride peaks at -8.6 dBFS and the jukebox alone at 0.0, before volume | **measure:** log the peak of the whole mix on a rough ride with music up. Turn things down before adding a limiter: Unity has no true peak limiter that I could find | One effect if needed | [iZotope: limiters](https://www.izotope.com/en/learn/an-introduction-to-limiters-and-how-to-use-them) (summary only) |
| Small-speaker check | Make low sounds carry some higher tones, then listen on a phone or laptop | not done. In the test ride 99% of the lift ride's energy is under 500 Hz; the hum is a 55 Hz tone (`Synth.cs:138`) | **use:** play the same WAV on headphones and a phone. A thump needs some middle to survive | None | [Bass on small speakers](https://www.sonarworks.com/soundid-reference/blog/learn/make-your-mix-sound-great-on-small-speakers) (summary only) |
| Snapshots | Saved mixer settings the game fades between | One, never changed. Pause and Outrun set levels from code, tested (`A/Chase/ChaseAudio.cs:120-127`) | **skip:** a volume set from code ignores snapshots, so the two would fight. Pure functions like `ForestMix` do this job and can be tested without Unity | None | [Unity: Audio Mixer](https://docs.unity.com/en-us/engine/6000.3/manual/audio/mixer/overview) (summary only) |
| HDR mix | The loudest sound sets a moving window; much quieter ones drop out by themselves | not used | **skip:** made for guns beside footsteps. We have about a dozen sounds. A set order (hit, edge, snow, wind, music) and one duck do it. Revisit for crowds or Arcade (#795) | A custom build in Unity | [DICE: HDR audio in Frostbite](https://www.slideshare.net/slideshow/adaptive-mixing-in-frostbite/3128152) (summary only) |
| Voice limits and priority | A cap on sounds at once, dropping the least important | Unity's 32 real voices (`unity/ProjectSettings/AudioManager.asset`); we use about five sources, since each synth mixes its own; `A/Dsp/WorldSound.cs` keeps the 8 loudest placed sounds and 6 hits | **use** it for anything placed; no need for Unity's own | None | [Unity: AudioSource priority](https://docs.unity3d.com/ScriptReference/AudioSource-priority.html) (summary only) |

### Music and tools

| Term | What | Ours | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Intensity layers (vertical remixing) | The song comes as separate parts; more join as it heats up | Outrun does a version: music dulls and drops, war drums join (`ChaseAudio.cs:120-134`) | **skip for free ride:** the stations are finished songs, not parts, and chill music is the vibe Drew asked for. Revisit for Arcade (#795) with the jukebox, which we do have in parts | Composing time | [Adaptive music](https://en.wikipedia.org/wiki/Adaptive_music) (summary only) |
| Middleware (FMOD, Wwise) | A separate sound editor and engine for the game | not used | **skip:** price is not the reason, both have free indie tiers. Our sounds are tested C# an agent can change; middleware needs a person in its editor and a second runtime in every build. Revisit if a sound designer joins | A plugin, licence terms, a rebuild of what works | [FMOD licensing](https://fmod.com/licensing), [Wwise pricing](https://audiokinetic.com/pricing/for-games) (both summary only) |

## 4. Drew's corrections, as rules

| Date | His words | Rule | Where |
| --- | --- | --- | --- |
| Dec 14 | The rock sound "isn't bad but it gets repetitive and sounds very generated. Some variation would help, maybe some scraping sound in addition to the gravelly sound." | No audible loop. Two textures beat one | #505 |
| Dec 14 | "More like the lofi hiphop chill style, that fits the vibe best." | Music sits under the ride, it does not push it | #245 |
| Dec 20 | "make the music playlist random every time. we cant have the same starter song every time" | Repeats are noticed across days, not only seconds | #430 |
| Dec 21 | "music and sound sometimes cuts out when i hit moguls ... i had to restart the game to get music back on" | One bad number must never silence the rest. Test sounds at extreme speeds | #786 |
| Dec 21 | "do those have to run where the music and all that's turning on and taking up my window?" | Agent runs pass `-mute` | #730, PR #759 |
| Dec 23 | "add some sounds. base it on a homage to 1080 in style but its our game still" | Nod to a classic, make our own | PR #844 |
| Dec 24 | "you do the same action, you hear the same sound. It feels very recycled." | The same action must not always make the same sound: several takes, never the same one twice running, small changes in pitch and level. Goes for the rider's voice too | #907 |
| Dec 27 | "ice sounds kinda wierd like tick tack tick tack kinda sound. its still a board scraping, it doesnt make sense." | Ice is one continuous scrape, louder and brighter with speed and edge. Never chop a sound's level to make it rough: roughness comes from the recording. Measure gaps, ticks a second and beat (`tools/ride_sounds/listen.py`) | #910, PR #934 |
| Dec 27 | "the current board sounds feel a little hollow and echoy" | Keep the snows apart by where most of their sound sits, not by cutting everything else away: a narrow band sounds like a tube. He picked the fuller version | `SnowBand`, `BoardMix` |
| Dec 28 | "clunk b knock is better. a feels like it doesnt fit" (a chair over a tower) | A lift tower is a short metal knock, not the long roll of the wheels | `WorldSounds/lift-clunk` |
| Dec 30 | the chair going over the rollers is "a blip 16 bit sound instead of our clunk" | A sound he picks plays everywhere that thing is heard: from the snow and from your own seat | `BoardSound.Tower` |
| Dec 30 | "clunk is there but missing a low slow drum hum in the background" (on the chair); of four versions, "i like c" | A lift ride needs a low bed under the knocks: a rumble that slowly swells, not separate drum beats | `LiftRumble` |

Written in someone else's words, so the sense is his but not the wording:

- An edge squeal on rock read as a bird's tweet: removed. A hiss on rock sounded like snow: cut. He approved the four rock characters by ear (PR #509, Dec 14).
- New sound sources are his call, and he prefers good open samples or his own recordings to synthesis (`docs/port-decisions.md:56`). The bough creak, the trial's start sound and the ghost's pass are listed there as stand-ins waiting for his pick (`:67`, `:98`, `:103`).

## 5. Budgets

| What | Number | Kind |
| --- | --- | --- |
| Ride sounds, .NET | 2.1% of a core; 4.2% with the forest tail | measured in PR #765; Unity will be higher, not measured |
| Whole frame | 16 ms (`tools/perf_budgets.json`) | limit; it has no line for sound |
| Sound buffer | 1,024 samples, about 21 ms at 48 kHz | setting. A hit starts with the next buffer |
| Test ride at source level | whole -21 LUFS, carve -26, tuck -20, brake -14, lift -29 | measured from `born-free-unity.wav`; 24 kHz file, before the forest sound |
| Music files | -11 LUFS, peak -1 dB; about 166 MB, a separate download | rule in `music/README.md` |

**No limit exists** for sound cost, clip memory or loudness of the whole game. Do not invent one: put the `[audio] ride sounds X % of a core` log line and before and after LUFS in the PR.

**Starting order for the mix (guess, for Drew to change):** crash and hard landing, then the edge, then snow type, then wind, then music, then the forest. When stopped in the trees, the forest comes first.

## 6. Biggest gaps

1. **Landings and crashes have no weight of their own.** A full brake is about 10 dB stronger than the hardest landing. The thump ignores the snow; only the spray after it gets bigger in powder. The biggest moment is not the biggest sound.
2. **Every snow and speed-wind layer reads one 2 second loop** (the wind in the trees uses recordings and is fine). Drew already caught this on rock. The fix exists in our code and only rock uses it.
3. **Music is likely covering the snow.** About 11 dB over a carve at default volumes, and nobody has set the two against each other.
4. **A lost edge has no warning of its own.** The game knows a hard carve is washing out; the sound is not told.
5. **The mountain is still short of machines.** Lifts, birds, lodges and the two nearest riders are heard from the snow; snow guns, snow cats and the patrol are silent, since the game shows none of them.

Before all five: the forest sound (PRs #765 to #768) still has no ride by ear that I could find.

## 7. Questions for Drew

1. **Telling the snow apart by ear, music on:** answered, no (Drew, Dec 24). In general the sound "just kind of sounds like static". The base sounds were an early, basic setup, made while learning and for the browser version; Drew has better assets and a better process now, so they could be redone rather than tuned.
2. Would you record your own board this winter (a phone in a chest pocket is enough to try), or should we look for free recordings first?
3. **Big clean landing:** answered, a short, deep thump with no scrape (Drew, Dec 24, "Sounds good"). You feel the size of the landing; a scrape means it was sloppy.

## 8. Not checked

- How anything sounds. No one listened, and no Unity ran.
- The landing, crash and brake levels were rebuilt in a small script from the numbers in the code, not recorded from the game. They measure energy; ears hear low thumps as quieter still. The whole-ride numbers come from one saved WAV: groomed snow, one small hop, one lift.
- Whether a 2 s noise loop is audible under real riding, where speed and edge keep changing.
- No outside page was opened, only search summaries. I found no talk on snowboard game sound, and no CC0 recording of a board on snow.
- Cards were searched by keyword, not all read. The old TS repo's sound cards could not be opened, only their titles.
