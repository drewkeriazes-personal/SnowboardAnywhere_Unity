---
name: level-design-toolbox
description: The proper names of proven level design techniques (park lines, speed and spacing, signs and sightlines, landmarks, side lines, challenges), each with what Snowboard Anywhere does today, whether it fits and why, its cost and a source, plus the steps, corrections and numbers behind the park work. Load it when a card places something on the mountain or gives the player a reason to ride somewhere (park, jump line, sign, gate, landmark, trial, goal), before the plan is written.
---

# Level design toolbox

**Notices first:** the line ahead.
**Always asks:** can the player see it in time to act?

The mountain is real map data, so nobody shapes it by hand. Level design here is choosing where things stand, what they tell the rider, and which lines get a reason to be ridden. Name the two or three rows that matter in `Decisions:` and say why. Do not use them all.

Read elsewhere, not repeated here: how a park is generated, tested and matched to a run is in MapPacker's `pipeline-toolbox` > Runs, routes and parks ("Park layout as data", "Generate and test", "Record linkage"). Late-jump forgiveness and what an agent can see are in `gamedev-toolbox` > AI and world ("Coyote time", "Perception"). How a sign or gate is built is in the modeling toolbox.

Paths: `G/` is `unity/Assets/Game/`, `S/` is `unity/Packages/com.snowboardanywhere.sim/Runtime/`, both read at 9dcbe5f8 (Dec 23). `M/` is MapPacker, read at af89881 (Dec 23), which includes PR #505. Card numbers are SnowboardAnywhere_Unity unless they start with MP.

## 1. Start from what rides wrong

| What you notice | Usually means | Look up |
| --- | --- | --- |
| You have to brake between features | Each one was placed or sized alone, not for the speed the last one gives | Flow line |
| You fly past the landing, or drop short of it | The jump is built for a speed riders do not arrive with | Landing band; Flow line |
| A clean-looking landing still hurts | The landing is too flat for that height | Equivalent fall height |
| The snow between features is bumpy | Raw map bumps come through under what was built | Step 5 |
| You see the next feature too late to line up | Nothing marks it from the last landing | Affordance and signifier; Sightline check |
| You read the sign when it is too late to use it | It stands at the feature, not where the choice is made | Decision distance |
| You take the wrong run at a split | Nothing tells you before the split | Decision distance |
| A sign or gate is there but you never notice it | A roll or trees hide it, or too much stands near it | Sightline check; Threshold |
| The start of a run feels like nothing | No clear "it begins here" | Threshold |
| A beginner park has scary jumps | Size came from what fits the hill, not from who rides it | Progression and ramp |
| Two parks feel the same | One recipe, no named parts and no choice inside them | Section course |
| Long dead stretches, or features that rush you | Spacing was set in metres and nobody looked at seconds | Rhythm |
| A harder line is not worth the risk | Nothing pays for it | Side lines, risk and reward |
| You ride the same three runs every time | The rest of the resort gives no reason to go | Terrain-mined challenges |
| You feel lost on a big mountain | No tall, known thing to steer by | Landmark |
| "That is not my resort" | A thing was invented, moved, scaled or tidied away | Photo match; Step 1 |

## 2. The steps that worked

Used on the parks at Vail, Breckenridge and 3 Kings (Park City). Many things changed together, so no single step is proven to be the cause.

