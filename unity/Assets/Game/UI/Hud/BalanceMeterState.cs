using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>the one balance he has to hold now: a press's, a loaded jump's or a rail's</summary>
    public readonly struct BalanceReading
    {
        public readonly bool On;
        /// <summary>side to side, on a rail or box, + to the right of his travel; else end to end, + the front one</summary>
        public readonly bool Across;
        /// <summary>the balance (-1 .. 1), the end that slams (its sign, 0 for neither), and how hard it is to hold (0 calm .. 1
        /// hardest)</summary>
        public readonly double At, Slams, Hard;

        /// <summary>a balance at its usual pace</summary>
        public const double Usual = 1 / 3.0;

        public BalanceReading(bool across, double at, double slams, double hard = Usual)
        {
            On = true;
            Across = across; At = at; Slams = slams; Hard = hard;
        }

        /// <summary>
        /// A rail's balance is also that of a press held on it (<see cref="Grind.OneMeter"/>); where the press keeps its own, the
        /// one nearer its end. Arcade's grind gives no cues, so it has only the press's.
        /// </summary>
        public static BalanceReading Of(Rider r)
        {
            bool rail = r.Grinding && r.GrindTune.Cue > 0, press = r.Pressing && !Grind.OneMeter(r);
            if (rail && !(press && Math.Abs(r.PressBalance) > Math.Abs(r.Rail.Balance)))
                return new BalanceReading(true, r.Rail.Balance, Grind.LoadedSide(r), Hardness(Grind.Haste(r)));
            return press ? new BalanceReading(false, r.PressBalance, r.PressDir, Hardness(1)) : default;
        }

        /// <summary>
        /// The one place that says how hard a balance is, from how many times as fast as usual it runs: a difficulty the sim works
        /// out for itself goes in here, and the meter's ends follow it
        /// </summary>
        static double Hardness(double haste) => Math.Max(0, Math.Min(1, (5 - 4 / Math.Max(1e-3, haste)) / 3));
    }

    /// <summary>
    /// What the balance meter over his head shows, apart from how it is drawn (<see cref="BalanceMeter"/> paints it). Between a press
    /// and a rail it stays up: its track turns from upright to level and its marker goes over, neither at once. When the balance
    /// is over it keeps what it showed while it fades.
    /// </summary>
    public sealed class BalanceMeterState
    {
        /// <summary>the marker stops this far out (the track ends at 1), so a runaway reads as one</summary>
        public const double Clamp = 1.1;
        /// <summary>how far out the ends start: on the calmest balance and on the hardest</summary>
        const double SafeCalm = 0.75, SafeHard = 0.3;
        /// <summary>it stays up through a gap this short (s): a press let go at the lock, a hop between two</summary>
        const double Gap = 0.15;
        /// <summary>the track turns over in this long (s), the marker goes over and the meter follows his head this fast (1/s)</summary>
        const double TurnIn = 0.18, Over = 14, Follow = 22;

        double _left, _off;
        bool _across, _placed;

        /// <summary>a balance to hold; false while the meter fades out</summary>
        public bool Visible { get; private set; }
        /// <summary>the marker, -<see cref="Clamp"/> .. <see cref="Clamp"/></summary>
        public double Marker { get; private set; }
        /// <summary>the track: 0 upright, + up, to 1 level, + right</summary>
        public double Level { get; private set; }
        /// <summary>where the ends start (0..1), the one that slams (its sign, 0 for neither), and the marker is in one</summary>
        public double Safe { get; private set; } = SafeCalm;
        public int Slams { get; private set; }
        public bool Tipping { get; private set; }
        /// <summary>its bottom middle in the panel (px)</summary>
        public double X { get; private set; }
        public double Y { get; private set; }

        /// <summary>off at once (the ride is over)</summary>
        public void Clear() { Visible = _placed = false; _left = 0; }

        public void Update(double dt, in BalanceReading now)
        {
            if (!now.On || double.IsNaN(now.At))
            {
                Visible = Visible && (_left -= dt) > 0;
                return;
            }
            double to = now.Across ? 1 : 0;
            if (!Visible)
            {
                Level = to; _off = 0;
                Tipping = _placed = false;
            }
            else if (now.Across != _across) _off = Marker - now.At;
            Visible = true;
            _left = Gap;
            _across = now.Across;
            Level += Math.Max(-dt / TurnIn, Math.Min(dt / TurnIn, to - Level));
            _off *= Math.Exp(-Over * dt);
            Marker = Math.Max(-Clamp, Math.Min(Clamp, now.At + _off));
            Slams = Math.Sign(now.Slams);
            Safe = SafeCalm + (SafeHard - SafeCalm) * Math.Max(0, Math.Min(1, now.Hard));
            Tipping = Math.Abs(Marker) >= Safe - (Tipping ? 0.05 : 0);
        }

        /// <summary>
        /// its bottom middle to (`x`, `y`), over his head, and all of it (`w` by `h`) in a panel `wide` by `high`. It eases there, and
        /// starts there each time it comes up
        /// </summary>
        public void Place(double dt, double x, double y, double w, double h, double wide, double high)
        {
            x = Math.Max(w / 2, Math.Min(wide - w / 2, x));
            y = Math.Max(h, Math.Min(high, y));
            if (double.IsNaN(x) || double.IsNaN(y)) return; // no layout yet
            double k = _placed ? 1 - Math.Exp(-Follow * dt) : 1;
            X += (x - X) * k; Y += (y - Y) * k;
            _placed = true;
        }
    }
}
