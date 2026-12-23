using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The balance meter over the rider's head, for a press, a loaded jump and a rail or box: a round level seen as the stick is, up the
    /// front end of the board, left and right a rail's sides. The dot is where his weight is, and the stick pushes it back to the green in
    /// the middle, which is smaller the harder it is. Round that all is amber, and on the way he falls there is a red slice. A way that
    /// only ends the trick has none. In the red the slice swells; lost, all of it is red if he falls and amber if not, with a cross where
    /// he went over. The snow shows through it. What it shows is <see cref="BalanceMeterState"/>; this places and paints it, and Hud.uss
    /// fades it in and out.
    /// </summary>
    public sealed class BalanceMeter
    {
        /// <summary>the level's radius, its rim (px) and half a red slice's width (deg)</summary>
        const float R = 50, Rim = 5, Slice = 60;
        const float Size = 2 * (R + Rim);
        /// <summary>how solid each part is over the snow: the ground of it, the amber all round, the green, a slice</summary>
        const float Ground = 0.5f, Round = 0.3f, Middle = 0.8f, Solid = 0.92f;
        static readonly Vector2 C = new Vector2(Size / 2, Size / 2);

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
            State.Place(dt, at.x, at.y, Size, Size, size.x, size.y);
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

        void Paint(Painter2D g)
        {
            var s = State;
            var dot = C + new Vector2((float)s.DotX, -(float)s.DotY) * R;
            bool lost = s.Hold == Hold.Lost, going = s.Hold == Hold.Going;
            GaugePaint.Disc(g, C, R, GaugePaint.Clear(GaugePaint.Edging, Ground));
            GaugePaint.Arc(g, C, R + Rim / 2, 0, 360, GaugePaint.Edging, Rim);
            if (lost)
            {
                var went = s.End == TipEnd.Fall ? GaugePaint.Failed : GaugePaint.Caution;
                GaugePaint.Disc(g, C, R, GaugePaint.Clear(went, s.End == TipEnd.Fall ? Solid : Round));
                GaugePaint.Cross(g, dot, 0, 13, 7, s.End == TipEnd.Fall ? Color.white : went);
                return;
            }
            float safe = (float)s.Safe * R, red = (float)s.Red * R;
            Ring(g, safe, R, 0, 360, GaugePaint.Clear(GaugePaint.Caution, Round));
            GaugePaint.Arc(g, C, R - 1.5f, 0, 360, GaugePaint.Caution, 3);
            for (int way = 0; way < BalanceMeterState.Ways; way++)
            {
                float there = Solid * (float)s.Falls(way), mid = way * 90;
                if (!(there > 0)) continue;
                Ring(g, safe, red, mid - Slice, mid + Slice, GaugePaint.Clear(GaugePaint.Caution, there));
                Ring(g, red, R + (going ? Rim : 0), mid - Slice, mid + Slice, GaugePaint.Clear(GaugePaint.Failed, going ? 1 : there));
            }
            GaugePaint.Disc(g, C, safe, GaugePaint.Clear(GaugePaint.Good, Middle));
            GaugePaint.Arc(g, C, safe, 0, 360, GaugePaint.Edging, 2);
            GaugePaint.Line(g, C, dot, GaugePaint.Edging, 8, LineCap.Butt);
            GaugePaint.Line(g, C, dot, Color.white, 4, LineCap.Butt);
            GaugePaint.Disc(g, dot, 12, GaugePaint.Edging);
            // white shows on the green and on the red, amber between them
            GaugePaint.Disc(g, dot, 9, going ? Color.white : Color.Lerp(Color.white, GaugePaint.Caution, (float)s.Warm));
        }

        /// <summary>the part of the level from radius `from` to `to`, between two angles off straight up</summary>
        static void Ring(Painter2D g, float from, float to, float a, float b, Color color)
        {
            if (to > from) GaugePaint.Arc(g, C, (from + to) / 2, a, b, color, to - from);
        }
    }
}
