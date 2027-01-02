---
name: animation-toolbox
description: The proper names of proven character animation techniques (posing, balance, foot and hand contact, landings, spins, grabs, crashes), each with what Snowboard Anywhere does today, whether it fits and why, its cost and a source, plus the steps, corrections and budgets behind the rider's body. Load it when a card changes how the rider moves (skating, carving, rails, jumps, grabs, landings, crashes, walking), before the plan is written.
---

# Animation toolbox

**Notices first:** weight. Where is it, and what is holding it up?
**Always asks:** does it read in motion without slowing the controls?

Name the two or three rows that matter in `Decisions:` and say why. Do not use them all. The target is Realistic mode: done right it is seamless expert flow, and mistakes cost. The sim decides what happens; the body shows it and never delays it.

Paths: `G/` is `unity/Assets/Game/`, `R/` is `G/Rider/`, `S/` is `unity/Packages/com.snowboardanywhere.sim/Runtime/`, on `main` at 9dcbe5f8 (Dec 23). **(886)** is the auto-skate branch, PR #889. **(876)** and **(880)** are open draft PRs: helper bones and hand holds, then a stance that stops the kneeling. #880 sits on #876. Read both before touching a pose. Card states are as of Dec 24.

## 1. Start from what looks wrong

| What you see | Usually means | Look up |
| --- | --- | --- |
| The pushing boot slides on the snow | The foot follows a drawn curve tied to the board, not a spot on the snow | Foot locking |
| You can't tell he is undoing the binding | Hand, buckle and foot have no clear order or pauses | Contact choreography |
| He leans, but nothing seems to hold him up | The body tilts and the weight stays put | Weight over the support |
| On a rail he looks about to fall off the side | Hips are not above the rail | Weight over the support |
| The same move every time, like flapping | One curve with no reason behind it | Variation by situation |
| Rocking edge to edge snaps | Every part turns at once, or one has no speed limit | Lead chain |
| A pose pops, or freezes for a moment, at a switch | Poses are swapped, or an old one is faded against a new one | Inertialization |
| He kneels when low, shins flat on the board | Nothing knows how far a boot lets a shin lean | Joint limits in the stance |
| A hand misses, or an elbow or wrist is twisted | Fixed angles, or the leg solver used on an arm | Grab IK; Two-bone IK |
| Lands stiff, or bends too late | The body only reacts after the hit | Landing reach and absorb |
| Bumps throw his whole body up and down | Legs are not folding over the bump | Terrain preview |
| Spins like a statue | No wind-up; everything turns as one block | Wind-up and separation |
| The shoulder looks unplugged with the arm up | No bone moves the shoulder itself | Clavicle |
| Knees or elbows bend backwards in a crash | Only lengths are held, not directions | Ragdoll joint limits |
| Gets up as if lifted by a string | Blended straight to standing | Get-up |
| Goes flat where he bends | Skinning, not posing | the modeling toolbox: Helper bones |
| The move looks fine but feels late | The game waits for the body | Step 3 below |

**By move**

| Move | Rows, in order |
| --- | --- |
| Skating | Foot locking, Contact choreography, Weight over the support |
| Carving | Lead chain, Joint limits in the stance, Weight over the support |
| Rails | Weight over the support, Wind-up and separation, Gaze |
| Spins | Wind-up and separation, Compactness |
| Grabs | Grab IK, Clavicle, Joint limits in the stance |
| Landings and bumps | Landing reach and absorb, Terrain preview |
| Crashes | Ragdoll joint limits, Get-up |

## 2. The steps that worked

