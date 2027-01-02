using System;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-456 (U-73): the riding HUD in UI Toolkit, as the TS page's #hud, #toast, #trial, #finish-arrow, #outrun,
    /// #outrun-vignette, #outrun-card and #run-card (index.html, ui/hud.css), with the input display (InputDisplay.cs).
    /// The words come from HudText; this file lays them out and runs their clocks. Built from code on one root that
    /// the app mounts over the ride (styles in Resources/SnowboardAnywhere/Hud.uss).
    /// </summary>
    public sealed class Hud
    {
        public readonly VisualElement el = new VisualElement { name = "hud-root", pickingMode = PickingMode.Ignore };
        public readonly InputDisplay input = new InputDisplay();
        /// <summary>the lift picker over the ride (TS #lift-pick)</summary>
        public readonly LiftPicker liftPicker = new LiftPicker();
        /// <summary>the first person goggles and the speed lines, under the HUD's text (TS #lens, #goggles, .speed-lines)</summary>
        public readonly GoggleOverlay goggles = new GoggleOverlay();
        public readonly SpeedLinesView speedLines = new SpeedLinesView();
        /// <summary>the balance meter over the rider's head, for a press and a rail (TS .press-meter)</summary>
        public readonly BalanceMeter balance = new BalanceMeter();
        /// <summary>the rider's speed, big, and how it sits against a park jump ahead</summary>
        public readonly SpeedReadout speed = new SpeedReadout();
        /// <summary>the snow under the board and its depth</summary>
        public readonly SnowReadout snow = new SnowReadout();
        readonly Label fps = Text("fps");
        double fpsAt;
        /// <summary>the replay viewer's bar (TS #replay)</summary>
        public readonly ReplayBar replayBar = new ReplayBar();
        /// <summary>the ring that fills while restart is held (TS #restart-ring)</summary>
        public readonly RestartRing restartRing = new RestartRing();
        /// <summary>the triangle over the time trial ghost, pinned to the edge off screen</summary>
        public readonly GhostMarker ghostMarker = new GhostMarker();
        /// <summary>the conditions readout's hold (TS keeps one in module state)</summary>
        readonly Conditions conditions = new Conditions();
        readonly TrialText trialText = new TrialText();
        /// <summary>the Outrun card's buttons</summary>
        public Action onRetry, onExit;

        readonly VisualElement line = Box("hud");
        readonly Label toast = Text("toast"), prompt = Text("prompt"), help = Text("help");
        string promptShown = "";
        /// <summary>the peak and town names of this session's pack, or null before a ride</summary>
        HorizonLabels horizon;
        /// <summary>the lift name signs of this session's pack, or null before a ride</summary>
        LiftSigns liftSigns;
        VisualElement minimap;
        readonly VisualElement trial = Box("trial"), arrow = Box("finish-arrow"), arrowHead = Part("arrow");
        readonly Label trialTop = Text(), trialBottom = Text(), arrowDist = Text();
        readonly VisualElement trialBar = Part("bar"), trialFill = new VisualElement();
        readonly VisualElement outrun = Box("outrun"), orBar = Part("bar"), orFill = new VisualElement(), adr = Part("adr"), adrFill = new VisualElement();
        readonly Label orTop = Text(), orBottom = Text();
        readonly VisualElement vignette = Box("outrun-vignette"), outrunCard = Box("outrun-card"), runCard = Box("run-card");
        double toastLeft, cardLeft, lineAt = double.NegativeInfinity;
        /// <summary>the time trial's GO</summary>
        public readonly TrialFlash trialFlash = new TrialFlash();
        RunSummary cardSummary;

        public Hud()
        {
            el.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Hud"));
            vignette.style.backgroundImage = Radial();
            el.Add(goggles.el);
            el.Add(speedLines.el);
            el.Add(vignette);
            el.Add(line);
            el.Add(help);
            el.Add(speed.el);
            el.Add(snow.El);
            el.Add(fps);
            el.Add(balance.el);
            el.Add(toast);
            el.Add(prompt);
            el.Add(trialFlash.el);
            trialBar.Add(trialFill);
            trial.Add(trialTop); trial.Add(trialBar); trial.Add(trialBottom);
            el.Add(trial);
            arrow.Add(arrowHead); arrow.Add(arrowDist);
            arrowHead.generateVisualContent += DrawArrow;
            el.Add(arrow);
            el.Add(ghostMarker.el);
            orBar.Add(orFill); adr.Add(adrFill);
            outrun.Add(orTop); outrun.Add(orBar); outrun.Add(orBottom); outrun.Add(adr);
            el.Add(outrun);
            el.Add(input.el);
            runCard.RegisterCallback<ClickEvent>(_ => HideRunCard());
            runCard.pickingMode = PickingMode.Position;
            el.Add(runCard);
            el.Add(outrunCard);
            el.Add(restartRing.el);
            el.Add(liftPicker.Root);
            el.Add(replayBar.el);
            el.RegisterCallback<GeometryChangedEvent>(e =>
            {
                toast.style.maxWidth = HudSpots.MessageWide(e.newRect.width);
                snow.El.style.maxWidth = HudSpots.SongWide(e.newRect.width);
            });
            Hide();
        }

        static Label Text(string name = null) => new Label { name = name, pickingMode = PickingMode.Ignore, enableRichText = true };
        static VisualElement Box(string name) => new VisualElement { name = name, pickingMode = PickingMode.Ignore };
        /// <summary>a part inside a panel, styled by class (Hud.uss `.bar`, `.adr`, `.arrow`)</summary>
        static VisualElement Part(string cls)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(cls);
            return e;
        }
        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>the ride is over (back to the menu): everything off, the hold forgotten</summary>
        public void Hide()
        {
            SetLine("");
            Prompt("");
            Hints("");
            speed.Hide();
            Snow(0, null, false);
            Fps(0, false, 0, false);
            balance.Hide();
            trialFlash.Hide();
            replayBar.Hide();
            restartRing.Update(null);
            Clean(false);
            goggles.Hide();
            speedLines.Hide();
            horizon?.Frame(null, false, false, default);
            liftSigns?.Hide();
            liftPicker.Hide();
            ghostMarker.Update(0, default, false, null, default);
            if (minimap != null) Show(minimap, false);
            Show(trial, false); Show(arrow, false); Show(outrun, false); Show(outrunCard, false);
            vignette.style.opacity = 0;
            toast.RemoveFromClassList("show");
            toastLeft = 0;
            lineAt = double.NegativeInfinity;
            HideRunCard();
            trialText.Clear();
            conditions.reset();
            input.Update(false, null, null, 0, 0);
        }

        // ---------------------------------------------------------------- per frame

        /// <summary>
        /// the prompt in the middle of the screen (TS #prompt), "" for none; hidden while the lift picker is open (TS
        /// body.lift-picking)
        /// </summary>
        public void Prompt(string text)
        {
            if (liftPicker.IsOpen) text = "";
            if (text == promptShown) return;
            promptShown = text;
            prompt.text = text;
            prompt.EnableInClassList("show", text.Length > 0);
        }

        public string promptText => promptShown;

        /// <summary>the key hints in the corner (TS #help), "" for none; hidden on a HUD under 700 px wide, as TS's media rule</summary>
        public void Hints(string text)
        {
            if (help.text != text) help.text = text;
            Show(help, text.Length > 0 && !(el.layout.width < 700));
        }

        public string hintsText => help.text;

        /// <summary>the snow's readout, with the bottom-left line lifted over it; null for none</summary>
        public void Snow(double dt, Rider r, bool metric)
        {
            if (r == null) snow.Hide(); else snow.Update(dt, r, metric);
            el.EnableInClassList("snow-shown", snow.Shown);
        }

        /// <summary>the frame rate in the top left corner (Settings > Show frame rate), twice a second, under the input display</summary>
        public void Fps(double dt, bool on, double rate, bool inputShown)
        {
            Show(fps, on);
            if (!on) { fpsAt = 0; return; }
            fps.EnableInClassList("under-input", inputShown);
            if ((fpsAt -= dt) > 0) return;
            fpsAt = 0.5;
            fps.text = $"{Units.F(rate, 0)} fps";
        }

        /// <summary>
        /// how much of the bottom-left line and of the key hints shows (0..1, <see cref="QuietHud"/>'s; 1 and 1 on the full HUD)
        /// </summary>
        public void Quiet(double lineShare, double hintsShare)
        {
            Fade(line, lineShare);
            Fade(help, hintsShare);
        }

        /// <summary>gone is not drawn at all; else the style sheet has the visibility, which the viewer's clean view takes away</summary>
        static void Fade(VisualElement e, double share)
        {
            e.style.opacity = (float)share;
            e.style.visibility = share > 0 ? new StyleEnum<Visibility>(StyleKeyword.Null) : Visibility.Hidden;
        }

        /// <summary>the replay viewer's clean view: the HUD's text and panels hidden, as TS's eye mode</summary>
        public void Clean(bool on) => el.EnableInClassList("clean", on);
        /// <summary>the trial panel's lower lines as drawn (rich text)</summary>
        public string TrialLines => trialBottom.text;

        /// <summary>a new session's horizon labels, under the rest of the HUD</summary>
        public void SetHorizon(HorizonLabels labels)
        {
            horizon?.el.RemoveFromHierarchy();
            horizon = labels;
            if (labels != null) el.Insert(0, labels.el);
        }

        public HorizonLabels Horizon => horizon;

        /// <summary>a new session's lift name signs, under the rest of the HUD (TS draws them in the 3D view)</summary>
        public void SetLiftSigns(LiftSigns signs)
        {
            liftSigns?.el.RemoveFromHierarchy();
            liftSigns = signs;
            if (signs != null) el.Insert(0, signs.el);
        }

        public LiftSigns LiftSigns => liftSigns;

        /// <summary>the minimap (the map's, which draws it), over the bottom-left line; off until it draws</summary>
        public void SetMinimap(VisualElement e)
        {
            minimap?.RemoveFromHierarchy();
            minimap = e;
            el.Insert(el.IndexOf(line) + 1, e);
            Show(e, false);
        }

        /// <summary>the horizon labels for this frame (see <see cref="HorizonLabels.Frame"/>), on the HUD's size</summary>
        public void Labels(Camera cam, bool visible, bool metric, int maxPeaks = HorizonPick.FullPeaks) =>
            horizon?.Frame(cam, visible, metric, el.layout.size, maxPeaks);

        /// <summary>the lift signs for this frame (see <see cref="LiftSigns.Frame"/>), on the HUD's size</summary>
        public void Signs(double dt, Camera cam, bool visible, double riderX, double riderY, LiftLine boardable) =>
            liftSigns?.Frame(dt, cam, visible, riderX, riderY, boardable, el.layout.size);

        /// <summary>the clocks: the toast, the run card (10 s) and the trial's GO</summary>
        public void Tick(double dt)
        {
            if (toastLeft > 0 && (toastLeft -= dt) <= 0) toast.RemoveFromClassList("show");
            if (cardLeft > 0 && (cardLeft -= dt) <= 0) HideRunCard();
            trialFlash.Tick(dt);
        }

        /// <summary>
        /// the bottom-left line at 10 Hz (its fps and position change every frame, and each new text re-lays the
        /// labels out); `now` the clock (s) the conditions hold runs on
        /// </summary>
        public void Line(Rider r, RunStats stats, bool metric, double now, HudStats st)
        {
            if (now >= lineAt && now - lineAt < 0.1) return;
            lineAt = now;
            SetLine(HudText.Line(r, stats, metric, conditions, now, st));
        }

        /// <summary>one label a line: TS sets the block's line height (1.35 of 22 px) for the small lines too, which rich text can't</summary>
        void SetLine(string text)
        {
            lineText = text;
            var lines = text.Length == 0 ? new string[0] : text.Split('\n');
            Lines = lines.Length;
            while (line.childCount < lines.Length) line.Add(Text());
            for (int i = 0; i < line.childCount; i++)
            {
                var l = (Label)line[i];
                Show(l, i < lines.Length);
                if (i < lines.Length) l.text = lines[i];
            }
        }

        /// <summary>
        /// the time trial panel and, while a course is on, the edge arrow toward its finish (`finish` in Unity terms); with a
        /// ghost, its marker and the panel's live gap
        /// </summary>
        public void Trial(double dt, TimeTrial t, bool metric, Camera cam, Vector3 finish, GhostHud ghost = default)
        {
            var race = ghost.Race;
            var p = t == null ? new PanelText() : trialText.Update(dt, t, metric, race);
            Panel(trial, trialTop, trialBottom, trialBar, trialFill, p);
            bool on = false;
            if (t != null && t.state != TrialState.idle && t.course != null && cam != null)
            {
                var v = LensView.Viewport(cam, finish);
                if (!EdgePin.OnScreen(v))
                {
                    var at = EdgePin.Pin(v, el.layout.size, out float angle);
                    arrow.style.left = at.x;
                    arrow.style.top = at.y;
                    arrowHead.style.rotate = new Rotate(Angle.Radians(angle));
                    arrowDist.text = HudText.TrialDist(Math.Max(0, t.course.length - t.along), metric);
                    on = true;
                }
            }
            Show(arrow, on);
            ghostMarker.Update(dt, race != null && race.Live && cam != null ? ghost : default, metric, cam, el.layout.size);
        }

        /// <summary>The trial's news (TS HudEvents 'trial').</summary>
        public void OnTrialEvent(TrialEvent e, int candidates)
        {
            trialText.OnEvent(e, candidates);
            if (e.kind == TrialEventKind.start) trialFlash.Show(e.course.name);
        }

        /// <summary>the Outrun panel and the frost from the edges</summary>
        public void Outrun(Outrun o, bool metric, string boostKey)
        {
            double v = 0;
            var p = o == null ? new PanelText { bar = double.NaN } : OutrunText.Panel(o, metric, boostKey, out v);
            Panel(outrun, orTop, orBottom, orBar, orFill, p);
            orFill.EnableInClassList("red", p.red);
            bool chase = p.shown && o.phase == OutrunPhase.chase;
            Show(adr, chase);
            if (chase) adrFill.style.width = Length.Percent((float)Math.Round(o.adrenaline * 100));
            vignette.style.opacity = (float)(v * 0.85);
            vignette.style.unityBackgroundImageTintColor = p.red ? new Color(0.7f, 0, 0.06f) : new Color(0.86f, 0.92f, 1f);
        }

        static void Panel(VisualElement box, Label top, Label bottom, VisualElement bar, VisualElement fill, PanelText p)
        {
            Show(box, p.shown);
            if (!p.shown) return;
            top.text = p.top;
            bottom.text = p.bottom;
            Show(bottom, !string.IsNullOrEmpty(p.bottom));
            Show(bar, !double.IsNaN(p.bar));
            if (!double.IsNaN(p.bar)) fill.style.width = Length.Percent((float)(p.bar * 100));
        }

        // ---------------------------------------------------------------- toasts and cards

        /// <summary>the short message at the bottom (tricks, presses, falls), over the speed's dial, `ms` long</summary>
        public void Toast(string text, int ms = HudText.ToastMs)
        {
            toast.text = $"<noparse>{text}</noparse>";
            toast.AddToClassList("show");
            toastLeft = ms / 1000.0;
        }

        public string lineText { get; private set; } = "";
        /// <summary>how many lines the bottom-left text has now</summary>
        public int Lines { get; private set; }

        /// <summary>FEAT-055: the after-run card for 10 s (or until clicked)</summary>
        public void ShowRunCard(RunSummary s, bool metric)
        {
            var f = HudText.RunCard(s, metric);
            runCard.Clear();
            runCard.Add(new Label(f.name) { name = "name", enableRichText = false });
            cardSummary = s;
            var map = new VisualElement { name = "line" };
            map.generateVisualContent += DrawLine;
            runCard.Add(map);
            foreach (var r in f.rows)
            {
                var row = new VisualElement();
                row.AddToClassList("row");
                var k = new Label(r.k); k.AddToClassList("k");
                var v = new Label(r.v + (r.pb ? " <color=#facc15>PB</color>" : "")) { enableRichText = true };
                v.AddToClassList("v");
                row.Add(k); row.Add(v);
                runCard.Add(row);
            }
            runCard.Add(new Label(f.today) { name = "today" });
            Show(runCard, true);
            cardLeft = 10;
        }

        public void HideRunCard() { cardLeft = 0; Show(runCard, false); }
        public bool runCardShown => cardLeft > 0;

        /// <summary>the Outrun end card (EATEN / ESCAPED, the stats, Retry and Exit)</summary>
        public void ShowOutrunCard(Outrun o, bool eaten)
        {
            var f = OutrunText.Card(o, eaten);
            outrunCard.Clear();
            var panel = new VisualElement { name = "panel" };
            var title = new Label(f.title) { name = "title" };
            title.AddToClassList(eaten ? "eaten" : "escaped");
            panel.Add(title);
            panel.Add(new Label(f.sub) { name = "sub" });
            for (int i = 0; i < f.rows.Count; i++)
            {
                var row = new VisualElement();
                row.AddToClassList("row");
                if (f.rows[i].pb) row.AddToClassList("total");
                row.Add(new Label(f.rows[i].k));
                var v = new Label(f.rows[i].v + (i == f.rows.Count - 1 && f.isBest ? " <color=#fbbf24>new!</color>" : "")) { enableRichText = true };
                v.AddToClassList("v");
                row.Add(v);
                panel.Add(row);
            }
            var retry = new Button(() => { HideOutrunCard(); onRetry?.Invoke(); }) { text = "Retry" };
            retry.AddToClassList("primary");
            var exit = new Button(() => { HideOutrunCard(); onExit?.Invoke(); }) { text = "Exit Outrun" };
            exit.AddToClassList("ghost");
            panel.Add(retry); panel.Add(exit);
            outrunCard.Add(panel);
            outrunCard.pickingMode = PickingMode.Position;
            Show(outrunCard, true);
        }

        public void HideOutrunCard() => Show(outrunCard, false);
        public bool outrunCardOpen => outrunCard.style.display == DisplayStyle.Flex;

        // ---------------------------------------------------------------- drawing

        /// <summary>the run's line fitted into the card's map with north up (pack x east, y north), green start, red end</summary>
        void DrawLine(MeshGenerationContext ctx)
        {
            var line = cardSummary?.line;
            if (line == null || line.Count < 2) return;
            var r = ctx.visualElement.contentRect;
            double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
            foreach (var p in line) { x0 = Math.Min(x0, p[0]); y0 = Math.Min(y0, p[1]); x1 = Math.Max(x1, p[0]); y1 = Math.Max(y1, p[1]); }
            const double pad = 10;
            double k = Math.Min((r.width - 2 * pad) / Math.Max(1, x1 - x0), (r.height - 2 * pad) / Math.Max(1, y1 - y0));
            double ox = (r.width - (x1 - x0) * k) / 2, oy = (r.height - (y1 - y0) * k) / 2;
            Vector2 P(double[] q) => new Vector2((float)(ox + (q[0] - x0) * k), (float)(r.height - (oy + (q[1] - y0) * k)));
            var g = ctx.painter2D;
            g.lineWidth = 3; g.lineCap = LineCap.Round; g.lineJoin = LineJoin.Round; g.strokeColor = new Color32(0x38, 0xbd, 0xf8, 255);
            g.BeginPath();
            g.MoveTo(P(line[0]));
            for (int i = 1; i < line.Count; i++) g.LineTo(P(line[i]));
            g.Stroke();
            Dot(g, P(line[0]), new Color32(0x22, 0xc5, 0x5e, 255));
            Dot(g, P(line[line.Count - 1]), new Color32(0xef, 0x44, 0x44, 255));
        }

        static void Dot(Painter2D g, Vector2 c, Color col)
        {
            g.fillColor = col;
            g.BeginPath(); g.Arc(c, 4, 0, 360); g.Fill();
        }

        /// <summary>the finish arrow: a yellow triangle pointing up, turned by its rotate</summary>
        static void DrawArrow(MeshGenerationContext ctx)
        {
            var r = ctx.visualElement.contentRect;
            var g = ctx.painter2D;
            g.fillColor = new Color32(0xfa, 0xcc, 0x15, 255);
            g.BeginPath();
            g.MoveTo(new Vector2(r.width / 2, 0)); g.LineTo(new Vector2(r.width, r.height)); g.LineTo(new Vector2(0, r.height)); g.ClosePath();
            g.Fill();
        }

        /// <summary>the vignette's ramp (USS has no radial gradient): clear in the middle to opaque at the corners, tinted per state</summary>
        static Texture2D Radial()
        {
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    // TS: transparent to 45 %, .55 at 80 %, .9 at the edge of the ellipse (farthest corner = 100 %)
                    float d = Mathf.Sqrt(Sq((i + 0.5f) / N * 2 - 1) + Sq((j + 0.5f) / N * 2 - 1)) / Mathf.Sqrt(2);
                    float a = d < 0.45f ? 0 : d < 0.8f ? Mathf.Lerp(0, 0.55f, (d - 0.45f) / 0.35f) : Mathf.Lerp(0.55f, 0.9f, (d - 0.8f) / 0.2f);
                    px[j * N + i] = new Color(1, 1, 1, a);
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        static float Sq(float v) => v * v;
    }
}
