---
name: riding-feel-toolbox
description: The proper names of proven techniques for how riding responds (carving, edge changes, skids, snow drag, pumping, pop, spins, landings, presses, rails, skating, stick and trigger input, assists, rumble), each with what Snowboard Anywhere does today, whether it fits and why, its cost and a source, plus the steps, Drew's corrections, how to test feel without riding, and the numbers in use. Load it when a card changes how the board or rider answers the controls, before the plan is written.
---

# Riding feel toolbox

**Notices first:** the time between the thumb and the board, and whether a fall was deserved.
**Always asks:** if this is done right is it effortless, and if done wrong, did the rider get a warning first?

Name the two or three rows that matter in `Decisions:` and say why. Do not use them all. Realistic is the mode Drew rides; Arcade comes second and keeps its old behaviour. How it looks is the animation toolbox, how it sounds is the sound toolbox. **Every feel change ends in Drew's ride**, so build one only when they can test it on their PC.

Paths: `S/` is `unity/Packages/com.snowboardanywhere.sim/Runtime/`, `R/` is `S/Rider/`, `G/` is `unity/Assets/Game/`, on `main` at 8b127b54 (Dec 23). **(889)** is the open auto-skate PR, **(888)** the open one that removes sprint stamina. Card states are as of Dec 24. The numbers are Realistic's unless a row says Arcade.

## 1. Start from what feels wrong

| What it feels like | Usually means | Look up |
| --- | --- | --- |
| The edge let go with no warning | The sim knew; the hand was not told | Warning before the fall |
| A fall that felt like bad luck | A dice roll, or a warning that came too late | Edge catch |
| Turning edge to edge feels slow or heavy | The weight has to cross first; that takes time on purpose | Weight-first edge change |
| Edge to edge snaps like a switch | No weight in the move | Weight-first edge change |
| Tiny steering is twitchy, or dead then sudden | Dead zone and stick curve | Dead zone and response curve |
| The trigger brakes too hard, too soon | Travel maps straight to force, or a squeeze reads as a throw | Speed check, Intent layers |
| Two inputs cancel each other | Nothing decides which one is meant | Intent layers |
| I pressed jump and nothing happened | A tap too short to charge, or pressed before touching down | Charge jump, Coyote time and input buffer |
| I went off the lip a hair too early | The release came just after takeoff | Coyote time and input buffer |
| Locked in place in the air | No late control without a wind-up | Late air control |
| The spin stops dead when I let go | Rate follows the stick; there is no momentum | Spin momentum |
| A good landing still fell over | The snow physics took over before the board settled | Landing bands and settle |
| Rails feel automatic | Several helps stacked, and few ways to fall | Rail help, Tip-off by rule |
| Rails feel impossible | Lining up, not balancing, is the hard part | Rail help |
| Presses go up by accident | An ask with no minimum time or depth | Intent layers |
| Balance is the same everywhere | Difficulty ignores speed and ground | One balance difficulty |
| Bumps throw me, or I float over them | How much the legs hold before leaving the snow | Leg absorb |
| Stuck on the flat | No push without a button (889 fixes this) | Auto skate |
| Fast does not feel fast, or slow feels fast | Camera, before any physics | Camera and control |

**By move**

| Move | Rows, in order |
| --- | --- |
| Carving | Carve arc, Grip limit and washout, Weight-first edge change, Warning before the fall |
| Trees and moguls | Weight-first edge change, Leg absorb, Dead zone and response curve |
| Speed checks | Speed check, Intent layers, Snow table |
| Jumps and spins | Charge jump, Coyote time and input buffer, Late air control, Spin momentum, Landing bands and settle |
| Rails and boxes | Rail help, One balance difficulty, Tip-off by rule |
| Presses | One balance difficulty, Intent layers |
| Flat ground | Auto skate, Pumping |

## 2. The steps that worked

