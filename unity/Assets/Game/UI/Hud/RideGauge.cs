using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The gauge round the speed: a dark fan behind the digits with an arc over them, a word under it and a small board seen from
    /// above to their left. What it shows is <see cref="RideGaugeState"/>; this paints it with Painter2D, again only when the
    /// look changes, and Hud.uss places the words and fades it in and out.
    /// </summary>
    public sealed class RideGauge
    {
        /// <summary>the element's size (px, as in Hud.uss); the arc's middle is that of its bottom edge, the dial's</summary>
        const float W = 320, H = 164;
        const float R = 142, FanR = 160, FanEnd = 66, Stroke = 12, StrokeWide = 20;
        /// <summary>the board's middle from the arc's, and its picture's scale</summary>
        const float BoardX = -92, BoardY = -39, BoardScale = 0.56f;
        /// <summary>the board in its own units: half its width, from its middle to where the round ends start, and to a binding</summary>
        const float HalfW = 14, HalfL = 40, Binding = 20.5f;

        static readonly Color Fan = new Color32(20, 24, 34, 189), Edging = new Color32(20, 24, 34, 242), Track = new Color(1, 1, 1, 0.26f);
        static readonly Color Good = Hex(0x22c55e), Caution = Hex(0xfbbf24), Danger = Hex(0xff6b6b);
        static readonly Color Deck = Hex(0xe8ebf2), Bindings = Hex(0x30384a);
        /// <summary>the word's class in Hud.uss by <see cref="Tone"/></summary>
        static readonly string[] ToneClass = { null, null, "good", "caution", "danger" };
        static readonly int[] Sides = { -1, 1 };
        static readonly Vector2 C = new Vector2(W / 2, H);

        public readonly VisualElement el = SpeedReadout.Part("gauge");
        readonly Label _word = SpeedReadout.Words("word"), _from = SpeedReadout.Words("from"), _to = SpeedReadout.Words("to");
        GaugeLook _drawn;
        Tone _tone;

        public RideGaugeState State { get; } = new RideGaugeState();

        public RideGauge()
        {
            el.Add(_from); el.Add(_word); el.Add(_to);
            el.generateVisualContent += ctx => Paint(ctx.painter2D, _drawn);
        }

        public void Update(double dt, in RideReading now, SpeedReadoutState speed)
        {
            State.Update(dt, now, speed);
            if (State.Moment == Moment.None) return; // fading out as it was
            if (!State.Look.Equals(_drawn))
            {
                _drawn = State.Look;
                el.MarkDirtyRepaint();
            }
            bool jump = State.Moment == Moment.Jump;
            SpeedReadout.Set(_word, State.Word);
            SpeedReadout.Set(_from, jump ? speed.From : "");
            SpeedReadout.Set(_to, jump ? speed.To : "");
            if (State.WordTone == _tone) return;
            if (ToneClass[(int)_tone] is string was) _word.RemoveFromClassList(was);
            _tone = State.WordTone;
            if (ToneClass[(int)_tone] is string next) _word.AddToClassList(next);
        }

        // ---------------------------------------------------------------- drawing

        public static void Paint(Painter2D g, in GaugeLook look)
        {
            g.lineJoin = LineJoin.Round;
            g.fillColor = Fan;
            g.BeginPath();
            g.Arc(C, FanR, -FanEnd - 90, FanEnd - 90); // Painter2D's 0 is to the right, clockwise on screen
            g.LineTo(C + new Vector2(134, -14));
            g.QuadraticCurveTo(C + new Vector2(132, 0), C + new Vector2(118, 0));
            g.LineTo(C + new Vector2(-118, 0));
            g.QuadraticCurveTo(C + new Vector2(-132, 0), C + new Vector2(-134, -14));
            g.ClosePath();
            g.Fill();

            const float End = (float)RideGaugeState.End;
            Arc(g, -End, End, Track, Stroke);
            Stretch(g, look.A);
            Stretch(g, look.B);
            if (look.Middle) Tick(g, 0, 3, 132, 152);
            else Tick(g, (float)look.Marker, 6, 128, 157);
            Board(g, look);
        }

        static Color Of(Tone t) => t == Tone.Good ? Good : t == Tone.Caution ? Caution : t == Tone.Danger ? Danger : Color.white;

        static void Stretch(Painter2D g, in Zone z)
        {
            if (z.Tone == Tone.None || z.To <= z.From) return;
            Arc(g, (float)z.From, (float)z.To, Of(z.Tone), z.Tone == Tone.Danger ? StrokeWide : Stroke);
        }

        static void Arc(Painter2D g, float from, float to, Color color, float width)
        {
            g.lineCap = LineCap.Butt;
            g.strokeColor = color;
            g.lineWidth = width;
            g.BeginPath();
            g.Arc(C, R, from - 90, to - 90);
            g.Stroke();
        }

        /// <summary>the point `deg` off the arc's top (+ right) at radius `r`</summary>
        static Vector2 P(float deg, float r)
        {
            float a = deg * Mathf.Deg2Rad;
            return C + new Vector2(r * Mathf.Sin(a), -r * Mathf.Cos(a));
        }

        static void Tick(Painter2D g, float at, float width, float from, float to)
        {
            Line(g, P(at, from), P(at, to), Edging, width + 4, LineCap.Butt);
            Line(g, P(at, from + 1), P(at, to - 1), Color.white, width, LineCap.Butt);
        }

        static void Line(Painter2D g, Vector2 a, Vector2 b, Color color, float width, LineCap cap)
        {
            g.lineCap = cap;
            g.strokeColor = color;
            g.lineWidth = width;
            g.BeginPath();
            g.MoveTo(a);
            g.LineTo(b);
            g.Stroke();
        }

        /// <summary>a point of the little board, `x` to its right and `y` toward its back, turned by `deg`</summary>
        static Vector2 B(double deg, float x, float y)
        {
            float a = (float)deg * Mathf.Deg2Rad, sin = Mathf.Sin(a), cos = Mathf.Cos(a);
            return C + new Vector2(BoardX + (x * cos - y * sin) * BoardScale, BoardY + (x * sin + y * cos) * BoardScale);
        }

        static void Board(Painter2D g, in GaugeLook look)
        {
            double at = look.Board;
            foreach (int side in Sides)
                if (look.Skis) Line(g, B(at, side * 9, -HalfL - 8), B(at, side * 9, HalfL + 8), Deck, 11 * BoardScale, LineCap.Round);
            if (!look.Skis)
            {
                Line(g, B(at, 0, -HalfL), B(at, 0, HalfL), Deck, 2 * HalfW * BoardScale, LineCap.Round);
                foreach (int end in Sides)
                    Line(g, B(at, -10, end * Binding), B(at, 10, end * Binding), Bindings, 7 * BoardScale, LineCap.Butt);
            }
            if (look.Nose) Nose(g, Mathf.Cos((float)at * Mathf.Deg2Rad) < 0 ? at + 180 : at);
            if (look.Edge == 0) return;
            float width = look.EdgeTone == Tone.Danger ? 13 : look.EdgeTone == Tone.Caution ? 10 : 7;
            float x = look.Edge * (HalfW + 3 + width / 2);
            Line(g, B(at, x, 4 - HalfL), B(at, x, HalfL - 4), Of(look.EdgeTone), width * BoardScale, LineCap.Round);
        }

        /// <summary>the end that goes first, sinking</summary>
        static void Nose(Painter2D g, double at)
        {
            g.fillColor = Caution;
            g.BeginPath();
            g.MoveTo(B(at, -HalfW, -26));
            g.LineTo(B(at, -HalfW, -HalfL));
            g.Arc(B(at, 0, -HalfL), HalfW * BoardScale, (float)at - 180, (float)at);
            g.LineTo(B(at, HalfW, -26));
            g.ClosePath();
            g.Fill();
        }

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