| # | Step | Used in | How to check it |
| --- | --- | --- | --- |
| 1 | Write down what is known and what is a guess: where the park is, what stood there, which season | the `sources` and `note` in `M/resorts/vail/parks.json`; `found` on 3 Kings | Someone can tell a fact from a guess without asking. Vail's lineup says it is "a typical one", not a given day's |
| 2 | Say who the line is for in one sentence, before any numbers | 3 Kings: one big main line, a smaller, friendlier one beside it (MP #485) | The biggest feature matches that rider |
| 3 | Lay it from the top down: a feature's speed comes from the one above | `M/pipeline/park_gen.py:113` | Move one feature, then check everything below it again |
| 4 | Fit each jump to the speed riders bring, not the other way round | #804 | Ride it pointed, with setup turns, and with a light speed check |
| 5 | Groom the lane smooth before building on it | #835: push from bumps went from 0.31-0.41 g to 0.06-0.11 g | `ParkSmoothTests` prints it |
| 6 | Stand on each landing and look for the next feature, in sun and in flat light | asked for on #791, folded into #241 | A still from each landing; the next thing can be pointed at |
| 7 | Put each sign where the rider still sets his speed, then size the letters for that distance | #811 | Letter height in pixels is about 800 x metres high / metres away (1080p, chase camera) |
| 8 | Ride the whole line in one go, not feature by feature | `ParkFlowTests`, all three packs. The park check rides each jump alone | Both pass. The remade 3 Kings has only the check on record (PR MP #505 says so) |
| 9 | Hide a good hand-made answer and see what the rule makes | Vail and Breckenridge (MP #485). It found two faults: no park at Golden Peak, Medium jumps in a beginner park | Put the two side by side and explain every difference |
| 10 | One real place first, then the rest | 3 Kings before any other park. #882 plans the same: Born Free at Cub's Way | Drew has ridden or seen the one before it spreads |
| 11 | Keep what makes it this mountain. Take out only what blocks the line | trees at 3 Kings: three came out, the rest stay (MP #505) | Count what was removed |
| 12 | When it rides wrong, change the rule, not one resort's file | MP #485 > "If it goes wrong" | The next resort gets the fix too |

## 3. The terms

**Cost** is what a row adds. "Load" means once at start-up. A source marked (summary only) was read as a search summary, because pages could not be opened from here.

### The line

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Flow line (linking) | Each feature hands you to the next at the right speed and place | Jumps: yes. Each is fitted to the arrival speed off the one above (`S/Terrain/JumpLine.cs:127`). Rails and boxes: by room only | **use.** Extend it to jump-to-rail and rail-to-jump: the check does not grind, so nothing proves the speed there. A whole-line ride inside the check was tried and dropped (#824): it failed to catch the fault it was built for | A test, no frame cost | [IMBA Canada: trail flow](https://imbacanada.com/trail-flow/); [SAM: the art of the park](https://www.saminfo.com/archives/2009-2000/2006/november-2006/the-art-of-the-park-1) (both summary only) |
| Landing band (sweet spot) | The slowest and fastest speeds that still land well | `LeastSpeed` to `MostSpeed` (`S/Terrain/JumpShape.cs:183`). The sign and the SHORT / GOOD / LONG gauge both read it | **use:** one band behind the build, the sign and the gauge. Big air scoring (#252) should read it too, never a second set of numbers. A wide band is what makes a mistake a cost, not a coin toss | None | [Timberline: jump zones](https://timberlinelodge.com/mountain/safety/terrain-park-safety/) (summary only) |
| Equivalent fall height | Rate a landing by the drop onto flat ground that would hit as hard | Aims for no harder than 2 m when pointed (`S/Terrain/JumpFit.cs:23`). Where nothing fits, the nearest shape stands. In play, past 4 m is sketchy and past 8 m is a fall | **use** as the one number for "fair" on any landing. Reuse it for player-placed jumps (#238) and to grade natural drops (#249) | None once built | [McNeil et al.](https://arxiv.org/abs/1611.04448) (summary only; no agreed limit found) |
| Run-in and run-out | Clear ground to set your speed before, and to ride away after | 60 m first run-in, 30 m between, on the test line (`S/Terrain/JumpLine.cs:14`). Generated parks leave 20 m (main) or 30 m (small) after a feature, and 25 m at the bottom (`M/pipeline/park_gen.py:45,61,64`) | **use.** #238 should show these zones as the footprint, not only the jump | None | [Timberline: approach, take-off, maneuver, landing](https://timberlinelodge.com/mountain/safety/terrain-park-safety/) (summary only) |
| Progression and ramp | Go up one size at a time; raise the challenge, ease off, raise it again | Size ovals on signs. New in MP #505: novice and easy runs get Small jumps only (`M/pipeline/park_gen.py:67`), the rest take the biggest that fits, up to four | **use.** Cap by who rides it first, by the hill second. For goals, order by measured pitch and drop, since each resort sets its own trail colours. Never reshape the hill to make a ramp | None | [WinSport size sign](https://www.winsport.ca/assets/images/Safety/10469_S-M-L-XL-sign_11x17.pdf), [sawtooth difficulty](https://bugnet.io/blog/difficulty-curves-how-to-get-them-right) (both summary only) |
| Section course (slopestyle) | A line made of named parts, some rails and some jumps, each with a choice. Olympic courses: at least six parts, three of them jumps | Lines are data; the game does not know a "section". 3 Kings' main line is four Larges, then three rails and boxes, one choice each. Vail and Breckenridge have two rail lines side by side | **use** for judged runs (#252): name the parts and score variety. Put an easy and a hard feature side by side (wide box beside a kinked rail), so one part serves two riders. The hill still decides where jumps go | Some layout work; more rails to draw | [NBC: slopestyle format](https://nbcolympics.com/post/233191) (summary only) |
| Rhythm | Things to do come on a steady beat, then the beat breaks | Spaced in metres. My sums from pointed speeds, start to start: Vail's small jumps about 2.5 to 3.5 s, its big ones 4.5 to 6.5 s, 3 Kings' Larges about 6 to 9 s. Vail also has 378 m with nothing, on purpose: that stretch is a narrow track through aspens (`note` in its file) | **measure.** Print seconds between features for every line, set them beside a line Drew likes, then pick a target. No source gives a number for snow, so do not invent one | A line in a test printout | [Magnopus: race tracks](https://www.magnopus.com/blog/the-art-of-designing-a-memorable-race-track) (summary only; racing, not snow) |

### Reading it in time

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Affordance and signifier | The shape says what you can do; a mark says where. A mark means one thing everywhere | Parks: pink flags at lip corners, orange posts with a disc for rails, sprayed dye on lips and run-ups (`G/Props/ParkFurniture.cs:95,131`, `S/Terrain/JibShape.cs:50`) | **use** in parks. Keep park marks out of natural snow: there the snow's shape is the sign, and #249 marks a drop on the map, not with paint. Players push back on paint nobody real would have put there | Small: shared park mesh and terrain shader | [Yellow paint debate](https://en.wikipedia.org/wiki/Yellow_paint_debate), [visual guidance](https://gamedeveloper.com/design/6-elements-of-visual-guidance) (both summary only) |
| Decision distance | Room for a sign = time to read, plus time to decide, plus time to move, all times speed | Jump signs: 14 m below the start of the line, later ones leave 1.5 s where the gap allows (`G/Props/ParkSignPlan.cs:30-34`). None at run splits | **use,** the core rule for #882. Its target is arrow from 40 m, name from 20 m at 40 km/h: 3.6 s and 1.8 s. Someone at 60 km/h gets a third less. Place by seconds, and say the most useful thing first: arrow and colour, symbol, name | Load only. #882 allows 0.3 ms and 20 draw calls | [NCHRP: reading, decision and maneuver distance](https://nap.nationalacademies.org/read/14396/chapter/38) (summary only; road drivers) |
| Sightline check (line of sight, viewshed) | March from the eye to the thing and see if the ground gets in the way | Written twice for other jobs (`S/Gameplay/Outrun.cs:293`, `G/UI/AttractGhosts.cs:225`). No sign, gate or park uses one, and neither copy sees trees | **use:** make one shared helper, add trees, and test every sign and gate from the approach. A lip hiding its own landing is normal and real; the sign and gauge cover that. Flag only a *next feature* or a *sign* that is hidden | Load or test time. Nothing per frame | [Viewshed analysis](https://en.wikipedia.org/wiki/Viewshed_analysis) (summary only) |
| Threshold and empty space | A frame you pass through that says "it starts here", with room round it so it stands out | Park gate (`G/Props/ParkFurniture.cs:196`) and Back Bowls sign: strong. Trial gate: two thin poles and a banner, up to 10 standing within 900 m (`G/Props/TrialGates.cs:18-19`) | **use** for #883, with #254 clearing the other gates during a run. Judge it from 100 m (guess) in sun, flat light and storm. Keep the snow beyond it visible: the first turn is part of the start | #883 swaps 7 draws a sign for one mesh plus text (its estimate) | [Level breakdown: a gate as focus](https://www.gamedeveloper.com/design/level-design-breakdown-ghost-of-tsushima-gameplay-trailer) (summary only) |

### The mountain

| Term | What | Ours today | Fit | Cost | Source |
| --- | --- | --- | --- | --- | --- |
| Landmark ("weenie") | A tall, clear thing seen from far off that pulls you and tells you where you are | Peak names on the horizon (`G/UI/Hud/HorizonPick.cs:42-47`). One built kind, the gateway, in one resort (`G/Props/Landmarks.cs:65`) | **use** real ones: lift tops, lodges, named peaks, a famous sign. Next are carded: Imperial (#226), Lone Peak (#225). A made-up tower fails "is it real" | One small model each | [A taxonomy of weenies](https://gamedeveloper.com/design/a-taxonomy-of-weenies-the-landmarks-that-define-i-ghost-of-tsushima-i-) (summary only) |
| Photo match from the same spot | Stand the camera where a real photo was taken and compare | Spots for Vail, Breckenridge and Big Sky (`docs/compare/<resort>/`), used for terrain and forest. The Back Bowls sign was placed from Drew's photo (`M/resorts/vail/landmarks.json`) | **use** for anything placed: sign, gate, park. It is the only test of "someone who rides there would know it". Without a photo, write "estimate". Photos are for looking at, never for textures | A still, no frame cost | our own; #882 |
| Side lines, risk and reward | A clear main way, with side ways that ask more and pay more, both visible before you choose | The run is the main way. Worn tree lines with side hits are the side ways (`S/Terrain/TreeLines.cs:101`). Falls cost; nothing pays | **use:** carve nothing, the mountain has the lines. Pay by drop, pitch and variety (#249, #252) and show the cost first, so a crash is earned | Load; needs the score (#231) | [Ten principles, part 2](https://gamedeveloper.com/design/ten-principles-of-good-level-design-part-2-) (summary only) |
| Terrain-mined challenges | Search height, trees and runs for the biggest drop, steepest pitch, longest tree run, and make each a goal | Not built. The run card keeps your best drop and air (`S/Gameplay/RunStats.cs:119-120`), but nothing searches the map | **use:** the engine for #249, and what a hand-built game can't copy. Reject a find with no way in, no landing or no way out, using equivalent fall height and a test ride. Critics said Steep's big mountain lacked direction | Once per resort, in the pack or at load | [Steep](https://en.wikipedia.org/wiki/Steep_(video_game)) (summary only); method is our own |
| Point of interest density | How often you meet something worth noticing. The Witcher 3 team aimed for every 40 seconds | Not measured | **measure, and never fill a quota.** Map the empty stretches of each resort first. That game's own developer said one map was overcrowded. On snow, quiet is part of it | A script | [40 second rule](https://www.tweaktown.com/news/59420/witcher-3s-40-second-rule-kept-players-engaged/index.html), [overcrowded map](https://www.nintendolife.com/news/2022/07/witcher-3-dev-admits-he-overcrowded-one-map-with-too-many-points-of-interest) (both summary only) |
| Medal tiers | Several target times on one course, so a finished run is worth another | Best time and ghost per course, bests per named run. No tiers | **use** for trials and goals. Base them on a time someone really rode, per course, never one formula for all. Trackmania's top medal is the author's own time; ours could be Drew's (guess) | Small data per course | [Trackmania campaign](https://doc.trackmania.com/play/what-is-a-seasonal-campaign/) (summary only) |
| Fall map | Colour the map by where falls happen, or where they could | Each fall is logged with cause and place (`S/Gameplay/FallLog.cs:7`). Nothing draws it | **measure** small: Drew's own falls and lines on a park plan, on his PC, plus simulated riders at many speeds. Skip crowd tracking until there are testers | A tool, nothing in the game | [Metrics without players](https://www.kmjn.org/publications/Metrics_IDP11.pdf) (summary only) |

### Skip, and why

| Term | What | Ours today | Why skip | Back on the table when | Source |
| --- | --- | --- | --- | --- | --- |
| Breadcrumb trail | Coins or floating arrows that lead you along | Light beacons in a trial only (`G/Props/TrialRoute.cs:68-69`) | **skip** on open snow: it breaks "is it real" and turns riding into pickup. Real crumbs are fine: tracks, tree lines, signs | the arcade mode (#795) | [Unity: guiding players](https://unity.com/blog/level-design-basics) (summary only) |
| Reshaping the hill for pacing | Add rolls or widen a run so tense and calm alternate | Never done. Grooming a park lane moves snow 5 to 30 cm (#834) | **skip:** a local would know. Real runs already alternate, so choose runs with contrast for trials instead | never for real resorts | our own; the mindset's second question |
| Scaling up the world | Racing games are said to build about a third bigger than life so speed reads well | Real size. #882 asks about signs up to 1.5 times real | **skip** for terrain, runs and jumps. Allow it for the letters on a sign, and say so | Drew asks for it | racing design notes in a search summary; page not pinned down |
| Gated slalom | Tight gates that dictate the line | Trials use a loose corridor: checkpoints every 150 m, taken within 35 m, off course past 50 m (`S/Gameplay/Courses.cs:34`, `S/Gameplay/TimeTrial.cs:66-67`) | **skip** in the normal trial: finding your own line is the skill, and tight gates take it away. Breckenridge's real banked slalom is left out for now | a race challenge of its own | [Racing track design](https://gamedeveloper.com/design/a-rational-approach-to-racing-game-track-design) (summary only) |
| Transfers, hips, quarterpipes, wall rides | Features you hit at an angle, to change direction | None built. Jumps and rails are straight; the pipe is the one curved feature | **skip for now:** the grind and the jump fit both assume a straight line, so each is new physics, not layout. Do sections with the parts we have first | #252 has been ridden and feels samey | [NBC: course with transfer jump and twin quarterpipes](https://www.nbcolympics.com/news/scope-out-olympic-snowboard-slopestyle-course-genting-snow-park) (summary only) |

## 4. Drew's corrections, as rules

| Date | His words | Rule | Where |
| --- | --- | --- | --- |
| Dec 21 | "very hard to see the actual ramps ... paint the snow like they do in competitions ... the snow feels super flat" | Mark the edge that matters, the way real crews do | #755 |
| Dec 22 | "It was kind of hard to tell or see where the next rail or box or jump was going to be." | From every landing, the next feature must read | #791 |
| Dec 22 | "Are they supposed to be one large structure? Or two ramps. One takeoff and one landing ramp." | Look up how the real one is laid out before placing or polishing | #798 |
| Dec 22 | "the signs are unreadable at the base of the ramp. move them up to where the rider starts." | A sign goes where the choice is made | #811 |
| Dec 22 | "Make the speed something i can see on screen and use like in a racing game. it plays a big factor in control." | If speed decides it, show the speed | #811 |
| Dec 22 | "some times i jump to get on them from the ramp, and i land 70 % through the rail or box. also shouldnt there be more variety" | Fit length to arrival speed, and mix shapes and widths | #810 |
| PR opened Dec 23 | "overshooting is very easy. its hard not to hit a ramp at 35+ mph unless youre braking up to it", "you should be able to flow without braking too right?" | A good line needs no brake | #804 |
| Dec 22 | "You don't want it to feel too hard, you don't want it to feel too easy. It's got to be a sweet spot." | Give a band, not a single right speed | #239, #771 |
| Dec 22 | "Realistic is the only one i really ride." | Tune for Realistic. It settles his "Tony Hawk" remark the same day: playful, but in Realistic | #790 |
| Dec 22 | "you should be punished for making mistakes, but if you do it right, its a seamless professional flowstate on the mountain." | Right is smooth, wrong costs, and you can tell which it was | #790 |
| Dec 22 | "how to find the fun things in the game" | Fun nobody finds does not count | #819 |
| Dec 23 | "overall pass grade. the transition zones could be a little more smoothed out. kinda bumpy. the ramps are a little bumpy too." | The snow between features is part of the design | #834 |
| Dec 23 | "let the tree be in the park or if it blocks a line get rid of it", then "tree in park as a feature not a bug" (passed on to the card by another session) | Leave the mountain in the park | MP #495 |

The "pass grade" was for the first 3 Kings lineup. MP #505 remade it, and I found no note of a ride since.

## 5. Budgets and numbers

| What | Number | Where |
| --- | --- | --- |
| Lip to landing crown: Small, Medium, Large | 5.5, 11, 18 m, before fitting to the hill | `S/Terrain/JumpSpec.cs:54-74` |
| Whole jump, run-in to run-out | Small 14 to 46 m, Medium 33 to 59, Large 40 to 64 | `docs/dev/park.md` (before 3 Kings was remade) |
| Rails and boxes by level | small 3 to 7.3 m, medium 6 to 9, large 8.5 to 15 | MP #485, #490 |
| Generator puts jumps where | the hill falls 7 deg or more over 40 m. Its own rule, not a law: the game can build a Small down to about 5 deg, a Large to about 3.5 | `M/pipeline/park_gen.py:37-38` |
| Two lines side by side | 16 m apart, on a run at least 36 m wide | same, `:34-35` |
| Trees cleared in a generated park | within 4 m of a line, 8 m of a Medium or Large | `M/pipeline/park_trees.py:20-21` |
| Speed gauge appears | within 85 m of the lip | `S/Terrain/JumpAhead.cs:16` |
| Park entrance | 10 m wide, about 20 m down | `G/Props/ParkEdge.cs:31` |
| Remade 3 Kings | 16 features: 8 jumps, 8 rails and boxes | `M/resorts/park-city-mountain/parks.json` |

**Metres covered while someone reads:** at 25, 40 and 60 km/h, 3 seconds is 21, 33 and 50 m; 5 seconds is 35, 56 and 83 m.

**No number exists** for seconds between features, distance of a run sign above a split (no photo found, #882), goals per zone, or draw cost of a whole park's signs. #249's "at least 30 goals" is a card target, not a finding. Do not invent the rest: measure and write it here. Frame limits are in the modeling toolbox.

## Biggest gaps

1. **Nothing says what is worth riding (#249, #819).** The resorts are large and real, but there are no goals, no pay for a harder line and no list of the best drops and tree runs. Search the terrain we own and offer what it finds.
2. **No signs before a split, and no proof any sign can be seen (#882, #883).** Place by seconds, then test each from the approach with one shared line-of-sight helper that knows about trees.
3. **Parks flow but give little choice (#252).** Mostly one feature at a time, and nothing is scored. Name the sections, put easy beside hard, pay for variety.
4. **Rails are placed, not proven.** Jumps are ridden at real speeds; the park check only builds rails and boxes. Getting from a jump to a rail, and back, needs the same test.
5. **Only one built landmark, in one resort.** Two more are carded (#225, #226).

## Questions for Drew

1. Which real run or park line has the best rhythm you know, one we could time and copy the beat from?
2. When you ride a resort in the game, what should pull you off your usual run: a big drop, a tree line, a view, or a time to beat?
3. When we don't know where a real sign stood, should we put one where it helps, or leave it out?

## Not checked

- No ride, no still, no game run: nothing here says how anything feels.
- No source page was opened. Every outside source is a search summary.
- The seconds in Rhythm are sums from start-to-start distance and pointed or sign speeds in PR #804 and #835. Vail's are from before the snow was smoothed. Rough guides, not measurements.
- `docs/research/park.md` is not in the Unity repo at this commit; `docs/dev/park.md` was used.
- Unity `main` has moved on to 8b127b54. Of the files cited here only `RunStats.cs` changed, so its line numbers may be off.
- How many signs, goals or landmarks any rule would make at a real resort: no pack was opened.
