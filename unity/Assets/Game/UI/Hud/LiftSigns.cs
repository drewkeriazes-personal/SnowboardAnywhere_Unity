using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Each lift's name sign over its loading point while riding (port of game/src/world/Lifts.ts buildMarkers,
    /// updateMarkers and makeMarkerTexture): a dark box with a gold border, the lift's kind as a glyph, its name and a
    /// pointer down at the station, bobbing 14 m over it, sized by the rider's distance (<see cref="LiftSignLook"/>), the
    /// lift the rider can board pulsing. TS draws a sprite with depth testing off, so it shows over the mountain and the
    /// rider; a HUD element does the same and keeps the name sharp. Each sign is laid out in TS's canvas pixels and
    /// painted once; a frame only moves, scales and fades it.
    /// </summary>
    public sealed class LiftSigns
    {
        /// <summary>TS's sign texture (px): the sign is drawn on this canvas and scaled so its height is the sign's size</summary>
        const float CanvasHeight = 214;
        /// <summary>the gold of the border, the glyphs and the pointer (TS #ffd166)</summary>
        static readonly Color Gold = new Color32(0xff, 0xd1, 0x66, 0xff);

        public readonly VisualElement el = new VisualElement { name = "lift-signs", pickingMode = PickingMode.Ignore };
        readonly IReadOnlyList<LiftLine> _lifts;
        readonly VisualElement[] _signs;
        double _time;

        /// <param name="lifts">the lifts, whose loading points are read each frame (a rebuild on finer ground moves them)</param>
        /// <param name="name">a lift's name, or null for an unnamed one ("Lift")</param>
        public LiftSigns(IReadOnlyList<LiftLine> lifts, Func<LiftLine, string> name)
        {
            _lifts = lifts;
            _signs = new VisualElement[lifts.Count];
            for (int i = 0; i < lifts.Count; i++) el.Add(_signs[i] = Sign(name(lifts[i]) ?? "Lift", lifts[i].kind));
            Hide();
        }

        /// <summary>the lift whose sign pulses this frame (the one the rider can board), or null</summary>
        public LiftLine Pulsing { get; private set; }
        /// <summary>how many signs show now</summary>
        public int ShownCount { get; private set; }
        /// <summary>lift i's sign (in the order the lifts were given)</summary>
        public VisualElement this[int i] => _signs[i];

        /// <summary>
        /// One frame: off when not <paramref name="visible"/> (Settings > Lift markers), else each sign within range of the
        /// rider at (<paramref name="riderX"/>, <paramref name="riderY"/>) placed for <paramref name="cam"/> on a HUD of
        /// <paramref name="size"/> px, <paramref name="boardable"/>'s pulsing.
        /// </summary>
        public void Frame(double dt, Camera cam, bool visible, double riderX, double riderY, LiftLine boardable, Vector2 size)
        {
            _time += dt;
            if (!visible || cam == null || !(size.x > 0 && size.y > 0)) { Hide(); return; } // off, or the HUD not laid out yet
            // a sign of k m at view depth z is k / (2 z tan(fov / 2)) of the view's height, as a three.js sprite, before the lens's zoom
            double pxPerMetreDepth = size.y / (2 * Math.Tan(cam.fieldOfView * 0.5 * Math.PI / 180));
            Pulsing = null;
            ShownCount = 0;
            for (int i = 0; i < _lifts.Count; i++)
            {
                var l = _lifts[i];
                var s = _signs[i];
                var b = l.bottom;
                double d = Geom2D.Length(b[0] - riderX, b[1] - riderY);
                double z = b[2] + LiftSignLook.Height + LiftSignLook.Bob(_time, b[0]);
                var v = LensView.Viewport(cam, WorldFrame.ToUnity(b[0], b[1], z), out float zoom);
                if (!LiftSignLook.Shown(d) || v.z <= cam.nearClipPlane) // out of range, or behind the camera
                {
                    s.style.display = DisplayStyle.None;
                    continue;
                }
                bool on = l == boardable;
                s.style.left = v.x * size.x;
                s.style.top = (1 - v.y) * size.y;
                float px = (float)(LiftSignLook.Size(d, on, _time) * pxPerMetreDepth * zoom / v.z);
                s.style.scale = new Scale(Vector2.one * px / CanvasHeight);
                s.style.opacity = (float)LiftSignLook.Opacity(on);
                s.style.display = DisplayStyle.Flex;
                ShownCount++;
                if (on) Pulsing = l;
            }
        }

        /// <summary>every sign off (the setting, the ride over)</summary>
        public void Hide()
        {
            foreach (var s in _signs) s.style.display = DisplayStyle.None;
            Pulsing = null;
            ShownCount = 0;
        }

        /// <summary>one lift's sign: the box sized to its name (Hud.uss `#lift-signs`), its glyph and the pointer</summary>
        static VisualElement Sign(string name, LiftKind kind)
        {
            var sign = new VisualElement { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("sign");
            sign.generateVisualContent += DrawPointer;
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("box");
            box.generateVisualContent += ctx => DrawGlyph(ctx.painter2D, kind);
            box.Add(new Label(name) { pickingMode = PickingMode.Ignore, enableRichText = false });
            sign.Add(box);
            return sign;
        }

        /// <summary>the gold pointer under the box, down at the station (canvas px)</summary>
        static void DrawPointer(MeshGenerationContext ctx)
        {
            var g = ctx.painter2D;
            g.fillColor = Gold;
            g.BeginPath();
            g.MoveTo(new Vector2(236, 152)); g.LineTo(new Vector2(276, 152)); g.LineTo(new Vector2(256, 184)); g.ClosePath();
            g.Fill();
        }

        /// <summary>
        /// the lift's kind at the box's left, in TS's canvas px less the box's top (60): a cabin on its hanger, a belt, a
        /// platter on its pole, or a chair
        /// </summary>
        static void DrawGlyph(Painter2D g, LiftKind kind)
        {
            g.strokeColor = Gold;
            g.lineWidth = 8;
            g.lineCap = LineCap.Round;
            void Line(params Vector2[] p)
            {
                g.BeginPath();
                g.MoveTo(p[0]);
                for (int i = 1; i < p.Length; i++) g.LineTo(p[i]);
                g.Stroke();
            }
            switch (kind)
            {
                case LiftKind.gondola:
                    Line(new Vector2(50, 10), new Vector2(50, 30));
                    g.BeginPath();
                    g.MoveTo(new Vector2(32, 30)); g.LineTo(new Vector2(68, 30));
                    g.LineTo(new Vector2(68, 70)); g.LineTo(new Vector2(32, 70));
                    g.ClosePath();
                    g.Stroke();
                    break;
                case LiftKind.carpet:
                    Line(new Vector2(26, 58), new Vector2(74, 40));
                    break;
                case LiftKind.surface:
                    Line(new Vector2(50, 10), new Vector2(50, 60));
                    g.BeginPath();
                    g.Arc(new Vector2(50, 66), 10, Angle.Degrees(0), Angle.Degrees(360));
                    g.Stroke();
                    break;
                default:
                    Line(new Vector2(50, 12), new Vector2(50, 48));
                    Line(new Vector2(28, 48), new Vector2(72, 48), new Vector2(72, 70));
                    break;
            }
        }
    }
}
