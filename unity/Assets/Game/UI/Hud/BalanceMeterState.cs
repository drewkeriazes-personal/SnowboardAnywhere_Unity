using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>how his balance is: held, near its tipping point, or lost</summary>
    public enum Hold { Good, Near, Lost }

    /// <summary>the one balance he has to hold now, or has just lost: a press's, a loaded jump's or a rail's</summary>
    public readonly struct BalanceReading
    {
        public readonly bool On;
        /// <summary>side to side, on a rail or box, + to the right of his travel; else end to end, + the front one</summary>
        public readonly bool Across;
        /// <summary>the balance (-1 .. 1), the end that slams (its sign, 0 for neither), and how hard it is to hold (0 calm .. 1
        /// hardest)</summary>
        public readonly double At, Slams, Hard;

        /// <summary>it tipped all the way, over the end <see cref="At"/> is at</summary>
        public readonly bool Lost;

        /// <summary>how long a lost one is shown (s)</summary>
        public const double LostFor = 0.5;
        /// <summary>a balance at its usual pace</summary>
        public const double Usual = 1 / 3.0;

        public BalanceReading(bool across, double at, double slams, double hard = Usual, bool lost = false)
        {
            On = true; Lost = lost;
            Across = across; At = at; Slams = slams; Hard = hard;
        }

        /// <summary>
        /// A rail's balance is also that of a press held on it (<see cref="Grind.OneMeter"/>); where the press keeps its own, the
        /// one nearer its end. Arcade's grind gives no cues, so it has only the press's. One just lost comes first, so the fail is always seen.
        /// </summary>
        public static BalanceReading Of(Rider r)
        {
            if (r.LostAgo < LostFor && (!r.LostOnRail || r.GrindTune.Cue > 0))
                return new BalanceReading(r.LostOnRail, r.LostEnd, 0, lost: true);
            bool rail = r.Grinding && r.GrindTune.Cue > 0, press = r.Pressing && !Grind.OneMeter(r);
            if (rail && !(press && Math.Abs(r.PressBalance) > Math.Abs(r.Rail.Balance)))
                return new BalanceReading(true, r.Rail.Balance, Grind.LoadedSide(r), Hardness(r));
            return press ? new BalanceReading(false, r.PressBalance, r.PressDir, Hardness(r)) : default;
        }

        /// <summary>
        /// from the sim's own difficulty (<see cref="Rider.Difficulty"/>, 1 for the usual pace): 0 on a box so wide it runs at 0.8
        /// of it, 1 at the hardest there is. The meter's ends follow it
        /// </summary>
        static double Hardness(Rider r)
        {
            double d = r.Difficulty;
            return Math.Max(0, Math.Min(1, d < 1 ? Usual - (1 - d) / 0.2 * Usual : Usual + (1 - Usual) * (d - 1) / (BalanceTask.Most - 1)));
        }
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
        /// <summary>
        /// how far out the ends start: on the calmest balance and on the hardest. A balance runs away faster the further out it is:
        /// from 0.6 a press was gone in 0.2 s, before he could answer; from these it takes 0.35 s or more
        /// </summary>
        const double SafeCalm = 0.45, SafeHard = 0.2;
        /// <summary>it stays up through a gap this short (s): a press let go at the lock, a hop between two</summary>
        const double Gap = 0.15;
        /// <summary>it is near from the ends' start and good again this much inside them, blended over this long (s)</summary>
        const double Back = 0.08, Blend = 0.1;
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
        /// <summary>where the ends start (0..1), the one that slams (its sign, 0 for neither)</summary>
        public double Safe { get; private set; } = SafeCalm;
        public int Slams { get; private set; }
        /// <summary>how it is by the sim's own balance, 1 its tipping point; and how far its look has gone from good to near (0..1)</summary>
        public Hold Hold { get; private set; }
        public double Warm { get; private set; }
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
                _placed = false;
                Hold = Hold.Good; Warm = -1;
            }
            else if (now.Across != _across) _off = Marker - now.At;
            Visible = true;
            _left = Gap;
            _across = now.Across;
            Level += Math.Max(-dt / TurnIn, Math.Min(dt / TurnIn, to - Level));
            _off *= Math.Exp(-Over * dt);
            Marker = Math.Max(-Clamp, Math.Min(Clamp, now.At + _off));
            if (now.Lost)
            {
                Hold = Hold.Lost; _left = 0; // the red has been up long enough: it fades at once
                return;
            }
            if (Hold == Hold.Lost) Hold = Hold.Good;
            Slams = Math.Sign(now.Slams);
            Safe = SafeCalm + (SafeHard - SafeCalm) * Math.Max(0, Math.Min(1, now.Hard));
            Hold = Math.Abs(now.At) >= Safe - (Hold == Hold.Near ? Back : 0) ? Hold.Near : Hold.Good;
            double warm = Hold == Hold.Near ? 1 : 0;
            Warm = Warm < 0 ? warm : Warm + Math.Max(-dt / Blend, Math.Min(dt / Blend, warm - Warm));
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
