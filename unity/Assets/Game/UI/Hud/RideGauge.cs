using UnityEngine;
using UnityEngine.UIElements;
using static SnowboardAnywhere.Game.UI.GaugePaint;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The gauge round the speed: a thin arc over the digits, a word under it and a small board seen from
    /// above to their left. What it shows is <see cref="RideGaugeState"/>; this paints it with Painter2D: the
    /// empty arc once, what moves on it only when the look changes. Nothing stands behind it, so the snow shows through; a dark
    /// edge round each line reads on snow. Hud.uss places the words, fades them and keeps it quieter at rest.
    /// </summary>
    public sealed class RideGauge
    {
        /// <summary>the element's size (px, as in Hud.uss); the arc's middle is that of its bottom edge, the dial's</summary>
        const float W = 240, H = 104;
        const float R = 94, Thin = 3, Stroke = 6, StrokeWide = 9, Rim = 3;
        /// <summary>the board's middle from the arc's, and its picture's scale</summary>
        const float BoardX = -64, BoardY = -25, BoardScale = 0.38f;
        /// <summary>the board in its own units: half its width, from its middle to where the round ends start, and to a binding</summary>
        const float HalfW = 14, HalfL = 40, Binding = 20.5f;

        /// <summary>the empty arc and its dark edge, both let the snow through</summary>
        static readonly Color Rail = new Color(1, 1, 1, 0.8f), Under = Clear(Edging, 0.4f);
        static readonly Color Deck = Hex(0xe8ebf2), Bindings = Hex(0x30384a);
        /// <summary>the word's class in Hud.uss by <see cref="Tone"/></summary>
        static readonly string[] ToneClass = { null, "good", "caution", "caution", "failed" };
        static readonly int[] Sides = { -1, 1 };
        static readonly Vector2 C = new Vector2(W / 2, H);

        public readonly VisualElement el = SpeedReadout.Part("gauge");
        readonly VisualElement _live = SpeedReadout.Part("live");
        readonly Label _word = SpeedReadout.Words("word"), _from = SpeedReadout.Words("from"), _to = SpeedReadout.Words("to");
        GaugeLook _drawn;
        Tone _tone;

        public RideGaugeState State { get; } = new RideGaugeState();

        public RideGauge()
        {
            el.Add(_live); el.Add(_from); el.Add(_word); el.Add(_to);
            el.generateVisualContent += ctx => Frame(ctx.painter2D);
            _live.generateVisualContent += ctx => Paint(ctx.painter2D, _drawn);
        }

        public void Update(double dt, in RideReading now, SpeedReadoutState speed)
        {
            State.Update(dt, now, speed);
            if (!State.Shown) return; // fading out as it was
            if (!State.Look.Equals(_drawn))
            {
                _drawn = State.Look;
                _live.MarkDirtyRepaint();
            }
            bool jump = State.Moment == Moment.Jump;
            Say(_word, State.Word);
            Say(_from, jump ? speed.From : "");
            Say(_to, jump ? speed.To : "");
            if (State.Word.Length == 0) return; // it keeps its colour as it goes
            if (State.WordTone == _tone) return;
            if (ToneClass[(int)_tone] is string was) _word.RemoveFromClassList(was);
            _tone = State.WordTone;
            if (ToneClass[(int)_tone] is string next) _word.AddToClassList(next);
        }

        /// <summary>words fade in and out (Hud.uss `.said`), out with what they said</summary>
        static void Say(Label l, string s)
        {
            if (s.Length > 0) SpeedReadout.Set(l, s);
            if (l.ClassListContains("said") != s.Length > 0) l.EnableInClassList("said", s.Length > 0);
        }

        // ---------------------------------------------------------------- drawing

        static void Frame(Painter2D g)
        {
            const float End = (float)RideGaugeState.End;
            Arc(g, C, R, -End - 1, End + 1, Under, Thin + Rim);
            Arc(g, C, R, -End, End, Rail, Thin);
        }

        static void Paint(Painter2D g, in GaugeLook look)
        {
            float mix = Mathf.SmoothStep(0, 1, (float)look.Mix);
            if (mix < 1) Marks(g, look.Was, 1 - mix);
            Marks(g, look.Arc, mix);
            Board(g, look);
        }

        static void Marks(Painter2D g, in ArcMarks m, float alpha)
        {
            Stretch(g, m.A, alpha);
            if (m.Middle) Tick(g, C, 0, 2, 87, 101, Color.white, alpha);
            else Tick(g, C, (float)m.Marker, 4, 85, 102, Color.white, alpha);
        }

        static Color Of(Tone t) => t == Tone.Good ? Good : t == Tone.Failed ? Failed : Caution;

        static void Stretch(Painter2D g, in Zone z, float alpha)
        {
            if (z.Tone == Tone.None || z.To <= z.From) return;
            float width = z.Tone >= Tone.Alarm ? StrokeWide : Stroke;
            Arc(g, C, R, (float)z.From - 1, (float)z.To + 1, Clear(Edging, alpha), width + Rim);
            Arc(g, C, R, (float)z.From, (float)z.To, Clear(Of(z.Tone), alpha), width);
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
                if (look.Skis) Edged(g, B(at, side * 9, -HalfL - 8), B(at, side * 9, HalfL + 8), Deck, 11 * BoardScale);
            if (!look.Skis)
            {
                Edged(g, B(at, 0, -HalfL), B(at, 0, HalfL), Deck, 2 * HalfW * BoardScale);
                foreach (int end in Sides)
                    Line(g, B(at, -10, end * Binding), B(at, 10, end * Binding), Bindings, 7 * BoardScale, LineCap.Butt);
            }
            if (look.Nose) Nose(g, Mathf.Cos((float)at * Mathf.Deg2Rad) < 0 ? at + 180 : at);
            if (look.Edge == 0) return;
            float width = look.EdgeTone >= Tone.Alarm ? 14 : look.EdgeTone == Tone.Caution ? 11 : 9;
            float x = look.Edge * (HalfW + 4 + width / 2);
            Edged(g, B(at, x, 4 - HalfL), B(at, x, HalfL - 4), Of(look.EdgeTone), width * BoardScale);
        }

        static void Edged(Painter2D g, Vector2 a, Vector2 b, Color color, float width)
        {
            Line(g, a, b, Edging, width + Rim, LineCap.Round);
            Line(g, a, b, color, width, LineCap.Round);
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
    }
}
