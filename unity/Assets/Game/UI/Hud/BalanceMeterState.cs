using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>how his balance is: held, near its tipping point, about to fall, or lost</summary>
    public enum Hold { Good, Near, Going, Lost }

    /// <summary>
    /// What the balance meter over his head shows, apart from how it is drawn (<see cref="BalanceMeter"/> paints it). Between a press
    /// and a rail it stays up: its track turns from upright to level and its marker goes over, neither at once. When the balance
    /// is over it keeps what it showed while it fades.
    /// </summary>
    public sealed class BalanceMeterState
    {
        /// <summary>the marker stops this far out (the track ends at 1), so a runaway reads as one</summary>
        public const double Clamp = 1.1;
        /// <summary>it stays up through a gap this short (s): a press let go at the lock, a hop between two</summary>
        const double Gap = 0.15;
        /// <summary>an amber or red begun holds until this much inside its start; the look goes over in this long (s)</summary>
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
        /// <summary>how far out the ends start and the red of one that is a fall (0..1), and what each end costs</summary>
        public double Safe { get; private set; }
        public double Red { get; private set; } = 1;
        public TipEnd Minus { get; private set; }
        public TipEnd Plus { get; private set; }
        /// <summary>what the end he is going to costs, or the one he went over did</summary>
        public TipEnd End => Marker < 0 ? Minus : Plus;
        /// <summary>how it is by the sim's own balance, 1 its tipping point; and how far its look has gone from good to amber (0..1)</summary>
        public Hold Hold { get; private set; }
        public double Warm { get; private set; }
        /// <summary>its bottom middle in the panel (px)</summary>
        public double X { get; private set; }
        public double Y { get; private set; }

        /// <summary>off at once (the ride is over)</summary>
        public void Clear() { Visible = _placed = false; _left = 0; }

        public void Update(double dt, in Tipping now)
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
            (Minus, Plus) = (now.Minus, now.Plus);
            if (now.Lost)
            {
                Hold = Hold.Lost; _left = 0; // the red has been up long enough: it fades at once
                return;
            }
            if (Hold == Hold.Lost) Hold = Hold.Good;
            (Safe, Red) = (now.Safe, now.Red);
            double far = Math.Abs(now.At);
            Hold = now.End == TipEnd.Fall && far >= Red - (Hold == Hold.Going ? Back / 2 : 0) ? Hold.Going
                : far >= Safe - (Hold != Hold.Good ? Back : 0) ? Hold.Near : Hold.Good;
            double warm = Hold == Hold.Good ? 0 : 1;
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
