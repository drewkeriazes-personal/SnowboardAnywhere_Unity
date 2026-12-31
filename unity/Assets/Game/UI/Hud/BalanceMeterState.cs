using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>how his balance is: held, near its tipping point, about to fall, or lost</summary>
    public enum Hold { Good, Near, Going, Lost }

    /// <summary>
    /// What the balance meter over his head shows, apart from how it is drawn (<see cref="BalanceMeter"/> paints it): a dot where his
    /// weight is, seen from above and behind him as the stick is, so the stick the other way brings it back. Between a press and a
    /// rail it stays up and the dot goes over, it does not jump. When the balance is over it keeps what it showed while it fades.
    /// </summary>
    public sealed class BalanceMeterState
    {
        /// <summary>the dot stops this far out (the level's rim is at 1), so a runaway reads as one</summary>
        public const double Clamp = 1.1;
        /// <summary>it stays up through a gap this short (s): a press let go at the lock, a hop between two</summary>
        const double Gap = 0.15;
        /// <summary>an amber or red begun holds until this much inside its start; the look goes over in this long (s)</summary>
        const double Back = 0.08, Blend = 0.1;
        /// <summary>the dot goes over and the meter follows his head this fast (1/s)</summary>
        const double Over = 14, Follow = 22;

        /// <summary>the ways the dot goes, clockwise from the front</summary>
        public const int Ways = 4;
        const int Front = 0, Right = 1, Rear = 2, Left = 3;

        double _left, _offX, _offY;
        bool _across, _placed;
        readonly double[] _falls = new double[Ways];

        /// <summary>a balance to hold; false while the meter fades out</summary>
        public bool Visible { get; private set; }
        /// <summary>the dot, -<see cref="Clamp"/> .. <see cref="Clamp"/>, + to the right and + to the front, up on the screen</summary>
        public double DotX { get; private set; }
        public double DotY { get; private set; }
        /// <summary>how far out the amber starts, and the red where he falls (0..1)</summary>
        public double Safe { get; private set; }
        public double Red { get; private set; } = 1;
        /// <summary>what the end he is going to costs, or the one he went over did</summary>
        public TipEnd End { get; private set; }
        /// <summary>how it is by the sim's own balance, 1 its tipping point; and how far its look has gone from good to amber
        /// (0..1)</summary>
        public Hold Hold { get; private set; }
        public double Warm { get; private set; }
        /// <summary>its bottom middle in the panel (px)</summary>
        public double X { get; private set; }
        public double Y { get; private set; }

        /// <summary>how much of the red slice there is on that way (0..1)</summary>
        public double Falls(int way) => _falls[way];

        /// <summary>off at once (the ride is over)</summary>
        public void Clear() { Visible = _placed = false; _left = 0; }

        public void Update(double dt, in Tipping now)
        {
            if (!now.On)
            {
                Visible = Visible && (_left -= dt) > 0;
                return;
            }
            bool fresh = !Visible;
            double at = Math.Max(-Clamp, Math.Min(Clamp, now.At)), x = now.Across ? at : 0, y = now.Across ? 0 : at;
            if (fresh)
            {
                _offX = _offY = 0;
                _placed = false;
                Hold = Hold.Good; Warm = -1;
            }
            else if (now.Across != _across) (_offX, _offY) = (DotX - x, DotY - y);
            Visible = true;
            _left = Gap;
            _across = now.Across;
            double k = Math.Exp(-Over * dt);
            _offX *= k; _offY *= k;
            (DotX, DotY) = (x + _offX, y + _offY);
            End = now.End;
            if (now.Lost)
            {
                Hold = Hold.Lost; _left = 0; // the red has been up long enough: it fades at once
                return;
            }
            for (int way = 0; way < Ways; way++)
                _falls[way] = Toward(_falls[way], Costs(now, way) == TipEnd.Fall ? 1 : 0, fresh ? 1 : dt / Blend);
            if (Hold == Hold.Lost) Hold = Hold.Good;
            (Safe, Red) = (now.Safe, now.Red);
            double far = now.End == TipEnd.None ? 0 : Math.Abs(now.At);
            Hold = now.End == TipEnd.Fall && far >= Red - (Hold == Hold.Going ? Back / 2 : 0) ? Hold.Going
                : far >= Safe - (Hold != Hold.Good ? Back : 0) ? Hold.Near : Hold.Good;
            double warm = Hold == Hold.Good ? 0 : 1;
            Warm = Warm < 0 ? warm : Toward(Warm, warm, dt / Blend);
        }

        static TipEnd Costs(in Tipping now, int way) =>
            now.Across ? way == Right ? now.Plus : way == Left ? now.Minus : TipEnd.Off
                : way == Front ? now.Plus : way == Rear ? now.Minus : TipEnd.Off;

        static double Toward(double at, double to, double most) => at + Math.Max(-most, Math.Min(most, to - at));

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
