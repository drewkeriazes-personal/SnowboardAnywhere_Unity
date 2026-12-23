using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The balance meter over the rider's head, for a press, a loaded jump and a rail or box: a small curved track on a dark
    /// band, upright for the ends of the board (up is the front one) and level for its sides. The range to
    /// hold it in is a thin green band, narrower the harder it is; from there to the tipping point it is a thicker amber one. The
    /// marker takes the band's colour and thickens in the amber, which swells. An end he falls over is wide, with a white bar, and ends in
    /// red; one that only ends the trick is thin. Lost, all of it is red if he falls and amber if not, with a cross where he went over. What it shows is <see cref="BalanceMeterState"/>; this places and paints
    /// it, and Hud.uss fades it in and out.
    /// </summary>
    public sealed class BalanceMeter
    {
        /// <summary>the track's radius and half its length (deg), and what stands round it (px)</summary>
        const float R = 60, Half = 50, Pad = 15;
        const float Band = 27;
        /// <summary>darker than the gauge's fan: it lies on bright snow, and the red needs it to read</summary>
        static readonly Color Panel = new Color32(20, 24, 34, 230);
        /// <summary>half of what the bent track takes along its length and across it</summary>
        static readonly float Along = R * Mathf.Sin(Half * Mathf.Deg2Rad), Bow = R * (1 - Mathf.Cos(Half * Mathf.Deg2Rad)) / 2;
        static readonly float Size = 2 * (Along + Pad);

        public readonly VisualElement el = new VisualElement { name = "balance-meter", pickingMode = PickingMode.Ignore };
        public BalanceMeterState State { get; } = new BalanceMeterState();
        bool _shown;

        public BalanceMeter()
        {
            el.style.width = el.style.height = Size;
            el.generateVisualContent += ctx => Paint(ctx.painter2D);
        }

        /// <summary>
        /// the balance to hold now, none to let it fade, its bottom middle over `at` in a panel of `size` (px)
        /// </summary>
        public void Update(double dt, in Tipping now, Vector2 at, Vector2 size)
        {
            State.Update(dt, now);
            // it goes on over his head while it fades
            State.Place(dt, at.x, at.y, Size, 2 * (Pad + Reach), size.x, size.y);
            el.style.left = (float)State.X - Size / 2;
            el.style.top = (float)State.Y - Size;
            if (State.Visible) el.MarkDirtyRepaint();
            Show(State.Visible);
        }

        /// <summary>off at once (the ride is over)</summary>
        public void Hide()
        {
            State.Clear();
            Show(false);
        }

        void Show(bool on)
        {
            if (on == _shown) return;
            _shown = on;
            el.EnableInClassList("show", on);
        }

        /// <summary>1 for a level track, 0 for an upright one</summary>
        float Level => Mathf.SmoothStep(0, 1, (float)State.Level);
        /// <summary>how far it reaches up and down from its middle</summary>
        float Reach => Mathf.Lerp(Along, Bow, Level);

        void Paint(Painter2D g)
        {
            var s = State;
            float mid = -90 * (1 - Level);
            // the bent track's own middle stays over the element's, resting on its bottom edge upright or level
            var c = new Vector2(Size / 2, Size - Pad - Reach) - GaugePaint.On(Vector2.zero, mid, R - Bow);
            void Zone(float from, float to, Color color, float width) =>
                GaugePaint.Arc(g, c, R, mid + from * Half, mid + to * Half, color, width);

            GaugePaint.Arc(g, c, R, mid - Half, mid + Half, Panel, Band, LineCap.Round);
            float safe = (float)s.Safe, at = mid + (float)s.Marker * Half;
            if (s.Hold == Hold.Lost)
            {
                var went = s.End == TipEnd.Off ? GaugePaint.Caution : GaugePaint.Failed;
                Zone(-1, 1, went, s.End == TipEnd.Off ? 6 : 17);
                GaugePaint.Cross(g, GaugePaint.On(c, at, R), at, 11, 6, went);
                return;
            }
            float warm = (float)s.Warm;
            var tone = Color.Lerp(GaugePaint.Good, GaugePaint.Caution, warm);
            bool going = s.Hold == Hold.Going;
            float red = (float)s.Red;
            Zone(-safe, safe, GaugePaint.Good, 6);
            for (int end = -1; end <= 1; end += 2)
            {
                var costs = end < 0 ? s.Minus : s.Plus;
                bool fall = costs == TipEnd.Fall;
                float amber = fall ? red : 1;
                Zone(end * safe, end * amber, GaugePaint.Caution, fall ? 16 : costs == TipEnd.Off ? 6 : Mathf.Lerp(9, 13, warm));
                if (!fall) continue;
                if (red < 1) Zone(end * red, end, GaugePaint.Failed, going ? 20 : 16);
                GaugePaint.Tick(g, c, mid + end * (Half + 2), 4, R - 11, R + 11, Color.white);
            }
            GaugePaint.Tick(g, c, at, Mathf.Lerp(5, 9, warm), R - 12, R + 12, going ? Color.white : tone);
        }
    }
}
