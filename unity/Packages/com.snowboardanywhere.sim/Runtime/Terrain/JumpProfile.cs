using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A park jump down the middle of its line, on a hill of constant grade: the run-in curve, a short face, the lip, the
    /// takeoff's back curving down to the deck, the deck, the landing's back curving up to a level crown, the knuckle's roll, a
    /// straight landing and a run-out back to the hill, where the snow ends flush. Each piece's grade runs linearly along
    /// the line, so heights and slopes are exact.
    /// </summary>
    public sealed class JumpProfile
    {
        /// <summary>the pieces, in order: TerrainPark.hlsl's PARK_PIECES</summary>
        public const int Pieces = 9;
        /// <summary>a hill this close to the landing's angle (degrees) leaves nothing to build</summary>
        public const double SteepMargin = 4;
        /// <summary>
        /// how much of the deck runs straight before it curves up, and the share of the hill's grade it falls at where it is a
        /// metre thick or more
        /// </summary>
        const double FloorShare = 0.25, FloorGrade = 0.5;
        const double D2R = Math.PI / 180;

        /// <summary>
        /// Distances along the line from the run-in's start: the lip, the deck's start at the foot of the back, the knuckle at the
        /// landing's crown, the straight landing's top and foot, the end
        /// </summary>
        public readonly double LipS, FloorS, KnuckleS, LandingS, RunOutS, EndS;
        readonly double _tanHill;
        readonly double[] _start = new double[Pieces + 1], _z = new double[Pieces + 1], _length, _from, _to;

        JumpProfile(double hillDeg, double[] fromDeg, double[] toDeg, double[] length)
        {
            _tanHill = Math.Tan(hillDeg * D2R);
            _length = length;
            _from = Array.ConvertAll(fromDeg, d => d * D2R); _to = Array.ConvertAll(toDeg, d => d * D2R);
            for (int i = 0; i < Pieces; i++)
            {
                _start[i + 1] = _start[i] + length[i];
                _z[i + 1] = _z[i] + Rise(_from[i], _to[i], length[i], length[i]);
            }
            LipS = _start[2]; FloorS = _start[3]; KnuckleS = _start[6]; LandingS = _start[7]; RunOutS = _start[8]; EndS = _start[Pieces];
        }

        /// <summary>
        /// The profile of `spec` on a hill of `hillDeg`, or null where it cannot stand (<see cref="Outline"/>).
        /// </summary>
        public static JumpProfile Build(JumpSpec spec, double hillDeg)
        {
            if (!(Outline.Of(spec, hillDeg) is Outline o)) return null;
            var deck = Deck.Between(spec, hillDeg, o.Lip, o.Crown);
            return new JumpProfile(hillDeg,
                new[] { -hillDeg, spec.LipDeg, -spec.CutDeg, deck.FloorDeg, deck.FloorDeg, deck.BackDeg, 0,
                    -spec.LandingDeg, -spec.LandingDeg },
                new[] { spec.LipDeg, spec.LipDeg, deck.FloorDeg, deck.FloorDeg, deck.BackDeg, 0,
                    -spec.LandingDeg, -spec.LandingDeg, -hillDeg },
                new[] { o.RunIn, o.Face, deck.Cut, deck.Floor, deck.Curve, deck.Curve, o.Roll, o.Landing, o.RunOut });
        }

        /// <summary>A jump's lengths along the line and its heights over the hill, all but the deck's.</summary>
        public readonly struct Outline
        {
            /// <summary>the run-in curve, the face, the knuckle's roll, the straight landing and the run-out: lengths</summary>
            public readonly double RunIn, Face, Roll, Landing, RunOut;
            /// <summary>heights over the hill: the lip, the crown, the straight landing's top and foot</summary>
            public readonly double Lip, Crown, Top, Foot;

            /// <summary>
            /// The landing is as long as the spec asks while its crown keeps <see cref="JumpSpec.Step"/> under the lip; on a
            /// gentler hill it shortens to <see cref="JumpSpec.MinLanding"/>, then the crown rises to the lip's level, then the
            /// takeoff's face grows; a hill too flat for <see cref="JumpSpec.MaxFace"/>, or as steep as the landing, gets none.
            /// </summary>
            public static Outline? Of(JumpSpec spec, double hillDeg)
            {
                if (!(hillDeg >= 0 && hillDeg <= spec.LandingDeg - SteepMargin)) return null;
                var o = new Outline(spec, hillDeg);
                return o.Face > spec.MaxFace ? (Outline?)null : o;
            }

            Outline(JumpSpec spec, double hillDeg)
            {
                double hill = Math.Tan(hillDeg * D2R), perMetre = Math.Tan(spec.LandingDeg * D2R) - hill;
                RunIn = Bend(spec.Transition, -hillDeg, spec.LipDeg); Roll = Bend(spec.Knuckle, 0, -spec.LandingDeg);
                RunOut = Bend(spec.RunOut, -spec.LandingDeg, -hillDeg);
                double Over(double from, double to, double length) => RiseDeg(from, to, length) + hill * length;
                // the crown's height over the hill for a straight of no length: what the roll and the run-out take
                double roll = -Over(0, -spec.LandingDeg, Roll);
                Foot = -Over(-spec.LandingDeg, -hillDeg, RunOut);
                double curves = roll + Foot;
                double least = curves + perMetre * spec.MinLanding, fall = hill * spec.Table, climb = Math.Tan(spec.LipDeg * D2R) + hill;
                double foot = Over(-hillDeg, spec.LipDeg, RunIn);
                Face = Math.Max(spec.Face, (least - fall - foot) / climb);
                Lip = foot + climb * Face;
                Crown = Math.Max(least, Math.Min(curves + perMetre * spec.Landing, Lip + fall - spec.Step));
                Top = Crown - roll;
                Landing = (Crown - curves) / perMetre;
            }
        }

        /// <summary>
        /// Between the lip and the crown, over the table's length: the takeoff's back, a straight floor falling with the hill, then two
        /// curves up the landing's back, which level off at the crown.
        /// </summary>
        readonly struct Deck
        {
            public readonly double Cut, Floor, Curve, FloorDeg, BackDeg;

            /// <summary>`floor`, `lip` and `crown`: heights over the hill</summary>
            Deck(JumpSpec spec, double hillDeg, double lip, double floor, double crown)
            {
                double hill = Math.Tan(hillDeg * D2R);
                // the thinner the deck, the closer to the hill it runs, so the back's curve never dips under it
                FloorDeg = -(1 - (1 - FloorGrade) * Math.Min(1, floor)) * hillDeg;
                Cut = (lip - floor) / (-RiseDeg(-spec.CutDeg, FloorDeg, 1) - hill);
                double rest = spec.Table - Cut;
                Floor = FloorShare * rest; Curve = (rest - Floor) / 2;
                double rise = crown - floor - hill * rest - RiseDeg(FloorDeg, FloorDeg, Floor), lo = -80, hi = 80;
                for (int i = 0; i < 50; i++)
                {
                    double m = (lo + hi) / 2;
                    if (RiseDeg(FloorDeg, m, Curve) + RiseDeg(m, 0, Curve) < rise) lo = m; else hi = m;
                }
                BackDeg = lo;
            }

            /// <summary>
            /// the deck <see cref="JumpSpec.Drop"/> under the lip and at most half the crown's height, lifted where the landing's
            /// back would climb steeper than <see cref="JumpSpec.BackDeg"/>; an open gap's back is as steep as it comes
            /// </summary>
            public static Deck Between(JumpSpec spec, double hillDeg, double lip, double crown)
            {
                double floor = Math.Max(0, Math.Min(lip - spec.Drop, crown / 2)), high = lip;
                var deck = new Deck(spec, hillDeg, lip, floor, crown);
                if (deck.BackDeg <= spec.BackDeg || spec.Drop >= lip) return deck;
                for (int i = 0; i < 50; i++)
                {
                    double m = (floor + high) / 2;
                    if (new Deck(spec, hillDeg, lip, m, crown).BackDeg > spec.BackDeg) floor = m; else high = m;
                }
                return new Deck(spec, hillDeg, lip, high, crown);
            }
        }

        /// <summary>the built snow's height over the hill at `s` along the line (0 off the ends), its slope along the line</summary>
        public double Height(double s, out double slope)
        {
            slope = 0;
            if (!(s > 0 && s < EndS)) return 0;
            int i = 0;
            while (i < Pieces - 1 && s >= _start[i + 1]) i++;
            double u = s - _start[i];
            slope = Math.Tan(_from[i] + Turn(i) * u) + _tanHill;
            return _z[i] + Rise(_from[i], _to[i], _length[i], u) + _tanHill * s;
        }

        /// <summary>each piece's start, height, grade and grade change per metre, four numbers a piece into `dst` from `at`</summary>
        public void Pack(double[] dst, int at)
        {
            for (int i = 0; i < Pieces; i++, at += 4)
            {
                dst[at] = _start[i]; dst[at + 1] = _z[i]; dst[at + 2] = _from[i]; dst[at + 3] = Turn(i);
            }
        }

        double Turn(int i) => _length[i] > 0 ? (_to[i] - _from[i]) / _length[i] : 0;

        /// <summary>height gained over `u` m of a piece `length` m long whose grade runs linearly from a to b (radians): exact</summary>
        static double Rise(double a, double b, double length, double u)
        {
            if (a == b || !(length > 0)) return Math.Tan(a) * u;
            double k = (b - a) / length;
            return (Math.Log(Math.Cos(a)) - Math.Log(Math.Cos(a + k * u))) / k;
        }

        static double RiseDeg(double a, double b, double length) => Rise(a * D2R, b * D2R, length, length);

        /// <summary>the horizontal length of a curve of radius `r` turning from grade a to b (degrees)</summary>
        static double Bend(double r, double a, double b) => r * Math.Abs(Math.Sin(b * D2R) - Math.Sin(a * D2R));
    }
}
