# Game guide

Everything the game does, for players and for the agents and developers who change it. The short version is the [README](../README.md); installing is [PLAY.md](../PLAY.md). How each system is built is on its page under [dev/](developer-guide.md). Things only the browser game had (its dev server, browser cache settings, Chrome's DualSense extras, `npm run get` and `npm run host`) are in the [TS repo's README](https://github.com/drewkeriazes-personal/SnowboardAnywhere/blob/main/README.md).

## The mountain

Real mountains rebuilt at 1:1 from public data: lidar terrain, real trees, and the actual lifts, runs and buildings from OpenStreetMap. The published resorts are Vail, Breckenridge and Big Sky.

RIDE plays in the full resort: the production terrain with its moguls and tree wells, the forest (snow shakes off the trees you brush, and after new snow the trees near you let go of theirs in a gust or the midday sun, now and then right on you), the sky and its weather, the lifts and their lift lines, the buildings, roads and bridges (you can ride the bridge decks), SLOW signs, landmarks and the boundary rope, the board's spray and tracks, the rider's body, the ride sounds (powder is nearly silent, a groomer a soft crunch, ice a hard, hollow scrape; a carve slices, a brake rushes and dies off, and a landing thumps to its size and its snow; in the trees your own sounds get a short, dark echo off the trunks, hushed on powder and brighter on ice; the open stays dry) and the music.

1. **People.** Skier pairs stand chatting on the runs (sometimes right in the middle) and snowboarders sit taking in the view, the same people in the same places as in the browser game. Ride into one and you crash, as into a tree.
2. **Other riders.** With Settings > Map and world > Other riders on (off by default), skiers and snowboarders ride the runs around you, few on the blacks and crowds on the greens at the base. They turn and brake like real riders (no sharper than a 40 degree lean, at cruising speeds), leave ski lines or a board's trench near you, and ease aside to give way to you; run into one and it counts: a touch brushes you past, a harder one knocks you off your speed, and straight into one 25 km/h faster than they ride puts you both down, and they slide, get up and ride on. One who runs into you from behind falls alone. Nobody falls on Arcade, in a time trial, in Outrun or on a park's jumps, where it is a hard knock at most. They ride the lifts too: a share of the chairs and gondola cabins going up carry riders, more on the lifts at the base, never on your own chair. In the terrain parks some wait at the top of a line and ride its jumps one at a time, with grabs, spins and now and then a flip, the hard ones on big jumps and rare; they go round one they would not land, or while you are on the landing. They dress like a real lift line, mostly dark and earth colours with a few loud jackets, some in beanies, and the park has its own look. Settings > Map and world > Rider density picks Few, Normal or Busy (twice Normal, up to 80 around you). With the crowd on, the HUD adds a row under the stats: `riders <live>/<target> drawn <n>`.
   **Drew, Kyle and Max** are three friends who ride this mountain much faster than the crowd, and are out there with Other riders on or off. Now and then, about every eight minutes of riding, one of them, or two or three racing each other, comes down behind you, or waits at the side and drops in as you pass. You hear the edge and a whistle first, and the HUD says which side. They go by close on the tighter side, and some cut across in front and throw snow at you. Keep up and they race you to the bottom. Drew carves hard and takes the fast line, Kyle is heavy and goes straight, Max plays: short turns, slashes and pops. Hold your line, or your rhythm from side to side, and they miss you, or go down themselves. Swerve into one and it is a shove that costs you speed; swerve into one hard and you both go down. They keep out of time trials, challenges and Outrun. Settings > Map and world > Drew, Kyle and Max switches them off.
3. **SLOW banners**, yellow mesh strung between poles in staggered rows, stand across green and blue runs where they merge into another run or come into the base area (never on blacks, never up high). Slow down and weave between them: the poles are solid, the mesh is not.
4. **The boundary rope.** An orange rope on posts marks the resort's outer edge. You can duck it, but about one time in 30 the yeti wakes behind you (Settings > Map and world > Yeti makes it more often).
5. **Lift signs.** Each lift's name sign floats over its loading point, seen through the mountain from up to 1.5 km; the one you can board pulses (Settings > Lift markers).
6. **Peak names.** The names of peaks and towns stand on the horizon where nothing hides them (Settings > Peak names; hidden in a storm), five peaks at most on the quiet HUD.
7. **Landmarks** (Vail's Back Bowls gateway) show as gold diamonds with their names on the full map and the minimap.
8. **Trail signs.** Wooden posts with a blue panel for each run: an arrow for the way it goes, its name and its symbol (green circle, blue square, black diamond, two diamonds with EX in them for extreme terrain), and an orange GROOMED tag. A terrain park has an orange oval, after its symbol if it has one. In Europe they are white, as in the Alps: the arrow sits in a block of the run's colour (green, blue, red or black). They stand before a split, in time to choose. A sign at the top of a lift also names the bowls, glades and parks you can ride down into from there, with the arrow the way you set off; one you would have to hike or climb to is never on a sign. They are up at every resort, wherever the map has a named run; their places are worked out, not surveyed. Cross-country, touring and sled trails have none.
9. **Unload signs.** Near the top of every chairlift, signs facing the chair say when to get ready, when to lift your tips and where to get off: yellow with words in North America, blue discs in Europe, white squares in Japan. Just past some tops, a disc on a bamboo pole has a handwritten note from ski patrol: a hike, a run they like, the rope, or a joke.

Not yet in the Unity build: the storm piling up new snow as you ride, and touch controls.

## Modes

Picked on the main menu's cards or in Esc > Mode.

### Free ride

Drops you at the resort's start, which the menu names (Vail's is just above the Legendary Back Bowls arch), or at your map drop-in.

### Time trial

1. You start just above the start gate of the course nearest the resort's start. The clock starts as you cross the start gate's line, with a big GO.
2. Where courses share a start, see-through lanes fork to a gate per course and the panel says which way is which.
3. The start and finish gates stand; courses finishing near each other share one finish sign. Walls mark the course's 50 m off-course limit, and light columns mark the finish and the next checkpoint.
4. With Settings > Gameplay > Time trials on, the gates stand in every mode, and T takes you to the nearest course start.
5. Best times and ghosts are kept for each Jump height, so Realistic and Arcade runs never race each other; changing it mid-run cancels the run. Arcade's glade-assisted bests are kept apart from unassisted ones.

**The ghost.** Your best run rides alongside as a ghost, in the style picked in Settings > Gameplay > Time trial > Ghost style. Each leaves a trail that fans out as a cone off its board:

| Style | Look |
| --- | --- |
| Ice (default) | glazes an icy path and throws snow spray |
| Heavenly | stands in a pillar of light with sparkles; a gold trail that fades over 8 s |
| Fire | flames, embers and a flickering light on the snow; its path burns for a second behind it |
| Shadow | a pool of darkness, a bank of dark smoke and a dark trail that fades over 8 s (a saved Smoke loads as Shadow) |

**Speed and Challenge.** Settings > Gameplay > Time trial > Time trial mode picks how you race. In **Speed** (the default) the trails are looks only (Fire's path lies on unmelted snow) and you race the plain mountain. In **Challenge** the ghost's path changes your ride for the run:

1. Ice's path is fast with little grip, between 0.5 m snow banks that build behind the ghost. They are solid snow you ride like a luge run: they turn your board along the run and never launch it. Come in hard and you ride over and drop off the far side.
2. Heavenly's gold line pushes you along.
3. Fire burns its path down to bare soil, rock and grass that lasts the run, slows you and scrapes like rock.

Shadow has no ability: it rides as in Speed, with bests of its own.

Challenge bests are kept for each style, apart from your Speed bests, and the start gate and the finish name the mode ("Challenge · Fire ghost"). Until a style has a Challenge best, your Speed best rides as its ghost, so there is a path to ride; its time is not one to beat, and your first finish sets the style's best. On a course with no best at all there is no ghost and no path, and that first finish counts too. Changing the mode mid-run, or the style in Challenge, cancels the run.

The ghost carries a marker over its head (pinned to the screen's edge when it is out of view) with its gap along the course and its speed. The time trial panel shows the live gap (green ahead, red behind, the arrow showing whether it is closing or opening), and a whoosh and a flash mark each pass. Starting or restarting a course that has a ghost clears your old tracks, so you both start on clean snow; Free ride keeps them.

### Outrun

You start at the resort's start with the Abominable on your tail (normal: reach the base). Caught, it eats you. F (L3 on a pad) boosts once the adrenaline bar has filled. The pause menu's Mode page holds Outrun's options.

## Riding

### Jumps and tricks

1. Space charges a jump; let go to jump. Hold W / S while charging for a nollie / ollie, or A / D to wind up a spin (the shoulders coil the other way). Set the trick up on the snow: with no wind-up, a spin started in the air off a jump, a lip or a rail's end turns at under half speed (enough for a 180 off a medium park jump), and off a bump it does nothing. On Arcade a spin needs the wind-up.
2. In the air, W / S (or R1 / L1, Q / Z, with the triggers swinging) flip front / back, if you left the snow on a nollie / ollie; without one they only tip you a little (on Arcade they always flip). You tuck for 0.2 s first, so held on from a nollie / ollie the flip starts at the top of the jump. Both first person cameras turn over with you.
3. Shift grabs in the air. In Realistic, hold it (or Ctrl, the squat alone) to the snow and your legs soak the landing: bigger drops are ridden away and you keep more speed. On straight legs a drop of about 3 m onto the flat is a fall; a park jump at its sign's speed is fine either way, popped or not, but fly far past its landing and it costs speed, then a fall. When one is coming the gauge says GET LOW and the pad beats.
4. In Realistic, bring a spin round to within 20 degrees of straight for a clean landing. Further off costs speed, and past 60 degrees you catch an edge. The message on landing says what went wrong ("Backside 360, sketchy: under-rotated 40 degrees"), the run card counts your rough landings, and the replay names each one.
4. Gameplay > Jump height: Realistic (the default; a full charge clears about knee height, a tap is a small hop) or Arcade (big air, about 2.5 m on a full charge). Kickers, lips and rollers launch you from your speed either way. On Realistic a jump let go just after the lip (0.1 s) still pops.
5. Rocks: on Realistic a rock never launches you. With enough speed and a line that is not too steep you ride up and over it, scraping; otherwise it stops you like a tree. On Arcade a rock is a kicker that sends you from your speed.
6. Glades: on Arcade a baked glade line helps you ride it, with a gentle pull along the line while you head down it and a speed check before a turn too tight for your speed. Steering out of the line is never fought. Realistic rides the line as it is.

### Hard carve

Hold Shift while you steer. The rider drops low, drives the edge in to 80 degrees and lays over with the inside hand dragging, for the tightest turn the board allows (about 3 to 4 m at 22 mph on a groomer, against about 5 m steering normally). Commit first: roll onto the edge, then press.

1. Pressed from flat at speed, or on ice, the edge lags behind the turn, so the tail skids out wide and scrubs speed.
2. Badly overdone (pressed from straight at about 45 mph on a groomer or in tracked-out chop, less on ice) it washes out and you go down on your hip (toeside) or your butt (heelside).
3. Only in deep powder does the board plane instead, a deep surfy turn.
4. Every hard carve slows you, a skidded one more. Steering without Shift is unchanged.

### Presses

Holding Q / Z (a nose or tail press) is a balancing act. A small round level shows above the rider (low in the middle of the view in first person). Its dot is your weight, and it drifts toward the front of the board (up) or the back (down), faster the longer you hold, the faster you go and the bumpier the snow.

1. Keep it in the green with W / S (or the left stick up / down, which is analog).
2. Yellow is close to losing it. The red slice is the way you fall: over the loaded end the board catches. With the dot in it you have about a third of a second to push the stick the other way, while the pad pounds, your arms go round and your rider leans over that end. The other way has no red: the board only drops flat. Under 7 mph a catch only stops you, so there is no red at all.
3. There is no time limit: a long press only needs quicker, finer corrections. Let go any time to end it cleanly.
4. Hold the press key through a trick to land straight into the press ("Backside 360 to nose press").
5. A toast gives the press time and distance, with your best for the resort.
6. Settings > Gameplay > Press balance: Easy, Normal, Hard or Off (the Feel presets set it too).

### Terrain parks

A park starts at the gate with its name on it. Red rope and net mark its sides; you can ride through them. Each jump has a sign up the line from it, where you still set your speed: the line's jumps in order (S, M, L) with this one lit, and the speeds that land it. As you ride at a jump, the gauge round your speed shows what you will have at the lip if you glide on: SHORT, GOOD or LONG. Two blue ticks across the run-in, where a jump has them, are where to drop in from a stop: glide straight from there and you clear it. Each jump is built for its place in the line: drop in at the top, point it or carve between jumps, and you land on the landing with no brake, one after the other. Come in much too fast from far above and you fly past it; one speed check fixes that. A pop flies further, a squat held over the lip shorter. Orange posts stand either side of each rail (thin bar on the disc) and box (broad bar), with blue strokes on the snow in line with it.

**At night** the lamps come on over the runs that are really lit there after dark, parks and all. Set Settings > Time of day to Night to ride under them. A resort with no night riding stays dark.

### Pumping for speed

In Realistic he pumps rollers, side hits and any bump big enough for a body, anywhere on the mountain: his knees fold over the top and stand into the dip after it, and he comes out a little faster. Help him and it is worth more: squat (Shift, or □ / X) as you come over the top, and let go as the snow curves up at you. The wrong way round costs speed, and holding the squat earns nothing.

### The halfpipe

A resort whose pack has a halfpipe builds it in its park (Breckenridge's is in Freeway). It is cut down the hill with a flat floor, two walls that end just short of vertical, a blue line on each lip, and a flat deck with a net along each side. Ride in at the top: the floor runs down from the run above, so there is no start ramp to climb. Or come over the lip from a deck. Your board leaves its track on the walls.

### Swinging the board

In Realistic the left stick is your line and the triggers are the board under you. Settings > Feature flags > **L2 / R2 on snow** picks how they work, at once, mid-run:

1. **Swing + dig** (the default): L2 swings the board to the left, R2 to the right. The faintest touch turns it a degree or two, and a light squeeze skims. You bring the board round at your own pace, a bit over a third of a second for all of it, however fast the finger is, and it is all the way across four fifths of the way down: a plain slide. From there to the end the board stays put and the pull is how hard the edge bites, so squeeze and ease between 80 and 100% to feather your speed; the end digs in and stops you shortest. On a DualSense the trigger stiffens where that starts. Dug in and steered into the turn, it holds tighter than a carve, though not as tight as squat and steer.
2. **Swing**: the same hands, with less at the end of the pull: it brakes as the old brake did and never digs in.
3. **Classic**: L2 brakes and R2 tucks, and the stick's up and down tuck and brake too.

In both swing options:

- **Point downhill:** push the stick forward. Chest and board come round to the way down and he gets going, from a stop, a slide or a traverse; forward and to a side goes between the two. Facing up a hill he can skate (9 degrees or less), forward takes him on up it instead ([Skating](#skating)). Back only sits him back a little. The stick never presses or brakes.
- **Edge to edge:** the stick moves his weight and the board follows it through flat onto the new edge. Flick it for a quick change, ease it for a long flowing one. Small corrections stay quick.
- **Check and stop:** a quick pull let go is a whole speed check: out, and back in line. Held, it is a stop.
- **Stick and trigger together:** the stick is where you go, the trigger is how the board sits. The same way they slash a tighter turn; opposite ways you drift, the board across and your line still going the stick's way. A drift always scrubs off more speed than the carve.
- **Tuck:** squeeze both. Hold them lightly for as long as you like. Going from one to the other does not tuck.
- **Catching an edge:** only if you squat into a hard carve at speed and throw the board against that edge with the stick still held. Let the stick go first and it never catches.
- **Press:** R1 for the nose, L1 for the tail; the stick balances it. Your weight goes on first, then the other end lifts; a tap stays small. In Realistic the stick moves your weight and your weight tips the board, and it gets harder with speed, bumps, powder, ice and how fast you turn it: slow on a groomer anyone can hold one, at 50 mph over bumps only for a moment.
- **Butter:** press, then squeeze a trigger. Let go past half way and the board comes round to a 180; before, it comes back. Hung across for long at high speed it catches.
- **In the air:** L2 turns the board left and R2 right: part way down it comes that far across, stays there while you hold, and goes back in line when you let go. Held to the end it takes you round with it, and keeps turning until you let go. For a fast spin hold jump, then squeeze: your shoulders wind up while the board keeps its line and speed, and the pop lets it go. Pushing the stick well over in the air spins you too. Let go and you come out along your travel, so let go of a 180 past the half and of a 360 a little before it is round. Both at once: no spin. A trigger you were already checking your speed with does not turn you. A spin still held as you land waits for a new squeeze.
- **Flips:** hold R1 (forward) or L1 (backward) with jump on the ramp, keep it held in the air, and let go as you see the snow come round to open up for the landing. Held too long you go over too far and fall. Add L2 or R2 for a cork. Pressed only after the pop it just tips you. The stick pushed up or down after you hold jump loads a flip too; held since the snow it is only the way you were going. A press you ride into the lip stays a press: let it up and press again to flip.
- **Off a lip:** A swing held off a lip comes straight in the air, and eases back in as you land.
- **Spin on the snow** (a trial, on a snowboard): hold ○ (X on the keyboard), then L2 turns the board left and R2 right (1 / 3), all the way round for as long as you hold: deeper is faster, up to 0.8 turns a second. It is a butter on the whole board: the turn builds, and runs on a little (about 30 degrees) once the trigger is up. Your line goes on the way it was. The toast names it ("Surface 180 to switch", "Surface 360").
  - **Pull back to stay on your edge.** You lean where the stick points, seen from the way you are going. Pull it back and you lean up the hill: toes to the sky on heel side, up on your toes on toe side. Hold it there all the way round; the board changes edges by itself as it comes in line. Push forward and you lean down the hill, onto the edge that catches. In line, left and right tip the board as when you ride; across, they do nothing. A light pull is enough. Flat across at speed catches, and on the wrong edge sooner; slow, nothing does.
  - **It brakes by how far you pull.** A light pull smears, a full one is close to the hardest stop.
  - **It pulls you to the side.** With the board at an angle a hard bite slides you off toward the end that points ahead, quicker the harder you pull and the slower you go: hold it about half way round and you cut across the hill. Square across it only stops you. All the way round, the pulls to each side about cancel.
  - **Spin bite** (Settings > Feature flags, at once, mid-run): **Quick**, the default, grabs as soon as you pull back across, mid-spin too. **Soft** takes a third of a second to build, so a quick spin smears past it.
  - **Letting ○ go sets the board down as it is.** In line or switch you ride on; a little crooked with no edge is sketchy and costs speed. Across with the uphill edge set you stop on it, harder the more you pull. Across and flat, or on the wrong edge, you fall. To get out of the stop at speed, pull a trigger afresh (the brake takes over) or press ○ and a trigger again and turn it in line; just centring the stick goes flat, and catches. Holding a jump counts as letting go.
  - **The meter** over your head shows your lean as you move the stick. Up is down the hill, where you fall: flat across the dot is part of the way there. The middle is where your edge just holds you, and dug in hard the dot is far down the other way, which never costs you a fall.
  - **The warning** is the one for a press: the dot into the red, the beat in the pad, the creak and his arms. It looks a fifth of a second ahead. Pull back and you are out of it.
- **Keyboard:** 1 / 3 swing, deeper the longer you hold; W / S tuck and brake as ever. In a spin on the snow S pulls back and W pushes forward; S is no brake again until you let it up.

### Rails and boxes

A park's rails and boxes stand on snow built round them: a ramp up to the uphill end, which is buried in the snow so you can ride straight on, a deck under the feature and a run-out after it.

1. Line up straight and ride or hop onto one, and you lock on. That is a 50-50. In Realistic, let go of jump and hold L2 to turn the board left or R2 to turn it right (1 / 3 on the keyboard), in the hop or once you are on. It goes round for as long as you hold: across for a boardslide, a half turn to switch, all the way for a 360. How deep you squeeze is how fast it turns, up to a whole turn in a second and a quarter; a key turns it at one pace, so tap for a little and hold to spin. Let go and it stays where it is; nothing brings it back but the other trigger, or going on round. The pad ticks at every quarter turn. Across, it scrapes and costs you a little speed. Squeeze both and the later one wins. The left stick only holds your line and your balance: near a rail it winds up no spin. A trigger you were already tucking or braking with does nothing there until you let it up and squeeze again, and neither flips you. In Arcade a spin wound up before the hop turns the board across before you land. Come in 180 and you grind switch.
2. On it you slide at your speed, slowed a little by the steel or plastic. You lean off to one side, faster the longer the grind; steer the other way (A / D) to stay on. Lose it and you drop off that side onto the snow. In Realistic the further across the board is and the faster it turns, the faster you tip, and a round rail is harder than a wide box. How you land sets where you start: on the line and straight is centred, off to one side or drifting across is already tipping. The same level over your head shows it, its dot going left and right now, and so do your rider's lean and arms. A red slice means that side is a fall; with none, both sides only cost you the rail. A 50-50 lost off either side rides away; a slide lost over the back foot lands sketchy, and one ridden switch with the heel edge leading and lost that way is a fall ("Tipped off the rail"). Settings > Gameplay > Press balance sets how hard it is (Off never tips).
3. Hold Q / Z on it, or through the landing, for a nose or tail press; in a slide it is a noseslide or tailslide. In Realistic it shares the rail's meter: A / D still balance it and W / S do nothing. It tips faster while you hold it, so the green narrows, and a slide tips toward the end you load. Let go to save it. A press lost in line rides away; a tailslide lost over the tail is usually a fall.
4. Ride off the end, or pop off with Space (in Realistic a moment past the end still counts). A spin wound up before you got on (A / D held while charging) is still wound: steer off the end and you spin off. With none, steering off the end still turns you, slower. In Realistic you land with the board as you left it: straight or switch rides away, a bit crooked is sketchy, sideways is a fall. A trigger still held goes on turning you in the air.
5. Land on a rail square, across it with the board edge first, or ride into its side and you hang up and crash ("Hung up on the rail").
6. Realistic snaps you on within 0.4 m of the rail and 35 degrees of its line, and catches a slightly late or wide landing, further off balance; Arcade within 0.6 m and 45 degrees. Realistic also rides like someone who has done it before: a hop sets down on the first third of the rail, and a line up to 0.3 m past the snap is finished for you, once you charge the jump, but you land off the middle and start tipped. Wider than that you miss. Steering away turns the help down.
7. A toast names the grind and its length ("Backside 180 to switch 50-50 8 m", "Tailslide 6 m", "Boardslide to switch 9 m", "Surface 360 12 m"). A press counts once held half the way or half a second. Rails ring and boxes hiss.
8. In Realistic the chase cameras drop low behind you as you come onto one, and time eases to about 70% on the way in. With Settings > Gameplay > Grind slow motion on, it eases to that setting's speed instead and stays there until you leave the rail or box. A 50-50 is seen from straight behind, down the line; turn the board across and the camera eases to that side, left or right, and stays there while you go on round. It pulls back out before the end so you see the landing. Short rails get a smaller move. Settings > Camera > Grind camera turns it off, and so does Reduce motion.

### Skating

In Realistic he does it himself: push forward (W, the stick up, or both triggers) and where he would run out of speed he takes the back foot out, skates, and clips back in.

- **When:** he looks about 60 m ahead. If the hill or his speed carries him, both feet stay in. If not, he lets the board run down to about 9 km/h, then pushes up to about 15 and glides with the foot out until he needs the next push. He clips in once he has the speed for what is ahead.
- **How he does it:** he bends down and opens the back binding, steps out behind the heel edge and pushes with that foot, his weight on the front one. Gliding, the foot rests on the board against the binding.
- **Uphill:** he skates up as much as 9 degrees, slower the steeper it is, from a stand too: face up it and push forward. Facing up anything steeper, or standing across a hill, forward takes him down it.
- **Stopping:** let go and he clips in. On a gentle climb he glides to a stop and stays; from about 5 degrees he slides back down. To stay put or walk, strap out with B (L3 on a pad).
- Brake, jump, squat, a press or one trigger alone clips him in too, and never makes him skate. On skis he pushes the same way, with nothing to unclip.

You can also hold X (○ on a pad), in Realistic and Arcade: he unclips and pushes for as long as you hold it, and clips in on letting go (or at about 20 km/h, or on a slope over 20 degrees). One-footed the steer is weak, and jump, tuck, brake, squat and presses are off.

### Switch

Land a 180, or slide back down the hill tail first, and you ride switch until you turn round again with another 180 or by stopping and sliding off the other way. The HUD shows SWITCH, and spins are named on landing ("Backside 180", "Switch frontside 360"). Settings > Gameplay > Stance: Regular (left foot forward) or Goofy (right foot forward).

### On foot

B (L3 on a pad) straps out when you are nearly stopped and back in standing still, anywhere (by a lift too: it never boards). E does too, away from the lifts. On foot, W / A / S / D walk, Shift sprints for as long as you hold it (hills and deep snow still slow you) and Space climbs, leaving bootprints. The rider carries the board under the arm (up on the shoulder sprinting, low with a hand on the snow scrambling), or the skis on the shoulder with the poles. The HUD shows the snow and how deep the boots sink.

### Snowboard or skis

B on the menu, or the resort card, switches Snowboard / Skis (skis and poles on the rider).

### Crashes

Crash at speed and the body tumbles and slides on down the hill: a long way on a steep pitch, sooner to a stop on a gentle one or on the flat, further on ice and less in powder or slush. A trunk or a rock still stops you, and off a cliff band you fall. Thrown off a lip or a rail in the air, you fall from there and slide on from where you come down. You get up once the slide has slowed to a walk (or after about 6 s at most). The Assisted and Off fall line settings shorten the slide.

## The snow

The snow changes how the board rides.

1. Groomers are fast and grippy. A busy one bumps up through the day: smooth corduroy at first chair, soft low mounds by the last one, groomed out again overnight. Hold Shift (soft knees) and you flow over them; ride fast on straight legs and they bounce you off the snow. Greens, cat tracks, lift queues and parks stay smooth, and Arcade jumps keep every groomer smooth. Only resort packs with the afternoon bumps layer have them.
2. Off the groomers, north-facing bowls, high ground, the trees and anything under a storm hold powder (on a powder morning closed timber holds less of the new snow than the open bowls, since its crowns caught part of the storm, but it stays untracked all day): the board slows and floats, turns come round wider, and the nose sinks and digs in when you are slow. The board sits down in the snow, tail low and nose up, deeper the deeper the snow and the slower you go; the nose floats up as you pick up speed.
3. A tail press (Z) lifts the nose out and keeps your speed, and is easier to hold. A nose press (Q) buries the nose, slows you and pulls you over it.
4. Open off-piste gets tracked out into chop as the day goes on and rattles the board.
5. In the trees beside the black and gladed runs, riders have worn narrow lines like bobsled runs, with the scraped snow piled on the outside of the bends: side hits to bank into or pop off.
6. High exposed ridges are wind-scoured ice, and spring mornings leave the groomers icy: the edge holds less and skids sooner. Under closed timber there is about half the morning ice.
7. Low sunny faces turn to slush in the afternoon, heavy and slow. The trees keep the sun off, so on a spring afternoon the glades run quicker than the open faces.
8. Settings > Conditions (Snow conditions: Fresh, Mid-season or Spring; New snow; Weather; Time of day; Clock) changes all of it. You start at 9:30 am, with the sun low and the shadows long, on a premium February day: Fresh corduroy, 6 in of new snow, and **Sunny snow**, light flakes falling out of a blue sky, with a few clouds whose shadows slide over the slopes and a haze that sets the far ridges back. Sunny snow never gets deeper than 6 in, so the moguls stay big on a long ride; Light snow and Snowstorm keep piling it up. The bowls carry the day's ski lines, a handful at 9:30 and many more by mid-afternoon, with untouched snow between them; a storm fills them in. They are there to look at and to pick your own line from, and ride like the snow round them. Every so often a gust crosses the open ridges: snow streams off their lips and snakes low over the ground, then it goes quiet again. The trees stay still, and the wind does not push you.

**Time of day and the clock.** Time of day puts the sun at an hour, or at a preset: First chair (8:30 am), Midday (12:30 pm), Golden hour (the evening sun 5 degrees up, from the resort's own sunset in the month) or Night (the sun 18 degrees down, full dark). Clock lets the day run while you ride: Stopped (the default), Real time, 1 hour per 5 minutes or 1 hour per minute. The sun, the shadows, the sky, the fog and the snow move with it (the groomers ski out, the trees shed their snow in the afternoon sun), and it stops while paused. At a low sun the mountains shade each other: the ground behind a ridge loses the sun, near and far (with Shadows on, so not on Low). Night is a full moon: the light turns cool and dim, the sky goes dark blue and the stars come out (not through overcast or a storm). Now (real time) always follows the real clock at the resort.

The bottom left corner says what the snow under you is, how deep it lies loose, and what it is doing, in the speed's lettering: POWDER, floating, 14 in, then how steep the ground is and your altitude. It stays up the whole ride, groomers and ice too; in the air it keeps the snow you left (Settings > Map and world > Snow, slope and altitude turns it off). The words: `Powder 14 in · floating`, `Powder 16 in · bogging down, nose sinking`, `Moguls 4 ft · Ice · edges skittering`, `Chop · bumpy`, `Slush · heavy and slow`, `Groomed · in the trees`. Depth and mogul size are in inches and feet, or cm and metres with Settings > Map and world > Units on metric.

**The snow moves.** Carving in powder cuts a deep, board-wide trench (a groomer keeps its shallow groove), the snow around your tracks and footprints sags, and a hockey stop piles a ridge of pushed snow. Hard turns throw spray: light wisps on a groomer, clouds that hang and drift in powder, a burst when you land. Settings > Graphics > Snow dents turns the sag off (so does the Low preset).

**Trees.** Ride through a tree's boughs and they sweep aside, whip back behind you and rustle, and the whole tree shivers; hit a trunk and it shakes to the top. Brush a snow-loaded spruce or fir and the snow drops off its boughs in a puff (more after a storm, most on a snow ghost, none in spring). The boughs you hit stay green until the snow builds back over a few minutes, and a tree you just shook has less to drop. Slam into the trunk and the whole tree shakes off all its snow. On Realistic a trunk stops you in the air too: meet it square and fast and you fall, clip its side and it turns you, brush the thin top and nothing happens. The same goes for walls and people. On Arcade you fly through. The trees shed a storm's snow through the day: from 7 am, or from when the snow stops while you ride (an hour's shedding every 5 minutes), faster in wind and much faster in warm sun, some trees going bare before others. A clear afternoon after a powder morning leaves them mostly green and a cold grey one about half loaded. The snow ghosts' rime stays. In deep snow the spruce and fir sit in tree wells: the snow dips round the trunk, up to a metre deep in midwinter, where the low boughs kept it off; a lone spruce in a glade has a deeper well than one in closed timber, where the snow is thinner all round. Ride close and the board drops in. There are none on the groomers, and they are shallow in spring.

**Rock and the season.** Mid-winter snow covers most of the mountain's rock: the bowls are white, with a few specks and small ledges along their steepest rims, and most boulders are under. Cliffs like Prima Cornice stay bare. In December, and on a Spring day in April, more shows on the slopes facing the sun (Settings > Conditions > Month and Snow conditions). What looks like snow rides like snow.

**Trees in the snow.** The trees stand in the season's snowpack, about half a metre deep in November and a metre and a half by March (less under closed timber). As it deepens, a young fir's low skirt goes under the snow and the glades round it open up, while in tall timber the lowest branches hang closer over your head. A storm's new snow doesn't sink them further.

## Lifts

E (Triangle / Y) rides a lift from inside its gold ring (about 28 m round the base) or its lift line.

1. The prompt names the lift. Two or more lifts in reach open a list: up / down, then E or Enter.
2. E again skips to the top; holding W runs the lift at 5x.
3. On a chair you sit in your own chair, facing up the line with your board hanging from your front foot. In a gondola you sit on the back bench with your board in the rack outside the door, and strap back in when you step out at the top.
4. Opening the map does not stop a lift: the ride carries on behind it.

## Cameras

C (D-pad up) cycles chase, close, far, cinematic, first person, helmet cam and free fly.

1. ` toggles free fly. The rider waits while the camera flies: W / S / A / D or the arrows, Q / E down / up, Shift fast; on a controller the sticks, L2 / R2 down / up, L3 fast.
2. G (R3) looks behind, in every camera. Alt, the right mouse button or the right stick look around. A click in first person or free fly locks the mouse to look.
3. Settings > Camera holds the start camera, Field of view (the chase cameras'), First person field of view (90 to 130 degrees corner to corner, 122 to start with) and See-through trees (on by default: in the third-person cameras a tree that hides you or your line ahead turns see-through; trees off to the side stay solid, and a tree you are about to hit stays solid).
4. Camera shake, speed lines, Widen view with speed and first person shake start off, and the goggle frame barely shows (the lens tint stays); turn them on under Camera.

**First person** sees like the camera in a pair of smart glasses: wide, with the picture curving a little toward its edges. Look down and you see your own jacket, arms, legs and board.

**Goggle lens.** First person looks through the lens set in Settings > Camera > Goggle lens; the helmet cam is untinted. In flat light (a storm most of all, less so overcast and deep shade) the snow's bumps, rollers and dips are hard to see. A warm lens (Rose, Orange, Yellow) cuts the blue and brings their shape back, Yellow most of all in a storm. The mirrored lenses (Green, Blue, Purple) darken the view for sunny days, Clear is for night, and Auto picks one for the weather and the time of day. Lens strength scales the effect. Look toward the sun and a tinted lens catches a faint glare; it goes when a tree, a ridge or a cloud is in front of the sun. Your rider wears the same lens, and the outfit presets each come with one.

## The map

M (D-pad right or a touchpad click) opens the map while riding; "or drop in from the map" opens it from the menu.

1. From the menu it opens in the 3D mountain view. M while riding reopens the view you last left (the 2D map the first time).
2. **2D map:** click, or Cross under the crosshair, to drop in. Scroll, + / - or R2 / L2 zoom; drag or the left stick pans; Home or 0 resets.
3. V, △ (Y) or the gold 3D MOUNTAIN VIEW button in the top corner switches to the mountain view (2D MAP to go back; the button shows the pad's △ / Y once you use a pad).
4. **Mountain view:** a 3D view of the whole resort over the real terrain, with the lifts, runs, piste lines, peaks, mountain lodges and you (the red dot). Drag to turn round it, right drag or WASD to move, scroll or Q / E to zoom, arrows to turn and tilt, Home for the whole resort, Tab / Shift Tab through the drop zones, Enter to drop. On a pad: left stick moves, right stick turns and tilts, R2 / L2 zoom, L1 / R1 step through the drop zones, Cross drops in, △ back to the 2D map.
5. **Drop zones** come from the resort's own data: every lift top (blue), the named peaks (gold), the top of every named run (purple) and the time trial starts (yellow flags; a drop there rides that course). Zoom in to see ones packed close; hover one (or Tab to it) to see what it holds. Click one and the camera flies down, waits until the snow and the trees are in, then you land facing downhill and ride on. Example: the top of Blue Sky Basin on Vail is M, then the Skyline Express Lift dot (it holds Earl's Express top and Battle Mountain too).
6. A drop-in is where the next Free ride or Outrun starts (the menu says "Continues at your map drop-in", with "reset to resort start" beside it).
7. Esc, M or ○ closes the map, also mid flight. Paused mid time trial, the full map shows the ghost's dot.

**The minimap** in the bottom right shows 900 m round you, north up: the nearest lift names, the lift you can board (a gold ring), a time trial's route and finish flag with the ghost's dot, and in Outrun the monsters and the base, those past the rim pinned to it. P (D-pad left) shows the piste lines.

## The HUD and the run card

1. Your speed stands at the bottom middle, in mph or km/h (Settings > Units), with a thin arc over it and a small board seen from above. They are there the whole ride and the snow shows through. The arc fills to the side of the edge you are on by how much of its grip you use; flat on the snow it is empty. When something needs you it takes the arc over, with a word, one thing at a time. Settings > Map and world > Rider HUD: Full, Speed only or Off (the balance meter over your head shows with all three). On Full the chase cameras keep your board just above the arc.
   - **Carving hard:** the edge gets its name, HEEL or TOE. Green is good, yellow is near the limit; LETTING GO means it is washing out. If it goes, that side is wide and red for a second.
   - **HEEL EDGE! or TOE EDGE!** in wide yellow: that edge is about to catch.
   - **Riding at a jump:** SHORT, GOOD or LONG, with the speeds that land it.
   - **Spinning or flipping:** land with the marker in the green. TURN MORE, TURN BACK, FINISH THE FLIP or LEVEL OUT come up near the snow.
   - **NOSE SINKING:** you are under the speed that floats in this powder.
   - **On a rail or in a press** it stays quiet: your balance is over your head. Everywhere green is ideal, yellow is close to failing and red has failed or is about to.

   After a fall a line says why, when there is one reason.

   The HUD's text shows the run you're on, top speed, vertical and distance, toasts for tricks and presses, the time trial panel with its splits and an arrow to the finish, and Outrun's distance and score with its end card.
   Settings > Map and world > HUD: **Quiet** (the default, for a save from before it too) or **Full**, which stays once you pick it. On Quiet your speed, the arc and the minimap stay, and the rest speaks only when it has something to say: the run name and its stats show for 4 s when the run changes, and for as long as you stand still. Full keeps every line up. Settings > Graphics > Show frame rate puts the frame rate in the top left corner, on either.
2. The top right corner lists the keys for what you are doing (riding, in the air, by a lift, on a lift, in an Outrun chase; the controller's buttons after you use one). On the quiet HUD it fades once you have ridden for a minute, and is back when you stop, walk, or are by or on a lift.
3. After a real descent (60 m or more of vertical, ended by boarding a lift, stopping for 4 s or restarting) a run card shows time, top speed, distance, vertical, longest air, biggest drop, max g, the named runs ridden, your line on a little map and today's totals. Personal bests are kept per named run. Click the card to dismiss it; it hides itself after 10 s.
4. R held restarts: a ring fills for 0.6 s, so a brushed key does not end the run.

## Replay and rewind

K (Create on a pad, or the pause menu's Replay) opens the replay viewer on the last 30 s you rode. Grabs, presses and rails play back as you rode them, and your track is cut behind you as it plays.

| Key | Action |
| --- | --- |
| Space | play / pause |
| arrows | scrub, change the speed (0.25x to 2x) |
| C | follow (your own riding camera), trackside or free camera |
| H | hide the HUD |
| - / = | zoom |
| , / . | move the sun |
| P | save a shot of the view without the HUD or pop-ups to `shots` in your user folder |
| K or Esc | close |

On a controller: Cross plays and pauses, D-pad left / right scrub, L1 / R1 change the speed, Triangle changes the camera, Square hides the HUD and Circle closes. In the free camera the left stick moves (push it a little for small moves), the right stick looks, L2 / R2 go down / up and L3 held goes fast.

Holding Backspace rewinds along the ride; let go and you carry on from the last moment you were on the snow (not mid-air or crashed). Either one stops a time trial run, and a replayed pass shakes the trees without taking their snow.

## Menus

Menus work with the keyboard, a gamepad or the mouse: arrows or the D-pad move, Enter / Space or Cross / A select, Esc or Circle / B go back (and resume from pause). The hint bar at the bottom shows the keys or buttons for whichever you used last. The main menu's Controls button opens your current bindings.

**Main menu.** It sits over the live resort (on Vail, the ridge behind the Legendary Back Bowls gateway, where four friends on snowboards drop in together, butter, spin and ollie past you, and come round again), with the title naming the place and the resort's numbers. RIDE (or Enter / Space) starts the mode picked on the cards along the bottom; "or drop in from the map" picks a spot first. The resort card switches Snowboard / Skis (B on the keyboard, Square / X on a pad); Change resort is the last card. The line under the resort's name starts with the map's version: "v19 (latest)", or "v19 (v20 is out)". When a newer one is out, a message on the right offers **Download and ride** or **Later**, once per version and only on the menu; Change resort keeps offering it. Start a ride while it downloads and it waits for you to come back to the menu. Offline, only the version shows. What's new, under RIDE, names the latest things worth a try and opens their page. Gear, Settings, Controls, Credits and Quit (closes the game) sit in the top corner. The menu shows at once over a still of the view while the resort loads behind it (a slim bar in the corner), then fades into the live view; RIDE pressed early waits for the load. The menu's view uses its own weather and time of day (on Vail, a bluebird February morning, like the photo the gateway was built from); yours apply when you ride, or straight away if you change one in the menu's Settings. Quit to main menu comes back here without reloading.

**Pause (Esc, Options / Start or PS).** The left column names where you are and shows this run's time, distance, vertical and top speed. Then Resume, Restart, Map, Mode, Replay, Gear, What's new and Settings, and quick toggles for the camera, weather, time of day, the clock and music (left / right change them at once; on Time of day that steps the hour, and a running day starts again from the pick). The head shows the time of day at the resort. Weather opens (Enter, A, a click, or right past its last sky) to Snow, New snow and Valley fog, the same settings as Settings > Conditions; B / Esc closes the group. Mode picks Free ride, a time trial course (nearest start first, with how far away each is; the gates stay on for the session) or Outrun with its options. Quit to main menu and Quit game sit at the bottom, and each takes two presses within 3 seconds.

**What's new.** On the main menu and the pause menu: what every release brought, newest first under its version and day, with Feature flags at the top (it opens that settings page and comes back). Things to try come first, as cards, then the smaller changes. Older releases are one row each until you press them. A build that is not a release also lists what is coming in the next version. Each card says what it is, whether it is on (or whether this resort has it, and for a park or a pipe a resort that does) and the key or button it uses, and has one button. Enter, Cross / A or a click on the button turns it on or off, or takes you there: to the terrain park, the superpipe, the lamps (it is night for that ride if they are out; your Time of day stays as you set it), the replay or the gear room. Turning on Challenge ghosts goes to the nearest time trial. Going somewhere leaves the menu at once and ends a run or a chase in progress. Restart then brings you back to that spot, until you drop in from the map, pick a mode or go to the main menu; where RIDE starts stays as you left it. Change resort goes to the main menu, so from a paused ride it takes two presses within 3 seconds. A card is marked NEW until you have opened the page and closed it again, or tried the thing anywhere in the game; what came out well before you first had the page is not marked. The menus say how many ("3 new"). In Arcade the moves it does not have say Realistic only. Reset all in Settings does not bring the tags back, and Saves > Export carries what you tried.

On your first lift ride and every third after it, a line over the keys names one you have not tried. Settings > Gameplay > Lift tips turns that off.

**The gear room.** Gear on the main menu (once the resort has loaded) or the pause menu opens a warm cabin with the mountain outside its window and your rider standing by the stove. (The yeti is off duty in there too. He is fine. Leave him to his beer.) A local is always in there as well, and each visit finds him at something else: having a beer with the yeti (stay a while and they clink mugs), at his desk making this very game, its code on one screen and the mountain you are on across the other, at the workbench with his own board, waxing its base or doing up a binding, or (about every other visit) on the floor with a friend, racing snowboards on an old console. It is still the Mountain repair board: click it on the bench to take it. Two friends of his are always there too: one at the bar with a beer, between two tall speakers, nodding along to the record player while your music is on, and one cross-legged by the boards at the console, on an adventure of his own when nobody plays with him. You can ride as any of the three (Rider model), and then he isn't sitting there. The camera comes in from whatever he is at, over his shoulder or from between the mugs; press anything and it goes straight to you. It has four stops, and the camera swings round you between them: Rider (the whole outfit and which rider), Board (the board turning under the lamp, its colour and the boots), Outfit (each piece, with the camera moving in on it) and Goggles (you look out of the window through the lens). Up / down picks a row, left / right changes it, and you see it on him at once. Leave it alone for 15 seconds and the menu fades for a slow look round the cabin; any key, button or move of the mouse brings it back, and that first press changes nothing. Reduce motion turns both off. Q and E or L1 and R1 change stop; the right stick or a mouse drag turns him, or the board. The picture over the shelf is the mountain you are on, in today's light. Six boards stand in a rack by the wall, with a pair of strapless boots on the floor and a mini board on its own peg: click a board or the boots to take them, and click again to put them back. A board with its own art hides Board colour, which only paints the plain one. The line under the row says what the picked one is for. In Realistic they ride differently: Twin suns is a park board (the most pop, the same both ways), Mountain repair an all mountain board (carves hardest, holds on ice, pops nearly as high, slower to turn and harder to press), Ridgeline an all mountain freestyle board (nearly as good on ice, a step behind in a carve and at pop, easy to press, floats a little), Night moon a freestyle board (soft and forgiving, the easiest to press and ride backward, lets go sooner in a hard carve) and Retro stripes a powder surfer (keeps its speed in deep snow; on a groomer its tail slides out early, and comes back when you ease the stick, and its triggers slash quicker for less speed). Plain and Teal leaves ride as the game always has, and in Arcade they all do. The card beside the board gives its length, widths, edge, sidecut, shape, profile, flex and stance, and bars for its pop, edge hold, ice grip, float, turn speed and forgiveness, each with a line where the plain board is; Settings > Rider shows it too. These are the same settings as Settings > Rider and Goggle lens, saved as you change them. Whole outfit, the first row, steps through every outfit with left / right, and Enter, Cross / A or a click on it opens them all as tiles (below). A colour row shows its choices as swatches, the presets' colours and first your own while you wear one: left / right or a click picks one, and Enter, Cross / A or the small wheel at the end opens the colour wheel. Esc, Circle / B or Done goes back to where you were: a paused ride is still paused on the same spot, in the new gear. The stove, the wind at the window and the room's small sounds follow Effects volume.

**The colour wheel.** Any colour row, in the gear room or Settings > Rider, opens it: hue goes round the wheel, colour fades to white at its middle, and the bar under it is brightness. The rider wears the colour as you move. Drag with the mouse; on a pad the left stick moves the marker, L2 / R2 (LT / RT) darken and brighten and the D-pad steps the hue or walks to the rest; on a keyboard the arrows step it and Tab walks on. A hex box and your last eight colours sit beside it. Use (Enter, Cross / A) keeps the colour, Cancel (Esc, Circle / B) puts the old one back, and Default (Delete, R3) goes to the colour the game starts with. Over a paused ride, Settings steps aside so you see the rider; the whole outfit also shows as bands of colour under the wheel, for when he is far off or hidden.

**The outfits.** Whole outfit in the gear room and My outfits in Settings > Rider show every outfit as a tile, the presets and then yours, each a small rider in its colours (helmet, goggles, jacket, gloves, pants, board), with WORN on the one you have on. Move onto a tile, with the keys, a pad or the mouse, and your rider tries it on, goggles and all; drag or use the right stick to turn him while he has it on. Enter, Cross / A or a click wears it. Esc, Circle / B or Done leaves, and an outfit you only tried comes off again. Keep what you wear makes what you have on (colours, pieces and lens, not the rider model) an outfit of your own, up to 12. It gets a name from its colours ("Teal and black"), which a keyboard can type over, and joins the tiles and the Preset row. Wear one of yours to rename it, or Delete it with a second press; you keep wearing what you had on. Change anything after and it says CHANGED: Save changes puts what you wear into it. Resetting the settings leaves your outfits alone.

## Settings

Settings opens full screen: categories on the left (Gameplay, Controls, Camera, Graphics, Conditions, Map and world, Audio, Rider, Accessibility, Feature flags, Credits), the settings in the middle, and what the focused one does on the right. Every setting the browser game has is there and saved (in the save folder, under the same `settings` JSON). The ones whose part of the game is not ported yet are kept, and the detail panel says so.

| Settings key (pad) | Action |
| --- | --- |
| Q / E (L1 / R1) | previous / next category |
| left / right | change the focused setting |
| Enter / Space (Cross / A) | toggle it, or step to the next choice |
| Delete (R3) | put the focused setting back to its default |
| R (Square / X), twice | reset the category (Reset all is under the categories) |
| V (Triangle / Y), hold | peek at the game (from the pause menu) |
| Esc (Circle / B) | clear the search or the Changed list, then close (with graphics changes waiting, it asks Apply or Discard first) |

1. The search box finds a setting in any category.
2. **Feature flags** lists the features you can switch on and off in one place: L2 / R2 on snow, spin bite, grind slow motion, line assist, the grind camera, time trials, the yeti, snow falling off trees, other riders, Drew, Kyle and Max, and more. Each also stays in its own category; it is the same setting, so a change in one shows in both. **All to default** puts the whole page back.
3. Every setting says its default under its name, and turns gold when you have changed it: click that line, or press Delete (R3), to put it back. **Changed**, beside the search, lists only what you have changed.
4. **Graphics > Display** sets the window. **Display mode** is Windowed (move it, or drag its edges to any size), Borderless (the default: it fills the screen, and other apps are one Alt+Tab away) or Full screen (Windows only: it takes the monitor over, and goes back by itself in 10 seconds unless you press Keep). **Screen resolution** lists your monitor's sizes, 1280 x 720 and up. Both apply at once and are kept on this PC; Alt+Enter switches too. Below it, Graphics has presets (Low, Medium (the default), High, and Ultra: High plus cascaded shadows at full resolution; the detailed trees reach 800 m on High, 400 m on Medium and 200 m on Low, simple cones beyond) over its advanced options, and a Frame cap (30, 60 or Uncapped). The game draws the settings you pick and never lowers them on its own. The preset and the advanced options (Detail, Shadows, Cascaded shadows, Trees, Forest, Render scale, Snow dents) wait, marked Pending, until you press **Apply** at the bottom of Graphics; a short loading screen covers the rebuild. Leaving Settings with changes waiting asks Apply or Discard. Everything else, the Frame cap included, applies at once.
5. **Gameplay** has Feel presets (Arcade, Realistic), Jump height, Press balance, Stance, L2 / R2 on snow (Swing + dig, Swing or Classic, Realistic only), Spin bite (Quick or Soft, for the spin on the snow), Ride, Grind slow motion (for as long as you are on a rail or box, Realistic only), Line assist (on by default: your rider holds the good line in the glades and checks speed before a tight turn; Arcade always has it), Body sway and Body sway time (your rider steers with the ankles and knees and the body comes over after them, 0.8 s for a full swing; only how it looks, the board answers the same; on a snowboard in Realistic), invert steer, Time trials and Outrun options, Lift tips, and Saves > Import, which reads a browser save export (the Windows file dialog, or a path typed in the row).
6. **Rider:** the model (Rider v4, the default: the modelled snowboarder in real cloth, stitching and all, whose tabs and marks take the gloves' colour; or Original, the built-in rider; they switch live, and the ghost and the people take it too; or Drew, Kyle or Max, the three from the gear room, below). A save from when Original was the default moves to Rider v4 once; pick Original again and it stays. Then outfit colours (a colour wheel on each, below), My outfits, pieces (Head: helmet, beanie, hood or bare; Hands: gloves or mitts; Face: bare, or a black, rainbow or custom coloured balaclava, on Rider v4 only) and fit (Top: shell, puffy, hoodie or tall tee; Bottom: baggy by default, shell or slim; One-piece puts the pants in the jacket's colour). Each row lists only what the picked model can wear (Rider v4: a helmet or a beanie, gloves or mitts, in one fit, so its Top and Bottom rows are greyed and say why).

   **Riding as Drew, Kyle or Max.** Each has his own face, helmet, goggles and hair or beard, and starts in his own colours and lens: Drew in a lime helmet, gold goggles and a navy and blue jacket, Kyle with a full beard, an orange lens and a dark jacket over orange trousers, Max in forest green with his blond hair out from under a black helmet. Everything rides as it does on Rider v4. Your own outfit is put away while you ride as one of them and comes back when you pick Rider v4 or Original; the board stays yours. Every colour row works on them (Drew's navy and his dark knees are a darker shade of whatever you pick), and so do gloves or mitts and the boots. They keep their own helmet and face, so Head has nothing to pick and Face is greyed. Whoever you ride as isn't in the gear room meanwhile, and the other people on the mountain and in the menu stay on Rider v4.
7. **Controls:** two slots per action (click a slot, press a key, a button or the right mouse button; Delete clears it). Pause and the free fly movement keys are fixed. The squat-only slot squats without grabbing. The controller part has vibration on / off and its strength, the stick and trigger dead zones, the look speed and invert look Y.
8. **Accessibility** has UI scale and Reduce motion (camera shake, first person shake, speed lines and the grind camera off together, and the rider's balancing half as big).
9. Opened from the pause menu, changes show at once behind the screen, with the frame rate in the corner.

## Controllers

A PS5 DualSense, an Xbox pad or any standard controller plays the whole game, menus included. The hints, prompts and settings show the buttons of the controller in use (PlayStation shapes on a DualSense or DualShock); press a key and they switch back to the keyboard.

| DualSense (Xbox) | Action |
| --- | --- |
| left stick | steer; up: point downhill, down: sit back; balance a press; pushed after jump is held, flip (Classic and Arcade: tuck and brake) |
| L2 / R2 (LT / RT) | Realistic: swing the board to the left / right on the snow, turn it all the way round on a rail, and spin in the air; both together tuck ([Swinging the board](#swinging-the-board)). Classic and Arcade: L2 brakes and R2 tucks (the further you pull, the harder), and only on a rail do they turn the board |
| ✕ (A) hold, release | jump (with the stick up / down: nollie / ollie; left / right: wind up a spin; set up here, the trick is full) |
| □ (X) | squat (with steer: hard carve), grab in the air (held to the snow it soaks the landing), sprint on foot |
| ○ (B) | skate (hold; in Realistic he does it himself when you push forward): unclip the back foot and push, release to clip back in. With L2 or R2 in Realistic: spin the board on the snow ([Swinging the board](#swinging-the-board)) |
| △ (Y) | interact: ride a lift (with two or more in reach, pick one with the D-pad, then ✕ or △), skip, strap in or out away from lifts |
| R1 / L1 (RB / LB) | nose / tail press; with jump and in the air, front / back flip (Realistic) |
| right stick, R3 | look around, look behind |
| L3 | strap in or out, anywhere; boost while Outrun runs |
| D-pad up / left / down | camera / piste lines / next song |
| D-pad right or touchpad click | map (pad keys under The map) |
| Create (Select) | replay viewer |
| Options (Start) or PS | pause |

In menus the D-pad or left stick moves, ✕ picks, ○ goes back (resumes from the pause menu), L1 / R1 switch the settings categories, and left / right change a setting.

**DualSense on Windows.** The game talks to a DualSense directly, over USB or Bluetooth: rumble on its own motors, the lightbar, the adaptive triggers, the gyro and the touchpad (Unity alone gives only rumble and the lightbar, and only over USB). Pair it in Windows Settings > Bluetooth or plug it in; the game finds it within a couple of seconds. Programs that also drive the controller (Steam Input, DSX, DS4Windows) can fight over the lightbar and rumble, so close them if it misbehaves. `SnowboardAnywhere.exe -dualsenseTest` opens a test panel: each motor, lightbar colours, each trigger effect, and a live gyro, accelerometer, touch and button readout. On macOS these extras are not built yet (FEAT-486). Code: [The ride > DualSense extras](dev/ride.md#dualsense-extras-feat-462-u-79).

**Rumble:** crashes, landings (harder the harder you land), time trial checkpoints, and the Outrun monster's footsteps as it closes in. Under that, a light background rumble while riding over bumps, chop and rock at speed off the groomers (none on groomed snow, softer at a crawl). Holding a press hums while all is well. As your balance goes it beats: light and slow in the yellow, hard and fast in the red. Heavy means the loaded end is about to catch (ease off), light that the board is about to drop flat (lean in more). On a rail in Realistic it is in the hand on the side you are tipping to, and only half as strong where all you can lose is the trick. The board creaks with it.

**Input display:** Settings > Controls > Input display (off by default) shows your input in the top left corner while riding: both sticks (the dashed ring is the stick dead zone), how far each trigger is pressed (the tick is the trigger dead zone), the buttons, and the steer the rider gets with the actions held. The steer is analog on the stick and all or nothing on A / D, and the display shows the difference. With no controller it shows the keys, steer and W / S as the left stick.

## Music

The four stations' tracks (Ska-punk, Melodic house, Metal and Lofi hip-hop, about 166 MB) are a download of their own, so game updates stay small.

1. The main menu offers it once (**Download music**); Settings > Audio > Music download does the same any time. Until then each station plays the built-in jukebox. Once installed the tracks are credited in Settings > Credits and in the download's `CREDITS.md`.
2. To install a downloaded music zip instead, set `SBA_MUSIC_BUNDLE` to its path before starting the game, then press Download music.
3. **Your own music:** put tracks in your music folder (`%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\music` on Windows, `~/Library/Application Support/SnowboardAnywhere/SnowboardAnywhere/music` on a Mac, or any folder named by `SBA_MUSIC`). When it has music it plays instead of the stations' download; empty or missing, the download plays (or the jukebox, before it is installed). Use a `playlist.json` in the shipped layout, or one subfolder per playlist (`ska`, `house`, `metal`, `hiphop` or a station's name fill that station; any other name is a playlist of its own). Formats: `.ogg`, `.wav`, `.mp3`, `.aif` / `.aiff`. A station with no files plays the jukebox.
4. **N** (D-pad down) skips to the next song while riding, on the map or in a replay (on the menus D-pad down only moves). Each song shows its name for 4 s, on a ride in the bottom left corner over your height.
5. The playlist, Music source, Music volume, Mute, Effects volume, Ambience (what you ride near: the lifts' motors and the clunk of each chair over a tower, a bird in the trees now and then by day, people and faint music at a lodge, other riders going past) and Rider voice (your rider's rare grunt, breath or laugh; silent until its recordings are in) come from Settings > Audio (Lofi hip-hop at half volume by default). Behind the pause menu the effects stop and the music plays quieter. The ride also goes quiet on the map, the main menu and a paused replay; on the map a lift you are riding or a monster on your tail is still heard. No Spotify.

## Resorts

Resort packs are not in the game's zip or this repo; [MapPacker-SnowboardAnywhere](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere) builds and publishes them.

**First run.** With no resort on this PC the game opens on "No resorts yet", the resort list over a plain background (Vail's row picked first). Pick one to download it; when it is in, the menu opens over it. With no internet it says it could not reach the resort list, with Retry. A resort picked earlier that is no longer on disk opens the same screen as "Resort not found". Later starts open the last resort you rode.

**Change resort** (the last card on the main menu) opens the resort list:

1. The resorts on this PC first, with Ride. "Needs rebuild" marks a pack built here in an older format, or one you built or copied in yourself in a format with no current release. "Needs a newer game" marks a pack newer than the game reads. "Update (size)" shows when a newer release of one you downloaded is out, also when yours is in an older format. The resort you are on says "here now, v19"; when a newer one is out, "Update to v20 (size)" sits right under it. Pick that and the game downloads it, then reloads the resort.
2. Then every published resort you don't have, with "Download (size)". A download shows its progress on its row (pick the row again to cancel); when it is unpacked, the game reloads into that resort.
3. **Find a resort** filters the list by name.
4. The star at the end of a row makes that resort a favorite: favorites list first, under Favorites, and stay starred. They are saved with your other saves, so a browser save export brings its favorites. With the keyboard or a controller, press right on a row to reach its star, then Enter or A.
5. A preview pack (it did not pass the resort quality gate) carries a Preview badge on its row, its toast and the menu's resort card.

**Where packs live.** Downloaded packs go in your user folder (`%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\packs` on Windows, `~/Library/Application Support/SnowboardAnywhere/SnowboardAnywhere/packs` on a Mac), never in the game's folder, so an update keeps them. Offline, put a pack in a `packs` folder beside the game (`packs/vail/meta.json`), or start it with `-packs <folder>`. `SBA_PACKS` adds a folder of packs for development.

**From the command line:**

```
gh release download synth/v5 -R drewkeriazes-personal/MapPacker-SnowboardAnywhere -p synth.zip   # then unzip into packs/synth
gh release list -R drewkeriazes-personal/MapPacker-SnowboardAnywhere                              # what is published
```

To ride a pack you built in MapPacker before it is published, point `SBA_PACKS` or `-packs` at MapPacker's `packs` folder, or copy the pack folder in.

**Release toasts.** A new release of the resort you are riding is not swapped in under you: its toast offers **Download and ride**. A pack you built yourself that is older than the published one gets a toast on the right at start: **Replace** deletes yours and installs the published pack, **Keep mine** leaves it.

### Build it (maintainers)

Signed in as a maintainer, with the Build it service running on this PC (`dotnet run --project dotnet/SnowboardAnywhere.BuildIt`; setup in [App > Build it](dev/app.md#build-it-the-companion-service-and-the-build-watch-feat-458-u-75)), typing three or more letters in Find a resort also lists ski areas from OpenSkiData that are not packed yet, each with its region, runs and lifts and a **Build it** button that starts the build in MapPacker's GitHub Actions.

1. Ski areas the search found but can't build yet (no runs or lifts mapped, or no OpenStreetMap or Skimap.org id) are counted on a line under the matches.
2. The row then follows the build, also with the panel closed or the game reopened: Queued, Checking data hosts, Building (resolve, fetch, build, report, publish), Publishing, then Published, No change or Failed, with a link to its run or publish PR. A rebuilt resort shows the same on its Ride or Download row.
3. When it is published the game downloads the pack and a toast on the right says "<Resort> is ready" with **Ride** and a close button, over the menu or while you ride. It never pauses the ride or takes the keys or the controller; click it with the mouse. Ride loads that resort at its start, as Change resort does.
4. A build with no change, or a failed one, gets a toast too (the failed one links its run). Each build is announced once, also across restarts.
5. Everyone else gets the name filter only.
6. Environment variables: `SBA_BUILDIT_URL` (the game: where the service is, default `http://127.0.0.1:5246`), and for the service `SBA_BUILDIT_PORT`, `SBA_MAPPACKER`, `SBA_PYTHON` and `SBA_FIREBASE_ADMIN_KEY`.

### How a resort gets built

A Python pipeline in MapPacker downloads public data for a resort (USGS 1 m lidar, NAIP imagery, LANDFIRE vegetation, OpenStreetMap), turns it into a pack of height tiles, masks, trees and features, and publishes it; the game downloads the pack and streams it. One command there takes a resort's name to a published pack (`add_resort.cmd "<name>"`); its README has the rest. The pack layout both repos follow is MapPacker's [`docs/pack-format.md`](https://github.com/drewkeriazes-personal/MapPacker-SnowboardAnywhere/blob/main/docs/pack-format.md).

## Play on another computer

There is no host server: the other computer runs its own copy of the game and reads the packs from a shared folder on the PC that has them.

1. On the PC with the packs, share the `packs` folder read-only once (an admin PowerShell; `packs` is the share name):
   ```
   New-SmbShare -Name packs -Path C:\Users\Drew\Projects\SA_Unity\packs -ReadAccess Everyone
   ```
2. On the other computer, start the game with that share as its pack folder:
   - **Windows:** `SnowboardAnywhere.exe -packs \\<PC name>\packs` (a shortcut with that target works too).
   - **Mac:** Finder > Go > Connect to Server, `smb://<PC name>/packs`, then `SnowboardAnywhere.app/Contents/MacOS/SnowboardAnywhere -packs /Volumes/packs`.

Notes:

1. The packs stream over the network as you ride, so wired or good wifi helps the first ride of an area. Everything else (rendering, settings, saves, best times) is on the other computer.
2. The PC's network must be set to **Private** (Windows does not share files on a Public network), and both computers on the main network, not a guest one.
3. `-packs` takes any folder, so a pack folder on a NAS or a USB drive works the same way.
4. Tested on Nov 30 through `\\localhost\C$` on the PC itself (every Unity test, including the play mode rides on Vail, passed with the packs read over the share); a real second PC is not tested yet.

## Accounts

Signing in is optional and changes nothing about riding: the game starts as a guest and plays everything. Sign in (Account once signed in) in the main menu's corner opens the account panel over the cards; `-accounts` opens it once the menu is up.

1. GitHub signs in by a code you type at github.com/login/device (the panel opens it and copies the code). Or use an email and password.
2. Signed in, the panel adds the other method to your account (Add GitHub, or Add email and password, which sends a link to verify the address) and signs out.
3. The game stays signed in between runs until Sign out.

Setup: [App > Accounts over the Firebase Auth REST API](dev/app.md#accounts-over-the-firebase-auth-rest-api-feat-461-u-78).

## Command-line options and the dev console

The browser game's URL parameters are command-line options with the same names: `SnowboardAnywhere.exe -pack vail -spot china-bowl-north-rim/southwest -weather cirrus -time 16 -debug moguls`. Every option: [Command-line options](dev/command-line.md#command-line-options-and-the-dev-console-feat-463-u-80).

1. F1 opens the dev console, which sets the live ones mid-game (`weather storm`, `time 16`, `help`).
2. `-cam eye` holds the menu's camera at `-x -y -h -pitch -fov -eye` with TS's eye camera keys (click then mouse to look, W A S D walk, Q / E height, [ ] zoom, Shift faster, the right stick looks). P saves the shot, and with `-debug` Shift+P saves the view as the resort's menu shot.

## Releases

A release is one run of Actions > Release > Run workflow with the new version: it builds on Drew's PC, checks the zips, publishes them and copies them to [drewkeriazes/releases](https://github.com/drewkeriazes/releases) ([Releases](dev/releases.md#releases)).
