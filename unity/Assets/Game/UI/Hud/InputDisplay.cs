using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.UIElements;
using SimInput = SnowboardAnywhere.Sim.Input;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-049 (TS ui/InputView.ts): the on-screen input display, in the top left corner. The two sticks (the
    /// dead zone as a dashed ring, the raw position as a dot), the triggers' travel with the trigger dead zone marked,
    /// the face buttons, bumpers and D-pad, then the rider's input: the steer (-1 .. 1) and the actions held. On the
    /// keyboard the left stick shows the steer and tuck / brake keys. One 300 x 108 element drawn with Painter2D; the
    /// words are labels over it (Painter2D draws no text).
    /// </summary>
    public sealed class InputDisplay
    {
        const float W = 300, H = 108, STICK_R = 30, LSX = 54, RSX = 246, SY = 50, BAR_W = 104, BAR_Y = 56;
        static readonly string[] ACTIONS = { "TUCK", "BRAKE", "JUMP", "GRAB" };
        static readonly Color Lit = new Color32(0xfb, 0xbf, 0x24, 255), Blue = new Color32(0x38, 0xbd, 0xf8, 255);

        public readonly VisualElement el = new VisualElement { name = "input-view", pickingMode = PickingMode.Ignore };
        readonly Label steerText, lsText, rsText, ltText, rtText;
        readonly Label[] actionText = new Label[ACTIONS.Length];
        bool shown = true;

        // what is drawn this frame
        bool pad;
        float dead, trigDead, lx, ly, rx, ry, lt, rt, steer;
        readonly bool[] held = new bool[ACTIONS.Length];
        readonly bool[] buttons = new bool[10];

        public InputDisplay()
        {
            el.generateVisualContent += Draw;
            Label At(float x, float y, int size)
            {
                var l = new Label { pickingMode = PickingMode.Ignore };
                l.AddToClassList("t");
                l.style.left = x - 40; l.style.top = y - size; l.style.fontSize = size;
                el.Add(l);
                return l;
            }
            steerText = At(W / 2, BAR_Y + 21, 10);
            lsText = At(LSX, SY + STICK_R + 13, 9); rsText = At(RSX, SY + STICK_R + 13, 9);
            ltText = At(12, 14 + 72 + 13, 9); rtText = At(W - 12, 14 + 72 + 13, 9);
            float aw = 30;
            for (int i = 0; i < ACTIONS.Length; i++) actionText[i] = At(W / 2 - ACTIONS.Length * aw / 2 + i * aw + aw / 2, BAR_Y + 40, 9);
        }

        /// <summary>
        /// this frame's input (`i` the rider's, after RideControls) with the stick and trigger dead zones from the
        /// settings, so the tick sits where the tuck and brake start; or hide the display
        /// </summary>
        public void Update(bool show, SimInput i, Gamepad gp, float stickDead, float trigDeadZone)
        {
            if (show != shown) { shown = show; el.style.display = show ? DisplayStyle.Flex : DisplayStyle.None; }
            if (!show || i == null) return;
            pad = gp != null;
            dead = stickDead; trigDead = trigDeadZone;
            if (pad)
            {
                // the Gamepad API's axes: y down
                // the left one raw, as the ride reads it, so it leaves the ring where the rider starts to answer
                Vector2 l = gp.leftStick.ReadUnprocessedValue(), r = gp.rightStick.ReadValue();
                lx = l.x; ly = -l.y; rx = r.x; ry = -r.y;
                lt = gp.leftTrigger.ReadValue(); rt = gp.rightTrigger.ReadValue();
                var b = new[] { gp.buttonNorth, gp.buttonWest, gp.buttonEast, gp.buttonSouth, gp.leftShoulder, gp.rightShoulder, gp.dpad.up, gp.dpad.down, gp.dpad.left, gp.dpad.right };
                for (int k = 0; k < b.Length; k++) buttons[k] = b[k].isPressed;
            }
            else
            {
                // keyboard: the left stick shows what the keys ask for (steer across, tuck up, brake down; his lean in a spin on the snow)
                bool forward = i.Tuck || i.Ahead > 0 || i.Fore > 0;
                lx = (float)i.Steer; ly = (i.Brake || i.Fore < 0 ? 1 : 0) - (forward ? 1 : 0); rx = ry = 0;
                lt = i.Brake ? 1 : (float)i.AcrossLeft; rt = forward ? 1 : (float)i.AcrossRight;
            }
            steer = Mathf.Clamp((float)i.Steer, -1, 1);
            held[0] = i.Tuck; held[1] = i.Brake; held[2] = i.JumpHeld; held[3] = i.Grab;

            bool ds = gp is DualShockGamepad;
            steerText.text = $"steer {(steer >= 0 ? " " : "")}{Units.F(steer)}";
            lsText.text = pad ? "L" : "keys"; rsText.text = pad ? "R" : "";
            ltText.text = pad ? (ds ? "L2" : "LT") : "S"; rtText.text = pad ? (ds ? "R2" : "RT") : "W";
            for (int k = 0; k < ACTIONS.Length; k++)
            {
                actionText[k].text = ACTIONS[k];
                actionText[k].style.color = held[k] ? Lit : new Color(1, 1, 1, 0.3f);
                actionText[k].style.unityFontStyleAndWeight = held[k] ? FontStyle.Bold : FontStyle.Normal;
            }
            el.MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext ctx)
        {
            var g = ctx.painter2D;
            g.fillColor = new Color(12 / 255f, 16 / 255f, 24 / 255f, 0.55f);
            Round(g, 0, 0, W, H, 12); g.Fill();
            float ring = pad ? dead : 0;
            Stick(g, LSX, SY, lx, ly, ring, false);
            Stick(g, RSX, SY, rx, ry, ring, !pad);
            // a key is all or nothing: its bar's tick is the midpoint, not the trigger setting
            Trigger(g, 8, lt, pad ? trigDead : 0.5f);
            Trigger(g, W - 16, rt, pad ? trigDead : 0.5f);
            float mx = W / 2;
            if (pad)
            {
                // face buttons in a diamond, bumpers above, the D-pad left of the steer bar's centre
                Dot(g, mx + 18, 18, 5, buttons[0]); Dot(g, mx + 8, 28, 5, buttons[1]); Dot(g, mx + 28, 28, 5, buttons[2]); Dot(g, mx + 18, 38, 5, buttons[3]);
                Pill(g, mx - 52, 6, 22, 7, buttons[4]); Pill(g, mx + 30, 6, 22, 7, buttons[5]);
                Pill(g, mx - 25, 14, 6, 9, buttons[6]); Pill(g, mx - 25, 32, 6, 9, buttons[7]); Pill(g, mx - 35, 24, 9, 6, buttons[8]); Pill(g, mx - 18, 24, 9, 6, buttons[9]);
            }
            // steer: a bar from the centre, the share of the edge the rider is asked for
            g.fillColor = new Color(1, 1, 1, 0.15f); Round(g, mx - BAR_W / 2, BAR_Y, BAR_W, 8, 4); g.Fill();
            g.fillColor = Blue;
            if (steer > 0) Rect(g, mx, BAR_Y, steer * BAR_W / 2, 8); else Rect(g, mx + steer * BAR_W / 2, BAR_Y, -steer * BAR_W / 2, 8);
            g.fillColor = Color.white; Rect(g, mx - 1, BAR_Y - 2, 2, 12);
        }

        static void Rect(Painter2D g, float x, float y, float w, float h)
        {
            if (w <= 0 || h <= 0) return;
            g.BeginPath(); g.MoveTo(new Vector2(x, y)); g.LineTo(new Vector2(x + w, y)); g.LineTo(new Vector2(x + w, y + h)); g.LineTo(new Vector2(x, y + h)); g.ClosePath(); g.Fill();
        }

        static void Round(Painter2D g, float x, float y, float w, float h, float r)
        {
            g.BeginPath();
            g.MoveTo(new Vector2(x + r, y));
            g.ArcTo(new Vector2(x + w, y), new Vector2(x + w, y + h), r);
            g.ArcTo(new Vector2(x + w, y + h), new Vector2(x, y + h), r);
            g.ArcTo(new Vector2(x, y + h), new Vector2(x, y), r);
            g.ArcTo(new Vector2(x, y), new Vector2(x + w, y), r);
            g.ClosePath();
        }

        static void Circle(Painter2D g, float cx, float cy, float r) { g.BeginPath(); g.Arc(new Vector2(cx, cy), r, 0, 360); }

        static void Stick(Painter2D g, float cx, float cy, float ax, float ay, float dead, bool dim)
        {
            g.lineWidth = 1.5f;
            g.strokeColor = new Color(1, 1, 1, dim ? 0.15f : 0.45f);
            Circle(g, cx, cy, STICK_R); g.Stroke();
            if (dead > 0)
            {
                // the dead zone ring, dashed as TS setLineDash([2, 3])
                g.strokeColor = new Color(1, 1, 1, 0.25f);
                float rr = STICK_R * dead, step = 5 / rr * Mathf.Rad2Deg, dash = 2 / rr * Mathf.Rad2Deg;
                for (float a = 0; a < 360; a += step) { g.BeginPath(); g.Arc(new Vector2(cx, cy), rr, a, a + dash); g.Stroke(); }
            }
            if (dim) return;
            float m = Mathf.Sqrt(ax * ax + ay * ay), k = m > 1 ? 1 / m : 1;
            g.fillColor = m > dead ? Blue : new Color(1, 1, 1, 0.6f);
            Circle(g, cx + ax * k * STICK_R, cy + ay * k * STICK_R, 6); g.Fill();
        }

        static void Trigger(Painter2D g, float x, float v, float dead)
        {
            const float top = 14, h = 72;
            g.fillColor = new Color(1, 1, 1, 0.15f); Rect(g, x, top, 8, h);
            float f = Mathf.Clamp01(v);
            g.fillColor = f > dead ? Lit : new Color(1, 1, 1, 0.55f);
            Rect(g, x, top + h * (1 - f), 8, h * f);
            g.fillColor = Color.white; Rect(g, x - 2, top + h * (1 - dead) - 0.5f, 12, 1);
        }

        static void Dot(Painter2D g, float x, float y, float r, bool on) { g.fillColor = on ? Lit : new Color(1, 1, 1, 0.25f); Circle(g, x, y, r); g.Fill(); }

        static void Pill(Painter2D g, float x, float y, float w, float h, bool on) { g.fillColor = on ? Lit : new Color(1, 1, 1, 0.25f); Round(g, x, y, w, h, Mathf.Min(w, h) / 2); g.Fill(); }
    }
}
