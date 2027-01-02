using System;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The board on the snow, on the main thread: reads the ride each frame, keeps the little histories the sounds need (how
    /// new an edge, a slide or a landing is), writes <see cref="BoardVoice.Params"/> through <see cref="BoardMix"/>, and
    /// plays the take-offs and landings. Its draws are its own, so the rest of the ride sounds draw as they always have.
    /// </summary>
    public sealed class BoardSound
    {
        /// <summary>s: how long a slide or a push stays new while it is held</summary>
        const double BrakeFades = 1.1, PushFades = 0.55;
        /// <summary>s: a set edge's slice, and the ride away after a landing</summary>
        const double SliceFades = 0.3, AwayFades = 0.5;
        /// <summary>the edge that sets a new slice, and the one that lets go of the last</summary>
        const double EdgeSets = 0.3, EdgeLetsGo = 0.15;
        /// <summary>s: a level's rise and fall on the snow, and its fall once the board has left it</summary>
        const double Rise = 0.03, Fall = 0.12, Leave = 0.012;
        /// <summary>s off the snow, and the shock, under which a touch is the ground's own shape and not a landing</summary>
        const double Skim = 0.12, SoftTouch = 0.05;
        /// <summary>a jump's landing is at least this big after AirFull s: a replay carries no shock</summary>
        const double AirSize = 0.3, AirFull = 1.5;
        /// <summary>the rider's own chair over a tower, as loud as another chair close by (LiftSounds)</summary>
        const double ClunkLevel = 0.6;
        /// <summary>getting on, the board set down at the top, and the chair he left</summary>
        const double SeatLevel = 0.55, StandLevel = 0.3, EmptyLevel = 0.25;

        readonly SoundTakes _takes;
        readonly Rng _random;
        readonly Action<Voice> _play;
        readonly float[] _params;
        readonly float[] _gain = new float[SoundTakes.Steady], _high = new float[SoundTakes.Steady];
        readonly TakePicker[] _pickers = Enumerable.Range(0, 3).Select(_ => new TakePicker(false)).ToArray();
        readonly TakePicker _clunks = new TakePicker(false);
        readonly Fresh _brake = new Fresh(BrakeFades), _push = new Fresh(PushFades);
        double _slice, _away, _air;
        int _setSide;

        public BoardSound(BoardVoice voice, SoundTakes takes, uint seed, Action<Voice> play)
        {
            _params = voice.Params;
            _takes = takes;
            _random = new Rng(seed);
            _play = play;
            RiderVoice = new RiderVoice(takes, _random, play);
        }

        public RiderVoice RiderVoice { get; }
        public GroomedSound Groomed { get; set; }

        /// <summary>one ridden frame; <paramref name="onSnow"/> as RideAudio has it, <paramref name="snowLeft"/> between the rocks</summary>
        public void Step(IRideSounds r, bool onSnow, double snowLeft, double dt)
        {
            if (!(dt > 0)) dt = 0; // a NaN or negative frame leaves the histories where they were
            double edge = SnowShares.Unit(Math.Abs(r.edgeAngle)), side = r.edgeAngle * r.toeSign;
            double scrub = SnowShares.Unit(Math.Max(r.skid, r.scrape));
            double pull = SnowShares.Unit(Math.Abs(r.lateralG) / 1.5);
            var frame = new BoardFrame
            {
                Speed = r.speed,
                Snow = SnowShares.Of(r.snow, r.slopeDeg, r.surface.Canopy),
                SnowLeft = snowLeft,
                OnSnow = onSnow,
                Edge = edge,
                Toe = side > 0,
                Drive = SnowShares.Unit(r.hardCarve) * SnowShares.Unit(Math.Abs(r.lateralG) / 2.5),
                Scrub = scrub,
                Give = Math.Max(Strain(r), SnowShares.Unit(r.tipping)),
                FreshScrub = _brake.Step(onSnow ? scrub : 0, dt),
                FreshPush = _push.Step(onSnow ? Math.Max(scrub, edge * (0.35 + 0.65 * pull)) : 0, dt),
                Slice = Slice(onSnow ? edge : 0, side, dt),
                Away = _away *= Math.Exp(-dt / AwayFades),
                Tuck = r.tuck,
                OnLift = r.onLift,
                Rock = r.surface.Rock + 0.5 * r.surface.Scree,
                Groomed = Groomed,
            };
            BoardMix.Of(frame, _gain, _high);
            for (int i = 0; i < SoundTakes.Steady; i++)
            {
                _params[BoardVoice.High + i] = _high[i];
                Ease(i, _gain[i], dt, onSnow || i == (int)BoardSlot.Wind ? Fall : Leave);
            }
            _air = r.onGround || r.onLift ? 0 : _air + dt;
            RiderVoice.Step(r, dt);
        }

        /// <summary>how near Arcade's press is to going, 0..1 over its last third; Realistic's is <see cref="IRideSounds.tipping"/></summary>
        public static double Strain(IRideSounds r) =>
            r.pressing ? SnowShares.Unit((Math.Abs(r.pressBalance) - 0.65) / 0.35) : 0;

        /// <summary>1 as the edge sets, on either side, then fading; the board turning round keeps its side of the hill</summary>
        double Slice(double edge, double side, double dt)
        {
            int now = side > 0 ? 1 : -1;
            if (edge < EdgeLetsGo) _setSide = 0;
            else if (edge >= EdgeSets && now != _setSide)
            {
                _setSide = now;
                return _slice = 1;
            }
            return _slice *= Math.Exp(-dt / SliceFades);
        }

        void Ease(int slot, float target, double dt, double fall)
        {
            float from = _params[BoardVoice.Gain + slot];
            _params[BoardVoice.Gain + slot] = (float)(from + (target - from) * Math.Min(1, dt / (target > from ? Rise : fall)));
        }

        /// <summary>one frame with the rider held still: every sound eases out, and nothing said later is left waiting</summary>
        public void Rest(double dt)
        {
            for (int i = 0; i < SoundTakes.Steady; i++) Ease(i, 0, dt, Fall);
            Forget();
        }

        /// <summary>the rider was put somewhere else, or held: no slide, edge, landing or word carries over</summary>
        public void Forget()
        {
            _brake.Clear();
            _push.Clear();
            _slice = _away = _air = 0;
            _setSide = 0;
            RiderVoice.Forget();
        }

        /// <summary>the board leaves the snow: a small flick, then only the air; <paramref name="pop"/> 0..1</summary>
        public void Leaves(double pop)
        {
            double k = SnowShares.Unit(pop);
            if (k < 0.15) return; // rolling off a bump is no pop
            Burst(FilterType.bandpass, 700 + 500 * k, 0.07, 0.1 + 0.12 * k, 0.9, 350);
        }

        /// <summary>
        /// The board touches down after <see cref="_air"/>. The snow gives the front and the end (a crack and a scatter on
        /// ice, a tight crunch on a groomer, a soft dump in powder); how hard gives the weight.
        /// </summary>
        public void Lands(IRideSounds r)
        {
            double shock = SnowShares.Unit(r.landingShock), size = Math.Max(shock, AirSize * SnowShares.Unit(_air / AirFull));
            if (_air < Skim && shock < SoftTouch) return;
            var snow = LandingOn(r);
            _away = Math.Max(_away, size);
            double k = 0.12 + 0.88 * size;
            switch (snow)
            {
                case BoardSlot.LandPowder:
                    Thud(80, 38, 0.35 + 0.35 * size, 0.4 * k);
                    Burst(FilterType.lowpass, 230, 0.5 + 0.5 * size, 0.85 * k, 0, 90);
                    Recording(snow, 0.5 * k, 0.9 - 0.15 * size, 900 + 600 * size);
                    break;
                case BoardSlot.LandIce:
                    Burst(FilterType.highpass, 2600, 0.03 + 0.02 * size, 0.42 * k, 1);
                    Thud(240, 120, 0.07 + 0.05 * size, 0.42 * k);
                    Thud(110, 60, 0.12 + 0.1 * size, 0.55 * k);
                    Recording(snow, 0.3 * k, 1.1 - 0.1 * size, 9000);
                    break;
                default:
                    Thud(120, 46, 0.14 + 0.16 * size, 0.95 * k);
                    Burst(FilterType.lowpass, 420, 0.09 + 0.07 * size, 1.1 * k, 0, 180); // the middle a small speaker can play
                    Burst(FilterType.bandpass, 950, 0.06 + 0.03 * size, 0.7 * k, 0.8, 600);
                    Recording(snow, 0.45 * k, 1.05 - 0.15 * size, 1500 + 1500 * size);
                    break;
            }
            if (!(r.crashed > 0)) RiderVoice.Landed(shock, _air);
        }

        /// <summary>the landing the snow under the board makes</summary>
        static BoardSlot LandingOn(IRideSounds r) => SnowShares.Of(r.snow, r.slopeDeg, r.surface.Canopy)
            .Landing(SnowShares.Unit(r.surface.Rock + 0.6 * r.surface.Scree));

        /// <summary>the chair he rides goes over a tower's wheels</summary>
        public void Tower() => Recording(_takes.LiftClunk, _clunks, ClunkLevel, 1, 9000);

        /// <summary>the seat takes his weight: the chair's own knock, slow and dull, felt more than heard</summary>
        public void Boards() => Recording(_takes.LiftClunk, _clunks, SeatLevel, 0.6, 1800);

        /// <summary>he stands up at the top: the board comes down on the snow that is there</summary>
        public void StepsOff(IRideSounds r) => Recording(LandingOn(r), StandLevel, 1.1, 2200);

        /// <summary>the empty chair swings on round the wheel behind him</summary>
        public void ChairGoesOn() => Recording(_takes.LiftClunk, _clunks, EmptyLevel, 0.85, 3500);

        double Between(double low, double high) => low + (high - low) * _random.next();
        /// <summary>a hit's level, within 1.5 dB either way</summary>
        double Level(double gain) => gain * Math.Pow(10, Between(-1.5, 1.5) / 20);
        double Pitch() => Between(0.93, 1.07);

        /// <summary>the weight of a hit: a low tone dropping as it dies</summary>
        void Thud(double from, double to, double seconds, double gain)
        {
            double pitch = Pitch();
            _play(new Voice
            {
                tone = true, osc = OscType.sine, arg = from, freq = from * pitch, sweep = to * pitch, dur = seconds * Between(0.9, 1.1),
                gain = Level(gain),
            });
        }

        void Burst(FilterType type, double freq, double seconds, double gain, double q, double sweep = 0) => _play(new Voice
        {
            filter = type, arg = freq, freq = freq * Pitch(), dur = seconds * Between(0.9, 1.1), gain = Level(gain), q = q, sweep = sweep,
            loopStart = Between(0, 1.5), offset = Between(0, 1.5),
        });

        void Recording(BoardSlot slot, double gain, double rate, double corner) =>
            Recording(_takes.Of(slot), _pickers[slot - BoardSlot.LandPowder], gain, rate, corner);

        void Recording(Take[] takes, TakePicker picker, double gain, double rate, double corner)
        {
            int i = picker.Next(takes.Length, _random.next());
            if (i >= 0) _play(Voice.Of(takes[i], Level(gain), rate * Pitch(), corner));
        }

        /// <summary>How new a push is: it jumps with the push and fades while the push is held, and a second one counts afresh</summary>
        sealed class Fresh
        {
            /// <summary>s: how fast a push let go is forgotten</summary>
            const double Forgets = 0.25;
            readonly double _fades;
            double _used;

            public Fresh(double fades) { _fades = fades; }

            public double Step(double push, double dt)
            {
                _used += (push - _used) * (1 - Math.Exp(-dt / (push > _used ? _fades : Forgets)));
                return Math.Max(0, push - _used);
            }

            public void Clear() => _used = 0;
        }
    }
}
