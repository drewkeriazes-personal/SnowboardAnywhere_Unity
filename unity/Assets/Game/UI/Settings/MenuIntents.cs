using System;
using System.Collections.Generic;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>TS MenuKeys NavIntent</summary>
    public enum Intent { up, down, left, right, select, back, next, prev, prevCat, nextCat, peek, reset, discipline, putBack }

    /// <summary>
    /// The menus' input rules over a <see cref="DeviceSnapshot"/> (TS ui/MenuNav.ts, ui/PadNav.ts, MenuKeys): the fixed
    /// menu keys and the pad's buttons as intents, directions repeating while held (0.35 s, then every 0.11 s, as PadNav),
    /// and which kind of input came last. While a text field has the keys, only up / down, Tab, Enter and Esc are menu
    /// keys. MenuNav reads the snapshot and sends the intents to the screen on top.
    /// </summary>
    public sealed class MenuIntents
    {
        const float RepeatDelay = 0.35f, RepeatRate = 0.11f;
        /// <summary>a stick past this on an axis is a direction; past its square in length it marks the pad as in use</summary>
        const float StickDir = 0.6f, StickUsedSqr = 0.36f;

        Intent? _held;
        float _heldT;
        bool _dirWait, _peekDown;

        /// <summary>the pad, not the keyboard, was the last used (the hints show its glyphs)</summary>
        public bool LastWasPad { get; private set; }

        /// <summary>a screen opened or closed: a direction held now waits for its release before it moves the focus</summary>
        public void Settle()
        {
            _held = null;
            _dirWait = true;
        }

        /// <summary>notes the input kind this frame (a pad press wins over a key in one frame); true when it changed</summary>
        public bool TrackKind(in DeviceSnapshot d)
        {
            bool was = LastWasPad;
            if (d.HasKeyboard && d.AnyKeyPressed) LastWasPad = false;
            if (d.HasPad && (d.PadPressed(PAD.A) || d.PadPressed(PAD.B) || d.PadPressed(PAD.X)
                || d.PadPressed(PAD.Y) || d.DpadMoved || d.StickX * d.StickX + d.StickY * d.StickY > StickUsedSqr
                || d.PadPressed(PAD.LB) || d.PadPressed(PAD.RB))) LastWasPad = true;
            return was != LastWasPad;
        }

        /// <summary>
        /// This frame's intents, in the order the screen gets them, into <paramref name="intents"/> (cleared first): the
        /// direction step, then the keys, then the pad, then a change of the held peek.
        /// </summary>
        public void Read(in DeviceSnapshot d, float dt, bool typing, List<(Intent intent, bool down)> intents)
        {
            intents.Clear();
            Intent? step = Step(Direction(d, typing), dt);
            if (step != null) intents.Add((step.Value, true));

            if (d.HasKeyboard)
            {
                if (d.KeyPressed(DeviceKey.Tab)) intents.Add((d.KeyHeld(DeviceKey.Shift) ? Intent.prev : Intent.next, true));
                if (d.KeyPressed(DeviceKey.Enter) || d.KeyPressed(DeviceKey.NumpadEnter) || !typing && d.KeyPressed(DeviceKey.Space))
                    intents.Add((Intent.select, true));
                if (d.KeyPressed(DeviceKey.Escape)) intents.Add((Intent.back, true));
                if (!typing)
                {
                    if (d.KeyPressed(DeviceKey.Q)) intents.Add((Intent.prevCat, true));
                    if (d.KeyPressed(DeviceKey.E)) intents.Add((Intent.nextCat, true));
                    if (d.KeyPressed(DeviceKey.R)) intents.Add((Intent.reset, true));
                    if (d.KeyPressed(DeviceKey.B)) intents.Add((Intent.discipline, true));
                    if (d.KeyPressed(DeviceKey.Delete)) intents.Add((Intent.putBack, true));
                }
            }
            if (d.HasPad)
            {
                if (d.PadPressed(PAD.A)) intents.Add((Intent.select, true));
                if (d.PadPressed(PAD.B)) intents.Add((Intent.back, true));
                if (d.PadPressed(PAD.LB)) intents.Add((Intent.prevCat, true));
                if (d.PadPressed(PAD.RB)) intents.Add((Intent.nextCat, true));
                if (d.PadPressed(PAD.X))
                {
                    intents.Add((Intent.reset, true));
                    intents.Add((Intent.discipline, true));
                }
                if (d.PadPressed(PAD.R3)) intents.Add((Intent.putBack, true));
            }
            // Peek is held: V or Triangle / Y
            bool peek = d.HasKeyboard && !typing && d.KeyHeld(DeviceKey.V) || d.HasPad && d.PadHeld(PAD.Y);
            if (peek != _peekDown)
            {
                _peekDown = peek;
                intents.Add((Intent.peek, peek));
            }
        }

        static Intent? Direction(in DeviceSnapshot d, bool typing)
        {
            if (d.HasKeyboard)
            {
                if (d.KeyHeld(DeviceKey.Up)) return Intent.up;
                if (d.KeyHeld(DeviceKey.Down)) return Intent.down;
                if (!typing && d.KeyHeld(DeviceKey.Left)) return Intent.left;
                if (!typing && d.KeyHeld(DeviceKey.Right)) return Intent.right;
            }
            if (!d.HasPad) return null;
            if (d.PadHeld(PAD.UP) || d.StickY > StickDir) return Intent.up;
            if (d.PadHeld(PAD.DOWN) || d.StickY < -StickDir) return Intent.down;
            if (d.PadHeld(PAD.LEFT) || d.StickX < -StickDir) return Intent.left;
            if (d.PadHeld(PAD.RIGHT) || d.StickX > StickDir) return Intent.right;
            return null;
        }

        Intent? Step(Intent? dir, float dt)
        {
            if (_dirWait)
            {
                if (dir == null) _dirWait = false;
                return null;
            }
            if (dir == null)
            {
                _held = null;
                return null;
            }
            if (_held != dir)
            {
                _held = dir;
                _heldT = -RepeatDelay;
                return dir;
            }
            _heldT += dt;
            if (_heldT < RepeatRate) return null;
            _heldT = 0;
            return dir;
        }
    }

    /// <summary>a menu item's box for the focus move: its centre and its top and bottom (y down, as UI Toolkit's)</summary>
    public readonly struct NavRect
    {
        public readonly float CenterX, CenterY, YMin, YMax;

        public NavRect(float centerX, float centerY, float yMin, float yMax)
        {
            CenterX = centerX;
            CenterY = centerY;
            YMin = yMin;
            YMax = yMax;
        }
    }

    /// <summary>
    /// TS MenuNav move: the nearest item in a direction scores its distance along the axis plus twice the distance
    /// across, and left / right add 400 for an item off the focused one's row. Items 1 px or less along are not in that
    /// direction; a tie keeps the first.
    /// </summary>
    public static class NavFocus
    {
        const float AcrossWeight = 2, OffRowPenalty = 400, MinAlong = 1;

        /// <summary>the index in <paramref name="others"/> to move to, or -1 for none</summary>
        public static int Best(in NavRect from, IReadOnlyList<NavRect> others, Intent dir)
        {
            int best = -1;
            float bestScore = float.PositiveInfinity;
            for (int k = 0; k < others.Count; k++)
            {
                var b = others[k];
                float dx = b.CenterX - from.CenterX, dy = b.CenterY - from.CenterY;
                float along = dir == Intent.up ? -dy : dir == Intent.down ? dy : dir == Intent.left ? -dx : dx;
                if (along <= MinAlong) continue;
                float score;
                if (dir == Intent.up || dir == Intent.down) score = along + AcrossWeight * Math.Abs(dx);
                else
                {
                    float gap = Max(0, Max(from.YMin, b.YMin) - Min(from.YMax, b.YMax));
                    score = along + AcrossWeight * Math.Abs(dy) + (gap > 0 ? OffRowPenalty : 0);
                }
                if (score < bestScore)
                {
                    bestScore = score;
                    best = k;
                }
            }
            return best;
        }

        // Mathf.Max / Min's own comparisons: Math.Max returns NaN for a NaN side, where these return the other value
        // (an item's bounds are NaN before its first layout).
        static float Max(float a, float b) => a > b ? a : b;
        static float Min(float a, float b) => a < b ? a : b;
    }
}
