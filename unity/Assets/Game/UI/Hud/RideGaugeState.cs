using System;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// what the gauge round the speed says, the one that matters most first; one at a time. None is easy riding: the grip in use
    /// and no word
    /// </summary>
    public enum Moment { None, Lost, Air, Catch, Jump, Grip, Powder }

    /// <summary>
    /// what a mark means: green is ideal, amber near a limit, the alarm amber too, but wide, and red what has failed. Green to land in is a band with the marker over it, green grip a bar filled from the middle. Its length, place or word says the same without the colour
    /// </summary>
    public enum Tone { None, Good, Caution, Alarm, Failed }

    /// <summary>a coloured stretch of the arc, in degrees off its top, + right</summary>
    public readonly struct Zone : IEquatable<Zone>
    {
        public readonly double From, To;
        public readonly Tone Tone;
        public Zone(double from, double to, Tone tone) { From = from; To = to; Tone = tone; }
        public bool Equals(Zone o) => From == o.From && To == o.To && Tone == o.Tone;
    }

    /// <summary>what lies on the arc</summary>
    public struct ArcMarks : IEquatable<ArcMarks>
    {
        public Zone A;
        /// <summary>the pointer's place on the arc (deg), and the thin line at its top instead for a fill from the middle</summary>
        public double Marker;
        public bool Middle;
        public bool Equals(ArcMarks o) => A.Equals(o.A) && Marker == o.Marker && Middle == o.Middle;
    }

    /// <summary>all the gauge draws; equal looks draw the same, so only a new one is painted</summary>
    public struct GaugeLook : IEquatable<GaugeLook>
    {
        /// <summary>the arc's marks, the ones they take over from, and how far they have (0..1)</summary>
        public ArcMarks Arc, Was;
        public double Mix;
        /// <summary>the board from above, his travel up (deg, + right): its lit edge (+1 its right) and a sinking front end</summary>
        public double Board;
        public int Edge;
        public Tone EdgeTone;
        public bool Nose, Skis;

        public bool Equals(GaugeLook o) => Arc.Equals(o.Arc) && Mix == o.Mix && (Mix == 1 || Was.Equals(o.Was)) && Board == o.Board
            && Edge == o.Edge && EdgeTone == o.EdgeTone && Nose == o.Nose && Skis == o.Skis;
    }

    /// <summary>
    /// What the gauge round the speed shows, apart from how it is drawn (<see cref="RideGauge"/> paints it). It is up the whole
    /// ride: the arc fills with the grip in use, and a moment that needs him takes the arc over, with its word, and hands it back.
    /// A frame makes no garbage.
    /// </summary>
    public sealed class RideGaugeState
    {
        /// <summary>half the arc (deg)</summary>
        public const double End = 60;
        /// <summary>
        /// the grip's share (<see cref="RideReading.Grip"/>) the edge is named from and goes under, and the ones it is near the
        /// limit from and no longer under. Relaxed linked turns on a groomer use up to 0.32, a full carve all of it
        /// </summary>
        public const double GripFrom = 0.6, GripTo = 0.4, NearFrom = 0.85, NearTo = 0.75;
        /// <summary>less than this share is a flat base, an empty arc</summary>
        const double Flat = 0.04;
        /// <summary>how long the grip is held before it is named (s), past a bump's knock, and below what speed there is none</summary>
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
        /// <summary>how fast the marks and the little board ease to their place (per second)</summary>
        const double Ease = 14;
        /// <summary>how long one moment's marks take to go over into the next's, and a lost edge stays red (s)</summary>
        const double Over = 0.18, LostFor = 1;
        const double Deg = 180 / Math.PI;

        /// <summary>
        /// the gauge's top over the panel's bottom (panel px, Hud.uss's 14 and RideGauge's arc at its widest), what the camera leaves over it, and
        /// the most of the picture it leaves, however small the window or big the UI scale
        /// </summary>
        public const float Top = 116, Gap = 26, RoomMost = 0.3f;

        /// <summary>the share of a panel `height` px high that the rider's board stays over (0 for no gauge, or no layout yet)</summary>
        public static float Room(bool gauge, float height) => gauge && height > 0 ? Math.Min(RoomMost, (Top + Gap) / height) : 0;

        /// <summary>it is up: he is riding</summary>
        public bool Shown { get; private set; }
        /// <summary>the moment that has the arc and the word</summary>
        public Moment Moment { get; private set; }
        /// <summary>as it is now; it stays as it was while the gauge fades out</summary>
        public GaugeLook Look { get; private set; }
        /// <summary>the grip is near its limit</summary>
        public bool Near { get; private set; }
        public string Word { get; private set; } = "";
        public Tone WordTone { get; private set; }

        double _left, _gripFor, _lostFor, _fill, _turn;
        /// <summary>the lit edge in the board's own terms, before <see cref="Board"/> turns it to the picture's</summary>
        int _lit;
        int _side = 1, _toe;

        /// <summary>only the speed, at once</summary>
        public void Clear() { Shown = Near = false; Moment = Moment.None; _left = _gripFor = _lostFor = _fill = 0; }

        /// <summary>`now`: the rider, not riding for none of it; `jump`: the speed's own state, with the park jump ahead</summary>
        public void Update(double dt, in RideReading now, SpeedReadoutState jump)
        {
            if (!now.Riding) { Clear(); return; }
            double grip = now.Speed > GripSpeed ? Math.Abs(now.Grip) : 0; // a NaN fails every test below
            _gripFor = grip >= GripFrom ? _gripFor + dt : 0;
            Near = grip >= (Near ? NearTo : NearFrom);
            _lostFor = now.Lost != 0 ? _lostFor + dt : 0;
            var due = Due(now, jump.Gauge, grip);
            var was = Moment;
            if (due != Moment.None && (due <= Moment || Moment == Moment.None || (_left -= dt) <= 0))
            {
                Moment = due;
                _left = Hold(due);
            }
            else if (due == Moment.None && Moment != Moment.None && (_left -= dt) <= 0) Moment = Moment.None;
            bool fresh = !Shown;
            Shown = true;
            double k = 1 - Math.Exp(-Ease * dt);
            Fill(now, k);
            Show(now, jump, was, Moment == due || Grips(Moment), fresh, dt, k);
        }

        /// <summary>the arc is the grip's, named or not</summary>
        static bool Grips(Moment m) => m == Moment.None || m == Moment.Grip;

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
            if (now.Lost != 0 && _lostFor <= LostFor) return Moment.Lost;
            if (now.InAir && (Math.Abs(now.Spin) >= Turned || Math.Abs(now.Flip) >= Turned || now.GetLow)) return Moment.Air;
            double least = Moment == Moment.Catch ? 0.5 : 1;
            if (now.CatchRisk >= CatchFrom * least || now.Hang >= HangFrom * least) return Moment.Catch;
            if (jump) return Moment.Jump;
            bool gripping = Moment == Moment.Grip ? grip >= GripTo : _gripFor >= GripAfter || now.Washout > LettingGo;
            bool sinks = now.NoseSink >= (Moment == Moment.Powder ? SinkTo : SinkFrom) && now.Speed > SinkSlowest;
            if (sinks && !(gripping && Near)) return Moment.Powder;
            return gripping ? Moment.Grip : Moment.None;
        }

        /// <summary>`live`: the moment is on now, not only outliving itself, when its marks and word stay as they were</summary>
        void Show(in RideReading now, SpeedReadoutState jump, Moment was, bool live, bool fresh, double dt, double k)
        {
            var g = new GaugeLook { Skis = now.Toe == 0, Mix = 1 };
            if (!live) { g = Look; g.Skis = now.Toe == 0; g.Edge = _lit; }
            else switch (Moment)
            {
                case Moment.None:
                case Moment.Grip: Grip(now, ref g); break;
                case Moment.Lost: Edge(now, now.Lost, Tone.Failed, false, ref g); break;
                case Moment.Air: Air(now, ref g); break;
                case Moment.Catch: Edge(now, now.CatchSide, Tone.Alarm, true, ref g); break;
                case Moment.Jump:
                    g.Arc.A = new Zone(-End + 2 * End * SpeedReadoutState.LandsFrom, -End + 2 * End * SpeedReadoutState.LandsTo, Tone.Good);
                    g.Arc.Marker = -End + 2 * End * jump.Marker;
                    Say(jump.Word, jump.Word == "GOOD" ? Tone.Good : Tone.Caution);
                    break;
                case Moment.Powder:
                    g.Arc.A = new Zone(-End, SlowTo, Tone.Caution);
                    g.Arc.Marker = -End + (SlowTo + End) * now.Speed / Math.Max(0.1, now.SinkSpeed);
                    g.Nose = true;
                    Say("NOSE SINKING", Tone.Caution);
                    break;
            }
            g.Arc.Marker = Round(Math.Max(-End, Math.Min(End, g.Arc.Marker)));
            // a warning is there at once; the rest ease in, and every one hands the arc back with an ease
            bool turns = was != Moment && !(Grips(was) && Grips(Moment));
            if (fresh || turns && (Moment == Moment.Catch || Moment == Moment.Lost)) g.Mix = 1;
            else if (turns) { g.Was = Look.Arc; g.Mix = 0; }
            else { g.Was = Look.Was; g.Mix = Look.Mix; }
            if (!fresh) g.Mix = Math.Min(1, g.Mix + dt / Over);
            _lit = g.Edge;
            Board(now.Turn, ref g, fresh, k);
            Look = g;
        }

        void Say(string word, Tone tone) { Word = word; WordTone = tone; }

        void Air(in RideReading now, ref GaugeLook g)
        {
            double clean = Round(now.Clean * Deg * PerDegree);
            // upside down no way round is clean
            if (now.Upright) g.Arc.A = new Zone(-clean, clean, Tone.Good);
            g.Arc.Marker = now.Off * Deg * PerDegree;
            if (now.GetLow && now.Upright) Say("GET LOW", Tone.Alarm);
            else if (now.ToSnow > NearSnow || now.Upright && now.Lined) Say("", Tone.None);
            else if (!now.Upright) Say(Math.Abs(now.Flip) % (2 * Math.PI) > Math.PI ? "FINISH THE FLIP" : "LEVEL OUT", Tone.Caution);
            // past square across he goes on to the other end, short of it he comes back
            else Say(now.Off * now.Spin < 0 ? "TURN MORE" : "TURN BACK", Tone.Caution);
        }

        /// <summary>the edge on `side`, about to catch or gone: its half of the arc, wide</summary>
        void Edge(in RideReading now, double side, Tone tone, bool alarm, ref GaugeLook g)
        {
            int to = side < 0 ? -1 : 1;
            g.Arc.A = to < 0 ? new Zone(-End, -2, tone) : new Zone(2, End, tone);
            g.Arc.Middle = true;
            Light(ref g, to, tone);
            Say(now.Toe == 0 ? to < 0 ? alarm ? "LEFT EDGE!" : "LEFT EDGE" : alarm ? "RIGHT EDGE!" : "RIGHT EDGE"
                : to == now.Toe ? alarm ? "TOE EDGE!" : "TOE EDGE" : alarm ? "HEEL EDGE!" : "HEEL EDGE", tone);
        }

        /// <summary>the arc's fill eased to the grip in use, whatever moment has the arc, so it is right when it comes back</summary>
        void Fill(in RideReading now, double k)
        {
            double grip = now.Speed > GripSpeed ? Math.Min(1, Math.Abs(now.Grip)) : 0;
            double to = grip > Flat ? Math.Sign(now.Grip) * (grip - Flat) / (1 - Flat) : 0; // no number is none
            if (now.Toe != _toe) { _fill = -_fill; _side = -_side; } // turned round: the same edge is the board's other side now
            _toe = now.Toe;
            _fill += (to - _fill) * k;
            if (Math.Abs(_fill) > 0.03) _side = Math.Sign(_fill);
        }

        void Grip(in RideReading now, ref GaugeLook g)
        {
            bool named = Moment == Moment.Grip;
            var tone = named && Near ? Tone.Caution : Tone.Good; // a bump's knock is no warning
            double at = Round(End * _fill);
            g.Arc.A = new Zone(Math.Min(0, at), Math.Max(0, at), tone);
            g.Arc.Middle = true;
            if (at != 0) Light(ref g, _side, tone);
            if (!named) { Say("", Tone.None); return; }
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
