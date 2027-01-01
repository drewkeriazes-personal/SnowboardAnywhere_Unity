using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The card of the board picked (<see cref="BoardStats"/>): its sizes, its shape from above with where he stands, its profile
    /// from the side, its flex, and bars for how it rides with a mark where the plain board sits. In the gear room beside the
    /// board and in Settings beside its row. Nothing on it takes a click.
    /// </summary>
    public sealed class BoardCard
    {
        public readonly VisualElement Root = new VisualElement { name = "board-card", pickingMode = PickingMode.Ignore };
        static readonly Color Ink = new Color(1, 1, 1, 0.92f), Faint = new Color(1, 1, 1, 0.34f), Fill = new Color(1, 1, 1, 0.1f);
        static readonly Color32 Accent = new Color32(255, 209, 102, 255);
        /// <summary>mm, half his stance: where the middles of his feet are from its middle</summary>
        const float HalfStance = 285;

        public BoardCard()
        {
            Root.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/BoardCard"));
        }

        /// <summary>the board in the settings now; nothing on skis</summary>
        public void Show(Settings s)
        {
            Root.Clear();
            var b = BoardStats.Of(s);
            Root.style.display = b != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (b == null) return;
            SettingsScreen.Text(Root, "kind", b.Kind.ToUpperInvariant());
            SettingsScreen.Text(Root, "name", b.Name.ToUpperInvariant());

            var sizes = SettingsScreen.Add(Root, "sizes");
            foreach (var (label, value) in b.Sizes)
            {
                var cell = SettingsScreen.Add(sizes, "size");
                SettingsScreen.Text(cell, "k", label);
                SettingsScreen.Text(cell, "v", value);
            }
            Drawn("shape", "Shape", b.Outline, g => Shape(g, b.Plan));
            SettingsScreen.Text(Root, "said", b.Stance);
            Drawn("profile", "Profile", b.Profile, g => Profile(g, b.Plan));
            Drawn("flex", "Flex", b.Flex, g => Flex(g, b.Plan));

            var ride = SettingsScreen.Add(Root, "ride");
            foreach (var bar in b.Ride)
            {
                var row = SettingsScreen.Add(ride, "bar");
                SettingsScreen.Text(row, "k", bar.Label);
                var track = SettingsScreen.Add(row, "track");
                var fill = SettingsScreen.Add(track, "fill");
                fill.style.width = Length.Percent(100 * bar.Fill);
                SettingsScreen.Add(track, "mark").style.left = Length.Percent(100 * BoardStats.Bar.Plain);
            }
            SettingsScreen.Text(Root, "said", "The line on each bar is the plain board.");
            if (b.Note != null) SettingsScreen.Text(Root, "said", b.Note);
            Root.Query().ForEach(e => e.pickingMode = PickingMode.Ignore);
        }

        void Drawn(string cls, string label, string value, System.Action<Painter2D> paint)
        {
            var head = SettingsScreen.Add(Root, "head");
            SettingsScreen.Text(head, "k", label);
            SettingsScreen.Text(head, "v", value);
            var art = SettingsScreen.Add(Root, cls);
            art.generateVisualContent += ctx => paint(ctx.painter2D);
        }

        // every picture is drawn with the nose to the left, in a box this wide and high (px), which the styles give it
        const float Wide = 272, ShapeTall = 56, ProfileTall = 26;

        /// <summary>from above: its own outline at one scale for every board, the nose left, his feet and where his weight falls</summary>
        static void Shape(Painter2D g, BoardPlan p)
        {
            const float scale = Wide / 1600;
            float mid = Wide / 2, cy = ShapeTall / 2;
            float X(float mm) => mid + mm * scale;
            float half = p.Length / 2, nose = -half + p.NoseTip, tail = half - p.TailTip, waist = (nose + tail) / 2;
            g.fillColor = Fill;
            g.strokeColor = Ink;
            g.lineWidth = 1.5f;
            g.BeginPath();
            void Side(int s, bool back)
            {
                float N = cy + s * p.Nose / 2 * scale, W = cy + s * p.Waist / 2 * scale, T = cy + s * p.Tail / 2 * scale;
                // a quadratic through the waist: its control point is as far past it as the ends are before it
                float C = 2 * W - (N + T) / 2;
                if (!back) { g.LineTo(new Vector2(X(nose), N)); g.QuadraticCurveTo(new Vector2(X(waist), C), new Vector2(X(tail), T)); }
                else { g.LineTo(new Vector2(X(tail), T)); g.QuadraticCurveTo(new Vector2(X(waist), C), new Vector2(X(nose), N)); }
            }
            float round = 0.56f;
            g.MoveTo(new Vector2(X(-half), cy));
            float n = p.Nose / 2 * scale, t = p.Tail / 2 * scale;
            g.BezierCurveTo(new Vector2(X(-half), cy - n * round), new Vector2(X(nose - p.NoseTip * round), cy - n), new Vector2(X(nose),
                cy - n));
            Side(-1, false);
            g.BezierCurveTo(new Vector2(X(tail + p.TailTip * round), cy - t), new Vector2(X(half), cy - t * round), new Vector2(X(half),
                cy));
            g.BezierCurveTo(new Vector2(X(half), cy + t * round), new Vector2(X(tail + p.TailTip * round), cy + t), new Vector2(X(tail),
                cy + t));
            Side(1, true);
            g.BezierCurveTo(new Vector2(X(nose - p.NoseTip * round), cy + n), new Vector2(X(-half), cy + n * round),
                new Vector2(X(-half), cy));
            g.ClosePath();
            g.Fill();
            g.Stroke();
            // the middle of its edge, and his stance about its own middle
            Line(g, X(waist), cy - 6, X(waist), cy + 6, Faint, 1);
            foreach (int s in new[] { -1, 1 }) Line(g, X(p.Stance + s * HalfStance), cy - 13, X(p.Stance + s * HalfStance), cy + 13, Ink,
                5);
            GaugePaint.Disc(g, new Vector2(X(p.Stance), cy), 3.5f, Accent);
        }

        /// <summary>from the side with no weight on it, its rise drawn many times life so it can be seen</summary>
        static void Profile(Painter2D g, BoardPlan p)
        {
            const float scale = Wide / 1600, arch = 7, tip = 15, snow = ProfileTall - 4;
            float half = p.Length / 2, mid = Wide / 2;
            // how far in from each contact point the board has already left the snow (mm)
            float early = p.Profile == BoardProfile.Camber ? 0 : p.Profile == BoardProfile.CamberRockerTips ? 200 : 130,
                noseIn = p.Profile == BoardProfile.CamberRockerNose ? 230 : early,
                tailIn = p.Profile == BoardProfile.CamberRockerNose ? 0 : early;
            float from = -half + p.NoseTip + noseIn, to = half - p.TailTip - tailIn;
            Line(g, 0, snow + 2, Wide, snow + 2, Faint, 1);
            g.strokeColor = Ink;
            g.lineWidth = 3;
            g.lineCap = LineCap.Round;
            g.lineJoin = LineJoin.Round;
            g.BeginPath();
            for (int i = 0; i <= 80; i++)
            {
                float x = -half + p.Length * i / 80, up;
                if (x < from) up = tip * Mathf.Pow((from - x) / (p.NoseTip + noseIn), 1.8f);
                else if (x > to) up = tip * Mathf.Pow((x - to) / (p.TailTip + tailIn), 1.8f);
                else up = arch * Mathf.Sin(Mathf.PI * (x - from) / (to - from));
                var at = new Vector2(mid + x * scale, snow - up);
                if (i == 0) g.MoveTo(at); else g.LineTo(at);
            }
            g.Stroke();
        }

        /// <summary>ten steps from soft to stiff, lit over the range it is made to</summary>
        static void Flex(Painter2D g, BoardPlan p)
        {
            const float gap = 4, wide = (Wide - 9 * gap) / 10;
            for (int i = 1; i <= 10; i++)
            {
                float x = (i - 1) * (wide + gap);
                Line(g, x, 4, x + wide, 4, i >= p.FlexFrom && i <= p.FlexTo ? (Color)Accent : Fill, 8);
            }
        }

        static void Line(Painter2D g, float x0, float y0, float x1, float y1, Color c, float width) =>
            GaugePaint.Line(g, new Vector2(x0, y0), new Vector2(x1, y1), c, width, LineCap.Butt);
    }
}
