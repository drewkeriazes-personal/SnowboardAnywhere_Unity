using System;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>the moments the gauge round the speed shows, the one that matters most first; one at a time</summary>
    public enum Moment { None, Rail, Air, Catch, Jump, Grip, Powder }

    /// <summary>what a mark means; its length, place or word says the same without the colour</summary>
    public enum Tone { None, Plain, Good, Caution, Danger }

    /// <summary>a coloured stretch of the arc, in degrees off its top, + right</summary>
    public readonly struct Zone : IEquatable<Zone>
    {
        public readonly double From, To;
        public readonly Tone Tone;
        public Zone(double from, double to, Tone tone) { From = from; To = to; Tone = tone; }
        public bool Equals(Zone o) => From == o.From && To == o.To && Tone == o.Tone;
    }

    /// <summary>all the gauge draws; equal looks draw the same, so only a new one is painted</summary>
    public struct GaugeLook : IEquatable<GaugeLook>
    {
        public Zone A, B;
        /// <summary>the pointer's place on the arc (deg), and the thin line at its top instead for a fill from the middle</summary>
        public double Marker;
        public bool Middle;
        /// <summary>the board from above, his travel up (deg, + right): its lit edge (+1 its right) and a sinking front end</summary>
        public double Board;
        public int Edge;
        public Tone EdgeTone;
        public bool Nose, Skis;

        public bool Equals(GaugeLook o) => A.Equals(o.A) && B.Equals(o.B) && Marker == o.Marker && Middle == o.Middle && Board == o.Board
            && Edge == o.Edge && EdgeTone == o.EdgeTone && Nose == o.Nose && Skis == o.Skis;
    }

    /// <summary>
    /// What the gauge round the speed shows, apart from how it is drawn (<see cref="RideGauge"/> paints it): the moment that needs
    /// him, and that moment's arc, word and board. Easy riding is none of them. A frame makes no garbage.
    /// </summary>
    public sealed class RideGaugeState
    {
        /// <summary>half the arc (deg)</summary>
        public const double End = 60;
        /// <summary>
        /// the grip's share (<see cref="RideReading.Grip"/>) it shows from and goes under, and the ones it is near the limit from
        /// and no longer under. Relaxed linked turns on a groomer use up to 0.32, a full carve all of it
        /// </summary>
        public const double GripFrom = 0.6, GripTo = 0.4, NearFrom = 0.85, NearTo = 0.75;
        /// <summary>how long the grip is held before it shows (s), past a bump's knock, and below what speed it never does</summary>
        const double GripAfter = 0.12, GripSpeed = 2;
        /// <summary>the chance a second a catch shows from, the conditions line's "catchy", and the share of a butter's hang</summary>
        const double CatchFrom = 0.5, HangFrom = 0.4;
        /// <summary>how far an edge is toward washing out where the conditions line says it lets go</summary>
        const double LettingGo = 0.5;
        const double SinkFrom = 0.15, SinkTo = 0.05, SinkSlowest = 1;
        /// <summary>where the powder's slow end stops on the arc (deg)</summary>
        const double SlowTo = -24;
        /// <summary>the turn in the air (rad) from which the landing shows, and how near the snow the word comes (s)</summary>
        const double Turned = Math.PI / 6, NearSnow = 0.6;
        /// <summary>the arc's degrees for one of the board's in the air: square across is its end</summary>
        const double PerDegree = End / 90;
        /// <summary>the balance where the rail's ends start, sooner the faster it runs</summary>
        const double Tips = 0.6, TipsLeast = 0.3, TipsMost = 0.75;
        /// <summary>how fast the marks and the little board ease to their place (per second)</summary>
        const double Ease = 14;
        const double Deg = 180 / Math.PI;

        /// <summary>
        /// the gauge's top over the panel's bottom (panel px, Hud.uss's 14 and RideGauge's fan), what the camera leaves over it, and
        /// the most of the picture it leaves, however small the window or big the UI scale
        /// </summary>
        public const float Top = 174, Gap = 26, RoomMost = 0.3f;

        /// <summary>the share of a panel `height` px high that the rider's board stays over (0 for no gauge, or no layout yet)</summary>
        public static float Room(bool gauge, float height) => gauge && height > 0 ? Math.Min(RoomMost, (Top + Gap) / height) : 0;

        /// <summary>the moment shown, None for only the speed</summary>
        public Moment Moment { get; private set; }
        /// <summary>as it is now; it stays as it was while the gauge fades out</summary>
        public GaugeLook Look { get; private set; }
        /// <summary>the grip is near its limit</summary>
        public bool Near { get; private set; }
        public string Word { get; private set; } = "";
        public Tone WordTone { get; private set; }

        double _left, _gripFor, _fill, _turn;
        int _side = 1, _toe;
        bool _tipping;

        /// <summary>only the speed, at once</summary>
        public void Clear() { Moment = Moment.None; _left = _gripFor = 0; Near = false; }

        /// <summary>`now`: the rider, not riding for none of it; `jump`: the speed's own state, with the park jump ahead</summary>
        public void Update(double dt, in RideReading now, SpeedReadoutState jump)
        {
            if (!now.Riding) { Clear(); return; }
            double grip = now.Speed > GripSpeed ? Math.Abs(now.Grip) : 0; // a NaN fails every test below
            _gripFor = grip >= GripFrom ? _gripFor + dt : 0;
            Near = grip >= (Near ? NearTo : NearFrom);
            var due = Due(now, jump.Gauge, grip);
            bool fresh = false;
            if (due != Moment.None && (due <= Moment || Moment == Moment.None || (_left -= dt) <= 0))
            {
                fresh = due != Moment;
                Moment = due;
                _left = Hold(due);
            }
            else if (due == Moment.None && Moment != Moment.None && (_left -= dt) <= 0) Moment = Moment.None;
            if (Moment == Moment.None) return;
            double k = fresh ? 1 : 1 - Math.Exp(-Ease * dt);
            // the grip runs on through its hold, over to the other edge; the rest stay as they were
            if (Moment == due || Moment == Moment.Grip) Show(now, jump, fresh, k);
        }

        /// <summary>how long a moment outlives itself (s): the grip's longer than an edge change, so linked turns never flicker</summary>
        static double Hold(Moment m) => m switch
        {
            Moment.Grip => 1.2,
            Moment.Catch => 0.5,
            Moment.Powder => 0.8,
            Moment.Jump => 0.2,
            _ => 0.3,
        };

        Moment Due(in RideReading now, bool jump, double grip)
        {
            if (now.OnRail) return Moment.Rail;
            if (now.InAir && (Math.Abs(now.Spin) >= Turned || Math.Abs(now.Flip) >= Turned)) return Moment.Air;
            double least = Moment == Moment.Catch ? 0.5 : 1;
            if (now.CatchRisk >= CatchFrom * least || now.Hang >= HangFrom * least) return Moment.Catch;
            if (jump) return Moment.Jump;
            bool gripping = Moment == Moment.Grip ? grip >= GripTo : _gripFor >= GripAfter || now.Washout > LettingGo;
            bool sinks = now.NoseSink >= (Moment == Moment.Powder ? SinkTo : SinkFrom) && now.Speed > SinkSlowest;
            if (sinks && !(gripping && Near)) return Moment.Powder;
            return gripping ? Moment.Grip : Moment.None;
        }

        void Show(in RideReading now, SpeedReadoutState jump, bool fresh, double k)
        {
            var g = new GaugeLook { Skis = now.Toe == 0 };
            switch (Moment)
            {
                case Moment.Rail: Rail(now, ref g, fresh); break;
                case Moment.Air: Air(now, ref g); break;
                case Moment.Catch: Catch(now, ref g); break;
                case Moment.Jump:
                    g.A = new Zone(-End + 2 * End * SpeedReadoutState.LandsFrom, -End + 2 * End * SpeedReadoutState.LandsTo, Tone.Good);
                    g.Marker = -End + 2 * End * jump.Marker;
                    Say(jump.Word, jump.Word == "GOOD" ? Tone.Good : Tone.Caution);
                    break;
                case Moment.Grip: Grip(now, ref g, fresh, k); break;
                case Moment.Powder:
                    g.A = new Zone(-End, SlowTo, Tone.Caution);
                    g.Marker = -End + (SlowTo + End) * now.Speed / Math.Max(0.1, now.SinkSpeed);
                    g.Nose = true;
                    Say("NOSE SINKING", Tone.Caution);
                    break;
            }
            Board(now.Turn, ref g, fresh, k);
            g.Marker = Round(Math.Max(-End, Math.Min(End, g.Marker)));
            Look = g;
        }

        void Say(string word, Tone tone) { Word = word; WordTone = tone; }

        void Rail(in RideReading now, ref GaugeLook g, bool fresh)
        {
            double from = Math.Max(TipsLeast, Math.Min(TipsMost, Tips / Math.Max(1e-3, now.Haste))), off = Math.Abs(now.Balance);
            _tipping = off >= from - (_tipping && !fresh ? 0.05 : 0);
            g.A = new Zone(-End, Round(-End * from), Costs(now.LoadedSide < 0));
            g.B = new Zone(Round(End * from), End, Costs(now.LoadedSide > 0));
            g.Marker = End * now.Balance;
            // along the rail it tips over an edge; across it, over an end
            double along = Math.Cos(now.Turn);
            if (off > 0.1 && Math.Abs(along) > 0.5) Light(ref g, now.Balance * along, _tipping ? Tone.Caution : Tone.Plain);
            Say(_tipping ? "TIPPING" : "BALANCE", _tipping ? Tone.Caution : Tone.Plain);
        }

        /// <summary>a rail's end, or the one he slams over</summary>
        static Tone Costs(bool slams) => slams ? Tone.Danger : Tone.Caution;

        void Air(in RideReading now, ref GaugeLook g)
        {
            double clean = Round(Sim.LandingAim.Clean * Deg * PerDegree);
            // upside down no way round is clean
            if (now.Upright) g.A = new Zone(-clean, clean, Tone.Good);
            g.Marker = now.Off * Deg * PerDegree;
            if (now.ToSnow > NearSnow || now.Upright && now.Lined) Say("", Tone.None);
            else if (!now.Upright) Say(Math.Abs(now.Flip) % (2 * Math.PI) > Math.PI ? "FINISH THE FLIP" : "LEVEL OUT", Tone.Caution);
            // past square across he goes on to the other end, short of it he comes back
            else Say(now.Off * now.Spin < 0 ? "TURN MORE" : "TURN BACK", Tone.Caution);
        }

        void Catch(in RideReading now, ref GaugeLook g)
        {
            int side = now.CatchSide < 0 ? -1 : 1;
            g.A = side < 0 ? new Zone(-End, -2, Tone.Danger) : new Zone(2, End, Tone.Danger);
            g.Middle = true;
            Light(ref g, side, Tone.Danger);
            Say(now.Toe == 0 ? side < 0 ? "LEFT EDGE!" : "RIGHT EDGE!" : side == now.Toe ? "TOE EDGE!" : "HEEL EDGE!", Tone.Danger);
        }

        void Grip(in RideReading now, ref GaugeLook g, bool fresh, double k)
        {
            double to = now.Speed > GripSpeed ? Math.Max(-1, Math.Min(1, now.Grip)) : 0;
            if (double.IsNaN(to)) to = 0;
            if (now.Toe != _toe) { _fill = -_fill; _side = -_side; } // turned round: the same edge is the board's other side now
            _toe = now.Toe;
            _fill = fresh ? 0 : _fill + (to - _fill) * k;
            if (Math.Abs(_fill) > 0.03) _side = Math.Sign(_fill);
            var tone = Near ? Tone.Caution : Tone.Plain;
            double at = Round(End * _fill);
            g.A = new Zone(Math.Min(0, at), Math.Max(0, at), tone);
            g.Middle = true;
            if (at != 0) Light(ref g, _side, tone);
            string edge = now.Toe == 0 ? _side < 0 ? "LEFT" : "RIGHT" : _side == now.Toe ? "TOE" : "HEEL";
            Say(now.Washout > LettingGo ? "LETTING GO" : edge, tone);
        }

        static void Light(ref GaugeLook g, double side, Tone tone) { g.Edge = Math.Sign(side); g.EdgeTone = tone; }

        /// <summary>
        /// the board eased toward its angle. Its two ends look alike, so one that turns round under him stays put, and then its
        /// left is the picture's right
        /// </summary>
        void Board(double turn, ref GaugeLook g, bool fresh, double k)
        {
            if (double.IsNaN(turn)) turn = _turn;
            if (fresh) _turn = turn;
            double halves = Math.Round((turn - _turn) / Math.PI);
            _turn += (turn - halves * Math.PI - _turn) * k;
            _turn = Math.IEEERemainder(_turn, 2 * Math.PI);
            if (Math.Abs(halves % 2) == 1) g.Edge = -g.Edge;
            g.Board = Round(_turn * Deg);
        }

        /// <summary>to a quarter of a degree, finer than a pixel on the arc, so a mark at rest is not painted again</summary>
        static double Round(double deg) => double.IsNaN(deg) ? 0 : Math.Round(deg * 4) / 4;
    }
}