| # | Step | Where it was used | How to check it |
| --- | --- | --- | --- |
| 1 | Write down Drew's words, then find the one number or rule behind them | "too jumpy" became how fast the board may swing (PR #836) | The change answers one quote |
| 2 | Watch the hands first: log the sticks and triggers of a real ride | `-inputLog <folder>`, then `python tools/input_log.py` | You can say how deep and how long the pull was |
| 3 | Find the real number (a person's weight takes time to cross) before picking one that feels nice | Edge change from body weight (PR #850) | The source sits beside the constant |
| 4 | Print a table before and after, at 5, 15 and 25 m/s and on ice | `EdgeShiftMeasure`, `SwingMeasure`, `FlipMeasure` | The table is in the PR |
| 5 | Try it with hands as slow and shaky as a person's | `SwingHands.cs`, `BalanceHands.cs`: a late stick still saves it | A perfect robot proves nothing about feel |
| 6 | Put the number on a live knob, so Drew can move it while riding | `-grind`, `-airTrick`, `-jumpHold`, `-lineAssist`, `-edge` | No rebuild between tries |
| 7 | Change Realistic only, unless Drew says so | Tunes come in pairs, `Real` and `Arcade` (`R/AirTune.cs:14`) | Golden traces do not move |
| 8 | Make the same mistake always cost the same | Tip-offs on rails (`R/Grind.cs:417`) | A test with no seed in it |
| 9 | Drew rides it, and their words go on the card, dated | #833, several rounds of trigger feel | The next change answers the new words |

## 3. The terms

**Cost** is work and risk, since nearly all of these are a few sums per step. **(summary only)** means a search summary was read, not the page. This session could not open web pages, so that is all of them.

### The board on the snow

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Carve arc | Tip the board and its curved side draws the turn: more tilt, tighter turn. The lean has to match the speed | Arc from a 7.8 m sidecut and the edge angle (`R/EdgeModel.cs:27`, `:221`; `R/Tuning.cs:44`). Squat plus steer digs in for a hard carve, up to 2.6 g (`:62`) | **Use (done).** This is the heart of it. Tune around it, do not replace it | None new | [Ideal carving equation](https://arxiv.org/abs/physics/0310086) (summary only) |
| Grip limit and washout (friction circle) | One budget of hold, shared by turning and braking. Ask for more and it slides; ask too long and it goes | Sideways hold capped by snow, edge and weight (`R/EdgeModel.cs:139`), with the share in use kept as one number, `GripUsed` (`:148`). A hard carve that is short of hold fills a meter, faster with speed over 8 m/s; full is a fall (`:111`). 0.1 g past the allowance: about 0.26 s at 20 m/s, 0.53 s at 14 (worked out) | **Use (done).** Any new move that pushes on the snow should spend from this budget. The meter is fair, because it builds up and drains when you ease off. What it lacks is the warning, below | None new | [Friction circle in race driving](https://arxiv.org/pdf/2406.14934) (summary only) |
| Edge catch | The downhill edge digs in and stops while you do not | Two kinds. With the triggers, by what you did (`R/EdgeModel.cs:167`). Otherwise a **chance each second** from a dice roll (`:163`), up to 25 a second when dug in, so deep mistakes fall almost at once but shallow ones are luck | **Use, and measure the dice.** Try a meter that fills like washout: same average, no luck. It moves golden traces, because the dice are in them | Small, plus new traces | [When a flat board catches](https://ncstate.pressbooks.pub/skiingandsnowboarding/chapter/turning/) (summary only) |
| Weight-first edge change | The body crosses over the board, then the edge follows. In code, a spring with a limit on its push, so far takes longer than near | `R/EdgeShift.cs` (`Rolls`): his weight goes by the shared spring (`R/BalanceWeight.cs`), pushed no harder than `-edge push`. Near moves are his ankles' and quick; far ones the board waits for. The turn and the slow pivot come from his weight. A full swing on groomed at 15 m/s takes 383 ms (258 with `-edge off`), a 1 m dodge 500 (408), a 10 degree move 100 (117) (PR #1074) | **Use (done), then measure in trees.** Drew asked for this weight. It costs about 90 to 135 ms on a full-swing dodge on groomed and 40 in moguls under 12 m/s, and #849 is still open | None new | [Edge change as one smooth roll](https://nicholaswmin.github.io/alpine/articles/toeside-stance-chatter/article.html) (summary only) |
| Speed check (analog brake) | Board across the snow; how far and how deep sets how hard it slows | Trigger depth swings the board and digs it in, at most 14 m/s² (`R/Brake.cs:11`, `R/Tuning.cs:23`). At 20 m/s, 80% pull gives 5.5 m/s², 90% gives 9.4, 100% gives 13.0. Slammed from 15 m/s: 1.48 s and 13.5 m (PR #836) | **Use (done).** The last fifth of the pull holds more than half the brake, which is what Drew asked for. Protect that shape | None new | Ours: Drew on #833 |
| Snow table | Each snow gets a grip, a drag and a turning share, mixed by what is underfoot | Six kinds (`S/SnowConditions.cs:69-74`): ice half the grip, powder 0.7 of the turn, slush the most drag. Air drag 0.0055 standing, 0.0025 tucked (`R/Tuning.cs:44`). Powder drags most under 6 m/s (`:38`) | **Use (done).** New snow is a new row, not new code. Measured friction runs about 0.005 on hard old snow to 0.035 on fresh cold snow; groomed's 0.07 m/s² is about 0.007 | None new | [Ski friction study](https://pmc.ncbi.nlm.nih.gov/articles/PMC8980609) (summary only) |

### Terrain and air

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Leg absorb (takeoff threshold) | The legs hold the board to the snow over small bumps; past a limit you leave it | Holds until the snow drops away about 1.5 m/s faster than you; on moguls about 2 g (`R/Jumps.cs:211`, `:218`). Drawn knees are separate (`S/Terrain/BumpAbsorb.cs:9`) | **Use (done).** Squatting to soften a kicker works (`R/AirTune.cs:14`, 1.5 m/s). Bumps should reward the same timing; see Pumping | None new | Ours: `docs/research/takeoff-physics.md` |
| Pumping | Bend low, stand up where the ground curves up at you, and gain speed | Everywhere, Realistic only: his legs do a little by themselves and the squat adds more when timed (`R/Pump.cs`, `docs/dev/ride.md` > Pumping); numbers in `-pump` | **Use.** Built, waiting on Drew's ride. Cap it: standing up into a curve gives more the faster you go, so an uncapped pump down a long mogul field would feed itself. It is skill turned into speed, the mindset exactly. Risk: free speed on every bumpy pixel of map data, so a 7 m fit and a least curve filter it | Medium: needs a clean curve of the ground | [Skate pumping](https://annex.exploratorium.edu/skateboarding/trick04.html) (summary only) |
| Charge jump | Hold to load, let go to pop | Full in 0.63 s, stays full 1 s, then drains (`R/JumpHold.cs:51`, `:77`). Full pop is 2.76 m/s, about 0.39 m off flat snow; Arcade 7 m/s, about 2.5 m (worked out from `R/Tuning.cs:76-77`). **A tap under about 0.06 s does nothing** (`R/Jumps.cs:122` needs a charge over 0.1) | **Use (done).** The drain is Drew's ask. Check the input log for taps that did nothing; if there are any, give them the smallest pop | None, or a line | Ours: Drew on #686 |
| Coyote time and input buffer | A jump let go just after the lip still counts; one pressed just before it could work is remembered | Late: 0.1 s in Realistic, none in Arcade (`R/AirTune.cs:14`, `R/Jumps.cs:84`), off a rail end too (`R/Grind.cs:401`). Early: nothing. A press and release in the air is lost (`S/Rider.cs:444`), and one held through the landing starts charging from zero | **Use the late half (done), measure the early half.** For landing on one feature and popping onto the next, let the charge start in the last 0.1 to 0.15 s of air (guess). Never a free full pop. Do not lengthen the late one: it would hide bad timing | Small; Realistic only | [Celeste and forgiveness](https://maddymakesgames.com/articles/celeste_and_forgiveness/index.html) (summary only) |
| Late air control | Some turn in the air even with no wind-up | Wound up fully in 0.3 s gives about 372 degrees a second; none gives 40% of it, about 149 (`R/Jumps.cs:46`, `R/Tuning.cs:96`). Late flips stop at 25 degrees. On open snow it opens after 0.7 s of air, off bumps never (`:103`) | **Use (done).** Answers "locked in place". The reward for setting up stays | None new | Ours: Drew on #790 |
| Spin momentum | A spin started at takeoff keeps going; pull in to speed up, open to slow | True for flips only (`R/Tuning.cs:89`). A flat spin follows the stick, so letting go stops it. The triggers do carry on to the nearest end (`R/AirSwing.cs:115`) | **Measure (#233, question 2).** Let the spin fade over about 0.3 s (guess), never lock it. Steering against it must still stop it | Small to build, big to feel | [Big air physics](https://www.scientificamerican.com/article/olympic-big-air-snowboarders-use-physics-to-their-advantage/) (summary only) |
| Landing bands and settle | Clean, sketchy or a fall, by angle and by how hard; then a short time when the edge can't catch | Realistic (`R/LandTune.cs`, `R/LandingJudge.cs`, `-landing`): clean within 20 degrees after a spin, dearer to 60, then an edge catches; a fall from a 2.8 m drop onto the flat on straight legs, 13 m with the squat held. Off a kicker instead sketchy from 4 m and a fall from 8. The gauge and the pad warn first (`R/LandingAim.cs`). Arcade and the pipe: clean within about 53 degrees, a slam over 16 m/s. Settle: 0.5 s on the hill, 0.25 in the pipe (`R/EdgeModel.cs:176`) | **Use (done).** Most mistakes cost speed, big ones cost the run. Move numbers, not the shape. Keep the settle: before it, 38 or 39 of 40 "clean" landings at 40 degrees off fell when the rider steered back, the right move (PR #829) | None new | Drop onto flat: `docs/research/takeoff-physics.md` |

### Presses and rails

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| One balance difficulty | Harder tricks, faster, on worse ground tip faster, from one number | `R/BalanceTask.cs`: on snow (`:85`) and on a jib (`:95`), up to 3.2 times (`:15`). The wobble comes from the place, not from chance (`:149`) | **Use (done).** Every new trick gets its difficulty here, never a meter of its own | None new | Ours: Drew on #842 |
| Tip-off by rule | What a lost balance costs depends on how you fell and how fast | Slide 0.4, heel edge 0.2, over the back foot 0.3, switch 0.2, times speed up to 6 m/s; a fall from 1 (`R/Grind.cs:417`, `:109-111`). Of 12 plain cases in PR #796 **one falls**: a switch slide, heel edge leading, over the back foot, at 5.5 m/s or more. A press toward that end adds 0.15 | **Use the rule, measure the numbers (#771, question 1).** A rail can be lost often and still never throw you. Raise the parts, not the odds, or let a very bad landing on the rail add to it | A few numbers, live on `-grind` | Ours: Drew on #771 |
| Rate control (a trigger is a speed, not an angle) | Hold to keep turning, let go to stay | The triggers turn the board on a rail, up to 0.8 turns a second, no stop and nothing back (`R/RailTurn.cs`); the difficulty rises with the angle and the rate, and the angle off the end is judged (`R/LandingJudge.cs`) | **Use on rails (done).** On snow the trigger stays an angle, since an edge is held there; with the skate button held too it is a speed there as well (`R/SnowSpin.cs`, a trial) | `-grind turn=`, `-spin` | Ours: Drew on #1021 |
| Rail help (magnetism, aim assist) | Bend the line a little so a good try gets on | Catch within 0.4 m and 35 degrees (`R/GrindTune.cs:24`); late catch 0.1 m; the line bent for the last 0.8 s at up to 8 m/s² and finished if up to 0.3 m too wide (`R/RailAim.cs:14`); a hop set down in the first 30% | **Use, but count the helps.** Each was right alone; together they may be why rails feel easy. Turn one off at a time. A wide line still misses, which is good. Other skate games give players a grind assist setting | Knobs exist | [Skate's control options](https://www.ea.com/games/skate/skate/news/get-control) (summary only) |

### Flat ground and switch

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Auto skate | Push by itself when speed runs out, clip in when the hill will carry | `main`: hold a button, up to 5.5 m/s (`R/Tuning.cs:110`). (889): unclips under 2.5 m/s, pushes to 4.2, looks 60 m ahead | **Use.** It needs Drew's ride: does it ever start when they meant to stop? | Built, waiting | Ours: #886 |
| Switch as equal | Riding backwards is a stance, not a mistake | Turns round when sliding back over 2.5 m/s, 4% less grip (`R/Ride.cs:147`, `R/Tuning.cs:108-109`, `S/Rider.cs:276`) | **Use (done).** Small cost, no input change. Rails already charge more for it | None new | Ours |

### Hands: sticks, triggers, rumble

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Dead zone and response curve | Ignore a resting stick, then start from zero with no jump. A curve makes small pushes finer and keeps full push full | 0.12 on the raw stick, rescaled so it starts smoothly, full at 0.925; the fore-aft one widens with side (`G/Ride/RideMapping.cs`, `Axis`). Then a straight line: half stick gives 47% steer. Until Dec 29 the Input System cut its own 12.5% first, so nothing answered before 27%. Triggers 0.3, but on the snow they answer from a tenth of that (`:49`) | **Use the dead zone (done), measure a curve.** Not a round one: replayed over Drew's logs it cut full edge from 17% of the time to 5%. For the curve, log a real ride first; if the thumb sits near the middle or slams the end, try a light one on a knob. It adds no delay, unlike smoothing | One line; Drew's ride | [Dead zones done right](https://www.gamedeveloper.com/disciplines/doing-thumbstick-dead-zones-right) (summary only) |
| Intent layers | Read what a pull means from depth, time and what else is held | Light is a butter, deep is a brake; two triggers within 0.12 s are a tuck (`R/Swing.cs:85`, `:95`); a hard pull within 0.15 s is a slash (`R/Pull.cs:15`). The code waits 0.08 s to tell, but starts moving at once (`R/Swing.cs:89`) | **Use (done), and add no more.** Each new meaning on the same trigger makes the others less sure. Keep the rule: move first, decide second | High to test | [Response time limits](https://www.gamedeveloper.com/design/measuring-responsiveness-in-video-games) (summary only) |
| Warning before the fall | Tell the player the limit is near, early enough to act | Presses and rails: yes, a beat in the hand (`G/Input/DualSense/Core/PadFeedback.cs:179`) and arms and lean (`R/Tipping.cs`). **Washout and edge catch: only on the HUD gauge** (`G/UI/Hud/RideGaugeState.cs:155`, `:245`). Rumble does not read them, nor `GripUsed` | **Use, first.** A soft buzz near the grip limit, rougher as washout fills. Same number for sound. Small on groomed, or it never stops | Small; no sim change, so traces hold | [Slip-to-grip as a haptic cue](https://blekenbleu.github.io/pedals/tires.htm) (summary only) |
| Trigger resistance | The trigger pushes back, so a finger finds a depth without looking | Built for DualSense, a bite point in the pull (`PadFeedback.cs:251`), **off by default** (`G/UI/Settings/Settings.cs:181`) | **Measure.** It could make the 80 to 100% range easy to find. Long pulls tire fingers, so keep it light | None to try: a setting | [Why one shooter limited it](https://techradar.com/news/call-of-duty-vanguard-ps5-dualsense-support-is-coming-but-we-have-concerns) (summary only) |

### Help, camera and the clock

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Assists as settings | Help the player picks and can see | Feel is Realistic or Arcade (`G/UI/Settings/SettingsRows.cs:182`), then Press balance and Line assist (`R/LineAssist.cs:94`: Arcade always, Realistic on by default) | **Use (done).** A new help gets a row, a default for each mode and a line that says what it does | Small | [Skate's control options](https://www.ea.com/games/skate/skate/news/get-control) (summary only) |
| Camera and control | View width and lag change how fast and how direct it feels | Third-person lag is cancelled by a lead (`G/Camera/ChaseCamera.Views.cs:273`). Widening with speed, up to 22 degrees (`:264`), is **off by default** (`G/UI/Settings/Settings.cs:175`) | **Measure.** If speed feels flat, try Widen view before touching drag. If turns feel late, check the camera before the edge code | A setting | [Wider view, faster feel](https://pureportal.coventry.ac.uk/en/publications/geometric-field-of-view-manipulations-affect-perceived-speed-in-d/) (summary only) |
| Fixed step with blending | Physics at one steady rate; drawing blends between steps | 120 steps a second (`R/Tuning.cs:14`), blended for drawing (`S/Rider.cs:514`) | **Use (done).** The reason traces, replays and feel are the same on every PC. Any smoothing must run on this step | None new | [Fix Your Timestep](https://gafferongames.com/post/fix_your_timestep/) (summary only) |
| Hidden difficulty changes | The game quietly gets easier when you fail | None | **Skip.** The same mistake must cost the same, and an experienced rider notices. Use visible settings | n/a | [Adaptation in games](https://openaccess.city.ac.uk/id/eprint/21352/1/Adaptation%20in%20Digital%20Games.pdf) (summary only) |

## 4. Drew's corrections, as rules

| Date | Their words | Rule | Where |
| --- | --- | --- | --- |
| Dec 22 | "you should be punished for making mistakes, but if you do it right, its a seamless professional flowstate on the mountain." | The test for every row above | mountain mindset |
| Dec 22 | "applying the high skill of the experienced rider streamlined to a player on a screen is our goal" | Help with the hard hands, not with the decision | #790 |
| Dec 22 | "Realistic is the only one i really ride." | Tune Realistic; leave Arcade as it was | #790 |
| Dec 22 | "You don't want it to feel too hard, you don't want it to feel too easy. It's got to be a sweet spot." | Offer a number to move, not a yes or no | #790 |
| Dec 22 | "it's like you're locked in place" | Some late control, always | #790 |
| Dec 21 | "You shouldn't be able to hold a jump forever" | Holding costs something | #686 |
| Dec 22 | "a 50/50 to the side is pretty easily recoverable, but a switch tail slide that you lose your balance on wrong may have more consequences" | The cost depends on the trick and the side | #771 |
| Dec 22 | "i think ride away most times" | Falling off a rail is not the usual ending | #771 |
| Dec 23 | "sometimes you wanna butter and glide, and sometimes you wanna dig hard into the edge like your life depends on it." | One control, the whole range from light to deep | #833 |
| Dec 23 | "my instinct is to wanna pull the trigger almost all the way then play with the pulsing 80-100% being the control." | Put the fine control where the finger already rests | #833 |
| Dec 23 | "when you try to turn with the stick and the r2l2 it cancels eachother out and nothing happens." | Two inputs add up or one wins; never zero | #833 |
| Dec 23 | "it should be more fluid and follow the same rules for the leaning and body weight shifting" | One weight rule across moves | #849 |
| Dec 23 | "balance is harder, the harder the skill youre attempting" | Difficulty from one number | #842 |
| Dec 29 | After riding a trigger that held the board across in the air: "should keep rotating the board with the r2 l2 hold" | Held to the end, a trigger in the air keeps turning him; part way it holds the board there | #849 |
| Dec 30 | "i want to be able to use the left and right triggers to go left and right, and i as the rider have to balance and land correctly or fall off the rail" | On a rail the triggers turn him with no stop and no help back; the balance and the landing are the skill | #1021 |
| Dec 30 | "this would allow the user to spin on their board. but careful cause easy to catch an edge like that" | On the snow a second button makes the triggers a spin; the edge is the danger | #1023 |
| Dec 30 | After riding it: "i can be going full speed and turn the board sideways and maintain my speed" | A board across always costs speed, by how far it is tipped | #1023 |
| Dec 30 | "the ankles need to be bent at an angle away from the hill or else you eat shit hard like that" | Across, flat is not safe: only the edge up the hill holds him | #1023 |
| Dec 30 | "letting go of O shouldnt straighten you out perfectlty, you should eat it if you dont let go at the right time" | Letting a button go is a landing, judged as it is, never a free way out | #1023 |
| Dec 30 | "harder you point your toes up the harder you stop or dig in" | One scale from edge to braking, the same with the button held and let go | #1023 |
| Dec 30 | "O is supposed to be more like a buttering on the whole board type of thing" | A turn on the snow builds and runs on; a rail's starts and stops dead | #1023 |
| Dec 30 | "i went sideways and pull back thats what i mean toes to the sky. pulling back doesnt seem to move the balance gauge?" | He leans where the stick points seen from his travel, not from the board; and a gauge moves with the stick, not only with the danger | #1023 |
| Dec 30 | "does it not bite until after you let go of o?" Then "try it with both, toggleable. if you start to bite it should pull you left or right faster" | A bite has to come while the board is there to feel it, about 0.2 s of a spin; and an edge at an angle takes him to the side, not only slower | #1023 |
| Dec 30 | "thats fine if board slides are harder" | Further across and faster round tips faster; the 50-50 stays as it was | #1021 |
| Dec 30 | "spin speed was a little fast. both on rails and in snow. otherwise good." | A full squeeze turns him 0.8 turns a second, not 1 (`GrindTune.Turn`); the rail and the snow share the number, so they stay one pace | #1021, #1023 |
| Dec 31 | "the riders body should have a realistic delay on the force it takes to move across the snow." | A body has a limit on how hard it can be pushed: the further it goes the longer it takes, and the turn waits for it, slow or fast, stick or keys | #1073 |
| Dec 23 | "it should be CLEAR if you go to one side you crash, more rumble more lean more arm wobble etc." | Warn before every fall | #860 |

Also: rails may now be a little too easy (a note on #771, Dec 23, passed on in someone else's wording). Skating by itself (#886) and sprint without stamina (#885) are Drew's asks too, but the cards put them in other words.

## 5. Testing a feel change

**Without riding, cheapest first**

| Check | What it tells you | What it can't |
| --- | --- | --- |
| Golden traces (`TraceStepTests`, `TraceEnvelopeTests`; `docs/dev/testing.md`) | Nothing else moved: each step within 1e-9, 30 s rides within a band. 12 traces: brake, carve, crash, jump, moguls | They ride the older Classic feel. **None has a press, a rail or the triggers**, so green says nothing about those |
| Measure tables: `dotnet test dotnet/SnowboardAnywhere.Sim.Tests --filter "FullyQualifiedName~EdgeShiftMeasure" --logger "console;verbosity=detailed"` | Milliseconds and metres, before and after. Also `SwingMeasure`, `SwingFeel`, `FlipMeasure` | Whether it is better |
| Slow, shaky hands (`SwingHands.cs`, `BalanceHands.cs`) | A person could do it. With the stick 0.25 s late, 9 of 9 rail wobbles were saved (PR #861) | Whether they would enjoy it |
| Riding quality (`RidingQualityTests`, `LandingCatchTests`, `GrindTests`, `TippingTests`) | Share of clean turns, landings, and why each fall happened | Taste |
| Headless ride in the game (`RideCheck`, `docs/dev/testing.md`) | It works in the real game on a real pack | Timing in the hand |
| Drew's input log (`-inputLog`) | What their thumbs really do, against what the code expects | What they wanted |

**Numbers to compare, every time:** ms from input to first movement and to 90% there; metres to stop from 15 m/s; a 1 m and a 2 m dodge at 5, 15 and 25 m/s; ice beside groomed; warning time before each kind of fall; falls per hundred tries with slow hands. Best place to start a new table: warning time, which nothing measures for washout or edge catch.

**Only a ride can tell:** weight, snap, whether a fall felt fair, whether help is noticed, tired fingers, rumble strength, flow from one feature to the next, and whether it is fun. Give Drew one change at a time, a place to try it, the knob to move, and one question. Ask for a ride on the old number too.

## Budgets and numbers

| What | Today | Where from |
| --- | --- | --- |
| One sim step | 8.3 ms of ride time (120 a second); its cost on a PC was not timed here | `R/Tuning.cs:14` |
| Felt as instant | Under about 100 ms from press to movement | [Often quoted](https://gamejuice.pages.dev/articles/controls-responsiveness-100ms-rule), weak source (summary only) |
| Edge change, 90% | 375 to 383 ms on groomed for a full swing, 225 to 258 for half, 83 to 100 for 10 degrees; 242 to 267 full with `-edge off` | PR #1074 |
| Weight crosses, then turn reverses, then edge is flat | 242, 250, 258 ms at 15 m/s for a full swing (83, 133, 150 with `-edge off`) | PR #1074 |
| Board swung all the way across | about 0.37 s | `R/BoardPace.cs:17`, PR #836 |
| Trigger decides what you meant | 0.08 s, moving already | `R/Swing.cs:89` |
| Late pop | 0.1 s | `R/AirTune.cs:14` |
| Time to save a rail wobble | 0.35 to 0.4 s of red | PR #861 |
| Time to save a press | 0.3 to 0.9 s of red | PR #861 |
| Time to save a washout | about 0.26 s at 20 m/s, not told to the hand | worked out |

Two rules from these. First movement within one or two frames; the full move may take as long as a body does. Warn at least 0.3 s before a fall (guess, from the rail numbers), because a person needs about 0.25 s to act (the slow hands above use the same).

## Biggest gaps (ranked)

1. **No warning in the hand before an edge goes.** Washout and edge catch show only on the HUD gauge. Rails and presses already do this well, so copy them. No physics change, so the safest first card. The sound toolbox found the same gap.
2. **Rails may be too kind.** One of 12 plain tip-offs falls, and four helps stack before the balance even starts. Turn helps off one at a time, then raise the tip-off numbers (#771, on Drew's answer to question 1).
3. **Spins have no momentum.** Let go and the spin stops (#233).
4. **We don't know what Drew's thumb does.** No stick curve, and a full edge change is now about 125 ms slower than with `-edge off`. One logged ride in trees and moguls answers #849, the curve and lost jump taps together.
5. **No park has rollers to pump.** The pump works on natural shapes and `-pumpTest`; packs have no roller feature yet.

Smaller: shallow edge catches are still partly luck, and no golden trace covers triggers, presses or rails.

## Questions for Drew

1. **How often should a rail throw you?** Answered (Drew, Dec 24): "you should fail if you do it wrong", with a sweet spot, and not so hard that grinding is a chore. Drew rode the park line and never failed a rail, even when balancing badly on purpose. In the code a plain 50-50 tops out at 0.4 and a normal boardslide at 0.9, and a fall needs 1.0, so those cannot fail.
2. **When you let go of the stick mid-spin, should the spin keep going a little?** Answered (Drew, Dec 24): the idea makes sense, so build it as something to try, and settle it by feel on Drew's PC (#233). Starting point: it fades over about a third of a second, and steering back still stops it (guess).
3. **Should good timing over rollers and moguls give you speed, like in the pipe?** Answered yes (Drew, Dec 24): add it, show it clearly in the body (the knees) in the pipe and on rollers even when he does it by himself, and set jumps and speeds by the pump he really gets. A small pump by itself, a bit more for good timing, and on the whole mountain, not only in the park. Card FEAT-868.

## Not checked

- Nothing was ridden, built or run for this file. Measured numbers come from the PRs named; "worked out" ones are sums from the code. Causes in section 1 are likely, not proven.
- No web page could be opened from here, so sources are search summaries. No measured source was found for the 100 ms rule.
- What a tap under 0.06 s does was read in code, not tried.
- (889) and (888) were read as patches and will move when they merge.
- The other two repos could not be read here, so any words of Drew's on cards there are missing.
- Skis were left out.
