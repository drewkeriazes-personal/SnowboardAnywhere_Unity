using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// U-76: the TS GameAudio ride sounds (audio/Audio.ts update and its one-shots), line for line, writing the Synth's
    /// params. Runs on the main thread once a frame. Every random draw happens in TS's order from one `random` source,
    /// so a seeded run draws what TS draws; TS's setTimeout one-shots wait in a queue that Update runs before the frame,
    /// as the browser fires timers between frames. Music (the jukebox and playlists, U-77) and the Outrun chase sounds
    /// are not here. Beyond TS: the forest's shelf and tail on the rider's own sounds (`Forest`, ForestMix);
    /// the chimes, the ghost-pass whoosh and the tree puff go out past that bus.
    /// </summary>
    public sealed class RideAudio
    {
        /// <summary>FEAT-103: reference rider weight (kg) for the rock scrape level</summary>
        const double RIDER_KG = 82;
        /// <summary>where a one-shot goes: the self bus, or past it with a pan and a send to the forest tail</summary>
        readonly struct Route
        {
            public readonly bool self;
            public readonly double send, pan;
            public Route(bool self, double send, double pan) { this.self = self; this.send = send; this.pan = pan; }
        }
        static readonly Route Self = new Route(true, 0, 0), Past = new Route(false, 0, 0);

        public readonly Synth synth;
        readonly float[] p;
        readonly Func<double> random;
        /// <summary>when set, every one-shot played is added here (the parity tests)</summary>
        public List<Voice> log;
        /// <summary>frames updated so far; a voice records it</summary>
        public int frame = -1;

        /// <summary>how fast the layers ease to their levels (per s)</summary>
        const double LAYER_RATE = 12;
        readonly List<(double at, Action fn)> timers = new List<(double, Action)>();
        double now = double.NaN;
        double breathT, crackleT, skipT, skipV = 1, tickT, brushT, wasShrub, creakT;
        StrapState wasStrap = StrapState.None;
        SkateState wasSkate = SkateState.None;
        bool wasOnGround = true, wasRiding, wasGrind;
        Route route = Self;
        /// <summary>the rider's 1 m canopy, eased, and the snow's soft and hard shares, eased (the forest's inputs)</summary>
        double riderCanopy, soft, hard;

        /// <summary>the board's recorded sounds and the rider's voice; null without recordings</summary>
        public BoardSound Board { get; }

        /// <param name="takes">the recordings; without them the snow is TS's synthesized layers</param>
        /// <param name="seed">the board's own draws, apart from <paramref name="random"/>'s</param>
        public RideAudio(double sampleRate, Func<double> random, SoundTakes takes = null, uint seed = 1)
        {
            this.random = random;
            var voice = takes == null ? null : new BoardVoice(sampleRate, takes, seed);
            synth = new Synth(sampleRate, random, voice);
            p = synth.p;
            if (voice == null) return;
            Board = new BoardSound(voice, takes, seed + 1, PlayBoard);
            Recorded = true;
        }

        /// <summary>
        /// The recorded board and wind play in place of TS's snow and wind layers, its jump and its landing. Off (-oldsnow),
        /// those play as TS has them, for the before and after.
        /// </summary>
        public bool Recorded { get => _recorded; set => _recorded = value && Board != null; }
        bool _recorded;

        void PlayBoard(Voice v)
        {
            v.frame = frame;
            Emit(v);
        }

        // ---------------------------------------------------------------- one-shots
        double Jitter() => 0.92 + random() * 0.16;
        int Pick(int n) => (int)Math.Floor(random() * n);
        /// <summary>a timed one-shot keeps the route it was queued on</summary>
        void Later(double secs, Action fn)
        {
            var to = route;
            timers.Add((now + secs, () => Routed(to, fn)));
        }

        void Routed(Route to, Action play)
        {
            var was = route;
            route = to;
            try { play(); }
            finally { route = was; }
        }

        /// <summary>how deep the rider is in a tree's boughs this frame (0..1), heard once by the next update</summary>
        public double Boughs { get; set; }

        /// <summary>The forest's shelf and tail on the rider's own sounds; off, left and right are TS's mono mix</summary>
        public bool Forest
        {
            get => synth.forest.Params[ForestBus.On] > 0.5f;
            set => synth.forest.Params[ForestBus.On] = value ? 1 : 0;
        }

        /// <summary>filtered noise burst; `sweep` glides the filter from freq to sweep over the burst</summary>
        void Burst(FilterType type, double freq, double dur, double gain, double q = 0.7, double sweep = 0)
        {
            var v = new Voice { filter = type, arg = freq, freq = freq * Jitter(), dur = dur, gain = gain, q = q, sweep = sweep, frame = frame };
            v.loopStart = random() * 1.5; v.offset = random() * 1.5;
            Emit(v);
        }

        void Tone(double freq, double dur, double gain, OscType type = OscType.sine, double glide = 0) =>
            Emit(new Voice { tone = true, osc = type, arg = freq, freq = freq * Jitter(), dur = dur, gain = gain, sweep = glide, frame = frame });

        void Emit(Voice v)
        {
            v.self = route.self; v.send = route.send; v.pan = route.pan;
            log?.Add(v);
            synth.Play(v);
        }

        public void Chime() => Routed(Past, () => { Tone(880, 0.25, 0.15); Later(0.12, () => Tone(1320, 0.35, 0.12)); });
        /// <summary>
        /// The time trial ghost passing or being passed: TS's Outrun boost whoosh voice (audio/ChaseAudio.ts boostWhoosh),
        /// a placeholder until a sample replaces it (docs/port-decisions.md register)
        /// </summary>
        public void GhostPass() => Routed(Past, () => Burst(FilterType.bandpass, 500, 0.6, 0.6, 0.8, 3000));
        public void UnloadChime() => Routed(Past, () => { Tone(1320, 0.2, 0.12); Later(0.11, () => Tone(880, 0.3, 0.1)); });

        void Jump(double charge)
        {
            switch (Pick(3)) { case 0: Tone(180, 0.12, 0.12, OscType.sawtooth, 240); break; case 1: Tone(150, 0.14, 0.1, OscType.sawtooth, 260); break; default: Tone(210, 0.1, 0.11, OscType.sawtooth, 280); break; }
            Burst(FilterType.bandpass, 900 + 600 * charge, 0.14, 0.25 + 0.2 * charge, 1.2, 300);
        }

        static readonly double[][,] Thumps =
        {
            new double[,] { { 420, 0.18, 0.35 }, { 360, 0.2, 0.32 }, { 480, 0.16, 0.3 } },
            new double[,] { { 260, 0.28, 0.6 }, { 300, 0.26, 0.6 }, { 230, 0.3, 0.65 } },
            new double[,] { { 160, 0.42, 0.95 }, { 190, 0.4, 0.9 }, { 140, 0.45, 1.0 } },
        };

        /// <summary>a low-pass thump picked from three variants (f, dur, gain), gain scaled by `k`</summary>
        void Thump(double[,] v, double k = 1) { int i = Pick(3); Burst(FilterType.lowpass, v[i, 0], v[i, 1], v[i, 2] * k); }

        void Landing(double shock, double powder)
        {
            Thump(Thumps[shock < 0.25 ? 0 : shock < 0.6 ? 1 : 2]);
            Burst(FilterType.bandpass, 1500, 0.25 + 0.3 * shock, (0.1 + 0.3 * shock) * (0.6 + 0.6 * powder), 0.6, 500); // spray whoosh, bigger in powder
        }

        /// <summary>FEAT-140: a flex creak, rougher and louder the nearer the press is to losing it (k 0..1)</summary>
        void Creak(double k)
        {
            double g = 0.05 + 0.05 * k;
            switch (Pick(3)) { case 0: Tone(120, 0.16, g, OscType.sawtooth, 165); break; case 1: Tone(105, 0.18, g, OscType.sawtooth, 150); break; default: Tone(140, 0.14, g, OscType.sawtooth, 185); break; }
            Burst(FilterType.bandpass, 700 + 500 * k, 0.12, 0.04 + 0.05 * k, 3);
        }

        /// <summary>TS's, for the parity tests: with recordings the board digs in (<see cref="BoardFrame.Give"/>)</summary>
        void Creaks(IRideSounds r, bool onSnow, double dt)
        {
            creakT -= dt;
            double ck = onSnow ? BoardSound.Strain(r) : 0;
            if (ck > 0 && creakT <= 0) { creakT = 0.45 - 0.25 * ck + random() * 0.12; Creak(ck); }
            double tip = r.tipping;
            // the board gives under him from the amber on, quicker and harder as he goes
            if (tip > 0 && creakT <= 0) { creakT = 0.5 - 0.38 * tip + random() * 0.08; Creak(1.5 * tip); }
        }

        static readonly double[,] CrashThump = { { 110, 0.55, 1.0 }, { 130, 0.5, 0.95 }, { 95, 0.6, 1.0 } };
        static readonly double[,] GrazeThump = { { 420, 0.16, 0.4 }, { 380, 0.18, 0.4 }, { 460, 0.15, 0.38 } };
        static readonly double[,] PuffThump = { { 220, 0.22, 0.3 }, { 190, 0.25, 0.32 }, { 250, 0.2, 0.28 } };

        void Crash()
        {
            Thump(CrashThump);
            Burst(FilterType.bandpass, 2400, 0.35, 0.3, 1.5, 700); // crunch
            Later(0.14, () => Burst(FilterType.lowpass, 500, 0.35, 0.3)); // tumble
        }

        void Ramp()
        {
            switch (Pick(3)) { case 0: Burst(FilterType.bandpass, 650, 0.2, 0.5, 1.0, 1200); break; case 1: Burst(FilterType.bandpass, 560, 0.22, 0.5, 1.0, 1100); break; default: Burst(FilterType.bandpass, 720, 0.18, 0.45, 1.0, 1300); break; }
        }

        /// <summary>FEAT-159: through brush or a tree's boughs: a twiggy scratch and a soft swish (k 0..1)</summary>
        void ShrubBrush(double k, double v)
        {
            double g = (0.4 + 0.6 * k) * (0.4 + 0.6 * v);
            Burst(FilterType.highpass, 2200 + random() * 2200, 0.08 + 0.06 * random(), 0.16 * g, 0.6);
            Burst(FilterType.bandpass, 700 + random() * 500, 0.16, 0.12 * g, 0.7, 2400);
        }

        /// <summary>
        /// FEAT-217: snow off a bough onto the rider: a soft low thump and the hiss of it sifting down (k 0..1). The tree's
        /// sound, not the rider's: past the self bus at `pan` (the tree's bearing), sending 0.2 + 0.02 per metre of
        /// `distance` to the forest tail, so a far one is mostly tail. Onto the rider both are 0.
        /// </summary>
        public void TreePuff(double k, double distance = 0, double pan = 0)
        {
            var tree = new Route(false, 0.2 + 0.02 * Math.Max(0, distance), pan);
            Routed(tree, () =>
            {
                double g = 0.3 + 0.7 * Math.Min(1, k);
                Thump(PuffThump, g);
                Burst(FilterType.bandpass, 1600 + random() * 900, 0.45 + 0.3 * k, 0.05 * g, 0.8, 700);
            });
        }

        /// <summary>
        /// A tree letting go of its snow by itself, d m from the listener: the puff's thump and sift (k 0..1) at 1 / (1 + d / 8),
        /// arriving d / 340 s late, the sift darker with distance (its centre at most 2500 - 40 d Hz). A snow bomb on the
        /// rider is the puff at full gain.
        /// </summary>
        public void TreeUnload(double d, double k, bool bomb)
        {
            if (bomb) { TreePuff(1); return; }
            double g = (0.3 + 0.7 * Math.Min(1, k)) / (1 + d / 8), sift = Math.Max(300, 2500 - 40 * d);
            Later(d / 340, () =>
            {
                Thump(PuffThump, g);
                Burst(FilterType.bandpass, Math.Min(1600 + random() * 900, sift), 0.45 + 0.3 * k, 0.05 * g, 0.8, 700);
            });
        }

        /// <summary>TS's, for the parity tests: with recordings it is <see cref="BoardSound.Tower"/></summary>
        void TowerClunk()
        {
            switch (Pick(3)) { case 0: Tone(140, 0.18, 0.2, OscType.square, 90); break; case 1: Tone(160, 0.16, 0.2, OscType.square, 95); break; default: Tone(125, 0.2, 0.22, OscType.square, 85); break; }
            Burst(FilterType.bandpass, 1800, 0.08, 0.1, 2);
        }

        void Boards()
        {
            if (Board != null) { Board.Boards(); return; }
            Chime();
            BullWheel();
        }

        void StepsOff(IRideSounds r)
        {
            if (Board != null)
            {
                Board.StepsOff(r);
                Later(0.45, Board.ChairGoesOn);
                return;
            }
            UnloadChime();
            BullWheel();
        }

        void BullWheel() { Burst(FilterType.lowpass, 120, 1.2, 0.3); Tone(70, 1.0, 0.1, OscType.triangle); }

        /// <summary>
        /// FEAT-067 / FEAT-053: one footstep on the frame the boot comes down: groomed squeaks, powder whumps (deeper the
        /// more the boot sinks), ice and rock scrape, slush squelches; a sprint lands harder.
        /// </summary>
        public void Footstep(SurfaceInfo s, double speed, double sink, SnowState snow)
        {
            double hard = Math.Min(1, s.Rock + s.Scree + 0.8 * snow.ice);
            double groomed = snow.groomed + 0.5 * snow.chop, powder = snow.powder + 0.5 * snow.chop;
            double g = 0.5 + 0.5 * Math.Min(1, speed / 3.8);
            if (snow.slush > 0.3) Burst(FilterType.lowpass, 420, 0.12, 0.3 * snow.slush * g, 0.5, 200);
            if (groomed > 0.3)
            {
                Burst(FilterType.bandpass, 2600, 0.09, 0.22 * groomed * g, 2.2, 1800);
                Tone(1400 + random() * 500, 0.05, 0.025 * groomed * g, OscType.triangle, 1900);
            }
            if (powder > 0.3) Burst(FilterType.lowpass, 260 + 200 * (1 - Math.Min(1, sink / 0.2)), 0.2, 0.4 * powder * g, 0.6, 120);
            if (hard > 0.3) Burst(FilterType.highpass, 3200, 0.07, 0.25 * hard * g, 0.8);
            Burst(FilterType.lowpass, 500, 0.07, 0.12 * g); // the boot heel itself
        }

        /// <summary>binding ratchets: a run of clicks strapping in, a couple of releases unstrapping</summary>
        void Bindings(bool on)
        {
            var clicks = on ? new[] { 0.45, 0.52, 0.59, 0.66, 0.8, 0.87, 0.94 } : new[] { 0.12, 0.3 };
            foreach (var t in clicks) Later(t, () => { Burst(FilterType.highpass, on ? 4200 : 3000, 0.025, 0.25, 1.5); Tone(2400, 0.02, 0.04, OscType.square); });
        }

        /// <summary>the back binding opening to skate (a release click) or ratcheting shut, the foot out in `unclip` s</summary>
        void SkateClip(bool on, double unclip)
        {
            var clicks = on ? new[] { 0.22, 0.27, 0.32, 0.37 } : new[] { 0.1 * unclip / Tuning.SkateUnclip };
            foreach (var t in clicks) Later(t, () => { Burst(FilterType.highpass, on ? 4200 : 3000, 0.025, 0.2, 1.5); Tone(2400, 0.02, 0.035, OscType.square); });
        }

        // ---------------------------------------------------------------- continuous layers
        void Lerp(int i, double target, double k) => p[i] = (float)(p[i] + (target - p[i]) * k);
        void Ease(int i, double target, double dt) => p[i] = Eased(p[i], target, dt);
        /// <summary>toward `target`, rising in about 0.03 s and falling in 0.12 s</summary>
        static float Eased(float from, double target, double dt) =>
            (float)(from + (target - from) * Math.Min(1, dt / (target > from ? 0.03 : 0.12)));
        void Freq(Synth.L l, double f) => p[Synth.FREQ + (int)l] = (float)f;
        static int G(Synth.L l) => Synth.GAIN + (int)l;

        /// <summary>
        /// board on exposed rock or scree: edge grind, base drag, a sideways skid scrape, the low body, the stone scrape,
        /// ticks and pebbles
        /// </summary>
        void RockScrape(IRideSounds r, bool onSnow, double dt)
        {
            var s = r.surface; double spd = r.speed;
            double rock = onSnow ? s.Rock : 0, scree = onSnow ? s.Scree : 0;
            double v = spd > 0.3 ? Math.Max(0.35, Math.Min(1, spd / 14)) : 0;
            double edge = Math.Min(1, Math.Abs(r.edgeAngle));
            double scrub = Math.Min(1, Math.Max(r.skid, r.scrape));
            double load = (RIDER_KG / 82) * (1 + 0.5 * Math.Min(1.5, Math.Abs(r.lateralG)) + r.landingShock);
            skipT -= dt;
            if (skipT <= 0) { skipT = 1 / (8 + 22 * v) * (0.6 + 0.8 * random()); skipV = 0.45 + 0.55 * random(); }
            double metal = rock + 0.25 * scree;
            Ease(Synth.SGAIN + Synth.GRIND, Math.Min(0.7, metal * v * (0.55 + 0.45 * edge) * load * 0.7), dt);
            p[Synth.SRATE + Synth.GRIND] = (float)(0.6 + 0.8 * v);
            Ease(Synth.SGAIN + Synth.DRAG, Math.Min(0.6, (rock + 0.7 * scree) * v * (1 - 0.3 * edge) * load * 0.6 * (0.75 + 0.25 * skipV)), dt);
            p[Synth.SRATE + Synth.DRAG] = (float)(0.35 + 1.1 * v);
            Ease(G(Synth.L.rockBody), Math.Min(0.16, (rock + 0.5 * scree) * v * load * 0.16 * (0.7 + 0.3 * skipV)), dt);
            Freq(Synth.L.rockBody, 110 + 110 * v);
            Ease(Synth.SGAIN + Synth.SKID, Math.Min(0.45, (rock + 0.5 * scree) * scrub * (0.5 + 0.5 * v) * load * 0.55), dt);
            p[Synth.SRATE + Synth.SKID] = (float)(0.7 + 0.6 * scrub + 0.5 * v);
            double looseness = scree / Math.Max(1e-3, rock + scree);
            Stone(rock, scree, looseness, v, edge, scrub, load, dt);
            double hit = rock + 1.6 * scree;
            if (hit > 0.15 && spd > 0.3)
            {
                tickT -= dt;
                if (tickT <= 0)
                {
                    tickT = (1 / (8 + 40 * v + 30 * scrub)) * (0.4 + 1.2 * random()) / Math.Min(1.5, hit);
                    Burst(FilterType.bandpass, 1200 + 2300 * random() * (1 - 0.4 * looseness), 0.012 + 0.025 * random(), 0.2 * Math.Min(1, hit) * (0.5 + 0.5 * v), 0.9);
                    if (random() < 0.2 * (1 - 0.5 * looseness)) Burst(FilterType.lowpass, 250 + 300 * random(), 0.05 + 0.04 * random(), 0.22 * Math.Min(1, hit) * v, 0.8);
                }
            }
            else tickT = 0;
        }

        /// <summary>
        /// A board sliding a park jib (FEAT-555, not in TS), on the rock scrape's voices: a rail rings in the fine metallic
        /// band with the low body as the tube's hum; a box hisses in the coarse drag and the skid with only a trace of metal
        /// (the coping). Louder and brighter with speed, stuttering a little as the base skips. A board `across` it (0..1)
        /// scrapes: the skid comes in over a louder, lower ring. About to `tip` off (0..1) it chatters.
        /// </summary>
        void Grind(JibType jib, double spd, double across, double tip, double dt)
        {
            double v = Math.Min(1, spd / 10), lift = 0.4 + 0.6 * v;
            bool rail = jib == JibType.Rail;
            skipT -= dt;
            if (skipT <= 0) { skipT = 1 / (10 + 20 * v) * (0.6 + 0.8 * random()); skipV = 0.7 - 0.5 * tip + (0.3 + 0.5 * tip) * random(); }
            Ease(Synth.SGAIN + Synth.GRIND, (rail ? 0.55 : 0.08) * (1 + 0.3 * across) * lift * skipV, dt);
            p[Synth.SRATE + Synth.GRIND] = (float)((0.8 + 0.6 * v) * (1 - 0.2 * across));
            Ease(Synth.SGAIN + Synth.DRAG, (rail ? 0.08 : 0.35) * lift * skipV, dt);
            p[Synth.SRATE + Synth.DRAG] = (float)(0.6 + 0.9 * v);
            Ease(G(Synth.L.rockBody), rail ? 0.12 * lift : 0.04 * lift, dt);
            Freq(Synth.L.rockBody, rail ? 240 + 90 * v : 130 + 40 * v);
            Ease(Synth.SGAIN + Synth.SKID, ((rail ? 0 : 0.28) + 0.25 * across) * lift, dt);
            p[Synth.SRATE + Synth.SKID] = (float)(0.8 + 0.5 * v);
            var st = synth.stone.Params;
            st[StoneScrape.Gain] = Eased(st[StoneScrape.Gain], 0, dt);
        }

        /// <summary>the board landing on a jib: a ringing clank on a rail, a dull plastic knock on a box</summary>
        void Clank(JibType jib, double shock)
        {
            double g = 0.6 + 0.4 * Math.Min(1, shock * 3);
            if (jib == JibType.Rail)
            {
                Tone(1250, 0.35, 0.12 * g, OscType.triangle);
                Tone(2630, 0.22, 0.05 * g, OscType.sine);
                Burst(FilterType.bandpass, 3200, 0.05, 0.2 * g, 2);
            }
            else Burst(FilterType.bandpass, 1800, 0.06, 0.14 * g, 1.2);
            Burst(FilterType.lowpass, 260, 0.12, 0.35 * g);
        }

        /// <summary>
        /// The stone scrape (not in TS): the base rasps on any rock it slides over, more when it skids or edges; loose scree
        /// rasps less and lower. A hard edge on bare rock bites (a harsher upper band); scree never does.
        /// </summary>
        void Stone(double rock, double scree, double looseness, double v, double edge, double scrub, double load, double dt)
        {
            var st = synth.stone.Params;
            double rasp = (rock + 0.4 * scree) * v * load * (0.4 + 0.6 * Math.Max(scrub, 0.6 * edge));
            st[StoneScrape.Gain] = Eased(st[StoneScrape.Gain], Math.Min(0.18, rasp * 0.18), dt);
            st[StoneScrape.Rate] = (float)(20 + 50 * v + 30 * scrub);
            st[StoneScrape.Tone] = (float)((1000 + 900 * v) * (1 - 0.3 * looseness));
            st[StoneScrape.Bite] = (float)(rock * Math.Max(0, edge - 0.4) / 0.6);
        }

        /// <summary>the next frame's time, with the one-shots due by then played</summary>
        void Advance(double dt)
        {
            frame++;
            now = double.IsNaN(now) ? 0 : now + dt;
            for (int i = 0; i < timers.Count;)
                if (timers[i].at <= now + 1e-9) { var fn = timers[i].fn; timers.RemoveAt(i); fn(); }
                else i++;
        }

        /// <summary>
        /// One frame with the rider held still (a menu, the map, a paused replay): every continuous layer eases to silence and
        /// nothing new sounds. What was already on its way still plays, so it is not left for the next ride.
        /// </summary>
        public void Rest(double dt)
        {
            Advance(dt);
            double k = Math.Min(1, dt * LAYER_RATE);
            for (int i = 0; i < Synth.LAYERS; i++) Lerp(Synth.GAIN + i, 0, k);
            for (int i = 0; i < Synth.SCRAPES; i++) Lerp(Synth.SGAIN + i, 0, k);
            Lerp(Synth.RUMBLE, 0, k);
            Lerp(Synth.LIFT, 0, k);
            var st = synth.stone.Params;
            st[StoneScrape.Gain] = Eased(st[StoneScrape.Gain], 0, dt);
            Board?.Rest(dt);
        }

        /// <summary>the rider was put somewhere else: a move is not a landing, a step off a lift or a binding closing</summary>
        public void Placed(IRideSounds r)
        {
            wasOnGround = r.onGround;
            wasRiding = r.onLift;
            wasGrind = r.grind != null;
            wasStrap = r.strapState;
            wasSkate = r.skate;
            Board?.Forget();
        }

        /// <summary>one frame of `dt` seconds (TS GameAudio.update)</summary>
        public void Update(IRideSounds r, double dt)
        {
            Advance(dt);
            bool riding = r.onLift;
            double k = Math.Min(1, dt * LAYER_RATE), spd = r.speed;
            bool onSnow = r.onGround && !riding && spd > 0.3 && !r.unstrapped && r.grind == null;
            var s = r.surface; var sn = r.snow;
            double hard = Math.Min(1, s.Rock + s.Scree + 0.8 * sn.ice);
            double snowLeft = 1 - Math.Min(1, s.Rock + 0.6 * s.Scree);
            double groomed = sn.groomed, powder = Math.Min(1, sn.powder + 0.8 * sn.slush);
            double crust = Math.Min(1, sn.chop + Math.Max(0, 1 - groomed - hard) * Math.Min(1, Math.Max(0, (r.slopeDeg - 25) / 15)) * (s.Canopy < 0.3 ? 1 : 0.3));
            double v = Math.Min(1, spd / 25);
            bool layers = onSnow && !Recorded;
            // flow layers
            Lerp(G(Synth.L.flowGroom), layers ? (0.05 + 0.3 * v * groomed) * snowLeft : 0, k);
            Freq(Synth.L.flowGroom, 1800 + 60 * spd);
            Lerp(G(Synth.L.flowPow), layers ? (0.05 + 0.35 * v * powder) * snowLeft : 0, k);
            Freq(Synth.L.flowPow, 250 + 20 * spd + 350 * sn.slush);
            Lerp(Synth.RUMBLE, layers ? 0.08 * v * powder * snowLeft : 0, k);
            p[Synth.RUMBLE_F] = (float)(38 + spd * 0.6);
            Lerp(G(Synth.L.flowHard), layers ? (0.04 + 0.3 * v * hard) * snowLeft : 0, k);
            Freq(Synth.L.flowHard, 3000 + 120 * spd);
            // crust: crackle by gating the layer with random pops
            crackleT -= dt;
            if (layers && crust > 0.1 && crackleT <= 0) { crackleT = 0.03 + random() * 0.12 / Math.Max(0.2, crust * v); p[G(Synth.L.flowCrust)] = (float)(0.12 * crust * v * snowLeft); }
            else Lerp(G(Synth.L.flowCrust), 0, k);
            // carve: toe vs heel by edge sign; skid chatter
            double edge = Math.Abs(r.edgeAngle);
            double hiss = onSnow ? r.hardCarve * Math.Min(1, Math.Abs(r.lateralG) / 2.5) : 0;
            double carveG = layers ? Math.Min(0.5 + 0.2 * hiss, (0.03 + 0.5 * edge * v) * (0.5 + 0.5 * groomed + 0.6 * hard) * (1 + 0.6 * hiss)) * snowLeft : 0;
            double toe = r.edgeAngle * r.toeSign;
            Lerp(G(Synth.L.carveToe), toe > 0 ? carveG : 0, k);
            Lerp(G(Synth.L.carveHeel), toe < 0 ? carveG : 0, k);
            Freq(Synth.L.carveToe, 2600 + 1200 * edge + 30 * spd + 1500 * hiss);
            Freq(Synth.L.carveHeel, 1700 + 900 * edge + 30 * spd + 1200 * hiss);
            double scrub = Math.Max(r.skid, r.scrape);
            Lerp(G(Synth.L.skidL), layers ? Math.Min(0.5, scrub * 0.5 * (0.6 + 0.4 * v) * (1 + hard)) * snowLeft : 0, k);
            Freq(Synth.L.skidL, 4500 + 2000 * scrub);
            // about to come off a rail, the recorded board scrapes where TS's creaks
            if (r.grind is JibType jib) Grind(jib, spd, Recorded ? Math.Max(r.scrape, r.tipping) : r.scrape, r.tipping, dt);
            else RockScrape(r, onSnow, dt);
            // wind
            double windV = Recorded ? 0 : (riding ? 0.25 : 1) * (onSnow ? 1 - 0.45 * Math.Min(1, s.Rock + 0.5 * s.Scree) : 1);
            Lerp(G(Synth.L.windLo), Math.Min(0.5, Math.Max(0, spd - 6) * 0.018 * (r.tuck ? 1.4 : 1)) * windV, k);
            Freq(Synth.L.windLo, 200 + 25 * spd);
            Lerp(G(Synth.L.windHi), Math.Min(0.12, Math.Max(0, spd - 20) * 0.012) * windV * (onSnow ? snowLeft : 1), k);
            Freq(Synth.L.windHi, 2000 + 40 * spd);
            Lerp(Synth.LIFT, riding ? Synth.LIFT_HUM : 0, k);
            // breathing on foot
            double ex = r.onFoot ? r.exertion : 0;
            breathT += dt * (0.3 + 0.6 * ex);
            double env = Math.Max(0, Math.Sin(breathT * Math.PI * 2));
            Lerp(G(Synth.L.breath), r.onFoot ? (0.006 + 0.07 * ex) * env * env : 0, k);
            Freq(Synth.L.breath, 650 + 350 * env);
            if (r.strapState != wasStrap && r.strapState != StrapState.None) Bindings(r.strapState == StrapState.On);
            wasStrap = r.strapState;
            if (r.discipline == Discipline.Board && r.skate != wasSkate && (r.skate == SkateState.Unclip || r.skate == SkateState.Clip))
                SkateClip(r.skate == SkateState.Clip, r.skateUnclip);
            wasSkate = r.skate;
            // one-shots
            if (wasOnGround && !r.onGround && r.airTime < 0.05 && r.lastHit != "ramp")
            {
                if (r.onFoot) Burst(FilterType.lowpass, 600, 0.1, 0.15);
                else if (Recorded) Board.Leaves(r.vz / 7);
                else Jump(Math.Min(1, r.vz / 7));
            }
            if (r.grind is JibType onto && !wasGrind) Clank(onto, r.landingShock);
            else if (!wasOnGround && r.onGround && !r.onFoot)
            {
                if (Recorded) Board.Lands(r); else Landing(r.landingShock, powder);
            }
            wasGrind = r.grind != null;
            if (r.crashed > 1.15) Crash();
            if (r.lastHit == "ramp") Ramp();
            else if (r.lastHit == "graze") Thump(GrazeThump);
            brushT -= dt;
            if (!Recorded) Creaks(r, onSnow, dt);
            double shrub = onSnow && spd > 1.5 ? s.Shrub : 0;
            if (spd > 1.5) shrub = Math.Max(shrub, Boughs); // a crown is brushed in the air too
            Boughs = 0;
            if (shrub > 0.05 && (brushT <= 0 || wasShrub <= 0.05)) { brushT = 0.1 + random() * 0.15; ShrubBrush(shrub, Math.Min(1, spd / 15)); }
            wasShrub = shrub;
            if (riding && !wasRiding) Boards();
            if (!riding && wasRiding) StepsOff(r);
            if (r.chairPassed)
            {
                if (Board != null) Board.Tower(); else TowerClunk();
            }
            if (Recorded) Board.Step(r, onSnow, snowLeft, dt); else Board?.Rest(dt); // after Lands, which reads the time in the air
            wasOnGround = r.onGround;
            wasRiding = riding;
            if (r.treeThump > 0) TreePuff(r.treeThump); // TS RideFrame calls treePuff after audio.update
            ForestParams(r, dt, k);
        }

        /// <summary>
        /// the forest's shelf and tail from where you hear (ForestMix): the rider's canopy eased as the light's is
        /// (about 2 s), the snow's shares with the layers' ease so a patch of ice doesn't step the filters
        /// </summary>
        void ForestParams(IRideSounds r, double dt, double k)
        {
            if (dt > 0) // a NaN or negative frame leaves the eased inputs where they were
            {
                double c = r.surface.Canopy;
                riderCanopy += ((c > 0 ? Math.Min(1, c) : 0) - riderCanopy) * Math.Min(1, dt * ForestMix.CanopyRate);
                soft += (ForestMix.Soft(r.snow) - soft) * k;
                hard += (ForestMix.Hard(r.snow) - hard) * k;
            }
            double stand = ForestMix.Stand(r.listenerCanopy, riderCanopy);
            var fp = synth.forest.Params;
            fp[ForestBus.ShelfDb] = (float)ForestMix.ShelfDb(stand, soft, hard);
            fp[ForestBus.WetHz] = (float)ForestMix.WetHz(soft, hard);
            fp[ForestBus.WetGain] = (float)ForestMix.WetGain(stand, soft, hard);
        }
    }
}