| # | Step | Where it was used | How to check it |
| --- | --- | --- | --- |
| 1 | Name one fault at a time, in his words, and fix that one | Arms, tuck and shoulders, round by round (PR #627) | Each fix answers one quote |
| 2 | Say where the weight is and what carries it, before choosing a pose | Rail weight over the rail (#771); stick balance (#842) | A test measures hips to support |
| 3 | Sim first, body second: the body reads one value and never holds up an input | One balance value for sim and body, `S/Rider/BodyWeight.cs:21` (#842) | Golden traces do not change in a looks-only PR |
| 4 | Get a real number for the body, with its source | Shin limit of 34 degrees from jump-landing measurements (880) | The source sits beside the constant |
| 5 | Add a layer to the one pose path; do not start a second path | `RidingPose`, then layers (`R/RiderView.cs:368`) | Grep first: who already moves this limb? |
| 6 | Use springs and fades that give the same answer at any frame rate | Pose fades (#568), landing knees (#569) | Run at 60 and 144 frames a second and compare |
| 7 | Seed variety from the place on the hill, not from a clock or random | Arm carriages (#626) | A replay draws the same arms |
| 8 | Write a test that fails without the fix | (880), `PoseBlendTests`, `LandingAbsorbTests`, `RailSlideDrawnTests` | Take the fix out and see it go red |
| 9 | Shoot stills at fixed moments, old beside new | `R/Editor/RiderStills.cs` with `fixtures/rider-states.json` (crash states too); rails in `G/App/Editor/RailStills.cs` | Same state, same camera |
| 10 | Drew rides it. A still cannot show timing | every round above | His words go on the card, dated |

Skating has fixed states (`skate-*`). There are none for grabs, landings or spins yet. Add them first when you build one of those.

## 3. The terms

**Cost** is what a row adds in the game, by reading code; nobody has timed posing alone. **(summary only)** means a search summary was read, not the page. **(not rechecked)** means the source was not looked up again, so treat it the same way.

### The body as a whole

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Key poses in code | A few hand-set body shapes, mixed live by what the ride is doing | 14 board poses (`R/Poses.cs:57`), mixed in `RidingPose` (`R/RiderView.cs:368`) | **Use.** The base for everything. A new move is a pose plus a reason, not a clip | Very small | [Rosen, GDC 2014](https://gdcvault.com/play/1020049/Animation-Bootcamp-An-Indie-Approach) (summary only) |
| Additive layers | Small offsets on top: twist, balance, arms, landing | Offsets go on before the bones are set and come off after (`R/RiderView.cs:529`, `:584`) | **Use, one owner per limb.** Two layers both moving an arm is how arms go wrong | Very small | [Unity layers](https://docs.unity3d.com/Manual/AnimationLayers.html) (summary only) |
| Inertialization | Switch at once to the new pose and let the leftover difference die away | `R/PoseBlend.cs:20`, half gone in 0.1 s; used on a change of branch or facing (`:54`) | **Use** for every new move. The control changes at once, only the look catches up. Getting up from a crash skips it today | Tiny | [Bollo, GDC 2018](https://gdcvault.com/play/1025165/Inertialization-High-Performance-Animation-Transitions) (summary only) |
| Lead chain | Head, then shoulders, then hips, then board: each a moment ahead of the next | Shoulders 0.2 s, hips 0.12 s, board 0.08 s behind (`R/LeadTune.cs:14`); chest and head look further ahead (`S/Rider/BodyLead.cs:13`) | **Use.** This is how a carve starts in the body. The lean and the board change speed by at most 130 rad/s² (`R/BoardFollow.cs`), and in Realistic the board is never drawn past its edge; Classic, Arcade and skis still go about 4 degrees past. Tune with `-lead` | None new | [Anticipation in games](https://www.gamedeveloper.com/production/the-12-principles-of-animation-in-video-games) (summary only) |
| Weight over the support | Keep the hips over what holds him: an edge, a rail, one foot | Balance moves hips, chest, far arm and knees (`R/BalanceBody.cs:34`); on a rail the hips sit over it (`R/RiderPress.cs:38`) | **Use everywhere**, first of all skating: weight goes on the front foot before the back one lifts | Tiny | [How to skate](https://snowboardaddiction.com/blogs/training-education/how-to-skate) (summary only) |
| Variation by situation | Different arms or tuck because of speed, slope or what is next | Low, back and wide arms (`R/RiderArms.cs:23`), tuck kinds (`:39`), seeded by place (`R/ArmCarriage.cs:282`) | **Use, and extend** to landings, skating and grabs. Every variant needs a reason; noise alone reads as twitching (guess) | Tiny | Ours: #626, PR #627 |
| Joint limits in the stance | Knees, ankles and shoulders stop where a real body and boot stop | `main`: none on the shin, so he kneels when low. (880) caps it at 34 degrees forward and 20 to the side, sits the hips back and folds the back over the board | **Use.** Land (880) before drawing any new low pose, or it is drawn twice | Small; not timed | [McAlpine 2012](https://ojs.ub.uni-konstanz.de/cpa/article/view/5172) (summary only) |
| Clavicle | A collar bone, so the shoulder rises with the arm | Two, turned by their arms: 0.3 of the raise past 30 degrees, 0.3 of the angle back (`R/RiderRigShoulders.cs`) | **Use.** A new arm pose gets it free; an arm that reaches for a place goes through `RiderRig.ReachArm` | 2 bones a rider | Ours: Drew on #627, below |
| Gaze | The head turns to what he will ride next | Head leads the chest and looks up to 80 degrees off (`R/RiderTwist.cs:29`); it does not pick a target | **Measure.** Good for the end of a rail or a landing. But the first-person eye rides on the head (`R/RiderFirstPerson.cs:46`), so test with Reduce motion too | Tiny | [Boardslide: eyes on the end](https://snowboardaddiction.com/blogs/training-education/how-to-frontside-boardslide) (summary only) |

### Feet and hands

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Two-bone IK | Given where the hand or foot goes, work out the knee or elbow | `R/RiderIK.cs:21` for legs, `:29` for arms, both boots pinned to the board (`:62`) | **Use** the right one. `HandTo` (`R/RiderView.Foot.cs:266`) and ski arms (`R/RiderSki.cs:59`) use the leg one on `main` (#635); (876) switches both | Tiny | [Unity Two Bone IK](https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.2/manual/constraints/TwoBoneIKConstraint.html) (summary only) |
| Foot locking | A planted foot stays at one spot on the snow until it lifts | Walking plants feet (`R/RiderView.Foot.cs:175`). Skating does too (`R/SkateStride.cs`): planted in world space, let go after 0.5 m of stroke, blended out; the ankle moves about 1 cm in a push | **Use** for any foot or hand that holds still on the snow. Take the contact time from speed so it fits the leg | Tiny; one ground lookup | [Foot IK sample](https://guillaumeblanc.github.io/ozz-animation/samples/foot_ik), [Locomotion System](https://runevision.com/tech/locomotion/) (summary only) |
| Contact choreography | Give each touch a clear order: look, reach, hold, act, let go | Skating: bend, hand on the strap, hips over, foot free, push, rest on the board, clip in, each a share of the sim's `SkateFoot` (`R/RiderSkate.cs`). Unclip 0.5 s, clip 0.4 s (`S/Rider/SkateTune.cs`) | **Use.** Give each touch its own share of the time, and let a cancel run it backward from where it is | None new | [Learn to snowboard](https://www.burton.com/en-us/blogs/the-burton-blog/learn-to-snowboard) (summary only) |
| Grab IK | The board comes up, then the hand takes a real spot on its edge | One tucked shape for every grab (`R/Poses.cs:86`), mixed at `R/RiderView.cs:416`; the hand is not sent to the board | **Use** (#234, open: Indy, Mute, Melon, Method, Nose, Tail). Knees up first, hand second. (876) adds a proper hold on the board edge: reuse it | Tiny | [Basic grabs](https://snowboardaddiction.com/blogs/training-education/basic-grabs-on-a-snowboard) (summary only) |

### Air and snow

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Landing reach and absorb | Legs open to meet the snow, then ankles, knees and hips soak it up | Soak only: a knee spring kicked by the hit, about 0.25 m, deeper for a hard one taken in a squat (`R/RiderLanding.cs`), head kept level (`:61`). The sim knows the time to the snow (`S/Rider/LandingAim.cs`) but only the HUD and the pad read it | **Use** (#232, open). Sources back bending on contact. None was found for opening the legs first, so that half is a (guess) for Drew to judge | Tiny; the time is already worked out for the HUD | [Soften landings](https://snowboardaddiction.com/blogs/training-education/41676804-how-to-soften-your-landings) (summary only) |
| Terrain preview | Read the snow ahead; fold into a bump, stretch into the dip after | It reacts to snow already under him, on mogul fields only (`S/Terrain/BumpAbsorb.cs:67`, `:81`) | **Measure.** Real technique: knees up as the bump rises, legs long into the trough, eyes a few bumps ahead. The chase camera reads the same value, so give the body its own or the camera moves too | A few ground lookups a frame | [Ski moguls](https://www.rei.com/learn/expert-advice/how-to-ski-moguls.html) (summary only) |
| Wind-up and separation | Shoulders wind against the spin, then lead; hips and board follow | Chest coils about 29 degrees at most (`R/RiderTwist.cs:18`, `:78`); a boardslide is the brake's swing with no new pose (`docs/dev/park.md:157`) | **Use** (#233, open, asks for about 90 degrees). It may only show a coil the sim already has: no added wait before the pop. On rails, shoulders turn against the board | Tiny | [Backside 360](https://snowboardaddiction.com/blogs/training-education/how-to-backside-360) (summary only) |
| Compactness drives spin | Pulled in spins faster, opened up slows down | True for flips only (`S/Rider/Tuning.cs:89`). Flat spin follows the stick (`S/Rider/Jumps.cs:46`); on the triggers he also comes round to the nearest end after they are let go (`S/Rider/AirSwing.cs:115`) | **Measure** (#233). A sim change: golden traces, both modes, and it must respect "locked in place" (section 4) | Tiny | Angular momentum; feel is ours to find |

### Falling

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Ragdoll joint limits | A falling body still can't bend a knee backwards | 19 points held by length, plus a least root-to-end length (`R/RagdollBody.cs:24`, `:38`). No bend direction. (876) limits limb twist only | **Use** (#229, open). First step is to ask Drew what looks wrong; he has not said | Small; runs 120 times a second | [Jakobsen](https://gamedeveloper.com/programming/advanced-character-physics) (summary only; its angle limits not confirmed) |
| Get-up | See how he lies, then hands, knees, feet | A smooth 0.4 s blend from the heap to riding (`R/RiderRagdoll.cs:21`, `:122`) | **Use** (#229). Two starts, face up and face down. It must fit the time the sim gives (`S/Rider/Crash.cs:137`), or Drew decides the wait | Tiny | [Snapshot then blend](https://dev.epicgames.com/documentation/unreal-engine/animation-pose-snapshot-in-unreal-engine) (summary only) |

### Cost, and what to leave alone

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Animation LOD | Pose far riders less often, or more simply | Live rigs for you and ghosts, whose cloth stops at 15 m (`R/GhostRider.cs:153`); the crowd is baked poses (`G/People/CrowdView.cs:13`) | **Measure** with #689 (up to 4 live near riders). Time one rider first | Saves time | [Unreal animation optimization](https://docs.unrealengine.com/4.27/AnimatingObjects/SkeletalMeshAnimation/Optimization) (summary only) |
| Active ragdoll | Muscles pull the falling body toward a pose | None | **Skip.** Much tuning for a short moment. Try limits and a brace pose first | High, in tuning | [EA ragdolls, GDC](https://gdcvault.com/play/1025210/Physics-Driven-Ragdolls-and-Animation) (summary only) |
| Full-body IK | One solver moves the whole body to reach many targets | None | **Skip.** Both feet are fixed to one board, so hips plus two-bone limbs cover it. Look again only if a Method or Tail grab can't reach | Medium | FABRIK (not rechecked) |
| Motion matching | Picks frames from a large library of recorded motion | None | **Skip.** We have no recorded snowboarding, and the sim already knows the state | High: memory and data | Clavet, GDC 2016 (not rechecked) |
| Animator clips and root motion | Recorded clips, where the clip moves the character | None | **Skip.** The sim owns where he is; a clip that moves him would fight the controls, traces and replays | A second system to keep | [Mistakes in game animation](https://www.gamedeveloper.com/programming/common-mistakes-in-game-animation) (summary only) |

Cloth swing and helper bones are looks, not posing: see `R/ClothChain.cs:19` and the modeling toolbox. Read these in `gamedev-toolbox`: Input buffering, Coyote time, Juice, Shader-driven animation, Spline path following.

## 4. Drew's corrections, as rules

| Date | His words | Rule | Where |
| --- | --- | --- | --- |
| Dec 15 | "a hips low knees high squat when crouching vs bending the knees super flat" | Get low by dropping the hips, not by kneeling | PR #601, again in #878 |
| Dec 15 | "when you rock left right really fast, the rider almost teleports" | Every part has a top speed | `R/RiderView.cs:68` |
| Dec 15 | "always arms out balance looks kind of silly" | Arms rest unless something needs them | `R/RiderArms.cs:12` |
| Dec 19 | "its like the same each time. like a flapping bird" | No move repeats exactly | #626 |
| Dec 19 | "or out to the sides depending on whats about to happen" | The pose answers what comes next | #626 |
| Dec 20 | "elbows need to bend the arms around the back realistically" | Check clipping and elbow direction on every arm pose | PR #627 |
| Dec 20 | "the shoulders still look a bit disconnected" | A raised arm needs a moving shoulder | PR #627, #636 |
| Dec 20 | "like the rider is reacting to the mountain" | Variety comes from the ground | PR #627 |
| Dec 22 | "Your center of gravity needs to be over the rail." | Hips above the support, or he falls | #771 |
| Dec 22 | "it's like you're locked in place" (in the air, with no turn started early) | The body and the control must allow a late start | #790 |
| Dec 22 | "Softening knees and hips to absorb bumps, pushing in hard on your edge when you need it to grab" | Legs work all the time, not only on landing | mountain mindset |
| Dec 23 | "it didnt feel like my body was pulling the weight of the balance" | The weight moves first, the board answers | #842 |
| Dec 23 | "it should be more fluid and follow the same rules for the leaning and body weight shifting" | One balance rule across moves | #849 |
| Dec 23 | "the rider body should recognize how to spin with its torso rotaional axis" | Turn from the trunk, not the whole block | #833 |
| Jan 1 | "if you go left right left right when you stand up straight the rider leans over and pops out the side before standing up straight" | A body that lags must still come home: test the let-go, not only the turn | #1108 |

No words of his were found on how grabs, landings, crashes or skating **look**. #886 gives the order he wants for skating (slow, bend, unclip, push, clip in, as one smooth motion), but in someone else's wording.

## 5. Budgets

**Limits written in the repo**

| What | Limit | Where |
| --- | --- | --- |
| Whole frame | 16 ms, 1,500 draws, 4 M triangles | `tools/perf_budgets.json` |
| Posing one rider | **None written.** Not timed alone either | |
| Leg solve | Up to 4 tries to clear the snow a frame | `R/RiderView.cs:570` |
| Crash body and cloth | 120 steps a second | `R/RagdollBody.cs`, `R/ClothChain.cs` |

- **Memory:** posing makes no garbage per frame. Keep it so.
- **Bones:** (876) takes a near rider from 32 to 62, with the same triangles. Frame time not measured.

**Time budgets (feel)**

| What | Today |
| --- | --- |
| Pose change half gone | 0.1 s |
| Shoulders lead a turn | 0.2 s |
| Landing settles | about 0.45 s |
| One skate push cycle | 0.6 s, 0.27 s of it pushing |
| Crash blend to riding | 0.4 s |

Rule: input acts at once. Put extra animation after the action, where the player already has control again, never before it.

## Biggest gaps (ranked)

1. **Skating** (#886): built, stills and a ride by Drew still to come.
2. **Legs that see what's coming** (#232): no reach before a landing and no look ahead at bumps. Bumps need a card of their own.
3. **Grabs** (#234): one shape for all, and no hand on the board. After #876, #880 and #636.
4. **Spins** (#233): a small wind-up, and being compact does nothing to a flat spin.
5. **Crashes** (#229): joints can fold the wrong way, and he gets up in one blend.

## Questions for Drew

1. **Skating push side:** answered, heel side (Drew, Dec 24). Drew doesn't stretch across the board: weight back a little, heel dug in, the back foot pushes and the strapped front foot drives the board forward. Personal preference, so it is the default look, not a rule about how people skate. Built that way (`R/SkateStride.cs`).
2. **Landings:** answered, quiet knees (Drew, Dec 24). The bend follows the size of the jump, the air and other factors, so a deep soak only shows on a big hit. Which other factors is still open; our guess is how flat the landing is and how clean it is.
3. **Crashes:** answered, low priority (Drew, Dec 24). Today he ragdolls, then teleports back up as soon as the crash ends. The crash doesn't look super realistic or great, and that is not so important in a video game. It could be a little better, and getting back up is worth something small. Not a huge, heavy card.

## Not checked

- Nothing was seen moving, and no test or build was run for this file. Every "looks" claim in section 1 is a likely cause, not something watched.
- No web page was opened. Sources are search summaries; FABRIK and Clavet were not looked up again.
- The skating code was read at 4177246f; #889 has since moved to 6c798b08, which merges `main` in. That merge was not re-read line by line.
- Lines marked (876) and (880) were read as patches and will move when they merge.
- Whether 0.5 s reads as an unclip and still feels quick on a ride, and what one live rider costs.
